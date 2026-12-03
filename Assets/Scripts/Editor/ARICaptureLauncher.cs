// ARI Unity Lab - 기록 영상 자동 촬영 실행 (2026-11-19)
//   메뉴 "ARI Lab/촬영/기록 영상 자동 촬영 (전부)" 또는 명령줄:
//     Unity -projectPath <프로젝트> -executeMethod ARILab.EditorTools.ARICaptureLauncher.Run [-captureShots a,b,c] [-captureQuit]
//   ARI_Exhibition 씬을 열고 Game 창을 1920x1080 으로 맞춘 뒤 Play → CaptureDirector 가 Captures/_autorun.txt 를 보고
//   목록을 촬영한다 → 끝나면 Play 가 멈추고, -captureQuit 이면 에디터도 닫힌다.
using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ARILab.EditorTools
{
    [InitializeOnLoad]
    public static class ARICaptureLauncher
    {
        const string QuitKey = "ARI_CaptureQuitAfter";
        const string ScenePath = "Assets/Scenes/ARI_Exhibition.unity";

        static ARICaptureLauncher()
        {
            EditorApplication.playModeStateChanged += OnPlayMode;
        }

        [MenuItem("ARI Lab/촬영/기록 영상 자동 촬영 (전부)", false, 200)]
        public static void RunFromMenu() { Launch("", false); }

        [MenuItem("DCS/촬영/시뮬레이션 영상 촬영 (1배속 · 벽 적게 보이는 시점)", false, 300)]
        public static void RunDcsFromMenu() { Launch("dcs", false); }

        [MenuItem("DCS/촬영/탑뷰 이동 경로 사진", false, 301)]
        public static void RunPathsFromMenu() { Launch("paths", false); }

        [MenuItem("DCS/촬영/화면(뷰)별 영상 (처음부터 · 1배속)", false, 302)]
        public static void RunViewsFromMenu() { Launch("views", false); }

        /// <summary>-executeMethod 진입점</summary>
        public static void Run()
        {
            string shots = Arg("-captureShots") ?? "";
            bool quit = Array.IndexOf(Environment.GetCommandLineArgs(), "-captureQuit") >= 0;
            Launch(shots, quit);
        }

        static string Arg(string name)
        {
            var a = Environment.GetCommandLineArgs();
            for (int i = 0; i < a.Length - 1; i++) if (a[i] == name) return a[i + 1];
            return null;
        }

        static void Launch(string shots, bool quit)
        {
            if (EditorApplication.isPlaying) { Debug.LogWarning("[Capture] Play 중입니다. 멈춘 뒤 다시 실행하거나 Play 중 F9 를 누르세요."); return; }
            if (EditorSceneManager.GetActiveScene().path != ScenePath) EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            Directory.CreateDirectory(ARILab.CaptureDirector.Folder);
            File.WriteAllText(ARILab.CaptureDirector.AutorunFile, shots);
            SessionState.SetBool(QuitKey, quit);
            SetupGameView(1920, 1080);
            Debug.Log("[Capture] 자동 촬영 준비 → Play (" + (shots.Length > 0 ? shots : "전부") + ")");
            int wait = 0;
            EditorApplication.CallbackFunction tick = null;
            tick = () =>
            {
                if (++wait < 30 || EditorApplication.isCompiling || EditorApplication.isUpdating) return;
                EditorApplication.update -= tick;
                EditorApplication.EnterPlaymode();
            };
            EditorApplication.update += tick;
        }

        static void OnPlayMode(PlayModeStateChange s)
        {
            if (s != PlayModeStateChange.EnteredEditMode || !SessionState.GetBool(QuitKey, false)) return;
            SessionState.SetBool(QuitKey, false);
            Debug.Log("[Capture] 자동 촬영 끝 → 에디터 종료");
            EditorApplication.delayCall += () => EditorApplication.Exit(0);
        }

        // ------------------------------------------------------------ Game 창 해상도 고정 (내부 API, 리플렉션)
        static void SetupGameView(int w, int h)
        {
            try
            {
                var asm = typeof(Editor).Assembly;
                var gvType = asm.GetType("UnityEditor.GameView");
                var sizesType = asm.GetType("UnityEditor.GameViewSizes");
                var single = typeof(ScriptableSingleton<>).MakeGenericType(sizesType);
                var inst = single.GetProperty("instance", BindingFlags.Public | BindingFlags.Static).GetValue(null, null);
                var group = sizesType.GetProperty("currentGroup", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance).GetValue(inst, null);
                var groupType = group.GetType();
                int total = (int)groupType.GetMethod("GetTotalCount").Invoke(group, null);
                var getSize = groupType.GetMethod("GetGameViewSize");
                int index = -1;
                for (int i = 0; i < total; i++)
                {
                    var sz = getSize.Invoke(group, new object[] { i });
                    var st = sz.GetType();
                    int sw = (int)st.GetProperty("width").GetValue(sz, null), sh = (int)st.GetProperty("height").GetValue(sz, null);
                    string sizeType = st.GetProperty("sizeType").GetValue(sz, null).ToString();
                    if (sw == w && sh == h && sizeType == "FixedResolution") { index = i; break; }
                }
                if (index < 0)
                {
                    var sizeT = asm.GetType("UnityEditor.GameViewSize");
                    var typeT = asm.GetType("UnityEditor.GameViewSizeType");
                    var ctor = sizeT.GetConstructor(new[] { typeT, typeof(int), typeof(int), typeof(string) });
                    var newSize = ctor.Invoke(new object[] { Enum.Parse(typeT, "FixedResolution"), w, h, "ARI Capture" });
                    groupType.GetMethod("AddCustomSize").Invoke(group, new[] { newSize });
                    index = (int)groupType.GetMethod("GetTotalCount").Invoke(group, null) - 1;
                }
                var gv = EditorWindow.GetWindow(gvType);
                var prop = gvType.GetProperty("selectedSizeIndex", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                if (prop != null && prop.CanWrite) prop.SetValue(gv, index, null);
                else
                {
                    var m = gvType.GetMethod("SizeSelectionCallback", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    if (m != null) m.Invoke(gv, new object[] { index, null });
                }
                gv.maximized = true;
                gv.Focus();
                Debug.Log("[Capture] Game 창 " + w + "x" + h + " (크기 목록 " + index + ")");
            }
            catch (Exception e) { Debug.LogWarning("[Capture] Game 창 해상도를 못 맞춤: " + e.Message); }
        }
    }
}
