// DCS 판 ReachyHandoverReplay (원본: Reachy2_Exhibition cs17, Assets/ExhibitionLayout/ReachyHandoverReplay.cs)
//   실제 시연에서 잘라낸 5.1112 s 오른팔 관절각 클립(Resources/MotionClips/PamphletOffer.json)을 재생한다.
//   pickupTime 전 = 집기 접근, 이후 = 내밀기. 집기·전달은 실제 손-종이 접촉을 확인해야 성공으로 친다.
//   전달 뒤 팔 복귀는 녹화를 쓰지 않고 코드가 한다 (어깨·손목 0°, 팔꿈치 -55°).
//   바뀐 점: OnGUI 표시는 ReachyViewController 패널로 옮김 (ARI 화면 정보와 겹치지 않게)
using System;
using System.Collections;
using System.Linq;
using Reachy2Controller;
using UnityEngine;

namespace ReachyExhibition
{
    public sealed class ReachyHandoverReplay : MonoBehaviour
    {
        [Serializable] private sealed class Key { public float time; public float[] degrees; }
        [Serializable] private sealed class Clip
        {
            public int version;
            public string sourceFile;
            public float sourceStart, sourceEnd, pickupTime, duration;
            public string[] motorNames;
            public Key[] frames;
        }
        private Clip clip;
        private Reachy2Controller.Reachy2Controller robot;
        private Reachy2PamphletHandoverTest handover;
        private Motor[] motors;
        public bool Ready { get; private set; }
        public string Status { get; private set; } = "Loading motion clip";
        public bool Playing { get; private set; }

        private void Start()
        {
            robot = GetComponent<Reachy2Controller.Reachy2Controller>();
            handover = GetComponent<Reachy2PamphletHandoverTest>();
            try
            {
                var asset = Resources.Load<TextAsset>("MotionClips/PamphletOffer");
                if (asset == null) throw new Exception("Missing PamphletOffer motion clip");
                clip = JsonUtility.FromJson<Clip>(asset.text);
                if (clip.version != 1 || clip.frames.Length < 2 || clip.pickupTime <= 0 || clip.pickupTime >= clip.duration)
                    throw new Exception("Invalid clip timing");
                motors = clip.motorNames.Select(name => robot.motors.First(m => m.name == name)).ToArray();
                float last = -1;
                foreach (var key in clip.frames)
                {
                    if (key.time <= last || key.degrees.Length != motors.Length || key.degrees.Any(a => float.IsNaN(a) || float.IsInfinity(a) || Mathf.Abs(a) > 180))
                        throw new Exception("Invalid joint sample");
                    last = key.time;
                }
                Ready = true;
                Status = "녹화 클립 준비됨";
                Debug.Log($"[Motion replay] Loaded {clip.frames.Length} frames, {clip.duration:F2}s; source {clip.sourceFile} [{clip.sourceStart:F2}, {clip.sourceEnd:F2}]");
            }
            catch (Exception e) { Status = e.Message; Debug.LogError("[Motion replay] " + Status); }
        }

        private void Drive(float[] values, float maxDegreesPerSecond = 75)
        {
            for (int i = 0; i < motors.Length; i++)
            {
                var body = motors[i].gameObject.GetComponent<ArticulationBody>();
                float goal = values[i];
                if (body != null && body.twistLock == ArticulationDofLock.LimitedMotion)
                    goal = Mathf.Clamp(goal, body.xDrive.lowerLimit, body.xDrive.upperLimit);
                motors[i].targetPosition = Mathf.MoveTowards(motors[i].targetPosition, goal, maxDegreesPerSecond * Time.deltaTime);
            }
        }

        private IEnumerator Blend(float[] goal)
        {
            float timeout = Time.time + 5f;
            while (Time.time < timeout && motors.Where((m, i) => Mathf.Abs(m.targetPosition - goal[i]) > 0.3f).Any())
            { Drive(goal); yield return null; }
            yield return new WaitForSeconds(0.25f);
        }

        private IEnumerator Segment(float from, float to)
        {
            float start = Time.time;
            int index = 0;
            var values = new float[motors.Length];
            while (Time.time - start <= to - from)
            {
                float t = from + Time.time - start;
                while (index + 1 < clip.frames.Length - 1 && clip.frames[index + 1].time <= t) index++;
                var a = clip.frames[index]; var b = clip.frames[index + 1];
                float alpha = Mathf.InverseLerp(a.time, b.time, t);
                for (int i = 0; i < values.Length; i++) values[i] = Mathf.Lerp(a.degrees[i], b.degrees[i], alpha);
                Drive(values);
                yield return null;
            }
        }

        public IEnumerator Play(ExhibitionVisitorModel receiver)
        {
            if (!Ready) yield break;
            Playing = true;
            Status = "녹화 재생: 접근 · 집기";
            Debug.Log("[Motion replay] Starting recorded approach for group " + receiver.GroupId);
            yield return Blend(clip.frames[0].degrees);
            yield return Segment(0, clip.pickupTime);
            var sheet = handover.DemoPamphlet.GetComponent<Renderer>();
            Vector3 contact = sheet != null ? sheet.bounds.ClosestPoint(handover.GetGripperContactPoint()) : handover.DemoPamphlet.position;
            yield return handover.AlignReplayContact(contact + Vector3.up * 0.005f, 3f);
            bool picked = handover.AttachReplayPaper();
            if (picked)
            {
                Status = "녹화 재생: 내밀기 · 수령 위치 보정";
                Debug.Log("[Motion replay] Physical pickup contact confirmed");
                yield return Segment(clip.pickupTime, clip.duration);
                yield return handover.AlignReplayContact(receiver.ReceivingPosition, 4.5f);
                yield return handover.GiveReplayPaper(receiver);
                if (!receiver.HasPamphlet)
                {
                    yield return handover.AlignReplayContact(receiver.ReceivingPosition, 3f);
                    yield return handover.GiveReplayPaper(receiver);
                }
            }
            Status = "코드: 팔 복귀";
            // Never replay the release/return section from the demonstration.
            var neutral = clip.motorNames.Select(n => n == "r_arm_elbow_axis_2" ? -55f : 0f).ToArray();
            if (!receiver.HasPamphlet) handover.RestoreReplayPaper();
            yield return Blend(neutral);
            Status = receiver.HasPamphlet ? "다음 무리 대기" : "접촉 실패 — 원위치 후 다시 시도";
            Playing = false;
            Debug.Log("[Motion replay] " + Status);
        }
    }
}
