// ARI Unity Lab - CaptureDirector: 발표 자료용 자동 촬영 (F8)
//   Play 중 F8 → 아래 촬영 목록을 차례로 연출 · 촬영해서 프로젝트 폴더 Captures/ 에 저장한다 (다시 F8 = 중간에 멈춤).
//     영상: 1280 x 720, 30 fps, .webm (VP8, Unity 에디터 MediaEncoder)   사진: 1920 x 1080 .png
//   시간은 Time.captureFramerate 로 고정 간격 → PC 가 느려도 영상은 끊기지 않는다 (촬영 중 화면은 느려 보일 수 있음).
//   카메라는 촬영 동안 FollowCamera 대신 이 스크립트가 직접 움직이고, 끝나면 원래대로 돌려 놓는다.
//   ※ Game 창을 크게(가능하면 1920x1080 또는 Shift+Space 최대화) 두고 촬영해야 선명하다.
//
//   파일 (슬라이드 번호 = 발표자료 v2 기준)
//     slide02_gather.webm      집결 구역에서 인원 세기 → 출발 버튼 → 출발
//     slide03_explain.webm     작품 도착 → 돌아서기 → 해설 (자막)
//     slide04_topview.webm     위에서 본 화면 + 경로 선 (벽과 거리 유지하며 이동)
//     slide05_sensor.png       센서 인식 화면 (카메라 시야 · LiDAR 거리)
//     slide06_layout.png       전시장 위에서 본 화면 (작품 번호 · 로봇 서는 위치 · 관람 범위)
//     slide08_screens.webm     터치스크린 화면 전환 (화면만, 1200 x 800)
//     slide10_crowd.webm       키 2-① 작품 앞 혼잡 → 다른 작품으로
//     slide11_moveon.webm      키 2-② 로봇 주위 혼잡 → 길 요청 → 출발
//     slide12_rush.webm        키 2-③ 사람 돌진 → 정지
//     slide13_battery.webm     키 2-⑤ 배터리 · ⑥ 긴급 버튼
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor.Media;
#endif

namespace ARILab
{
    [DefaultExecutionOrder(5000)]
    public partial class CaptureDirector : MonoBehaviour
    {
        public int videoWidth = 1280, videoHeight = 720, fps = 30;
        public int photoWidth = 1920, photoHeight = 1080;
        [Tooltip("비우면 전부. 예: slide10_crowd,slide12_rush")]
        public string onlyShots = "";

        public static string Folder { get { return Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Captures")); } }
        /// <summary>이번 촬영 묶음의 저장 폴더 (F8 = Folder, F9 기록 영상 = Folder/Recordings_날짜)</summary>
        string outDir;
        public bool Running { get; private set; }
        string title = "", status = "";
        bool showInset, showLegend, showStatus;
        int shotNo, shotTotal;

        ScenarioSelector sel;
        FollowCamera fc;
        Camera cam;
        SimHUD hud;
        RobotController robot;
        Coroutine job;
        bool stopRequested;
        float camK = 0.12f;
        Vector3 camPos, camLook;
        bool camFollow;
        System.Func<Vector3> wantPos, wantLook;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Object.FindAnyObjectByType<CaptureDirector>() != null) return;
            if (Object.FindAnyObjectByType<ScenarioSelector>() == null) return;
            new GameObject("CaptureDirector (F8 촬영)").AddComponent<CaptureDirector>();
        }

        void Update()
        {
            if (InputCompat.Down(KeyCode.F8))
            {
                if (Running) { stopRequested = true; Debug.Log("[Capture] 멈춤 요청 — 지금 촬영을 마치고 멈춥니다"); }
                else job = StartCoroutine(RunAll());
            }
            UpdateRecordings();
        }

        void LateUpdate()
        {
            LateUpdateRecordings();
            if (!Running || cam == null || wantPos == null) return;
            Vector3 p = wantPos(), l = wantLook != null ? wantLook() : p + Vector3.forward;
            if (!camFollow) { camPos = p; camLook = l; camFollow = true; }
            camPos = Vector3.Lerp(camPos, p, camK); camLook = Vector3.Lerp(camLook, l, camK);
            cam.transform.position = camPos;
            Vector3 d = camLook - camPos;
            if (d.sqrMagnitude > 1e-4f) cam.transform.rotation = Quaternion.LookRotation(d, Mathf.Abs(Vector3.Dot(d.normalized, Vector3.up)) > 0.98f ? Vector3.forward : Vector3.up);
        }

        // ============================================================ 촬영 목록
        class Shot
        {
            public string name, title;
            public bool photo, screenOnly;
            public float seconds, timeScale = 1f, settle;
            public System.Action setup;
            public System.Func<bool> done;          // true 면 그 자리에서 끝 (최소 3 s 뒤)
            public System.Action<float> tick;       // 영상 시간(s) 마다
            public bool inset = true, legend;
            // (2026-11-19 기록 영상용 추가)
            public string sub = "";                 // outDir 아래 하위 폴더
            public int width, height;               // 0 = videoWidth/videoHeight
            public bool useFollowCam;               // true = 카메라를 FollowCamera(현재 모드)에 맡김
            public System.Action gui;               // 영상에 함께 찍히는 추가 화면 (OnGUI)
            public System.Action cleanup;           // 촬영이 끝난 뒤 정리
            public float[] stills;                  // 영상 시간(s) 에 사진(.png)도 저장
            public System.Func<float, string> stillName;   // 사진 파일 이름 (없으면 name_사진N)
            public float minSeconds = 3f;           // done 검사 시작 시간
            // (2026-11-30 DCS 시뮬레이션 영상용 추가)
            public bool keepScenario;               // true = 앞 촬영의 시나리오를 이어서 (멈추지 않음)
            public System.Func<bool> preroll;       // 촬영 전 이 조건이 될 때까지 시뮬레이션만 진행 (영상에 안 들어감)
            public float prerollMax = 120f, prerollScale = 1f;
            public bool panel;                      // 센서 작동 패널(오른쪽 아래) 함께 찍기 → 터치스크린 화면은 오른쪽 위
            public bool noText;                     // 제목 · 상태 글자 없이 (화면을 다른 스크립트가 꾸밀 때)
            // (2026-12-01 탑뷰 경로 사진 · 화면별 영상용 추가)
            public bool caption;                    // 앱 화면 그대로 찍고, 제목은 첫 5 초만 가운데 위에 (상태 글자 없음)
            public System.Action ready;             // preroll 이 끝난 뒤 · 촬영 직전에 한 번 (예: 발자취 선 그리기)
        }

        string legendText;                          // showLegend 일 때 아래에 띄우는 범례 (null = slide06 기본 범례)

        List<Shot> Shots()
        {
            var L = new List<Shot>();
            var d = sel.docent;
            L.Add(new Shot
            {
                name = "slide02_gather", title = "도슨트 시나리오 · 집결 구역에서 인원 세기 → 출발 버튼 → 출발", seconds = 32f, timeScale = 1.6f,
                setup = () =>
                {
                    Docent(0, DocentTour.StageStart.Gather);
                    Vector3 z = ExhibitionLayout.GatherZoneCenter, r = ExhibitionLayout.GatherRobotPosition;
                    Fixed(z + new Vector3(4.8f, 2.6f, 1.4f), Vector3.Lerp(z, r, 0.5f) + Vector3.up * 0.9f);   // Main 쪽에서 라운지를 봄 (2026-11-25 라운지 집결)
                },
                done = () => d.CurrentStep == DocentTour.Step.Move && NavMath.Flat(robot.transform.position - ExhibitionLayout.GatherRobotPosition).magnitude > 2.5f,
            });
            L.Add(new Shot
            {
                name = "slide03_explain", title = "도슨트 시나리오 · 작품 도착 → 관람객 쪽으로 돌아서기 → 해설", seconds = 30f, timeScale = 1.2f,
                setup = () =>
                {
                    int vi; var ex = FindExhibit(2, out vi);
                    Docent(vi, DocentTour.StageStart.MoveTo);
                    Vector3 pp = ex.PresenterPosition;
                    Fixed(ex.VisitorCenter + ex.FrontNormal * 2.6f - ex.VisitorsRightDir * 0.6f + Vector3.up * 2.1f, Vector3.Lerp(ex.ArtCenter, pp + Vector3.up * 1.0f, 0.55f));
                },
                done = () => d.CurrentStep == DocentTour.Step.Explain && d.StepRemaining < 3f,
            });
            L.Add(new Shot
            {
                name = "slide04_topview", title = "벽과 일정 거리를 유지하며 이동 (위에서 본 화면 · 하늘색 = 도슨트 경로)", seconds = 28f, timeScale = 3f,
                setup = () =>
                {
                    ARINavigator.ShowLines = true;
                    int vi; FindExhibit(5, out vi);
                    Docent(vi, DocentTour.StageStart.MoveTo);
                    Top(new Vector3(46.5f, 0f, 17.5f), 33f);
                },
                tick = t => { status = "벽 거리 목표 넓은 곳 3 m · 좁은 곳 최소 1.5 m   |   " + DocentTour.StepLabel(d.CurrentStep) + (d.Nav != null ? "   지금 벽 거리 " + d.Nav.CurrentClearance.ToString("F1") + " m" : ""); },
                inset = false,
            });
            L.Add(new Shot
            {
                name = "slide05_sensor", title = "센서 인식 화면 · 정면 카메라 객체 인식 + 2D LiDAR 거리", photo = true, settle = 9f,
                setup = () =>
                {
                    SensorView.Show = true; SimHUD.CaptureMinimal = true;
                    int vi; FindExhibit(3, out vi);
                    Docent(vi, DocentTour.StageStart.Explain, 30f);
                    Chase(-3.4f, 2.5f, 0.9f, 3.5f);
                },
                inset = false,
            });
            L.Add(new Shot
            {
                name = "slide06_layout", title = "작품마다 거리 설정 · 숫자 = 작품 번호, 파랑 = 로봇 해설 위치, 주황 = 관람 범위", photo = true, settle = 1.5f,
                setup = () => { BuildLayoutOverlay(); ARINavigator.ShowLines = false; Top(new Vector3(46.5f, 0f, 17.3f), 30f); },
                inset = false, legend = true,
            });
            L.Add(new Shot { name = "slide08_screens", title = "터치스크린 화면 전환", screenOnly = true, seconds = 58f, setup = PrepareScreenTour, tick = ScreenTour });
            L.Add(new Shot
            {
                name = "slide10_crowd", title = "키 2-① 벽화 앞에 사람이 몰림 → 다른 작품 먼저 안내", seconds = 30f, timeScale = 1.3f,
                setup = () => { StartSituation(SituationScenario.Situation.CrowdedSkip); Chase(-4.8f, 3.4f, 0f, 4.5f); },
                done = () => d.Skipped.Count > 0 && d.CurrentStep == DocentTour.Step.Move && d.StepRemaining <= 0f && timeSinceSkip > 9f,
                tick = t => { if (d.Skipped.Count > 0) timeSinceSkip += 1f / fps * Time.timeScale; },
            });
            L.Add(new Shot
            {
                name = "slide11_moveon", title = "키 2-② 해설 끝, 로봇 주위가 붐빔 → 음성·LED로 길 요청 → 출발", seconds = 30f, timeScale = 1.2f,
                setup = () => { StartSituation(SituationScenario.Situation.MoveOnNotice); Side(4.2f, 1.2f, 2.8f, true); },
                done = () => d.CurrentStep == DocentTour.Step.Move && d.Nav != null && d.Nav.CurrentMode == ARINavigator.Mode.Waypoints && movedSince > 3f,
                tick = t => { if (d.CurrentStep == DocentTour.Step.Move) movedSince += 1f / fps * Time.timeScale; },
            });
            L.Add(new Shot
            {
                name = "slide12_rush", title = "키 2-③ 사람이 빠르게 다가옴 → 부딪히기 전에 미리 정지", seconds = 32f, timeScale = 1f,
                setup = () => { StartSituation(SituationScenario.Situation.RushStop); Side(5.2f, -0.5f, 2.3f, true); },
            });
            L.Add(new Shot
            {
                name = "slide13_battery", title = "키 2-⑤ 배터리 부족 · ⑥ 긴급 정지 버튼", seconds = 16f, timeScale = 1f,
                setup = () =>
                {
                    robot.TeleportTo(new Vector3(40f, 0f, 11.5f), Quaternion.Euler(0f, 90f, 0f));
                    StartSituation(SituationScenario.Situation.LowBattery);
                    Fixed(new Vector3(42.3f, 1.55f, 11.0f), new Vector3(40f, 1.05f, 11.5f));
                },
                tick = t =>
                {
                    if (t > 8f && sel.situation.current == SituationScenario.Situation.LowBattery) StartSituation(SituationScenario.Situation.EmergencyStop);
                    title = sel.situation.current == SituationScenario.Situation.LowBattery ? "키 2-⑤ 배터리 부족 → 충전하러 복귀 안내 (LED 주황)" : "키 2-⑥ 긴급 정지 버튼 → 즉시 정지 · 직원 호출 (LED 빨강 깜빡임)";
                },
            });
            if (!string.IsNullOrEmpty(onlyShots))
            {
                var keep = new HashSet<string>(onlyShots.Replace(" ", "").Split(','));
                L.RemoveAll(s => !keep.Contains(s.name));
            }
            return L;
        }

        float timeSinceSkip, movedSince;
        Shot curShot;

        // ============================================================ 진행
        IEnumerator RunAll(List<Shot> list = null, string dir = null, bool quitAfter = false)
        {
            sel = Object.FindAnyObjectByType<ScenarioSelector>();
            hud = Object.FindAnyObjectByType<SimHUD>();
            cam = Camera.main;
            if (sel == null || cam == null || sel.robots.Count == 0) { Debug.LogWarning("[Capture] ScenarioSelector · 카메라 · 로봇이 없습니다"); yield break; }
#if !UNITY_EDITOR
            Debug.LogWarning("[Capture] 영상 저장은 Unity 에디터에서만 됩니다"); yield break;
#endif
            fc = cam.GetComponent<FollowCamera>();
            Running = true; stopRequested = false;
            outDir = string.IsNullOrEmpty(dir) ? Folder : dir;
            Directory.CreateDirectory(outDir);
            bool hudShow = hud != null && hud.show, lines = ARINavigator.ShowLines, sensors = SensorView.Show;
            float fov = cam.fieldOfView, near = cam.nearClipPlane;
            var fcMode = fc != null ? fc.mode : FollowCamera.Mode.Free;
            if (fc != null && fc.mode == FollowCamera.Mode.RobotEye) fc.SetMode(FollowCamera.Mode.Follow);   // 로봇 시점이면 가슴 화면이 숨겨지므로
            sel.activeIndex = 0;
            robot = sel.robots[0];
            var shots = list ?? Shots();
            shotTotal = shots.Count;
            Debug.Log("[Capture] 촬영 시작: " + shots.Count + "개 → " + outDir + "  (화면 " + Screen.width + "x" + Screen.height + ")");
            for (int i = 0; i < shots.Count && !stopRequested; i++)
            {
                shotNo = i + 1;
                yield return RunShot(shots[i]);
            }
            // 원래대로
            sel.StopScenario();
            ClearOverlay();
            Time.captureFramerate = 0; Time.timeScale = 1f;
            if (fc != null) fc.enabled = true;
            cam.fieldOfView = fov; cam.nearClipPlane = near;
            if (fc != null && fcMode != fc.mode) fc.SetMode(fcMode);
            if (hud != null) hud.show = hudShow;
            ARINavigator.ShowLines = lines; SensorView.Show = sensors; SimHUD.CaptureMinimal = false; SimHUD.HideHint = false;
            SensorActivityPanel.ForceShow = false; curShot = null;
            HideCeilingForCapture(false);
            EndOrtho(); legendText = null;
            wantPos = null; Running = false;
            Debug.Log("[Capture] 촬영 끝 → " + outDir);
            if (quitAfter)
            {
                File.WriteAllText(Path.Combine(outDir, "_done.txt"), System.DateTime.Now.ToString("s"));
#if UNITY_EDITOR
                UnityEditor.EditorApplication.isPlaying = false;
#endif
            }
        }

        IEnumerator RunShot(Shot s)
        {
            // 준비: 시나리오 정리, 화면 정보 숨김, 카메라를 이 스크립트가 잡음
            if (!s.keepScenario) sel.StopScenario();
            ClearOverlay();
            SetVisitorsVisible(true);
            Time.captureFramerate = 0; Time.timeScale = 1f;
            curShot = s;
            SensorActivityPanel.ForceShow = s.panel;
            if (hud != null) hud.show = false;
            SimHUD.CaptureMinimal = false; SensorView.Show = false; ARINavigator.ShowLines = false;
            if (fc != null) fc.enabled = s.useFollowCam;
            if (!s.useFollowCam) { cam.fieldOfView = 55f; cam.nearClipPlane = 0.1f; }
            title = s.noText ? "" : s.title; status = ""; showInset = s.inset && !s.photo; showLegend = s.legend; showStatus = !s.photo && !s.noText && !s.caption;
            legendText = null;
            timeSinceSkip = 0f; movedSince = 0f; camFollow = false; camK = 0.12f;
            wantPos = null; wantLook = null;
            shotGui = s.gui; statusFrac = 1f; SimHUD.HideHint = true;
            videoClock = 0f; smart = null;
            s.setup();
            if (hud != null && SimHUD.CaptureMinimal) hud.show = true;
            yield return null; yield return null;
            if (s.preroll != null)
            {
                // 보여 줄 장면이 시작될 때까지 (예: 참가자가 집결 구역에 거의 다 옴) 시뮬레이션만 돌림 — 영상에는 안 들어감
                Time.timeScale = s.prerollScale;
                float pt = 0f;
                while (pt < s.prerollMax && !stopRequested && !s.preroll()) { pt += Time.deltaTime; yield return null; }
                Time.timeScale = 1f;
                Debug.Log("[Capture] 준비 " + pt.ToString("F0") + " s (시뮬레이션 시간, 영상 제외)");
                camFollow = false;
                smartInit = false;   // 자동 시점: 지금 장면 기준으로 자리 다시 고르기
            }
            if (s.ready != null) { s.ready(); yield return null; }
            Debug.Log("[Capture] (" + shotNo + "/" + shotTotal + ") " + s.name + " — " + s.title);
            string dir = string.IsNullOrEmpty(s.sub) ? outDir : Path.Combine(outDir, s.sub);
            Directory.CreateDirectory(dir);

            if (s.photo)
            {
                float t = 0f;
                while (t < s.settle) { t += Time.unscaledDeltaTime; yield return null; }
                yield return new WaitForEndOfFrame();
                SavePhoto(Path.Combine(dir, s.name + ".png"));
                if (s.cleanup != null) s.cleanup();
                shotGui = null;
                yield break;
            }
#if UNITY_EDITOR
            int w = s.screenOnly ? 1200 : (s.width > 0 ? s.width : videoWidth), h = s.screenOnly ? 800 : (s.height > 0 ? s.height : videoHeight);
            var frame = new Texture2D(w, h, TextureFormat.RGBA32, false);
            var rt = new RenderTexture(w, h, 0);
            Time.timeScale = s.timeScale;
            Time.captureFramerate = fps;
            int frames = Mathf.RoundToInt(s.seconds * fps), n = 0, still = 0;
            string path;
            var enc = FrameWriter.Open(dir, s.name, w, h, fps, out path);
            try
            {
                for (; n < frames && !stopRequested; n++)
                {
                    float vt = n / (float)fps;
                    videoClock = vt;
                    if (s.tick != null) s.tick(vt);
                    yield return new WaitForEndOfFrame();
                    if (s.screenOnly) GrabRT(robot.screen != null ? robot.screen.Texture : null, rt, frame);
                    else GrabScreen(rt, frame);
                    enc.Add(frame);
                    if (s.stills != null && still < s.stills.Length && vt >= s.stills[still])
                    {
                        string sn = s.stillName != null ? s.stillName(s.stills[still]) : s.name + "_사진" + (still + 1);
                        if (s.screenOnly) File.WriteAllBytes(Path.Combine(dir, sn + ".png"), frame.EncodeToPNG());
                        else SavePhoto(Path.Combine(dir, sn + ".png"));
                        still++;
                    }
                    if (s.done != null && vt > s.minSeconds && s.done()) { n++; break; }
                }
            }
            finally { enc.Dispose(); }
            Time.captureFramerate = 0; Time.timeScale = 1f;
            Destroy(frame); rt.Release(); Destroy(rt);
            if (s.cleanup != null) s.cleanup();
            shotGui = null; SensorActivityPanel.ForceShow = false; curShot = null;
            Debug.Log("[Capture] 저장: " + path + " (" + (n / (float)fps).ToString("F1") + " s, " + n + " 프레임)");
#else
            yield break;
#endif
        }

        // ============================================================ 화면 담기
        void GrabScreen(RenderTexture rt, Texture2D frame)
        {
            var shot = ScreenCapture.CaptureScreenshotAsTexture();
            if (shot.width == frame.width && shot.height == frame.height)
            {
                // 크기가 같으면 픽셀을 그대로 복사 (Blit 을 거치면 Linear 색 공간에서 감마가 두 번 들어가 화면이 뿌옇게 됨)
                frame.SetPixels32(shot.GetPixels32());
                Destroy(shot);
                return;
            }
            float sa = shot.width / (float)shot.height, da = rt.width / (float)rt.height;
            Vector2 scale = Vector2.one, off = Vector2.zero;
            if (sa > da) { scale.x = da / sa; off.x = (1f - scale.x) * 0.5f; } else { scale.y = sa / da; off.y = (1f - scale.y) * 0.5f; }
            Graphics.Blit(shot, rt, scale, off);
            Destroy(shot);
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            frame.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            frame.Apply(false);
            RenderTexture.active = prev;
        }

        static void GrabRT(RenderTexture src, RenderTexture rt, Texture2D frame)
        {
            if (src == null) return;
            Graphics.Blit(src, rt);
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            frame.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            frame.Apply(false);
            RenderTexture.active = prev;
        }

        void SavePhoto(string path)
        {
            var rt = new RenderTexture(photoWidth, photoHeight, 0);
            var tex = new Texture2D(photoWidth, photoHeight, TextureFormat.RGBA32, false);
            GrabScreen(rt, tex);
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Destroy(tex); rt.Release(); Destroy(rt);
            Debug.Log("[Capture] 저장: " + path);
        }

        // ============================================================ 카메라
        void Fixed(Vector3 pos, Vector3 look) { wantPos = () => pos; wantLook = () => look; }

        void Top(Vector3 center, float height)
        {
            cam.fieldOfView = 60f;
            wantPos = () => new Vector3(center.x, height, center.z);
            wantLook = () => new Vector3(center.x, 0f, center.z + 0.001f);
            camK = 1f;
        }

        /// <summary>로봇 뒤 back m, 높이 up m, 옆 side m 에서 로봇 앞 ahead m 을 봄 (따라감)</summary>
        void Chase(float back, float up, float side, float ahead)
        {
            wantPos = () => robot.transform.position + robot.transform.forward * back + robot.transform.right * side + Vector3.up * up;
            wantLook = () => robot.transform.position + robot.transform.forward * ahead + Vector3.up * 0.8f;
            camK = 0.06f;
        }

        /// <summary>로봇 옆(처음 방향 기준) side m, 뒤 back m, 높이 up m 에서 로봇을 봄. follow = 로봇을 따라 옮김</summary>
        void Side(float side, float back, float up, bool follow)
        {
            Vector3 f0 = NavMath.Flat(robot.transform.forward).normalized, r0 = Vector3.Cross(Vector3.up, f0);
            Vector3 off = r0 * side - f0 * back + Vector3.up * up, p0 = robot.transform.position;
            wantPos = () => (follow ? robot.transform.position : p0) + off;
            wantLook = () => robot.transform.position + f0 * 1.6f + Vector3.up * 0.9f;
            camK = 0.05f;
        }

        void StartSituation(SituationScenario.Situation s)
        {
            if (sel.situation == null) return;
            sel.situation.current = s;
            sel.StartSituation();
        }

        /// <summary>도슨트 모드(키 1 과 같은 상태)로 바꾼 뒤 투어를 중간 단계부터 시작</summary>
        void Docent(int visitIndex, DocentTour.StageStart start, float dwell = -1f)
        {
            sel.StartDocent();
            var r = sel.ScenarioRobot != null ? sel.ScenarioRobot : robot;
            sel.docent.BeginStaged(r, Mathf.Max(0, visitIndex), start, 3, dwell);
        }

        static Exhibit FindExhibit(int order, out int visitIndex)
        {
            var l = SceneQuery.FindAll<Exhibit>();
            l.Sort((a, b) => a.TourRank.CompareTo(b.TourRank));
            for (int i = 0; i < l.Count; i++) if (l[i].order == order) { visitIndex = i; return l[i]; }
            visitIndex = -1;
            return l.Count > 0 ? l[0] : null;
        }

        // ============================================================ slide06: 작품 · 해설 위치 · 관람 범위 표시
        GameObject overlay;
        readonly List<Renderer> hiddenVisitors = new List<Renderer>();

        void BuildLayoutOverlay()
        {
            ClearOverlay();
            SetVisitorsVisible(false);
            overlay = new GameObject("CaptureOverlay (slide06)");
            var orange = ARIMaterials.Unlit(new Color(1f, 0.55f, 0.1f));
            var blue = ARIMaterials.Unlit(new Color(0.15f, 0.45f, 0.95f));
            var white = ARIMaterials.Unlit(Color.white);
            foreach (var ex in SceneQuery.FindAll<Exhibit>())
            {
                Ring(ex.VisitorCenter, ex.visitorZoneRadius, 0.12f, orange);
                Vector3 pp = ex.PresenterPosition;
                var disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Destroy(disc.GetComponent<Collider>());
                disc.transform.SetParent(overlay.transform, false);
                disc.transform.position = pp + Vector3.up * 2.9f;
                disc.transform.localScale = new Vector3(0.75f, 0.02f, 0.75f);
                disc.GetComponent<Renderer>().sharedMaterial = blue;
                var lr = new GameObject("Point").AddComponent<LineRenderer>();
                lr.transform.SetParent(overlay.transform, false);
                lr.useWorldSpace = true; lr.widthMultiplier = 0.07f; lr.sharedMaterial = white; lr.positionCount = 2;
                lr.SetPosition(0, pp + Vector3.up * 2.95f); lr.SetPosition(1, NavMath.Flat(ex.ArtCenter) + Vector3.up * 2.95f);
                // 작품 번호 (위에서 읽히게)
                Vector3 lp = NavMath.Flat(ex.ArtCenter) + ex.FrontNormal * 0.9f + Vector3.up * 3.2f;
                var bg = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Destroy(bg.GetComponent<Collider>());
                bg.transform.SetParent(overlay.transform, false);
                bg.transform.position = lp - Vector3.up * 0.05f;
                bg.transform.localScale = new Vector3(1.5f, 0.02f, 1.5f);
                bg.GetComponent<Renderer>().sharedMaterial = ARIMaterials.Unlit(new Color(0.1f, 0.1f, 0.1f));
                var tg = new GameObject("No" + ex.order);
                tg.transform.SetParent(overlay.transform, false);
                tg.transform.position = lp + Vector3.up * 0.05f;
                tg.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
                var tm = tg.AddComponent<TextMesh>();
                tm.text = ex.order.ToString(); tm.anchor = TextAnchor.MiddleCenter; tm.alignment = TextAlignment.Center;
                tm.fontSize = 96; tm.characterSize = 0.13f; tm.color = Color.white; tm.fontStyle = FontStyle.Bold;
                ARIFonts.Apply(tm);
            }
        }

        void Ring(Vector3 c, float r, float w, Material m)
        {
            var lr = new GameObject("Ring").AddComponent<LineRenderer>();
            lr.transform.SetParent(overlay.transform, false);
            lr.useWorldSpace = true; lr.loop = true; lr.widthMultiplier = w; lr.sharedMaterial = m;
            const int N = 48;
            lr.positionCount = N;
            for (int i = 0; i < N; i++) { float a = i * 2f * Mathf.PI / N; lr.SetPosition(i, NavMath.Flat(c) + new Vector3(Mathf.Cos(a) * r, 2.9f, Mathf.Sin(a) * r)); }
        }

        void ClearOverlay()
        {
            if (overlay != null) Destroy(overlay);
            overlay = null;
            SetVisitorsVisible(true);
        }

        void SetVisitorsVisible(bool on)
        {
            if (on) { foreach (var r in hiddenVisitors) if (r != null) r.enabled = true; hiddenVisitors.Clear(); return; }
            foreach (var w in RandomWalker.All)
            {
                if (w == null) continue;
                foreach (var r in w.GetComponentsInChildren<Renderer>()) if (r.enabled) { r.enabled = false; hiddenVisitors.Add(r); }
            }
        }

        // ============================================================ slide08: 터치스크린 화면 전환 (화면만 녹화)
        List<Exhibit> tour;
        List<Vector3> demoRoute;
        string lastStep = "";

        void PrepareScreenTour()
        {
            tour = SceneQuery.FindAll<Exhibit>();
            tour.Sort((a, b) => a.TourRank.CompareTo(b.TourRank));
            int vi; var e1 = FindExhibit(1, out vi); var e7 = FindExhibit(7, out vi);
            robot.TeleportTo(e1.PresenterPosition, Quaternion.LookRotation(NavMath.Flat(e7.PresenterPosition - e1.PresenterPosition).normalized, Vector3.up));
            demoRoute = new List<Vector3> { NavMath.Flat(e1.PresenterPosition) };
            demoRoute.AddRange(GridPlanner.RobotMap.PlanClear(e1.PresenterPosition, e7.PresenterPosition, 2f, 4f));
            lastStep = "";
            wantPos = () => cam.transform.position; wantLook = () => cam.transform.position + cam.transform.forward;
        }

        void Step(string key, System.Action a) { if (lastStep == key) return; lastStep = key; a(); }

        void ScreenTour(float t)
        {
            var sc = robot.screen;
            if (sc == null || tour == null || tour.Count == 0) return;
            int vi;
            var e2 = FindExhibit(2, out vi);
            var e7 = FindExhibit(7, out vi);
            var nar = ExhibitContent.Get(e2).narration;
            string[] L1 = SurveyFlow.LabelsFor(0), L2 = SurveyFlow.LabelsFor(1);
            if (t < 4f) { Step("standby", () => sc.ShowPage(TouchPage.Standby("00:04", "투어 참가자는 라운지 집결 구역으로 모여 주세요", "대기 · 투어 준비"))); sc.SetClock("00:0" + Mathf.Max(0, 4 - (int)t)); }
            else if (t < 5f) Step("g0", () => sc.ShowPage(TouchPage.Gather(0, 3, 3)));
            else if (t < 6f) Step("g1", () => sc.ShowPage(TouchPage.Gather(1, 3, 3)));
            else if (t < 7f) Step("g2", () => sc.ShowPage(TouchPage.Gather(2, 3, 3)));
            else if (t < 8.5f) Step("g3", () => sc.ShowPage(TouchPage.Gather(3, 3, 3)));
            else if (t < 10.5f) Step("welcome", () => sc.ShowPage(TouchPage.Welcome(3, tour.Count, 18, RobotVoice.WelcomeText)));
            else if (t < 11.5f) Step("set", () => sc.UI.Press("settings"));
            else if (t < 12.5f) Step("set2", () => sc.UI.Press("set_txt_2"));
            else if (t < 13.5f) Step("set1", () => sc.UI.Press("set_txt_1"));
            else if (t < 14f) Step("setd", () => sc.UI.Press("set_done"));
            else if (t < 18f) Step("follow", () => sc.ShowPage(TouchPage.FollowMe(e7, 2, tour.Count, tour, demoRoute)));
            else if (t < 21f) Step("ex0", () => sc.ShowPage(TouchPage.Explain(e2, 3, tour.Count, nar[0])));
            else if (t < 24f) Step("ex1", () => sc.SetCaption(nar.Length > 1 ? nar[1] : nar[0]));
            else if (t < 26.5f) Step("q0", () => sc.ShowPage(TouchPage.Question(e2, 3, tour.Count, true, "", "")));
            else if (t < 30.5f) Step("q1", () => sc.ShowPage(TouchPage.Question(e2, 3, tour.Count, false, "“" + ExhibitContent.Faq[0] + "”", ExhibitContent.Answer(e2, 0))));
            else if (t < 33f) Step("tourend", () => sc.ShowPage(TouchPage.TourEnd(tour, null)));
            else if (t < 35f) Step("sstart", () => sc.ShowPage(TouchPage.SurveyStart()));
            else if (t < 36f) Step("q1a", () => sc.ShowPage(TouchPage.SurveyQuestion(0, SurveyFlow.Total, SurveyFlow.Questions[0], L1, -1)));
            else if (t < 37.2f) Step("q1b", () => sc.ShowPage(TouchPage.SurveyQuestion(0, SurveyFlow.Total, SurveyFlow.Questions[0], L1, 3)));
            else if (t < 38.2f) Step("q2a", () => sc.ShowPage(TouchPage.SurveyQuestion(1, SurveyFlow.Total, SurveyFlow.Questions[1], L2, -1)));
            else if (t < 39.4f) Step("q2b", () => sc.ShowPage(TouchPage.SurveyQuestion(1, SurveyFlow.Total, SurveyFlow.Questions[1], L2, 4)));
            else if (t < 42.5f)
            {
                const string msg = "설명이 쉬워서 아이와 함께 듣기 좋았어요.";
                int k = Mathf.Clamp(Mathf.FloorToInt((t - 39.4f) * 9f), 0, msg.Length);
                Step("free" + k, () => sc.ShowPage(TouchPage.SurveyFree(SurveyFlow.Total, msg.Substring(0, k), k < msg.Length)));
            }
            else if (t < 45f) Step("done", () => sc.ShowPage(TouchPage.SurveyDone(1, 2, true)));
            else if (t < 47f) Step("bye", () => sc.ShowPage(TouchPage.Bye()));
            else if (t < 49f) Step("w1", () => sc.ShowPage(TouchPage.MakeWay()));
            else if (t < 51f) Step("w2", () => sc.ShowPage(TouchPage.Pause()));
            else if (t < 53f) Step("w3", () => sc.ShowPage(TouchPage.Crowd(FindExhibit(4, out vi))));
            else if (t < 55f) Step("w4", () => sc.ShowPage(TouchPage.Battery(15f)));
            else Step("w5", () => sc.ShowPage(TouchPage.Emergency()));
        }

        // ============================================================ 화면 위 글자 (영상에 함께 찍힘)
        GUIStyle titleStyle, statusStyle, legendStyle;
        int styleH;

        void OnGUI()
        {
            if (!Running) return;
            if (shotGui != null) shotGui();
            if (titleStyle == null || styleH != Screen.height)
            {
                styleH = Screen.height;
                var f = ARIFonts.Korean;
                titleStyle = new GUIStyle(GUI.skin.box) { fontSize = Mathf.RoundToInt(Screen.height * 0.028f), alignment = TextAnchor.MiddleLeft, richText = true, wordWrap = false, padding = new RectOffset(14, 14, 6, 6) };
                titleStyle.normal.textColor = Color.white;
                statusStyle = new GUIStyle(titleStyle) { fontSize = Mathf.RoundToInt(Screen.height * 0.021f), wordWrap = true };
                if (f != null) { titleStyle.font = f; statusStyle.font = f; }
            }
            float m = Screen.height * 0.02f;
            var bg = GUI.backgroundColor;
            GUI.backgroundColor = new Color(0f, 0f, 0f, 0.85f);
            bool panelShot = curShot != null && curShot.panel;
            float insetW = showInset ? Screen.width * (panelShot ? 0.22f : 0.30f) : 0f;
            bool cap = curShot != null && curShot.caption;
            if (cap)
            {
                // 화면별 영상: 앱 화면 위에 "어떤 화면인지" 이름표를 첫 5 초만 가운데 위에 (마지막 1 초 동안 흐려짐)
                float a = Mathf.Clamp01(5f - videoClock);
                if (a > 0f && !string.IsNullOrEmpty(title))
                {
                    var tc = new GUIContent(title);
                    Vector2 ts = titleStyle.CalcSize(tc);
                    float tw = Mathf.Min(ts.x, Screen.width - 2 * m);
                    var col = GUI.color; GUI.color = new Color(1f, 1f, 1f, a);
                    GUI.backgroundColor = new Color(0.02f, 0.25f, 0.4f, 0.92f * a);
                    GUI.Box(new Rect((Screen.width - tw) * 0.5f, Screen.height * 0.12f, tw, ts.y), tc, titleStyle);
                    GUI.color = col; GUI.backgroundColor = new Color(0f, 0f, 0f, 0.85f);
                }
            }
            else if (!string.IsNullOrEmpty(title))
            {
                var tc = new GUIContent(title);
                Vector2 ts = titleStyle.CalcSize(tc);
                float tw = Screen.width - 2 * m - (panelShot && showInset ? insetW + m : 0f);
                GUI.Box(new Rect(m, m, Mathf.Min(ts.x, tw), ts.y), tc, titleStyle);
            }
            string st = status;
            if (string.IsNullOrEmpty(st) && sel != null)
            {
                if (sel.Mode == ScenarioSelector.SimMode.Situation && sel.situation != null) st = FirstLine(sel.situation.Info);
                else if (sel.docent != null && sel.docent.Running) st = DocentTour.StepLabel(sel.docent.CurrentStep) + "   " + FirstLine(sel.docent.DetailLine);
                if (sel.docent != null && sel.docent.Running && !string.IsNullOrEmpty(sel.docent.AnnouncementLine)) st += "\n" + sel.docent.AnnouncementLine;
            }
            float rightW = panelShot ? SensorActivityPanel.PanelWidth : insetW;
            if (showStatus && !string.IsNullOrEmpty(st))
            {
                float sw = Mathf.Min(Screen.width - 3 * m - rightW, Screen.width * statusFrac - 2 * m);
                float sh = statusStyle.CalcHeight(new GUIContent(st), sw);
                GUI.Box(new Rect(m, Screen.height - sh - m, sw, sh), st, statusStyle);
            }
            if (showInset && robot != null && robot.screen != null && robot.screen.Texture != null)
            {
                float ih = insetW / 1.5f;
                var r = new Rect(Screen.width - insetW - m, panelShot ? m : Screen.height - ih - m, insetW, ih);
                GUI.Box(new Rect(r.x - 4, r.y - 4, r.width + 8, r.height + 8), "");
                GUI.DrawTexture(r, robot.screen.Texture, ScaleMode.StretchToFill, false);
            }
            if (showLegend)
            {
                string lg = legendText ?? "<color=#4A8CFF>●</color> 로봇 해설 위치    <color=#FF8C1A>○</color> 관람 범위    <b>숫자</b> 작품 번호    방문 순서 1 → 7 → 2 → 3 → 4 → 5 → 6";
                var lc = new GUIContent(lg);
                if (legendStyle == null || legendStyle.fontSize != statusStyle.fontSize) legendStyle = new GUIStyle(statusStyle) { wordWrap = false };
                Vector2 ls = legendStyle.CalcSize(lc);   // 줄은 범례 글에서 \n 으로 직접 나눔 (자동 줄바꿈은 높이 계산이 어긋나 글씨가 잘렸음)
                GUI.Box(new Rect(m, Screen.height - ls.y - m, Mathf.Min(ls.x, Screen.width - 2 * m), ls.y), lc, legendStyle);
            }
            GUI.backgroundColor = bg;
        }

        static string FirstLine(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            int i = s.IndexOf('\n');
            return i >= 0 ? s.Substring(0, i) : s;
        }
    }
}
