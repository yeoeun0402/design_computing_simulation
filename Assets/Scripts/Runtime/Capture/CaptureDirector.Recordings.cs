// ARI Unity Lab - CaptureDirector (기록 영상, 2026-11-19): 시뮬레이션 과정별 영상 · 센서별 영상/사진
//   Play 중 F9 → 아래 목록을 차례로 촬영해서 Captures/Recordings_날짜/ 에 저장 (다시 F9 = 지금 장면 끝나고 멈춤).
//   자동 실행: Captures/_autorun.txt 가 있으면 Play 시작 3 s 뒤 바로 촬영하고 끝나면 Play 를 멈춘다
//             (에디터 메뉴 "ARI Lab/촬영/기록 영상 자동 촬영" 또는 명령줄 -executeMethod ARILab.EditorTools.ARICaptureLauncher.Run).
//   _autorun.txt 내용에 촬영 이름을 쉼표로 적으면 그것만 (비우면 전부).
//
//   1_도슨트시나리오/  docent_full_cycle.mp4      키 1 전체 사이클: 충전 → 출발 → 집결·맞이 → 작품 7점 → 배웅·설문 → 복귀 → 도킹 (×4 배속)
//   2_예외상황/        situation1_crowd_skip.mp4 ~ situation6_emergency_stop.mp4  (키 2 ①~⑥ 각각)
//   3_사람시점/        visitor_pov_tour.mp4       키 3 투어 참가자 1인칭으로 도슨트 따라가기 (×2 배속)
//   4_센서/            sensor_*.mp4 + sensor_*.png (정면 RGB · 정면 깊이 · 후면 카메라 · LiDAR · 스캔 융합 · LED · 터치스크린)
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace ARILab
{
    public partial class CaptureDirector
    {
        public static string AutorunFile { get { return Path.Combine(Folder, "_autorun.txt"); } }
        System.Action shotGui;
        float statusFrac = 1f;
        float baseFov = 60f;
        Rect baseRect = new Rect(0f, 0f, 1f, 1f);
        Vector3 dockPos; Quaternion dockRot; bool dockKnown;

        void Start()
        {
            RememberStartCamera();
            if (!File.Exists(AutorunFile)) return;
            string only = File.ReadAllText(AutorunFile).Trim();
            File.Delete(AutorunFile);
            StartCoroutine(AutoRun(only));
        }

        IEnumerator AutoRun(string only)
        {
            float t = 0f;
            while (t < 3f) { t += Time.unscaledDeltaTime; yield return null; }
            Debug.Log("[Capture] 자동 촬영 시작 (화면 " + Screen.width + "x" + Screen.height + ")" + (only.Length > 0 ? " — " + only : ""));
            yield return StartRecordings(only, true);
        }

        void UpdateRecordings()
        {
            if (InputCompat.Down(KeyCode.F9))
            {
                bool shift = InputCompat.Held(KeyCode.LeftShift) || InputCompat.Held(KeyCode.RightShift);
                if (Running) { stopRequested = true; Debug.Log("[Capture] 멈춤 요청"); }
                else StartCoroutine(StartRecordings(shift ? "dcs" : "", false));   // Shift+F9 = DCS 시뮬레이션 영상 (1배속)
            }
        }

        IEnumerator StartRecordings(string only, bool quitAfter)
        {
            sel = Object.FindAnyObjectByType<ScenarioSelector>();
            cam = Camera.main;
            if (sel == null || cam == null || sel.robots.Count == 0) { Debug.LogWarning("[Capture] ScenarioSelector · 카메라 · 로봇이 없습니다"); yield break; }
            fc = cam.GetComponent<FollowCamera>();
            robot = sel.robots[0];
            baseFov = cam.fieldOfView; baseRect = cam.rect;
            if (!dockKnown)
            {
                if (robot.dock != null) { dockPos = robot.dock.position; dockRot = robot.dock.rotation; }
                else { dockPos = robot.transform.position; dockRot = robot.transform.rotation; }
                dockKnown = true;
            }
            // "dcs" 또는 "dcs:이름,이름" = DCS 시뮬레이션 영상 (1배속, CaptureDirector.Dcs.cs)
            // "paths" = 탑뷰 이동 경로 사진 · "views" = 화면(뷰)별 영상 (CaptureDirector.Views.cs, 2026-12-01)
            string set = only.StartsWith("dcs") ? "dcs" : only.StartsWith("paths") ? "paths" : only.StartsWith("views") ? "views" : "";
            if (set.Length > 0) only = only.Length > set.Length && only[set.Length] == ':' ? only.Substring(set.Length + 1) : "";
            bool dcs = set == "dcs";
            var list = dcs ? DcsShots() : set == "paths" ? PathShots(only == CleanExhibitionTopView) : set == "views" ? ViewShots() : RecordingShots();
            if (!string.IsNullOrEmpty(only))
            {
                var keep = new HashSet<string>(only.Replace(" ", "").Replace("\n", "").Split(','));
                list.RemoveAll(s => !keep.Contains(s.name));
            }
            string dir = Path.Combine(Folder, (dcs ? "DCS_Simulation_" : set == "paths" ? "DCS_TopView_" : set == "views" ? "DCS_Views_" : "Recordings_") + System.DateTime.Now.ToString("yyyyMMdd"));
            yield return RunAll(list, dir, quitAfter);
        }

        // ============================================================ 공통 준비
        /// <summary>로봇을 도크에 충전 상태로 되돌리고 배터리 100 %</summary>
        void ResetRobotAtDock()
        {
            InputCompat.VirtualHeld.Clear();
            robot.EmergencyLatched = false;
            robot.ScenarioLed = StatusLed.State.Off;
            robot.battery = 100f;
            robot.ReturnToDock();
            if (robot.dock == null) robot.TeleportTo(dockPos, dockRot);
            Physics.SyncTransforms();
        }

        void FollowMode(FollowCamera.Mode m)
        {
            if (fc == null) return;
            cam.fieldOfView = baseFov;
            fc.enabled = true;
            if (fc.mode != m) fc.SetMode(m);
        }

        string ScaleTag(float s) { return s > 1.01f ? "  <color=#FFD54A>(×" + s.ToString("0.#") + " 배속)</color>" : ""; }

        // ============================================================ 촬영 목록
        List<Shot> RecordingShots()
        {
            var L = new List<Shot>();
            var d = sel.docent;
            const int W = 1920, H = 1080;
            const string S1 = "1_도슨트시나리오", S2 = "2_예외상황", S3 = "3_사람시점", S4 = "4_센서";

            // ---------------------------------------------------------------- 1. 도슨트 시나리오 (키 1) 전체 사이클
            float ts1 = 4f;
            bool started1 = false;
            L.Add(new Shot
            {
                name = "docent_full_cycle", sub = S1, width = W, height = H, seconds = 600f, timeScale = ts1, useFollowCam = true,
                title = "도슨트 시나리오 (키 1) · 충전 → 출발 → 집결·맞이 → 작품 해설 → 배웅·설문 → 복귀 → 도킹" + ScaleTag(ts1),
                setup = () =>
                {
                    ResetRobotAtDock();
                    started1 = false;
                    sel.activeIndex = 0;
                    sel.StartDocent();
                    started1 = true;
                    FollowMode(FollowCamera.Mode.Follow);
                },
                done = () => started1 && (d.CurrentStep == DocentTour.Step.Done || !d.Running),
                minSeconds = 5f,
                stills = new[] { 5f, 30f, 60f, 90f, 120f },
            });

            // ---------------------------------------------------------------- 2. 예외 상황 (키 2 ①~⑥)
            L.Add(new Shot
            {
                name = "situation1_crowd_skip", sub = S2, width = W, height = H, seconds = 50f, timeScale = 1.3f,
                title = "예외 상황 ① 다음 작품 앞이 붐빔 → 정면 카메라로 인원 확인 → 다른 작품 먼저 안내" + ScaleTag(1.3f),
                setup = () => { ResetRobotAtDock(); StartSituation(SituationScenario.Situation.CrowdedSkip); Chase(-4.8f, 3.4f, 0f, 4.5f); },
                done = () => d.Skipped.Count > 0 && d.CurrentStep == DocentTour.Step.Move && d.StepRemaining <= 0f && timeSinceSkip > 10f,
                tick = t => { if (d.Skipped.Count > 0) timeSinceSkip += 1f / fps * Time.timeScale; },
                stills = new[] { 8f },
            });
            L.Add(new Shot
            {
                name = "situation2_move_on_notice", sub = S2, width = W, height = H, seconds = 45f, timeScale = 1.2f,
                title = "예외 상황 ② 해설 끝, 로봇 주위가 붐빔 → 음성·화면·LED 로 길 요청 → 길이 열리면 출발" + ScaleTag(1.2f),
                setup = () => { ResetRobotAtDock(); StartSituation(SituationScenario.Situation.MoveOnNotice); Side(4.2f, 1.2f, 2.8f, true); },
                done = () => d.CurrentStep == DocentTour.Step.Move && d.Nav != null && d.Nav.CurrentMode == ARINavigator.Mode.Waypoints && movedSince > 4f,
                tick = t => { if (d.CurrentStep == DocentTour.Step.Move) movedSince += 1f / fps * Time.timeScale; },
                stills = new[] { 10f },
            });
            float rushDoneAt = -1f;
            L.Add(new Shot
            {
                name = "situation3_rush_stop", sub = S2, width = W, height = H, seconds = 75f, timeScale = 1f,
                title = "예외 상황 ③ 관람객이 빠르게 달려옴 → 다가오는 속도로 돌진 감지 → 부딪히기 전에 긴급 정지 (3회)",
                setup = () => { ResetRobotAtDock(); rushDoneAt = -1f; StartSituation(SituationScenario.Situation.RushStop); Side(5.2f, -0.5f, 2.3f, true); },
                tick = t => { if (rushDoneAt < 0f && sel.situation.Info != null && sel.situation.Info.Contains("돌진 " + sel.situation.rushRepeats + "/" + sel.situation.rushRepeats + " 완료")) rushDoneAt = t; },
                done = () => rushDoneAt >= 0f && CurrentVideoTime() - rushDoneAt > 4f,
                stills = new[] { 12f },
            });
            L.Add(new Shot
            {
                name = "situation4_manual_avoid", sub = S2, width = W, height = H, seconds = 120f, timeScale = 1f,
                title = "예외 상황 ④ 관람객이 오가는 통로에서 수동 조종 (안전 보조: 0.5 m 안 전진 막음 · 1.2 m 안 감속)",
                setup = () =>
                {
                    ResetRobotAtDock();
                    manualDoneAt = -1f; manualBlocked = 0f; manualTurnSign = 0;
                    StartSituation(SituationScenario.Situation.ManualAvoid);
                    Chase(-4.2f, 3.6f, 0f, 3.5f);
                },
                tick = ManualPilot,
                done = () => manualDoneAt >= 0f && CurrentVideoTime() - manualDoneAt > 3f,
                cleanup = () => InputCompat.VirtualHeld.Clear(),
                stills = new[] { 10f },
            });
            bool batSwitched = false;
            L.Add(new Shot
            {
                name = "situation5_low_battery", sub = S2, width = W, height = H, seconds = 18f, timeScale = 1f,
                title = "예외 상황 ⑤ 투어 중 배터리 부족 (15 %) → 멈추고 충전 복귀 안내 · LED 주황",
                setup = () =>
                {
                    ResetRobotAtDock(); batSwitched = false;
                    int vi; FindExhibit(4, out vi);
                    Docent(vi, DocentTour.StageStart.MoveTo);
                    Chase(-3.8f, 2.6f, 1.2f, 3f);
                },
                tick = t =>
                {
                    if (!batSwitched && t > 6f) { batSwitched = true; StartSituation(SituationScenario.Situation.LowBattery); }
                    status = batSwitched ? "배터리 " + robot.battery.ToString("F0") + " % · LED " + (robot.led != null ? StatusLed.LabelOf(robot.led.Current) : "") + " · 화면: 배터리 부족 안내" : "투어 이동 중 · 배터리 " + robot.battery.ToString("F0") + " %";
                },
                stills = new[] { 12f },
            });
            bool emSwitched = false;
            L.Add(new Shot
            {
                name = "situation6_emergency_stop", sub = S2, width = W, height = H, seconds = 18f, timeScale = 1f,
                title = "예외 상황 ⑥ 긴급 정지 버튼 → 즉시 정지 · 직원 호출 화면 · LED 빨강 깜빡임",
                setup = () =>
                {
                    ResetRobotAtDock(); emSwitched = false;
                    int vi; FindExhibit(4, out vi);
                    Docent(vi, DocentTour.StageStart.MoveTo);
                    Chase(-3.8f, 2.6f, -1.2f, 3f);
                },
                tick = t =>
                {
                    if (!emSwitched && t > 6f) { emSwitched = true; StartSituation(SituationScenario.Situation.EmergencyStop); }
                    status = emSwitched ? "긴급 정지 버튼 눌림 → 속도 " + (robot.drive != null ? robot.drive.CurrentLinear.ToString("F2") : "0") + " m/s · LED " + (robot.led != null ? StatusLed.LabelOf(robot.led.Current) : "") : "투어 이동 중";
                },
                stills = new[] { 12f },
            });

            // ---------------------------------------------------------------- 3. 사람 시점 (키 3)
            float ts3 = 2f;
            bool started3 = false;
            L.Add(new Shot
            {
                name = "visitor_pov_tour", sub = S3, width = W, height = H, seconds = 600f, timeScale = ts3, useFollowCam = true, inset = true,
                title = "사람 시점 (키 3) · 투어 참가자가 되어 아리를 따라가며 관람" + ScaleTag(ts3),
                setup = () =>
                {
                    ResetRobotAtDock();
                    started3 = false;
                    sel.activeIndex = 0;
                    sel.StartDocent();
                    cam.fieldOfView = baseFov;
                    fc.enabled = true;
                    fc.EnterVisitorView(d);
                    started3 = true;
                },
                // 배웅(설문)까지 보고, 로봇이 혼자 복귀하기 시작하면 10 s 뒤 끝
                tick = t => { if (d.CurrentStep == DocentTour.Step.Return || d.CurrentStep == DocentTour.Step.Docking) movedSince += 1f / fps * Time.timeScale; },
                done = () => started3 && (!d.Running || movedSince > 20f),
                minSeconds = 5f,
                stills = new[] { 15f, 60f, 120f },
                cleanup = () => { if (fc != null) fc.SetMode(FollowCamera.Mode.Free); },
            });

            // ---------------------------------------------------------------- 4. 센서별 영상 + 사진
            AddSensorShot(L, S4, "sensor1_front_rgb_camera", "센서 ① 정면 RGB 카메라 (머리 head_front_camera, 높이 1.59 m) · 사람·작품 인식", SensorKind.FrontRgb);
            AddSensorShot(L, S4, "sensor2_front_depth_camera", "센서 ② 정면 깊이 카메라 (몸통 RealSense D435i, 87°×58°, 아래 42.5°) · 깊이 영상 → 2D 스캔", SensorKind.FrontDepth);
            AddSensorShot(L, S4, "sensor3_rear_camera", "센서 ③ 후면 카메라 (몸통 뒤, 높이 1.16 m) · 따라오는 투어 참가자 확인", SensorKind.RearCam);
            AddSensorShot(L, S4, "sensor4_lidar", "센서 ④ 2D LiDAR · 주변 거리", SensorKind.Lidar);
            AddSensorShot(L, S4, "sensor5_scan_fusion", "센서 ⑤ 스캔 융합 · 정면 깊이 카메라 + LiDAR → 360° 장애물 스캔 (내비게이션 입력)", SensorKind.Fusion);
            L.Add(LedShot(S4));
            L.Add(new Shot
            {
                name = "sensor7_touchscreen_3d", sub = S4, width = W, height = H, seconds = 16f, timeScale = 1f,
                title = "센서 ⑦ 가슴 터치스크린 (10.1\", 1200×800) · 해설 화면 (영상 + 자막)",
                setup = () =>
                {
                    ResetRobotAtDock();
                    int vi; FindExhibit(2, out vi);
                    Docent(vi, DocentTour.StageStart.Explain, 40f);
                    var disp = NavMath.FindDeep(robot.transform, robot.screen != null ? robot.screen.displayLink : "torso_touchscreen_display_link");
                    System.Func<Vector3> at = () => disp != null ? disp.position : robot.transform.position + Vector3.up * 1.22f;
                    wantPos = () => at() + NavMath.Flat(robot.transform.forward).normalized * 0.95f + NavMath.Flat(robot.transform.right).normalized * 0.25f + Vector3.up * 0.32f;
                    wantLook = () => at() + Vector3.up * 0.05f;
                    camK = 0.2f;
                },
                stills = new[] { 6f },
                stillName = t => "sensor7_touchscreen_3d",
            });
            L.Add(new Shot { name = "sensor7_touchscreen_screens", sub = S4, title = "터치스크린 화면 전환", screenOnly = true, seconds = 58f, setup = () => { ResetRobotAtDock(); PrepareScreenTour(); }, tick = ScreenTour,
                stills = new[] { 2f, 9f, 16f, 19.5f, 28f, 31.5f, 34f, 40.5f, 44f, 48f, 50f, 52f, 54f, 57f },
                stillName = t => "sensor7_touchscreen_page_" + t.ToString("00.0").Replace(".", "_") });
            return L;
        }

        float videoClock;
        float CurrentVideoTime() { return videoClock; }

        void LateUpdateRecordings()
        {
            if (vizKind != SensorKind.None) UpdateSensorViz();
        }

        // ============================================================ ④ 수동 조종 자동 운전 (사람 운전자 흉내)
        float manualDoneAt = -1f, manualBlocked;
        int manualTurnSign;

        void ManualPilot(float t)
        {
            var keys = InputCompat.VirtualHeld;
            keys.Clear();
            var goalGo = GameObject.Find("ManualGoal (상황 ④ 목표)");
            var info = sel.situation != null ? sel.situation.Info : "";
            if (manualDoneAt < 0f && info != null && info.StartsWith("<b>도착!</b>")) manualDoneAt = t;
            if (goalGo == null || manualDoneAt >= 0f) return;
            Vector3 p = robot.transform.position, f = NavMath.Flat(robot.transform.forward).normalized;
            Vector3 to = NavMath.Flat(goalGo.transform.position - p);
            float err = Vector3.SignedAngle(f, to.normalized, Vector3.up);   // + = 오른쪽
            RangeScanSource src = robot.fusion != null ? (RangeScanSource)robot.fusion : robot.lidar;
            float front = src != null && src.Ready ? src.MinRangeInSector(0f, 30f * Mathf.Deg2Rad) : 99f;
            float left = src != null && src.Ready ? src.MinRangeInSector(60f * Mathf.Deg2Rad, 30f * Mathf.Deg2Rad) : 99f;
            float right = src != null && src.Ready ? src.MinRangeInSector(-60f * Mathf.Deg2Rad, 30f * Mathf.Deg2Rad) : 99f;
            float dt = 1f / fps * Time.timeScale;
            if (front < 1.1f)
            {
                // 앞이 막힘: 잠깐 기다렸다가(사람이 지나가길) 안 비키면 넓은 쪽으로 돌아서 감
                manualBlocked += dt;
                if (manualBlocked > 1.8f)
                {
                    if (manualTurnSign == 0) manualTurnSign = left > right ? -1 : 1;
                    keys.Add(manualTurnSign < 0 ? KeyCode.LeftArrow : KeyCode.RightArrow);
                }
                return;
            }
            if (front > 1.6f) { manualBlocked = 0f; manualTurnSign = 0; }
            if (err > 12f) keys.Add(KeyCode.RightArrow);
            else if (err < -12f) keys.Add(KeyCode.LeftArrow);
            if (Mathf.Abs(err) < 50f) keys.Add(KeyCode.UpArrow);
        }

        // ============================================================ 센서별 촬영
        enum SensorKind { None, FrontRgb, FrontDepth, RearCam, Lidar, Fusion }
        SensorKind vizKind = SensorKind.None;
        GameObject vizRoot;
        readonly List<LineRenderer> vizLines = new List<LineRenderer>();
        int vizUsed;
        Camera panelCam;
        RenderTexture panelRT;
        Texture2D depthImg;
        Color32[] depthPix;
        TourGroup tourGroup;
        GUIStyle panelStyle, panelSmall;
        int panelStyleH;

        void AddSensorShot(List<Shot> L, string sub, string name, string title, SensorKind kind)
        {
            L.Add(new Shot
            {
                name = name, sub = sub, width = 1920, height = 1080, seconds = 22f, timeScale = 1f, inset = false,
                title = title,
                setup = () =>
                {
                    ResetRobotAtDock();
                    int vi; FindExhibit(4, out vi);
                    Docent(vi, DocentTour.StageStart.MoveTo);
                    BeginSensorViz(kind);
                    statusFrac = 0.56f;
                    if (kind == SensorKind.Lidar && robot.lidar != null)
                    {
                        // 제목은 씬에 실제로 설정된 값으로 (README 의 TG15 예시값과 다를 수 있음)
                        var l = robot.lidar;
                        float span = l.maxAngleDeg - l.minAngleDeg;
                        this.title = "센서 ④ 2D LiDAR (높이 " + l.height.ToString("0.##") + " m, " + (span >= 359f ? "360°" : l.minAngleDeg.ToString("F0") + "°~+" + l.maxAngleDeg.ToString("F0") + "°") +
                                     ", 최대 " + l.maxRange.ToString("0.#") + " m, " + (l.updateHz > 0f ? l.updateHz.ToString("F0") + " Hz" : "매 프레임") + ", " + l.rayCount + " 빔) · 주변 거리";
                    }
                    if (kind == SensorKind.Lidar || kind == SensorKind.Fusion) Chase(-3.6f, 5.2f, 0f, 1.2f);
                    else if (kind == SensorKind.RearCam) ChaseFront(4.2f, 2.9f, 0.6f);
                    else Chase(-3.0f, 2.7f, 1.4f, 3.2f);
                },
                gui = DrawSensorPanel,
                cleanup = EndSensorViz,
                stills = new[] { 9f },
                stillName = t => name,
            });
        }

        /// <summary>로봇 앞 ahead m, 높이 up m, 옆 side m 에서 로봇(과 그 뒤)을 봄 — 후면 카메라용</summary>
        void ChaseFront(float ahead, float up, float side)
        {
            wantPos = () => robot.transform.position + robot.transform.forward * ahead + robot.transform.right * side + Vector3.up * up;
            wantLook = () => robot.transform.position - robot.transform.forward * 2.0f + Vector3.up * 0.8f;
            camK = 0.06f;
        }

        void BeginSensorViz(SensorKind k)
        {
            EndSensorViz();
            vizKind = k;
            tourGroup = SceneQuery.FindFirst<TourGroup>();
            vizRoot = new GameObject("CaptureSensorViz");
            cam.rect = new Rect(0f, 0f, 0.56f, 1f);
            cam.fieldOfView = 58f;
            if (k == SensorKind.FrontRgb || k == SensorKind.RearCam)
            {
                Transform mount = k == SensorKind.FrontRgb ? (robot.cameraView != null ? robot.cameraView.transform : null) : (robot.rearDetector != null ? robot.rearDetector.transform : null);
                if (mount != null)
                {
                    var go = new GameObject("CapturePanelCam");
                    go.transform.SetParent(mount, false);
                    panelCam = go.AddComponent<Camera>();
                    if (k == SensorKind.FrontRgb && robot.cameraView != null && robot.cameraView.Cam != null) panelCam.CopyFrom(robot.cameraView.Cam);
                    panelCam.transform.localPosition = Vector3.zero; panelCam.transform.localRotation = Quaternion.identity;
                    panelRT = new RenderTexture(1024, 768, 24) { antiAliasing = 4, name = "CapturePanelRT" };
                    panelCam.targetTexture = panelRT;
                    panelCam.aspect = 4f / 3f;
                    panelCam.rect = new Rect(0f, 0f, 1f, 1f);
                    panelCam.nearClipPlane = 0.05f; panelCam.farClipPlane = 80f;
                    panelCam.depth = -20f;
                    if (k == SensorKind.FrontRgb) panelCam.fieldOfView = robot.cameraView != null ? robot.cameraView.verticalFov : 49f;
                    else
                    {
                        // URDF 의 torso_back_camera_pose_frame 은 위로 크게 기울어 있어(인식은 수평 방향만 씀) 영상은 수평 카메라로 그림
                        go.transform.SetParent(null, false);
                        float hf = RearRenderHfov * 0.5f * Mathf.Deg2Rad;
                        panelCam.fieldOfView = 2f * Mathf.Atan(Mathf.Tan(hf) * 0.75f) * Mathf.Rad2Deg;
                        PoseRearCam();
                    }
                    var al = go.GetComponent<AudioListener>(); if (al != null) Destroy(al);
                }
            }
            if (k == SensorKind.FrontDepth)
            {
                depthImg = new Texture2D(176, 117, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
                depthPix = new Color32[depthImg.width * depthImg.height];
            }
        }

        float RearRenderHfov { get { return robot.rearDetector != null ? Mathf.Min(robot.rearDetector.hfovDeg, 130f) : 120f; } }

        /// <summary>후면 카메라 영상용: 인식기와 같은 수평 방향, 8° 아래를 봄</summary>
        void PoseRearCam()
        {
            if (panelCam == null || robot.rearDetector == null) return;
            var t = robot.rearDetector.transform;
            Vector3 f = NavMath.Flat(t.forward);
            if (f.sqrMagnitude < 1e-6f) f = -NavMath.Flat(robot.transform.forward);
            panelCam.transform.SetPositionAndRotation(t.position, Quaternion.LookRotation(f.normalized, Vector3.up) * Quaternion.Euler(8f, 0f, 0f));
        }

        void EndSensorViz()
        {
            vizKind = SensorKind.None;
            if (vizRoot != null) Destroy(vizRoot);
            vizRoot = null; vizLines.Clear();
            if (panelCam != null) Destroy(panelCam.gameObject);
            panelCam = null;
            if (panelRT != null) { panelRT.Release(); Destroy(panelRT); }
            panelRT = null;
            if (depthImg != null) Destroy(depthImg);
            depthImg = null;
            if (cam != null) cam.rect = baseRect;
        }

        LineRenderer NextLine(Color c, float w)
        {
            LineRenderer lr;
            if (vizUsed < vizLines.Count) lr = vizLines[vizUsed];
            else
            {
                lr = new GameObject("L").AddComponent<LineRenderer>();
                lr.transform.SetParent(vizRoot.transform, false);
                lr.useWorldSpace = true;
                lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; lr.receiveShadows = false;
                lr.numCapVertices = 0;
                vizLines.Add(lr);
            }
            vizUsed++;
            lr.enabled = true;
            lr.widthMultiplier = w;
            lr.loop = false;
            if (lr.sharedMaterial == null || lr.startColor != c) { lr.sharedMaterial = ARIMaterials.Unlit(c); lr.startColor = lr.endColor = c; }
            return lr;
        }

        void Seg(Vector3 a, Vector3 b, Color c, float w)
        {
            var lr = NextLine(c, w);
            lr.positionCount = 2; lr.SetPosition(0, a); lr.SetPosition(1, b);
        }

        void Frustum(Transform t, float hfovDeg, float vfovDeg, float len, Color c)
        {
            if (t == null) return;
            float th = Mathf.Tan(hfovDeg * 0.5f * Mathf.Deg2Rad), tv = Mathf.Tan(vfovDeg * 0.5f * Mathf.Deg2Rad);
            Vector3 o = t.position;
            var cs = new Vector3[4];
            int i = 0;
            foreach (var sx in new[] { -1f, 1f })
                foreach (var sy in new[] { -1f, 1f })
                {
                    Vector3 dir = t.TransformDirection(new Vector3(sx * th, sy * tv, 1f).normalized);
                    // 바닥 아래로 내려가면 바닥에서 끊음
                    float l = len;
                    if (dir.y < -1e-3f) l = Mathf.Min(l, (o.y - 0.01f) / -dir.y);
                    cs[i++] = o + dir * l;
                }
            for (int k = 0; k < 4; k++) Seg(o, cs[k], c, 0.018f);
            var lr = NextLine(c, 0.018f);
            lr.positionCount = 4; lr.loop = true;
            lr.SetPosition(0, cs[0]); lr.SetPosition(1, cs[1]); lr.SetPosition(2, cs[3]); lr.SetPosition(3, cs[2]);
        }

        static readonly Color CRgb = new Color(0.25f, 0.6f, 1f), CPerson = new Color(0.3f, 1f, 0.4f), CDepth = new Color(1f, 0.55f, 0.1f),
            CRear = new Color(0.75f, 0.45f, 1f), CLidarWall = new Color(0.92f, 0.95f, 1f), CLidarPerson = new Color(1f, 0.25f, 0.25f), CFusion = new Color(0.2f, 0.9f, 1f);

        void UpdateSensorViz()
        {
            if (vizRoot == null || robot == null) return;
            vizUsed = 0;
            switch (vizKind)
            {
                case SensorKind.FrontRgb:
                    if (robot.cameraView != null)
                    {
                        float vf = robot.cameraView.verticalFov, hf = 2f * Mathf.Atan(Mathf.Tan(vf * 0.5f * Mathf.Deg2Rad) * 4f / 3f) * Mathf.Rad2Deg;
                        Frustum(robot.cameraView.transform, hf, vf, 3.2f, CRgb);
                    }
                    if (robot.frontDetector != null)
                        foreach (var s in robot.frontDetector.Visible)
                            if (s.target != null) Seg(robot.frontDetector.transform.position, s.target.position + Vector3.up * 1.5f, CPerson, 0.02f);
                    break;
                case SensorKind.FrontDepth:
                    {
                        var dc = robot.frontDepth;
                        if (dc == null) break;
                        Frustum(dc.transform, dc.hfovDeg, dc.vfovDeg, 4.5f, CDepth);
                        if (dc.Ready)
                            for (int i = 0; i < dc.Points.Length; i++)
                                if (dc.Hit[i]) Seg(dc.Origin, dc.Points[i], new Color(1f, 0.8f, 0.2f), 0.012f);
                        UpdateDepthImage(dc);
                    }
                    break;
                case SensorKind.RearCam:
                    if (robot.rearDetector != null)
                    {
                        PoseRearCam();
                        float hf = RearRenderHfov, vf = 2f * Mathf.Atan(Mathf.Tan(hf * 0.5f * Mathf.Deg2Rad) * 0.75f) * Mathf.Rad2Deg;
                        if (panelCam != null) Frustum(panelCam.transform, hf, vf, 2.6f, CRear);
                        foreach (var s in robot.rearDetector.Visible)
                            if (s.target != null) Seg(robot.rearDetector.transform.position, s.target.position + Vector3.up * 1.5f, CPerson, 0.02f);
                    }
                    break;
                case SensorKind.Lidar:
                    {
                        var l = robot.lidar;
                        if (l == null || !l.Ready) break;
                        Vector3 o = l.SensorOrigin;
                        for (int i = 0; i < l.Points.Length; i++)
                        {
                            bool dyn = l.Dynamic != null && l.Dynamic[i];
                            if (!l.Hit[i]) { if (i % 3 == 0) Seg(o, l.Points[i], new Color(0.4f, 0.5f, 0.6f), 0.006f); continue; }
                            Seg(o, l.Points[i], dyn ? CLidarPerson : CLidarWall, dyn ? 0.016f : 0.01f);
                        }
                    }
                    break;
                case SensorKind.Fusion:
                    {
                        var f = robot.fusion;
                        var dc = robot.frontDepth;
                        var l = robot.lidar;
                        if (dc != null && dc.Ready)
                            for (int i = 0; i < dc.Points.Length; i++) if (dc.Hit[i]) Seg(dc.Origin, dc.Points[i], CDepth, 0.012f);
                        if (l != null && l.Ready)
                            for (int i = 0; i < l.Points.Length; i += 2) if (l.Hit[i]) Seg(l.SensorOrigin, l.Points[i], new Color(1f, 0.35f, 0.35f), 0.008f);
                        if (f != null && f.Ready)
                        {
                            var lr = NextLine(CFusion, 0.04f);
                            lr.positionCount = f.Points.Length; lr.loop = true;
                            for (int i = 0; i < f.Points.Length; i++) { Vector3 p = f.Points[i]; p.y = 0.05f; lr.SetPosition(i, p); }
                        }
                    }
                    break;
            }
            for (int i = vizUsed; i < vizLines.Count; i++) vizLines[i].enabled = false;
        }

        // 깊이 영상 (화면용 고해상도): 깊이 카메라 자세에서 레이를 격자로 쏘고 바닥 평면(y=0)도 계산
        void UpdateDepthImage(DepthCameraSensor dc)
        {
            if (depthImg == null) return;
            int W = depthImg.width, H = depthImg.height;
            float th = Mathf.Tan(dc.hfovDeg * 0.5f * Mathf.Deg2Rad), tv = Mathf.Tan(dc.vfovDeg * 0.5f * Mathf.Deg2Rad);
            Transform t = dc.transform;
            Vector3 o = t.position;
            int mask = dc.obstacleMask.value | dc.visitorMask.value;
            const float maxD = 6f;
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    Vector3 local = new Vector3(((x + 0.5f) / W * 2f - 1f) * th, ((y + 0.5f) / H * 2f - 1f) * tv, 1f);
                    Vector3 dir = t.TransformDirection(local);
                    float len = dir.magnitude; dir /= len;
                    float dist = float.PositiveInfinity;
                    if (dir.y < -1e-4f) dist = o.y / -dir.y;
                    RaycastHit hit;
                    if (Physics.Raycast(o + dir * dc.minDepth, dir, out hit, Mathf.Min(dist, maxD * len) , mask, QueryTriggerInteraction.Ignore))
                        if (!hit.transform.IsChildOf(robot.transform)) dist = Mathf.Min(dist, hit.distance + dc.minDepth);
                    float z = dist / len;   // 광축 방향 깊이
                    depthPix[y * W + x] = z > maxD || float.IsInfinity(z) ? new Color32(8, 8, 12, 255) : (Color32)Turbo(1f - Mathf.Clamp01((z - dc.minDepth) / (maxD - dc.minDepth)));
                }
            depthImg.SetPixels32(depthPix);
            depthImg.Apply(false);
        }

        static Color Turbo(float t)
        {
            t = Mathf.Clamp01(t);
            float r = 0.13572138f + t * (4.61539260f + t * (-42.66032258f + t * (132.13108234f + t * (-152.94239396f + t * 59.28637943f))));
            float g = 0.09140261f + t * (2.19418839f + t * (4.84296658f + t * (-14.18503333f + t * (4.27729857f + t * 2.82956604f))));
            float b = 0.10667330f + t * (12.64194608f + t * (-60.58204836f + t * (110.36276771f + t * (-89.90310912f + t * 27.34824973f))));
            return new Color(Mathf.Clamp01(r), Mathf.Clamp01(g), Mathf.Clamp01(b));
        }

        // ---------------------------------------------------------------- 오른쪽 센서 패널 (OnGUI)
        static void Fill(Rect r, Color c) { Color o = GUI.color; GUI.color = c; GUI.DrawTexture(r, Texture2D.whiteTexture); GUI.color = o; }
        static void Frame(Rect r, Color c, float t = 3f)
        {
            Fill(new Rect(r.x, r.y, r.width, t), c); Fill(new Rect(r.x, r.yMax - t, r.width, t), c);
            Fill(new Rect(r.x, r.y, t, r.height), c); Fill(new Rect(r.xMax - t, r.y, t, r.height), c);
        }
        static Color DistColor(float d) { return d < 0.5f ? new Color(1f, 0.2f, 0.2f) : d < 1.0f ? new Color(1f, 0.6f, 0.1f) : new Color(0.3f, 1f, 0.4f); }

        void EnsurePanelStyles()
        {
            if (panelStyle != null && panelStyleH == Screen.height) return;
            panelStyleH = Screen.height;
            var f = ARIFonts.Korean;
            panelStyle = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(Screen.height * 0.024f), richText = true, wordWrap = true };
            panelStyle.normal.textColor = Color.white;
            panelSmall = new GUIStyle(panelStyle) { fontSize = Mathf.RoundToInt(Screen.height * 0.018f) };
            if (f != null) { panelStyle.font = f; panelSmall.font = f; }
        }

        void DrawSensorPanel()
        {
            if (vizKind == SensorKind.None || robot == null) return;
            EnsurePanelStyles();
            float x0 = Screen.width * 0.56f, W = Screen.width - x0, m = Screen.height * 0.02f;
            Fill(new Rect(x0, 0, W, Screen.height), new Color(0.06f, 0.07f, 0.09f, 1f));
            Rect area = new Rect(x0 + m, Screen.height * 0.11f, W - 2 * m, Screen.height * 0.75f);
            switch (vizKind)
            {
                case SensorKind.FrontRgb: DrawCamPanel(area, robot.frontDetector, "정면 RGB 카메라 영상 (로봇 시점) + 인식 결과", true); break;
                case SensorKind.RearCam: DrawCamPanel(area, robot.rearDetector, "후면 카메라 영상 + 인식 결과", false); break;
                case SensorKind.FrontDepth: DrawDepthPanel(area); break;
                case SensorKind.Lidar: DrawPolar(area, robot.lidar, "2D LiDAR 스캔 (위에서 본 로봇 기준, 위 = 로봇 정면)", false); break;
                case SensorKind.Fusion: DrawPolar(area, robot.fusion, "융합 스캔 360° (위 = 로봇 정면)", true); break;
            }
        }

        void DrawCamPanel(Rect area, VisitorDetector det, string head, bool arts)
        {
            float h = Mathf.Min(area.height - 140f, area.width * 0.75f), w = h * 4f / 3f;
            Rect r = new Rect(area.x + (area.width - w) * 0.5f, area.y + 44f, w, h);
            GUI.Label(new Rect(area.x, area.y, area.width, 40f), "<b>" + head + "</b>", panelStyle);
            if (panelRT != null) GUI.DrawTexture(r, panelRT, ScaleMode.StretchToFill, false);
            int people = 0, members = 0, artN = 0;
            if (det != null && panelCam != null)
                foreach (var s in det.Visible)
                {
                    if (s.target == null) continue;
                    var cap = s.target.GetComponent<CapsuleCollider>();
                    float hgt = cap != null ? cap.height : 1.7f, rad = cap != null ? cap.radius + 0.05f : 0.3f;
                    Vector3 feet = s.target.position, right = panelCam.transform.right * rad;
                    Rect box;
                    if (!ProjectBox(panelCam, r, new[] { feet - right, feet + right, feet + Vector3.up * hgt - right, feet + Vector3.up * hgt + right }, out box)) continue;
                    people++;
                    bool member = tourGroup != null && tourGroup.IsMember(s.target);
                    if (member) members++;
                    Color c = DistColor(s.distance);
                    Frame(box, c);
                    PanelLabel(new Vector2(box.x, box.y), (member ? "참가자 " : "사람 ") + s.distance.ToString("F1") + " m", c, r);
                }
            if (arts && panelCam != null)
                foreach (var ex in SceneQuery.FindAll<Exhibit>())
                {
                    Vector3 v = ex.ArtCenter - panelCam.transform.position;
                    float dd = NavMath.Flat(v).magnitude;
                    if (dd > 8f) continue;
                    Vector3 vp = panelCam.WorldToViewportPoint(ex.ArtCenter);
                    if (vp.z <= 0f || vp.x < 0f || vp.x > 1f || vp.y < 0f || vp.y > 1f) continue;
                    RaycastHit hit;
                    if (Physics.Raycast(panelCam.transform.position, v.normalized, out hit, v.magnitude - 0.3f, SimLayers.ObstacleMask, QueryTriggerInteraction.Ignore) && !hit.transform.IsChildOf(ex.transform)) continue;
                    Vector3[] corners;
                    if (ex.IsFreeStanding)
                    {
                        Vector3 rr = ex.VisitorsRightDir * 0.6f, f = ex.FloorCenter, topP = ex.ArtCenter + Vector3.up * ex.artSize.y * 0.5f;
                        corners = new[] { f - rr, f + rr, new Vector3(f.x, topP.y, f.z) - rr, new Vector3(f.x, topP.y, f.z) + rr };
                    }
                    else
                    {
                        Vector3 rr = ex.VisitorsRightDir * ex.artSize.x * 0.5f, up = Vector3.up * ex.artSize.y * 0.5f, c = ex.ArtCenter;
                        corners = new[] { c - rr - up, c + rr - up, c - rr + up, c + rr + up };
                    }
                    Rect box;
                    if (!ProjectBox(panelCam, r, corners, out box)) continue;
                    artN++;
                    var col = new Color(0.3f, 0.85f, 1f);
                    Frame(box, col);
                    PanelLabel(new Vector2(box.x, box.yMax + 2f), "작품 " + ex.order + ". " + ex.titleKo + "  " + dd.ToString("F1") + " m", col, r, true);
                }
            string spec = det != null ? "시야 " + det.hfovDeg.ToString("F0") + "°" + (!arts && det.hfovDeg > RearRenderHfov + 0.5f ? " (화면은 가운데 " + RearRenderHfov.ToString("F0") + "°)" : "") + " · 인식 거리 " + det.maxDistance.ToString("F0") + " m" : "";
            string res = "인식: 사람 " + people + "명" + (members > 0 ? " (투어 참가자 " + members + ")" : "") + (arts ? " · 작품 " + artN + "점" : "");
            GUI.Label(new Rect(area.x, r.yMax + 10f, area.width, 160f), res + "\n<size=" + panelSmall.fontSize + ">" + spec + " · 초록 = 사람, 주황 = 1 m 안, 빨강 = 0.5 m 안" + (arts ? ", 하늘색 = 작품" : "") + "\n(실제 로봇의 딥러닝 인식을 '시야 + 가림 검사' 로 단순화)</size>", panelStyle);
        }

        void DrawDepthPanel(Rect area)
        {
            var dc = robot.frontDepth;
            GUI.Label(new Rect(area.x, area.y, area.width, 40f), "<b>깊이 영상 (가까움 빨강 → 멂 파랑, 6 m 이상 검정)</b>", panelStyle);
            if (dc == null) return;
            float w = area.width, h = w * (depthImg != null ? depthImg.height / (float)depthImg.width : 0.66f);
            h = Mathf.Min(h, area.height * 0.55f); w = h * (depthImg != null ? depthImg.width / (float)depthImg.height : 1.5f);
            Rect r = new Rect(area.x + (area.width - w) * 0.5f, area.y + 44f, w, h);
            if (depthImg != null) GUI.DrawTexture(r, depthImg, ScaleMode.StretchToFill, false);
            // 컬러바
            Rect bar = new Rect(r.x, r.yMax + 8f, r.width, 14f);
            for (int i = 0; i < 64; i++) Fill(new Rect(bar.x + bar.width * i / 64f, bar.y, bar.width / 64f + 1f, bar.height), Turbo(1f - i / 63f));
            GUI.Label(new Rect(bar.x, bar.yMax, 200f, 30f), dc.minDepth.ToString("F1") + " m", panelSmall);
            GUI.Label(new Rect(bar.xMax - 60f, bar.yMax, 80f, 30f), "6 m", panelSmall);
            // 센서 원래 출력 (64×16) + 스캔 변환
            float sy = bar.yMax + 34f;
            if (dc.DepthTexture != null)
            {
                float iw = area.width * 0.5f, ih = iw * dc.DepthTexture.height / dc.DepthTexture.width;
                GUI.Label(new Rect(area.x, sy, area.width, 30f), "시뮬레이션 센서 출력 " + dc.columns + "×" + dc.rows + " (열마다 가장 가까운 장애물 → 2D 스캔)", panelSmall);
                GUI.DrawTexture(new Rect(area.x, sy + 30f, iw, ih), dc.DepthTexture, ScaleMode.StretchToFill, false);
                // 2D 스캔: 열별 거리 막대
                Rect sc = new Rect(area.x + iw + 16f, sy + 30f, area.width - iw - 16f, Mathf.Max(ih, 60f));
                Fill(sc, new Color(0.12f, 0.13f, 0.16f));
                if (dc.Ready)
                {
                    int n = dc.Ranges.Length;
                    for (int i = 0; i < n; i++)
                    {
                        float v = dc.Hit[i] ? Mathf.Clamp01(dc.Ranges[i] / Mathf.Max(0.5f, dc.maxRange)) : 1f;
                        float bh = sc.height * v;
                        Fill(new Rect(sc.xMax - sc.width * (i + 1) / n, sc.yMax - bh, sc.width / n - 1f, bh), dc.Hit[i] ? CDepth : new Color(0.3f, 0.32f, 0.36f));
                    }
                }
                GUI.Label(new Rect(sc.x, sc.yMax + 2f, sc.width, 30f), "2D 스캔 (열별 거리, 주황 = 장애물)", panelSmall);
                sy += 30f + Mathf.Max(ih, 60f) + 34f;
            }
            string near = float.IsInfinity(dc.NearestObstacle) || dc.NearestObstacle <= 0f ? "-" : dc.NearestObstacle.ToString("F2") + " m";
            GUI.Label(new Rect(area.x, sy, area.width, 80f), "가장 가까운 장애물 " + near + " · 장애물 열 " + dc.ObstacleColumns + "/" + dc.columns +
                "\n<size=" + panelSmall.fontSize + ">시야 " + dc.hfovDeg.ToString("F0") + "°×" + dc.vfovDeg.ToString("F0") + "° · 아래로 기울어져 약 4 m 앞에서 바닥에 닿음 → 정면 탐지 약 4 m</size>", panelStyle);
        }

        void DrawPolar(Rect area, RangeScanSource src, string head, bool fusion)
        {
            GUI.Label(new Rect(area.x, area.y, area.width, 40f), "<b>" + head + "</b>", panelStyle);
            float size = Mathf.Min(area.width, area.height - 150f);
            Rect r = new Rect(area.x + (area.width - size) * 0.5f, area.y + 44f, size, size);
            Fill(r, new Color(0.03f, 0.04f, 0.06f));
            if (src == null || !src.Ready) { GUI.Label(r, "센서 없음", panelStyle); return; }
            float range = fusion ? 8f : 8f;
            Vector2 c = r.center;
            float scale = (size * 0.5f - 8f) / range;
            for (int k = 1; k <= 8; k++)
            {
                Color rc = k == 1 ? new Color(1f, 0.6f, 0.1f, 0.7f) : new Color(0.4f, 0.45f, 0.55f, 0.35f);
                PolarRing(c, k * scale, rc);
            }
            PolarRing(c, 0.5f * scale, new Color(1f, 0.25f, 0.25f, 0.9f));
            // 센서 시야 경계
            if (!fusion && src.Angles.Length > 1)
            {
                // 시야의 빈 곳(가장 큰 각도 틈)의 양 끝을 표시 — 각도는 ±180° 에서 넘어가므로 정렬 후 틈을 찾음
                var a = (float[])src.Angles.Clone();
                System.Array.Sort(a);
                float best = 0f, ga = 0f, gb = 0f;
                for (int i = 0; i < a.Length; i++)
                {
                    float x = a[i], y = i + 1 < a.Length ? a[i + 1] : a[0] + 2f * Mathf.PI;
                    if (y - x > best) { best = y - x; ga = x; gb = y; }
                }
                lidarGap = best > 5f * Mathf.Deg2Rad;
                if (lidarGap)
                {
                    SpokeLine(c, ga, range * scale, new Color(1f, 0.9f, 0.3f, 0.8f));
                    SpokeLine(c, gb, range * scale, new Color(1f, 0.9f, 0.3f, 0.8f));
                }
            }
            if (fusion && robot.frontDepth != null)
            {
                float hf = robot.frontDepth.hfovDeg * 0.5f * Mathf.Deg2Rad;
                SpokeLine(c, hf, range * scale, new Color(1f, 0.55f, 0.1f, 0.8f));
                SpokeLine(c, -hf, range * scale, new Color(1f, 0.55f, 0.1f, 0.8f));
            }
            float nearP = float.PositiveInfinity, nearS = float.PositiveInfinity;
            int hits = 0;
            for (int i = 0; i < src.Ranges.Length; i++)
            {
                if (!src.Hit[i]) continue;
                hits++;
                float a = src.Angles[i], d = src.Ranges[i];
                bool dyn = src.Dynamic != null && i < src.Dynamic.Length && src.Dynamic[i];
                if (dyn) nearP = Mathf.Min(nearP, d); else nearS = Mathf.Min(nearS, d);
                if (d > range) continue;
                Vector2 p = new Vector2(c.x - Mathf.Sin(a) * d * scale, c.y - Mathf.Cos(a) * d * scale);
                Color col = dyn ? CLidarPerson : fusion ? (Mathf.Abs(a) <= (robot.frontDepth != null ? robot.frontDepth.hfovDeg * 0.5f * Mathf.Deg2Rad : 0.76f) ? CDepth : CFusion) : CLidarWall;
                Fill(new Rect(p.x - 2.5f, p.y - 2.5f, 5f, 5f), col);
            }
            Fill(new Rect(c.x - 7f, c.y - 7f, 14f, 14f), new Color(0.3f, 0.7f, 1f));
            Fill(new Rect(c.x - 1.5f, c.y - 26f, 3f, 19f), new Color(0.3f, 0.7f, 1f));
            string legend = fusion
                ? "주황 = 정면 깊이 카메라 구간 (±" + (robot.frontDepth != null ? (robot.frontDepth.hfovDeg * 0.5f).ToString("F1") : "43.5") + "°) · 하늘색 = LiDAR 구간 · 빨강 = 사람\n링 1 m 간격 · 빨강 링 0.5 m 긴급 정지"
                : "흰색 = 벽·물체 · 빨강 = 사람" + (lidarGap ? " · 노란 선 = LiDAR 시야 끝 (빈 곳은 깊이 카메라 담당)" : " · 360° 전 방향") + "\n링 1 m 간격 · 빨강 링 0.5 m 긴급 정지 · 주황 링 1 m 주의";
            GUI.Label(new Rect(area.x, r.yMax + 8f, area.width, 140f),
                "맞은 점 " + hits + "/" + src.Ranges.Length + " · 가장 가까운 사람 " + (float.IsInfinity(nearP) ? "-" : nearP.ToString("F2") + " m") + " · 벽·물체 " + (float.IsInfinity(nearS) ? "-" : nearS.ToString("F2") + " m") +
                "\n<size=" + panelSmall.fontSize + ">" + legend + "</size>", panelStyle);
        }

        bool lidarGap;

        static void PolarRing(Vector2 c, float radius, Color col)
        {
            int n = Mathf.Clamp(Mathf.RoundToInt(radius * 0.6f), 24, 160);
            for (int k = 0; k < n; k++)
            {
                float t = k * 2f * Mathf.PI / n;
                Fill(new Rect(c.x + Mathf.Cos(t) * radius - 1f, c.y + Mathf.Sin(t) * radius - 1f, 2f, 2f), col);
            }
        }

        static void SpokeLine(Vector2 c, float a, float len, Color col)
        {
            int n = Mathf.Max(8, Mathf.RoundToInt(len / 6f));
            for (int k = 0; k < n; k++)
            {
                float d = len * k / n;
                Fill(new Rect(c.x - Mathf.Sin(a) * d - 1f, c.y - Mathf.Cos(a) * d - 1f, 2.5f, 2.5f), col);
            }
        }

        static bool ProjectBox(Camera cam, Rect panel, Vector3[] world, out Rect box)
        {
            float x0 = 1f, x1 = 0f, y0 = 1f, y1 = 0f; bool any = false;
            foreach (var w in world)
            {
                Vector3 vp = cam.WorldToViewportPoint(w);
                if (vp.z <= 0.05f) continue;
                any = true;
                x0 = Mathf.Min(x0, vp.x); x1 = Mathf.Max(x1, vp.x); y0 = Mathf.Min(y0, vp.y); y1 = Mathf.Max(y1, vp.y);
            }
            box = default(Rect);
            if (!any) return false;
            x0 = Mathf.Clamp01(x0); x1 = Mathf.Clamp01(x1); y0 = Mathf.Clamp01(y0); y1 = Mathf.Clamp01(y1);
            if (x1 - x0 < 0.005f || y1 - y0 < 0.005f) return false;
            box = new Rect(panel.x + x0 * panel.width, panel.y + (1f - y1) * panel.height, (x1 - x0) * panel.width, (y1 - y0) * panel.height);
            return true;
        }

        void PanelLabel(Vector2 at, string text, Color c, Rect clip, bool below = false)
        {
            Vector2 size = panelSmall.CalcSize(new GUIContent(text));
            float y = below ? at.y : at.y - size.y;
            var r = new Rect(Mathf.Clamp(at.x, clip.x, clip.xMax - size.x), Mathf.Clamp(y, clip.y, clip.yMax - size.y), size.x + 4f, size.y);
            Fill(r, new Color(0f, 0f, 0f, 0.65f));
            Color o = GUI.color; GUI.color = c;
            GUI.Label(new Rect(r.x + 2f, r.y, size.x, size.y), text, panelSmall);
            GUI.color = o;
        }

        // ---------------------------------------------------------------- LED (상태별 색 · 귀 LED 와 등 LED 가 함께 보이는 고정 시점, DCS 2026-11-30 예전엔 로봇 둘레를 돌았음)
        static readonly StatusLed.State[] LedStates = { StatusLed.State.Charging, StatusLed.State.Idle, StatusLed.State.Moving, StatusLed.State.Docent, StatusLed.State.Caution, StatusLed.State.Emergency };
        const float LedSeg = 4f;

        Shot LedShot(string sub)
        {
            // 긴급(빨강 깜빡임)은 켜진 순간을 잡도록 0.25 s 간격으로 두 장 더
            var stills = new float[LedStates.Length + 2];
            for (int i = 0; i < LedStates.Length; i++) stills[i] = i * LedSeg + 2.2f;
            stills[LedStates.Length] = (LedStates.Length - 1) * LedSeg + 2.45f;
            stills[LedStates.Length + 1] = (LedStates.Length - 1) * LedSeg + 2.7f;
            return new Shot
            {
                name = "sensor6_status_led", sub = sub, width = 1920, height = 1080, seconds = LedStates.Length * LedSeg, timeScale = 1f, inset = false,
                title = "센서 ⑥ 상태 LED (귀 LED 링 ×2 + 등 LED 링) · 상태별 색",
                setup = () =>
                {
                    ResetRobotAtDock();
                    Vector3 p = ExhibitionLayout.GatherRobotPosition;
                    robot.TeleportTo(p, ExhibitionLayout.GatherRobotRotation);
                    Physics.SyncTransforms();
                    robot.enabled = false;   // 상태 결정(DecideLed)을 잠시 끄고 이 촬영이 LED 를 직접 바꿈
                    if (robot.led != null) robot.led.Set(LedStates[0]);
                    // 왼쪽 뒤 45° 에서: 왼쪽 귀 LED 와 등 LED 가 한 화면에 (색이 바뀌는 것이 잘 보이게 고정)
                    Vector3 f0 = NavMath.Flat(robot.transform.forward).normalized;
                    Vector3 dir0 = Quaternion.Euler(0f, -135f, 0f) * f0;
                    Transform ear = robot.led != null ? NavMath.FindDeep(robot.transform, robot.led.leftEarFrame) : null;
                    Transform back = robot.led != null ? NavMath.FindDeep(robot.transform, robot.led.backFrame) : null;
                    Vector3 focus = ear != null && back != null ? Vector3.Lerp(ear.position, back.position, 0.5f) : p + Vector3.up * 1.3f;
                    Vector3 camAt = focus + dir0 * 1.45f + Vector3.up * 0.28f;
                    wantPos = () => camAt;
                    wantLook = () => focus;
                    camK = 1f;
                },
                tick = t =>
                {
                    int i = Mathf.Clamp(Mathf.FloorToInt(t / LedSeg), 0, LedStates.Length - 1);
                    if (robot.led != null) robot.led.Set(LedStates[i]);
                    var sb = new System.Text.StringBuilder();
                    for (int k = 0; k < LedStates.Length; k++)
                    {
                        string hex = ColorUtility.ToHtmlStringRGB(StatusLed.ColorOf(LedStates[k]));
                        if (LedStates[k] == StatusLed.State.Idle) hex = "8899AA";
                        string lab = StatusLed.LabelOf(LedStates[k]);
                        sb.Append(k == i ? "<b><color=#" + hex + ">● " + lab + "</color></b>" : "<color=#777777>○ " + lab + "</color>");
                        if (k < LedStates.Length - 1) sb.Append("   ");
                    }
                    status = sb.ToString();
                },
                stills = stills,
                stillName = t => "sensor6_status_led_" + (Mathf.FloorToInt(t / LedSeg) + 1) + "_" + LedStates[Mathf.Clamp(Mathf.FloorToInt(t / LedSeg), 0, LedStates.Length - 1)] + (t % LedSeg > 2.3f ? "_" + Mathf.RoundToInt(t * 100f) : ""),
                cleanup = () => { robot.enabled = true; },
            };
        }
    }
}
