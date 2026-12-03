// DCS 시뮬레이션 영상 (2026-11-30): 모두 1배속 · 벽이 적게 보이는 자동 시점 · 장면마다 의미 있는 각도
//   실행: 메뉴 DCS ▸ 촬영 ▸ 시뮬레이션 영상 촬영 (1배속)  ·  Play 중 Shift+F9  ·
//         명령줄 -executeMethod ARILab.EditorTools.ARICaptureLauncher.Run -captureShots dcs [-captureQuit]
//         ("dcs:docent2_gather_greet_start,situation3_rush_stop" 처럼 이름을 붙이면 그것만)
//   저장: Captures/DCS_Simulation_날짜/{0_전시장_Reachy, 1_도슨트, 2_예외상황, 3_센서, 4_사람시점}/*.mp4 (1920x1080, 30 fps)
//
//   자동 시점 (SmartCam): 1.5 s 마다 주인공(로봇 · 투어 무리) 둘레 24 방향 × 2 높이(비스듬히 위 / 높이 내려다봄) 후보를 놓고
//     ① 그 자리에서 볼 화면을 광선 35 개로 훑어 벽 · 가벽 · 기둥 · 천장이 차지하는 양(가까울수록 큰 감점)
//     ② 주인공과 카메라 사이가 막혀 당겨져야 하는 정도
//     ③ 장면마다 보고 싶은 각도 (예: 터치 → 로봇 옆, 돌진 → 옆, 혼잡 → 로봇 뒤에서 앞쪽 사람들)
//     를 더해 가장 좋은 자리를 고른다. 조금 나은 자리는 천천히 옮겨 가고(초당 20°), 크게 바뀌면 컷. 4 s 안에는 다시 안 바꿈.
//   "배속 없이": 녹화 구간은 모두 Time.timeScale = 1. 참가자가 걸어오는 동안처럼 보여 줄 게 없는 구간은
//     preroll 로 미리 돌려 두고 영상에는 넣지 않는다 (영상 안의 시간은 항상 실제 속도).
using System.Collections.Generic;
using ReachyExhibition;
using UnityEngine;

namespace ARILab
{
    public partial class CaptureDirector
    {
        // ============================================================ 자동 시점
        class CamSpec
        {
            public System.Func<Vector3> subject;      // 화면 가운데에 둘 곳 (바닥 기준)
            public System.Func<Vector3> facing;       // 기준 방향 (보통 로봇 정면). null = 각도 선호 없음
            public float dist = 5.5f, height = 3.6f, lookUp = 0.9f, lookAhead, fov = 50f;
            public float prefAngle = 40f;             // facing 기준 보고 싶은 각도 (0 정면 · 90 옆 · 180 뒤)
            public float prefWeight = 0.35f;
            public bool noClamp;                      // 전경 (건물 위): 벽 검사로 당기지 않음
            public float highDist = 4.2f, highHeight = 5.3f;   // 벽이 가까우면 더 높이 올라가 비스듬히 내려다봄 (촬영 중 천장은 숨김)
        }

        CamSpec smart;
        float smartYaw, smartYawTarget, smartTimer, smartLastCut;
        int smartTier;
        bool smartInit;
        readonly RaycastHit[] smartHits = new RaycastHit[16];
        const int SmartYaws = 24;

        void SmartCam(CamSpec s)
        {
            smart = s; smartInit = false; smartTimer = 0f; smartLastCut = -99f;
            cam.fieldOfView = s.fov; cam.nearClipPlane = 0.1f;
            wantPos = SmartPos;
            wantLook = () => SmartLook(s.subject(), smartTier);
            camK = 0.07f;
        }

        Vector3 SmartLook(Vector3 c, int tier)
        {
            var s = smart;
            Vector3 f = s.facing != null ? NavMath.Flat(s.facing()) : Vector3.zero;
            if (f.sqrMagnitude > 1e-4f) f.Normalize();
            return c + Vector3.up * (tier == 0 ? s.lookUp : 0.6f) + f * s.lookAhead;
        }

        Vector3 SmartPos()
        {
            var s = smart;
            Vector3 c = s.subject();
            smartTimer -= Time.deltaTime;
            if (!smartInit || smartTimer <= 0f)
            {
                smartTimer = 1.5f;
                float best = float.NegativeInfinity; float bestYaw = smartYawTarget; int bestTier = smartTier;
                for (int tier = 0; tier < 2; tier++)
                    for (int k = 0; k < SmartYaws; k++)
                    {
                        float y = k * (360f / SmartYaws);
                        float sc = SmartScore(c, y, tier);
                        if (sc > best) { best = sc; bestYaw = y; bestTier = tier; }
                    }
                if (!smartInit)
                {
                    smartYaw = smartYawTarget = bestYaw; smartTier = bestTier; smartInit = true;
                    camFollow = false; smartLastCut = videoClock;
                }
                else
                {
                    float cur = SmartScore(c, smartYawTarget, smartTier);
                    if (best > cur + 0.3f && videoClock - smartLastCut > 6f)
                    {
                        bool cut = bestTier != smartTier || Mathf.Abs(Mathf.DeltaAngle(smartYaw, bestYaw)) > 75f;
                        smartYawTarget = bestYaw; smartTier = bestTier;
                        if (cut) { smartYaw = bestYaw; camFollow = false; }   // 크게 바뀌면 컷 (빙 돌지 않음)
                        smartLastCut = videoClock;
                    }
                }
            }
            smartYaw = Mathf.MoveTowardsAngle(smartYaw, smartYawTarget, 20f * Time.deltaTime);
            float frac;
            return SmartCandidate(c, smartYaw, smartTier, out frac);
        }

        Vector3 SmartCandidate(Vector3 c, float yaw, int tier, out float frac)
        {
            var s = smart;
            Vector3 dir = new Vector3(Mathf.Sin(yaw * Mathf.Deg2Rad), 0f, Mathf.Cos(yaw * Mathf.Deg2Rad));
            float dist = tier == 0 ? s.dist : s.highDist, h = tier == 0 ? s.height : s.highHeight;
            Vector3 pivot = c + Vector3.up * 1.3f;
            Vector3 want = c + dir * dist + Vector3.up * h;
            frac = 1f;
            if (s.noClamp) return want;
            Vector3 d = want - pivot; float len = d.magnitude;
            if (len < 1e-3f) return want;
            d /= len;
            float free = len;
            int n = Physics.SphereCastNonAlloc(pivot, 0.3f, d, smartHits, len, SimLayers.ObstacleMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var hit = smartHits[i];
                if (hit.collider == null || hit.distance <= 0f || IsActor(hit.collider.transform)) continue;
                free = Mathf.Min(free, hit.distance - 0.2f);
            }
            // 콜라이더가 Obstacle 층이 아닌 지붕 · 낮은 천장 (예: Storage) 안으로 들어가지 않게
            RaycastHit any;
            if (Physics.Raycast(pivot, d, out any, free + 0.3f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && !IsActor(any.collider.transform))
                free = Mathf.Min(free, any.distance - 0.3f);
            free = Mathf.Max(0.8f, free);
            frac = free / len;
            return pivot + d * free;
        }

        float SmartScore(Vector3 c, float yaw, int tier)
        {
            var s = smart;
            float frac;
            Vector3 p = SmartCandidate(c, yaw, tier, out frac);
            float score = -(1f - frac) * 2.5f - (tier == 1 ? 0.5f : 0f);   // 막혀서 당겨지면 감점 · 높은 시점은 꼭 필요할 때만
            Vector3 look = SmartLook(c, tier) - p;
            if (look.sqrMagnitude < 1e-4f) return float.NegativeInfinity;
            Quaternion rot = Quaternion.LookRotation(look, Vector3.up);
            float tv = Mathf.Tan(s.fov * 0.5f * Mathf.Deg2Rad), th = tv * 16f / 9f;
            float wall = 0f; int nr = 0;
            for (int iy = 0; iy < 5; iy++)
                for (int ix = 0; ix < 7; ix++)
                {
                    Vector3 rd = rot * new Vector3(th * (ix / 3f - 1f), tv * (iy / 2f - 1f), 1f).normalized;
                    nr++;
                    RaycastHit hit;
                    if (!Physics.Raycast(p, rd, out hit, 45f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                    if (!IsWallHit(hit)) continue;
                    wall += 1f + 1.5f * Mathf.Clamp01((9f - hit.distance) / 9f);
                }
            score -= wall / Mathf.Max(1, nr) * 3f;
            if (s.facing != null)
            {
                Vector3 f = NavMath.Flat(s.facing());
                Vector3 dir = new Vector3(Mathf.Sin(yaw * Mathf.Deg2Rad), 0f, Mathf.Cos(yaw * Mathf.Deg2Rad));
                if (f.sqrMagnitude > 1e-4f) score += s.prefWeight * Mathf.Cos((Vector3.Angle(f, dir) - s.prefAngle) * Mathf.Deg2Rad);
            }
            return score;
        }

        static bool IsActor(Transform t)
        {
            return t.GetComponentInParent<RobotController>() != null || t.GetComponentInParent<RandomWalker>() != null
                || t.GetComponentInParent<ExhibitionVisitorModel>() != null || t.GetComponentInParent<Reachy2Controller.Reachy2PamphletHandoverTest>() != null;
        }

        /// <summary>화면에 걸리면 안 좋은 면: 키보다 큰 세로 면(벽 · 가벽 · 기둥) · 천장. 바닥 · 사람 · 로봇 · 다이 · 조각상은 괜찮음</summary>
        static bool IsWallHit(RaycastHit h)
        {
            if (h.normal.y > 0.6f) return false;
            var t = h.collider.transform;
            if (IsActor(t)) return false;   // 작품이 걸린 벽도 벽 (작품 다이 · 조각상은 낮아서 아래에서 걸러짐)
            if (h.normal.y < -0.6f) return true;
            return h.collider.bounds.size.y > 1.6f;
        }

        // ------------------------------------------------------------ 주인공
        RobotController CurRobot { get { return sel.ScenarioRobot != null ? sel.ScenarioRobot : robot; } }
        Vector3 RobotAt() { return NavMath.Flat(CurRobot.transform.position); }
        Vector3 RobotFwd() { return CurRobot.transform.forward; }

        /// <summary>로봇과 가까이 있는 투어 참가자의 중심 (로봇 가중 2)</summary>
        Vector3 GroupAt()
        {
            Vector3 r = RobotAt();
            var g = sel.docent != null ? sel.docent.Group : null;
            if (g == null) return r;
            Vector3 sum = r * 2f; float n = 2f;
            foreach (var m in g.members)
            {
                if (m == null || m.w == null) continue;
                Vector3 p = NavMath.Flat(m.w.transform.position);
                if ((p - r).magnitude > 6f) continue;
                sum += p; n += 1f;
            }
            return sum / n;
        }

        static CamSpec Spec(System.Func<Vector3> subject, System.Func<Vector3> facing, float prefAngle, float dist, float height, float lookAhead = 0f, float prefWeight = 0.35f, float fov = 50f, float lookUp = 0.9f)
        {
            return new CamSpec { subject = subject, facing = facing, prefAngle = prefAngle, dist = dist, height = height, lookAhead = lookAhead, prefWeight = prefWeight, fov = fov, lookUp = lookUp };
        }

        static int VisitOfKind(Exhibit.Kind kind, int fallbackOrder)
        {
            var l = SceneQuery.FindAll<Exhibit>();
            l.Sort((a, b) => a.TourRank.CompareTo(b.TourRank));
            for (int i = 0; i < l.Count; i++) if (l[i].kind == kind) return i;
            int vi; FindExhibit(fallbackOrder, out vi);
            return Mathf.Max(0, vi);
        }

        static int VisitCount() { return SceneQuery.FindAll<Exhibit>().Count; }

        // ============================================================ 촬영 목록
        // 촬영 중 천장(조명 레일 · 패널)을 3 m 위 카메라에서 숨김: 비스듬히 위에서 볼 때 레일이 화면 앞을 가로지르지 않게
        readonly List<CeilingVisibility> ceilings = new List<CeilingVisibility>();
        readonly List<float> ceilingWas = new List<float>();
        void HideCeilingForCapture(bool on)
        {
            if (on)
            {
                if (ceilings.Count > 0) return;
                foreach (var c in SceneQuery.FindAll<CeilingVisibility>()) { ceilings.Add(c); ceilingWas.Add(c.hideAboveY); c.hideAboveY = 3.0f; }
            }
            else
            {
                for (int i = 0; i < ceilings.Count; i++) if (ceilings[i] != null) ceilings[i].hideAboveY = ceilingWas[i];
                ceilings.Clear(); ceilingWas.Clear();
            }
        }

        List<Shot> DcsShots()
        {
            HideCeilingForCapture(true);
            var L = new List<Shot>();
            var d = sel.docent;
            const int W = 1920, H = 1080;
            const string S0 = "0_전시장_Reachy", S1 = "1_도슨트", S2 = "2_예외상황", S3 = "3_센서", S4 = "4_사람시점";
            var station = ReachyStation.Active != null ? ReachyStation.Active : Object.FindAnyObjectByType<ReachyStation>();
            var crowd = Object.FindAnyObjectByType<ExhibitionCrowd>();
            var reachyView = Object.FindAnyObjectByType<ReachyViewController>();
            int sculpture = VisitOfKind(Exhibit.Kind.Sculpture, 3);

            // ---------------------------------------------------------------- 0. 전시장 전경 · Reachy 인포데스크
            L.Add(new Shot
            {
                name = "overview_exhibition", sub = S0, width = W, height = H, seconds = 25f, inset = false,
                title = "전시장 전경 · 도슨트 투어와 자유 관람객",
                setup = () =>
                {
                    ResetRobotAtDock();
                    Docent(Mathf.Min(2, VisitCount() - 1), DocentTour.StageStart.MoveTo);
                    var ex = SceneQuery.FindAll<Exhibit>();
                    Vector3 mid = Vector3.zero; foreach (var e in ex) mid += NavMath.Flat(e.transform.position);
                    mid = ex.Count > 0 ? mid / ex.Count : RobotAt();
                    // 투어 무리 쪽으로 가까이, 가파르게 내려다봄 (천장은 5.4 m 위에서 숨겨짐 · 벽은 윗면만 보이게)
                    var s = Spec(() => Vector3.Lerp(mid, GroupAt(), 0.6f), null, 0f, 6.5f, 10.5f, 0f, 0f, 52f, 0f);
                    s.noClamp = true; s.highDist = 6.5f; s.highHeight = 10.5f;
                    SmartCam(s);
                    camK = 0.03f;
                },
                stills = new[] { 6f },
            });
            if (station != null && crowd != null)
            {
                System.Func<Vector3> deskOut = () => NavMath.Flat(-(station.FacingDesk * Vector3.forward));   // 데스크에서 관람객 쪽
                System.Func<Vector3> deskFront = () => NavMath.Flat(station.DeskApproach) - deskOut().normalized * 0.4f;
                System.Func<bool> receiving = () => crowd.CurrentReceiver != null && crowd.CurrentReceiver.AtDesk && !crowd.CurrentReceiver.HasPamphlet;
                L.Add(new Shot
                {
                    name = "reachy_infodesk_pamphlet", sub = S0, width = W, height = H, seconds = 40f, inset = false,
                    title = "Reachy 2 인포데스크 · 무리 대표에게 팜플렛 전달",
                    setup = () => SmartCam(Spec(deskFront, deskOut, 25f, 4.6f, 2.9f, 0f, 0.9f, 50f, 1.0f)),
                    preroll = receiving, prerollMax = 180f, prerollScale = 3f,
                    tick = t =>
                    {
                        var ho = station.handover;
                        status = "팜플렛 전달 " + (ho != null ? ho.HandedOver + " 성공 / " + ho.Attempts + " 시도" : "-") + "   · 실내 " + crowd.InsideCount + "명 · 지금 데스크 = 무리 " + crowd.CurrentGroupNumber + " · 밖 대기 " + crowd.WaitingOutside + "무리";
                    },
                    stills = new[] { 12f },
                });
                if (reachyView != null)
                    L.Add(new Shot
                    {
                        name = "reachy_eye_and_visitor_view", sub = S0, width = W, height = H, seconds = 30f, inset = false, noText = true,
                        title = "Reachy 눈 시점 | 관람객 시점",
                        setup = () => { ReachyViewController.KeepDuringCapture = true; reachyView.SetMode(ReachyViewController.View.Split); },
                        preroll = receiving, prerollMax = 180f, prerollScale = 3f,
                        cleanup = () => { reachyView.SetMode(ReachyViewController.View.Ari); ReachyViewController.KeepDuringCapture = false; },
                        stills = new[] { 10f },
                    });
            }

            // ---------------------------------------------------------------- 1. 도슨트 (키 1) — 단계별로 나눠 1배속
            L.Add(new Shot
            {
                name = "docent1_undock_depart", sub = S1, width = W, height = H, seconds = 22f, panel = true,
                title = "도슨트 ① 대기 → 충전 도크 분리 → 출발",
                setup = () =>
                {
                    ResetRobotAtDock();
                    sel.activeIndex = 0;
                    sel.StartDocent();
                    SmartCam(Spec(RobotAt, RobotFwd, 135f, 5.6f, 3.8f, 1.2f));
                },
                stills = new[] { 15f },
            });
            L.Add(new Shot
            {
                name = "docent2_gather_greet_start", sub = S1, width = W, height = H, seconds = 100f, panel = true,
                title = "도슨트 ② 집결 · 인원 확인 → 맞이 → 참가자가 출발 버튼 터치",
                setup = () =>
                {
                    ResetRobotAtDock();
                    Docent(0, DocentTour.StageStart.Gather);
                    SmartCam(Spec(GroupAt, RobotFwd, 75f, 4.4f, 2.9f, 0f, 1.1f, 50f, 1.0f));   // 로봇 옆: 참가자가 가슴 화면을 누르는 손이 보이게
                },
                // 신청자가 집결 구역 가까이 올 때까지는 영상에 넣지 않음
                preroll = () =>
                {
                    if (d.CurrentStep != DocentTour.Step.Gather) return true;
                    var g = d.Group; if (g == null || g.members.Count == 0) return false;
                    foreach (var m in g.members) if (m.w != null && NavMath.Flat(m.w.transform.position - d.gatherZoneCenter).magnitude > d.gatherZoneRadius + 2.5f) return false;
                    return true;
                },
                prerollMax = 90f, prerollScale = 3f,
                tick = t => { if (d.CurrentStep == DocentTour.Step.Move) movedSince += 1f / fps; },
                done = () => movedSince > 6f,
                minSeconds = 8f,
                stills = new[] { 10f, 30f },
            });
            float explainSince = 0f;
            L.Add(new Shot
            {
                name = "docent3_move_align_explain", sub = S1, width = W, height = H, seconds = 110f, panel = true,
                title = "도슨트 ③ 다음 작품(조각상)으로 이동 → 정렬 → 해설",
                setup = () =>
                {
                    ResetRobotAtDock(); explainSince = 0f;
                    Docent(sculpture, DocentTour.StageStart.MoveTo);
                    SmartCam(Spec(GroupAt, RobotFwd, 50f, 6.0f, 3.8f, 0.8f));
                },
                tick = t => { if (d.CurrentStep == DocentTour.Step.Explain) explainSince += 1f / fps; },
                done = () => explainSince > 25f || (explainSince > 0f && d.CurrentStep == DocentTour.Step.Move && movedSince > 3f),
                minSeconds = 8f,
                stills = new[] { 8f, 40f },
            });
            L.Add(new Shot
            {
                name = "docent4_farewell_survey", sub = S1, width = W, height = H, seconds = 150f, panel = true,
                title = "도슨트 ④ 마지막 해설 → 출구까지 배웅 → 인사 · 설문 터치",
                setup = () =>
                {
                    ResetRobotAtDock();
                    Docent(VisitCount() - 1, DocentTour.StageStart.Explain, 8f);
                    SmartCam(Spec(GroupAt, RobotFwd, 60f, 5.2f, 3.4f, 0.5f, 0.4f, 50f, 1.0f));
                },
                tick = t => { if (d.CurrentStep == DocentTour.Step.Return || d.CurrentStep == DocentTour.Step.Docking) movedSince += 1f / fps; },
                done = () => movedSince > 4f,
                minSeconds = 8f,
                stills = new[] { 20f, 60f },
            });
            L.Add(new Shot
            {
                name = "docent5_return_docking", sub = S1, width = W, height = H, seconds = 80f, panel = true, keepScenario = true,
                title = "도슨트 ⑤ 혼자 복귀 → 후면 카메라로 도크 맞추며 후진 도킹",
                setup = () => SmartCam(Spec(RobotAt, RobotFwd, 125f, 4.8f, 3.4f)),
                preroll = () => !d.Running || d.CurrentStep == DocentTour.Step.Docking || NavMath.Flat(CurRobot.transform.position - dockPos).magnitude < 7f,
                prerollMax = 300f, prerollScale = 4f,
                tick = t => { if (!d.Running || d.CurrentStep == DocentTour.Step.Done) timeSinceSkip += 1f / fps; },
                done = () => timeSinceSkip > 3f,
                minSeconds = 5f,
                stills = new[] { 12f },
            });

            // ---------------------------------------------------------------- 2. 예외 상황 (키 2 ①~⑥) — 센서 작동 패널과 함께
            L.Add(new Shot
            {
                name = "situation1_crowd_skip", sub = S2, width = W, height = H, seconds = 80f, panel = true,
                title = "예외 ① 다음 작품 앞이 붐빔 → 다른 작품 먼저 안내",
                setup = () => { ResetRobotAtDock(); StartSituation(SituationScenario.Situation.CrowdedSkip); SmartCam(Spec(RobotAt, RobotFwd, 155f, 6.4f, 4.3f, 3.0f, 0.55f, 52f)); },
                tick = t => { if (d.Skipped.Count > 0) timeSinceSkip += 1f / fps; },
                done = () => d.Skipped.Count > 0 && timeSinceSkip > 16f,
                stills = new[] { 10f },
            });
            L.Add(new Shot
            {
                name = "situation2_move_on_notice", sub = S2, width = W, height = H, seconds = 70f, panel = true,
                title = "예외 ② 로봇 주위가 붐빔 → 음성 · 화면 · LED 로 길 요청 → 출발",
                setup = () => { ResetRobotAtDock(); StartSituation(SituationScenario.Situation.MoveOnNotice); SmartCam(Spec(RobotAt, RobotFwd, 45f, 5.2f, 3.6f, 0f, 0.4f)); },
                tick = t => { if (d.CurrentStep == DocentTour.Step.Move) movedSince += 1f / fps; },
                done = () => d.CurrentStep == DocentTour.Step.Move && d.Nav != null && d.Nav.CurrentMode == ARINavigator.Mode.Waypoints && movedSince > 5f,
                stills = new[] { 10f },
            });
            float rushDone = -1f;
            L.Add(new Shot
            {
                name = "situation3_rush_stop", sub = S2, width = W, height = H, seconds = 90f, panel = true,
                title = "예외 ③ 관람객이 달려옴 → 접근 속도로 미리 감지 → 긴급 정지",
                setup = () => { ResetRobotAtDock(); rushDone = -1f; StartSituation(SituationScenario.Situation.RushStop); SmartCam(Spec(RobotAt, RobotFwd, 80f, 6.0f, 3.4f, 1.0f, 0.5f)); },
                tick = t => { if (rushDone < 0f && sel.situation.Info != null && sel.situation.Info.Contains("돌진 " + sel.situation.rushRepeats + "/" + sel.situation.rushRepeats + " 완료")) rushDone = t; },
                done = () => rushDone >= 0f && CurrentVideoTime() - rushDone > 4f,
                stills = new[] { 12f },
            });
            L.Add(new Shot
            {
                name = "situation4_manual_avoid", sub = S2, width = W, height = H, seconds = 130f, panel = true,
                title = "예외 ④ 사람이 오가는 통로에서 수동 조종 (안전 보조: 0.5 m 정지 · 1.2 m 감속)",
                setup = () =>
                {
                    ResetRobotAtDock();
                    manualDoneAt = -1f; manualBlocked = 0f; manualTurnSign = 0;
                    StartSituation(SituationScenario.Situation.ManualAvoid);
                    SmartCam(Spec(RobotAt, RobotFwd, 150f, 5.6f, 3.9f, 2.0f, 0.5f));
                },
                tick = ManualPilot,
                done = () => manualDoneAt >= 0f && CurrentVideoTime() - manualDoneAt > 3f,
                cleanup = () => InputCompat.VirtualHeld.Clear(),
                stills = new[] { 10f },
            });
            bool batOn = false;
            L.Add(new Shot
            {
                name = "situation5_low_battery", sub = S2, width = W, height = H, seconds = 22f, panel = true,
                title = "예외 ⑤ 투어 중 배터리 부족 (15 %) → 멈추고 복귀 안내 · LED 주황",
                setup = () =>
                {
                    ResetRobotAtDock(); batOn = false;
                    int vi; FindExhibit(4, out vi);
                    Docent(vi, DocentTour.StageStart.MoveTo);
                    SmartCam(Spec(RobotAt, RobotFwd, 40f, 4.6f, 3.4f, 0f, 0.3f, 50f, 1.0f));
                },
                tick = t => { if (!batOn && t > 7f) { batOn = true; StartSituation(SituationScenario.Situation.LowBattery); } },
                stills = new[] { 14f },
            });
            bool emOn = false;
            L.Add(new Shot
            {
                name = "situation6_emergency_stop", sub = S2, width = W, height = H, seconds = 22f, panel = true,
                title = "예외 ⑥ 긴급 정지 버튼 → 즉시 정지 · 직원 호출 · LED 빨강",
                setup = () =>
                {
                    ResetRobotAtDock(); emOn = false;
                    int vi; FindExhibit(4, out vi);
                    Docent(vi, DocentTour.StageStart.MoveTo);
                    SmartCam(Spec(RobotAt, RobotFwd, 35f, 4.3f, 3.3f, 0f, 0.3f, 50f, 1.0f));
                },
                tick = t => { if (!emOn && t > 7f) { emOn = true; StartSituation(SituationScenario.Situation.EmergencyStop); } },
                stills = new[] { 14f },
            });

            // ---------------------------------------------------------------- 3. 센서 (키 4 센서 소개의 1~6 시나리오, 화면 구성은 센서 소개 그대로)
            string[] sensorNames = { "sensor1_front_rgb_camera", "sensor2_front_depth_camera", "sensor3_rear_camera", "sensor4_lidar", "sensor5_status_led", "sensor6_touchscreen" };
            float[] sensorSec = { 50f, 45f, 45f, 60f, 45f, 55f };
            for (int i = 0; i < sensorNames.Length; i++)
            {
                int k = i;
                float lastAt = -1f;
                L.Add(new Shot
                {
                    name = sensorNames[k], sub = S3, width = W, height = H, seconds = sensorSec[k], inset = false, noText = true,
                    title = "센서 " + (k + 1),
                    setup = () =>
                    {
                        ResetRobotAtDock(); lastAt = -1f;
                        SensorShowcase.CaptureMode = true;
                        var sc = SensorShowcase.Instance != null ? SensorShowcase.Instance : Object.FindAnyObjectByType<SensorShowcase>();
                        if (sc != null) sc.CaptureGo(k);
                    },
                    // 터치스크린: 참가자가 집결 구역까지 걸어오는 동안은 미리 돌려 둠 (화면 인사부터 1배속으로 녹화)
                    preroll = k == 5 ? (System.Func<bool>)(() => SensorShowcase.Instance == null || SensorShowcase.Instance.CurrentPhase >= 1) : null,
                    prerollMax = 120f, prerollScale = 3f,
                    tick = t =>
                    {
                        var sc = SensorShowcase.Instance;
                        if (sc != null && lastAt < 0f && sc.StepCount > 0 && sc.CurrentPhase >= sc.StepCount - 1) lastAt = t;
                    },
                    done = () => k != 3 && lastAt >= 0f && CurrentVideoTime() - lastAt > 8f,
                    minSeconds = 12f,
                    cleanup = () => { if (SensorShowcase.Instance != null) SensorShowcase.Instance.CaptureExit(); SensorShowcase.CaptureMode = false; },
                    stills = new[] { 10f },
                });
            }

            // ---------------------------------------------------------------- 4. 사람 시점 (키 3)
            L.Add(new Shot
            {
                name = "visitor_pov_follow_explain", sub = S4, width = W, height = H, seconds = 60f, useFollowCam = true, inset = true,
                title = "사람 시점 · 투어 참가자가 되어 아리를 따라가 해설 듣기",
                setup = () =>
                {
                    ResetRobotAtDock();
                    Docent(sculpture, DocentTour.StageStart.MoveTo);
                    cam.fieldOfView = baseFov;
                    fc.enabled = true;
                    fc.EnterVisitorView(d);
                },
                cleanup = () => { if (fc != null) fc.SetMode(FollowCamera.Mode.Free); },
                stills = new[] { 20f },
            });
            return L;
        }
    }
}
