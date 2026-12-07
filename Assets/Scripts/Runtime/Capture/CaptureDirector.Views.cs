// DCS 탑뷰 이동 경로 사진 · 화면(뷰)별 영상 (2026-12-01)
//
//   ① 탑뷰 이동 경로 사진  — 명령줄 -captureShots paths  ·  메뉴 DCS ▸ 촬영 ▸ 탑뷰 이동 경로 사진
//      저장: Captures/DCS_TopView_날짜/*.png
//        topview1_route_plan      계획 경로: 도크 → 집결 → 작품 순서대로 → 배웅 → 도크 (DocentRoute 경로점 + 로봇 지도로 계산한 앞뒤 구간)
//        topview2_tour_actual     실제 이동 궤적: 도슨트 투어 한 바퀴를 처음부터 끝까지 돌린 뒤 로봇 · 참가자 발자취
//                                 (사진이라 시뮬레이션은 ×4 로 미리 돌림 — 영상이 아님)
//        topview3_crowd_reroute   예외 ① 작품 앞 혼잡 → 그 작품을 건너뛰고 다음 작품으로 간 경로
//        topview4_app_topview     앱 화면 그대로: [T] 탑뷰 + [L] 경로 · waypoint (화면 정보 포함)
//      위에서 수직으로 내려다보는 정사영(orthographic) 카메라 → 벽은 윗면 선으로만 보임.
//
//   ② 화면(뷰)별 영상  — 명령줄 -captureShots views  ·  메뉴 DCS ▸ 촬영 ▸ 화면별 영상
//      저장: Captures/DCS_Views_날짜/{번호_분류}/*.mp4 (1920x1080, 30 fps, 모두 1배속)
//      앱 화면 그대로 (화면 정보 SimHUD 켬) · 장면을 처음부터 (시나리오를 켠 순간부터) 녹화. preroll 없음.
//      각 영상 첫 5 초에만 가운데 위에 "어떤 화면인지" 이름표를 띄움.
using System.Collections.Generic;
using ReachyExhibition;
using UnityEngine;

namespace ARILab
{
    public partial class CaptureDirector
    {
        // ============================================================ 공통: 앱 기본 화면 상태
        Vector3 startCamPos; Quaternion startCamRot; bool startCamKnown;

        /// <summary>Play 직후 카메라 자리 (시작 화면 영상용)</summary>
        void RememberStartCamera()
        {
            if (startCamKnown || Camera.main == null) return;
            startCamPos = Camera.main.transform.position; startCamRot = Camera.main.transform.rotation; startCamKnown = true;
        }

        /// <summary>화면 정보를 Play 시작 때 기본값으로 (사용자가 보는 화면 그대로)</summary>
        void AppScreen()
        {
            if (hud != null)
            {
                hud.show = true; hud.showStatus = true; hud.showKeys = false; hud.showScreen = true; hud.screenSize = 1; hud.showCamera = false;
            }
            SimHUD.CaptureMinimal = false; SimHUD.HideHint = false;
            SensorView.Show = false; SensorActivityPanel.Show = true; ARINavigator.ShowLines = true;
        }

        void CamMode(FollowCamera.Mode m)
        {
            if (fc == null) return;
            cam.fieldOfView = baseFov; cam.nearClipPlane = 0.1f;
            fc.enabled = true;
            // 이미 그 모드면 한 번 나갔다 들어감 (탑뷰 중심 · 자유 카메라 방향 등은 들어갈 때 정해짐)
            if (fc.mode == m) fc.SetMode(m == FollowCamera.Mode.Free ? FollowCamera.Mode.Follow : FollowCamera.Mode.Free);
            fc.SetMode(m);
        }

        // ============================================================ 정사영 탑뷰
        bool orthoWas; float orthoSizeWas, farWas; bool orthoOn;
        void TopOrtho(Bounds area)
        {
            if (!orthoOn) { orthoWas = cam.orthographic; orthoSizeWas = cam.orthographicSize; farWas = cam.farClipPlane; orthoOn = true; }
            if (fc != null) fc.enabled = false;
            cam.orthographic = true;
            float aspect = Screen.width / (float)Mathf.Max(1, Screen.height);
            cam.orthographicSize = FollowCamera.FitTopBounds(area, aspect);
            cam.farClipPlane = 200f; cam.nearClipPlane = 0.3f;
            Vector3 c = area.center;
            wantPos = () => new Vector3(c.x, 70f, c.z);
            wantLook = () => new Vector3(c.x, 0f, c.z + 0.001f);
            camK = 1f; camFollow = false;
        }

        void EndOrtho()
        {
            if (!orthoOn) return;
            cam.orthographic = orthoWas; cam.orthographicSize = orthoSizeWas; cam.farClipPlane = farWas;
            orthoOn = false;
        }

        // ============================================================ 발자취 기록
        class Trail { public readonly List<Vector3> pts = new List<Vector3>(); public readonly List<int> phase = new List<int>(); }
        Trail robotTrail;
        readonly Dictionary<RandomWalker, Trail> memberTrails = new Dictionary<RandomWalker, Trail>();
        float trailClock, trailNext;
        DocentTour.Step trailLastStep = DocentTour.Step.Idle;
        bool trailTourStarted;
        readonly List<Vector3> explainStops = new List<Vector3>();

        void ResetTrails()
        {
            robotTrail = new Trail(); memberTrails.Clear(); trailClock = 0f; trailNext = 0f;
            trailLastStep = DocentTour.Step.Idle; trailTourStarted = false; explainStops.Clear();
        }

        /// <summary>로봇 구간: 0 = 도크 → 집결, 1 = 투어 (작품 사이), 2 = 배웅 뒤 복귀</summary>
        static int PhaseOf(DocentTour.Step s)
        {
            switch (s)
            {
                case DocentTour.Step.Idle: case DocentTour.Step.Standby: case DocentTour.Step.Depart: case DocentTour.Step.Gather: case DocentTour.Step.Greet: return 0;
                case DocentTour.Step.Return: case DocentTour.Step.Docking: case DocentTour.Step.Done: return 2;
                default: return 1;
            }
        }

        void SampleTrails()
        {
            var d = sel.docent;
            trailClock += Time.deltaTime;
            if (d != null && d.CurrentStep != trailLastStep)
            {
                Debug.Log("[Capture] 투어 단계 " + DocentTour.StepLabel(d.CurrentStep) + " @ " + trailClock.ToString("F0") + " s (시뮬레이션 시간)");
                if (d.CurrentStep == DocentTour.Step.Explain) explainStops.Add(NavMath.Flat(CurRobot.transform.position));
                trailLastStep = d.CurrentStep;
                if (d.Running) trailTourStarted = true;
            }
            if (trailClock < trailNext) return;
            trailNext = trailClock + 0.2f;
            int ph = d != null ? PhaseOf(d.CurrentStep) : 1;
            Add(robotTrail, NavMath.Flat(CurRobot.transform.position), ph);
            var g = d != null ? d.Group : null;
            if (g == null) return;
            foreach (var m in g.members)
            {
                if (m == null || m.w == null) continue;
                Trail t;
                if (!memberTrails.TryGetValue(m.w, out t)) { t = new Trail(); memberTrails[m.w] = t; }
                Add(t, NavMath.Flat(m.w.transform.position), ph);
            }
        }

        static void Add(Trail t, Vector3 p, int ph)
        {
            int n = t.pts.Count;
            if (n > 0 && (t.pts[n - 1] - p).sqrMagnitude < 0.01f && t.phase[n - 1] == ph) return;
            t.pts.Add(p); t.phase.Add(ph);
        }

        // ============================================================ 위에서 보는 표시 (overlay 에 붙음 → ClearOverlay 로 지움)
        static readonly Color ColApproach = new Color(0.55f, 0.66f, 0.82f), ColTour = new Color(0.05f, 0.78f, 1f), ColReturn = new Color(0.72f, 0.48f, 1f);
        static readonly Color ColMember = new Color(1f, 0.58f, 0.12f), ColStop = Color.white, ColRed = new Color(1f, 0.22f, 0.22f), ColGreen = new Color(0.25f, 0.9f, 0.4f);
        const float OverY = 8f;   // 벽(약 4 m)보다 위에 그려서 가리지 않게. 정사영이라 높이는 화면 위치에 영향 없음

        void EnsureOverlay(string name)
        {
            if (overlay == null) overlay = new GameObject(name);
        }

        LineRenderer Poly(List<Vector3> pts, Color c, float w, float y, bool loop = false)
        {
            var lr = new GameObject("Line").AddComponent<LineRenderer>();
            lr.transform.SetParent(overlay.transform, false);
            lr.useWorldSpace = true; lr.loop = loop; lr.widthMultiplier = w;
            lr.numCapVertices = 3; lr.numCornerVertices = 3;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; lr.receiveShadows = false;
            lr.sharedMaterial = ARIMaterials.Unlit(c);
            lr.positionCount = pts.Count;
            for (int i = 0; i < pts.Count; i++) lr.SetPosition(i, NavMath.Flat(pts[i]) + Vector3.up * y);
            return lr;
        }

        /// <summary>구간별로 색을 나눠 그림 (phase 가 바뀌는 곳에서 끊음)</summary>
        void PhasedTrail(Trail t, float w, float y, Color[] cols, bool arrows)
        {
            if (t == null || t.pts.Count < 2) return;
            int start = 0;
            for (int i = 1; i <= t.pts.Count; i++)
            {
                if (i < t.pts.Count && t.phase[i] == t.phase[start]) continue;
                var seg = t.pts.GetRange(start, Mathf.Min(i + 1, t.pts.Count) - start);
                var col = cols[Mathf.Clamp(t.phase[start], 0, cols.Length - 1)];
                Poly(seg, col, w, y + t.phase[start] * 0.05f);
                if (arrows) Arrows(seg, col, w, y + 0.2f);
                start = i;
            }
        }

        /// <summary>진행 방향 화살촉 (약 7 m 마다)</summary>
        void Arrows(List<Vector3> pts, Color c, float w, float y)
        {
            float acc = 3.5f;
            for (int i = 1; i < pts.Count; i++)
            {
                Vector3 a = pts[i - 1], b = pts[i];
                float L = (b - a).magnitude;
                if (L < 1e-3f) continue;
                acc += L;
                if (acc < 7f) continue;
                acc = 0f;
                Vector3 dir = (b - a) / L;
                var lr = new GameObject("Arrow").AddComponent<LineRenderer>();
                lr.transform.SetParent(overlay.transform, false);
                lr.useWorldSpace = true; lr.positionCount = 2;
                lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                lr.sharedMaterial = ARIMaterials.Unlit(c);
                lr.widthCurve = new AnimationCurve(new Keyframe(0f, w * 3.6f), new Keyframe(1f, 0f));
                lr.SetPosition(0, NavMath.Flat(b) - dir * 0.45f + Vector3.up * y);
                lr.SetPosition(1, NavMath.Flat(b) + dir * 0.55f + Vector3.up * y);
            }
        }

        void RingAt(Vector3 c, float r, float w, Color col, float y)
        {
            const int N = 48;
            var pts = new List<Vector3>(N);
            for (int i = 0; i < N; i++) { float a = i * 2f * Mathf.PI / N; pts.Add(NavMath.Flat(c) + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r)); }
            Poly(pts, col, w, y, true);
        }

        void DiscAt(Vector3 c, float d, Color col, float y)
        {
            var disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(disc.GetComponent<Collider>());
            disc.transform.SetParent(overlay.transform, false);
            disc.transform.position = NavMath.Flat(c) + Vector3.up * y;
            disc.transform.localScale = new Vector3(d, 0.02f, d);
            var r = disc.GetComponent<Renderer>();
            r.sharedMaterial = ARIMaterials.Unlit(col);
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        void TextAt(Vector3 c, string text, float size, Color col, float y)
        {
            var tg = new GameObject("T " + text);
            tg.transform.SetParent(overlay.transform, false);
            tg.transform.position = NavMath.Flat(c) + Vector3.up * y;
            tg.transform.rotation = Quaternion.Euler(90f, 0f, 0f);   // 위에서 읽힘 (화면 위 = +Z)
            var tm = tg.AddComponent<TextMesh>();
            tm.text = text; tm.anchor = TextAnchor.MiddleCenter; tm.alignment = TextAlignment.Center;
            tm.fontSize = 96; tm.characterSize = size; tm.color = col; tm.fontStyle = FontStyle.Bold;
            ARIFonts.Apply(tm);
        }

        /// <summary>작품 번호 (어두운 원 + 흰 숫자) · 도크 · 집결 구역</summary>
        void MapMarks(bool exhibits = true)
        {
            if (exhibits)
                foreach (var ex in SceneQuery.FindAll<Exhibit>())
                {
                    Vector3 lp = NavMath.Flat(ex.ArtCenter) + ex.FrontNormal * 0.9f;
                    DiscAt(lp, 1.5f, new Color(0.08f, 0.08f, 0.1f), OverY + 0.6f);
                    TextAt(lp, ex.order.ToString(), 0.13f, Color.white, OverY + 0.7f);
                }
            DiscAt(dockPos, 1.3f, ColGreen, OverY + 0.6f);
            TextAt(dockPos, "도크", 0.07f, new Color(0.02f, 0.2f, 0.05f), OverY + 0.7f);
            RingAt(ExhibitionLayout.GatherZoneCenter, ExhibitionLayout.GatherZoneRadius, 0.12f, new Color(1f, 0.85f, 0.2f), OverY + 0.5f);
            TextAt(ExhibitionLayout.GatherZoneCenter, "집결", 0.07f, new Color(1f, 0.85f, 0.2f), OverY + 0.7f);
        }

        static string VisitOrderText()
        {
            var l = SceneQuery.FindAll<Exhibit>();
            l.Sort((a, b) => a.TourRank.CompareTo(b.TourRank));
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < l.Count; i++) sb.Append(i == 0 ? "" : " → ").Append(l[i].order);
            return sb.ToString();
        }

        static Bounds BoundsOf(IEnumerable<Vector3> pts, float margin)
        {
            bool any = false; var b = new Bounds();
            foreach (var p in pts) { var q = NavMath.Flat(p); if (!any) { b = new Bounds(q, Vector3.zero); any = true; } else b.Encapsulate(q); }
            b.Expand(new Vector3(margin * 2f, 0f, margin * 2f));
            return b;
        }

        static string Hx(Color c) { return "#" + ColorUtility.ToHtmlStringRGB(c); }

        // ============================================================ ① 탑뷰 이동 경로 사진
        const string CleanExhibitionTopView = "topview_exhibition_pink_approach";

        List<Shot> PathShots(bool cleanPlan)
        {
            var L = new List<Shot>();
            var d = sel.docent;
            const int W = 1920, H = 1080;

            // ---- 1. 계획 경로
            L.Add(new Shot
            {
                name = cleanPlan ? CleanExhibitionTopView : "topview1_route_plan", width = W, height = H,
                photo = true, settle = 1.5f, inset = false, legend = !cleanPlan, noText = cleanPlan,
                title = "탑뷰 ① 도슨트 계획 경로 — 도크 → 집결 → 작품 순서대로 → 배웅 → 도크",
                setup = () =>
                {
                    ResetRobotAtDock();
                    // 도슨트 경로는 투어를 시작할 때 만들어짐 (Scene 저장 경로 또는 자동 생성) → 한 번 시작했다가 멈춰서 그 경로를 씀
                    sel.activeIndex = 0; sel.StartDocent(); sel.StopScenario(); ResetRobotAtDock();
                    DocentRoute route = null;
                    foreach (var r in SceneQuery.FindAll<DocentRoute>()) if (r != null && r.gameObject.activeInHierarchy && r.LegCount > 0) route = r;
                    ClearOverlay(); SetVisitorsVisible(false);
                    EnsureOverlay("TopView overlay (plan)");
                    var all = new List<Vector3>();
                    var legs = new List<List<Vector3>>();
                    if (route != null) for (int i = 0; i < route.LegCount; i++) { var leg = route.Leg(i); if (leg.Count > 1) { legs.Add(leg); all.AddRange(leg); } }
                    var map = GridPlanner.RobotMap;
                    if (legs.Count > 0)
                    {
                        var toGather = map.PlanClear(dockPos, ExhibitionLayout.GatherRobotPosition, 2f, 4f);
                        toGather.Insert(0, NavMath.Flat(dockPos));
                        Color approachColor = cleanPlan ? new Color(1f, 0.16f, 0.62f) : ColApproach;
                        Poly(toGather, approachColor, 0.24f, OverY);
                        Arrows(toGather, approachColor, 0.24f, OverY + 0.2f);
                        all.AddRange(toGather);
                        if (!cleanPlan)
                        {
                            var finalLeg = legs[legs.Count - 1];
                            Vector3 approachToDock = finalLeg[finalLeg.Count - 1];
                            var back = map.PlanClear(approachToDock, dockPos, 2f, 4f);
                            back.Insert(0, approachToDock);
                            Poly(back, ColReturn, 0.24f, OverY + 0.05f);
                            Arrows(back, ColReturn, 0.24f, OverY + 0.25f);
                            all.AddRange(back);
                        }
                        foreach (var leg in legs)
                        {
                            Poly(leg, ColTour, 0.28f, OverY + 0.1f); Arrows(leg, ColTour, 0.28f, OverY + 0.3f);
                            foreach (var p in leg) DiscAt(p, 0.38f, Color.white, OverY + 0.35f);   // waypoint
                        }
                    }
                    foreach (var ex in SceneQuery.FindAll<Exhibit>())
                    {
                        DiscAt(ex.PresenterPosition, 0.75f, new Color(0.15f, 0.45f, 0.95f), OverY + 0.4f);   // 로봇 해설 위치
                        all.Add(ex.ArtCenter);
                    }
                    MapMarks(exhibits: !cleanPlan);
                    all.Add(dockPos); all.Add(ExhibitionLayout.GatherZoneCenter);
                    TopOrtho(cleanPlan ? FollowCamera.ExhibitionTopBounds : BoundsOf(all, 3.5f));
                    legendText = "<color=" + Hx(ColApproach) + ">━</color> 도크 → 집결   <color=" + Hx(ColTour) + ">━</color> 투어 경로 (흰 점 = waypoint)   <color=" + Hx(ColReturn) + ">━</color> 배웅 뒤 도크로\n" +
                                 "<color=#2673F2>●</color> 로봇 해설 위치   <b>숫자</b> 작품 번호   방문 순서 " + VisitOrderText();
                },
                cleanup = () => { EndOrtho(); ClearOverlay(); },
            });

            if (cleanPlan) return L;

            // ---- 2. 실제 이동 궤적 (투어 한 바퀴)
            L.Add(new Shot
            {
                name = "topview2_tour_actual", width = W, height = H, photo = true, settle = 1.5f, inset = false, legend = true,
                title = "탑뷰 ② 실제 이동 궤적 — 도슨트 투어 한 바퀴 (처음 ~ 도킹)",
                setup = () =>
                {
                    ResetRobotAtDock();
                    ResetTrails();
                    sel.activeIndex = 0;
                    sel.StartDocent();
                    Top(RobotAt(), 40f);
                },
                preroll = () => { SampleTrails(); return trailTourStarted && !d.Running; },
                prerollMax = 4000f, prerollScale = 4f,
                ready = () =>
                {
                    Debug.Log("[Capture] 투어 한 바퀴 시뮬레이션 시간 " + trailClock.ToString("F0") + " s · 로봇 점 " + robotTrail.pts.Count + " · 참가자 " + memberTrails.Count + "명");
                    ClearOverlay(); SetVisitorsVisible(false);
                    EnsureOverlay("TopView overlay (actual)");
                    var all = new List<Vector3>(robotTrail.pts);
                    foreach (var kv in memberTrails)
                    {
                        if (kv.Value.pts.Count < 2) continue;
                        Poly(kv.Value.pts, ColMember, 0.07f, OverY - 0.3f);
                    }
                    PhasedTrail(robotTrail, 0.26f, OverY, new[] { ColApproach, ColTour, ColReturn }, true);
                    foreach (var p in explainStops) RingAt(p, 0.6f, 0.1f, ColStop, OverY + 0.45f);
                    MapMarks();
                    all.Add(dockPos); all.Add(ExhibitionLayout.GatherZoneCenter);
                    foreach (var ex in SceneQuery.FindAll<Exhibit>()) all.Add(ex.ArtCenter);
                    TopOrtho(BoundsOf(all, 3.5f));
                    int mins = Mathf.FloorToInt(trailClock / 60f), secs = Mathf.RoundToInt(trailClock - mins * 60f);
                    legendText = "<color=" + Hx(ColApproach) + ">━</color> 로봇: 도크 → 집결   <color=" + Hx(ColTour) + ">━</color> 로봇: 투어   <color=" + Hx(ColReturn) + ">━</color> 로봇: 배웅 뒤 복귀\n" +
                                 "<color=" + Hx(ColMember) + ">━</color> 참가자 " + memberTrails.Count + "명   ○ 해설한 자리   투어 " + mins + "분 " + secs + "초 (시뮬레이션 시간)";
                },
                cleanup = () => { EndOrtho(); ClearOverlay(); },
            });

            // ---- 3. 예외 ① 혼잡 → 다른 작품으로
            Exhibit skippedEx = null;
            L.Add(new Shot
            {
                name = "topview3_crowd_reroute", width = W, height = H, photo = true, settle = 1.5f, inset = false, legend = true,
                title = "탑뷰 ③ 예외 ① 다음 작품 앞이 붐빔 → 건너뛰고 다른 작품으로 경로 변경",
                setup = () =>
                {
                    ResetRobotAtDock();
                    ResetTrails(); skippedEx = null;
                    StartSituation(SituationScenario.Situation.CrowdedSkip);
                    Top(RobotAt(), 40f);
                },
                preroll = () =>
                {
                    SampleTrails();
                    if (skippedEx == null && d.Skipped.Count > 0) skippedEx = d.Skipped[0];
                    return skippedEx != null && d.CurrentStep == DocentTour.Step.Explain;
                },
                prerollMax = 300f, prerollScale = 2f,
                ready = () =>
                {
                    ClearOverlay();
                    EnsureOverlay("TopView overlay (crowd)");
                    var all = new List<Vector3>(robotTrail.pts);
                    foreach (var kv in memberTrails) if (kv.Value.pts.Count > 1) Poly(kv.Value.pts, ColMember, 0.07f, OverY - 0.3f);
                    Poly(robotTrail.pts, ColTour, 0.26f, OverY); Arrows(robotTrail.pts, ColTour, 0.26f, OverY + 0.2f);
                    if (robotTrail.pts.Count > 0) DiscAt(robotTrail.pts[0], 0.7f, Color.white, OverY + 0.4f);
                    if (skippedEx != null)
                    {
                        RingAt(skippedEx.VisitorCenter, skippedEx.visitorZoneRadius + 1.2f, 0.16f, ColRed, OverY + 0.5f);
                        TextAt(skippedEx.VisitorCenter + Vector3.right * (skippedEx.visitorZoneRadius + 3.6f), "혼잡 → 건너뜀", 0.07f, ColRed, OverY + 0.7f);
                        all.Add(skippedEx.ArtCenter); all.Add(skippedEx.VisitorCenter);
                    }
                    var cur = d.CurrentExhibit;
                    if (cur != null) { RingAt(cur.PresenterPosition, 0.9f, 0.14f, ColGreen, OverY + 0.5f); all.Add(cur.ArtCenter); }
                    MapMarks(true);
                    var b = BoundsOf(all, 4.5f);
                    TopOrtho(b);
                    legendText = "<color=" + Hx(ColTour) + ">━</color> 로봇 이동 (흰 점 = 출발)   <color=" + Hx(ColMember) + ">━</color> 투어 참가자   <color=" + Hx(ColRed) + ">○</color> 사람이 몰린 작품 (건너뜀)   <color=" + Hx(ColGreen) + ">○</color> 대신 간 작품   사람 = 지금 위치";
                },
                cleanup = () => { EndOrtho(); ClearOverlay(); },
            });

            // ---- 4. 앱 탑뷰 화면 그대로 ([T] + [L])
            L.Add(new Shot
            {
                name = "topview4_app_topview", width = W, height = H, photo = true, settle = 9f, inset = false, noText = true, useFollowCam = true,
                title = "탑뷰 ④ 앱 화면 [T] 탑뷰 + [L] 경로 · waypoint",
                setup = () =>
                {
                    ResetRobotAtDock();
                    int vi; FindExhibit(5, out vi);
                    Docent(vi, DocentTour.StageStart.MoveTo);
                    AppScreen();
                    CamMode(FollowCamera.Mode.TopDown);
                },
            });
            return L;
        }

        // ============================================================ ② 화면(뷰)별 영상 — 처음부터, 1배속, 앱 화면 그대로
        List<Shot> ViewShots()
        {
            var L = new List<Shot>();
            var d = sel.docent;
            const int W = 1920, H = 1080;
            const string V1 = "1_시작화면", V2 = "2_카메라시점", V3 = "3_화면정보", V4 = "4_센서소개", V5 = "5_Reachy데스크", V6 = "6_도슨트전체";
            var reachyView = Object.FindAnyObjectByType<ReachyViewController>();

            System.Action<Shot> common = s => { s.width = W; s.height = H; s.inset = false; s.useFollowCam = true; s.caption = true; };

            // ---- 1. Play 직후 시작 화면
            var v01 = new Shot
            {
                name = "v01_play_start", sub = V1, seconds = 20f,
                title = "시작 화면 · Play 직후 기본 화면 (수동 조작 · 자유 카메라 · 로봇은 충전 도크)",
                setup = () =>
                {
                    ResetRobotAtDock();
                    AppScreen();
                    if (startCamKnown) cam.transform.SetPositionAndRotation(startCamPos, startCamRot);
                    CamMode(fc != null ? fc.startMode : FollowCamera.Mode.Free);
                },
                stills = new[] { 8f },
            };
            common(v01); L.Add(v01);

            // ---- 2. 카메라 시점 (도슨트 [1] 을 켠 순간부터)
            System.Action<string, string, float, FollowCamera.Mode, float[]> camShot = (name, title, sec, mode, st) =>
            {
                var s = new Shot
                {
                    name = name, sub = V2, seconds = sec, title = title,
                    setup = () =>
                    {
                        ResetRobotAtDock();
                        AppScreen();
                        sel.activeIndex = 0;
                        sel.StartDocent();
                        CamMode(mode);
                    },
                    stills = st,
                };
                common(s); L.Add(s);
            };
            camShot("v02_follow_F", "[F] 추적 카메라 · 로봇 뒤에서 따라감 — 도슨트 [1] 시작부터", 120f, FollowCamera.Mode.Follow, new[] { 10f, 60f });
            camShot("v03_robot_eye_V", "[V] 로봇 시점 · 아리 머리 카메라로 보는 화면 — 도슨트 [1] 시작부터", 100f, FollowCamera.Mode.RobotEye, new[] { 10f, 60f });
            camShot("v04_topdown_T", "[T] 탑뷰 · 위에서 내려다봄 + [L] 경로 · waypoint — 도슨트 [1] 시작부터", 120f, FollowCamera.Mode.TopDown, new[] { 10f, 60f });
            camShot("v05_cinematic_N", "[N] 촬영 모드 · 장면에 맞춰 자동으로 바뀌는 카메라 — 도슨트 [1] 시작부터", 120f, FollowCamera.Mode.Cinematic, new[] { 10f, 60f });
            var v06 = new Shot
            {
                name = "v06_visitor_pov_3", sub = V2, seconds = 150f,
                title = "[3] 사람 시점 · 투어 참가자가 되어 집결 구역에서 아리를 기다렸다가 따라감",
                setup = () =>
                {
                    ResetRobotAtDock();
                    AppScreen();
                    sel.activeIndex = 0;
                    CamMode(FollowCamera.Mode.Free);
                    sel.ToggleVisitorView();   // 키 3 과 같음: 투어 시작 + 사람 시점
                },
                stills = new[] { 15f, 90f },
            };
            common(v06); L.Add(v06);

            // ---- 3. 화면 정보 (패널)
            var v07 = new Shot
            {
                name = "v07_sensor_recognition_O", sub = V3, seconds = 70f,
                title = "[O] 센서 인식 · 카메라 시야 · 사람 상자 · LiDAR 거리 (왼쪽 아래 패널 + 3D 표시) — 도슨트 시작부터",
                setup = () =>
                {
                    ResetRobotAtDock();
                    AppScreen();
                    SensorView.Show = true;
                    sel.activeIndex = 0;
                    sel.StartDocent();
                    CamMode(FollowCamera.Mode.Follow);
                },
                stills = new[] { 30f },
            };
            common(v07); L.Add(v07);
            var v08 = new Shot
            {
                name = "v08_all_panels", sub = V3, seconds = 70f,
                title = "화면 정보 전부 켬 · [I] 상태 [K] 조작 안내 [M] 터치스크린 크게 [G] 카메라 영상 [J] 센서 작동 [L] 경로",
                setup = () =>
                {
                    ResetRobotAtDock();
                    AppScreen();
                    if (hud != null) { hud.showKeys = true; hud.screenSize = 2; hud.showScreen = true; hud.showCamera = true; }
                    sel.activeIndex = 0;
                    sel.StartDocent();
                    CamMode(FollowCamera.Mode.Follow);
                },
                stills = new[] { 30f },
            };
            common(v08); L.Add(v08);

            // ---- 4. 센서 소개 [4]
            var v09 = new Shot
            {
                name = "v09_sensor_intro_overview_4", sub = V4, seconds = 25f,
                title = "[4] 센서 소개 · 전체 보기 (아리의 센서 6종 위치)",
                setup = () =>
                {
                    ResetRobotAtDock();
                    AppScreen();
                    SensorShowcase.CaptureMode = true; SensorShowcase.CaptureShowHint = true;
                    var sc = SensorShowcase.Instance != null ? SensorShowcase.Instance : Object.FindAnyObjectByType<SensorShowcase>();
                    if (sc != null) sc.CaptureGo(-1);
                },
                cleanup = () => { if (SensorShowcase.Instance != null) SensorShowcase.Instance.CaptureExit(); SensorShowcase.CaptureMode = false; SensorShowcase.CaptureShowHint = false; },
                stills = new[] { 8f },
            };
            common(v09); v09.caption = false; v09.noText = true; v09.useFollowCam = false; L.Add(v09);
            float touchLastAt = -1f;
            var v10 = new Shot
            {
                name = "v10_sensor6_touch_from_start", sub = V4, seconds = 150f,
                title = "[4] → [6] 터치스크린 시나리오를 처음부터 (참가자가 모여서 출발 버튼을 누를 때까지)",
                setup = () =>
                {
                    ResetRobotAtDock();
                    AppScreen();
                    SensorShowcase.CaptureMode = true; SensorShowcase.CaptureShowHint = true; touchLastAt = -1f;
                    var sc = SensorShowcase.Instance != null ? SensorShowcase.Instance : Object.FindAnyObjectByType<SensorShowcase>();
                    if (sc != null) sc.CaptureGo(5);
                },
                // 마지막 단계(버튼 누름 → 출발)에 들어간 뒤 10 s 더 찍고 끝
                tick = t => { var sc = SensorShowcase.Instance; if (touchLastAt < 0f && sc != null && sc.StepCount > 0 && sc.CurrentPhase >= sc.StepCount - 1) touchLastAt = t; },
                done = () => touchLastAt >= 0f && CurrentVideoTime() - touchLastAt > 10f,
                minSeconds = 20f,
                cleanup = () => { if (SensorShowcase.Instance != null) SensorShowcase.Instance.CaptureExit(); SensorShowcase.CaptureMode = false; SensorShowcase.CaptureShowHint = false; },
                stills = new[] { 20f, 80f },
            };
            common(v10); v10.caption = false; v10.noText = true; v10.useFollowCam = false; L.Add(v10);

            // ---- 5. Reachy 인포데스크 [5]
            if (reachyView != null)
            {
                var v11 = new Shot
                {
                    name = "v11_reachy_split_5", sub = V5, seconds = 120f,   // 무리가 들어와 팜플렛을 받는 한 차례가 들어가도록
                    title = "[5] 한 번 · Reachy 눈 시점 | 관람객 시점 (반반 화면)",
                    setup = () => { AppScreen(); ReachyViewController.KeepDuringCapture = true; reachyView.SetMode(ReachyViewController.View.Split); },
                    cleanup = () => { reachyView.SetMode(ReachyViewController.View.Ari); ReachyViewController.KeepDuringCapture = false; },
                    stills = new[] { 20f },
                };
                common(v11); L.Add(v11);
                var v12 = new Shot
                {
                    name = "v12_reachy_desk_5", sub = V5, seconds = 45f,
                    title = "[5] 두 번 · 인포데스크 전경 (Reachy 2 + 팜플렛 받는 관람객 무리)",
                    setup = () => { AppScreen(); ReachyViewController.KeepDuringCapture = true; reachyView.SetMode(ReachyViewController.View.Desk); },
                    cleanup = () => { reachyView.SetMode(ReachyViewController.View.Ari); ReachyViewController.KeepDuringCapture = false; },
                    stills = new[] { 15f },
                };
                common(v12); L.Add(v12);
            }

            // ---- 6. 도슨트 투어 전체 (처음 ~ 도킹, 1배속, [F] 추적 카메라)
            bool started = false;
            var v13 = new Shot
            {
                name = "v13_docent_full_tour", sub = V6, seconds = 3600f,
                title = "도슨트 투어 전체 · [1] 시작 → 집결 → 작품 해설 → 배웅 · 설문 → 복귀 · 도킹 ([F] 추적 카메라, 1배속)",
                setup = () =>
                {
                    ResetRobotAtDock(); started = false;
                    AppScreen();
                    sel.activeIndex = 0;
                    sel.StartDocent();
                    CamMode(FollowCamera.Mode.Follow);
                },
                tick = t => { if (d.Running) started = true; },
                done = () => started && !d.Running,
                minSeconds = 10f,
                stills = new[] { 30f, 300f, 600f },
            };
            common(v13); L.Add(v13);
            return L;
        }
    }
}
