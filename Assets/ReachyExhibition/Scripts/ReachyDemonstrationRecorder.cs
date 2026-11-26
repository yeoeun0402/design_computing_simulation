// DCS 판 ReachyDemonstrationRecorder (원본: Reachy2_Exhibition cs17, Assets/ExhibitionLayout/ReachyDemonstrationRecorder.cs)
//   Play 마다 새 JSONL 세션 파일: <프로젝트>/Datasets/Reachy/Demonstrations/<UTC시각>_<id>.jsonl
//     1줄 header → frame 줄들 → end 줄. 관절을 움직이거나 물체를 옮기지 않는 관찰자.
//   controlMode: "recorded_clip_and_code" = 녹화 클립 재생 + 코드 보정 (새로운 사람 시연이 아님 — 원본 규칙 그대로)
//   바뀐 점: VR 기기 자세·관람객 뼈대 전체는 빼고 (DCS 는 VR 없음) 기본 10 Hz (ReachyStation.recordHz)
using System;
using System.Collections;
using System.IO;
using System.Linq;
using Reachy2Controller;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ReachyExhibition
{
    [DefaultExecutionOrder(20000)]
    public sealed class ReachyDemonstrationRecorder : MonoBehaviour
    {
        [Serializable] private sealed class Header
        {
            public string type = "header";
            public int schemaVersion = 1;
            public string source = "live_unity_session_dcs";
            public string sessionId, utc, scene, unityVersion;
            public string coordinates = "Unity left-handed Y-up; metres; quaternion XYZW; actual joints radians; targets degrees (DCS world = ARI exhibition)";
            public float requestedHz;
            public string[] motorNames;
            public Vector3 robotPosition, robotScale;
            public Quaternion robotRotation;
        }
        [Serializable] private sealed class CrowdPose
        {
            public int id, groupId;
            public float height;
            public Color torsoColor;
            public Vector3 position;
            public Quaternion rotation;
            public bool hasPamphlet;
        }
        [Serializable] private sealed class Sample
        {
            public string type = "frame";
            public int index;
            public float time;
            public string controlMode, owner, replayStatus;
            public float[] jointRadians, targetDegrees;
            public Vector3 pamphletPosition;
            public Quaternion pamphletRotation;
            public int receiverId = -1;
            public CrowdPose[] crowd;
        }
        [Serializable] private sealed class Footer
        {
            public string type = "end";
            public string utc, reason;
            public int frames;
            public float duration;
            public int handedOver, attempts;
        }

        public static string Folder => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Datasets", "Reachy", "Demonstrations"));
        public string FilePath { get; private set; }
        public int Frames { get; private set; }
        public string Status { get; private set; } = "기록 준비 중";

        private StreamWriter writer;
        private Reachy2Controller.Reachy2Controller robot;
        private Reachy2PamphletHandoverTest handover;
        private ReachyHandoverReplay replay;
        private ExhibitionCrowd crowd;
        private Motor[] motors;
        private ArticulationBody[] joints;
        private float start, nextSample, nextFlush, period = 0.1f;

        private IEnumerator Start()
        {
            var station = ReachyStation.Active;
            if (station != null) period = 1f / Mathf.Max(1f, station.recordHz);
            robot = FindAnyObjectByType<Reachy2Controller.Reachy2Controller>();
            handover = FindAnyObjectByType<Reachy2PamphletHandoverTest>();
            crowd = FindAnyObjectByType<ExhibitionCrowd>();
            if (robot == null || handover == null) { Fail("Missing scene references"); yield break; }
            replay = handover.GetComponent<ReachyHandoverReplay>();
            yield return null;
            motors = robot.motors;
            joints = motors.Select(m => m.gameObject != null ? m.gameObject.GetComponent<ArticulationBody>() : null).ToArray();
            string id = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss_fff") + "_" + Guid.NewGuid().ToString("N").Substring(0, 12);
            try
            {
                Directory.CreateDirectory(Folder);
                FilePath = Path.Combine(Folder, id + ".jsonl");
                writer = new StreamWriter(new FileStream(FilePath, FileMode.CreateNew, FileAccess.Write, FileShare.Read));
                writer.WriteLine(JsonUtility.ToJson(new Header
                {
                    sessionId = id, utc = DateTime.UtcNow.ToString("o"), scene = SceneManager.GetActiveScene().path,
                    unityVersion = Application.unityVersion, requestedHz = 1f / period, motorNames = motors.Select(m => m.name).ToArray(),
                    robotPosition = robot.transform.position, robotRotation = robot.transform.rotation, robotScale = robot.transform.localScale
                }));
                writer.Flush();
                start = Time.realtimeSinceStartup;
                nextSample = start; nextFlush = start + 1;
                Status = "세션 기록 중";
                Debug.Log("[Demonstration] Recording started: " + FilePath, this);
            }
            catch (Exception e) { Fail(e.Message); }
        }

        private void LateUpdate()
        {
            if (writer == null) return;
            float now = Time.realtimeSinceStartup;
            try
            {
                if (now >= nextSample) { WriteSample(now); nextSample = now + period; }
                if (now >= nextFlush) { writer.Flush(); nextFlush = now + 1; }
            }
            catch (Exception e) { Fail(e.Message); }
        }

        private void WriteSample(float now)
        {
            if (robot == null || handover == null) return;
            var paper = handover.DemoPamphlet;
            string owner = paper == null ? "none" : paper.parent == handover.DemoGripper ? "robot" : paper.GetComponentInParent<ExhibitionVisitorModel>() != null ? "human" : "desk_or_free";
            var receiver = handover.CurrentReceiver;
            writer.WriteLine(JsonUtility.ToJson(new Sample
            {
                index = Frames, time = now - start,
                controlMode = handover.IsAutomaticHandoverRunning ? "recorded_clip_and_code" : "idle",
                owner = owner, replayStatus = replay != null ? replay.Status : "",
                jointRadians = joints.Select(j => j != null && j.jointPosition.dofCount > 0 ? j.jointPosition[0] : 0f).ToArray(),
                targetDegrees = motors.Select(m => m.targetPosition).ToArray(),
                pamphletPosition = paper != null ? paper.position : Vector3.zero,
                pamphletRotation = paper != null ? paper.rotation : Quaternion.identity,
                receiverId = receiver != null ? receiver.CrowdId : -1,
                crowd = crowd == null ? Array.Empty<CrowdPose>() : crowd.Visitors.Where(v => v != null).Select(v => new CrowdPose
                {
                    id = v.CrowdId, groupId = v.GroupId, height = v.PersonHeight, torsoColor = v.TorsoColor,
                    position = v.transform.position, rotation = v.transform.rotation, hasPamphlet = v.HasPamphlet
                }).ToArray()
            }));
            Frames++;
        }

        private void Finish(string reason)
        {
            if (writer == null) return;
            var closing = writer;
            writer = null;
            try
            {
                closing.WriteLine(JsonUtility.ToJson(new Footer
                {
                    utc = DateTime.UtcNow.ToString("o"), reason = reason, frames = Frames, duration = Time.realtimeSinceStartup - start,
                    handedOver = handover != null ? handover.HandedOver : 0, attempts = handover != null ? handover.Attempts : 0
                }));
                closing.Flush();
                Debug.Log($"[Demonstration] Saved {Frames} frames: {FilePath}");
            }
            catch (Exception e) { Debug.LogError("[Demonstration] Final save failed: " + e.Message); }
            finally { closing.Dispose(); }
            Status = "기록 끝";
        }

        private void Fail(string message)
        {
            Status = "기록 오류: " + message;
            Finish("write_error");
            Debug.LogError("[Demonstration] " + Status, this);
        }

        private void OnApplicationQuit() => Finish("play_stopped_or_application_quit");
        private void OnDisable() => Finish("recorder_disabled_or_play_stopped");
        private void OnDestroy() => Finish("scene_closed");
    }
}
