// ARI Unity Lab - ARINavigator: 아리 이동 알고리즘 (2026-11, 도슨트 시나리오용)
//
//   이동 방식 4가지 + 사람 안전층
//   ┌ TangentBug  : 일반 이동 (도크 → 집결 지점, 배웅 후 → 도크). 관문(셔터·Storage 문)을 차례로 지나며,
//   │               관문 사이 길은 LiDAR + 깊이 카메라 스캔으로 직접 찾는다.
//   │                 · 목표 쪽이 비어 있으면 직진 (motion-to-goal)
//   │                 · 막혔으면 스캔의 불연속점(끝점 O) 중 d(x,O)+d(O,goal) 이 가장 작은 쪽으로
//   │                 · 그 값이 줄지 않으면(지역 최소) 장애물 경계를 따라감 (boundary following),
//   │                   d_reach < d_followed 가 되면 다시 목표로
//   │               벽 거리: 장애물을 wallClearance(1~1.5 m, 기본 1.2) 만큼 부풀려 보고 길을 찾는다.
//   │               문처럼 좁은 관문 구간만 narrowClearance(0.55 m) 로 낮춘다.
//   │               Information 경계는 "가상 벽" 으로 스캔에 더해져 절대 그쪽으로 가지 않는다.
//   ├ Waypoints   : 도슨트 진행 (작품 → 작품). 미리 정한 경로점을 순서대로 따라간다 (pure pursuit, 앞점 lookAhead).
//   │               예상치 못한 정적 장애물로 3 s 이상 막히면 그 구간만 Tangent Bug 로 우회.
//   ├ Align       : 작품 앞 최종 정렬 (해설 위치·방향으로 천천히 맞춤)
//   ├ Undock/Dock : 도크에서 앞으로 분리 / 후면 카메라로 도크를 보며 후진 결합
//   └ 사람 안전층 (모든 이동에 공통)
//       · 정면 ±60° 에 사람이 stopDistance(0.5 m) 이내 → 긴급 정지, resumeDistance(0.8 m) 밖으로 1 s 나가면 재개
//       · 사람이 apfRadius(1.5 m) 안으로 들어오면 APF: 진행 방향 인력 + 사람 척력 합력 방향으로 회피
//
//   L 키: 경로 선 보이기/숨기기
using System.Collections.Generic;
using UnityEngine;

namespace ARILab
{
    [RequireComponent(typeof(DiffDriveController))]
    public class ARINavigator : MonoBehaviour
    {
        public enum Mode { Idle, TangentBug, Waypoints, Align, Undock, Dock }
        public enum Phase { None, MotionToGoal, BoundaryFollow, PathFollow, Detour, Apf, Emergency, WaitGroup, Rotate, Approach, Reverse, Arrived, Failed }

        [Header("벽 거리 (LiDAR 로 잰 로봇 중심 ~ 벽, m)")]
        [Range(1f, 4f)] public float wallClearance = 3.0f;
        [Tooltip("문 통과 구간에서만 쓰는 벽 거리")]
        public float narrowClearance = 0.55f;
        public float robotRadius = 0.3f;
        [Tooltip("Tangent Bug 가 사람을 부풀려 보는 거리 m")]
        public float personClearance = 0.8f;

        [Header("속도")]
        public float transitSpeed = 0.6f;
        public float tourSpeed = 0.45f;
        public float maxTurn = 1.2f;
        public float turnGain = 2.2f;

        [Header("Tangent Bug")]
        public float sensorRange = 5f;
        [Tooltip("스캔 불연속(끝점)으로 볼 거리 차 m")]
        public float jumpThreshold = 0.8f;
        public int headingSamples = 120;
        public float tbUpdateHz = 10f;
        public float maxBoundaryTime = 45f;
        public float gateTolerance = 0.7f;

        [Header("Waypoint")]
        public float lookAhead = 1.2f;
        public float waypointTolerance = 0.5f;
        public float finalTolerance = 0.35f;

        [Header("APF (사람 회피)")]
        public float apfRadius = 1.5f;
        public float kAttract = 1f;
        public float kRepulse = 0.6f;
        [Tooltip("이 각도(진행 방향 기준 ±deg) 안의 사람만 척력")]
        public float apfFrontAngle = 100f;

        [Header("긴급 정지")]
        public float stopDistance = 0.5f;
        public float resumeDistance = 0.7f;
        public float stopHalfAngle = 60f;

        [Header("돌진 감지 (갑자기 빠르게 다가오는 사람 → 0.5 m 전에 미리 긴급 정지)")]
        [Tooltip("이 거리 안에서 다가오는 속도를 봄 m")]
        public float rushDistance = 2.2f;
        [Tooltip("로봇 자기 속도를 뺀 사람의 접근 속도가 이 값 이상이면 돌진 m/s (보통 관람객 0.6~1.4 · 돌진 2.6 → 2026-11-30 1.4 에서 2.0 으로: 걷는 사람이 걸리지 않게)")]
        public float rushSpeed = 2.0f;
        [Tooltip("돌진으로 멈춘 뒤 최소 정지 시간 s")]
        public float rushHoldTime = 1.5f;

        [Header("사람에게 둘러싸임 → 안내 방송")]
        [Tooltip("전방 5구역(각 36°) 중 이 거리 안에 사람이 있는 구역이 3개 이상이면 '둘러싸임'")]
        public float surroundRadius = 1.2f;
        [Tooltip("사람 때문에 못 가는 상태가 이 시간(s) 이상 이어지면 Surrounded")]
        public float surroundTime = 2.5f;

        [Header("센서")]
        public RangeScanSource scanSource;
        public bool showPathLine = true;

        // ------------------------------------------------------------ 상태
        public Mode CurrentMode { get; private set; }
        public Phase CurrentPhase { get; private set; }
        public bool Done { get; private set; }
        public bool Failed { get; private set; }
        public bool EmergencyActive { get; private set; }
        public float EmergencyTime { get; private set; }
        public bool ApfActive { get; private set; }
        /// <summary>사람에게 막혀 진행을 못 함 (긴급 정지 / 앞쪽이 사람으로 둘러싸임 / APF 로도 못 감) 이 surroundTime 이상</summary>
        public bool Surrounded { get; private set; }
        public float PeopleBlockedTime { get; private set; }
        public int BlockedSectors { get; private set; }
        public float NearestPersonFront { get; private set; } = float.PositiveInfinity;
        /// <summary>이번 긴급 정지가 '돌진 감지' 때문인지</summary>
        public bool RushDetected { get; private set; }
        /// <summary>앞쪽 ±90° 가장 가까운 사람이 다가오는 속도 (로봇 속도 뺀 값, m/s)</summary>
        public float PersonApproachSpeed { get; private set; }
        public string EmergencyReason { get; private set; } = "";
        float prevWide = float.PositiveInfinity, prevWideTime = -1f, prevWideAng, closeSmooth, rushHold;
        public string Label { get; private set; } = "";
        public int TargetIndex { get { return idx; } }
        public int TargetCount { get { return pts.Count; } }
        public string TargetName { get { return idx < names.Count ? names[idx] : ""; } }
        public float DistanceToTarget { get; private set; }
        /// <summary>DocentTour 가 켬: 그룹이 따라오지 못하면 제자리 대기</summary>
        public bool holdForGroup;
        /// <summary>DocentTour 가 켬: 그룹이 조금 처지면 멈추지 않고 이 비율로 천천히 (1 = 보통)</summary>
        public float speedScale = 1f;
        /// <summary>마지막으로 2 s 이상 멈췄던 이유 (HUD·로그)</summary>
        public string StopReason { get; private set; } = "";
        public static bool ShowLines = true;

        public string AlgorithmText
        {
            get
            {
                if (CurrentMode == Mode.Idle) return "-";
                string s;
                switch (CurrentMode)
                {
                    case Mode.TangentBug: s = "Tangent Bug"; break;
                    case Mode.Waypoints: s = "Waypoint 추종"; break;
                    case Mode.Align: s = "정렬"; break;
                    case Mode.Undock: s = "도크 분리"; break;
                    default: s = "도킹 (후진)"; break;
                }
                switch (CurrentPhase)
                {
                    case Phase.MotionToGoal: s += " · 목표로 이동" + (tbNote.Length > 0 ? " (" + tbNote + ")" : ""); break;
                    case Phase.BoundaryFollow: s += " · 경계 따라가기 (" + (followSide > 0 ? "오른쪽" : "왼쪽") + " 벽)"; break;
                    case Phase.Detour: s += " · 막힘 → Tangent Bug 우회"; break;
                    case Phase.Apf: s += " · APF 사람 회피"; break;
                    case Phase.Emergency: s += " · 긴급 정지 (사람 " + NearestPersonFront.ToString("F2") + " m)"; break;
                    case Phase.WaitGroup: s += " · 그룹 기다림"; break;
                    case Phase.Rotate: s += " · 방향 맞춤"; break;
                    case Phase.Reverse: s += " · 후진"; break;
                    case Phase.Arrived: s += " · 도착"; break;
                    case Phase.Failed: s += " · 실패"; break;
                }
                if (CurrentMode == Mode.TangentBug) s += "  [벽 거리 " + CurrentClearance.ToString("F2") + " m]";
                if (speedScale < 0.99f && CurrentPhase != Phase.WaitGroup) s += "  [그룹 처짐 → 감속 " + Mathf.RoundToInt(speedScale * 100f) + "%]";
                if (!string.IsNullOrEmpty(StopReason)) s += "  [정지: " + StopReason + "]";
                return s;
            }
        }

        /// <summary>지금 지키려는 벽 거리. 같은 관문을 향해 4 s 동안 다가가지 못하면 0.7 배씩 낮춰(최소 문 통과 값) 막힌 곳을 빠져나온다</summary>
        public float CurrentClearance
        {
            get
            {
                if (idx < narrow.Count && narrow[idx]) return narrowClearance;
                float c = legClear > 0f ? Mathf.Min(wallClearance, legClear) : wallClearance;   // 이 구간에서 지킬 수 있는 만큼
                return Mathf.Max(narrowClearance, c * clearScale);
            }
        }
        float clearScale = 1f, tbBest = float.PositiveInfinity, tbStall, legClear = -1f;

        /// <summary>현재 위치 → 다음 관문 직선 주변에서 지도상 확보 가능한 벽 거리 (양 끝 1.5 m 제외). 좁은 통로에서 3 m 를 고집하다 멈추지 않게</summary>
        float EstimateLegClearance(Vector3 from, Vector3 to)
        {
            var map = GridPlanner.RobotMap;
            if (map == null) return -1f;
            from = NavMath.Flat(from); to = NavMath.Flat(to);
            float len = (to - from).magnitude, m = float.PositiveInfinity;
            int n = Mathf.Max(2, Mathf.CeilToInt(len / 0.5f));
            for (int k = 0; k <= n; k++)
            {
                Vector3 p = Vector3.Lerp(from, to, k / (float)n);
                if ((p - from).magnitude < 1.5f || (p - to).magnitude < 1.5f) continue;
                m = Mathf.Min(m, map.ClearanceAt(p));
            }
            return float.IsInfinity(m) ? -1f : Mathf.Max(narrowClearance, m - 0.15f);
        }

        // ------------------------------------------------------------ 내부
        DiffDriveController drive;
        readonly List<Vector3> pts = new List<Vector3>();
        readonly List<bool> narrow = new List<bool>();
        readonly List<string> names = new List<string>();
        int idx;
        float speed;
        Quaternion finalRot;
        Vector3 alignPos; bool alignPosDone;
        Transform dockTf; float undockLeft; Vector3 undockStart;

        // 스캔 (로봇 기준, 왼쪽 + rad)
        int n;
        float[] sr, sa, lx, ly; bool[] sh, sd;
        float[] F; float[] Fang;
        float nearestStaticFront, nearestDynFront;

        // Tangent Bug
        Vector3 desiredDirWorld = Vector3.forward;
        float tbTimer, hBest, hRiseTimer, dFollowed, followTime;
        int followSide = 1;
        string tbNote = "";
        float blockedTimer, stuckTimer;
        float emergencyClearTimer;
        Vector2 apfSmooth;
        LineRenderer line;

        void Awake()
        {
            drive = GetComponent<DiffDriveController>();
        }

        RangeScanSource Scan
        {
            get
            {
                if (scanSource == null) { var rc = GetComponent<RobotController>(); if (rc != null) scanSource = rc.fusion != null ? (RangeScanSource)rc.fusion : rc.lidar; }
                return scanSource;
            }
        }

        // ============================================================ 명령
        void Reset(Mode m)
        {
            CurrentMode = m; CurrentPhase = Phase.None; Done = false; Failed = false;
            pts.Clear(); narrow.Clear(); names.Clear(); idx = 0;
            alignPosDone = false;
            hBest = float.PositiveInfinity; hRiseTimer = 0f; followTime = 0f; tbTimer = 0f; tbNote = "";
            blockedTimer = 0f; stuckTimer = 0f;
            holdForGroup = false; speedScale = 1f; apfSmooth = Vector2.zero;
            clearScale = 1f; tbBest = float.PositiveInfinity; tbStall = 0f; stallTimer = 0f; legClear = -1f; stillTimer = 0f; stallPos = NavMath.Flat(transform.position);
            desiredDirWorld = NavMath.Flat(transform.forward);
        }

        /// <summary>Tangent Bug 로 관문들을 지나 최종 목표까지</summary>
        public void StartTangentBug(List<ExhibitionLayout.Gate> gates, Vector3 final, string finalName)
        {
            Reset(Mode.TangentBug);
            speed = transitSpeed;
            lastTbPhase = Phase.MotionToGoal;
            if (gates != null) foreach (var g in gates) { pts.Add(NavMath.Flat(g.position)); narrow.Add(g.narrow); names.Add(g.name); }
            pts.Add(NavMath.Flat(final)); narrow.Add(false); names.Add(finalName);
            CurrentPhase = Phase.MotionToGoal;
            legClear = EstimateLegClearance(transform.position, pts[0]);
        }

        /// <summary>미리 정한 경로점을 따라감 (도슨트)</summary>
        public void StartWaypoints(List<Vector3> path, string label)
        {
            Reset(Mode.Waypoints);
            speed = tourSpeed;
            Label = label;
            foreach (var p in path) { pts.Add(NavMath.Flat(p)); narrow.Add(false); names.Add(label); }
            if (pts.Count == 0) { Done = true; CurrentPhase = Phase.Arrived; }
            CurrentPhase = Phase.PathFollow;
        }

        public void StartAlign(Vector3 pos, Quaternion rot)
        {
            Reset(Mode.Align);
            alignPos = NavMath.Flat(pos); finalRot = rot;
            pts.Add(alignPos); narrow.Add(true); names.Add("정렬 위치");
            CurrentPhase = Phase.Approach;
        }

        public void StartRotate(Quaternion rot)
        {
            Reset(Mode.Align);
            alignPos = NavMath.Flat(transform.position); finalRot = rot; alignPosDone = true;
            pts.Add(alignPos); narrow.Add(true); names.Add("방향");
            CurrentPhase = Phase.Rotate;
        }

        public void StartUndock(float distance)
        {
            Reset(Mode.Undock);
            undockLeft = distance; undockStart = NavMath.Flat(transform.position);
            pts.Add(undockStart + NavMath.Flat(transform.forward) * distance); narrow.Add(true); names.Add("도크 분리");
            CurrentPhase = Phase.Approach;
        }

        public void StartDock(Transform dock)
        {
            Reset(Mode.Dock);
            dockTf = dock;
            pts.Add(NavMath.Flat(dock.position)); narrow.Add(true); names.Add(dock.name);
            finalRot = dock.rotation;
            CurrentPhase = Phase.Rotate;
        }

        public void Stop()
        {
            Reset(Mode.Idle);
            Surrounded = false; PeopleBlockedTime = 0f;
            if (drive != null) drive.SetCommand(0f, 0f);
            EmergencyActive = false; ApfActive = false; RushDetected = false; EmergencyReason = ""; rushHold = 0f; closeSmooth = 0f; prevWide = float.PositiveInfinity;
        }

        // ============================================================ 매 물리 스텝
        // Web commands use the same scan, people safety layer and clearance checks.
        public void FilterAppCommand(ref float linear, ref float angular)
        {
            ReadScan();
            if (n == 0) { linear = angular = 0f; return; }
            bool reverse = linear < 0f;
            float heading = reverse ? Mathf.PI : 0f;
            float speed = Mathf.Abs(linear);
            if (PeopleLayer(Time.fixedDeltaTime, ref heading, ref speed, reverse))
            {
                linear = angular = 0f;
                return;
            }
            if (!reverse && ApfActive) angular = Mathf.Clamp(angular + turnGain * heading, -maxTurn, maxTurn);
            float clearance = FreeDist(reverse ? Mathf.PI : 0f, robotRadius + 0.1f, personClearance);
            float braking = drive.CurrentLinear * drive.CurrentLinear / (2f * Mathf.Max(0.1f, drive.linearAccel));
            if (clearance <= 0.15f + braking) speed = 0f;
            linear = reverse ? -speed : speed;
        }

        void FixedUpdate()
        {
            if (drive.AppControlActive || GetComponent<RobotController>()?.EmergencyLatched == true) return;
            if (CurrentMode == Mode.Idle || Done || Failed) { Surrounded = false; PeopleBlockedTime = 0f; UpdateLine(); return; }
            float dt = Time.fixedDeltaTime;
            ReadScan();
            float v = 0f, w = 0f;
            switch (CurrentMode)
            {
                case Mode.TangentBug: TickTangentBug(dt, out v, out w); break;
                case Mode.Waypoints: TickWaypoints(dt, out v, out w); break;
                case Mode.Align: TickAlign(dt, out v, out w); break;
                case Mode.Undock: TickUndock(dt, out v, out w); break;
                case Mode.Dock: TickDock(dt, out v, out w); break;
            }
            drive.SetCommand(v, w);
            UpdateSurround(dt, v);
            WatchStill(dt, v, w);
            UpdateLine();
        }

        float stallTimer, stillTimer; Vector3 stallPos; bool stillLogged;

        /// <summary>2 s 이상 거의 안 움직이면 이유를 기록 (HUD StopReason, 로그 1번)</summary>
        void WatchStill(float dt, float v, float w)
        {
            bool still = Mathf.Abs(drive.CurrentLinear) < 0.03f && Mathf.Abs(drive.CurrentAngular) < 0.08f;
            if (!still) { stillTimer = 0f; stillLogged = false; StopReason = ""; return; }
            stillTimer += dt;
            if (stillTimer < 2f) return;
            string why = EmergencyActive ? "사람 0.5 m 안 긴급 정지 (" + NearestPersonFront.ToString("F2") + " m)" :
                         CurrentPhase == Phase.WaitGroup ? "그룹 기다림" :
                         CurrentPhase == Phase.Apf ? "사람 회피(APF) 방향 찾는 중" :
                         blockedTimer > 0.5f ? "앞이 정적 장애물로 막힘" :
                         CurrentPhase == Phase.Rotate ? "방향 맞추는 중" : "기타 (" + CurrentPhase + ")";
            StopReason = why + " " + stillTimer.ToString("F0") + " s";
            if (!stillLogged) { stillLogged = true; Debug.Log("[ARINav] 2 s 이상 정지: " + why + " · " + CurrentMode + " → " + TargetName); }
        }

        float surroundClear;
        void UpdateSurround(float dt, float v)
        {
            int blocked = 0;
            for (int sct = -2; sct <= 2; sct++)
            {
                float c = sct * 36f * Mathf.Deg2Rad;
                for (int i = 0; i < n; i++)
                    if (sh[i] && sd[i] && sr[i] < surroundRadius && Mathf.Abs(NavMath.WrapPi(sa[i] - c)) <= 18f * Mathf.Deg2Rad) { blocked++; break; }
            }
            BlockedSectors = blocked;
            // 작품 앞 정렬(Align)은 관람객이 모여드는 곳이라 안내 방송 대상에서 뺌 (긴급 정지는 그대로)
            bool tryingToMove = CurrentMode == Mode.TangentBug || CurrentMode == Mode.Waypoints || CurrentMode == Mode.Undock;
            bool peopleBlocking = tryingToMove && !holdForGroup && (EmergencyActive || blocked >= 3 || (ApfActive && Mathf.Abs(v) < 0.05f));
            if (peopleBlocking) { PeopleBlockedTime += dt; surroundClear = 0f; }
            else { surroundClear += dt; if (surroundClear > 1.5f) PeopleBlockedTime = 0f; }
            Surrounded = PeopleBlockedTime >= surroundTime;
        }

        // ------------------------------------------------------------ 스캔 읽기 (+ 가상 벽)
        void ReadScan()
        {
            var s = Scan;
            if (s != null) s.Scan();
            if (s == null || !s.Ready) { n = 0; nearestStaticFront = nearestDynFront = float.PositiveInfinity; return; }
            n = s.Ranges.Length;
            if (sr == null || sr.Length != n) { sr = new float[n]; sa = new float[n]; lx = new float[n]; ly = new float[n]; sh = new bool[n]; sd = new bool[n]; }
            Vector3 o = NavMath.Flat(transform.position);
            nearestStaticFront = nearestDynFront = float.PositiveInfinity;
            var vw = ExhibitionLayout.VirtualWalls;
            for (int i = 0; i < n; i++)
            {
                float a = s.Angles[i], r = s.Ranges[i];
                bool hit = s.Hit[i], dyn = hit && s.Dynamic != null && s.Dynamic[i];
                // 가상 벽 (Information 경계)
                Vector3 d = s.DirFromAngle(a);
                for (int k = 0; k + 1 < vw.Length; k += 2)
                {
                    float t;
                    if (RaySegment(o, d, vw[k], vw[k + 1], out t) && t < (hit ? r : sensorRange) && t < sensorRange)
                    { r = t; hit = true; dyn = false; }
                }
                sa[i] = a; sr[i] = r; sh[i] = hit; sd[i] = dyn;
                lx[i] = r * Mathf.Cos(a); ly[i] = r * Mathf.Sin(a);
                if (hit && Mathf.Abs(a) < 100f * Mathf.Deg2Rad)
                {
                    if (dyn) nearestDynFront = Mathf.Min(nearestDynFront, r);
                    else nearestStaticFront = Mathf.Min(nearestStaticFront, r);
                }
            }
        }

        static bool RaySegment(Vector3 o, Vector3 d, Vector2 a, Vector2 b, out float t)
        {
            t = 0f;
            Vector2 p = new Vector2(o.x, o.z), r = new Vector2(d.x, d.z), s = b - a;
            float den = r.x * s.y - r.y * s.x;
            if (Mathf.Abs(den) < 1e-6f) return false;
            Vector2 q = a - p;
            t = (q.x * s.y - q.y * s.x) / den;
            float u = (q.x * r.y - q.y * r.x) / den;
            return t > 0.01f && u >= 0f && u <= 1f;
        }

        /// <summary>로봇 기준 각 th(rad) 로 이동할 때, 부풀린 장애물에 닿기 전까지 갈 수 있는 거리</summary>
        float FreeDist(float th, float rhoS, float rhoD, bool includeDynamic = true)
        {
            float cs = Mathf.Cos(th), sn = Mathf.Sin(th);
            float best = sensorRange;
            for (int i = 0; i < n; i++)
            {
                if (!sh[i]) continue;
                bool dyn = sd[i];
                if (dyn && !includeDynamic) continue;
                float rho = dyn ? rhoD : rhoS;
                float fwd = lx[i] * cs + ly[i] * sn;
                if (fwd <= 0f) continue;
                float lat = Mathf.Abs(-lx[i] * sn + ly[i] * cs);
                if (lat >= rho) continue;
                float bd = fwd - Mathf.Sqrt(rho * rho - lat * lat);
                if (bd < best) best = Mathf.Max(0f, bd);
            }
            return best;
        }

        /// <summary>지금 이미 더 가까이 있는 장애물 때문에 꼼짝 못 하지 않도록: 부풀림 = min(원하는 값, 현재 최소 거리 − 5 cm)</summary>
        float EffRho(float desired, float nearest)
        {
            return Mathf.Clamp(Mathf.Min(desired, nearest - 0.05f), robotRadius + 0.05f, Mathf.Max(desired, robotRadius + 0.05f));
        }

        float RelAngle(Vector3 world) { return NavMath.RelativeAngle(transform, world); }
        float RelAngleOfDir(Vector3 dirWorld) { return NavMath.RelativeAngle(transform, transform.position + dirWorld); }
        Vector3 WorldDirOf(float rel) { return Quaternion.AngleAxis(-rel * Mathf.Rad2Deg, Vector3.up) * NavMath.Flat(transform.forward).normalized; }

        void ComputeFArray(float rhoS, float rhoD)
        {
            int K = Mathf.Max(36, headingSamples);
            if (F == null || F.Length != K) { F = new float[K]; Fang = new float[K]; }
            for (int k = 0; k < K; k++)
            {
                Fang[k] = -Mathf.PI + (k + 0.5f) * 2f * Mathf.PI / K;
                F[k] = FreeDist(Fang[k], rhoS, rhoD);
            }
        }

        // ------------------------------------------------------------ 사람 안전층: 긴급 정지 + APF
        /// <summary>true 면 정지해야 함. heading(rad) 과 v 를 APF 로 바꿀 수 있다</summary>
        bool PeopleLayer(float dt, ref float heading, ref float v, bool reverse)
        {
            ApfActive = false;
            float center = reverse ? Mathf.PI : 0f;
            float front = float.PositiveInfinity;
            for (int i = 0; i < n; i++)
                if (sh[i] && sd[i] && Mathf.Abs(NavMath.WrapPi(sa[i] - center)) <= stopHalfAngle * Mathf.Deg2Rad) front = Mathf.Min(front, sr[i]);
            NearestPersonFront = front;
            // 돌진 감지: 앞쪽 ±90° 가장 가까운 사람까지 거리가 줄어드는 속도 (LiDAR 프레임 사이 차이)
            float wide = float.PositiveInfinity, wideAng = 0f;
            for (int i = 0; i < n; i++)
                if (sh[i] && sd[i] && Mathf.Abs(NavMath.WrapPi(sa[i] - center)) <= 90f * Mathf.Deg2Rad && sr[i] < wide) { wide = sr[i]; wideAng = sa[i] - center; }
            float now = Time.time;
            // 같은 사람일 때만 (2026-11-30): 가장 가까운 사람이 다른 사람으로 바뀌면 거리가 툭 줄어 "빠르게 다가옴"으로 잘못 읽혔음
            //   → 방향이 20° 넘게 바뀌었거나 사람이 낼 수 없는 속도(7 m/s 초과)로 줄었으면 이번 프레임은 속도 계산에서 뺌
            float gap = now - prevWideTime;
            bool sameOne = Mathf.Abs(NavMath.WrapPi(wideAng - prevWideAng)) < 20f * Mathf.Deg2Rad && Mathf.Abs(prevWide - wide) < Mathf.Min(0.6f, 7f * gap);
            if (!float.IsInfinity(wide) && !float.IsInfinity(prevWide) && gap > 1e-4f && gap < 0.25f && sameOne)
            {
                float closing = (prevWide - wide) / (now - prevWideTime);
                closeSmooth = Mathf.Lerp(closeSmooth, closing, 0.35f);
            }
            else if (float.IsInfinity(wide)) closeSmooth = 0f;
            prevWide = wide; prevWideTime = now; prevWideAng = wideAng;
            float own = drive != null ? Mathf.Abs(drive.CurrentLinear) * Mathf.Max(0f, Mathf.Cos(wideAng)) : 0f;
            PersonApproachSpeed = Mathf.Max(0f, closeSmooth - own);
            if (!EmergencyActive && wide < rushDistance && PersonApproachSpeed > rushSpeed)
            {
                EmergencyActive = true; EmergencyTime = 0f; emergencyClearTimer = 0f; RushDetected = true; rushHold = rushHoldTime;
                EmergencyReason = "돌진 감지: " + wide.ToString("F1") + " m 에서 " + PersonApproachSpeed.ToString("F1") + " m/s 로 다가옴";
                Debug.Log("[ARINav] 긴급 정지 (" + EmergencyReason + ")");
            }
            if (!EmergencyActive && front < stopDistance)
            {
                EmergencyActive = true; EmergencyTime = 0f; emergencyClearTimer = 0f; RushDetected = false;
                EmergencyReason = "사람 " + front.ToString("F2") + " m (0.5 m 안)";
                Debug.Log("[ARINav] 긴급 정지: 사람 " + front.ToString("F2") + " m");
            }
            if (EmergencyActive)
            {
                EmergencyTime += dt;
                if (rushHold > 0f) rushHold -= dt;
                emergencyClearTimer = front > resumeDistance && rushHold <= 0f && PersonApproachSpeed < rushSpeed * 0.5f ? emergencyClearTimer + dt : 0f;
                if (emergencyClearTimer >= 0.5f) { EmergencyActive = false; RushDetected = false; EmergencyReason = ""; }
                else { CurrentPhase = Phase.Emergency; return true; }
            }
            if (reverse) return false;

            // APF: 진행 방향 인력 + apfRadius 안 사람 척력
            Vector2 fAtt = new Vector2(Mathf.Cos(heading), Mathf.Sin(heading)) * kAttract;
            Vector2 fRep = Vector2.zero;
            float nearest = float.PositiveInfinity;
            for (int i = 0; i < n; i++)
            {
                if (!sh[i] || !sd[i]) continue;
                float d = sr[i];
                if (d > apfRadius || d < 0.05f) continue;
                if (Mathf.Abs(NavMath.WrapPi(sa[i] - heading)) > apfFrontAngle * Mathf.Deg2Rad) continue;
                float mag = kRepulse * (1f / d - 1f / apfRadius) / (d * d);
                fRep -= new Vector2(Mathf.Cos(sa[i]), Mathf.Sin(sa[i])) * mag;
                nearest = Mathf.Min(nearest, d);
            }
            if (fRep.sqrMagnitude < 1e-4f) { apfSmooth = Vector2.zero; return false; }
            if (Vector2.Dot(fRep.normalized, fAtt.normalized) < -0.85f)
                fRep += new Vector2(-fRep.y, fRep.x).normalized * fRep.magnitude * 0.6f;   // 정면 대치 → 옆으로 빠짐
            Vector2 f = fAtt + fRep;
            apfSmooth = apfSmooth.sqrMagnitude < 1e-6f ? f : Vector2.Lerp(apfSmooth, f, 0.3f);
            float h2 = Mathf.Atan2(apfSmooth.y, apfSmooth.x);
            // 회피 방향이 벽 쪽이면 원래 방향 유지(감속만)
            if (FreeDist(h2, robotRadius + 0.15f, 0f, false) >= 0.4f) heading = h2;
            v *= Mathf.Clamp01((nearest - stopDistance) / Mathf.Max(0.1f, apfRadius - stopDistance)) * 0.7f + 0.15f;
            ApfActive = true;
            CurrentPhase = Phase.Apf;
            return false;
        }

        void HeadingToCommand(float heading, float vmax, out float v, out float w)
        {
            w = Mathf.Clamp(turnGain * heading, -maxTurn, maxTurn);
            // 방향이 많이 틀어졌을 때(70° 이상)만 제자리 회전, 그 안에서는 천천히라도 나아가며 돈다
            v = vmax * Mathf.Clamp01((Mathf.Cos(heading) - 0.35f) / 0.65f);
            if (Mathf.Abs(heading) < 1.0f) v = Mathf.Max(v, vmax * 0.25f);
            // 몸 폭 통로 검사 (이미 더 가까이 붙어 있는 벽 때문에 멈추지 않도록 현재 거리 이하로)
            float rs = Mathf.Clamp(Mathf.Min(robotRadius + 0.1f, nearestStaticFront - 0.03f), 0.15f, robotRadius + 0.1f);
            float rd = Mathf.Clamp(Mathf.Min(robotRadius + 0.25f, nearestDynFront - 0.03f), 0.15f, robotRadius + 0.25f);
            float ahead = FreeDist(heading, rs, rd);
            v *= ahead < 0.15f ? 0f : Mathf.Clamp(ahead / 1.0f, 0.3f, 1f);
        }

        // ------------------------------------------------------------ Tangent Bug
        void TickTangentBug(float dt, out float v, out float w)
        {
            v = w = 0f;
            Vector3 pos = NavMath.Flat(transform.position);
            Vector3 g = pts[idx];
            DistanceToTarget = (g - pos).magnitude;
            bool last = idx == pts.Count - 1;
            if (DistanceToTarget < (last ? finalTolerance : gateTolerance))
            {
                if (last) { Done = true; CurrentPhase = Phase.Arrived; return; }
                idx++; hBest = float.PositiveInfinity; hRiseTimer = 0f; followTime = 0f;
                lastTbPhase = Phase.MotionToGoal; tbTimer = 0f;
                clearScale = 1f; tbBest = float.PositiveInfinity; tbStall = 0f;
                g = pts[idx];
                legClear = EstimateLegClearance(pos, g);
            }

            tbTimer -= dt;
            if (tbTimer <= 0f) { tbTimer = 1f / Mathf.Max(1f, tbUpdateHz); TangentBugDecide(g, 1f / Mathf.Max(1f, tbUpdateHz)); }
            if (Failed) return;

            // 4 s 동안 관문에 0.3 m 도 못 다가가면(벽 거리 기준이 너무 커서 길이 안 보임) 기준을 0.7 배로
            if (DistanceToTarget < tbBest - 0.3f) { tbBest = DistanceToTarget; tbStall = 0f; }
            else if (!EmergencyActive) tbStall += dt;
            if (tbStall > 4f && clearScale > 0.25f)
            {
                clearScale *= 0.7f; tbStall = 0f; hBest = float.PositiveInfinity; lastTbPhase = Phase.MotionToGoal;
                Debug.Log("[ARINav] Tangent Bug: 진행이 막혀 벽 거리 기준을 " + CurrentClearance.ToString("F2") + " m 로 낮춤 (" + TargetName + ")");
            }

            float heading = RelAngleOfDir(desiredDirWorld);
            float vmax = speed * speedScale * (last && DistanceToTarget < 1.2f ? 0.5f : 1f);
            CurrentPhase = lastTbPhase;
            if (PeopleLayer(dt, ref heading, ref vmax, false)) return;
            HeadingToCommand(heading, vmax, out v, out w);
        }
        Phase lastTbPhase = Phase.MotionToGoal;

        void TangentBugDecide(Vector3 g, float interval)
        {
            float c = CurrentClearance;
            float rhoS = EffRho(c, nearestStaticFront);
            float rhoD = EffRho(personClearance, nearestDynFront);
            ComputeFArray(rhoS, rhoD);
            float thg = RelAngle(g);
            float dg = (g - NavMath.Flat(transform.position)).magnitude;
            bool vis = GoalVisible(thg, dg, rhoS, rhoD);

            if (lastTbPhase == Phase.BoundaryFollow)
            {
                followTime += interval;
                dFollowed = Mathf.Min(dFollowed, dg);
                float dReach = DReach(g);
                if (vis || dReach < dFollowed - 0.3f)
                {
                    lastTbPhase = Phase.MotionToGoal; hBest = float.PositiveInfinity; hRiseTimer = 0f;
                }
                else
                {
                    if (followTime > maxBoundaryTime) { Failed = true; CurrentPhase = Phase.Failed; Debug.LogWarning("[ARINav] Tangent Bug: 경계 따라가기 시간 초과 → 실패"); return; }
                    desiredDirWorld = WorldDirOf(BoundaryHeading(c));   // 벽 거리 목표는 설정값(1~1.5 m) 그대로 — 줄어든 값을 쓰면 벽 쪽으로 점점 붙음
                    tbNote = "";
                    return;
                }
            }
            lastTbPhase = Phase.MotionToGoal;
            if (vis)
            {
                desiredDirWorld = WorldDirOf(thg);
                tbNote = "목표가 보임 → 직진";
                hBest = Mathf.Min(hBest, dg); hRiseTimer = 0f;
                return;
            }
            float th, h;
            if (!BestEndpoint(g, out th, out h)) { EnterBoundary(thg >= 0f ? -1 : 1, dg); return; }
            if (h < hBest - 0.05f) { hBest = h; hRiseTimer = 0f; } else hRiseTimer += interval;
            if (hRiseTimer > 1.5f) { EnterBoundary(NavMath.WrapPi(th - thg) > 0f ? 1 : -1, dg); return; }
            desiredDirWorld = WorldDirOf(th);
            tbNote = "끝점 O 쪽으로 (h " + h.ToString("F1") + " m)";
        }

        void EnterBoundary(int side, float dg)
        {
            lastTbPhase = Phase.BoundaryFollow;
            followSide = side;   // +1: 장애물을 오른쪽에 두고 감
            dFollowed = dg; followTime = 0f;
            Debug.Log("[ARINav] Tangent Bug: 지역 최소 → 경계 따라가기 (" + (side > 0 ? "오른쪽" : "왼쪽") + ")");
        }

        bool GoalVisible(float thg, float dg, float rhoS, float rhoD)
        {
            float f = FreeDist(thg, rhoS, rhoD);
            if (f >= Mathf.Min(dg, sensorRange - 0.3f) - 0.05f) return true;
            // 목표가 벽 가까이에 있을 때: 실제로 막는 것이 없으면(몸 폭 통로) 보이는 것으로
            if (dg < 2.0f) return FreeDist(thg, robotRadius + 0.1f, robotRadius + 0.3f) >= dg - 0.05f;
            return false;
        }

        bool BestEndpoint(Vector3 g, out float bestTh, out float bestH)
        {
            bestTh = 0f; bestH = float.PositiveInfinity;
            int K = F.Length;
            Vector3 pos = NavMath.Flat(transform.position);
            for (int k = 0; k < K; k++)
            {
                int kn = (k + 1) % K;
                if (Mathf.Abs(F[k] - F[kn]) < jumpThreshold) continue;
                int j = F[k] > F[kn] ? k : kn;
                if (F[j] < 0.5f) continue;
                float reach = Mathf.Min(F[j], sensorRange);
                Vector3 O = pos + WorldDirOf(Fang[j]) * reach;
                float h = reach + (O - g).magnitude;
                if (h < bestH) { bestH = h; bestTh = Fang[j]; }
            }
            return bestH < float.PositiveInfinity;
        }

        float DReach(Vector3 g)
        {
            Vector3 pos = NavMath.Flat(transform.position);
            float best = float.PositiveInfinity;
            for (int k = 0; k < F.Length; k++)
            {
                Vector3 p = pos + WorldDirOf(Fang[k]) * F[k];
                best = Mathf.Min(best, (p - g).magnitude);
            }
            return best;
        }

        /// <summary>가장 가까운 정적 장애물을 followSide 쪽에 두고, 벽 거리 cT 를 지키며 접선 방향으로</summary>
        float BoundaryHeading(float cT)
        {
            float dn = float.PositiveInfinity, an = 0f;
            for (int i = 0; i < n; i++) if (sh[i] && !sd[i] && sr[i] < dn) { dn = sr[i]; an = sa[i]; }
            float s = followSide;
            if (dn > 3.5f) return -s * 50f * Mathf.Deg2Rad;     // 벽을 놓쳤으면 그쪽으로 돌아 다시 찾기
            float e = Mathf.Clamp((dn - cT) * 60f, -40f, 40f) * Mathf.Deg2Rad;
            float th = NavMath.WrapPi(an + s * (Mathf.PI * 0.5f - e));
            for (int tries = 0; tries < 5 && FreeDist(th, robotRadius + 0.15f, robotRadius + 0.3f) < 0.4f; tries++)
                th = NavMath.WrapPi(th + s * 30f * Mathf.Deg2Rad);   // 모서리: 장애물 반대쪽으로 더 꺾음
            return th;
        }

        // ------------------------------------------------------------ Waypoint 추종 (도슨트)
        void TickWaypoints(float dt, out float v, out float w)
        {
            v = w = 0f;
            Vector3 pos = NavMath.Flat(transform.position);
            Vector3 goal = pts[pts.Count - 1];
            DistanceToTarget = (goal - pos).magnitude;
            if (DistanceToTarget < finalTolerance) { Done = true; CurrentPhase = Phase.Arrived; return; }

            while (idx < pts.Count - 1 && (pts[idx] - pos).magnitude < waypointTolerance) idx++;
            while (idx < pts.Count - 1)
            {
                Vector3 a = pts[idx], b = pts[idx + 1];
                if (Vector3.Dot(b - a, a - pos) < 0f && (a - pos).magnitude < lookAhead) idx++; else break;
            }
            Vector3 carrot = pts[idx];
            if (idx < pts.Count - 1 && (carrot - pos).magnitude < lookAhead)
            {
                Vector3 a = carrot, b = pts[idx + 1];
                float need = lookAhead - (carrot - pos).magnitude;
                carrot = a + (b - a).normalized * Mathf.Min(need, (b - a).magnitude);
            }
            float heading = RelAngle(carrot);
            float vmax = speed * speedScale * (DistanceToTarget < 1.0f ? 0.6f : 1f);
            CurrentPhase = Phase.PathFollow;

            // 정지 감시: 4 s 동안 0.25 m 도 못 움직였으면(사람 때문 긴급 정지·그룹 대기 제외) 바로 우회 모드로
            if ((pos - stallPos).magnitude > 0.25f) { stallPos = pos; stallTimer = 0f; }
            else if (!EmergencyActive && !holdForGroup) stallTimer += dt;
            if (stallTimer > 4f && blockedTimer < 1.5f) { blockedTimer = 1.6f; stallTimer = 0f; Debug.Log("[ARINav] Waypoint: 4 s 동안 못 움직여 Tangent Bug 우회로 전환"); }

            // 경로 위에 예상 못 한 정적 장애물 → 1.5 s 천천히 가다가 Tangent Bug 로 우회
            float staticAhead = FreeDist(heading, robotRadius + 0.2f, 0f, false);
            if (staticAhead < Mathf.Min(0.5f, (carrot - pos).magnitude)) blockedTimer += dt; else blockedTimer = Mathf.Max(0f, blockedTimer - dt);
            if (blockedTimer > 1.5f)
            {
                tbTimer -= dt;
                if (tbTimer <= 0f)
                {
                    tbTimer = 0.1f;
                    float rhoS = EffRho(narrowClearance, nearestStaticFront), rhoD = EffRho(personClearance, nearestDynFront);
                    ComputeFArray(rhoS, rhoD);
                    float th, h;
                    float thg = RelAngle(pts[idx]);
                    if (GoalVisible(thg, (pts[idx] - pos).magnitude, rhoS, rhoD)) { blockedTimer = 0f; desiredDirWorld = WorldDirOf(thg); }
                    else if (BestEndpoint(pts[idx], out th, out h)) desiredDirWorld = WorldDirOf(th);
                }
                heading = RelAngleOfDir(desiredDirWorld);
                CurrentPhase = Phase.Detour;
            }

            if (holdForGroup && !EmergencyActive)
            {
                CurrentPhase = Phase.WaitGroup;
                w = Mathf.Abs(heading) > 0.3f ? Mathf.Clamp(turnGain * heading, -maxTurn, maxTurn) * 0.5f : 0f;
                return;
            }
            if (PeopleLayer(dt, ref heading, ref vmax, false)) return;
            if (blockedTimer > 0.5f && CurrentPhase != Phase.Detour && CurrentPhase != Phase.Apf) vmax *= 0.3f;
            HeadingToCommand(heading, vmax, out v, out w);
        }

        // ------------------------------------------------------------ 정렬 (작품 앞 해설 위치)
        void TickAlign(float dt, out float v, out float w)
        {
            v = w = 0f;
            Vector3 pos = NavMath.Flat(transform.position);
            DistanceToTarget = (alignPos - pos).magnitude;
            if (!alignPosDone)
            {
                stuckTimer += dt;
                float heading = RelAngle(alignPos);
                float frontStatic = FreeDist(0f, robotRadius + 0.05f, 0f, false);
                if (DistanceToTarget < 0.07f || stuckTimer > 8f || (frontStatic < 0.05f && Mathf.Abs(heading) < 0.3f)) { alignPosDone = true; CurrentPhase = Phase.Rotate; }
                else
                {
                    CurrentPhase = Phase.Approach;
                    float vmax = Mathf.Min(0.22f, DistanceToTarget * 0.9f + 0.03f);
                    if (PeopleLayer(dt, ref heading, ref vmax, false)) return;
                    w = Mathf.Clamp(turnGain * heading, -maxTurn * 0.7f, maxTurn * 0.7f);
                    v = Mathf.Abs(heading) > 0.45f ? 0f : vmax * Mathf.Cos(heading);
                    if (DistanceToTarget < 0.25f && Mathf.Abs(heading) > 1.2f) { alignPosDone = true; }   // 바로 옆이면 그 자리에서 방향만
                    return;
                }
            }
            float yawErr = NavMath.WrapPi(-Mathf.DeltaAngle(transform.eulerAngles.y, finalRot.eulerAngles.y) * Mathf.Deg2Rad);
            if (Mathf.Abs(yawErr) < 3f * Mathf.Deg2Rad) { Done = true; CurrentPhase = Phase.Arrived; return; }
            CurrentPhase = Phase.Rotate;
            w = Mathf.Clamp(turnGain * yawErr, -maxTurn * 0.8f, maxTurn * 0.8f);
            if (Mathf.Abs(w) < 0.12f) w = Mathf.Sign(w) * 0.12f;
        }

        // ------------------------------------------------------------ 도크 분리 (앞으로)
        void TickUndock(float dt, out float v, out float w)
        {
            v = w = 0f;
            float moved = (NavMath.Flat(transform.position) - undockStart).magnitude;
            DistanceToTarget = Mathf.Max(0f, undockLeft - moved);
            if (moved >= undockLeft) { Done = true; CurrentPhase = Phase.Arrived; return; }
            float heading = 0f, vmax = 0.2f;
            if (PeopleLayer(dt, ref heading, ref vmax, false)) return;
            if (FreeDist(0f, robotRadius + 0.05f, robotRadius + 0.2f) < 0.15f) return;
            CurrentPhase = Phase.Approach;
            v = vmax;
        }

        // ------------------------------------------------------------ 도킹 (방향 맞춘 뒤 후진 결합)
        void TickDock(float dt, out float v, out float w)
        {
            v = w = 0f;
            if (dockTf == null) { Failed = true; return; }
            Vector3 pos = NavMath.Flat(transform.position);
            Vector3 dpos = NavMath.Flat(dockTf.position);
            Vector3 dfwd = NavMath.Flat(dockTf.forward).normalized;
            DistanceToTarget = (dpos - pos).magnitude;
            float yawErr = NavMath.WrapPi(-Mathf.DeltaAngle(transform.eulerAngles.y, dockTf.eulerAngles.y) * Mathf.Deg2Rad);
            if (CurrentPhase == Phase.Rotate)
            {
                if (Mathf.Abs(yawErr) < 3f * Mathf.Deg2Rad) CurrentPhase = Phase.Reverse;
                else { w = Mathf.Clamp(turnGain * yawErr, -maxTurn * 0.8f, maxTurn * 0.8f); if (Mathf.Abs(w) < 0.12f) w = Mathf.Sign(w) * 0.12f; return; }
            }
            float along = Vector3.Dot(pos - dpos, dfwd);     // 도크 앞쪽(+) 으로 얼마나 떨어져 있나
            if (along <= 0.02f || DistanceToTarget < 0.03f)
            {
                // 도킹 핀 결합 (마지막 몇 cm 는 기구적으로 맞춰짐)
                var rc = GetComponent<RobotController>();
                if (rc != null) rc.TeleportTo(dockTf.position, dockTf.rotation);
                Done = true; CurrentPhase = Phase.Arrived; return;
            }
            float h = 0f, vmax = 0.15f;
            if (PeopleLayer(dt, ref h, ref vmax, true)) return;
            CurrentPhase = Phase.Reverse;
            // 뒤쪽이 도크를 향하도록: 도크 방향의 '뒤 기준' 방위각
            float beta = NavMath.WrapPi(RelAngle(dpos) - Mathf.PI);
            float lateral = Vector3.Dot(pos - dpos, Vector3.Cross(Vector3.up, dfwd));
            w = along > 0.4f ? Mathf.Clamp(2.0f * beta, -0.6f, 0.6f) : Mathf.Clamp(2.5f * yawErr - 1.5f * lateral, -0.5f, 0.5f);
            v = -Mathf.Min(vmax, along * 0.6f + 0.04f);
        }

        // ------------------------------------------------------------ 경로 선 (Game 화면)
        void UpdateLine()
        {
            bool show = showPathLine && ShowLines && CurrentMode != Mode.Idle && !Done && pts.Count > 0;
            if (!show) { if (line != null) line.enabled = false; return; }
            if (line == null)
            {
                var go = new GameObject("NavPathLine");
                go.transform.SetParent(transform, false);
                line = go.AddComponent<LineRenderer>();
                line.useWorldSpace = true; line.widthMultiplier = 0.07f; line.numCapVertices = 2;
                line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; line.receiveShadows = false;
                line.sharedMaterial = ARIMaterials.Unlit(Color.white);
            }
            line.enabled = true;
            Color c = CurrentMode == Mode.TangentBug ? new Color(1f, 0.3f, 0.9f) : CurrentMode == Mode.Waypoints ? new Color(0.2f, 0.9f, 1f) : new Color(1f, 0.85f, 0.2f);
            if (EmergencyActive) c = Color.red; else if (ApfActive) c = new Color(1f, 0.55f, 0.1f);
            line.startColor = c; line.endColor = c;
            if (line.sharedMaterial != null) ARIMaterials.SetColor(line.sharedMaterial, c);
            int start = Mathf.Clamp(idx, 0, pts.Count - 1);
            int count = pts.Count - start + 1;
            line.positionCount = count;
            line.SetPosition(0, NavMath.Flat(transform.position) + Vector3.up * 0.04f);
            for (int i = start; i < pts.Count; i++) line.SetPosition(i - start + 1, pts[i] + Vector3.up * 0.04f);
        }

        void OnDisable() { if (line != null) line.enabled = false; }

        void OnDrawGizmos()
        {
            if (!Application.isPlaying || CurrentMode == Mode.Idle) return;
            Gizmos.color = new Color(1f, 0.3f, 0.9f);
            Gizmos.DrawLine(transform.position + Vector3.up * 0.5f, transform.position + Vector3.up * 0.5f + desiredDirWorld * 1.2f);
            if (F != null && CurrentMode == Mode.TangentBug)
            {
                Gizmos.color = new Color(0.2f, 1f, 0.4f, 0.4f);
                Vector3 o = transform.position + Vector3.up * 0.1f;
                for (int k = 0; k < F.Length; k += 2) Gizmos.DrawLine(o, o + WorldDirOf(Fang[k]) * F[k]);
            }
        }
    }
}
