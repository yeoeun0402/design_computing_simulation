// ARI Unity Lab - DocentTour: 도슨트 투어 시나리오 (숫자키 1, 2026-11 완성판)
//   발표자료 "Task × Sensor" 표의 10단계를 그대로 구현한다. (● 주로 사용 / ○ 보조)
//     ① 대기   LED○ 터치●              사전 신청 접수 완료(가정), 충전 상태 LED
//     ② 출발   후면카메라○ LiDAR●       도크에서 분리 → Tangent Bug 로 Station → 셔터 → Storage → 문 → Main (Information 금지)
//     ③ 집결   정면카메라○ LiDAR●       집결 지점(라운지)에서 사람 수 확인, 신청자(2~3명)가 다 모이면 출발
//     ④ 맞이   정면카메라● LiDAR○ LED○ 터치●   인원 확인 · 화면 인사 · 출발 버튼(Enter)
//     ⑤ 이동   정면● 후면● LiDAR● LED○  미리 정한 waypoint 추종, 사람이 가까우면 APF, 후면 카메라로 그룹 확인
//     ⑥ 정렬   정면카메라● LiDAR○       작품을 보고 해설 위치·방향 최종 맞춤
//     ⑦ 해설   정면카메라○ LED○ 터치●   화면 해설 · 수어 영상 · 질문 버튼(Enter), 작품 가리키며 관람객 쪽 보기
//     ⑧ 배웅   정면○ 후면● LiDAR● 터치● 출구까지 이동(⑤와 같음) → 화면 인사 · 설문
//     ⑨ 복귀   정면● LiDAR●             혼자 이동 (Tangent Bug), 관람객 회피(APF)
//     ⑩ 도킹   후면● LiDAR● LED○ 터치○  후면 카메라로 도크 표식을 보며 후진 결합
//     긴급정지 정면● LiDAR● LED● 터치○  0.5 m 접근 감지 → 정지, LED 경고색, 화면 직원 호출
//     둘러싸임   사람 때문에 2.5 s 이상 못 감 → 주황 LED + 안내 자막 "아리가 지나갈 수 있게 비켜주세요" + 화면 주의 문구, 주변 사람이 비켜섬
//   로봇이 서 있는 단계(대기·집결·맞이·해설·배웅)에는 사람이 가까이 와도 경고(주의·긴급 LED, 화면)를 내지 않는다.
//   맞이 때는 참가자 1명이, 배웅 때는 2명이 화면 앞까지 와서 출발 버튼 · 설문을 누른다 (그 사람만 로봇 가까이 감).
//   해설 때는 몸과 고개를 관람객 쪽으로 돌리고(정면·후면 카메라로 찾은 사람들의 중심), 팔만 작품 중심을 가리킨다.
//   벽 거리 2 m(1~2.5), 작품별 거리 = Exhibit 의 robotDistance·visitorDistance (메뉴 7 권장값)
//   터치스크린 (2026-11-05 와이어프레임): 단계마다 TouchPage 화면 — ①대기 01 · ②출발/⑨복귀 02 · ③집결 03 · ④맞이 04
//     · ⑤이동 06(미니맵) · ⑦해설 07(영상 + 자막 바에 해설 문장) · 질문 08 · ⑧배웅 09~14(설문, SurveyFlow) · 주의/긴급 15~19
//   돌발 상황 대처 (2026-11-05, 키 2 상황 시나리오에서 연출 — 일반 투어에서도 그대로 동작)
//     작품 앞 혼잡   : ⑤ 이동 중 정면 카메라로 다음 작품 앞 사람(참가자 제외)을 세어 crowdThreshold 이상이면
//                      음성·화면·주황 LED 로 알리고 그 작품을 건너뛰어 다음 작품으로 (경로는 그 자리에서 다시 계획)
//     이동 전 안내   : ⑦ 해설이 끝났는데 가려는 쪽·로봇 둘레에 사람이 몰려 있으면 바로 움직이지 않고
//                      "다음 작품으로 이동합니다. 길을 비켜 주세요" 방송 + LED 주황·초록 번갈아 깜빡 → 길이 열리면 출발
//     돌진          : ARINavigator 가 다가오는 속도로 미리 긴급 정지 → 빨강 LED + "위험합니다. 잠시 멈추겠습니다" + 화면
using System.Collections.Generic;
using UnityEngine;

namespace ARILab
{
    public class DocentTour : MonoBehaviour
    {
        public enum Step { Idle, Standby, Depart, Gather, Greet, Move, Align, Explain, Farewell, Return, Docking, Done }

        [Header("지점 (메뉴가 연결)")]
        public Transform gatherPoint;
        public Transform exitPoint;

        [Header("집결 (라운지: 관람객은 소파 옆에서 대기, 로봇은 라운지 통로)")]
        public Vector3 gatherZoneCenter = ExhibitionLayout.GatherZoneCenter;
        public float gatherZoneRadius = ExhibitionLayout.GatherZoneRadius;
        public Vector3 gatherRobotPosition = ExhibitionLayout.GatherRobotPosition;
        [Tooltip("집결 위치 버전. 2 = 라운지 (2026-11-25). 예전 씬 값(메인 입구 안쪽)이면 Play 때 라운지 값으로 바꿈")]
        public int gatherLayoutVersion = GatherLayoutCurrent;
        public const int GatherLayoutCurrent = 2;

        /// <summary>집결 구역 · 로봇 집결 위치를 도면(ExhibitionLayout) 값으로 (메뉴 1-b 와 예전 씬 자동 변환)</summary>
        public void UseLayoutGather()
        {
            gatherZoneCenter = ExhibitionLayout.GatherZoneCenter;
            gatherZoneRadius = ExhibitionLayout.GatherZoneRadius;
            gatherRobotPosition = ExhibitionLayout.GatherRobotPosition;
            gatherLayoutVersion = GatherLayoutCurrent;
        }

        Quaternion GatherFacing
        {
            get
            {
                Vector3 f = NavMath.Flat(gatherZoneCenter - gatherRobotPosition);
                return f.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(f.normalized, Vector3.up) : ExhibitionLayout.GatherRobotRotation;
            }
        }
        [Tooltip("도슨트 참가 인원 최소 (사전 신청 가정). 투어마다 최소~최대 사이에서 무작위")]
        [Range(1, 10)] public int minParticipants = 2;
        [Tooltip("도슨트 참가 인원 최대")]
        [Range(1, 10)] public int maxParticipants = 3;
        [Tooltip("신청자가 다 모이지 않아도 이 시간(s)이 지나고 최소 인원 이상 보이면 출발")]
        public float gatherWaitLimit = 60f;

        /// <summary>이번 투어 사전 신청 인원 (2~3명, 출발 기준도 이 인원)</summary>
        public int TourSize { get; private set; }
        int StartCount { get { return Mathf.Max(1, gatherTimedOut ? Mathf.Min(minParticipants, TourSize) : TourSize); } }
        bool gatherTimedOut;

        [Header("이동")]
        [Tooltip("벽과 유지할 거리 m (LiDAR 기준 로봇 중심~벽). 문처럼 좁은 곳은 예외")]
        [Range(1f, 4f)] public float wallGap = 3.0f;
        public float undockDistance = 1.0f;
        public float preDockDistance = 1.4f;

        [Header("시간 (s)")]
        public float standbyTime = 3f;
        [Tooltip("참가자가 출발 버튼을 누르러 오지 않을 때 자동 출발까지 최대 시간")]
        public float greetTime = 6f;
        [Tooltip("설문이 끝나지 않을 때 복귀까지 최대 시간 (최소 40 s)")]
        public float farewellTime = 6f;
        [Tooltip("배웅 때 설문에 참여하는 사람 수")]
        public int surveyPeople = 2;   // (이전 값, 사용 안 함) → surveyChance
        [Tooltip("투어가 끝난 뒤 참가자 한 명 한 명이 설문에 참여할 확률 (무작위, 최소 1명 · 전원은 아님)")]
        [Range(0f, 1f)] public float surveyChance = 0.4f;
        [Tooltip("true 면 후면 카메라로 따라오는 사람이 적을 때 감속·대기. false(기본) = 경로대로 계속 이동")]
        public bool waitForGroup = false;
        [Tooltip("해설 시간 배율 (작품별 dwellTime 에 곱함)")]
        public float dwellScale = 1f;
        public float alignTimeout = 10f;

        [Header("그룹 확인 (후면 카메라)")]
        public float groupLagDistance = 6f;
        public float maxGroupWait = 15f;

        [Header("작품 앞 혼잡 → 다음 작품 먼저")]
        public bool skipCrowdedExhibits = true;
        [Tooltip("투어 참가자를 뺀, 다음 작품 앞(관람 영역 + 해설 위치)에 보이는 사람이 이 수 이상이면 건너뜀")]
        public int crowdThreshold = 5;
        [Tooltip("해설 위치까지 이 거리 안에 들어오면 정면 카메라로 작품 앞 인원을 셈 m")]
        public float crowdCheckDistance = 9f;

        [Header("해설 끝 → 이동 전 안내 (주변이 붐빌 때)")]
        public bool announceBeforeMove = true;
        [Tooltip("가려는 방향 ±70° 안 이 거리(LiDAR) 안에 사람이 있으면 길이 막힌 것으로 봄 m (투어 참가자는 1.7 m 밖에 서므로 그보다 작게)")]
        public float departClearDistance = 1.3f;
        [Tooltip("로봇 둘레 이 거리 안(정면·후면 카메라)에 3명 이상이면 붐빔 m")]
        public float departCrowdRadius = 1.6f;
        [Tooltip("길이 안 열려도 이 시간(s) 뒤에는 천천히 출발 (APF·긴급 정지가 지켜 줌)")]
        public float departWaitMax = 15f;

        [Header("돌진 → 긴급 정지 음성")]
        public bool speakOnRush = true;

        public Step CurrentStep { get; private set; }
        public RobotController Robot { get; private set; }
        public int ExhibitIndex { get; private set; } = -1;
        public List<Exhibit> Exhibits { get; } = new List<Exhibit>();
        public Exhibit CurrentExhibit { get { return ExhibitIndex >= 0 && ExhibitIndex < Exhibits.Count ? Exhibits[ExhibitIndex] : null; } }
        public float StepRemaining { get { return Mathf.Max(0f, stepDuration - stepTime); } }
        public string MotionInfo { get { return nav != null && nav.CurrentMode != ARINavigator.Mode.Idle && !nav.Done ? nav.AlgorithmText : ""; } }
        public bool Running { get { return CurrentStep != Step.Idle && CurrentStep != Step.Done; } }
        public string SensorLine { get; private set; } = "";
        public string DetailLine { get; private set; } = "";
        /// <summary>안내 문장 (HUD·화면 자막, TTS 없음)</summary>
        public string AnnouncementLine { get; private set; } = "";
        public int PeopleCounted { get; private set; }
        public ARINavigator Nav { get { return nav; } }
        public TourGroup Group { get { return group; } }
        /// <summary>혼잡으로 건너뛴 작품 (HUD)</summary>
        public readonly List<Exhibit> Skipped = new List<Exhibit>();
        /// <summary>상황 시나리오가 중간 단계부터 시작한 투어인지</summary>
        public bool Staged { get; private set; }
        /// <summary>이동 전 안내 중 (해설 끝, 길 비켜 달라는 방송)</summary>
        public bool DepartNoticeActive { get { return CurrentStep == Step.Explain && sub == 1; } }
        public int LastCrowdCount { get; private set; }
        /// <summary>해설을 마치고 다음으로 갈 방향 (상황 ② 연출이 사람을 세울 쪽)</summary>
        public Vector3 NextHeadingWorld { get { return Robot != null && legs.Count > 0 ? NextHeading() : Vector3.forward; } }

        ARINavigator nav;
        TourGroup group;
        List<List<Vector3>> legs = new List<List<Vector3>>();
        int sub;
        float stepTime, stepDuration, holdTimer, countOkTimer;
        readonly Dictionary<Transform, float> seenAt = new Dictionary<Transform, float>();
        bool emergencyScreen;
        RobotVoice voice;
        int touchSeen;
        int surveyWant;
        float speechTimer;
        bool announcing; float announceClear; StatusLed.State ledBeforeAnnounce;
        LineRenderer zoneRing;
        List<Vector3> pendingPath;        // 혼잡으로 건너뛸 때 그 자리에서 다시 계획한 경로 (다음 이동 1회만)
        float crowdTimer, noticeTimer, departTimer, departClearT;
        bool emWas; StatusLed.State ledBeforeEm;
        float stagedDwell = -1f;
        TouchPage lastPage, followPage;
        string[] narration; int narrIdx = -1;
        float qTimer, qSavedStepTime; int qPhase, qFaq;
        SurveyFlow survey;
        int lastGatherCount = -1, lastRouteStage = -1, lastClockSec = -1;

        // ============================================================ 시작 · 중지
        public void Begin(RobotController robot)
        {
            Setup(robot);
            ExhibitIndex = -1;
            Enter(Step.Standby, standbyTime);
            Debug.Log("[Docent] " + robot.robotName + " 도슨트 투어 시작 (작품 " + Exhibits.Count + "점, 경로 구간 " + legs.Count + "개)");
        }

        public enum StageStart { MoveTo, Explain, Gather }

        /// <summary>
        /// 상황 시나리오용: 집결·맞이 없이 투어 중간부터 시작.
        ///   MoveTo  : 방문 순서 visitIndex 작품으로 가는 구간의 시작점(앞 작품 해설 위치)에 로봇을 두고 참가자는 뒤에 → ⑤ 이동
        ///   Explain : visitIndex 작품 해설 위치에 로봇, 참가자는 관람 위치 → ⑦ 해설 (dwell 초)
        /// 그 뒤는 보통 투어처럼 끝까지 진행 (Esc 로 중지).
        /// </summary>
        public void BeginStaged(RobotController robot, int visitIndex, StageStart start, int participants, float dwell = -1f)
        {
            Setup(robot);
            Staged = true; stagedDwell = dwell;
            if (Exhibits.Count == 0) { Debug.LogWarning("[Docent] 작품이 없습니다 (메뉴 2)"); return; }
            visitIndex = Mathf.Clamp(visitIndex, 0, Exhibits.Count - 1);
            ExhibitIndex = visitIndex;
            TourSize = Mathf.Max(0, participants);
            var ex = Exhibits[visitIndex];
            if (robot.gesture != null) { robot.gesture.Rest(); robot.gesture.ClearLook(); }
            if (start == StageStart.Gather)
            {
                // 집결 위치에서 시작: 신청자가 집결 구역으로 걸어오고 → 인원 세기 → 맞이 → 출발
                ExhibitIndex = -1;
                robot.TeleportTo(gatherRobotPosition, GatherFacing);
                Physics.SyncTransforms();
                gatherTimedOut = false;
                group.Register(TourSize, gatherZoneCenter, gatherZoneRadius, gatherRobotPosition + Vector3.up * 1.2f);
                if (group.Count < TourSize) TourSize = Mathf.Max(1, group.Count);
                Enter(Step.Gather, 0f);
                Debug.Log("[Docent] 상황 시나리오: " + robot.robotName + " 투어를 집결부터 시작, 신청자 " + group.Count + "명");
                return;
            }
            if (start == StageStart.MoveTo)
            {
                var leg = legs[Mathf.Clamp(visitIndex, 0, legs.Count - 1)];
                Vector3 p0 = leg.Count > 0 ? leg[0] : NavMath.Flat(robot.transform.position);
                Vector3 p1 = leg.Count > 1 ? leg[1] : NavMath.Flat(ex.PresenterPosition);
                Vector3 dir = NavMath.Flat(p1 - p0);
                if (dir.sqrMagnitude < 1e-4f) dir = NavMath.Flat(robot.transform.forward);
                robot.TeleportTo(p0, Quaternion.LookRotation(dir.normalized, Vector3.up));
                Physics.SyncTransforms();
                group.PlaceGroup(TourSize, robot.transform, null, true);
                Enter(Step.Move, 0f);
            }
            else
            {
                robot.TeleportTo(ex.PresenterPosition, ex.PresenterRotation);
                Physics.SyncTransforms();
                group.PlaceGroup(TourSize, robot.transform, ex, false);
                Enter(Step.Explain, dwell > 0f ? dwell : ex.dwellTime * dwellScale);
            }
            Debug.Log("[Docent] 상황 시나리오: " + robot.robotName + " 투어를 " + (visitIndex + 1) + "번째 방문 작품(" + ex.DisplayTitle + ") " + (start == StageStart.MoveTo ? "이동" : "해설") + "부터 시작, 참가자 " + group.Count + "명");
        }

        void Setup(RobotController robot)
        {
            Stop();
            if (gatherLayoutVersion < GatherLayoutCurrent)
            {
                UseLayoutGather();
                Debug.Log("[Docent] 집결 위치를 라운지로 바꿔 사용합니다 (씬에 저장하려면 메뉴 1-b)");
                if (zoneRing != null) { Destroy(zoneRing.gameObject); zoneRing = null; }
            }
            Robot = robot;
            Exhibits.Clear();
            Exhibits.AddRange(SceneQuery.FindAll<Exhibit>());
            Exhibits.Sort((a, b) => a.TourRank.CompareTo(b.TourRank));   // 방문 순서 (7번 미디어 아트는 1번 다음)
            nav = robot.GetComponent<ARINavigator>();
            if (nav == null) nav = robot.gameObject.AddComponent<ARINavigator>();
            nav.scanSource = robot.fusion != null ? (RangeScanSource)robot.fusion : robot.lidar;
            nav.wallClearance = wallGap;
            voice = robot.GetComponent<RobotVoice>();
            if (voice == null) voice = robot.gameObject.AddComponent<RobotVoice>();
            announcing = false; AnnouncementLine = "";
            // 작품별 거리: 아직 저장(메뉴 7)하지 않은 작품은 권장값을 이번 Play 동안만 적용
            int applied = 0;
            foreach (var ex in Exhibits) if (ex.distanceProfile < Exhibit.DistanceProfileVersion && ex.ApplyRecommendedDistance(false)) applied++;
            if (applied > 0) Debug.Log("[Docent] 작품별 권장 거리 " + applied + "점 적용 (Play 동안만). 저장하려면 메뉴 7");
            group = GetComponent<TourGroup>();
            if (group == null) group = gameObject.AddComponent<TourGroup>();
            PrepareRoute();
            EnsureZoneRing();
            robot.CurrentActivity = RobotController.Activity.Docent;
            Skipped.Clear(); pendingPath = null; Staged = false; stagedDwell = -1f;
            crowdTimer = noticeTimer = 0f; emWas = false; LastCrowdCount = 0;
        }

        public void Stop()
        {
            if (nav != null) nav.Stop();
            if (group != null) group.ReleaseAll();
            if (Robot != null)
            {
                Robot.ProximityAlerts = true;
                Robot.ScenarioLed = StatusLed.State.Off;
                if (Robot.gesture != null) { Robot.gesture.Rest(); Robot.gesture.ClearLook(); }
                Robot.CurrentActivity = Robot.IsDocked ? RobotController.Activity.Docked : RobotController.Activity.Manual;
            }
            CurrentStep = Step.Idle;
            emergencyScreen = false;
            pendingPath = null; noticeTimer = 0f; emWas = false; announcing = false; AnnouncementLine = "";
        }

        /// <summary>Scene 에 저장된 경로(메뉴 6)가 있으면 그것, 없으면 로봇 지도로 자동 생성</summary>
        void PrepareRoute()
        {
            legs.Clear();
            DocentRoute baked = null;
            foreach (var r in SceneQuery.FindAll<DocentRoute>())
            {
                if (r.name.Contains("(자동")) { Destroy(r.gameObject); continue; }
                if (r.LegCount == Exhibits.Count + 1 && r.algorithmVersion >= DocentRoute.CurrentAlgorithm) baked = r;
                else if (r.LegCount > 0) { Debug.Log("[Docent] Scene 에 저장된 경로가 예전 방식이라 쓰지 않고 새로 만듭니다 (메뉴 6 을 다시 실행하면 새 경로로 저장)"); r.gameObject.SetActive(false); }
            }
            if (baked != null)
            {
                for (int i = 0; i < baked.LegCount; i++) legs.Add(baked.Leg(i));
                Debug.Log("[Docent] Scene 에 저장된 도슨트 경로 사용 (" + baked.LegCount + " 구간)");
                return;
            }
            legs = DocentRoute.Compute(GridPlanner.RobotMap, gatherRobotPosition, Exhibits, ExitPos, wallGap);
            DocentRoute.CreateObject("DocentRoute (자동 생성)", legs, DocentRoute.LegNames(Exhibits));
            Debug.Log("[Docent] 도슨트 경로 자동 생성 (" + legs.Count + " 구간). 고치려면 메뉴 6 으로 Scene 에 저장 후 WP 를 옮기세요.");
        }

        Vector3 ExitPos { get { return exitPoint != null ? NavMath.Flat(exitPoint.position) : new Vector3(57f, 0f, 6.5f); } }
        Quaternion ExitRot { get { return exitPoint != null ? exitPoint.rotation : Quaternion.Euler(0f, 180f, 0f); } }

        void EnsureZoneRing()
        {
            if (zoneRing != null) return;
            var go = GameObject.Find("GatherZone (집결 구역)");
            if (go == null) go = new GameObject("GatherZone (집결 구역)");
            zoneRing = go.GetComponent<LineRenderer>();
            if (zoneRing == null) zoneRing = go.AddComponent<LineRenderer>();
            zoneRing.useWorldSpace = true; zoneRing.loop = true; zoneRing.widthMultiplier = 0.08f;
            zoneRing.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            zoneRing.sharedMaterial = ARIMaterials.Unlit(new Color(1f, 0.7f, 0.15f));
            zoneRing.startColor = zoneRing.endColor = new Color(1f, 0.7f, 0.15f);
            const int N = 48;
            zoneRing.positionCount = N;
            for (int i = 0; i < N; i++)
            {
                float a = i * 2f * Mathf.PI / N;
                zoneRing.SetPosition(i, gatherZoneCenter + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * gatherZoneRadius + Vector3.up * 0.03f);
            }
        }

        // ============================================================ 화면 (긴급 표시 뒤 복원용으로 기억)
        /// <summary>와이어프레임 화면 표시 (긴급·주의 화면이 떠 있으면 기억만 해 두고 끝난 뒤 복원)</summary>
        void ShowPage(TouchPage p)
        {
            lastPage = p;
            if (Robot.screen != null && !emergencyScreen) Robot.screen.ShowPage(p);
        }

        /// <summary>주의·긴급 화면: 같은 화면이면 다시 그리지 않음</summary>
        void ShowWarning(TouchPage p)
        {
            var cur = Robot.screen != null ? Robot.screen.Page : null;
            if (cur != null && cur.kind == p.kind && cur.title == p.title && cur.sub == p.sub) return;
            if (Robot.screen != null) Robot.screen.ShowPage(p);
        }

        /// <summary>로봇 위치로 본 혼자 이동 단계 (02 화면 경로 칩): 0 Station 1 셔터 2 Storage 3 Main</summary>
        int RouteStage()
        {
            Vector3 p = Robot.transform.position;
            if (p.x > ExhibitionLayout.Split || ExhibitionLayout.InLounge(p)) return 3;
            if (p.z > ExhibitionLayout.StationNorth + 0.5f) return 2;
            if (p.z > ExhibitionLayout.StationNorth - 3.5f && p.x > 9f && p.x < 18f) return 1;
            return 0;
        }

        int EstimatedMinutes { get { return Mathf.Max(5, Mathf.RoundToInt(Exhibits.Count * 2.2f + 3f)); } }

        void UpdateEmergencyScreen(float dt)
        {
            bool em = nav != null && nav.EmergencyActive;
            bool sur = nav != null && nav.Surrounded;
            // ---- 둘러싸임: 안내 방송 + 주의 LED + 주변 사람 비켜서기
            if (sur)
            {
                announceClear = 0f;
                if (!announcing) { announcing = true; ledBeforeAnnounce = Robot.ScenarioLed; Debug.Log("[Docent] 사람에게 둘러싸임 → 안내 방송"); }
                Robot.ScenarioLed = StatusLed.State.Caution;
                if (voice != null && voice.Say(RobotVoice.MakeWayText, RobotVoice.MakeWayClip, 6f))
                {
                    foreach (var w in RandomWalker.All)
                    {
                        if (w == null) continue;
                        Vector3 rel = NavMath.Flat(w.transform.position - Robot.transform.position);
                        if (rel.magnitude < 4f && Vector3.Dot(rel, NavMath.Flat(Robot.transform.forward)) > -0.3f) w.MakeWay(Robot.transform.position, Robot.transform.forward);
                    }
                }
                AnnouncementLine = "[안내 자막] \"" + RobotVoice.MakeWayText + "\"  (사람에게 막힌 지 " + nav.PeopleBlockedTime.ToString("F0") + " s, 앞쪽 막힌 구역 " + nav.BlockedSectors + "/5)";
            }
            else if (announcing)
            {
                announceClear += dt;
                if (announceClear > 1f)
                {
                    announcing = false; AnnouncementLine = "";
                    if (Robot.ScenarioLed == StatusLed.State.Caution) Robot.ScenarioLed = ledBeforeAnnounce;
                    if (voice != null) voice.ClearSubtitle();
                }
            }

            // ---- 긴급 정지 (돌진 포함): 빨강 깜빡임 LED + (돌진이면) 음성
            if (em)
            {
                if (!emWas)
                {
                    emWas = true; ledBeforeEm = Robot.ScenarioLed;
                    if (nav.RushDetected && speakOnRush && voice != null) voice.Say(RobotVoice.RushStopText, RobotVoice.RushStopClip, 6f);
                }
                Robot.ScenarioLed = StatusLed.State.Emergency;
                if (nav.RushDetected) AnnouncementLine = "[안내 자막] \"" + RobotVoice.RushStopText + "\"  (" + nav.EmergencyReason + ")";
            }
            else if (emWas)
            {
                emWas = false;
                if (Robot.ScenarioLed == StatusLed.State.Emergency) Robot.ScenarioLed = ledBeforeEm;
                if (!announcing && AnnouncementLine.StartsWith("[안내 자막] \"" + RobotVoice.RushStopText)) AnnouncementLine = "";
            }

            if (sur || em)
            {
                emergencyScreen = true;
                if (Robot.screen != null)
                {
                    if (em && nav.RushDetected) ShowWarning(TouchPage.Emergency("갑자기 다가오는 분을 감지해 멈췄습니다. 천천히 다녀 주세요", RobotVoice.RushStopText));
                    else if (em && nav.EmergencyTime > 4f) ShowWarning(TouchPage.Emergency());
                    else if (sur) ShowWarning(TouchPage.MakeWay());
                    else ShowWarning(TouchPage.Pause());
                }
            }
            else if (emergencyScreen && !announcing)
            {
                emergencyScreen = false;
                if (Robot.screen != null && lastPage != null) Robot.screen.ShowPage(lastPage);
            }
        }

        // ============================================================ 단계 진행
        void Enter(Step s, float duration)
        {
            CurrentStep = s; stepTime = 0f; stepDuration = duration; sub = 0; holdTimer = 0f; countOkTimer = 0f; crowdTimer = 0f;
            // 로봇이 움직이는 단계에서만 사람 접근 경고 (서서 맞이·해설·배웅할 때는 사람이 다가와도 괜찮음)
            Robot.ProximityAlerts = s == Step.Depart || s == Step.Move || s == Step.Align || s == Step.Farewell || s == Step.Return || s == Step.Docking;
            OnEnter(s);
        }

        void OnEnter(Step s)
        {
            var g = Robot.gesture;
            switch (s)
            {
                case Step.Standby:
                    Robot.ScenarioLed = StatusLed.State.Off;      // 도크 위 → 충전 LED
                    {
                        int lo = Mathf.Max(1, Mathf.Min(minParticipants, maxParticipants)), hi = Mathf.Max(lo, maxParticipants);
                        TourSize = Random.Range(lo, hi + 1);   // 2~3명
                        gatherTimedOut = false;
                        group.Register(TourSize, gatherZoneCenter, gatherZoneRadius, gatherRobotPosition + Vector3.up * 1.2f);
                        if (group.Count < TourSize) TourSize = Mathf.Max(1, group.Count);
                    }
                    lastClockSec = -1;
                    ShowPage(TouchPage.Standby(Clock(standbyTime), "사전 신청 " + group.Count + "명 · 투어 참가자는 라운지 집결 구역으로 모여 주세요", "대기 · 투어 준비"));
                    break;
                case Step.Depart:
                    Robot.ScenarioLed = StatusLed.State.Moving;
                    if (g != null) { g.Rest(); g.ClearLook(); }
                    lastRouteStage = RouteStage();
                    ShowPage(TouchPage.Moving("집결 지점 (라운지)", lastRouteStage));
                    if (Robot.IsDocked) nav.StartUndock(undockDistance); else { sub = 1; StartToGather(); }
                    break;
                case Step.Gather:
                    Robot.ScenarioLed = StatusLed.State.Off;
                    seenAt.Clear();
                    lastGatherCount = 0;
                    ShowPage(TouchPage.Gather(0, StartCount, group.Count));
                    break;
                case Step.Greet:
                    Robot.ScenarioLed = StatusLed.State.Docent;
                    if (g != null) { g.Rest(); g.LookAt(gatherZoneCenter + Vector3.up * 1.4f); }   // 손 흔들기 대신 소리 + 화면 안내
                    if (voice != null) voice.Say(RobotVoice.WelcomeText, RobotVoice.WelcomeClip, 0f);
                    ShowPage(TouchPage.Welcome(PeopleCounted > 0 ? PeopleCounted : group.Count, Exhibits.Count, EstimatedMinutes, RobotVoice.WelcomeText));
                    group.StartTouch(1, Robot.transform, 1.5f, "출발 버튼");
                    touchSeen = group.TouchPressCount;
                    break;
                case Step.Move:
                    {
                        var ex = CurrentExhibit;
                        Robot.ScenarioLed = StatusLed.State.Moving;
                        if (g != null) { g.Rest(); g.ClearLook(); }
                        var leg = TakeLeg(ExhibitIndex);
                        nav.StartWaypoints(leg, ex != null ? ex.order + ". " + ex.titleKo : "");
                        group.StartFollowing(Robot.transform);
                        followPage = TouchPage.FollowMe(ex, ExhibitIndex + 1, Exhibits.Count, Exhibits, leg);
                        ShowPage(followPage);
                    }
                    break;
                case Step.Align:
                    {
                        var ex = CurrentExhibit;
                        nav.StartAlign(ex.PresenterPosition, ex.PresenterRotation);
                        group.GoViewing(ex, ex.PresenterPosition);
                        if (g != null) g.LookAt(ex.VisitorCenter + Vector3.up * 1.4f);   // 정렬하며 관람객이 올 쪽을 봄
                    }
                    break;
                case Step.Explain:
                    {
                        var ex = CurrentExhibit;
                        Robot.ScenarioLed = StatusLed.State.Docent;
                        if (g != null) { g.Present(ex); g.LookAt(LookTarget(ex)); }
                        // 해설 문장은 아래 자막 바에 한 문장씩. 문장이 많으면 해설 시간을 늘려 읽을 시간을 줌 (문장당 3.4 s)
                        narration = ExhibitContent.Get(ex).narration;
                        narrIdx = 0;
                        if (stagedDwell <= 0f) stepDuration = Mathf.Max(stepDuration, narration.Length * 3.4f);
                        ShowPage(TouchPage.Explain(ex, ExhibitIndex + 1, Exhibits.Count, narration.Length > 0 ? narration[0] : ex.description));
                        if (Robot.screen != null) Robot.screen.ClearActions();
                    }
                    break;
                case Step.Farewell:
                    Robot.ScenarioLed = StatusLed.State.Moving;
                    if (g != null) { g.Rest(); g.ClearLook(); }
                    {
                        var leg = TakeLeg(legs.Count - 1);
                        nav.StartWaypoints(leg, "출구 배웅");
                        group.StartFollowing(Robot.transform);
                        followPage = TouchPage.FollowMe(null, Exhibits.Count, Exhibits.Count, Exhibits, leg, "오늘 투어를 마치고 출구까지 안내해 드릴게요. 천천히 따라와 주세요.");
                        ShowPage(followPage);
                    }
                    break;
                case Step.Return:
                    {
                        Robot.ScenarioLed = StatusLed.State.Moving;
                        if (g != null) { g.Rest(); g.ClearLook(); }
                        lastRouteStage = RouteStage();
                        ShowPage(TouchPage.Moving("Robot Station (충전)", lastRouteStage));
                        var gates = new List<ExhibitionLayout.Gate>();
                        Vector3 pos = NavMath.Flat(Robot.transform.position);
                        if (pos.x > ExhibitionLayout.Split)
                        {
                            // 메인 전시장 안의 큰 우회 방향만 지도에서 경유점으로 잡고, 그 사이는 Tangent Bug 가 센서로 이동
                            var viaLeg = new List<Vector3> { pos };
                            viaLeg.AddRange(GridPlanner.RobotMap.PlanClear(pos, ExhibitionLayout.StorageDoorOutside, Mathf.Min(wallGap, 2f), 4f));
                            var via = GridPlanner.RobotMap.PushFromWalls(viaLeg, wallGap, 1.8f, 2f, 2.5f);
                            via.RemoveAt(0);
                            for (int i = 0; i < via.Count - 1; i++) gates.Add(new ExhibitionLayout.Gate(via[i], false, "경유점 " + (i + 1)));
                            gates.AddRange(ExhibitionLayout.GatesMainToStation());
                        }
                        else if (pos.z > ExhibitionLayout.StationNorth)
                        {
                            gates.Add(new ExhibitionLayout.Gate(ExhibitionLayout.ShutterStorageSide, false, "셔터 뒤 (Storage)"));
                            gates.Add(new ExhibitionLayout.Gate(ExhibitionLayout.ShutterStationSide, false, "셔터 앞 (Station)"));
                        }
                        Vector3 pre = Robot.dock != null ? Robot.dock.position + Robot.dock.forward * preDockDistance : pos;
                        nav.StartTangentBug(gates, pre, "도크 앞");
                    }
                    break;
                case Step.Docking:
                    Robot.ScenarioLed = StatusLed.State.Moving;
                    ShowPage(TouchPage.Moving("충전 도크", 0, "후진으로 도크에 결합합니다", "도킹 중입니다"));
                    if (Robot.dock != null) nav.StartDock(Robot.dock);
                    break;
                case Step.Done:
                    nav.Stop();
                    Robot.ScenarioLed = StatusLed.State.Off;
                    Robot.CurrentActivity = RobotController.Activity.Docked;
                    ShowPage(TouchPage.Standby("충전 중", "투어 참가자는 라운지 집결 구역으로 모여 주세요"));
                    Debug.Log("[Docent] " + Robot.robotName + " 투어 완료 → 도킹·충전");
                    break;
            }
        }

        void StartToGather()
        {
            Vector3 pos = NavMath.Flat(Robot.transform.position);
            var gates = new List<ExhibitionLayout.Gate>();
            var all = ExhibitionLayout.GatesStationToMain();
            if (pos.x < ExhibitionLayout.Split)
            {
                if (pos.z > ExhibitionLayout.StationNorth) gates.AddRange(all.GetRange(2, 2));   // 이미 Storage 안
                else gates.AddRange(all);
            }
            // 라운지 집결: Main 에서 벽 모서리(x 26.5, z 13.1)를 크게 돌아 들어감
            if (ExhibitionLayout.GatherInLounge(gatherRobotPosition) && !ExhibitionLayout.InLounge(pos))
                gates.Add(new ExhibitionLayout.Gate(ExhibitionLayout.LoungeApproach, false, "라운지 앞 (Main)"));
            nav.StartTangentBug(gates, gatherRobotPosition, "집결 위치 (라운지)");
        }

        void Update()
        {
            if (zoneRing != null && zoneRing.enabled != ARINavigator.ShowLines) zoneRing.enabled = ARINavigator.ShowLines;
            if (Robot == null || CurrentStep == Step.Idle || CurrentStep == Step.Done) return;
            if (Robot.EmergencyLatched)
            {
                DetailLine = "앱 긴급 정지 · 정지 해제 후 이어갑니다";
                return;
            }
            if (legs == null || legs.Count == 0 || nav == null || group == null)
            {
                // Play 중 스크립트 재컴파일(hot reload)로 내부 목록이 비었을 때 → 처음부터 다시
                Debug.LogWarning("[Docent] 스크립트가 다시 로드되어 투어를 처음부터 다시 시작합니다");
                var r = Robot; Begin(r); return;
            }
            float dt = Time.deltaTime;
            stepTime += dt;
            string action = Robot.screen != null ? Robot.screen.PopAction() : null;
            bool pressed = action == "depart" || action == "primary";
            UpdateEmergencyScreen(dt);
            DetailLine = "";
            if (nav.Failed) HandleNavFailure();
            if (noticeTimer > 0f)
            {
                noticeTimer -= dt;
                if (noticeTimer <= 0f)
                {
                    if (Robot.ScenarioLed == StatusLed.State.Caution && !announcing) Robot.ScenarioLed = StatusLed.State.Moving;
                    if (!announcing) AnnouncementLine = "";
                    if (!emergencyScreen && Robot.screen != null && Robot.screen.Page != null && Robot.screen.Page.kind == TouchPageKind.CautionCrowd) Robot.screen.ShowPage(followPage ?? lastPage);
                }
            }

            switch (CurrentStep)
            {
                case Step.Standby:
                    DetailLine = "사전 신청자 " + group.Count + "명이 집결 구역으로 이동 중";
                    {
                        int sec = Mathf.CeilToInt(StepRemaining);
                        if (sec != lastClockSec && Robot.screen != null) { lastClockSec = sec; Robot.screen.SetClock(Clock(sec)); }
                    }
                    if (stepTime >= stepDuration) Enter(Step.Depart, 0f);
                    break;

                case Step.Depart:
                    if (sub == 0) DetailLine = "후면 카메라: 도크 분리 확인 " + (DockMarkerSeen() ? "✓ (도크 표식 보임)" : "…");
                    else DetailLine = "LiDAR: 관문 " + (nav.TargetIndex + 1) + "/" + nav.TargetCount + " — " + nav.TargetName + "  (남은 거리 " + nav.DistanceToTarget.ToString("F1") + " m)";
                    UpdateRouteStage("집결 지점 (메인 전시장 입구)");
                    if (nav.Done)
                    {
                        if (sub == 0) { sub = 1; StartToGather(); }
                        else if (sub == 1) { sub = 2; nav.StartRotate(Quaternion.LookRotation(NavMath.Flat(gatherZoneCenter - gatherRobotPosition).normalized, Vector3.up)); }
                        else Enter(Step.Gather, 0f);
                    }
                    break;

                case Step.Gather:
                    {
                        int cam, lidarClusters;
                        CountPeopleAtGather(out cam, out lidarClusters);
                        PeopleCounted = cam;
                        if (Robot.gesture != null)
                        {
                            Vector3 f = NavMath.Flat(gatherZoneCenter - Robot.transform.position).normalized;
                            Vector3 side = Vector3.Cross(Vector3.up, f);
                            Robot.gesture.LookAt(gatherZoneCenter + side * Mathf.Sin(stepTime * 0.9f) * 1.8f + Vector3.up * 1.2f);   // 고개를 좌우로 돌리며 셈
                        }
                        if (!gatherTimedOut && stepTime >= gatherWaitLimit) gatherTimedOut = true;   // 오래 기다리면 최소 인원으로 출발
                        int need = StartCount;
                        DetailLine = "집결 확인: 정면 카메라 " + cam + "명 · LiDAR 사람 " + lidarClusters + "  (출발 기준 " + need + "명" + (gatherTimedOut ? ", 대기 시간 초과로 최소 인원" : "") + ")   [신청자 도착 " + group.ArrivedCount(gatherZoneCenter, gatherZoneRadius) + "/" + group.Count + "]";
                        int shown = Mathf.Min(cam, need);
                        if (shown != lastGatherCount) { lastGatherCount = shown; ShowPage(TouchPage.Gather(shown, need, group.Count)); }
                        countOkTimer = cam >= need ? countOkTimer + dt : 0f;
                        if (countOkTimer >= 1.5f) Enter(Step.Greet, greetTime);
                    }
                    break;

                case Step.Greet:
                    {
                        bool touched = group.TouchPressCount != touchSeen;
                        float limit = Mathf.Max(greetTime, 30f);
                        DetailLine = "정면 카메라: 인원 " + PeopleCounted + "명 확인 · 터치스크린: 참가자 " + (string.IsNullOrEmpty(group.TouchPhaseText) ? "-" : group.TouchPhaseText) +
                                     "  ([Enter] 로 바로 출발, " + Mathf.Max(0f, limit - stepTime).ToString("F0") + " s 뒤 자동)";
                        // 출발 버튼(참가자 터치 · Enter · 시간 초과) → "출발하겠습니다" 안내가 끝나면 이동
                        // 참가자가 먼저 눌러도 환영 안내 말이 끝난 뒤 출발 안내 (Enter 는 바로)
                        if (sub == 0 && ((touched && (voice == null || !voice.Speaking)) || pressed || stepTime >= limit))
                        {
                            sub = 1; speechTimer = 0f; group.CancelTouch();
                            if (Robot.screen != null) Robot.screen.SetCaption(RobotVoice.DepartText);
                            if (voice != null) voice.Say(RobotVoice.DepartText, RobotVoice.DepartClip, 0f);
                        }
                        if (sub == 1)
                        {
                            speechTimer += Time.unscaledDeltaTime;
                            DetailLine = "[안내 자막] \"" + RobotVoice.DepartText + "\"";
                            if ((voice == null || !voice.Speaking) || speechTimer > 8f) { ExhibitIndex = 0; Enter(Step.Move, 0f); }
                        }
                    }
                    break;

                case Step.Move:
                    UpdateGroupCheck(dt);
                    if (skipCrowdedExhibits && CheckCrowdAhead(dt)) break;
                    if (nav.Done) Enter(Step.Align, alignTimeout);
                    break;

                case Step.Align:
                    {
                        var ex = CurrentExhibit;
                        if (sub == 0)
                        {
                            DetailLine = ArtworkCheckText(ex);
                            if (skipCrowdedExhibits && CheckCrowdAhead(dt)) break;
                            if (nav.Done || stepTime >= stepDuration)
                            {
                                if (!nav.Done) nav.Stop();
                                // 관람객 쪽으로 몸 돌리기 (사람들이 관람 위치에 거의 도착한 뒤)
                                sub = 1; stepTime = 0f;
                            }
                        }
                        else if (sub == 1)
                        {
                            DetailLine = "관람객 쪽으로 몸 돌리는 중 (정면·후면 카메라로 찾은 사람 " + PeopleAround(5f) + "명)";
                            if (stepTime > 1.2f || group.Count == 0)
                            {
                                sub = 2; stepTime = 0f;
                                nav.StartRotate(FaceVisitorsRotation(ex));
                            }
                        }
                        else
                        {
                            DetailLine = "관람객 쪽으로 몸 돌리는 중";
                            if (nav.Done || stepTime > 6f)
                            {
                                if (!nav.Done) nav.Stop();
                                Enter(Step.Explain, ex != null ? ex.dwellTime * dwellScale : 8f);
                            }
                        }
                    }
                    break;

                case Step.Explain:
                    {
                        var ex = CurrentExhibit;
                        if (sub == 0)
                        {
                            DetailLine = "해설 중 — 관람객 " + PeopleAround(5f) + "명을 보며 설명, 팔은 작품 중심을 가리킴.  [Enter] 질문하기 (6 s 연장)" +
                                         (ex != null ? "\n  거리 설정: 로봇 " + ex.robotDistance.ToString("F2") + " m · 관람 " + ex.visitorDistance.ToString("F1") + " m" + (string.IsNullOrEmpty(ex.distanceNote) ? "" : " — " + ex.distanceNote) : "");
                            // 해설 문장 → 자막 바 (해설 시간 동안 고르게)
                            if (narration != null && narration.Length > 0)
                            {
                                int k = Mathf.Clamp(Mathf.FloorToInt(stepTime / Mathf.Max(0.1f, stepDuration) * narration.Length), 0, narration.Length - 1);
                                if (k != narrIdx && Robot.screen != null) { narrIdx = k; Robot.screen.SetCaption(narration[k]); }
                            }
                            if (action == "question") { StartQuestion(ex); break; }
                            if (action == "replay")
                            {
                                stepDuration = Mathf.Max(stepDuration, stepTime + (narration != null ? narration.Length : 1) * 3.4f);
                                stepTime = 0f; narrIdx = -1;
                                Debug.Log("[Docent] 다시 듣기 → 해설 처음부터");
                            }
                            if (Robot.gesture != null && ex != null) Robot.gesture.LookAt(LookTarget(ex));
                            if (stepTime >= stepDuration)
                            {
                                if (Robot.gesture != null) Robot.gesture.Rest();
                                string why;
                                if (announceBeforeMove && DepartBlocked(out why)) StartDepartNotice(why);
                                else GoNextExhibit();
                            }
                        }
                        else if (sub == 5)
                        {
                            UpdateQuestion(ex, dt, action);
                        }
                        else
                        {
                            // 이동 전 안내: 방송 + LED 주황·초록 번갈아 → 길이 열리면(1 s) 출발
                            float udt = dt;
                            departTimer += udt;
                            string why;
                            bool blocked = DepartBlocked(out why);
                            Robot.ScenarioLed = Mathf.Repeat(departTimer * 2f, 1f) < 0.5f ? StatusLed.State.Caution : StatusLed.State.Moving;
                            if (voice != null && voice.Say(RobotVoice.MoveOnText, RobotVoice.MoveOnClip, 14f)) AskMakeWay(NextHeading());
                            AnnouncementLine = "[안내 자막] \"" + RobotVoice.MoveOnText + "\"  · LED 주황/초록 깜빡임";
                            departClearT = blocked ? 0f : departClearT + udt;
                            DetailLine = "[이동 전 안내] " + (blocked ? why : "길이 열림") + " — " + (blocked ? "비켜 주기를 기다림 " + Mathf.Max(0f, departWaitMax - departTimer).ToString("F0") + " s" : "곧 출발");
                            if (departClearT >= 1.0f || departTimer >= departWaitMax)
                            {
                                Debug.Log("[Docent] 이동 전 안내 끝 → " + (departClearT >= 1.0f ? "길이 열려 출발" : "시간 초과, 천천히 출발 (APF·긴급 정지)") + " (" + departTimer.ToString("F1") + " s)");
                                if (!announcing) AnnouncementLine = "";
                                if (voice != null && !announcing) voice.ClearSubtitle();
                                GoNextExhibit();
                            }
                        }
                    }
                    break;

                case Step.Farewell:
                    if (sub == 0)
                    {
                        UpdateGroupCheck(dt);
                        if (nav.Done) { sub = 1; nav.StartRotate(ExitRot); }
                    }
                    else if (sub == 1)
                    {
                        DetailLine = "출구 도착 — 방향 맞춤";
                        if (nav.Done)
                        {
                            sub = 2; stepTime = 0f;
                            group.GoFarewell(Robot.transform.position, Robot.transform.forward);
                            Robot.ScenarioLed = StatusLed.State.Docent;
                            if (Robot.gesture != null) { Robot.gesture.Rest(); Robot.gesture.LookAt(Robot.transform.position + Robot.transform.forward * 2.5f + Vector3.up * 1.4f); }
                            Robot.ProximityAlerts = false;    // 서서 배웅 → 사람이 다가와도 경고 없음
                            // 설문 참여자: 한 명씩 surveyChance 확률로 (최소 1명, 전원은 아님) → 09 투어 마무리 ~ 14 작별 (SurveyFlow)
                            surveyWant = 0;
                            for (int i = 0; i < group.Count; i++) if (Random.value < surveyChance) surveyWant++;
                            surveyWant = group.Count <= 1 ? group.Count : Mathf.Clamp(surveyWant, 1, group.Count - 1);
                            survey = new SurveyFlow(Robot, group, voice, Exhibits, new HashSet<Exhibit>(Skipped));
                            emergencyScreen = false;
                            survey.Begin(surveyWant);
                            if (Robot.screen != null) lastPage = Robot.screen.Page;
                        }
                    }
                    else
                    {
                        // 09 투어 마무리 → 10 설문 시작 → 11 문항 → 12 의견 → 13 완료 (다음 분) → 14 작별
                        FaceSurveyPerson();
                        bool fin = survey == null || survey.Tick(dt, action);
                        if (Robot.screen != null) lastPage = Robot.screen.Page;
                        DetailLine = "터치스크린 설문: " + (survey != null ? survey.Status : "") + (string.IsNullOrEmpty(group.TouchPhaseText) ? "" : "  · " + group.TouchPhaseText) +
                                     "\n  (HUD 터치스크린 패널을 클릭하거나 Enter 로 직접 응답할 수 있음)";
                        if (fin || stepTime > 240f) { survey = null; group.ReleaseAll(); Enter(Step.Return, 0f); }
                    }
                    break;

                case Step.Return:
                    DetailLine = "LiDAR·정면 카메라: 관문 " + (nav.TargetIndex + 1) + "/" + nav.TargetCount + " — " + nav.TargetName + "  (남은 거리 " + nav.DistanceToTarget.ToString("F1") + " m)";
                    UpdateRouteStage("Robot Station (충전)");
                    if (nav.Done) Enter(Step.Docking, 0f);
                    break;

                case Step.Docking:
                    DetailLine = "후면 카메라: 도크 표식 " + (DockMarkerSeen() ? "✓ 인식" : "찾는 중") + " · LiDAR 뒤쪽 거리 " + RearClearance().ToString("F2") + " m";
                    if (nav.Done) Enter(Step.Done, 0f);
                    break;
            }
            SensorLine = SensorText(CurrentStep, nav != null && nav.EmergencyActive);
        }

        // ============================================================ 터치스크린 도우미
        static string Clock(float seconds)
        {
            int t = Mathf.Max(0, Mathf.CeilToInt(seconds));
            return (t / 60).ToString("00") + ":" + (t % 60).ToString("00");
        }

        void UpdateRouteStage(string dest)
        {
            int st = RouteStage();
            if (st == lastRouteStage) return;
            lastRouteStage = st;
            ShowPage(TouchPage.Moving(dest, st));
        }

        // ---- 08 질문하기: 관람객 질문(시뮬레이션: 자주 묻는 질문 중 하나) → 답 → 해설로 복귀
        void StartQuestion(Exhibit ex)
        {
            sub = 5; qPhase = 0; qTimer = 0f; qFaq = Random.Range(0, ExhibitContent.Faq.Length);
            qSavedStepTime = stepTime;
            ShowPage(TouchPage.Question(ex, ExhibitIndex + 1, Exhibits.Count, true, "", ""));
            Debug.Log("[Docent] 질문하기 → 듣는 중");
        }

        void UpdateQuestion(Exhibit ex, float dt, string action)
        {
            qTimer += dt;
            stepTime = qSavedStepTime;   // 질문하는 동안 해설 시간은 멈춤
            DetailLine = "질문하기 — " + (qPhase == 0 ? "마이크로 듣는 중 (자주 묻는 질문을 클릭해도 됨)" : qPhase == 1 ? "답변 중" : "") + "  [해설로 돌아가기] 또는 Enter";
            if (action == "back" || action == "primary") { EndQuestion(ex); return; }
            if (action != null && action.StartsWith("faq")) { int i; if (int.TryParse(action.Substring(3), out i)) Answer(ex, i); return; }
            if (qPhase == 0 && qTimer > 2.6f) Answer(ex, qFaq);          // 시뮬레이션: 관람객이 질문함
            else if (qPhase == 1 && qTimer > 7f) EndQuestion(ex);         // 답을 다 보여 주면 해설로
        }

        void Answer(Exhibit ex, int i)
        {
            i = Mathf.Clamp(i, 0, ExhibitContent.Faq.Length - 1);
            qPhase = 1; qTimer = 0f;
            string q = ExhibitContent.Faq[i], a = ExhibitContent.Answer(ex, i);
            ShowPage(TouchPage.Question(ex, ExhibitIndex + 1, Exhibits.Count, false, "“" + q + "”", a));
            if (Robot.screen != null) Robot.screen.SetCaption(a);
            Debug.Log("[Docent] 질문: " + q + " → " + a);
        }

        void EndQuestion(Exhibit ex)
        {
            sub = 0; stepTime = qSavedStepTime;
            stepDuration = Mathf.Max(stepDuration, stepTime + 4f);
            ShowPage(TouchPage.Explain(ex, ExhibitIndex + 1, Exhibits.Count, narration != null && narrIdx >= 0 && narrIdx < narration.Length ? narration[narrIdx] : ""));
        }

        // ============================================================ 돌발 상황 대처
        /// <summary>다음 이동에 쓸 경로: 혼잡으로 다시 계획한 경로가 있으면 그것(1회), 없으면 미리 만든 구간</summary>
        List<Vector3> TakeLeg(int i)
        {
            if (pendingPath != null) { var p = pendingPath; pendingPath = null; return p; }
            return legs[Mathf.Clamp(i, 0, legs.Count - 1)];
        }

        void GoNextExhibit()
        {
            ExhibitIndex++;
            if (ExhibitIndex < Exhibits.Count) Enter(Step.Move, 0f);
            else Enter(Step.Farewell, farewellTime);
        }

        /// <summary>지금 위치에서 to 까지 (로봇 지도 · 벽 거리 선호) — 혼잡으로 순서를 바꿀 때</summary>
        List<Vector3> PlanFrom(Vector3 from, Vector3 to)
        {
            var map = GridPlanner.RobotMap;
            from = NavMath.Flat(from); to = NavMath.Flat(to);
            var leg = new List<Vector3> { from };
            var p = map.PlanClear(from, to, Mathf.Min(wallGap, 2f), 4f);
            if (p.Count == 0) p.Add(to);
            leg.AddRange(p);
            if (wallGap > 2f) leg = map.PushFromWalls(leg, wallGap, 1.8f, 2f, 2.5f);
            return leg;
        }

        /// <summary>정면 카메라로 본 사람 중 작품 앞(관람 영역 +1 m, 해설 위치 1.5 m)에 있는 사람 수 (투어 참가자 제외)</summary>
        int CountCrowdAt(Exhibit ex)
        {
            if (ex == null || Robot.frontDetector == null) return 0;
            var set = new HashSet<Transform>();
            Vector3 vc = NavMath.Flat(ex.VisitorCenter), pp = NavMath.Flat(ex.PresenterPosition);
            foreach (var sn in Robot.frontDetector.Visible)
            {
                if (sn.target == null || group.IsMember(sn.target)) continue;
                Vector3 q = NavMath.Flat(sn.target.position);
                if ((q - vc).magnitude <= ex.visitorZoneRadius + 1.0f || (q - pp).magnitude <= 1.5f) set.Add(sn.target);
            }
            return set.Count;
        }

        /// <summary>⑤ 이동·⑥ 정렬 중: 다음 작품 앞이 붐비면(crowdThreshold 이상 1 s) 건너뛰고 다음 작품으로. 건너뛰었으면 true</summary>
        bool CheckCrowdAhead(float dt)
        {
            var ex = CurrentExhibit;
            if (ex == null) return false;
            float d = NavMath.Flat(ex.PresenterPosition - Robot.transform.position).magnitude;
            if (d > crowdCheckDistance) { crowdTimer = 0f; return false; }
            int cnt = CountCrowdAt(ex);
            LastCrowdCount = cnt;
            DetailLine += (DetailLine.Length > 0 ? "\n  " : "") + "정면 카메라: " + ex.order + "번 작품 앞 " + cnt + "명 (참가자 제외 · " + crowdThreshold + "명 이상이면 다음 작품 먼저)";
            crowdTimer = cnt >= crowdThreshold ? crowdTimer + dt : 0f;
            if (crowdTimer < 1.0f) return false;
            SkipCrowded(ex, cnt);
            return true;
        }

        void SkipCrowded(Exhibit ex, int cnt)
        {
            Skipped.Add(ex);
            Debug.Log("[Docent] " + ex.DisplayTitle + " 앞 혼잡 (정면 카메라 " + cnt + "명) → 건너뛰고 다음 작품으로");
            ExhibitIndex++;
            bool last = ExhibitIndex >= Exhibits.Count;
            Vector3 to = last ? ExitPos : Exhibits[ExhibitIndex].PresenterPosition;
            pendingPath = PlanFrom(Robot.transform.position, to);
            if (last) Enter(Step.Farewell, farewellTime); else Enter(Step.Move, 0f);
            // 알림: 음성 + 화면 + 주황 LED (4 s)
            if (voice != null) voice.Say(RobotVoice.CrowdSkipText, RobotVoice.CrowdSkipClip, 0f);
            AnnouncementLine = "[안내 자막] \"" + RobotVoice.CrowdSkipText + "\"";
            Robot.ScenarioLed = StatusLed.State.Caution;
            noticeTimer = 4f;
            var crowd = TouchPage.Crowd(last ? null : Exhibits[ExhibitIndex]);
            if (last) crowd.sub = "출구로 먼저 안내할게요";
            if (Robot.screen != null && !emergencyScreen) Robot.screen.ShowPage(crowd);   // 4 s 뒤 이동 화면(06)으로
        }

        /// <summary>해설 끝에 다음으로 갈 방향 (다음 구간에서 로봇 1.2 m 밖 첫 점)</summary>
        Vector3 NextHeading()
        {
            int i = ExhibitIndex + 1 < Exhibits.Count ? ExhibitIndex + 1 : legs.Count - 1;
            var leg = legs[Mathf.Clamp(i, 0, legs.Count - 1)];
            Vector3 pos = NavMath.Flat(Robot.transform.position);
            foreach (var q in leg) { Vector3 d = NavMath.Flat(q) - pos; if (d.magnitude > 1.2f) return d.normalized; }
            return NavMath.Flat(Robot.transform.forward).normalized;
        }

        /// <summary>해설 끝에 바로 움직이면 안 될 만큼 붐비는지 (LiDAR: 가려는 쪽 · 카메라: 둘레 인원)</summary>
        bool DepartBlocked(out string why)
        {
            why = "";
            Vector3 head = NextHeading();
            float frontMin = float.PositiveInfinity;
            RangeScanSource src = Robot.fusion != null ? (RangeScanSource)Robot.fusion : Robot.lidar;
            if (src != null && src.Ready && src.Dynamic != null)
                for (int i = 0; i < src.Ranges.Length; i++)
                {
                    if (!src.Hit[i] || !src.Dynamic[i]) continue;
                    if (Vector3.Angle(NavMath.Flat(src.DirFromAngle(src.Angles[i])), head) <= 70f) frontMin = Mathf.Min(frontMin, src.Ranges[i]);
                }
            var ring = new HashSet<Transform>();
            if (Robot.frontDetector != null) foreach (var sn in Robot.frontDetector.Visible) if (sn.target != null && sn.distance <= departCrowdRadius) ring.Add(sn.target);
            if (Robot.rearDetector != null) foreach (var sn in Robot.rearDetector.Visible) if (sn.target != null && sn.distance <= departCrowdRadius) ring.Add(sn.target);
            bool front = frontMin < departClearDistance, crowd = ring.Count >= 3;
            if (front) why = "LiDAR: 가려는 쪽 " + frontMin.ToString("F1") + " m 에 사람";
            if (crowd) why += (why.Length > 0 ? " · " : "") + "카메라: 로봇 둘레 " + departCrowdRadius.ToString("F1") + " m 안 " + ring.Count + "명";
            return front || crowd;
        }

        void StartDepartNotice(string why)
        {
            sub = 1; departTimer = 0f; departClearT = 0f;
            Debug.Log("[Docent] 해설 끝 — 주변이 붐벼 이동 전 안내 (" + why + ")");
            ShowPage(TouchPage.MakeWay("다음 작품으로\n이동합니다", "설명을 마쳤습니다. 아리가 지나갈 수 있게 길을 조금만 비켜 주세요", RobotVoice.MoveOnText));
            if (voice != null) voice.Say(RobotVoice.MoveOnText, RobotVoice.MoveOnClip, 0f);
            AskMakeWay(NextHeading());
        }

        /// <summary>로봇이 갈 쪽(heading) 반쪽 · 3.5 m 안 사람들에게 비켜 달라고 함 (방송을 들은 사람이 비켜섬)</summary>
        void AskMakeWay(Vector3 heading)
        {
            Vector3 rp = Robot.transform.position;
            foreach (var w in RandomWalker.All)
            {
                if (w == null) continue;
                Vector3 rel = NavMath.Flat(w.transform.position - rp);
                if (rel.magnitude < 3.5f && Vector3.Dot(rel, heading) > -0.5f) w.MakeWay(rp, heading);
            }
        }

        // ============================================================ 센서 판단
        /// <summary>⑤⑧ 이동 중 후면 카메라로 따라오는 사람 확인. 절반 이상이 groupLagDistance 안에 안 보이면 잠시 기다림</summary>
        void UpdateGroupCheck(float dt)
        {
            int need = Mathf.CeilToInt(group.Count * 0.5f), seen = 0;
            var seenSet = new HashSet<Transform>();
            if (Robot.rearDetector != null) foreach (var s in Robot.rearDetector.Visible) if (s.distance <= groupLagDistance && group.IsMember(s.target)) seenSet.Add(s.target);
            if (Robot.frontDetector != null) foreach (var s in Robot.frontDetector.Visible) if (s.distance <= groupLagDistance && group.IsMember(s.target)) seenSet.Add(s.target);
            seen = seenSet.Count;
            int seenFar = 0;
            if (Robot.rearDetector != null) foreach (var s in Robot.rearDetector.Visible) if (group.IsMember(s.target)) seenFar++;
            if (Robot.frontDetector != null) foreach (var s in Robot.frontDetector.Visible) if (group.IsMember(s.target)) seenFar++;
            bool active = group.Count > 0 && nav.DistanceToTarget > 1.5f && stepTime > 4f;
            // 조금 처지면(가까이 보이는 사람이 절반 미만) 멈추지 않고 45 % 속도로 천천히,
            // 아무도 안 보일 때만 잠깐(최대 maxGroupWait, 기본 6 s) 멈춰 기다린다
            bool slow = active && seen < need;
            bool lost = active && seenFar == 0;
            if (lost) holdTimer += dt; else holdTimer = 0f;
            if (!waitForGroup) { slow = false; lost = false; holdTimer = 0f; }   // 기본: 사람이 다 안 보여도 경로대로 계속
            nav.speedScale = slow ? 0.45f : 1f;
            nav.holdForGroup = lost && holdTimer < Mathf.Min(maxGroupWait, 6f);
            DetailLine = "후면 카메라: 따라오는 사람 " + seen + "/" + group.Count + "명" +
                         (nav.holdForGroup ? "  → 아무도 안 보여 잠깐 기다림 " + holdTimer.ToString("F0") + " s" : slow ? "  → 천천히 (45 %)" : "") +
                         "   경로점 " + (nav.TargetIndex + 1) + "/" + nav.TargetCount;
        }

        void CountPeopleAtGather(out int cam, out int lidarClusters)
        {
            float now = Time.time;
            if (Robot.frontDetector != null)
                foreach (var s in Robot.frontDetector.Visible)
                    if (s.target != null && NavMath.Flat(s.target.position - gatherZoneCenter).magnitude <= gatherZoneRadius + 0.3f) seenAt[s.target] = now;
            cam = 0;
            var drop = new List<Transform>();
            foreach (var kv in seenAt)
            {
                if (kv.Key == null || now - kv.Value > 4f || NavMath.Flat(kv.Key.position - gatherZoneCenter).magnitude > gatherZoneRadius + 0.5f) drop.Add(kv.Key);
                else cam++;
            }
            foreach (var t in drop) seenAt.Remove(t);
            // LiDAR: 집결 구역 안 사람 점들을 무리(다리 높이 단면)로 묶어 셈
            lidarClusters = 0;
            var l = Robot.lidar;
            if (l != null && l.Ready)
            {
                Vector3 prev = Vector3.positiveInfinity;
                for (int i = 0; i < l.Ranges.Length; i++)
                {
                    if (!l.Hit[i] || l.Dynamic == null || !l.Dynamic[i]) { prev = Vector3.positiveInfinity; continue; }
                    Vector3 p = NavMath.Flat(l.Points[i]);
                    if ((p - gatherZoneCenter).magnitude > gatherZoneRadius + 0.3f) { prev = Vector3.positiveInfinity; continue; }
                    if (float.IsInfinity(prev.x) || (p - prev).magnitude > 0.35f) lidarClusters++;
                    prev = p;
                }
            }
        }

        /// <summary>정면 + 후면 카메라로 본 사람들 (중복 제거)</summary>
        List<Transform> PeopleSeen(float maxDist)
        {
            var list = new List<Transform>();
            if (Robot.frontDetector != null) foreach (var s in Robot.frontDetector.Visible) if (s.target != null && s.distance < maxDist && !list.Contains(s.target)) list.Add(s.target);
            if (Robot.rearDetector != null) foreach (var s in Robot.rearDetector.Visible) if (s.target != null && s.distance < maxDist && !list.Contains(s.target)) list.Add(s.target);
            return list;
        }

        int PeopleAround(float maxDist) { return PeopleSeen(maxDist).Count; }

        /// <summary>카메라로 찾은 관람객 무리의 중심 (없으면 fallback). 투어 참가자를 우선</summary>
        Vector3 GroupCenter(Vector3 fallback)
        {
            var seen = PeopleSeen(5f);
            Vector3 sum = Vector3.zero; int k = 0;
            foreach (var t in seen) if (group != null && group.IsMember(t)) { sum += t.position; k++; }
            if (k == 0) foreach (var t in seen) { sum += t.position; k++; }
            return k > 0 ? NavMath.Flat(sum / k) : fallback;
        }

        /// <summary>고개가 볼 곳: 관람객 무리 중심의 얼굴 높이</summary>
        Vector3 LookTarget(Exhibit ex) { return GroupCenter(ex.VisitorCenter) + Vector3.up * 1.45f; }

        /// <summary>해설 때 몸 방향: 관람객 무리 쪽. 단, 팔로 작품을 가리킬 수 있도록 작품이 정면 ±115° 안에 남게</summary>
        Quaternion FaceVisitorsRotation(Exhibit ex)
        {
            Vector3 pos = NavMath.Flat(Robot.transform.position);
            Vector3 toGroup = NavMath.Flat(GroupCenter(ex.VisitorCenter) - pos);
            if (toGroup.sqrMagnitude < 0.04f) return ex.PresenterRotation;
            Vector3 toArt = NavMath.Flat(ex.ArtCenter - pos);
            float yawGroup = Mathf.Atan2(toGroup.x, toGroup.z) * Mathf.Rad2Deg;
            if (toArt.sqrMagnitude > 0.01f)
            {
                float yawArt = Mathf.Atan2(toArt.x, toArt.z) * Mathf.Rad2Deg;
                float diff = Mathf.DeltaAngle(yawArt, yawGroup);
                if (Mathf.Abs(diff) > 115f) yawGroup = yawArt + Mathf.Sign(diff) * 115f;
            }
            return Quaternion.Euler(0f, yawGroup, 0f);
        }

        string ArtworkCheckText(Exhibit ex)
        {
            if (ex == null) return "";
            bool camOk = false;
            if (Robot.cameraView != null)
            {
                Transform c = Robot.cameraView.transform;
                Vector3 v = ex.ArtCenter - c.position;
                float ang = Vector3.Angle(NavMath.Flat(c.forward), NavMath.Flat(v));
                RaycastHit h;
                bool blocked = Physics.Raycast(c.position, v.normalized, out h, v.magnitude - 0.25f, SimLayers.ObstacleMask, QueryTriggerInteraction.Ignore) && !h.transform.IsChildOf(ex.transform);
                camOk = ang < 31f && !blocked;
            }
            string lid = "-";
            if (!ex.IsFreeStanding)
            {
                RaycastHit h;
                Vector3 o = Robot.transform.position + Vector3.up * 0.3f;
                if (Physics.Raycast(o, -ex.FrontNormal, out h, 5f, SimLayers.ObstacleMask, QueryTriggerInteraction.Ignore)) lid = h.distance.ToString("F2") + " m";
            }
            else lid = NavMath.Flat(Robot.transform.position - ex.FloorCenter).magnitude.ToString("F2") + " m (조각 중심)";
            return "정렬: 정면 카메라 작품 인식 " + (camOk ? "✓" : "…") + " · LiDAR 작품 벽까지 " + lid + " (설정 " + ex.robotDistance.ToString("F2") + " m, 측면 " + ex.robotSideGap.ToString("F2") + " m)";
        }

        bool DockMarkerSeen()
        {
            if (Robot.dock == null || Robot.rearDetector == null) return false;
            Transform c = Robot.rearDetector.transform;
            Vector3 marker = Robot.dock.position - Robot.dock.forward * 0.8f + Vector3.up * 0.3f;
            Vector3 v = marker - c.position;
            return NavMath.Flat(v).magnitude < 4f && Vector3.Angle(NavMath.Flat(c.forward), NavMath.Flat(v)) < Robot.rearDetector.hfovDeg * 0.5f;
        }

        float RearClearance()
        {
            var s = Robot.lidar;
            return s != null && s.Ready ? s.MinRangeInSector(Mathf.PI, 20f * Mathf.Deg2Rad) : float.PositiveInfinity;
        }

        /// <summary>
        /// 설문 중: 화면을 쓰러 오는 사람(없으면 참가자들 가운데) 쪽으로 몸을 돌리고 고개로 그 사람을 본다 (2026-11-11).
        /// 사람은 자기가 서 있는 쪽에서 다가오므로(TourGroup.StartTouch fromOwnSide) 화면이 그 사람을 향하게 된다.
        /// </summary>
        void FaceSurveyPerson()
        {
            if (group == null || Robot == null || nav == null) return;
            Transform who = group.ToucherTransform;
            Vector3 rp = NavMath.Flat(Robot.transform.position);
            Vector3 focus = who != null ? NavMath.Flat(who.position) : group.GroupCenter(rp + NavMath.Flat(Robot.transform.forward) * 2f);
            Vector3 d = focus - rp;
            if (d.sqrMagnitude < 0.09f) return;
            if (Robot.gesture != null)
            {
                if (who != null) Robot.gesture.LookAt(who);
                else Robot.gesture.LookAt(focus + Vector3.up * 1.4f);
            }
            float ang = Vector3.Angle(NavMath.Flat(Robot.transform.forward), d);
            if (nav.Done && ang > 12f) nav.StartRotate(Quaternion.LookRotation(d.normalized, Vector3.up));
        }

        void HandleNavFailure()
        {
            Debug.LogWarning("[Docent] 이동 실패 (" + StepLabel(CurrentStep) + ") → 현재 목표로 옮기고 계속합니다");
            DetailLine = "[대체] 이동 실패 → 목표 위치로 옮김";
            Vector3 target = Robot.transform.position;
            if (CurrentStep == Step.Depart) target = gatherRobotPosition;
            else if (CurrentStep == Step.Move || CurrentStep == Step.Align) target = CurrentExhibit != null ? CurrentExhibit.PresenterPosition : target;
            else if (CurrentStep == Step.Farewell) target = ExitPos;
            else if (CurrentStep == Step.Return && Robot.dock != null) target = Robot.dock.position + Robot.dock.forward * preDockDistance;
            Robot.TeleportTo(target, Robot.transform.rotation);
            nav.Stop();
            // Done 처럼 다음으로 진행
            switch (CurrentStep)
            {
                case Step.Depart: sub = 2; nav.StartRotate(Quaternion.LookRotation(NavMath.Flat(gatherZoneCenter - gatherRobotPosition).normalized, Vector3.up)); break;
                case Step.Move: Enter(Step.Align, alignTimeout); break;
                case Step.Farewell: sub = 1; nav.StartRotate(ExitRot); break;
                case Step.Return: Enter(Step.Docking, 0f); break;
                default: break;
            }
        }

        // ============================================================ 표시용
        static readonly string[] SensorNames = { "정면카메라", "후면카메라", "LiDAR", "LED", "터치스크린" };

        /// <summary>발표자료 Task × Sensor 표 (0 = 안 씀, 1 = ○ 보조, 2 = ● 주)</summary>
        static int[] SensorUse(Step s)
        {
            switch (s)
            {
                case Step.Standby: return new[] { 0, 0, 0, 1, 2 };
                case Step.Depart: return new[] { 0, 1, 2, 0, 0 };
                case Step.Gather: return new[] { 1, 0, 2, 0, 0 };
                case Step.Greet: return new[] { 2, 0, 1, 1, 2 };
                case Step.Move: return new[] { 2, 2, 2, 1, 0 };
                case Step.Align: return new[] { 2, 0, 1, 0, 0 };
                case Step.Explain: return new[] { 1, 0, 0, 1, 2 };
                case Step.Farewell: return new[] { 1, 2, 2, 0, 2 };
                case Step.Return: return new[] { 2, 0, 2, 0, 0 };
                case Step.Docking: return new[] { 0, 2, 2, 1, 1 };
                default: return new[] { 0, 0, 0, 0, 0 };
            }
        }

        static string SensorText(Step s, bool emergency)
        {
            int[] u = emergency ? new[] { 2, 0, 2, 2, 1 } : SensorUse(s);
            var sb = new System.Text.StringBuilder(emergency ? "센서 (긴급 정지): " : "센서: ");
            for (int i = 0; i < u.Length; i++)
            {
                if (u[i] == 0) continue;
                sb.Append(SensorNames[i]).Append(u[i] == 2 ? "● " : "○ ");
            }
            return sb.ToString();
        }

        public static string StepLabel(Step s)
        {
            switch (s)
            {
                case Step.Standby: return "① 대기";
                case Step.Depart: return "② 출발";
                case Step.Gather: return "③ 집결";
                case Step.Greet: return "④ 맞이";
                case Step.Move: return "⑤ 이동";
                case Step.Align: return "⑥ 정렬";
                case Step.Explain: return "⑦ 해설";
                case Step.Farewell: return "⑧ 배웅";
                case Step.Return: return "⑨ 복귀";
                case Step.Docking: return "⑩ 도킹";
                case Step.Done: return "완료 (충전)";
                default: return "-";
            }
        }
    }
}
