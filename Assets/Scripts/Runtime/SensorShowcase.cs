// ARI Unity Lab - SensorShowcase: 센서 소개 모드 (키 4, 2026-11-25 → DCS 2026-11-30 개편)
//   [4] 를 누르면 "아리(ARI)의 센서" 전체 보기 화면에서 멈춰 있다 (자동으로 넘어가지 않음, 카메라도 고정).
//   [1]~[6] 센서 번호를 누르면 그 센서를 쓰는 상황(시나리오)을 실제로 돌리면서 보여 준다.
//     1 정면 RGB 카메라  → 상황 ① 다음 작품 앞 혼잡 → 사람 수를 세고 다음 작품 먼저
//     2 RGB-D 깊이 카메라 → 이동 중 앞쪽 바닥~가슴 높이를 3D 로 보고 LiDAR 와 합쳐 길 찾기 (조각상 다이)
//     3 후면 카메라      → 이동 중 뒤에 참가자가 따라오는지 세고, 뒤처지면 기다림
//     4 2D LiDAR         → 상황 ③ 관람객 돌진 → 접근 속도로 판단해 0.5 m 전에 긴급 정지
//     5 LED              → 상황 ② 해설 끝 · 주변 붐빔 → 주황/초록 깜빡이며 길 요청 → 초록(이동)
//     6 터치스크린       → 집결 → 화면 인사 → 참가자가 손가락으로 "출발" 버튼을 누름 → 출발
//   화면: 오른쪽 카드 = [센서 설명] + [시나리오 설명 · 지금 단계 강조] + [지금 센서가 하는 일(실시간 값)]
//         3D = 그 센서의 시야(부채꼴 · 사각뿔) · 스캔 점 · 안전 거리 링, 화면 위 = 인식한 사람 상자 · LED 빛 · 터치 지점
//         시점 = 센서마다 작동이 잘 보이는 자리에 고정 (로봇을 따라가지만 주위를 빙글빙글 돌지 않음)
//   키 (센서 소개 중에는 다른 숫자 키 기능이 잠시 꺼짐)
//     [1]~[6] 센서별 시나리오 · [0] 전체 보기 · [Space] 시나리오 처음부터 · [Tab]/[Shift+Tab] 다음/이전 센서 · [Esc] 끝
//     ※ [4] 는 센서 소개 안에서는 "4. 2D LiDAR" 이므로, 끝낼 때는 [Esc]
//   Play 하면 씬에 자동으로 붙는다 (씬 수정 없음). 켜는 동안 FollowCamera 는 잠시 꺼지고, 끄면 원래 시점으로 돌아간다.
using System.Collections.Generic;
using UnityEngine;

namespace ARILab
{
    public class SensorShowcase : MonoBehaviour
    {
        public static bool Active { get; private set; }
        /// <summary>영상 촬영(CaptureDirector) 중: 빨리 감기 · 아래 키 안내 줄 끄기</summary>
        public static bool CaptureMode;
        /// <summary>촬영 중에도 아래 키 안내 줄을 보임 (화면별 영상: 앱 화면 그대로, 2026-12-01)</summary>
        public static bool CaptureShowHint;
        public static SensorShowcase Instance { get; private set; }

        [Tooltip("카메라 이동 부드러움 (클수록 빨리 따라감)")] public float cameraSmooth = 3.5f;
        [Tooltip("로봇이 돌 때 카메라가 따라 도는 속도 (작을수록 천천히)")] public float yawFollow = 2.0f;
        [Tooltip("전체 보기: 로봇 정면에서 몇 도 옆에서 볼지")] public float overviewAngle = 32f;

        // ------------------------------------------------------------ 자동으로 씬에 붙이기
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (SceneQuery.FindFirst<ScenarioSelector>() == null) return;
            if (SceneQuery.FindFirst<SensorShowcase>() != null) return;
            new GameObject("SensorShowcase (센서 소개, 키 4)").AddComponent<SensorShowcase>();
        }

        enum Viz { FrontRgb, Depth, Rear, Lidar, Led, Screen }

        class Item
        {
            public string name, spec, role;
            public Color color;
            public Viz viz;
            public float hfov, vfov, range;
            public System.Func<Transform> anchor;
            // 시나리오
            public string scTitle, scSetting;
            public string[] steps;
            public System.Func<int> phase;          // 지금 단계 (-1 = 모름) — 앞으로만 진행
            public bool cyclic;                     // 같은 일이 되풀이되는 시나리오 (돌진 3번): 단계를 그대로 따라감
            public System.Action start;
            public System.Func<string> how;         // 지금 센서가 하는 일 (여러 줄)
            public Vector3 cam, look;               // 로봇 기준 (오른쪽, 위, 앞) m
        }

        ScenarioSelector selector;
        RobotController robot;
        FollowCamera fc;
        bool fcWasEnabled;
        FollowCamera.Mode fcMode;
        bool hudMinimalWas, hudHintWas, sensorViewWas, linesWas;
        float userTimeScale = 1f; bool fastForward;   // 터치스크린 시나리오: 참가자가 모이는 동안만 빨리 감기
        Camera cam;
        readonly List<Item> items = new List<Item>();
        int index = -1;                       // -1 = 전체 보기
        int phase;                            // 지금 시나리오 단계
        float lastEmergency = -100f;
        float stageTime;
        bool startedScenario;                 // 이 화면이 시나리오를 시작했는지 (끝낼 때 멈춤)
        int snapFrames;                       // 시나리오 시작 직후 카메라를 바로 그 자리로
        float camYaw; bool camYawInit;
        int camSide = 1; float sideTimer;      // 카메라를 로봇 오른쪽(+1)/왼쪽(-1) 중 트인 쪽에
        SensorVizKit kit;

        // GUI
        GUIStyle titleStyle, bodyStyle, smallStyle, tagStyle, hintStyle, keyStyle, subStyle;
        int styleH = -1;

        void Awake() { Instance = this; }

        // ------------------------------------------------------------ 촬영용 (CaptureDirector)
        public int ItemCount { get { if (items.Count == 0 && robot == null) return 6; return items.Count; } }
        public int CurrentPhase { get { return phase; } }
        public int StepCount { get { return index >= 0 && index < items.Count ? items[index].steps.Length : 0; } }
        public float StageTime { get { return stageTime; } }
        public string ItemName(int i) { return i >= 0 && i < items.Count ? items[i].name : ""; }
        /// <summary>센서 소개를 켜고 i 번(0부터) 시나리오 시작</summary>
        public void CaptureGo(int i) { if (!Active) Enter(); if (Active) Go(i); }
        public void CaptureExit() { if (Active) Exit(); }

        // ============================================================ 입력
        void Update()
        {
            if (!Active)
            {
                if (InputCompat.Down(KeyCode.Alpha4)) Enter();
                return;
            }
            if (robot == null || cam == null) { Exit(); return; }
            if (InputCompat.Down(KeyCode.Escape)) { Exit(); return; }
            for (int i = 0; i < 6; i++)
                if (InputCompat.Down(KeyCode.Alpha1 + i) || InputCompat.Down(KeyCode.Keypad1 + i)) Go(i);
            if (InputCompat.Down(KeyCode.Alpha0) || InputCompat.Down(KeyCode.Keypad0) || InputCompat.Down(KeyCode.Backspace)) Go(-1);
            bool shift = InputCompat.Held(KeyCode.LeftShift) || InputCompat.Held(KeyCode.RightShift);
            if (InputCompat.Down(KeyCode.Tab)) Go(shift ? (index <= 0 ? items.Count - 1 : index - 1) : (index + 1) % items.Count);
            if (InputCompat.Down(KeyCode.Space) && index >= 0) Go(index);
            stageTime += CaptureMode ? Time.deltaTime : Time.unscaledDeltaTime;   // 촬영 중엔 영상 시간
            if (index >= 0)
            {
                var cur = items[index];
                int p = cur.phase != null ? cur.phase() : -1;
                if (p > phase || (cur.cyclic && p >= 0)) phase = Mathf.Min(p, cur.steps.Length - 1);
                var nv = Nav;
                if (nv != null && nv.EmergencyActive) lastEmergency = Time.time;
            }
            // 터치스크린: 참가자가 집결 구역까지 걸어오는 동안(1단계)은 ×4 로 넘기고, 화면 인사부터는 원래 속도
            SetFastForward(!CaptureMode && index >= 0 && items[index].viz == Viz.Screen && phase == 0 && DocentAt(DocentTour.Step.Gather));
        }

        void SetFastForward(bool on)
        {
            if (on == fastForward) return;
            if (on) { userTimeScale = Time.timeScale; Time.timeScale = Mathf.Max(Time.timeScale, 4f); }
            else Time.timeScale = userTimeScale;
            fastForward = on;
        }

        void Go(int i)
        {
            SetFastForward(false);
            index = Mathf.Clamp(i, -1, items.Count - 1);
            stageTime = 0f; phase = 0; camSide = 1;
            if (index < 0)
            {
                if (startedScenario) { selector.StopScenario(); startedScenario = false; }
                return;
            }
            var it = items[index];
            it.start();
            startedScenario = true;
            snapFrames = 3; camYawInit = false;
            Debug.Log("[센서 소개] " + (index + 1) + ". " + it.name + " — " + it.scTitle);
        }

        // ============================================================ 켜기 · 끄기
        void Enter()
        {
            selector = SceneQuery.FindFirst<ScenarioSelector>();
            robot = selector != null && selector.Active != null ? selector.Active : SceneQuery.FindFirst<RobotController>();
            cam = Camera.main;
            if (robot == null || cam == null || selector == null) { Debug.LogWarning("[센서 소개] 로봇 · 카메라 · ScenarioSelector 가 없습니다"); return; }
            fc = cam.GetComponent<FollowCamera>();
            if (fc != null) { fcWasEnabled = fc.enabled; fcMode = fc.mode; fc.enabled = false; }
            hudMinimalWas = SimHUD.CaptureMinimal; hudHintWas = SimHUD.HideHint; sensorViewWas = SensorView.Show;
            SimHUD.CaptureMinimal = true; SimHUD.HideHint = true; SensorView.Show = false;
            linesWas = ARINavigator.ShowLines; ARINavigator.ShowLines = false;   // 바닥 경로선은 센서 표시를 가리므로 잠시 숨김
            BuildItems();
            kit = new SensorVizKit("SensorShowcase_Viz");
            Active = true; startedScenario = false; camYawInit = false; snapFrames = 0;
            index = -1; phase = 0; stageTime = 0f;
            Debug.Log("[센서 소개] " + robot.robotName + " 센서 소개 ([1]~[6] 센서별 시나리오 · [0] 전체 · [Esc] 끝)");
        }

        void Exit()
        {
            Active = false;
            if (startedScenario && selector != null) selector.StopScenario();
            startedScenario = false;
            if (kit != null) kit.Destroy();
            kit = null;
            SimHUD.CaptureMinimal = hudMinimalWas; SimHUD.HideHint = hudHintWas; SensorView.Show = sensorViewWas;
            ARINavigator.ShowLines = linesWas;
            SetFastForward(false);
            if (fc != null)
            {
                fc.enabled = fcWasEnabled;
                // 지금 카메라 자리에서 원래 시점으로 이어지게 (같은 모드면 SetMode 가 무시하므로 한 번 바꿨다가 돌아감)
                fc.SetMode(fcMode == FollowCamera.Mode.Free ? FollowCamera.Mode.Follow : FollowCamera.Mode.Free);
                fc.SetMode(fcMode);
            }
            Debug.Log("[센서 소개] 끝");
        }

        void OnDisable() { if (Active) Exit(); }

        // ============================================================ 시나리오 시작 도우미
        void ResetRobot()
        {
            selector.StopScenario();
            robot.EmergencyLatched = false;
            robot.ScenarioLed = StatusLed.State.Off;
            robot.battery = 100f;
            robot.ReturnToDock();
            Physics.SyncTransforms();
        }

        void StartSituation(SituationScenario.Situation s)
        {
            ResetRobot();
            if (selector.situation == null) return;
            selector.situation.current = s;
            selector.StartSituation();
        }

        void StartStaged(int exhibitOrder, DocentTour.StageStart start)
        {
            ResetRobot();
            if (selector.docent == null) return;
            var l = SceneQuery.FindAll<Exhibit>();
            l.Sort((a, b) => a.TourRank.CompareTo(b.TourRank));
            int vi = 0;
            for (int i = 0; i < l.Count; i++) if (l[i].order == exhibitOrder) vi = i;
            selector.StartDocent();
            selector.docent.BeginStaged(selector.ScenarioRobot != null ? selector.ScenarioRobot : robot, vi, start, 3);
        }

        DocentTour Docent { get { return selector != null ? selector.docent : null; } }
        ARINavigator Nav { get { return robot != null ? robot.GetComponent<ARINavigator>() : null; } }
        bool DocentAt(DocentTour.Step s) { var d = Docent; return d != null && d.Running && d.CurrentStep == s; }
        string Ann { get { var d = Docent; return d != null && d.Running ? d.AnnouncementLine ?? "" : ""; } }

        static string Dist(float d) { return float.IsInfinity(d) || d > 50f ? "-" : d.ToString("F2") + " m"; }

        // ============================================================ 센서 목록
        Transform Find(string n, Transform fallback) { var t = robot != null ? NavMath.FindDeep(robot.transform, n) : null; return t != null ? t : fallback; }

        void BuildItems()
        {
            items.Clear();
            var r = robot;
            Transform head = r.frontDetector != null ? r.frontDetector.transform : Find("head_front_camera_link", r.transform);
            Transform depth = r.frontDepth != null ? r.frontDepth.transform : Find("torso_front_camera_link", r.transform);
            Transform rear = r.rearDetector != null ? r.rearDetector.transform : Find("torso_back_camera_pose_frame", r.transform);
            Transform lidar = r.lidar != null ? r.lidar.transform : r.transform;
            Transform ear = Find(r.led != null ? r.led.leftEarFrame : "ear_led_left_frame", head);
            Transform scr = Find("torso_touchscreen_display_link", depth);

            items.Add(new Item
            {
                name = "정면 RGB 카메라", spec = "머리 · 시야 62° · 8 m", color = new Color(0.30f, 0.80f, 1f),
                role = "사람과 작품을 알아봄. 모인 인원을 세고, 가려는 작품 앞이 붐비는지 판단하고, 해설할 때 관람객 쪽으로 몸과 고개를 돌림",
                viz = Viz.FrontRgb, hfov = 62f, vfov = 46f, range = 8f, anchor = () => head,
                scTitle = "작품 앞 혼잡 → 다음 작품 먼저 안내", scSetting = "다음 작품(대형 벽화) 앞에 관람객 13명이 몰려 있습니다.",
                steps = new[] { "아리가 투어 참가자와 다음 작품으로 이동", "정면 카메라로 작품 앞 사람 수를 셈 (5명 이상이면 혼잡)", "혼잡 → 음성 · 화면 · 주황 LED 로 알림", "그 작품을 건너뛰고 다음 작품으로 길을 다시 계획" },
                start = () => StartSituation(SituationScenario.Situation.CrowdedSkip),
                phase = () =>
                {
                    if (Ann.Contains(RobotVoice.CrowdSkipText)) return 2;
                    if (phase >= 2 && DocentAt(DocentTour.Step.Move)) return 3;
                    if (DocentAt(DocentTour.Step.Move) && r.frontDetector != null && r.frontDetector.VisibleCount >= 3) return 1;
                    return DocentAt(DocentTour.Step.Move) ? 0 : -1;
                },
                how = () =>
                {
                    int n = r.frontDetector != null ? r.frontDetector.VisibleCount : 0;
                    var d = Docent;
                    string s = "카메라 시야(62° · 8 m) 안에 사람 <b>" + n + "명</b> → 화면에 상자로 표시";
                    if (d != null && d.LastCrowdCount > 0) s += "\n작품 앞 혼잡 판단: <b>" + d.LastCrowdCount + "명</b> (기준 5명 이상)";
                    return s;
                },
                cam = new Vector3(1.1f, 2.5f, -2.7f), look = new Vector3(0f, 1.0f, 3.6f),
            });
            items.Add(new Item
            {
                name = "RGB-D 깊이 카메라 (D435i)", spec = "가슴 · 시야 87° × 58° · 6 m", color = new Color(0.62f, 0.55f, 1f),
                role = "앞쪽을 3D 거리로 봄. LiDAR(바닥 30 cm 높이 한 줄)가 못 보는 다이 모서리 · 테이블처럼 높이가 다른 장애물까지 함께 잡음",
                viz = Viz.Depth, hfov = 87f, vfov = 58f, range = 6f, anchor = () => depth,
                scTitle = "이동 중 높이가 다른 장애물까지 3D 로 보기", scSetting = "아리가 다이 위 조각상 쪽으로 이동합니다.",
                steps = new[] { "아리가 다음 작품(조각상)으로 이동", "깊이 카메라가 앞쪽 바닥~가슴 높이를 거리로 측정 (보라 점)", "LiDAR 스캔(흰 선)과 합쳐 한 장의 장애물 지도로", "합친 스캔으로 길 찾기 · 장애물 피하기" },
                start = () => StartStaged(5, DocentTour.StageStart.MoveTo),
                phase = () =>
                {
                    if (!DocentAt(DocentTour.Step.Move) && !DocentAt(DocentTour.Step.Align)) return -1;
                    var n = Nav;
                    if (n != null && (n.ApfActive || n.CurrentPhase == ARINavigator.Phase.BoundaryFollow || n.CurrentPhase == ARINavigator.Phase.Detour)) return 3;
                    if (r.frontDepth != null && r.frontDepth.Ready && r.frontDepth.MinRange < r.frontDepth.maxRange - 0.05f) return stageTime > 6f ? 2 : 1;
                    return stageTime > 2f ? 1 : 0;
                },
                how = () =>
                {
                    string s = "";
                    if (r.frontDepth != null && r.frontDepth.Ready) s += "깊이 카메라: 앞 장애물까지 <b>" + Dist(r.frontDepth.MinRange) + "</b> (보라 점)";
                    if (r.lidar != null && r.lidar.Ready) s += "\nLiDAR: 가장 가까운 물체 <b>" + Dist(r.lidar.MinRange) + "</b> (흰 선)";
                    var d = Docent;
                    if (d != null && !string.IsNullOrEmpty(d.MotionInfo)) s += "\n<color=#9AD8FF>이동: " + d.MotionInfo + "</color>";
                    return s;
                },
                cam = new Vector3(2.5f, 2.4f, -0.9f), look = new Vector3(0f, 0.45f, 1.3f),
            });
            items.Add(new Item
            {
                name = "후면 카메라 (T265)", spec = "등 · 시야 163° · 8 m", color = new Color(1f, 0.75f, 0.25f),
                role = "뒤를 봄. 투어 참가자가 잘 따라오는지 세고, 도크 표식을 보며 후진으로 충전 도크에 결합",
                viz = Viz.Rear, hfov = 163f, vfov = 100f, range = 8f, anchor = () => rear,
                scTitle = "이동 중 참가자가 따라오는지 확인", scSetting = "아리가 참가자 3명과 다음 작품으로 이동합니다.",
                steps = new[] { "아리가 참가자와 함께 다음 작품으로 이동", "후면 카메라(163°)로 뒤에 따라오는 사람을 셈", "참가자가 뒤처지면 멈춰서 기다림", "다 따라오면 다시 출발 → 작품 도착" },
                start = () => StartStaged(4, DocentTour.StageStart.MoveTo),
                phase = () =>
                {
                    var n = Nav;
                    bool waiting = n != null && n.CurrentPhase == ARINavigator.Phase.WaitGroup;
                    if (waiting) return 2;
                    if (phase >= 2) return 3;
                    if (DocentAt(DocentTour.Step.Align) || DocentAt(DocentTour.Step.Explain)) return 3;
                    if (DocentAt(DocentTour.Step.Move) && r.rearDetector != null && r.rearDetector.VisibleCount > 0) return 1;
                    return DocentAt(DocentTour.Step.Move) ? 0 : -1;
                },
                how = () =>
                {
                    int n = r.rearDetector != null ? r.rearDetector.VisibleCount : 0;
                    var d = Docent;
                    int tour = d != null && d.Group != null ? d.Group.Count : 0;
                    var nav = Nav;
                    string s = "뒤에 보이는 사람 <b>" + n + "명</b>" + (tour > 0 ? " (투어 참가자 " + tour + "명)" : "");
                    if (nav != null && nav.CurrentPhase == ARINavigator.Phase.WaitGroup) s += "\n<color=#FFD27F>참가자를 기다리는 중</color>";
                    return s;
                },
                cam = new Vector3(0.9f, 2.7f, 3.7f), look = new Vector3(0f, 0.8f, -2.2f),
            });
            items.Add(new Item
            {
                name = "2D LiDAR", spec = "바닥 0.3 m 높이 · 360° · 5 m · 10 Hz", color = new Color(1f, 0.35f, 0.35f),
                role = "주변 360°의 벽 · 사람까지 거리를 잼. 사람이 1.5 m 안이면 피하고(APF), 1.0 m 주의, 0.5 m 안이면 긴급 정지",
                viz = Viz.Lidar, hfov = 360f, range = 5f, anchor = () => lidar,
                scTitle = "관람객이 갑자기 달려옴 → 긴급 정지", scSetting = "아리가 이동하는 앞쪽에서 관람객이 2.6 m/s 로 달려옵니다 (3번 반복).",
                steps = new[] { "아리가 다음 작품(조각상)으로 이동", "관람객이 앞에서 빠르게 다가옴", "LiDAR 거리 변화로 다가오는 속도 계산 → 돌진 판단", "0.5 m 전에 긴급 정지 (빨강 LED · 음성 · 화면)", "사람이 물러나면 다시 이동" },
                start = () => StartSituation(SituationScenario.Situation.RushStop),
                cyclic = true,
                phase = () =>
                {
                    var n = Nav;
                    if (n == null) return -1;
                    if (n.EmergencyActive) return 3;
                    if (n.RushDetected) return 2;
                    if (Time.time - lastEmergency < 4f) return 4;
                    if (n.PersonApproachSpeed > 0.8f && n.NearestPersonFront < 4f) return 1;
                    return DocentAt(DocentTour.Step.Move) ? 0 : -1;
                },
                how = () =>
                {
                    var n = Nav;
                    string s = "가장 가까운 사람 <b>" + Dist(r.NearestPerson) + "</b>";
                    if (n != null && n.PersonApproachSpeed > 0.05f) s += " · 다가오는 속도 <b>" + n.PersonApproachSpeed.ToString("F1") + " m/s</b>";
                    s += "\n<color=#ff5a5a>● 0.5 m 긴급 정지</color>  <color=#ff9a1a>● 1.0 m 주의</color>  <color=#ffe14d>● 1.5 m 회피 시작</color>";
                    if (n != null && n.EmergencyActive) s += "\n<color=#ff6b6b><b>긴급 정지 중</b> — " + n.EmergencyReason + "</color>";
                    else if (n != null && n.RushDetected) s += "\n<color=#ffb347><b>돌진 감지</b></color>";
                    return s;
                },
                cam = new Vector3(2.4f, 5.0f, -3.4f), look = new Vector3(0f, 0.2f, 1.6f),
            });
            items.Add(new Item
            {
                name = "LED (귀 2 · 등 1)", spec = "출력 · 상태를 색으로", color = new Color(0.35f, 1f, 0.45f),
                role = "멀리서도 아리 상태를 알 수 있게 색으로 보여 줌: 이동 초록 · 해설 흰색 · 주의 주황 · 긴급 빨강 깜빡임 · 충전 파랑",
                viz = Viz.Led, anchor = () => ear,
                scTitle = "해설 끝 · 주변이 붐빔 → LED 로 길 요청", scSetting = "해설하는 동안 아리 둘레와 가려는 쪽에 관람객 11명이 몰립니다.",
                steps = new[] { "해설 중 — LED 흰색 (해설)", "해설이 끝났는데 주변이 붐빔 (LiDAR · 카메라로 감지)", "\"길을 비켜 주세요\" + LED 주황 · 초록 번갈아 깜빡임", "길이 열리면 출발 — LED 초록 (이동)" },
                start = () => StartSituation(SituationScenario.Situation.MoveOnNotice),
                phase = () =>
                {
                    var d = Docent;
                    if (d == null || !d.Running) return -1;
                    if (d.CurrentStep == DocentTour.Step.Move) return 3;
                    if (Ann.Contains(RobotVoice.MoveOnText)) return 2;
                    if (d.DepartNoticeActive) return 1;
                    return d.CurrentStep == DocentTour.Step.Explain ? 0 : -1;
                },
                how = () =>
                {
                    if (r.led == null) return "";
                    string s = "지금 LED: <color=#" + ColorUtility.ToHtmlStringRGB(LedShown(r.led)) + "><b>● " + StatusLed.LabelOf(r.led.Current) + "</b></color>\n";
                    StatusLed.State[] all = { StatusLed.State.Charging, StatusLed.State.Moving, StatusLed.State.Docent, StatusLed.State.Caution, StatusLed.State.Emergency };
                    foreach (var st in all)
                    {
                        string hex = ColorUtility.ToHtmlStringRGB(StatusLed.ColorOf(st));
                        s += st == r.led.Current ? "<color=#" + hex + "><b>● " + StatusLed.LabelOf(st) + "</b></color>  " : "<color=#" + hex + "88>○ " + StatusLed.LabelOf(st) + "</color>  ";
                    }
                    return s;
                },
                cam = new Vector3(-2.0f, 2.6f, 0.35f), look = new Vector3(0f, 1.28f, 0.05f),
            });
            items.Add(new Item
            {
                name = "터치스크린 10.1\"", spec = "가슴 · 출력 + 입력(터치)", color = new Color(0.85f, 0.55f, 1f),
                role = "단계마다 안내 화면 · 해설 영상과 수어 · 출발 버튼 · 질문 · 만족도 설문. 관람객이 손가락으로 직접 누름",
                viz = Viz.Screen, anchor = () => scr,
                scTitle = "집결 → 화면 인사 → \"출발\" 버튼 누르기", scSetting = "사전 신청한 참가자 3명이 집결 구역으로 모입니다.",
                steps = new[] { "참가자가 집결 구역으로 모임 (아리가 카메라로 인원 확인)", "화면에 인사와 \"출발\" 버튼", "참가자 한 명이 화면 앞으로 와서 손가락으로 버튼을 누름", "버튼 입력 → 투어 출발" },
                start = () => StartStaged(1, DocentTour.StageStart.Gather),
                phase = () =>
                {
                    var d = Docent;
                    if (d == null || !d.Running) return -1;
                    if (d.CurrentStep == DocentTour.Step.Depart || d.CurrentStep == DocentTour.Step.Move) return 3;
                    if (d.Group != null && d.Group.ToucherAtScreen) return 2;
                    if (d.CurrentStep == DocentTour.Step.Greet) return 1;
                    return d.CurrentStep == DocentTour.Step.Gather ? 0 : -1;
                },
                how = () =>
                {
                    string s = r.screen != null && r.screen.Page != null ? "화면: <b>" + r.screen.Page.title + "</b>" : "";
                    var d = Docent;
                    if (d != null && d.Group != null && d.Group.TouchActive && d.Group.TouchPhaseText != "") s += "\n참가자: " + d.Group.TouchPhaseText;
                    if (d != null && d.CurrentStep == DocentTour.Step.Gather) s += "\n모인 인원 " + d.PeopleCounted + " / " + d.TourSize + "명 (정면 카메라 · LiDAR)";
                    return s;
                },
                cam = new Vector3(-1.6f, 1.55f, 1.25f), look = new Vector3(0f, 1.12f, 0.45f),
            });
        }

        static Color LedShown(StatusLed led) { return led.Current == StatusLed.State.Idle ? new Color(0.55f, 0.6f, 0.67f) : StatusLed.ColorOf(led.Current); }

        // ============================================================ 카메라
        Vector3 Front
        {
            get
            {
                Vector3 f = robot.transform.forward; f.y = 0f;
                return f.sqrMagnitude > 1e-4f ? f.normalized : Vector3.forward;
            }
        }

        void LateUpdate()
        {
            if (!Active || robot == null || cam == null) return;
            float dt = Mathf.Min(CaptureMode ? Time.deltaTime : Time.unscaledDeltaTime, 0.1f);
            // 로봇이 제자리에서 돌아도 카메라는 천천히 따라 돎 (흔들림 없게)
            float ry = Mathf.Atan2(Front.x, Front.z) * Mathf.Rad2Deg;
            if (!camYawInit || snapFrames > 0) { camYaw = ry; camYawInit = true; }
            else camYaw = Mathf.LerpAngle(camYaw, ry, 1f - Mathf.Exp(-yawFollow * dt));
            Vector3 f = Quaternion.Euler(0f, camYaw, 0f) * Vector3.forward, rgt = Vector3.Cross(Vector3.up, f), b = NavMath.Flat(robot.transform.position);
            Vector3 pos, look;
            if (index < 0)
            {
                // 전체 보기: 비스듬한 앞에서 고정 (돌지 않음)
                float a = overviewAngle * Mathf.Deg2Rad;
                Vector3 dir = f * Mathf.Cos(a) + rgt * Mathf.Sin(a);
                pos = b + dir * 2.7f + Vector3.up * 1.55f;
                look = b + Vector3.up * 1.0f;
            }
            else
            {
                var it = items[index];
                // 벽 옆이면 반대쪽에서 보기 (시작할 때 · 0.6 s 마다, 지금 쪽이 많이 막혔을 때만 바꿈)
                sideTimer -= dt;
                if (snapFrames > 0 || sideTimer <= 0f)
                {
                    sideTimer = 0.6f;
                    Vector3 pivot = b + Vector3.up * 1.2f;
                    float cur = FreeFrac(pivot, b + rgt * it.cam.x * camSide + Vector3.up * it.cam.y + f * it.cam.z);
                    float alt = FreeFrac(pivot, b + rgt * it.cam.x * -camSide + Vector3.up * it.cam.y + f * it.cam.z);
                    if ((snapFrames > 0 && alt > cur + 0.05f) || (cur < 0.75f && alt > cur + 0.2f)) camSide = -camSide;
                }
                pos = b + rgt * it.cam.x * camSide + Vector3.up * it.cam.y + f * it.cam.z;
                look = b + rgt * it.look.x * camSide + Vector3.up * it.look.y + f * it.look.z;
            }
            // 벽 검사는 로봇 쪽에서 (보는 점이 벽 너머여도 카메라가 벽 뒤로 넘어가지 않게)
            pos = ClampToWalls(b + Vector3.up * 1.2f, pos);
            // 오른쪽에 카드가 있으므로 로봇이 화면 가운데보다 조금 왼쪽에 오게
            Vector3 view = look - pos; float vd = view.magnitude;
            if (vd > 0.1f) look += Vector3.Cross(Vector3.up, view / vd).normalized * vd * 0.2f;
            float k = snapFrames > 0 ? 1f : 1f - Mathf.Exp(-cameraSmooth * dt);
            if (snapFrames > 0) snapFrames--;
            cam.transform.position = Vector3.Lerp(cam.transform.position, pos, k);
            Vector3 lv = look - cam.transform.position;
            if (lv.sqrMagnitude > 1e-4f) cam.transform.rotation = Quaternion.Slerp(cam.transform.rotation, Quaternion.LookRotation(lv, Vector3.up), k);
            UpdateViz();
        }

        float FreeFrac(Vector3 from, Vector3 to)
        {
            float len = (to - from).magnitude;
            return len < 1e-3f ? 1f : (ClampToWalls(from, to) - from).magnitude / len;
        }

        readonly RaycastHit[] hits = new RaycastHit[16];
        Vector3 ClampToWalls(Vector3 from, Vector3 to)
        {
            Vector3 d = to - from; float len = d.magnitude;
            if (len < 1e-3f) return to;
            d /= len;
            int n = Physics.SphereCastNonAlloc(from, 0.2f, d, hits, len, SimLayers.ObstacleMask, QueryTriggerInteraction.Ignore);
            float free = len;
            for (int i = 0; i < n; i++)
            {
                var h = hits[i];
                if (h.collider == null || h.distance <= 0f || h.collider.transform.IsChildOf(robot.transform)) continue;
                free = Mathf.Min(free, h.distance - 0.15f);
            }
            return from + d * Mathf.Max(0.6f, free);
        }

        // ============================================================ 3D 표시
        void UpdateViz()
        {
            if (kit == null) return;
            kit.Begin();
            if (index >= 0)
            {
                var it = items[index];
                Transform an = it.anchor();
                Color fill = it.color; fill.a = 0.14f;
                Color edge = it.color; edge.a = 0.95f;
                switch (it.viz)
                {
                    case Viz.FrontRgb:
                    case Viz.Rear:
                        if (an != null)
                        {
                            Vector3 fw = an.forward;
                            Vector3 flat = NavMath.Flat(fw); flat = flat.sqrMagnitude > 1e-4f ? flat.normalized : (it.viz == Viz.Rear ? -Front : Front);
                            kit.Fan(NavMath.Flat(an.position) + Vector3.up * 0.04f, flat, it.hfov, it.viz == Viz.Rear ? 4.5f : 7.5f, fill, edge, 0.03f);
                            if (it.viz == Viz.FrontRgb) kit.Frustum(an.position, Quaternion.LookRotation(fw, Vector3.up), it.hfov, it.vfov, 2.2f, edge, 0.012f);
                            else kit.Segment(an.position, NavMath.Flat(an.position) + Vector3.up * 0.04f, edge, 0.01f);
                        }
                        break;
                    case Viz.Depth:
                        if (an != null && robot.frontDepth != null)
                        {
                            Quaternion q = Quaternion.LookRotation(an.forward, Vector3.up);
                            kit.Frustum(an.position, q, it.hfov, it.vfov, 1.2f, edge, 0.012f);
                            DepthFootprint(an.position, q, it.hfov, it.vfov, it.range, new Color(0.72f, 0.5f, 1f, 0.9f));
                            DrawScan(robot.frontDepth, new Color(0.72f, 0.5f, 1f), 0.035f, false);
                            if (robot.lidar != null) DrawScan(robot.lidar, new Color(1f, 1f, 1f, 0.85f), 0.018f, true);
                        }
                        break;
                    case Viz.Lidar:
                        if (robot.lidar != null)
                        {
                            Color lf = it.color; lf.a = 0.07f;
                            kit.Fan(NavMath.Flat(robot.lidar.SensorOrigin) + Vector3.up * 0.02f, Front, 360f, robot.lidar.maxRange, lf, new Color(1f, 0.35f, 0.35f, 0.5f), 0.015f);
                            DrawScan(robot.lidar, Color.white, 0.03f, true);
                            SafetyRings(robot, kit, robot.NearestPerson, 1f);
                            NearestPersonLine(robot, kit);
                        }
                        break;
                }
            }
            kit.End();
        }

        /// <summary>깊이 카메라가 보는 바닥 범위 (시야 사각뿔이 바닥과 만나는 사각형)</summary>
        void DepthFootprint(Vector3 o, Quaternion q, float hfov, float vfov, float range, Color c)
        {
            float tx = Mathf.Tan(hfov * 0.5f * Mathf.Deg2Rad), ty = Mathf.Tan(vfov * 0.5f * Mathf.Deg2Rad);
            Vector3[] dirs = { q * new Vector3(-tx, -ty, 1f), q * new Vector3(tx, -ty, 1f), q * new Vector3(tx, ty, 1f), q * new Vector3(-tx, ty, 1f) };
            var pts = new List<Vector3>(4);
            foreach (var d in dirs)
            {
                Vector3 dn = d.normalized;
                float t = dn.y < -1e-3f ? Mathf.Min((0.02f - o.y) / dn.y, range) : range;
                Vector3 p = o + dn * t; p.y = 0.02f;
                pts.Add(p);
            }
            kit.Polyline(pts, 4, c, 0.03f, true);
            footprintCenter = (pts[0] + pts[1] + pts[2] + pts[3]) * 0.25f;
        }
        Vector3 footprintCenter;

        void DrawScan(RangeScanSource s, Color c, float w, bool loop)
        {
            if (!s.Ready || s.Points == null || s.Points.Length < 2) return;
            var pts = new List<Vector3>(s.Points.Length);
            for (int i = 0; i < s.Points.Length; i++)
            {
                if (!loop && s.Hit != null && i < s.Hit.Length && !s.Hit[i]) continue;   // 깊이: 맞은 점만
                pts.Add(new Vector3(s.Points[i].x, Mathf.Max(0.02f, loop ? 0.02f : s.Points[i].y), s.Points[i].z));
            }
            kit.Polyline(pts, pts.Count, c, w, loop);
        }

        /// <summary>안전 거리 링 0.5 / 1.0 / 1.5 m — 사람이 들어온 링은 굵고 밝게 (긴급이면 깜빡)</summary>
        public static void SafetyRings(RobotController r, SensorVizKit k, float nearest, float alpha)
        {
            Vector3 c = NavMath.Flat(r.transform.position) + Vector3.up * 0.03f;
            float[] rr = { 0.5f, 1.0f, 1.5f };
            Color[] cc = { new Color(1f, 0.15f, 0.15f), new Color(1f, 0.6f, 0.1f), new Color(1f, 0.92f, 0.3f) };
            float blink = 0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * 10f);
            for (int i = 0; i < rr.Length; i++)
            {
                bool inside = nearest < rr[i];
                Color col = cc[i]; col.a = (inside ? (i == 0 ? blink : 1f) : 0.55f) * alpha;
                k.Circle(c, rr[i], col, inside ? 0.06f : 0.025f);
            }
        }

        /// <summary>로봇에서 가장 가까운 사람까지 선 (색 = 거리)</summary>
        public static Transform NearestPersonLine(RobotController r, SensorVizKit k)
        {
            Transform best = null; float bd = 3.0f;
            Vector3 p = NavMath.Flat(r.transform.position);
            foreach (var w in RandomWalker.All)
            {
                if (w == null || !w.isActiveAndEnabled) continue;
                float d = NavMath.Flat(w.transform.position - p).magnitude;
                if (d < bd) { bd = d; best = w.transform; }
            }
            if (best == null) return null;
            Color col = bd < 0.5f ? new Color(1f, 0.2f, 0.2f) : bd < 1f ? new Color(1f, 0.6f, 0.1f) : new Color(1f, 0.92f, 0.3f);
            k.Segment(p + Vector3.up * 0.3f, NavMath.Flat(best.position) + Vector3.up * 0.3f, col, 0.03f);
            return best;
        }

        // ============================================================ 화면
        void Styles()
        {
            int fs = Mathf.Clamp(Mathf.RoundToInt(Screen.height / 68f), 12, 20);
            if (titleStyle != null && styleH == fs) return;
            styleH = fs;
            var f = ARIFonts.Korean;
            titleStyle = new GUIStyle(GUI.skin.label) { fontSize = fs + 6, fontStyle = FontStyle.Bold, richText = true, wordWrap = true };
            bodyStyle = new GUIStyle(GUI.skin.label) { fontSize = fs, richText = true, wordWrap = true };
            smallStyle = new GUIStyle(GUI.skin.label) { fontSize = fs - 2, richText = true, wordWrap = true };
            tagStyle = new GUIStyle(GUI.skin.label) { fontSize = fs, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft, richText = true, padding = new RectOffset(8, 8, 3, 3) };
            hintStyle = new GUIStyle(GUI.skin.label) { fontSize = fs - 1, alignment = TextAnchor.MiddleCenter, richText = true };
            keyStyle = new GUIStyle(GUI.skin.label) { fontSize = fs - 1, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, richText = true };
            subStyle = new GUIStyle(GUI.skin.label) { fontSize = fs + 2, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, richText = true, wordWrap = true };
            foreach (var s in new[] { titleStyle, bodyStyle, smallStyle, tagStyle, hintStyle, keyStyle, subStyle }) { s.normal.textColor = Color.white; if (f != null) s.font = f; }
        }

        bool ToGui(Vector3 world, out Vector2 p, out bool behindRobot)
        {
            Vector3 s = cam.WorldToScreenPoint(world);
            p = new Vector2(s.x, Screen.height - s.y);
            float dRobot = (robot.transform.position + Vector3.up * world.y - cam.transform.position).magnitude;
            behindRobot = (world - cam.transform.position).magnitude > dRobot + 0.12f;
            return s.z > 0.05f;
        }

        void OnGUI()
        {
            if (!Active || robot == null || cam == null) return;
            Styles();
            if (index >= 0) DrawSensorOverlay(items[index]);
            DrawCallouts();
            if (index < 0) DrawOverviewCard(); else DrawScenarioCard(items[index]);
            DrawSubtitle();
            if (!CaptureMode || CaptureShowHint) DrawHintBar();
        }

        void DrawHintBar()
        {
            string hint = index < 0
                ? "<b>센서 소개</b>   <b>[1]~[6]</b> 센서를 쓰는 상황 보기 · [Tab] 다음 · [Esc] 끝"
                : "<b>센서 소개</b>   <b>[1]~[6]</b> 다른 센서 · [0] 전체 보기 · [Space] 처음부터 다시 · [Tab] 다음 · [Esc] 끝";
            float w = Mathf.Min(Screen.width - 40f, 760f);
            var hr = new Rect(Screen.width * 0.5f - w * 0.5f, Screen.height - 40f, w, 30f);
            SensorVizKit.Fill(hr, new Color(0f, 0f, 0f, 0.6f));
            GUI.Label(hr, hint, hintStyle);
            // 번호 칩 (0 = 전체, 1~6)
            int n = items.Count + 1;
            float cw = 30f, gap = 6f, x0 = Screen.width * 0.5f - (n * cw + (n - 1) * gap) * 0.5f, y0 = Screen.height - 76f;
            for (int i = 0; i < n; i++)
            {
                bool on = i == index + 1;
                Color c = i == 0 ? new Color(0.85f, 0.88f, 0.92f) : items[i - 1].color;
                var r = new Rect(x0 + i * (cw + gap), y0, cw, 28f);
                SensorVizKit.Fill(r, on ? c : new Color(0.05f, 0.06f, 0.08f, 0.75f));
                SensorVizKit.Fill(new Rect(r.x, r.yMax - 3f, r.width, 3f), c);
                keyStyle.normal.textColor = on ? new Color(0.05f, 0.05f, 0.08f) : Color.white;
                GUI.Label(r, i.ToString(), keyStyle);
            }
            keyStyle.normal.textColor = Color.white;
        }

        void DrawSubtitle()
        {
            if (index < 0) return;
            string a = Ann;
            if (string.IsNullOrEmpty(a)) return;
            a = a.Replace("[안내 자막] ", "");
            float w = Mathf.Min(Screen.width * 0.6f, 900f);
            float h = subStyle.CalcHeight(new GUIContent(a), w - 24f) + 14f;
            var r = new Rect(Screen.width * 0.5f - w * 0.5f, Screen.height - 92f - h, w, h);
            SensorVizKit.Fill(r, new Color(0f, 0f, 0f, 0.62f));
            subStyle.normal.textColor = new Color(1f, 0.78f, 0.35f);
            GUI.Label(new Rect(r.x + 12f, r.y + 7f, r.width - 24f, r.height - 14f), a, subStyle);
            subStyle.normal.textColor = Color.white;
        }

        void DrawCallouts()
        {
            var left = new List<KeyValuePair<int, Vector2>>(); var right = new List<KeyValuePair<int, Vector2>>();
            Vector2 center; bool dummy;
            if (!ToGui(robot.transform.position + Vector3.up * 1.0f, out center, out dummy)) return;
            float pulse = 0.75f + 0.25f * Mathf.Sin(Time.unscaledTime * 5f);
            for (int i = 0; i < items.Count; i++)
            {
                bool sel = i == index, show = index < 0 || sel;
                if (!show) continue;
                Transform an = items[i].anchor();
                if (an == null) continue;
                Vector2 p; bool behind;
                if (!ToGui(an.position, out p, out behind)) continue;
                Color c = items[i].color;
                c.a = behind ? 0.55f : 1f;
                float s = (sel ? 24f : 18f) * pulse;
                GUI.color = c;
                GUI.DrawTexture(new Rect(p.x - s * 0.5f, p.y - s * 0.5f, s, s), SensorVizKit.Dot);
                GUI.color = new Color(1f, 1f, 1f, c.a);
                GUI.DrawTexture(new Rect(p.x - 3f, p.y - 3f, 6f, 6f), SensorVizKit.Dot);
                GUI.color = Color.white;
                if (p.x < center.x) left.Add(new KeyValuePair<int, Vector2>(i, p)); else right.Add(new KeyValuePair<int, Vector2>(i, p));
            }
            float off = index < 0 ? 230f : 160f;
            Tags(left, center.x - off, true);
            Tags(right, center.x + off, false);
        }

        void Tags(List<KeyValuePair<int, Vector2>> list, float x, bool leftSide)
        {
            list.Sort((a, b) => a.Value.y.CompareTo(b.Value.y));
            float lastY = -999f;
            float cardW = CardWidth + 30f;
            foreach (var kv in list)
            {
                var it = items[kv.Key];
                float y = Mathf.Max(kv.Value.y, lastY + 40f);
                lastY = y;
                var content = new GUIContent((kv.Key + 1) + ". " + it.name);
                Vector2 sz = tagStyle.CalcSize(content);
                Rect r = new Rect(leftSide ? x - sz.x : x, y - sz.y * 0.5f, sz.x, sz.y);
                r.x = Mathf.Clamp(r.x, 8f, Screen.width - sz.x - cardW);
                Vector2 end = new Vector2(leftSide ? r.xMax : r.x, y);
                SensorVizKit.GuiLine(kv.Value, end, new Color(it.color.r, it.color.g, it.color.b, 0.9f), 2f);
                SensorVizKit.Fill(r, new Color(0.05f, 0.06f, 0.08f, 0.78f));
                SensorVizKit.Fill(new Rect(leftSide ? r.xMax - 4f : r.x, r.y, 4f, r.height), it.color);
                GUI.Label(r, content, tagStyle);
            }
        }

        float CardWidth { get { return Mathf.Clamp(Screen.width * 0.3f, 340f, 470f); } }

        void DrawOverviewCard()
        {
            float w = CardWidth;
            float inner = w - 36f;
            string sub = "보고 · 재고 · 알려 주는 장치 6가지. 입력 4종으로 주변을 알고, 출력 2종으로 상태와 안내를 보여 줍니다.";
            float h = 14f + titleStyle.CalcHeight(new GUIContent("아리(ARI)의 센서"), inner) + smallStyle.CalcHeight(new GUIContent(sub), inner) + 10f;
            var rows = new List<string>();
            for (int i = 0; i < items.Count; i++) rows.Add("<b>" + items[i].name + "</b>  <color=#b8c0cc>" + items[i].spec + "</color>");
            foreach (var s in rows) h += Mathf.Max(30f, bodyStyle.CalcHeight(new GUIContent(s), inner - 40f)) + 4f;
            string foot = "<color=#9fe8b0>숫자 키를 누르면 그 센서가 실제로 쓰이는 상황을 보여 줍니다.</color>";
            h += 8f + smallStyle.CalcHeight(new GUIContent(foot), inner) + 14f;
            Rect r = new Rect(Screen.width - w - 18f, Mathf.Max(18f, Screen.height * 0.45f - h * 0.5f), w, h);
            SensorVizKit.Fill(r, new Color(0.04f, 0.05f, 0.07f, 0.84f));
            float y = r.y + 14f, x = r.x + 18f;
            y = Label(x, y, inner, "아리(ARI)의 센서", titleStyle);
            y = Label(x, y, inner, sub, smallStyle) + 10f;
            for (int i = 0; i < items.Count; i++)
            {
                float rh = Mathf.Max(30f, bodyStyle.CalcHeight(new GUIContent(rows[i]), inner - 40f));
                var kr = new Rect(x, y + (rh - 26f) * 0.5f, 28f, 26f);
                SensorVizKit.Fill(kr, items[i].color);
                keyStyle.normal.textColor = new Color(0.05f, 0.05f, 0.08f);
                GUI.Label(kr, (i + 1).ToString(), keyStyle);
                keyStyle.normal.textColor = Color.white;
                GUI.Label(new Rect(x + 38f, y + (rh - bodyStyle.CalcHeight(new GUIContent(rows[i]), inner - 40f)) * 0.5f, inner - 40f, rh), rows[i], bodyStyle);
                y += rh + 4f;
            }
            Label(x, y + 8f, inner, foot, smallStyle);
        }

        static float Label(float x, float y, float w, string text, GUIStyle st)
        {
            float h = st.CalcHeight(new GUIContent(text), w);
            GUI.Label(new Rect(x, y, w, h), text, st);
            return y + h;
        }

        void DrawScenarioCard(Item it)
        {
            float w = CardWidth, inner = w - 38f;
            string hex = ColorUtility.ToHtmlStringRGB(it.color);
            string title = "<color=#" + hex + ">" + (index + 1) + ".</color> " + it.name;
            string spec = "<color=#b8c0cc>" + it.spec + "</color>";
            string how = it.how != null ? it.how() : "";
            // 높이 재기
            float h = 14f;
            h += titleStyle.CalcHeight(new GUIContent(title), inner) + bodyStyle.CalcHeight(new GUIContent(spec), inner) + 4f;
            h += smallStyle.CalcHeight(new GUIContent(it.role), inner) + 12f;
            h += 26f + bodyStyle.CalcHeight(new GUIContent("<b>" + it.scTitle + "</b>"), inner) + smallStyle.CalcHeight(new GUIContent(it.scSetting), inner) + 6f;
            for (int i = 0; i < it.steps.Length; i++) h += Mathf.Max(26f, smallStyle.CalcHeight(new GUIContent(it.steps[i]), inner - 34f) + 6f) + 3f;
            if (!string.IsNullOrEmpty(how)) h += 12f + 26f + bodyStyle.CalcHeight(new GUIContent(how), inner);
            h += 12f;
            Rect r = new Rect(Screen.width - w - 18f, Mathf.Max(18f, Screen.height * 0.45f - h * 0.5f), w, h);
            if (r.yMax > Screen.height - 96f) r.y = Mathf.Max(8f, Screen.height - 96f - h);
            SensorVizKit.Fill(r, new Color(0.04f, 0.05f, 0.07f, 0.86f));
            SensorVizKit.Fill(new Rect(r.x, r.y, 5f, r.height), it.color);
            float x = r.x + 20f, y = r.y + 14f;

            // [센서]
            y = Label(x, y, inner, title, titleStyle);
            y = Label(x, y, inner, spec, bodyStyle) + 4f;
            y = Label(x, y, inner, it.role, smallStyle) + 12f;

            // [시나리오]
            Section(x, ref y, inner, "시나리오", it.color);
            y = Label(x, y, inner, "<b>" + it.scTitle + "</b>", bodyStyle);
            y = Label(x, y, inner, "<color=#b8c0cc>" + it.scSetting + "</color>", smallStyle) + 6f;
            for (int i = 0; i < it.steps.Length; i++)
            {
                bool now = i == phase, done = i < phase;
                float rh = Mathf.Max(26f, smallStyle.CalcHeight(new GUIContent(it.steps[i]), inner - 34f) + 6f);
                var row = new Rect(x - 6f, y, inner + 12f, rh);
                if (now) SensorVizKit.Fill(row, new Color(it.color.r, it.color.g, it.color.b, 0.22f));
                var num = new Rect(x, y + (rh - 22f) * 0.5f, 22f, 22f);
                SensorVizKit.Fill(num, now ? it.color : done ? new Color(it.color.r, it.color.g, it.color.b, 0.45f) : new Color(1f, 1f, 1f, 0.12f));
                keyStyle.normal.textColor = now ? new Color(0.05f, 0.05f, 0.08f) : Color.white;
                GUI.Label(num, done ? "✓" : (i + 1).ToString(), keyStyle);
                keyStyle.normal.textColor = Color.white;
                string txt = now ? "<b>" + it.steps[i] + "</b>" : done ? "<color=#c9d1db>" + it.steps[i] + "</color>" : "<color=#8c94a0>" + it.steps[i] + "</color>";
                GUI.Label(new Rect(x + 32f, y + 3f, inner - 34f, rh), txt, smallStyle);
                y += rh + 3f;
            }

            // [지금 센서가 하는 일]
            if (!string.IsNullOrEmpty(how))
            {
                y += 12f;
                Section(x, ref y, inner, "지금 센서가 하는 일", it.color);
                Label(x, y, inner, "<color=#9fe8b0>" + how + "</color>", bodyStyle);
            }
        }

        void Section(float x, ref float y, float w, string text, Color c)
        {
            SensorVizKit.Fill(new Rect(x, y + 10f, w, 1f), new Color(1f, 1f, 1f, 0.14f));
            var content = new GUIContent(text);
            Vector2 sz = smallStyle.CalcSize(content);
            var r = new Rect(x, y, sz.x + 14f, 22f);
            SensorVizKit.Fill(r, new Color(c.r * 0.35f, c.g * 0.35f, c.b * 0.35f, 1f));
            GUI.Label(new Rect(r.x + 7f, r.y + 1f, sz.x + 4f, 22f), "<b>" + text + "</b>", smallStyle);
            y += 26f;
        }

        // ------------------------------------------------------------ 화면 위 표시 (사람 상자 · LED 빛 · 터치 지점 · 거리)
        void DrawSensorOverlay(Item it)
        {
            switch (it.viz)
            {
                case Viz.FrontRgb: PersonBoxes(robot.frontDetector, it.color, "사람"); break;
                case Viz.Rear: PersonBoxes(robot.rearDetector, it.color, "따라오는 사람"); break;
                case Viz.Lidar: LidarLabels(); break;
                case Viz.Led: LedGlow(); break;
                case Viz.Screen: ScreenTouch(it); break;
                case Viz.Depth: DepthLabel(it); break;
            }
        }

        void PersonBoxes(VisitorDetector det, Color c, string label)
        {
            if (det == null) return;
            var group = Docent != null ? Docent.Group : null;
            foreach (var s in det.Visible)
            {
                if (s.target == null) continue;
                Rect r;
                if (!SensorVizKit.PersonRect(cam, s.target, out r)) continue;
                bool member = false;
                if (group != null) foreach (var m in group.members) if (m.w != null && m.w.transform == s.target) { member = true; break; }
                Color col = s.distance < 0.5f ? new Color(1f, 0.25f, 0.25f) : s.distance < 1f ? new Color(1f, 0.6f, 0.15f) : c;
                SensorVizKit.Frame(r, col, 2f);
                string t = (member ? "참가자" : label) + " " + s.distance.ToString("F1") + " m";
                Vector2 sz = smallStyle.CalcSize(new GUIContent(t));
                var lr = new Rect(r.x, r.y - sz.y - 2f, sz.x + 8f, sz.y + 2f);
                SensorVizKit.Fill(lr, new Color(col.r * 0.35f, col.g * 0.35f, col.b * 0.35f, 0.9f));
                GUI.Label(new Rect(lr.x + 4f, lr.y + 1f, sz.x + 4f, sz.y), t, smallStyle);
            }
            string cnt = (det == robot.frontDetector ? "정면 카메라" : "후면 카메라") + " 인식 <b>" + det.VisibleCount + "명</b>";
            Badge(cnt, c);
        }

        void Badge(string text, Color c)
        {
            Vector2 sz = bodyStyle.CalcSize(new GUIContent(text));
            var r = new Rect(18f, 18f, sz.x + 24f, sz.y + 12f);
            SensorVizKit.Fill(r, new Color(0.04f, 0.05f, 0.07f, 0.84f));
            SensorVizKit.Fill(new Rect(r.x, r.y, 5f, r.height), c);
            GUI.Label(new Rect(r.x + 14f, r.y + 6f, sz.x + 6f, sz.y), text, bodyStyle);
        }

        void LidarLabels()
        {
            Vector3 c = NavMath.Flat(robot.transform.position);
            Vector3 f = Front, rgt = Vector3.Cross(Vector3.up, f);
            float[] rr = { 0.5f, 1.0f, 1.5f };
            string[] nm = { "0.5 m 긴급 정지", "1.0 m 주의", "1.5 m 회피" };
            Color[] cc = { new Color(1f, 0.35f, 0.35f), new Color(1f, 0.65f, 0.2f), new Color(1f, 0.92f, 0.35f) };
            for (int i = 0; i < 3; i++)
            {
                Vector2 p;
                if (!SensorVizKit.ToGui(cam, c + (rgt * 0.8f - f * 0.6f).normalized * rr[i], out p)) continue;
                Vector2 sz = smallStyle.CalcSize(new GUIContent(nm[i]));
                var r = new Rect(p.x + 4f, p.y - sz.y * 0.5f, sz.x + 8f, sz.y);
                SensorVizKit.Fill(r, new Color(0f, 0f, 0f, 0.55f));
                smallStyle.normal.textColor = cc[i];
                GUI.Label(new Rect(r.x + 4f, r.y, sz.x + 4f, sz.y), nm[i], smallStyle);
            }
            smallStyle.normal.textColor = Color.white;
            // 가장 가까운 사람 거리
            Transform best = null; float bd = 3f;
            foreach (var w in RandomWalker.All)
            {
                if (w == null || !w.isActiveAndEnabled) continue;
                float d = NavMath.Flat(w.transform.position - c).magnitude;
                if (d < bd) { bd = d; best = w.transform; }
            }
            if (best != null)
            {
                Vector2 p;
                if (SensorVizKit.ToGui(cam, (c + NavMath.Flat(best.position)) * 0.5f + Vector3.up * 0.35f, out p))
                {
                    string t = bd.ToString("F2") + " m";
                    Vector2 sz = bodyStyle.CalcSize(new GUIContent(t));
                    Color col = bd < 0.5f ? new Color(1f, 0.25f, 0.25f) : bd < 1f ? new Color(1f, 0.6f, 0.15f) : new Color(1f, 0.9f, 0.3f);
                    var r = new Rect(p.x - sz.x * 0.5f - 6f, p.y - sz.y - 4f, sz.x + 12f, sz.y + 4f);
                    SensorVizKit.Fill(r, new Color(col.r * 0.3f, col.g * 0.3f, col.b * 0.3f, 0.9f));
                    GUI.Label(new Rect(r.x + 6f, r.y + 2f, sz.x + 4f, sz.y), "<b>" + t + "</b>", bodyStyle);
                }
            }
            var nav = Nav;
            if (nav != null && nav.EmergencyActive) Badge("<color=#ff6b6b><b>긴급 정지</b></color>  LiDAR: 사람이 0.5 m 안 / 돌진", new Color(1f, 0.25f, 0.25f));
            else if (nav != null && nav.RushDetected) Badge("<color=#ffb347><b>돌진 감지</b></color>  다가오는 속도 " + nav.PersonApproachSpeed.ToString("F1") + " m/s", new Color(1f, 0.6f, 0.15f));
            else Badge("LiDAR 360° 스캔  <color=#b8c0cc>흰 선 = 벽 · 사람까지 거리</color>", new Color(1f, 0.35f, 0.35f));
        }

        void LedGlow()
        {
            if (robot.led == null) return;
            Color c = LedShown(robot.led);
            bool lit = robot.led.CurrentColor.maxColorComponent > 0.05f || robot.led.Current == StatusLed.State.Idle;
            foreach (var fn in new[] { robot.led.leftEarFrame, robot.led.rightEarFrame, robot.led.backFrame })
            {
                var t = NavMath.FindDeep(robot.transform, fn);
                if (t == null) continue;
                Vector2 p; bool behind;
                if (!ToGui(t.position, out p, out behind)) continue;
                if (behind) continue;   // 로봇 몸 뒤에 가려진 LED 는 표시하지 않음
                float s = lit ? 70f : 34f;
                GUI.color = new Color(c.r, c.g, c.b, lit ? 0.75f : 0.25f);
                GUI.DrawTexture(new Rect(p.x - s * 0.5f, p.y - s * 0.5f, s, s), SensorVizKit.Halo);
                GUI.color = Color.white;
                string nm = fn == robot.led.backFrame ? "등 LED" : fn == robot.led.leftEarFrame ? "귀 LED" : "";
                if (nm == "") continue;
                Vector2 sz = smallStyle.CalcSize(new GUIContent(nm));
                var r = new Rect(p.x - 22f - sz.x - 8f, p.y - sz.y - 10f, sz.x + 8f, sz.y);
                SensorVizKit.Fill(r, new Color(0f, 0f, 0f, 0.6f));
                GUI.Label(new Rect(r.x + 4f, r.y, sz.x + 4f, sz.y), nm, smallStyle);
            }
            Badge("지금 LED  <color=#" + ColorUtility.ToHtmlStringRGB(c) + "><b>● " + StatusLed.LabelOf(robot.led.Current) + "</b></color>", c);
        }

        void ScreenTouch(Item it)
        {
            if (fastForward)
            {
                string t = "⏩ 빨리 감기 ×" + Time.timeScale.ToString("0") + " — 참가자가 집결 구역으로 오는 중";
                Vector2 sz = bodyStyle.CalcSize(new GUIContent(t));
                var fr = new Rect(Screen.width * 0.5f - sz.x * 0.5f - 12f, 18f, sz.x + 24f, sz.y + 10f);
                SensorVizKit.Fill(fr, new Color(0f, 0f, 0f, 0.65f));
                GUI.Label(new Rect(fr.x + 12f, fr.y + 5f, sz.x + 4f, sz.y), t, bodyStyle);
            }
            // 아리 화면 (실시간) — 왼쪽 위
            if (robot.screen != null && robot.screen.Texture != null)
            {
                float w = Mathf.Clamp(Screen.width * 0.22f, 240f, 380f), h = w / 1.5f;
                var r = new Rect(18f, 18f + 26f, w, h);
                SensorVizKit.Fill(new Rect(r.x - 6f, r.y - 28f, r.width + 12f, r.height + 34f), new Color(0.04f, 0.05f, 0.07f, 0.84f));
                GUI.Label(new Rect(r.x, r.y - 25f, r.width, 22f), "<b>아리 화면</b> <color=#b8c0cc>(실시간)</color>", smallStyle);
                GUI.DrawTexture(r, robot.screen.Texture, ScaleMode.StretchToFill, false);
                SensorVizKit.Frame(r, it.color, 2f);
            }
            // 터치 지점
            Transform an = it.anchor();
            var d = Docent;
            bool touching = d != null && d.Group != null && d.Group.ToucherAtScreen;
            if (an == null) return;
            Vector2 p;
            if (!SensorVizKit.ToGui(cam, an.position, out p)) return;
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 6f);
            float s = touching ? 40f + 16f * pulse : 26f;
            GUI.color = new Color(it.color.r, it.color.g, it.color.b, touching ? 0.85f : 0.45f);
            GUI.DrawTexture(new Rect(p.x - s * 0.5f, p.y - s * 0.5f, s, s), SensorVizKit.Halo);
            GUI.color = Color.white;
            if (touching)
            {
                string t = "터치 입력";
                Vector2 sz = bodyStyle.CalcSize(new GUIContent(t));
                var r = new Rect(p.x - sz.x * 0.5f - 6f, p.y + 26f, sz.x + 12f, sz.y + 4f);
                SensorVizKit.Fill(r, new Color(it.color.r * 0.35f, it.color.g * 0.35f, it.color.b * 0.35f, 0.92f));
                GUI.Label(new Rect(r.x + 6f, r.y + 2f, sz.x + 4f, sz.y), "<b>" + t + "</b>", bodyStyle);
            }
        }

        void DepthLabel(Item it)
        {
            Vector2 p;
            if (footprintCenter != Vector3.zero && SensorVizKit.ToGui(cam, footprintCenter, out p))
            {
                string t = "깊이 카메라가 보는 바닥 범위";
                Vector2 sz = smallStyle.CalcSize(new GUIContent(t));
                var r = new Rect(p.x - sz.x * 0.5f - 5f, p.y - sz.y * 0.5f, sz.x + 10f, sz.y + 2f);
                SensorVizKit.Fill(r, new Color(0.25f, 0.18f, 0.4f, 0.85f));
                GUI.Label(new Rect(r.x + 5f, r.y + 1f, sz.x + 2f, sz.y), t, smallStyle);
            }
            Badge("<color=#b89cff>● 보라 점</color> 깊이 카메라 (바닥~가슴 높이)   <color=#ffffff>— 흰 선</color> LiDAR (0.3 m 높이)", it.color);
        }
    }
}
