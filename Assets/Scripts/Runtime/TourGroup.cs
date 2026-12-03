// ARI Unity Lab - TourGroup: 도슨트 투어 참가자 (사전 신청한 관람객) 움직임
//   Gathering : 신청자들이 각자 위치(주로 왼쪽 입구 Information 쪽)에서 집결 구역으로 걸어옴 (관람객용 지도 A*), 도착 시각은 제각각
//   Following : 로봇이 지나간 자취(trail)를 1.8 m 뒤부터 두 줄로 따라감 → 로봇 경로가 이미 안전하므로 벽을 뚫지 않음
//   Viewing   : 작품 앞 관람 위치(Exhibit 관람 영역, 로봇과 1.3 m 이상)로 흩어져 작품을 봄
//   Farewell  : 출구 앞에서 로봇 앞에 모임 → Release 후 다시 자유 관람
//   터치스크린 : StartTouch() — 참가자가 한 명씩 로봇 화면 앞(화면에서 약 0.45~0.5 m, DCS 2026-11-30 예전 0.74 m)까지 가서
//               손가락으로 직접 버튼을 누르고(팔이 모자라면 상체를 숙임, 출발 버튼 · 설문) 제자리로 돌아감.
//               그 사람만 개인 공간 예외(allowCloseToRobot). 나머지는 늘 로봇과 robotSpace(1.5 m) 이상.
//   (2026-11-11) 참가자는 형광 조끼 + 가슴에 "도슨트 관람중" 배지 (2026-11-16 명찰 → 캔뱃지) (VisitorBody), 화면을 누를 때 오른손을 뻗어 직접 누름.
//               설문은 사람이 서 있는 쪽에서 로봇에게 다가가고(로봇 정면으로 돌아가지 않음), 로봇이 그 사람 쪽으로 돈다 (DocentTour).
//   로봇은 이 정보를 직접 쓰지 않는다. 로봇은 카메라·LiDAR 로 사람을 "센서로" 센다 (DocentTour).
using System.Collections.Generic;
using UnityEngine;

namespace ARILab
{
    public class TourGroup : MonoBehaviour
    {
        public enum GroupMode { None, Gathering, Following, Viewing, Farewell }

        [Header("따라가기")]
        public float followDistance = 1.8f;
        public float rowSpacing = 0.9f;
        public float lateralOffset = 0.45f;
        public float walkSpeed = 0.85f;
        public float catchUpSpeed = 1.25f;
        [Tooltip("작품 관람·배웅 위치는 로봇에게서 이 거리 이상")]
        public float minDistanceFromRobot = 1.7f;

        [Header("터치스크린 사용 (출발 버튼 · 설문)")]
        [Tooltip("화면을 누를 때 로봇 중심에서 사람까지 거리 m")]
        public float touchDistance = 0.65f;
        [Tooltip("설문 때 가슴 터치스크린에서 사람 중심까지 수평 거리 m (2026-11-16: 예전엔 touchDistance 0.65 m = 화면에서 약 0.74 m 로 너무 멀어서 줄임)")]
        public float surveyScreenDistance = 0.5f;
        [Tooltip("출발 버튼: 가슴 터치스크린에서 사람 중심까지 수평 거리 m (DCS 2026-11-30: 예전엔 로봇 중심에서 0.65 m = 화면에서 약 0.74 m 라 팔이 닿지 않았음)")]
        public float startScreenDistance = 0.44f;
        [Tooltip("사람이 로봇 몸통(바퀴 받침)과 겹치지 않는 최소 거리: 로봇 중심에서 m")]
        public float minFromRobotCenter = 0.38f;
        [Tooltip("설문: 로봇이 아직 사람 쪽으로 돌아서지 않았으면 로봇 중심에서 이 거리 밖에서 기다림 m (몸통 뒤쪽과 겹치지 않게)")]
        public float surveyWaitDistance = 0.8f;

        public GroupMode Mode { get; private set; }
        public int Count { get { return members.Count; } }

        public class Member
        {
            public RandomWalker w;
            public int rank;
            public List<Vector3> path;
            public int pi;
            public float delay;
            public Vector3 look;
            public bool onTrail;
            public float progress;
        }

        public readonly List<Member> members = new List<Member>();

        // ---- 터치스크린 사용 순서
        Member toucher; int touchPhase; float touchTimer, touchDwell; int touchLeft; bool touchRandom;
        Transform touchRobot; Vector3 touchHome; Vector3 touchLook;
        bool touchFromOwnSide;       // true = 사람이 서 있는 쪽에서 로봇에게 다가감 (설문), false = 로봇 정면으로 (출발 버튼)
        Transform touchScreen;       // torso_touchscreen_display_link

        static VisitorBody Body(RandomWalker w)
        {
            var b = w.GetComponent<VisitorBody>();
            if (b == null) b = w.gameObject.AddComponent<VisitorBody>();
            return b;
        }

        /// <summary>지금 화면을 쓰러 오가는 사람 (없으면 null) — DocentTour 가 로봇을 이 사람 쪽으로 돌림</summary>
        public Transform ToucherTransform { get { return toucher != null && toucher.w != null && touchPhase < 2 ? toucher.w.transform : null; } }

        /// <summary>참가자들의 가운데 (없으면 fallback)</summary>
        public Vector3 GroupCenter(Vector3 fallback)
        {
            Vector3 c = Vector3.zero; int n = 0;
            foreach (var m in members) if (m.w != null) { c += NavMath.Flat(m.w.transform.position); n++; }
            return n > 0 ? c / n : fallback;
        }

        /// <summary>로봇 가슴 터치스크린 중심 (월드)</summary>
        Vector3 ScreenPoint()
        {
            if (touchRobot == null) return Vector3.zero;
            if (touchScreen == null || !touchScreen.IsChildOf(touchRobot)) touchScreen = NavMath.FindDeep(touchRobot, "torso_touchscreen_display_link");
            if (touchScreen != null) return touchScreen.position;
            return touchRobot.position + Vector3.up * 1.22f + NavMath.Flat(touchRobot.forward).normalized * 0.2f;
        }
        readonly List<Member> touchedAlready = new List<Member>();
        /// <summary>지금까지 화면 버튼을 누른 횟수 (DocentTour 가 바뀐 것을 보고 진행)</summary>
        public int TouchPressCount { get; private set; }
        public int TouchesDone { get; private set; }
        public bool TouchActive { get { return toucher != null || touchLeft > 0; } }
        public string TouchStatus { get; private set; } = "";
        readonly List<Vector3> trail = new List<Vector3>();
        readonly List<float> cum = new List<float>();
        Transform robot;
        System.Random rng = new System.Random(20261102);

        public bool IsMember(Transform t)
        {
            if (t == null) return false;
            foreach (var m in members) if (m.w != null && (t == m.w.transform || t.IsChildOf(m.w.transform))) return true;
            return false;
        }

        // ============================================================ 신청자 선택 · 집결
        /// <summary>사전 신청자 count 명을 고르고 집결 구역으로 보낸다. 왼쪽 입구(Information) 쪽에 있는 사람부터</summary>
        public void Register(int count, Vector3 zoneCenter, float zoneRadius, Vector3 lookAt)
        {
            ReleaseAll();
            var cands = new List<RandomWalker>();
            foreach (var w in RandomWalker.All) if (w != null && !w.Forced) cands.Add(w);
            cands.Sort((a, b) =>
            {
                int ia = ExhibitionLayout.InInfo(a.transform.position) ? 0 : 1, ib = ExhibitionLayout.InInfo(b.transform.position) ? 0 : 1;
                if (ia != ib) return ia.CompareTo(ib);
                return (a.transform.position - zoneCenter).sqrMagnitude.CompareTo((b.transform.position - zoneCenter).sqrMagnitude);
            });
            var spots = new List<Vector3>();
            var map = GridPlanner.VisitorMap;
            for (int i = 0; i < cands.Count && members.Count < count; i++)
            {
                Vector3 spot = PickSpot(() =>
                {
                    float ang = (float)rng.NextDouble() * Mathf.PI * 2f, r = Mathf.Sqrt((float)rng.NextDouble()) * (zoneRadius - 0.4f);
                    return zoneCenter + new Vector3(Mathf.Cos(ang) * r, 0f, Mathf.Sin(ang) * r);
                }, spots, 0.8f, Vector3.positiveInfinity, 0f);
                var m = new Member { w = cands[i], rank = members.Count, look = lookAt };
                m.path = map.Plan(m.w.transform.position, spot);
                if (m.path.Count == 0) m.path.Add(spot);
                m.delay = (float)rng.NextDouble() * 6f + i * 1.2f;    // 도착 시각이 제각각이 되도록
                spots.Add(spot);
                members.Add(m);
                Body(m.w).SetTourOutfit(true);   // (조끼 +) 배지
                m.w.ScriptHold(m.w.transform.position + m.w.transform.forward);
            }
            Mode = GroupMode.Gathering;
            Debug.Log("[TourGroup] 사전 신청자 " + members.Count + "명 → 집결 구역으로 이동");
        }

        /// <summary>
        /// 상황 시나리오용: 집결 과정 없이 count 명을 바로 정해 자리에 둔다.
        ///   behindRobot = true  → 로봇 뒤 followDistance 부터 두 줄 (곧 StartFollowing)
        ///   behindRobot = false → 작품 ex 관람 위치 (Viewing, 작품을 봄)
        /// 시나리오가 붙잡아 둔 사람(혼잡·돌진 연출)은 고르지 않는다.
        /// </summary>
        public void PlaceGroup(int count, Transform robotTf, Exhibit ex, bool behindRobot)
        {
            ReleaseAll();
            robot = robotTf;
            Vector3 rp = NavMath.Flat(robotTf.position), f = NavMath.Flat(robotTf.forward).normalized, r = Vector3.Cross(Vector3.up, f);
            var cands = new List<RandomWalker>();
            foreach (var w in RandomWalker.All) if (w != null && !w.Forced) cands.Add(w);
            cands.Sort((a, b) => (a.transform.position - robotTf.position).sqrMagnitude.CompareTo((b.transform.position - robotTf.position).sqrMagnitude));
            var map = GridPlanner.VisitorMap;
            var spots = new List<Vector3>();
            for (int i = 0; i < cands.Count && members.Count < count; i++)
            {
                int k = members.Count;
                Vector3 spot;
                if (behindRobot || ex == null)
                {
                    Vector3 want = rp - f * FollowGap(k) + r * (k % 2 == 0 ? lateralOffset : -lateralOffset);
                    spot = map.IsBlocked(want) ? map.NearestFreePoint(want) : want;
                }
                else spot = PickSpot(() => ex.RandomViewingSpot(rng), spots, 0.75f, rp, minDistanceFromRobot);
                spots.Add(spot);
                var m = new Member { w = cands[i], rank = k, look = ex != null && !behindRobot ? ex.ArtCenter : robotTf.position + Vector3.up * 1.2f };
                m.w.Place(spot, m.look);
                m.w.ScriptHold(m.look);
                members.Add(m);
                Body(m.w).SetTourOutfit(true);   // (조끼 +) 배지
            }
            Mode = behindRobot ? GroupMode.None : GroupMode.Viewing;
            Debug.Log("[TourGroup] 상황 시나리오: 참가자 " + members.Count + "명 배치 (" + (behindRobot ? "로봇 뒤" : "작품 관람 위치") + ")");
        }

        Vector3 PickSpot(System.Func<Vector3> gen, List<Vector3> taken, float minGap, Vector3 avoid, float avoidDist)
        {
            var map = GridPlanner.VisitorMap;
            Vector3 best = gen();
            for (int k = 0; k < 40; k++)
            {
                Vector3 p = gen();
                if (map.IsBlocked(p)) continue;
                if (avoidDist > 0f && (NavMath.Flat(p - avoid)).magnitude < avoidDist) continue;
                bool ok = true;
                foreach (var t in taken) if ((t - p).magnitude < minGap) { ok = false; break; }
                if (ok) return p;
                best = p;
            }
            return map.NearestFreePoint(best);
        }

        /// <summary>집결 구역 안에 실제로 서 있는 신청자 수 (정답값, 디버그용 — 로봇은 센서로 셈)</summary>
        public int ArrivedCount(Vector3 c, float r)
        {
            int k = 0;
            foreach (var m in members) if (m.w != null && NavMath.Flat(m.w.transform.position - c).magnitude <= r + 0.3f && !m.w.ScriptMoving) k++;
            return k;
        }

        // ============================================================ 로봇 따라가기
        public void StartFollowing(Transform robotTf)
        {
            robot = robotTf;
            trail.Clear(); cum.Clear();
            trail.Add(NavMath.Flat(robot.position)); cum.Add(0f);
            // 로봇과 가까운 사람이 앞줄
            members.Sort((a, b) => (a.w.transform.position - robot.position).sqrMagnitude.CompareTo((b.w.transform.position - robot.position).sqrMagnitude));
            for (int i = 0; i < members.Count; i++) { var m = members[i]; m.rank = i; m.onTrail = false; m.progress = 0f; m.path = null; m.pi = 0; m.delay = 0f; }
            Mode = GroupMode.Following;
        }

        float FollowGap(int rank) { return followDistance + (rank / 2) * rowSpacing; }
        float RobotS { get { return cum.Count > 0 ? cum[cum.Count - 1] : 0f; } }

        Vector3 TrailPoint(float s, out Vector3 tangent)
        {
            tangent = robot != null ? NavMath.Flat(robot.forward) : Vector3.forward;
            if (trail.Count == 0) return Vector3.zero;
            if (trail.Count == 1 || s <= 0f) { if (trail.Count > 1) tangent = (trail[1] - trail[0]).normalized; return trail[0]; }
            for (int i = 1; i < trail.Count; i++)
            {
                if (cum[i] >= s)
                {
                    float t = Mathf.InverseLerp(cum[i - 1], cum[i], s);
                    tangent = (trail[i] - trail[i - 1]).normalized;
                    return Vector3.Lerp(trail[i - 1], trail[i], t);
                }
            }
            return trail[trail.Count - 1];
        }

        float ProjectProgress(Vector3 p, float around)
        {
            float best = around, bd = float.PositiveInfinity;
            for (int i = 0; i < trail.Count; i++)
            {
                if (cum[i] < around - 1f || cum[i] > around + 3f) continue;
                float d = (trail[i] - p).sqrMagnitude;
                if (d < bd) { bd = d; best = cum[i]; }
            }
            return Mathf.Max(around, best);
        }

        // ============================================================ 작품 관람 · 배웅
        public void GoViewing(Exhibit ex, Vector3 robotPos)
        {
            if (ex == null) return;
            var spots = new List<Vector3>();
            var map = GridPlanner.VisitorMap;
            foreach (var m in members)
            {
                if (m.w == null) continue;
                Vector3 spot = PickSpot(() => ex.RandomViewingSpot(rng), spots, 0.75f, robotPos, minDistanceFromRobot);
                spots.Add(spot);
                m.path = map.Plan(m.w.transform.position, spot);
                if (m.path.Count == 0) m.path.Add(spot);
                m.pi = 0; m.look = ex.ArtCenter; m.delay = (float)rng.NextDouble() * 0.8f;
            }
            Mode = GroupMode.Viewing;
        }

        public void GoFarewell(Vector3 robotPos, Vector3 robotForward)
        {
            var spots = new List<Vector3>();
            var map = GridPlanner.VisitorMap;
            Vector3 f = NavMath.Flat(robotForward).normalized, r = Vector3.Cross(Vector3.up, f);
            foreach (var m in members)
            {
                if (m.w == null) continue;
                Vector3 spot = PickSpot(() => robotPos + f * (1.8f + (float)rng.NextDouble() * 1.2f) + r * ((float)rng.NextDouble() * 3f - 1.5f), spots, 0.75f, robotPos, minDistanceFromRobot);
                spots.Add(spot);
                m.path = map.Plan(m.w.transform.position, spot);
                if (m.path.Count == 0) m.path.Add(spot);
                m.pi = 0; m.look = robotPos + Vector3.up * 1.2f; m.delay = 0f;
            }
            Mode = GroupMode.Farewell;
        }

        public void ReleaseAll()
        {
            CancelTouch();
            foreach (var m in members)
                if (m.w != null)
                {
                    m.w.allowCloseToRobot = false; m.w.ReleaseForce();
                    var b = m.w.GetComponent<VisitorBody>();
                    if (b != null) { b.SetTourOutfit(false); b.StopReach(); }
                }
            members.Clear();
            trail.Clear(); cum.Clear();
            Mode = GroupMode.None;
        }

        // ============================================================ 갱신
        void Update()
        {
            if (Mode == GroupMode.None) return;
            float dt = Time.deltaTime;
            if (Mode == GroupMode.Following) RecordTrail();
            UpdateTouch(dt);
            foreach (var m in members)
            {
                if (m.w == null || m == toucher) continue;
                if (Mode == GroupMode.Following) UpdateFollower(m);
                else WalkPath(m, dt, Mode == GroupMode.Gathering ? walkSpeed : walkSpeed * 1.1f);
            }
        }

        void RecordTrail()
        {
            if (robot == null) return;
            Vector3 p = NavMath.Flat(robot.position);
            if (trail.Count == 0) { trail.Add(p); cum.Add(0f); return; }
            float d = (p - trail[trail.Count - 1]).magnitude;
            if (d >= 0.25f) { trail.Add(p); cum.Add(cum[cum.Count - 1] + d); }
        }

        void WalkPath(Member m, float dt, float spd)
        {
            if (m.delay > 0f) { m.delay -= dt; m.w.ScriptHold(m.w.transform.position + m.w.transform.forward); return; }
            if (m.path == null || m.pi >= m.path.Count) { m.w.ScriptHold(m.look); return; }
            Vector3 t = m.path[m.pi];
            if (NavMath.Flat(t - m.w.transform.position).magnitude < (m.pi == m.path.Count - 1 ? 0.15f : 0.4f)) { m.pi++; if (m.pi >= m.path.Count) { m.w.ScriptHold(m.look); return; } t = m.path[m.pi]; }
            m.w.ScriptMoveTo(t, spd);
        }

        void UpdateFollower(Member m)
        {
            float gap = FollowGap(m.rank);
            float sT = RobotS - gap;
            Vector3 lookRobot = robot != null ? robot.position + Vector3.up * 1.2f : m.w.transform.position + m.w.transform.forward;
            float toRobot = robot != null ? NavMath.Flat(robot.position - m.w.transform.position).magnitude : 99f;
            if (toRobot < m.w.robotSpace) { m.w.ScriptHold(lookRobot); return; }   // 로봇 개인 공간 안으로는 다가가지 않음
            if (!m.onTrail)
            {
                if (RobotS < 1.6f) { m.w.ScriptHold(lookRobot); return; }       // 로봇이 자리를 떠난 뒤 출발
                if (m.path == null)
                {
                    m.path = GridPlanner.VisitorMap.Plan(m.w.transform.position, trail[0]);
                    if (m.path.Count == 0) m.path.Add(trail[0]);
                    m.pi = 0;
                }
                if (m.pi < m.path.Count)
                {
                    Vector3 t = m.path[m.pi];
                    if (NavMath.Flat(t - m.w.transform.position).magnitude < 0.4f) m.pi++;
                    if (m.pi < m.path.Count) { m.w.ScriptMoveTo(m.path[m.pi], catchUpSpeed); return; }
                }
                m.onTrail = true; m.progress = 0f;
            }
            m.progress = ProjectProgress(NavMath.Flat(m.w.transform.position), m.progress);
            float behind = sT - m.progress;
            if (behind < 0.25f) { m.w.ScriptHold(lookRobot); return; }
            Vector3 tan;
            Vector3 p = TrailPoint(Mathf.Min(m.progress + 0.9f, sT), out tan);
            Vector3 side = Vector3.Cross(Vector3.up, tan).normalized * (m.rank % 2 == 0 ? lateralOffset : -lateralOffset);
            m.w.ScriptMoveTo(p + side, behind > 2.5f ? catchUpSpeed : walkSpeed);
        }

        // ============================================================ 터치스크린 (출발 버튼 · 설문)
        /// <summary>참가자 count 명이 차례로 로봇 화면 앞에 가서 dwell 초 동안 누르고 돌아온다</summary>
        public void StartTouch(int count, Transform robotTf, float dwell, string label, bool randomOrder = false, bool fromOwnSide = false)
        {
            CancelTouch();
            touchRandom = randomOrder;
            touchFromOwnSide = fromOwnSide;
            touchedAlready.Clear();
            touchRobot = robotTf; touchDwell = dwell; touchLeft = Mathf.Min(count, members.Count); TouchesDone = 0;
            TouchStatus = label;
            NextToucher();
        }

        public void CancelTouch()
        {
            if (toucher != null && toucher.w != null)
            {
                toucher.w.allowCloseToRobot = false;
                var b = toucher.w.GetComponent<VisitorBody>();
                if (b != null) b.StopReach();
            }
            toucher = null; touchLeft = 0;
        }

        void NextToucher()
        {
            toucher = null;
            if (touchLeft <= 0 || touchRobot == null) return;
            float best = float.PositiveInfinity;
            foreach (var m in members)
            {
                if (m.w == null || touchedAlready.Contains(m)) continue;
                // 출발 버튼 = 가장 가까운 사람, 설문 = 무작위
                float d = touchRandom ? (float)rng.NextDouble() : NavMath.Flat(m.w.transform.position - touchRobot.position).magnitude;
                if (d < best) { best = d; toucher = m; }
            }
            if (toucher == null) { touchLeft = 0; return; }
            touchLeft--;
            touchedAlready.Add(toucher);
            touchHome = toucher.w.transform.position;
            Vector3 approach = NavMath.Flat(touchRobot.forward).normalized;
            if (touchFromOwnSide)
            {
                // 설문: 그 사람이 서 있는 쪽에서 로봇에게 다가감 → 로봇이 그쪽으로 돌아섬
                Vector3 toPerson = NavMath.Flat(toucher.w.transform.position - touchRobot.position);
                if (toPerson.sqrMagnitude > 0.04f) approach = toPerson.normalized;
            }
            // 화면 기준으로 가까이 (출발 버튼 · 설문 모두). 화면은 로봇 중심보다 조금 뒤(URDF x -0.093)에 있으므로 그 앞뒤 위치를 더함
            //   DCS 2026-11-30: 출발 버튼도 예전엔 로봇 중심에서 touchDistance(0.65 m) → 손이 화면에 닿지 않아 화면 거리 기준으로 바꿈
            float screenAhead = Vector3.Dot(NavMath.Flat(ScreenPoint() - touchRobot.position), NavMath.Flat(touchRobot.forward).normalized);
            float dist = Mathf.Clamp(screenAhead + (touchFromOwnSide ? surveyScreenDistance : startScreenDistance), minFromRobotCenter, touchDistance);
            Vector3 front = NavMath.Flat(touchRobot.position + approach * dist);
            toucher.path = GridPlanner.VisitorMap.Plan(toucher.w.transform.position, front);
            if (toucher.path.Count == 0) toucher.path.Add(front);
            toucher.path[toucher.path.Count - 1] = front;   // 로봇 앞은 지도상 막혀 있을 수 있음
            toucher.pi = 0;
            toucher.w.allowCloseToRobot = true;
            toucher.w.closeStopDistance = Mathf.Min(0.55f, dist - 0.08f);   // 목표보다 앞에서 멈추지 않게
            touchPhase = 0; touchTimer = 0f;
        }

        void UpdateTouch(float dt)
        {
            if (toucher == null || toucher.w == null || touchRobot == null) return;
            var w = toucher.w;
            touchLook = touchRobot.position + Vector3.up * 1.15f;   // 가슴 터치스크린
            if (touchPhase == 0)           // 화면 앞으로
            {
                if (toucher.pi < toucher.path.Count)
                {
                    if (touchFromOwnSide)
                    {
                        // 설문: 로봇이 이 사람 쪽으로 돌아설 때까지(DocentTour.FaceSurveyPerson) 조금 떨어져서 기다렸다가 가까이 감
                        Vector3 toW = NavMath.Flat(w.transform.position - touchRobot.position);
                        bool facing = Vector3.Angle(NavMath.Flat(touchRobot.forward), toW) < 30f;
                        if (!facing && toW.magnitude < surveyWaitDistance) { w.ScriptHold(touchLook); return; }
                    }
                    Vector3 t = toucher.path[toucher.pi];
                    if (NavMath.Flat(t - w.transform.position).magnitude < (toucher.pi == toucher.path.Count - 1 ? 0.12f : 0.4f)) toucher.pi++;
                    if (toucher.pi < toucher.path.Count) { w.ScriptMoveTo(toucher.path[toucher.pi], 0.8f); return; }
                }
                touchPhase = 1; touchTimer = 0f;
            }
            else if (touchPhase == 1)      // 누르는 중 — 오른손을 화면까지 뻗어 직접 누름
            {
                Vector3 sp = ScreenPoint();
                touchLook = sp;
                w.ScriptHold(touchLook);
                Vector3 toPerson = NavMath.Flat(w.transform.position - sp);
                Body(w).ReachTo(sp, toPerson.sqrMagnitude > 1e-4f ? toPerson.normalized : -NavMath.Flat(w.transform.forward));
                touchTimer += dt;
                if (touchTimer >= touchDwell)
                {
                    TouchPressCount++; TouchesDone++;
                    touchPhase = 2;
                    Body(w).StopReach();
                    toucher.path = GridPlanner.VisitorMap.Plan(w.transform.position, touchHome);
                    if (toucher.path.Count == 0) toucher.path.Add(touchHome);
                    toucher.pi = 0;
                }
            }
            else                            // 제자리로
            {
                if (toucher.pi < toucher.path.Count)
                {
                    Vector3 t = toucher.path[toucher.pi];
                    if (NavMath.Flat(t - w.transform.position).magnitude < 0.3f) toucher.pi++;
                    if (toucher.pi < toucher.path.Count) w.ScriptMoveTo(toucher.path[toucher.pi], 0.8f);
                }
                bool far = NavMath.Flat(w.transform.position - touchRobot.position).magnitude >= w.robotSpace;
                if (far) w.allowCloseToRobot = false;
                if (toucher.pi >= toucher.path.Count && far)
                {
                    w.ScriptHold(toucher.look);
                    NextToucher();
                }
            }
        }

        /// <summary>화면 앞에 와서 누르는 중인 사람이 있는지 (설문 화면이 이 사람의 응답을 시뮬레이션)</summary>
        public bool ToucherAtScreen { get { return toucher != null && toucher.w != null && touchPhase == 1; } }
        public string ToucherName { get { return toucher != null && toucher.w != null ? toucher.w.name : ""; } }

        /// <summary>지금 누르는 사람의 차례를 끝냄 → 제자리로 돌아가고 다음 사람이 옴 (설문 한 명 완료)</summary>
        public void FinishTouch()
        {
            if (toucher != null && touchPhase == 1) touchTimer = touchDwell;
        }

        /// <summary>지금 화면 앞에 있는 사람 단계 (HUD)</summary>
        public string TouchPhaseText
        {
            get
            {
                if (toucher == null) return "";
                return touchPhase == 0 ? "화면 앞으로 가는 중" : touchPhase == 1 ? (touchDwell > 999f ? "화면 사용 중 (" + touchTimer.ToString("F0") + " s)" : "화면 누르는 중 (" + touchTimer.ToString("F0") + "/" + touchDwell.ToString("F0") + " s)") : "제자리로 돌아가는 중";
            }
        }

        void OnDrawGizmos()
        {
            if (!Application.isPlaying || trail.Count < 2) return;
            Gizmos.color = new Color(0.4f, 1f, 0.6f, 0.6f);
            for (int i = 1; i < trail.Count; i++) Gizmos.DrawLine(trail[i - 1] + Vector3.up * 0.05f, trail[i] + Vector3.up * 0.05f);
        }
    }
}
