// DCS - SimCapture: 시뮬레이션 사진 · 영상 촬영 단축키 (2026-11-26)
//
//   Play 중 (Game 창을 한 번 클릭해서 키 입력을 받게 한 뒤)
//     F11          사진 (지금 Game 창 그대로, 화면 정보 포함)        Shift+F11  고해상도 사진 (2배)
//     F12          영상 녹화 시작 / 끝 (.mp4 H.264, 30 fps)
//
//   저장 공간 (Assets 밖이라 Unity 가 가져오지 않음)
//     <프로젝트>/SimCaptures/
//        Photos/2026-11-26/143015_ARI_Exhibition_Reachy눈-관람객.png
//        Videos/2026-11-26/143102_ARI_Exhibition_ARI기본.mp4
//        capture_log.csv      촬영할 때마다 한 줄: 시각 · 종류 · 파일 · 크기 · 길이 · 장면 · 화면 · 시뮬 시간
//        README.txt
//     관리: 메뉴 DCS ▸ 촬영 ▸ 촬영 보관함 (목록 · 용량 · 폴더 열기)
//
//   영상은 ARI 자동 촬영(F8/F9)과 같은 방식: 녹화 중에는 시간을 1/30 s 고정 간격으로 진행(Time.captureFramerate)
//     → PC 가 느려도 영상은 끊기지 않고 실제 시뮬 속도로 재생된다 (대신 녹화 중 화면이 느려 보일 수 있음).
//     ffmpeg 가 없으면 에디터의 Unity MediaEncoder 로 .webm 저장.
//   녹화 중 표시는 영상에 찍히지 않도록 화면에 그리지 않고, 에디터 Game 탭 제목에 "● REC 00:12" 로 보인다.
//   ARI 자동 촬영(F8/F9) 중에는 F12 녹화를 시작하지 않는다 (둘 다 시간 간격을 바꾸므로).
using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using UnityEngine;
using UnityEngine.SceneManagement;
using Debug = UnityEngine.Debug;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace DCS.Capture
{
    [DefaultExecutionOrder(9000)]
    public sealed class SimCapture : MonoBehaviour
    {
        public static SimCapture Instance { get; private set; }

        [Header("단축키")]
        public bool enableHotkeys = true;
        [Header("영상")]
        public int videoFps = 30;
        [Tooltip("ffmpeg x264 품질 (낮을수록 고화질·큰 파일, 18~23 권장)")] public int videoCrf = 20;
        [Header("사진")]
        [Tooltip("Shift+F11 고해상도 배율")] public int hiResScale = 2;

        /// <summary>저장 폴더 루트: &lt;프로젝트&gt;/SimCaptures</summary>
        public static string Root { get { return Path.GetFullPath(Path.Combine(Application.dataPath, "..", "SimCaptures")); } }
        public static string PhotoDir { get { return Path.Combine(Root, "Photos", DateTime.Now.ToString("yyyy-MM-dd")); } }
        public static string VideoDir { get { return Path.Combine(Root, "Videos", DateTime.Now.ToString("yyyy-MM-dd")); } }
        public static string LogPath { get { return Path.Combine(Root, "capture_log.csv"); } }

        /// <summary>다른 스크립트가 지금 화면 이름을 알려 줄 수 있음 (예: Reachy [5] 화면). 파일 이름·기록에 들어감</summary>
        public static Func<string> ViewLabel;

        public bool Recording { get { return writer != null; } }
        public float RecordedSeconds { get { return frames / (float)Mathf.Max(1, videoFps); } }
        public string LastSaved { get; private set; } = "";

        VideoSink writer;
        string videoPath;
        int frames, vw, vh, prevCaptureFramerate;
        float recordStartSim;
        string toast; float toastUntil;
        GUIStyle toastStyle;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Instance != null) return;
            var go = new GameObject("DCS SimCapture [F11 사진 · F12 영상]");
            DontDestroyOnLoad(go);
            go.AddComponent<SimCapture>();
        }

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
        }

        void OnDestroy()
        {
            if (Recording) StopVideo("종료");
            if (Instance == this) Instance = null;
        }

        void OnApplicationQuit() { if (Recording) StopVideo("Play 종료"); }

        // ------------------------------------------------------------ 키
        void Update()
        {
            if (!enableHotkeys) return;
            bool shift = KeyHeld(true);
            if (KeyDown(11)) TakePhoto(shift ? Mathf.Max(1, hiResScale) : 1);
            if (KeyDown(12)) ToggleVideo();
            if (Recording && AriCaptureRunning()) StopVideo("ARI 자동 촬영 시작");
        }

        static bool KeyDown(int f)
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            if (kb != null) return f == 11 ? kb.f11Key.wasPressedThisFrame : kb.f12Key.wasPressedThisFrame;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            return Input.GetKeyDown(f == 11 ? KeyCode.F11 : KeyCode.F12);
#else
            return false;
#endif
        }

        static bool KeyHeld(bool shift)
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            if (kb != null) return kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            return Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
#else
            return false;
#endif
        }

        static bool AriCaptureRunning()
        {
            var cd = FindAnyObjectByType<ARILab.CaptureDirector>();
            return cd != null && cd.Running;
        }

        // ------------------------------------------------------------ 사진
        public void TakePhoto(int superSize = 1) { StartCoroutine(PhotoRoutine(superSize)); }

        IEnumerator PhotoRoutine(int superSize)
        {
            yield return new WaitForEndOfFrame();
            Texture2D shot = null;
            try
            {
                shot = ScreenCapture.CaptureScreenshotAsTexture(Mathf.Clamp(superSize, 1, 4));
                Directory.CreateDirectory(PhotoDir);
                string path = Unique(Path.Combine(PhotoDir, Stamp() + (superSize > 1 ? "_x" + superSize : "") + ".png"));
                File.WriteAllBytes(path, shot.EncodeToPNG());
                Log("photo", path, shot.width, shot.height, 0f, 0);
                LastSaved = path;
                Toast("사진 저장: " + Rel(path));
                Debug.Log("[SimCapture] 사진 저장: " + path);
            }
            catch (Exception e) { Toast("사진 저장 실패: " + e.Message); Debug.LogError("[SimCapture] 사진 실패: " + e); }
            finally { if (shot != null) Destroy(shot); }
        }

        // ------------------------------------------------------------ 영상
        public void ToggleVideo() { if (Recording) StopVideo("F12"); else StartVideo(); }

        public void StartVideo()
        {
            if (Recording) return;
            if (AriCaptureRunning()) { Toast("ARI 자동 촬영(F8/F9) 중에는 F12 녹화를 시작할 수 없습니다"); return; }
            vw = Screen.width; vh = Screen.height;
            if (vw < 16 || vh < 16) { Toast("Game 창 크기를 확인하세요"); return; }
            try
            {
                Directory.CreateDirectory(VideoDir);
                writer = VideoSink.Open(Path.Combine(VideoDir, Stamp()), vw, vh, videoFps, videoCrf, out videoPath);
            }
            catch (Exception e) { writer = null; Toast("녹화 시작 실패: " + e.Message); Debug.LogError("[SimCapture] 녹화 시작 실패: " + e); return; }
            frames = 0;
            recordStartSim = Time.time;
            prevCaptureFramerate = Time.captureFramerate;
            Time.captureFramerate = videoFps;
            StartCoroutine(RecordLoop());
            Debug.Log("[SimCapture] 녹화 시작 (" + vw + "x" + vh + ", " + videoFps + " fps) → " + videoPath + "   다시 F12 = 끝");
        }

        IEnumerator RecordLoop()
        {
            var wait = new WaitForEndOfFrame();
            while (writer != null)
            {
                yield return wait;
                if (writer == null) break;
                if (Screen.width != vw || Screen.height != vh) { StopVideo("Game 창 크기가 바뀜"); break; }
                Texture2D shot = null;
                try
                {
                    shot = ScreenCapture.CaptureScreenshotAsTexture();
                    if (shot.width == vw && shot.height == vh) { writer.Add(shot); frames++; }
                }
                catch (Exception e) { Debug.LogError("[SimCapture] 프레임 저장 실패: " + e.Message); StopVideo("오류"); }
                finally { if (shot != null) Destroy(shot); }
                UpdateEditorTitle();
            }
        }

        public void StopVideo(string why)
        {
            if (writer == null) return;
            var w = writer; writer = null;
            Time.captureFramerate = prevCaptureFramerate;
            string path = videoPath;
            float seconds = frames / (float)Mathf.Max(1, videoFps);
            try { w.Dispose(); } catch (Exception e) { Debug.LogError("[SimCapture] 영상 마무리 실패: " + e.Message); }
            Log("video", path, vw, vh, seconds, frames, "끝낸 이유: " + why + " · 시뮬 " + (Time.time - recordStartSim).ToString("F1") + " s");
            LastSaved = path;
            Toast("영상 저장: " + Rel(path) + "  (" + seconds.ToString("F1") + " s)");
            Debug.Log("[SimCapture] 영상 저장: " + path + " (" + seconds.ToString("F1") + " s, " + frames + " 프레임, " + why + ")");
            UpdateEditorTitle();
        }

        // ------------------------------------------------------------ 이름 · 기록
        static string Stamp()
        {
            string view = ViewLabel != null ? ViewLabel() : "";
            if (string.IsNullOrEmpty(view))
            {
                var fc = FindAnyObjectByType<ARILab.FollowCamera>();
                view = fc != null ? fc.ModeLabel : "";
            }
            return DateTime.Now.ToString("HHmmss") + "_" + Safe(SceneManager.GetActiveScene().name) + (string.IsNullOrEmpty(view) ? "" : "_" + Safe(view));
        }

        static string Safe(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder();
            foreach (char c in s)
            {
                if (char.IsLetterOrDigit(c) || c == '-' || c == '_') sb.Append(c);
                else if (c == ' ' || c == '|' || c == '/' || c == '·') { if (sb.Length > 0 && sb[sb.Length - 1] != '-') sb.Append('-'); }
            }
            string r = sb.ToString().Trim('-');
            return r.Length > 40 ? r.Substring(0, 40) : r;
        }

        static string Unique(string path)
        {
            if (!File.Exists(path)) return path;
            string dir = Path.GetDirectoryName(path), name = Path.GetFileNameWithoutExtension(path), ext = Path.GetExtension(path);
            for (int i = 2; ; i++) { string p = Path.Combine(dir, name + "_" + i + ext); if (!File.Exists(p)) return p; }
        }

        static string Rel(string path)
        {
            string root = Root;
            return path.StartsWith(root) ? "SimCaptures" + path.Substring(root.Length) : path;
        }

        void Log(string kind, string path, int w, int h, float seconds, int frameCount, string note = "")
        {
            try
            {
                Directory.CreateDirectory(Root);
                EnsureReadme();
                bool header = !File.Exists(LogPath);
                var sb = new StringBuilder();
                if (header) sb.AppendLine("datetime,type,file,width,height,seconds,frames,fps,scene,view,sim_time_s,note");
                string view = ViewLabel != null ? ViewLabel() : "";
                if (string.IsNullOrEmpty(view)) { var fc = FindAnyObjectByType<ARILab.FollowCamera>(); view = fc != null ? fc.ModeLabel : ""; }
                sb.Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")).Append(',').Append(kind).Append(',')
                  .Append(Csv(Rel(path))).Append(',').Append(w).Append(',').Append(h).Append(',')
                  .Append(seconds.ToString("F2")).Append(',').Append(frameCount).Append(',').Append(kind == "video" ? videoFps : 0).Append(',')
                  .Append(Csv(SceneManager.GetActiveScene().name)).Append(',').Append(Csv(view)).Append(',')
                  .Append(Time.time.ToString("F1")).Append(',').Append(Csv(note)).AppendLine();
                File.AppendAllText(LogPath, sb.ToString(), new UTF8Encoding(header));   // 처음에만 BOM → 엑셀에서 한글이 깨지지 않음
            }
            catch (Exception e) { Debug.LogWarning("[SimCapture] 기록(csv) 실패: " + e.Message); }
        }

        static string Csv(string s) { return "\"" + (s ?? "").Replace("\"", "\"\"") + "\""; }

        public static void EnsureReadme()
        {
            string p = Path.Combine(Root, "README.txt");
            if (File.Exists(p)) return;
            Directory.CreateDirectory(Root);
            File.WriteAllText(p,
                "DCS 시뮬레이션 촬영 보관함\n" +
                "=========================\n\n" +
                "Play 중 단축키 (Game 창을 한 번 클릭한 뒤)\n" +
                "  F11        사진 (Game 창 그대로, 화면 정보 포함)\n" +
                "  Shift+F11  고해상도 사진 (2배)\n" +
                "  F12        영상 녹화 시작 / 끝 (.mp4, 30 fps)\n\n" +
                "폴더\n" +
                "  Photos/<날짜>/   사진 (.png)   파일 이름 = 시각_장면_화면\n" +
                "  Videos/<날짜>/   영상 (.mp4)\n" +
                "  capture_log.csv  촬영 기록 (시각 · 종류 · 파일 · 크기 · 길이 · 장면 · 화면 · 시뮬 시간)\n\n" +
                "관리: Unity 메뉴 DCS > 촬영 > 촬영 보관함\n" +
                "ARI 자동 촬영(F8 발표자료 · F9 기록 영상)은 따로 Captures/ 폴더에 저장됩니다.\n",
                new UTF8Encoding(false));
        }

        // ------------------------------------------------------------ 화면 표시 (녹화 중에는 그리지 않음 → 영상에 안 찍힘)
        void Toast(string msg) { toast = msg; toastUntil = Time.realtimeSinceStartup + 3f; }

        void OnGUI()
        {
            if (Recording || string.IsNullOrEmpty(toast) || Time.realtimeSinceStartup > toastUntil) return;
            if (toastStyle == null)
            {
                toastStyle = new GUIStyle(GUI.skin.box) { fontSize = 14, alignment = TextAnchor.MiddleCenter, richText = true };
                toastStyle.normal.textColor = Color.white;
            }
            float w = Mathf.Min(720f, Screen.width - 40f);
            GUI.Box(new Rect((Screen.width - w) * 0.5f, 46f, w, 30f), toast, toastStyle);
        }

        void UpdateEditorTitle()
        {
#if UNITY_EDITOR
            try
            {
                var type = typeof(UnityEditor.EditorWindow).Assembly.GetType("UnityEditor.GameView");
                if (type == null) return;
                foreach (var win in Resources.FindObjectsOfTypeAll(type))
                {
                    var ew = (UnityEditor.EditorWindow)win;
                    ew.titleContent = new GUIContent(Recording ? "● REC " + TimeSpan.FromSeconds(RecordedSeconds).ToString(@"mm\:ss") : "Game");
                }
            }
            catch (Exception) { }
#endif
        }

        // ============================================================ 영상 저장기
        abstract class VideoSink : IDisposable
        {
            public abstract void Add(Texture2D frame);
            public abstract void Dispose();

            static string FindFfmpeg()
            {
                foreach (var p in new[] { "/usr/bin/ffmpeg", "/usr/local/bin/ffmpeg", "/opt/homebrew/bin/ffmpeg", "C:\\ffmpeg\\bin\\ffmpeg.exe" })
                    if (File.Exists(p)) return p;
                return null;
            }

            public static VideoSink Open(string pathNoExt, int w, int h, int fps, int crf, out string path)
            {
                string ff = FindFfmpeg();
                if (ff != null) { path = Unique(pathNoExt + ".mp4"); return new FfmpegSink(ff, path, w, h, fps, crf); }
#if UNITY_EDITOR
                path = Unique(pathNoExt + ".webm");
                return new UnitySink(path, w & ~1, h & ~1, fps);
#else
                throw new NotSupportedException("ffmpeg 가 없습니다 (sudo apt install ffmpeg)");
#endif
            }
        }

        /// <summary>프레임(RGBA, 아래→위 행 순서)을 별도 스레드에서 ffmpeg 표준 입력으로 보냄. 홀수 크기는 1 px 잘라 H.264 조건에 맞춤</summary>
        sealed class FfmpegSink : VideoSink
        {
            readonly Process proc;
            readonly Stream stdin;
            readonly BlockingCollection<byte[]> queue = new BlockingCollection<byte[]>(6);
            readonly Thread pump;
            readonly StringBuilder err = new StringBuilder();
            readonly string path;

            public FfmpegSink(string exe, string path, int w, int h, int fps, int crf)
            {
                this.path = path;
                var psi = new ProcessStartInfo(exe,
                    "-y -loglevel error -f rawvideo -pix_fmt rgba -s " + w + "x" + h + " -r " + fps + " -i - " +
                    "-vf \"vflip,crop=trunc(iw/2)*2:trunc(ih/2)*2:0:0\" -c:v libx264 -preset veryfast -crf " + crf +
                    " -pix_fmt yuv420p -movflags +faststart \"" + path + "\"")
                { UseShellExecute = false, RedirectStandardInput = true, RedirectStandardError = true, RedirectStandardOutput = true, CreateNoWindow = true };
                proc = Process.Start(psi);
                proc.ErrorDataReceived += (s, e) => { if (e.Data != null) lock (err) err.AppendLine(e.Data); };
                proc.OutputDataReceived += (s, e) => { };
                proc.BeginErrorReadLine();
                proc.BeginOutputReadLine();
                stdin = proc.StandardInput.BaseStream;
                pump = new Thread(() =>
                {
                    try { foreach (var buf in queue.GetConsumingEnumerable()) stdin.Write(buf, 0, buf.Length); }
                    catch (Exception e) { lock (err) err.AppendLine(e.Message); }
                }) { IsBackground = true, Name = "SimCapture ffmpeg" };
                pump.Start();
            }

            public override void Add(Texture2D frame) { queue.Add(frame.GetRawTextureData()); }

            public override void Dispose()
            {
                queue.CompleteAdding();
                pump.Join(60000);
                try { stdin.Flush(); stdin.Close(); } catch (Exception) { }
                if (!proc.WaitForExit(120000)) { try { proc.Kill(); } catch (Exception) { } }
                if (err.Length > 0) Debug.LogWarning("[SimCapture] ffmpeg: " + err + " (" + path + ")");
                proc.Dispose();
            }
        }

#if UNITY_EDITOR
        sealed class UnitySink : VideoSink
        {
            readonly UnityEditor.Media.MediaEncoder enc;
            readonly int w, h;
            public UnitySink(string path, int w, int h, int fps)
            {
                this.w = w; this.h = h;
                var attr = new UnityEditor.Media.VideoTrackAttributes { frameRate = new UnityEditor.Media.MediaRational(fps), width = (uint)w, height = (uint)h, includeAlpha = false, bitRateMode = UnityEditor.VideoBitrateMode.High };
                enc = new UnityEditor.Media.MediaEncoder(path, attr);
            }
            public override void Add(Texture2D frame)
            {
                if (frame.width == w && frame.height == h) { enc.AddFrame(frame); return; }
                var t = new Texture2D(w, h, TextureFormat.RGBA32, false);
                t.SetPixels(frame.GetPixels(0, 0, w, h)); t.Apply(false);
                enc.AddFrame(t); UnityEngine.Object.Destroy(t);
            }
            public override void Dispose() { enc.Dispose(); }
        }
#endif
    }
}
