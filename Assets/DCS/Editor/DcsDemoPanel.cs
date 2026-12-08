// DCS - 시연용 패널 (2026-12-08)
//   메뉴줄 "시연용 ▸ 시연 패널 열기". 시연 직전에 누르는 버튼과 연결 상태를 한 창에 모음.
//   ① 최종 세팅  : 저장된 ARI_Exhibition 씬을 열고 점검 (씬을 다시 만들지 않음 — ARI Lab 0. 전체 만들기와 다름)
//   ② 앱 연결    : AriManagementApp/setup_unity.py (연결 설정) → server.py (이미 켜져 있으면 그대로)
//   ③ 시연 시작  : Play (Play 중에는 시연 끝)
//   ④ 조종 화면  : 브라우저로 http://127.0.0.1:8765/control.html
//   태블릿       : Play 중 TabletDisplayServer 주소 + 복사 + 보는 기기 수
//   상태 줄은 1초마다 갱신 (씬 · 앱 서버 · Unity↔앱 · 태블릿). 기존 ARI Lab · DCS 메뉴는 건드리지 않음.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using ARILab;
using ReachyExhibition;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DCS.EditorTools
{
    public sealed class DcsDemoPanel : EditorWindow
    {
        const string ScenePath = "Assets/Scenes/ARI_Exhibition.unity";
        const string ControlUrl = "http://127.0.0.1:8765/control.html";
        const int AppPort = 8765;
        const string PidKey = "DCS.DemoPanel.ServerPid";

        [Serializable] struct Check { public string label; public bool ok; public string detail; }

        [SerializeField] List<Check> checks = new List<Check>();
        [SerializeField] string appMessage = "";
        Vector2 scroll;
        double nextPoll;
        string tabletUrl = "";
        int tabletViewers;

        static volatile bool serverUp;   // 앱 서버(8765) 응답 — 비동기 확인 결과
        static volatile bool probing;

        static string ProjectRoot { get { return Path.GetFullPath(Path.Combine(Application.dataPath, "..")); } }
        static string AppDir { get { return Path.Combine(ProjectRoot, "AriManagementApp"); } }
        static string SettingsPath { get { return Path.Combine(ProjectRoot, "UserSettings", "ARIAppConnection.json"); } }
        static bool SceneOpen { get { return EditorSceneManager.GetActiveScene().path == ScenePath; } }

        [MenuItem("시연용/시연 패널 열기", false, 0)]
        static void Open()
        {
            var w = GetWindow<DcsDemoPanel>("시연용");
            w.minSize = new Vector2(380f, 460f);
            w.Show();
        }

        void OnEnable() { EditorApplication.update += Poll; nextPoll = 0; }
        void OnDisable() { EditorApplication.update -= Poll; }

        // ============================================================ 상태 갱신 (1초마다)
        void Poll()
        {
            if (EditorApplication.timeSinceStartup < nextPoll) return;
            nextPoll = EditorApplication.timeSinceStartup + 1.0;
            ProbeServer();
            var tablet = EditorApplication.isPlaying ? SceneQuery.FindFirst<TabletDisplayServer>() : null;
            tabletUrl = tablet != null ? tablet.Url : "";
            tabletViewers = tablet != null ? tablet.Viewers : 0;
            Repaint();
        }

        static void ProbeServer()
        {
            if (probing) return;
            probing = true;
            Task.Run(async () =>
            {
                bool up = false;
                try
                {
                    using (var client = new TcpClient())
                    {
                        var connect = client.ConnectAsync("127.0.0.1", AppPort);
                        _ = connect.ContinueWith(t => { _ = t.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
                        up = await Task.WhenAny(connect, Task.Delay(400)) == connect && client.Connected;
                    }
                }
                catch (Exception) { up = false; }
                serverUp = up;
                probing = false;
            });
        }

        // ============================================================ 화면
        void OnGUI()
        {
            var rich = new GUIStyle(EditorStyles.label) { richText = true, wordWrap = true };
            var big = new GUIStyle(GUI.skin.button) { fontSize = 13, fixedHeight = 32f, alignment = TextAnchor.MiddleLeft, padding = new RectOffset(10, 10, 4, 4) };
            bool playing = EditorApplication.isPlaying;

            scroll = EditorGUILayout.BeginScrollView(scroll);
            EditorGUILayout.Space(4);
            EditorGUILayout.LabelField("시연 직전 순서:  ① → ② → ③ → ④", EditorStyles.boldLabel);

            // ---- 상태
            Header("상태");
            Status(rich, "씬", SceneOpen, SceneOpen ? "ARI_Exhibition 열림" : "아직 안 열림 → ①");
            Status(rich, "앱 서버", serverUp, serverUp ? "켜짐 (127.0.0.1:8765)" : "꺼짐 → ②");
            if (playing) Status(rich, "Unity ↔ 앱", ARILabAppConnection.IsConnected, ARILabAppConnection.IsConnected ? "연결됨 (조종 화면에서 ARI_1 · ARI_2 선택)" : "연결 안 됨");
            else Idle(rich, "Unity ↔ 앱", "Play 하면 확인");
            if (playing) Status(rich, "태블릿", tabletViewers > 0, tabletViewers > 0 ? tabletViewers + "대가 보는 중" : "아직 연결된 태블릿 없음");
            else Idle(rich, "태블릿", "Play 하면 확인");

            // ---- ① 최종 세팅
            Header("① 최종 세팅");
            using (new EditorGUI.DisabledScope(playing))
                if (GUILayout.Button("① 최종 세팅  ·  씬 열기 + 점검", big)) FinalSetup();
            foreach (var c in checks) Status(rich, c.label, c.ok, c.detail);

            // ---- ② 앱 연결
            Header("② 앱 연결");
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("② 앱 연결  ·  앱 서버 켜기", big)) ConnectApp();
                if (GUILayout.Button("앱 서버 끄기", GUILayout.Width(96f), GUILayout.Height(32f))) StopServer();
            }
            if (!string.IsNullOrEmpty(appMessage)) EditorGUILayout.HelpBox(appMessage, MessageType.None);

            // ---- ③ 시연 시작 · ④ 조종 화면
            Header("③ 시연 · ④ 조종 화면");
            if (GUILayout.Button(playing ? "■ 시연 끝  (Play 멈춤)" : "③ ▶ 시연 시작  (Play)", big)) TogglePlay();
            if (GUILayout.Button("④ 조종 화면 열기  (브라우저)", big))
            {
                if (!serverUp) ShowNotification(new GUIContent("앱 서버가 꺼져 있습니다 → ② 먼저"));
                Application.OpenURL(ControlUrl);
            }

            // ---- 태블릿
            Header("태블릿 (아리 가슴 화면)");
            if (!playing) EditorGUILayout.LabelField("Play 하면 태블릿 주소가 여기 나옵니다.", rich);
            else if (string.IsNullOrEmpty(tabletUrl)) EditorGUILayout.LabelField("<color=#E57373>태블릿 화면 서버를 열지 못했습니다. Console 의 [태블릿] 메시지를 확인하세요.</color>", rich);
            else
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.SelectableLabel(tabletUrl, EditorStyles.textField, GUILayout.Height(20f));
                    if (GUILayout.Button("복사", GUILayout.Width(56f)))
                    {
                        EditorGUIUtility.systemCopyBuffer = tabletUrl;
                        ShowNotification(new GUIContent("주소를 복사했습니다"));
                    }
                }
            }
            EditorGUILayout.LabelField("<size=10>태블릿은 이 PC 와 같은 Wi-Fi 에서 주소를 엽니다. 안 열리면 Windows 방화벽에서 Unity(포트 8090)를 허용하세요.</size>", rich);

            EditorGUILayout.EndScrollView();
        }

        static void Header(string text)
        {
            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField(text, EditorStyles.boldLabel);
        }

        static void Status(GUIStyle rich, string label, bool ok, string detail)
        {
            string dot = ok ? "<color=#4CAF50>●</color>" : "<color=#E57373>●</color>";
            EditorGUILayout.LabelField(dot + "  <b>" + label + "</b>   " + detail, rich);
        }

        static void Idle(GUIStyle rich, string label, string detail)
        {
            EditorGUILayout.LabelField("<color=#9E9E9E>●</color>  <b>" + label + "</b>   " + detail, rich);
        }

        // ============================================================ ① 최종 세팅
        void FinalSetup()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) { ShowNotification(new GUIContent("Play 중에는 할 수 없습니다")); return; }
            if (!OpenSceneIfNeeded()) return;
            RunChecks();
        }

        bool OpenSceneIfNeeded()
        {
            if (SceneOpen) return true;
            if (!File.Exists(Path.Combine(ProjectRoot, ScenePath)))
            {
                EditorUtility.DisplayDialog("시연용", "씬 파일이 없습니다:\n" + ScenePath, "OK");
                return false;
            }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return false;   // 취소하면 아무것도 안 함
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            return SceneOpen;
        }

        void RunChecks()
        {
            checks.Clear();
            Add("씬", SceneOpen, SceneOpen ? "ARI_Exhibition" : "열리지 않음");

            bool ari1 = false, ari2 = false;
            foreach (var r in SceneQuery.FindAll<RobotController>()) { if (r.robotId == 1) ari1 = true; if (r.robotId == 2) ari2 = true; }
            Add("아리 2대", ari1 && ari2, ari1 && ari2 ? "ARI_1 · ARI_2" : "없음: " + (ari1 ? "" : "ARI_1 ") + (ari2 ? "" : "ARI_2"));

            bool scenario = SceneQuery.FindFirst<ScenarioSelector>() != null;
            Add("시나리오", scenario, scenario ? "숫자키 시나리오 있음" : "ScenarioSelector 없음");

            bool reachy = SceneQuery.FindFirst<ReachyStation>() != null;
            Add("Reachy 데스크", reachy, reachy ? "안내데스크에 있음" : "없음 → DCS ▸ Reachy ▸ 1. 씬에 배치");

            var missing = new List<string>();
            foreach (var layer in new[] { SimLayers.Obstacle, SimLayers.Visitor, SimLayers.KeepOut })
                if (LayerMask.NameToLayer(layer) < 0) missing.Add(layer);
            Add("레이어", missing.Count == 0, missing.Count == 0 ? "Obstacle · Visitor · KeepOut" : "없음: " + string.Join(", ", missing));

            bool app = File.Exists(Path.Combine(AppDir, "server.py"));
            Add("관리 앱 폴더", app, app ? "AriManagementApp" : "AriManagementApp/server.py 없음");
        }

        void Add(string label, bool ok, string detail) { checks.Add(new Check { label = label, ok = ok, detail = detail }); }

        // ============================================================ ② 앱 연결
        void ConnectApp()
        {
            if (!File.Exists(Path.Combine(AppDir, "server.py")))
            {
                appMessage = "AriManagementApp 폴더(server.py)가 없습니다. 프로젝트 폴더 안에 있어야 합니다.";
                return;
            }
            var msg = new StringBuilder();
            bool hadSettings = File.Exists(SettingsPath);

            // 1) 연결 설정 (토큰 + UserSettings/ARIAppConnection.json). 이미 같은 설정이면 그대로
            string output;
            int code = RunPython("setup_unity.py", 20000, out output);
            if (code == int.MinValue) { appMessage = "Python 을 실행하지 못했습니다.\n" + output; return; }
            msg.AppendLine(code == 0 ? "연결 설정 준비됨" : "연결 설정 확인 필요:\n" + output.Trim());

            // 2) 앱 서버
            if (serverUp || PortOpenNow()) msg.AppendLine("앱 서버는 이미 켜져 있습니다.");
            else
            {
                try
                {
                    var psi = new ProcessStartInfo(PythonExe, "server.py")
                    {
                        WorkingDirectory = AppDir,
                        UseShellExecute = true,
                        WindowStyle = ProcessWindowStyle.Minimized,   // 작업 표시줄의 python 창 = 서버 로그
                    };
                    var p = Process.Start(psi);
                    if (p != null) SessionState.SetInt(PidKey, p.Id);
                    msg.AppendLine("앱 서버를 켰습니다 (작업 표시줄의 python 창). 몇 초 뒤 상태가 '켜짐'으로 바뀝니다.");
                }
                catch (Exception e) { msg.AppendLine("앱 서버를 켜지 못했습니다: " + e.Message); }
            }

            if (EditorApplication.isPlaying && !hadSettings)
                msg.AppendLine("Play 중에 처음 연결 설정을 만들었습니다. Play 를 멈췄다가 다시 시작해야 Unity 가 앱에 붙습니다.");
            appMessage = msg.ToString().Trim();
            nextPoll = 0;
        }

        void StopServer()
        {
            int pid = SessionState.GetInt(PidKey, 0);
            if (pid == 0)
            {
                appMessage = serverUp ? "이 패널에서 켠 서버가 아닙니다. 서버 창(python)을 직접 닫으세요." : "켜진 앱 서버가 없습니다.";
                return;
            }
            try
            {
                var p = Process.GetProcessById(pid);
                if (!p.HasExited && p.ProcessName.IndexOf("python", StringComparison.OrdinalIgnoreCase) >= 0) p.Kill();
                appMessage = "앱 서버를 껐습니다.";
            }
            catch (ArgumentException) { appMessage = "앱 서버가 이미 꺼져 있습니다."; }
            catch (Exception e) { appMessage = "앱 서버를 끄지 못했습니다: " + e.Message; }
            SessionState.EraseInt(PidKey);
            nextPoll = 0;
        }

        static string pythonExe;
        static string PythonExe
        {
            get
            {
                if (pythonExe != null) return pythonExe;
                foreach (var candidate in new[] { "python", "py" })
                {
                    try
                    {
                        using (var p = Process.Start(new ProcessStartInfo(candidate, "--version") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true }))
                        {
                            if (p != null && p.WaitForExit(5000) && p.ExitCode == 0) return pythonExe = candidate;
                        }
                    }
                    catch (Exception) { }
                }
                return "python";
            }
        }

        /// <summary>AriManagementApp 폴더에서 python 스크립트 실행. 실행 자체를 못 하면 int.MinValue</summary>
        static int RunPython(string script, int timeoutMs, out string output)
        {
            try
            {
                var psi = new ProcessStartInfo(PythonExe, script)
                {
                    WorkingDirectory = AppDir,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    StandardOutputEncoding = Encoding.UTF8,
                    StandardErrorEncoding = Encoding.UTF8,
                };
                psi.EnvironmentVariables["PYTHONIOENCODING"] = "utf-8";
                using (var p = Process.Start(psi))
                {
                    var stdout = p.StandardOutput.ReadToEndAsync();
                    var stderr = p.StandardError.ReadToEndAsync();
                    if (!p.WaitForExit(timeoutMs)) { try { p.Kill(); } catch (Exception) { } output = script + " 가 " + (timeoutMs / 1000) + "초 안에 끝나지 않았습니다."; return -1; }
                    output = (stdout.Result + stderr.Result).Trim();
                    return p.ExitCode;
                }
            }
            catch (Exception e) { output = e.Message; return int.MinValue; }
        }

        static bool PortOpenNow()
        {
            try
            {
                using (var client = new TcpClient())
                {
                    var connect = client.ConnectAsync("127.0.0.1", AppPort);
                    _ = connect.ContinueWith(t => { _ = t.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
                    return connect.Wait(400) && client.Connected;
                }
            }
            catch (Exception) { return false; }
        }

        // ============================================================ ③ 시연 시작 · 끝
        void TogglePlay()
        {
            if (EditorApplication.isPlaying) { EditorApplication.ExitPlaymode(); return; }
            if (!OpenSceneIfNeeded()) return;
            if (checks.Count == 0) RunChecks();
            if (!serverUp) ShowNotification(new GUIContent("앱 서버가 꺼져 있어 조종 앱 없이 시작합니다"));
            EditorApplication.EnterPlaymode();
        }
    }
}
