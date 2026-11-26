// ARI Unity Lab - SituationScenario: 특정 상황 시뮬레이션 (숫자키 2, 2026-11-05 개편)
//   2 를 누르면 현재 상황을 시작하고, 상황 모드에서 다시 2 를 누르면 다음 상황으로 넘어간다. Esc = 중지.
//   ①②③ 은 도슨트 투어를 중간 단계부터 시작(DocentTour.BeginStaged)하고 관람객을 연출한다.
//   로봇의 판단·대처는 DocentTour / ARINavigator 에 들어 있어서 보통 투어(키 1)에서도 같은 일이 생기면 똑같이 동작한다.
//
//     ① CrowdedSkip   : 다음 작품(대형 벽화) 앞에 관람객 13명이 몰려 있음 → 로봇이 이동 중 정면 카메라로 세어
//                       5명 이상이면 "작품 앞이 붐벼서 다음 작품을 먼저 안내할게요" (음성·화면·주황 LED) → 다음 작품으로
//     ② MoveOnNotice  : 해설 중 로봇 둘레·가려는 쪽에 관람객 11명이 몰림 → 해설이 끝나면 바로 움직이지 않고
//                       "다음 작품으로 이동합니다. 길을 비켜 주세요" + LED 주황·초록 번갈아 → 사람들이 비켜서면 출발
//     ③ RushStop      : 로봇이 이동 중일 때 관람객이 앞에서 빠르게(2.6 m/s) 달려옴 → 다가오는 속도로 돌진을 감지해
//                       0.5 m 전에 미리 긴급 정지 (빨강 깜빡 LED · "위험합니다. 잠시 멈추겠습니다" · 화면) → 물러나면 재개 (3번 반복)
//     ④ ManualAvoid   : 관람객이 로봇 앞을 가로지르고 마주 걸어오는 통로에서, 방향키로 로봇을 몰아 초록 목표 원까지 가기.
//                       안전 보조(B 로 켜기/끄기): 앞 0.5 m 안 사람 → 앞으로 못 감 + 음성, 1.2 m 안 → 감속. 근접 횟수·최소 거리 기록
//     ⑤ LowBattery    : 배터리 15 % → 주의(주황), 복귀 안내
//     ⑥ EmergencyStop : 긴급 정지 버튼 → 긴급(빨강 깜빡임)
using System.Collections.Generic;
using UnityEngine;

namespace ARILab
{
    public class SituationScenario : MonoBehaviour
    {
        public enum Situation { CrowdedSkip, MoveOnNotice, RushStop, ManualAvoid, LowBattery, EmergencyStop }

        public Situation current = Situation.CrowdedSkip;

        [Header("① 작품 앞 혼잡")]
        [Tooltip("사람을 모을 작품 번호 (3 = 대형 벽화). 로봇은 그 앞 작품에서 출발해 이 작품으로 가다가 건너뜀")]
        public int crowdExhibitOrder = 3;
        [Tooltip("작품 앞에 몰리는 사람 수 (관람 영역 + 로봇 해설 자리 주변 3명)")]
        public int crowdPeople = 13;   // (이전 이름 crowdSize — 씬에 저장된 예전 값 6 이 덮어쓰지 않도록 이름을 바꿈)
        [Tooltip("①②③ 도슨트 참가자 수")]
        public int participants = 3;

        [Header("② 해설 끝 이동 안내")]
        [Tooltip("해설하는 작품 번호 (2 = 별이 빛나는 밤)")]
        public int noticeExhibitOrder = 2;
        [Tooltip("해설 중 로봇 둘레에 몰리는 사람 수 (안쪽 1.0~1.4 m 9명 + 바깥 1.8~2.1 m)")]
        public int aroundRobotPeople = 11;
        [Tooltip("시연용 짧은 해설 시간 s")]
        public float noticeDwell = 7f;

        [Header("③ 돌진")]
        [Tooltip("로봇이 이 작품으로 가는 구간에서 돌진 (5 = 조각상, 4번 초상화에서 출발)")]
        public int rushLegExhibitOrder = 5;
        public float rushSpeed = 2.6f;
        public int rushRepeats = 3;

        [Header("④ 수동 조종")]
        public Vector3 manualStart = new Vector3(34.5f, 0f, 11.5f);
        public Vector3 manualGoal = new Vector3(47.5f, 0f, 11.5f);
        public bool safetyAssist = true;

        public bool Running { get; private set; }
        public RobotController Robot { get; private set; }
        public string Info { get; private set; } = "";
        /// <summary>④ 처럼 방향키로 로봇을 조종하는 상황 (ScenarioSelector 가 키보드를 로봇에 줌)</summary>
        public bool ManualDriving { get { return Running && current == Situation.ManualAvoid; } }

        DocentTour docent;
        bool startedDocent;
        readonly List<RandomWalker> forced = new List<RandomWalker>();
        float savedBattery;
        float t;
        System.Random rng = new System.Random(1105);

        // ③
        RandomWalker runner; int rushPhase, rushCount; float rushTimer; Vector3 rushStartPos; string rushLog = "";
        // ④
        GameObject goalMarker; float bestDist; int closeEvents, contactEvents; bool wasClose, wasContact, goalReached; float driveTime;
        RobotVoice voice;

        public static string Label(Situation s)
        {
            switch (s)
            {
                case Situation.CrowdedSkip: return "① 작품 앞 혼잡 → 다음 작품으로";
                case Situation.MoveOnNotice: return "② 해설 끝 · 주변 붐빔 → 음성·LED 이동 안내";
                case Situation.RushStop: return "③ 갑자기 돌진 → 긴급 정지";
                case Situation.ManualAvoid: return "④ 관람객 사이 수동 조종 (방향키로 피하기)";
                case Situation.LowBattery: return "⑤ 배터리 부족";
                default: return "⑥ 긴급 정지 버튼";
            }
        }

        // ============================================================ 시작 · 다음 · 중지
        public void Begin(RobotController robot, Situation s)
        {
            Stop();
            Robot = robot; current = s; Running = true; t = 0f;
            robot.CurrentActivity = RobotController.Activity.Situation;
            docent = GetComponent<DocentTour>();
            if (docent == null) docent = SceneQuery.FindFirst<DocentTour>();
            voice = robot.GetComponent<RobotVoice>();
            if (voice == null) voice = robot.gameObject.AddComponent<RobotVoice>();
            var scr = robot.screen;
            switch (s)
            {
                case Situation.CrowdedSkip: BeginCrowdedSkip(); break;
                case Situation.MoveOnNotice: BeginMoveOnNotice(); break;
                case Situation.RushStop: BeginRush(); break;
                case Situation.ManualAvoid: BeginManual(); break;
                case Situation.LowBattery:
                    savedBattery = robot.battery;
                    robot.battery = 15f;
                    robot.ScenarioLed = StatusLed.State.Caution;
                    Info = "배터리 15 % → 복귀 필요";
                    if (scr != null) scr.ShowPage(TouchPage.Battery(robot.battery));
                    break;
                case Situation.EmergencyStop:
                    robot.EmergencyLatched = true;
                    Info = "긴급 정지 (Esc 로 해제)";
                    if (scr != null) scr.ShowPage(TouchPage.Emergency());
                    break;
            }
            Debug.Log("[Situation] " + robot.robotName + " : " + Label(s) + " — " + Info);
        }

        public void Next(RobotController robot)
        {
            int n = System.Enum.GetValues(typeof(Situation)).Length;
            Begin(robot, (Situation)(((int)current + 1) % n));
        }

        public void Stop()
        {
            if (startedDocent && docent != null && docent.Running) docent.Stop();
            startedDocent = false;
            foreach (var w in forced) if (w != null) w.ReleaseForce();
            forced.Clear();
            runner = null;
            if (goalMarker != null) Destroy(goalMarker);
            goalMarker = null;
            if (Robot != null)
            {
                if (current == Situation.LowBattery && Running) Robot.battery = savedBattery;
                Robot.EmergencyLatched = false;
                Robot.ScenarioLed = StatusLed.State.Off;
                Robot.ProximityAlerts = true;
                if (Robot.drive != null) Robot.drive.manualForwardScale = 1f;
                Robot.CurrentActivity = Robot.IsDocked ? RobotController.Activity.Docked : RobotController.Activity.Manual;
                if (Robot.screen != null) Robot.screen.ShowPage(TouchPage.Generic("수동 조작", "방향키(WASD)로 아리를 조종하고 있어요.\n1 = 도슨트 투어, 2 = 상황 시나리오", "", "수동 조작"));
            }
            Running = false;
            Info = "";
        }

        void Update()
        {
            if (!Running || Robot == null) return;
            float dt = Time.deltaTime;
            t += dt;
            switch (current)
            {
                case Situation.CrowdedSkip: UpdateCrowdedSkip(); break;
                case Situation.MoveOnNotice: UpdateMoveOnNotice(); break;
                case Situation.RushStop: UpdateRush(dt); break;
                case Situation.ManualAvoid: UpdateManual(dt); break;
            }
        }

        // ============================================================ ① 작품 앞 혼잡 → 다음 작품
        Exhibit crowdEx;
        void BeginCrowdedSkip()
        {
            int vi; crowdEx = FindExhibit(crowdExhibitOrder, out vi);
            if (crowdEx == null || docent == null) { Info = "작품 " + crowdExhibitOrder + "번 또는 DocentTour 없음"; return; }
            // 작품 앞(관람 영역 6명 + 로봇 해설 자리 주변 2명)에 사람을 먼저 세워 둔다
            var taken = new List<Vector3>();
            int inZone = Mathf.Max(0, crowdPeople - 3);
            for (int i = 0; i < crowdPeople; i++)
            {
                Vector3 spot;
                bool ok = i < inZone
                    ? PickFree(() => CrowdSpot(crowdEx), taken, 0.62f, out spot)
                    : PickFree(() => crowdEx.PresenterPosition + Rand2(1.1f), taken, 0.65f, out spot);
                if (!ok) continue;
                var w = TakeWalker(spot);
                if (w == null) break;
                w.ForceStayAround(spot, crowdEx.ArtCenter);
                forced.Add(w); taken.Add(spot);
            }
            docent.BeginStaged(Robot, Mathf.Max(0, vi), DocentTour.StageStart.MoveTo, participants);
            startedDocent = true;
            Info = crowdEx.DisplayTitle + " 앞에 " + forced.Count + "명 → 로봇이 다가가며 정면 카메라로 셈";
        }

        void UpdateCrowdedSkip()
        {
            if (docent == null || crowdEx == null) return;
            if (docent.Skipped.Contains(crowdEx))
                Info = crowdEx.order + "번 앞 혼잡(" + forced.Count + "명) 감지 → 건너뜀 · 지금: " + DocentTour.StepLabel(docent.CurrentStep) +
                       (docent.CurrentExhibit != null ? " " + docent.CurrentExhibit.DisplayTitle : "");
            else
                Info = crowdEx.order + "번 앞 " + forced.Count + "명 몰림 · 로봇 판단: 정면 카메라 " + docent.LastCrowdCount + "명 / 기준 " + docent.crowdThreshold + "명 (" + DocentTour.StepLabel(docent.CurrentStep) + ")";
        }

        // ============================================================ ② 해설 끝 → 음성·LED 이동 안내
        void BeginMoveOnNotice()
        {
            int vi; var ex = FindExhibit(noticeExhibitOrder, out vi);
            if (ex == null || docent == null) { Info = "작품 " + noticeExhibitOrder + "번 또는 DocentTour 없음"; return; }
            docent.BeginStaged(Robot, Mathf.Max(0, vi), DocentTour.StageStart.Explain, participants, noticeDwell);
            startedDocent = true;
            // 로봇 둘레 1.0~1.3 m, 특히 다음으로 갈 쪽에 몰려 섬 (해설을 더 들으려고 다가온 관람객)
            Vector3 rp = NavMath.Flat(Robot.transform.position);
            Vector3 head = docent.NextHeadingWorld;
            var taken = new List<Vector3>();
            foreach (var m in docent.Group.members) if (m.w != null) taken.Add(NavMath.Flat(m.w.transform.position));
            // 안쪽 고리(1.0~1.4 m) 먼저, 모자라면 바깥 고리(1.8~2.2 m)
            float[] angs = { 0f, -28f, 28f, -60f, 60f, -95f, 95f, 150f, -150f, -14f, 14f, -45f, 45f, -78f, 78f, -120f, 120f, 180f };
            int inner = 9;
            int placed = 0;
            for (int i = 0; i < angs.Length && placed < aroundRobotPeople; i++)
            {
                Vector3 spot = Vector3.zero; bool ok = false;
                float r0 = i < inner ? 1.0f : 1.8f;
                for (int k = 0; k < 4 && !ok; k++)
                {
                    spot = rp + Quaternion.AngleAxis(angs[i] + (k - 1.5f) * 6f, Vector3.up) * head * (r0 + 0.13f * k);
                    ok = FreeSpot(spot, taken, 0.6f);
                }
                if (!ok) continue;
                var w = TakeWalker(spot);
                if (w == null) break;
                w.ForceStayAround(spot, Robot.transform.position + Vector3.up * 1.2f);
                forced.Add(w); taken.Add(spot); placed++;
            }
            Info = ex.DisplayTitle + " 해설 중 (" + noticeDwell.ToString("F0") + " s) · 로봇 둘레에 " + placed + "명 몰림";
        }

        void UpdateMoveOnNotice()
        {
            if (docent == null) return;
            int still = 0;
            foreach (var w in forced) if (w != null && w.ScenarioForced) still++;
            if (docent.CurrentStep == DocentTour.Step.Explain && !docent.DepartNoticeActive)
                Info = "해설 중 " + docent.StepRemaining.ToString("F0") + " s · 로봇 둘레에 " + still + "명 몰려 있음 → 해설이 끝나면 이동 안내";
            else if (docent.DepartNoticeActive)
                Info = "이동 안내 중: 음성 + LED 주황/초록 깜빡임 · 아직 비키지 않은 사람 " + still + "명";
            else
                Info = "길이 열려 출발 → " + DocentTour.StepLabel(docent.CurrentStep) + (docent.CurrentExhibit != null ? " " + docent.CurrentExhibit.DisplayTitle : "");
        }

        // ============================================================ ③ 돌진 → 긴급 정지
        void BeginRush()
        {
            int vi; var ex = FindExhibit(rushLegExhibitOrder, out vi);
            if (ex == null || docent == null) { Info = "작품 " + rushLegExhibitOrder + "번 또는 DocentTour 없음"; return; }
            docent.BeginStaged(Robot, Mathf.Max(0, vi), DocentTour.StageStart.MoveTo, participants);
            startedDocent = true;
            rushPhase = 0; rushCount = 0; rushTimer = 0f; rushLog = "";
            rushStartPos = Robot.transform.position;
            Info = "로봇이 " + ex.DisplayTitle + " 쪽으로 이동 중 — 곧 관람객이 앞에서 달려옴";
        }

        void UpdateRush(float dt)
        {
            if (docent == null) return;
            var nav = docent.Nav;
            rushTimer += dt;
            bool moving = Robot.drive != null && Robot.drive.CurrentLinear > 0.2f &&
                          (docent.CurrentStep == DocentTour.Step.Move || docent.CurrentStep == DocentTour.Step.Farewell);
            switch (rushPhase)
            {
                case 0:   // 로봇이 제대로 움직이기 시작하면 앞에서 한 명이 달려옴
                    Info = "로봇 이동 중 — 돌진 " + (rushCount + 1) + "/" + rushRepeats + " 준비" + rushLog;
                    if (moving && rushTimer > 2.5f && NavMath.Flat(Robot.transform.position - rushStartPos).magnitude > 1.0f && SpawnRunner())
                    { rushPhase = 1; rushTimer = 0f; }
                    break;
                case 1:   // 달려오는 중
                    {
                        if (runner == null) { rushPhase = 3; rushTimer = 0f; break; }
                        float d = NavMath.Flat(runner.transform.position - Robot.transform.position).magnitude;
                        Info = "돌진 " + (rushCount + 1) + "/" + rushRepeats + ": " + runner.name + " " + rushSpeed.ToString("F1") + " m/s 로 달려옴 · 거리 " + d.ToString("F1") + " m" +
                               (nav != null ? " · LiDAR 접근 속도 " + nav.PersonApproachSpeed.ToString("F1") + " m/s" + (nav.EmergencyActive ? "  ▶ <b>긴급 정지</b> (" + nav.EmergencyReason + ")" : "") : "") + rushLog;
                        if (nav != null && nav.EmergencyActive && nav.RushDetected && rushLog.IndexOf("#" + (rushCount + 1)) < 0)
                            rushLog += "\n  #" + (rushCount + 1) + " 정지 거리 " + d.ToString("F2") + " m (" + nav.EmergencyReason + ")";
                        if (runner.ApproachArrived || rushTimer > 8f) { rushPhase = 2; rushTimer = 0f; }
                    }
                    break;
                case 2:   // 로봇 앞에 잠깐 섰다가 물러남
                    Info = "돌진한 관람객이 로봇 앞에 멈춤 → 2.5 s 뒤 물러남 · 로봇 " + (nav != null && nav.EmergencyActive ? "긴급 정지 유지" : "재개") + rushLog;
                    if (rushTimer > 2.5f)
                    {
                        if (runner != null) { runner.ReleaseForce(); forced.Remove(runner); }
                        runner = null; rushCount++; rushPhase = 3; rushTimer = 0f;
                    }
                    break;
                case 3:   // 다음 돌진까지
                    Info = (nav != null && nav.EmergencyActive ? "사람이 0.7 m 밖으로 물러나기를 기다림" : "사람이 물러나 이동 재개") + " · 돌진 " + rushCount + "/" + rushRepeats + " 완료" + rushLog;
                    if (rushCount < rushRepeats && rushTimer > 6f) { rushPhase = 0; rushTimer = 0f; rushStartPos = Robot.transform.position; }
                    break;
            }
        }

        bool SpawnRunner()
        {
            Vector3 rp = NavMath.Flat(Robot.transform.position);
            Vector3 f = NavMath.Flat(Robot.transform.forward).normalized, r = Vector3.Cross(Vector3.up, f);
            float sideSign = rushCount % 2 == 0 ? 1f : -1f;
            float[] dists = { 6.5f, 5.5f, 7.5f, 4.5f };
            float[] lats = { 0.8f, 1.8f, 0f, 2.6f };
            var map = GridPlanner.VisitorMap;
            foreach (var d in dists)
                foreach (var l in lats)
                {
                    Vector3 p = rp + f * d + r * (l * sideSign);
                    if (map.IsBlocked(p) || !map.LineFree(p, rp + f * 0.8f)) continue;
                    var w = TakeWalker(p);
                    if (w == null) return false;
                    w.Place(p, Robot.transform.position);
                    w.ForceApproach(Robot.transform, rushSpeed, 0.45f);
                    forced.Add(w); runner = w;
                    Debug.Log("[Situation] 돌진 " + (rushCount + 1) + ": " + w.name + " 이(가) " + d.ToString("F1") + " m 앞에서 " + rushSpeed + " m/s 로 달려옴");
                    return true;
                }
            return false;
        }

        // ============================================================ ④ 관람객 사이 수동 조종
        void BeginManual()
        {
            if (docent != null && docent.Running) docent.Stop();
            var map = GridPlanner.RobotMap;
            Vector3 start = map.IsBlocked(manualStart) ? map.NearestFreePoint(manualStart) : manualStart;
            Vector3 goal = map.IsBlocked(manualGoal) ? map.NearestFreePoint(manualGoal) : manualGoal;
            Vector3 lane = NavMath.Flat(goal - start);
            if (lane.sqrMagnitude < 1f) lane = Vector3.right;
            Vector3 f = lane.normalized, side = Vector3.Cross(Vector3.up, f);
            Robot.TeleportTo(start, Quaternion.LookRotation(f, Vector3.up));
            Robot.ProximityAlerts = true;
            Physics.SyncTransforms();
            float L = lane.magnitude;
            // 가로지르는 사람 3명 (통로를 수직으로 왕복) + 마주 오는 사람 2명 (통로를 따라 왕복)
            var vmap = GridPlanner.VisitorMap;
            float[] crossAt = { 0.3f, 0.55f, 0.8f };
            float[] crossSpd = { 0.9f, 1.15f, 0.8f };
            for (int i = 0; i < crossAt.Length; i++)
            {
                Vector3 c = start + f * (L * crossAt[i]);
                Vector3 a = FreeOn(vmap, c - side * 3.2f, c), b = FreeOn(vmap, c + side * 3.2f, c);
                var w = TakeWalker(c);
                if (w == null) break;
                if (i % 2 == 1) { var tmp = a; a = b; b = tmp; }
                w.ForcePatrol(a, b, crossSpd[i]);
                forced.Add(w);
            }
            for (int i = 0; i < 2; i++)
            {
                Vector3 off = side * (i == 0 ? 0.9f : -1.1f);
                Vector3 a = FreeOn(vmap, goal + off, goal), b = FreeOn(vmap, start + f * 2.5f + off, start);
                var w = TakeWalker(a);
                if (w == null) break;
                w.ForcePatrol(a, b, i == 0 ? 0.75f : 0.95f);
                forced.Add(w);
            }
            MakeGoalMarker(goal);
            bestDist = float.PositiveInfinity; closeEvents = contactEvents = 0; wasClose = wasContact = goalReached = false; driveTime = 0f;
            if (Robot.screen != null) Robot.screen.ShowPage(TouchPage.Moving("초록 목표 원", 3, "관람객을 피해 방향키로 조종해 주세요", "수동 조종 연습"));
            Info = "방향키(WASD)로 로봇 조종 → 초록 원까지. 가로지르는 사람 3 · 마주 오는 사람 2";
        }

        void UpdateManual(float dt)
        {
            if (Robot.drive == null) return;
            if (InputCompat.Down(KeyCode.B)) { safetyAssist = !safetyAssist; Debug.Log("[Situation] 안전 보조 " + (safetyAssist ? "켬" : "끔")); }
            RangeScanSource src = Robot.fusion != null ? (RangeScanSource)Robot.fusion : Robot.lidar;
            float front = src != null && src.Ready ? src.MinDynamicRangeInSector(0f, 60f * Mathf.Deg2Rad) : float.PositiveInfinity;
            float nearest = Robot.NearestPerson;
            // 안전 보조: 앞 0.5 m 안 사람 → 전진 막음, 0.5~1.2 m → 감속 (후진·회전은 그대로)
            float scale = 1f;
            if (safetyAssist) scale = front < 0.5f ? 0f : front < 1.2f ? Mathf.Lerp(0.25f, 1f, (front - 0.5f) / 0.7f) : 1f;
            Robot.drive.manualForwardScale = scale;
            bool pushing = InputCompat.UpHeld();
            if (safetyAssist && scale <= 0f && pushing)
            {
                if (voice != null) voice.Say(RobotVoice.ManualBlockText, RobotVoice.ManualBlockClip, 8f);
                if (Robot.screen != null && (Robot.screen.Page == null || Robot.screen.Page.kind != TouchPageKind.CautionPause)) Robot.screen.ShowPage(TouchPage.Pause("앞에 사람이 있어요. 방향을 바꾸거나 기다려 주세요"));
            }
            else if (scale >= 1f && !goalReached && Robot.screen != null && Robot.screen.Page != null && Robot.screen.Page.kind == TouchPageKind.CautionPause)
                Robot.screen.ShowPage(TouchPage.Moving("초록 목표 원", 3, "관람객을 피해 방향키로 조종해 주세요", "수동 조종 연습"));
            if (Robot.drive.ManualOverride) driveTime += dt;
            // 기록
            if (!float.IsInfinity(nearest)) bestDist = Mathf.Min(bestDist, nearest);
            bool close = nearest < 0.5f, contact = nearest < 0.32f;
            if (close && !wasClose) closeEvents++;
            if (contact && !wasContact) contactEvents++;
            wasClose = close; wasContact = contact;
            float toGoal = goalMarker != null ? NavMath.Flat(goalMarker.transform.position - Robot.transform.position).magnitude : 0f;
            if (!goalReached && goalMarker != null && toGoal < 0.8f)
            {
                goalReached = true;
                string res = "조종 " + driveTime.ToString("F0") + " s · 가장 가까웠던 사람 " + (float.IsInfinity(bestDist) ? "-" : bestDist.ToString("F2") + " m") + " · 0.5 m 근접 " + closeEvents + "회 · 접촉 " + contactEvents + "회";
                Debug.Log("[Situation] 수동 조종 목표 도착: " + res);
                if (Robot.screen != null) Robot.screen.ShowPage(TouchPage.Generic("도착!", res.Replace(" · ", "\n"), "", "수동 조종 연습"));
                if (voice != null) voice.Say("도착했습니다", "", 0f);
                SetMarkerColor(new Color(0.3f, 0.7f, 1f));
            }
            string assist = safetyAssist ? (scale <= 0f ? "<color=#FF6B6B>전진 막음</color>" : scale < 1f ? "감속 ×" + scale.ToString("F2") : "정상") : "꺼짐";
            Info = (goalReached ? "<b>도착!</b> " : "목표까지 " + toGoal.ToString("F1") + " m · ") +
                   "앞 사람 " + (float.IsInfinity(front) ? "-" : front.ToString("F2") + " m") + " · 안전 보조 [B] " + assist +
                   "\n  기록: 최소 거리 " + (float.IsInfinity(bestDist) ? "-" : bestDist.ToString("F2") + " m") + " · 0.5 m 근접 " + closeEvents + "회 · 접촉 " + contactEvents + "회 · 조종 " + driveTime.ToString("F0") + " s" +
                   "\n  방향키·WASD 조종, Space 정지 (카메라 F 로봇 추적 / V 로봇 시점)";
        }

        void MakeGoalMarker(Vector3 p)
        {
            goalMarker = new GameObject("ManualGoal (상황 ④ 목표)");
            goalMarker.transform.position = NavMath.Flat(p);
            var lr = goalMarker.AddComponent<LineRenderer>();
            lr.useWorldSpace = true; lr.loop = true; lr.widthMultiplier = 0.08f;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            const int N = 40;
            lr.positionCount = N;
            for (int i = 0; i < N; i++)
            {
                float a = i * 2f * Mathf.PI / N;
                lr.SetPosition(i, NavMath.Flat(p) + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 0.8f + Vector3.up * 0.04f);
            }
            var pole = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            pole.name = "Pole";
            var col = pole.GetComponent<Collider>(); if (col != null) Destroy(col);
            pole.transform.SetParent(goalMarker.transform, false);
            pole.transform.localPosition = Vector3.up * 1.2f;
            pole.transform.localScale = new Vector3(0.06f, 1.2f, 0.06f);
            SetMarkerColor(new Color(0.2f, 0.95f, 0.35f));
        }

        void SetMarkerColor(Color c)
        {
            if (goalMarker == null) return;
            var m = ARIMaterials.Unlit(c);
            var lr = goalMarker.GetComponent<LineRenderer>();
            if (lr != null) { lr.sharedMaterial = m; lr.startColor = lr.endColor = c; }
            foreach (var r in goalMarker.GetComponentsInChildren<MeshRenderer>()) r.sharedMaterial = m;
        }

        // ============================================================ 공통
        /// <summary>방문 순서(TourRank) 목록에서 번호 order 작품과 그 방문 인덱스</summary>
        static Exhibit FindExhibit(int order, out int visitIndex)
        {
            var l = SceneQuery.FindAll<Exhibit>();
            l.Sort((a, b) => a.TourRank.CompareTo(b.TourRank));
            for (int i = 0; i < l.Count; i++) if (l[i].order == order) { visitIndex = i; return l[i]; }
            visitIndex = -1;
            return null;
        }

        /// <summary>시나리오에 쓸 관람객: 아직 아무 역할도 없는 사람 중 p 에서 가장 가까운 사람</summary>
        RandomWalker TakeWalker(Vector3 p)
        {
            RandomWalker best = null; float bd = float.PositiveInfinity;
            foreach (var w in RandomWalker.All)
            {
                if (w == null || w.Forced || forced.Contains(w)) continue;
                float d = (w.transform.position - p).sqrMagnitude;
                if (d < bd) { bd = d; best = w; }
            }
            return best;
        }

        bool FreeSpot(Vector3 p, List<Vector3> taken, float gap)
        {
            if (GridPlanner.VisitorMap.IsBlocked(p)) return false;
            if (Robot != null && NavMath.Flat(p - Robot.transform.position).magnitude < 0.75f) return false;
            foreach (var q in taken) if (NavMath.Flat(q - p).magnitude < gap) return false;
            return true;
        }

        bool PickFree(System.Func<Vector3> gen, List<Vector3> taken, float gap, out Vector3 spot)
        {
            for (int k = 0; k < 40; k++) { spot = gen(); if (FreeSpot(spot, taken, gap)) return true; }
            spot = Vector3.zero;
            return false;
        }

        /// <summary>작품 관람 영역 안 임의 지점 (RandomViewingSpot 보다 앞뒤로 깊게 → 10명 넘게 서도 겹치지 않음)</summary>
        Vector3 CrowdSpot(Exhibit ex)
        {
            float u = (float)rng.NextDouble() * 2f - 1f, v = (float)rng.NextDouble() * 2f - 1f;
            return ex.VisitorCenter + ex.VisitorsRightDir * (u * ex.visitorZoneRadius) + ex.FrontNormal * (v * ex.visitorZoneRadius * 0.7f);
        }

        Vector3 Rand2(float r)
        {
            float a = (float)rng.NextDouble() * Mathf.PI * 2f, d = Mathf.Sqrt((float)rng.NextDouble()) * r;
            return new Vector3(Mathf.Cos(a) * d, 0f, Mathf.Sin(a) * d);
        }

        /// <summary>want 가 막혔으면 toward 쪽으로 당기며 빈 곳을 찾음</summary>
        static Vector3 FreeOn(GridPlanner map, Vector3 want, Vector3 toward)
        {
            for (int k = 0; k <= 10; k++)
            {
                Vector3 p = Vector3.Lerp(want, toward, k / 10f);
                if (!map.IsBlocked(p)) return NavMath.Flat(p);
            }
            return NavMath.Flat(map.NearestFreePoint(want));
        }
    }
}
