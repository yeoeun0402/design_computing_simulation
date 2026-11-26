// DCS - 점검용 자동 실행 (2026-11-26)
//   메뉴 DCS ▸ 점검 ▸ Play 점검 (Reachy 전달 · 관람객 · 촬영)
//   명령줄 (이 프로젝트를 연 Unity 가 없을 때)
//     로직만 (창 없음):  Unity -batchmode -projectPath ~/DCS -executeMethod ReachyExhibition.EditorTools.DcsSmokeTest.Run -logFile -
//     촬영까지 (창 뜸):  Unity -projectPath ~/DCS -executeMethod ReachyExhibition.EditorTools.DcsSmokeTest.Run -smokeCapture -logFile -
//   결과: Console 에 [Smoke] 줄, 끝나면 Logs/smoke_result.txt. 종료 코드 0 = 통과
using System;
using System.IO;
using System.Linq;
using System.Text;
using DCS.Capture;
using Reachy2Controller;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ReachyExhibition.EditorTools
{
    public static class DcsSmokeTest
    {
        const string KeyActive = "DcsSmoke.active", KeyCapture = "DcsSmoke.capture", KeyQuit = "DcsSmoke.quit";
        static double startReal; static float lastReport; static int step;
        static readonly StringBuilder report = new StringBuilder();
        const float MaxSimSeconds = 240f, TimeScale = 2f;

        [MenuItem("DCS/점검/Play 점검 (Reachy 전달 · 관람객 · 촬영)", false, 200)]
        static void Menu() { Begin(EditorApplication.isPlaying ? false : true, false); }

        public static void Run()
        {
            bool capture = Environment.GetCommandLineArgs().Contains("-smokeCapture");
            Begin(capture && !Application.isBatchMode, true);
        }

        static void Begin(bool capture, bool quit)
        {
            if (EditorApplication.isPlaying) { Debug.LogWarning("[Smoke] Play 를 멈춘 뒤 실행하세요"); return; }
            EditorSceneManager.OpenScene(ReachyDcsSetup.ScenePath, OpenSceneMode.Single);
            SessionState.SetBool(KeyActive, true);
            SessionState.SetBool(KeyCapture, capture);
            SessionState.SetBool(KeyQuit, quit);
            EditorApplication.EnterPlaymode();
        }

        [InitializeOnLoadMethod]
        static void Hook()
        {
            EditorApplication.playModeStateChanged += s =>
            {
                if (!SessionState.GetBool(KeyActive, false)) return;
                if (s == PlayModeStateChange.EnteredPlayMode)
                {
                    startReal = EditorApplication.timeSinceStartup; lastReport = 0f; step = 0; report.Clear();
                    Time.timeScale = TimeScale;
                    EditorApplication.update += Tick;
                    Log("Play 시작 (×" + TimeScale + ", 촬영 점검 " + SessionState.GetBool(KeyCapture, false) + ")");
                }
                else if (s == PlayModeStateChange.EnteredEditMode)
                {
                    SessionState.SetBool(KeyActive, false);
                    if (SessionState.GetBool(KeyQuit, false)) EditorApplication.Exit(report.ToString().Contains("RESULT PASS") ? 0 : 1);
                }
            };
        }

        static void Log(string m) { string line = "[Smoke] " + m; Debug.Log(line); report.AppendLine(line); }

        static void Tick()
        {
            if (!EditorApplication.isPlaying) { EditorApplication.update -= Tick; return; }
            float t = Time.time;
            var handover = UnityEngine.Object.FindAnyObjectByType<Reachy2PamphletHandoverTest>();
            var crowd = UnityEngine.Object.FindAnyObjectByType<ExhibitionCrowd>();
            var replay = handover != null ? handover.GetComponent<ReachyHandoverReplay>() : null;
            var view = UnityEngine.Object.FindAnyObjectByType<ReachyViewController>();
            bool capture = SessionState.GetBool(KeyCapture, false);

            if (t - lastReport >= 10f)
            {
                lastReport = t;
                Log($"t={t:F0}s  전달 {handover?.HandedOver}/{handover?.Attempts} ({handover?.LastResult})  replay='{replay?.Status}'  " +
                    $"관람객 {crowd?.Visitors.Count} 예약 {crowd?.ReservedCount} 실내 {crowd?.InsideCount} 무리 {crowd?.GroupCount} 밖 {crowd?.WaitingOutside} 수령 {crowd?.Received}");
                var rv = crowd != null ? crowd.CurrentReceiver : null;
                if (rv != null) Log($"   지금 대표 #{rv.CrowdId} pos={rv.transform.position} atDesk={rv.AtDesk} 받음={rv.HasPamphlet}");
                if (handover != null) Log("   Reachy 루트 pos=" + handover.transform.position + " scale=" + handover.transform.localScale.ToString("F3"));
            }

            if (capture && SimCapture.Instance != null && view != null)
            {
                var cap = SimCapture.Instance;
                if (step == 0 && t > 8f) { cap.TakePhoto(); step++; Log("사진 (ARI 기본 화면)"); }
                else if (step == 1 && t > 12f) { view.SetMode(ReachyViewController.View.Split); step++; }
                else if (step == 2 && t > 14f) { cap.TakePhoto(); cap.StartVideo(); step++; Log("사진 + 녹화 시작 (Reachy 반반)"); }
                else if (step == 3 && t > 24f) { cap.StopVideo("점검"); view.SetMode(ReachyViewController.View.Desk); step++; Log("녹화 끝, 전경 화면"); }
                else if (step == 4 && t > 27f) { cap.TakePhoto(2); step++; Log("고해상도 사진 (전경)"); }
                else if (step == 5 && t > 30f) { view.SetMode(ReachyViewController.View.Ari); step++; }
            }

            bool enough = handover != null && handover.HandedOver >= 2 && (!capture || step >= 6) && crowd != null && crowd.Received >= 2;
            if (enough || t > MaxSimSeconds)
            {
                EditorApplication.update -= Tick;
                bool pass = handover != null && handover.HandedOver >= 1 && crowd != null && crowd.Visitors.Count > 0;
                var rec = UnityEngine.Object.FindAnyObjectByType<ReachyDemonstrationRecorder>();
                Log("세션 기록: " + (rec != null ? rec.FilePath + " (" + rec.Frames + " 프레임)" : "없음"));
                Log($"RESULT {(pass ? "PASS" : "FAIL")}  sim {t:F0}s / real {(EditorApplication.timeSinceStartup - startReal):F0}s  전달 {handover?.HandedOver}/{handover?.Attempts}");
                try { File.WriteAllText(Path.Combine(Application.dataPath, "..", "Logs", "smoke_result.txt"), report.ToString()); } catch (Exception) { }
                EditorApplication.ExitPlaymode();
            }
        }
    }
}
