// ARI Unity Lab - RouteNavigator: "전역 경로 고정 + 로컬 APF 회피" 2층 내비게이션
//   1) 전역: 목표가 정해지면 GridPlanner(정적 지도 A*)로 경로를 한 번 계산해 고정한다. 관람객은 지도에 없다.
//   2) 로컬: 매 물리 스텝마다 인공 퍼텐셜 필드(APF)
//        인력  F_att = k_att * (경로 위 앞점(carrot) 방향)        ← 항상 경로로 끌어당김
//        척력  F_rep = Σ k_rep * (1/d − 1/d0) / d² * (장애물 반대 방향)   ← d0 안의 **동적 장애물(관람객)** 점만
//      벽·가벽은 전역 경로가 이미 피해 놓았으므로 척력을 주지 않는다 (주면 문·통로에서 양쪽 벽이 밀어 흔들림).
//      벽은 안전용 긴급 정지(stopDistance)에만 쓴다.
//      합력 방향으로 (v, w) 를 만든다. 장애물이 없으면 척력이 0 이라 경로를 그대로 따라간다.
//   3) 긴급 상황 (APF 로 해결 못 하는 경우) — 시나리오 문서 S10 정의
//        CloseApproach : 정면 ±40° 안 stopDistance(0.5 m) 이내 → 즉시 정지, 비켜 갈 시도 안 함
//        Surrounded    : 전방 180° 어느 방향도 surroundDistance(1.2 m) 이상 열리지 않은 채 surroundTime 지속 → 정지·대기
//        LocalMinimum  : stuckTime 동안 목표에 stuckProgress 이상 가까워지지 않음 → 정지 → 0.5 m 후진 → 재시도, 2회 실패면 Unreachable
//      긴급이 풀리면(경로가 열리면) 자동으로 경로 추종으로 돌아간다.
//   공개 API 는 이전 TangentBugNavigator 와 같다: SetGoal, State, DistanceToGoal, goalTolerance, faceWhenArrived, scanSource
using System.Collections.Generic;
using UnityEngine;

namespace ARILab
{
    [RequireComponent(typeof(DiffDriveController))]
    public class RouteNavigator : MonoBehaviour
    {
        public enum NavState { Idle, Following, Avoiding, AtGoal, Emergency, Unreachable }
        public enum EmergencyKind { None, CloseApproach, Surrounded, LocalMinimum }

        [Header("목표")]
        public Transform goal;
        public float goalTolerance = 0.4f;
        public float goalToleranceExit = 1.0f;
        [Tooltip("도착 후 이 대상을 바라봄 (선택)")]
        public Transform faceWhenArrived;

        [Header("속도")]
        public float maxLinearSpeed = 0.8f;
        public float maxAngularSpeed = 1.2f;
        [Tooltip("heading 오차 → 각속도 게인")]
        public float turnGain = 2.0f;
        [Tooltip("합력 방향 저역 필터 (0~1, 작을수록 부드럽고 느림). 사람이 스칠 때 방향이 튀어 제자리 회전하는 것을 막음")]
        public float forceSmoothing = 0.25f;
        [Tooltip("heading 오차가 이 각도(deg)보다 크면 멈춰서 먼저 돈다")]
        public float stopAndTurnAngle = 90f;
        [Tooltip("새 경로를 받았을 때: 첫 구간 방향과 이 각도(deg) 이상 어긋나 있으면 제자리에서 먼저 정렬한 뒤 출발 (도크에서 나올 때 호를 그리며 헤매지 않게)")]
        public float alignBeforeStartAngle = 35f;
        public float alignDoneAngle = 10f;

        [Header("전역 경로")]
        [Tooltip("경로 위 앞점(carrot)까지의 거리 m")]
        public float lookAhead = 1.5f;
        [Tooltip("경로점 통과 판정 거리 m")]
        public float waypointTolerance = 0.6f;
        public bool drawPath = true;

        [Header("APF (로컬 회피)")]
        public float kAttract = 1.0f;
        public float kRepulse = 0.5f;
        [Tooltip("척력이 작용하는 거리 d0 (m). 관람객은 LiDAR 가 0.5 m 가깝게 보고하므로 실제로는 그만큼 더 멀리서 반응")]
        public float influenceDistance = 1.5f;
        [Tooltip("척력이 이 값보다 크면 Avoiding 상태로 표시 (HUD 용)")]
        public float avoidingThreshold = 0.3f;
        [Tooltip("정면 장애물이 이 거리(m)부터 감속 시작")]
        public float slowDistance = 1.3f;

        [Header("긴급 상황 판정")]
        public float stopDistance = 0.5f;
        [Tooltip("정면 장애물이 이 거리 이상 멀어져야 긴급 해제")]
        public float resumeDistance = 0.9f;
        public float surroundDistance = 1.2f;
        public float surroundTime = 3f;
        public float stuckTime = 5f;
        public float stuckProgress = 0.3f;
        public float backupDistance = 0.5f;
        public int maxRetries = 2;

        [Header("센서")]
        [Tooltip("로컬 회피에 쓸 스캔 (ScanFusion). 비우면 같은 오브젝트의 RangeScanSource")]
        public RangeScanSource scanSource;

        public NavState State { get; private set; }
        public EmergencyKind Emergency { get; private set; }
        public float DistanceToGoal { get; private set; }
        public float RepulseMagnitude { get; private set; }
        public float FrontClearance { get; private set; }
        public int Retries { get; private set; }
        public List<Vector3> Path { get { return path; } }
        public int PathIndex { get { return pathIndex; } }
        public Vector3 Carrot { get; private set; }

        DiffDriveController drive;
        RangeScanSource sensor;
        List<Vector3> path = new List<Vector3>();
        int pathIndex;
        Vector3 goalPoint, plannedGoal;
        bool useGoalPoint, hasPlan;
        float bestDist, stuckTimer, surroundTimer, clearTimer, backupLeft;
        bool backingUp;
        Vector3 smoothedForce;
        bool aligning;

        void Awake()
        {
            drive = GetComponent<DiffDriveController>();
            if (scanSource == null) scanSource = GetComponent<RangeScanSource>();
        }

        void OnEnable()
        {
            State = NavState.Idle;
            Emergency = EmergencyKind.None;
            hasPlan = false;
            Retries = 0;
            ResetStuck();
        }

        public void SetGoal(Transform t) { goal = t; useGoalPoint = false; hasPlan = false; Retries = 0; }
        public void SetGoal(Vector3 p) { goalPoint = p; useGoalPoint = true; hasPlan = false; Retries = 0; }
        public bool HasGoal { get { return useGoalPoint || goal != null; } }
        public Vector3 CurrentGoal { get { return useGoalPoint ? goalPoint : (goal != null ? goal.position : transform.position); } }

        void ResetStuck() { bestDist = float.PositiveInfinity; stuckTimer = 0f; }

        void Replan()
        {
            smoothedForce = Vector3.zero;
            plannedGoal = CurrentGoal;
            path.Clear();
            var gp = GridPlanner.Instance;
            if (gp != null) path = gp.Plan(transform.position, plannedGoal);
            if (path.Count == 0) path.Add(new Vector3(plannedGoal.x, 0f, plannedGoal.z));   // 플래너 없음/실패: 직선
            pathIndex = 0;
            hasPlan = true;
            ResetStuck();
            // 첫 구간 방향으로 먼저 정렬
            Vector3 first = NavMath.Flat(path[0]) - NavMath.Flat(transform.position);
            aligning = first.sqrMagnitude > 0.01f && Mathf.Abs(NavMath.RelativeAngle(transform, transform.position + first)) > alignBeforeStartAngle * Mathf.Deg2Rad;
        }

        void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;
            if (!HasGoal) { State = NavState.Idle; drive.SetCommand(0f, 0f); return; }
            sensor = scanSource != null ? scanSource : GetComponent<RangeScanSource>();
            if (sensor != null) sensor.Scan();

            Vector3 pos = NavMath.Flat(transform.position);
            Vector3 g = NavMath.Flat(CurrentGoal);
            DistanceToGoal = (g - pos).magnitude;
            if (!hasPlan || (g - NavMath.Flat(plannedGoal)).magnitude > 0.5f) Replan();

            // ---- 도착
            if (DistanceToGoal < goalTolerance || (State == NavState.AtGoal && DistanceToGoal < goalToleranceExit))
            {
                State = NavState.AtGoal; Emergency = EmergencyKind.None;
                float turn = 0f;
                if (faceWhenArrived != null)
                {
                    float fa = NavMath.RelativeAngle(transform, faceWhenArrived.position);
                    if (Mathf.Abs(fa) > 0.08f) turn = Mathf.Clamp(fa * 2f, -maxAngularSpeed, maxAngularSpeed);
                }
                drive.SetCommand(0f, turn);
                return;
            }
            if (State == NavState.Unreachable) { drive.SetCommand(0f, 0f); return; }

            // ---- 센서 요약
            float front = sensor != null && sensor.Ready ? sensor.MinRangeInSector(0f, 40f * Mathf.Deg2Rad) : float.PositiveInfinity;
            FrontClearance = front;
            bool surrounded = false;
            if (sensor != null && sensor.Ready)
            {
                surrounded = true;
                for (int s = -2; s <= 2; s++)   // 전방 180° 를 36° 섹터 5개로
                    if (sensor.MinRangeInSector(s * 36f * Mathf.Deg2Rad, 18f * Mathf.Deg2Rad) >= surroundDistance) { surrounded = false; break; }
            }
            surroundTimer = surrounded ? surroundTimer + dt : 0f;

            // ---- 긴급 상황
            if (State == NavState.Emergency)
            {
                bool clear = front > resumeDistance && !surrounded;
                clearTimer = clear ? clearTimer + dt : 0f;
                if (Emergency == EmergencyKind.LocalMinimum && backingUp)
                {
                    // 후진으로 빠져나오기
                    float rear = sensor != null && sensor.Ready ? sensor.MinRangeInSector(Mathf.PI, 40f * Mathf.Deg2Rad) : float.PositiveInfinity;
                    if (backupLeft > 0f && rear > 0.7f) { drive.SetCommand(-0.2f, 0f); backupLeft -= 0.2f * dt; return; }
                    backingUp = false;
                    clearTimer = 1f;
                }
                if (clearTimer >= 1.0f)
                {
                    Emergency = EmergencyKind.None;
                    State = NavState.Following;
                    Replan();
                }
                else { drive.SetCommand(0f, 0f); return; }
            }
            if (front < stopDistance) { Enter(EmergencyKind.CloseApproach); return; }
            if (surroundTimer > surroundTime) { Enter(EmergencyKind.Surrounded); return; }
            if (DistanceToGoal < bestDist - stuckProgress) { bestDist = DistanceToGoal; stuckTimer = 0f; }
            else stuckTimer += dt;
            if (stuckTimer > stuckTime)
            {
                Retries++;
                if (Retries > maxRetries) { State = NavState.Unreachable; drive.SetCommand(0f, 0f); Debug.LogWarning("[RouteNav] 지역 최소 " + Retries + "회, 도달 불가"); return; }
                backingUp = true; backupLeft = backupDistance;
                Enter(EmergencyKind.LocalMinimum);
                return;
            }

            // ---- 출발 전 정렬 (제자리 회전만)
            if (aligning)
            {
                Vector3 first = NavMath.Flat(path[pathIndex]) - pos;
                float ea = NavMath.RelativeAngle(transform, transform.position + first);
                if (Mathf.Abs(ea) <= alignDoneAngle * Mathf.Deg2Rad || first.magnitude < 0.3f) aligning = false;
                else { drive.SetCommand(0f, Mathf.Clamp(turnGain * ea, -maxAngularSpeed, maxAngularSpeed)); stuckTimer = 0f; return; }
            }

            // ---- 전역 경로 위 앞점(carrot)
            while (pathIndex < path.Count - 1 && (NavMath.Flat(path[pathIndex]) - pos).magnitude < waypointTolerance) pathIndex++;
            // 이미 지나친 경로점(다음 점 방향 기준으로 뒤에 있는 점)은 건너뜀
            while (pathIndex < path.Count - 1)
            {
                Vector3 a = NavMath.Flat(path[pathIndex]), b = NavMath.Flat(path[pathIndex + 1]);
                if (Vector3.Dot(b - a, a - pos) < 0f && (a - pos).magnitude < lookAhead) pathIndex++; else break;
            }
            Vector3 carrot = NavMath.Flat(path[pathIndex]);
            // 앞점이 너무 가까우면 다음 구간 위로 lookAhead 만큼 앞을 본다
            if (pathIndex < path.Count - 1 && (carrot - pos).magnitude < lookAhead)
            {
                Vector3 a = carrot, b = NavMath.Flat(path[pathIndex + 1]);
                Vector3 seg = b - a;
                float need = lookAhead - (carrot - pos).magnitude;
                carrot = a + seg.normalized * Mathf.Min(need, seg.magnitude);
            }
            Carrot = carrot;

            // ---- APF
            Vector3 toCarrot = carrot - pos;
            Vector3 fAtt = toCarrot.sqrMagnitude > 1e-6f ? toCarrot.normalized * kAttract : Vector3.zero;
            Vector3 fRep = Vector3.zero;
            if (sensor != null && sensor.Ready)
            {
                Vector3 origin = NavMath.Flat(sensor.ReferenceOrigin);
                for (int i = 0; i < sensor.Ranges.Length; i++)
                {
                    if (!sensor.Hit[i] || sensor.Dynamic == null || !sensor.Dynamic[i]) continue;   // 관람객만
                    float d = sensor.Ranges[i];
                    if (d > influenceDistance || d < 0.05f) continue;
                    Vector3 away = origin - NavMath.Flat(sensor.Points[i]);
                    if (away.sqrMagnitude < 1e-6f) continue;
                    float mag = kRepulse * (1f / d - 1f / influenceDistance) / (d * d);
                    fRep += away.normalized * mag;
                }
                // 척력이 인력과 정반대면 옆으로 빠지도록 접선 성분 추가 (정면 대치 교착 방지)
                if (fRep.sqrMagnitude > 1e-6f && fAtt.sqrMagnitude > 1e-6f && Vector3.Dot(fRep.normalized, fAtt.normalized) < -0.9f)
                    fRep += Vector3.Cross(Vector3.up, fRep).normalized * fRep.magnitude * 0.6f;
            }
            RepulseMagnitude = fRep.magnitude;
            Vector3 f = fAtt + fRep;
            if (f.sqrMagnitude < 1e-6f) f = fAtt;
            State = RepulseMagnitude > avoidingThreshold ? NavState.Avoiding : NavState.Following;
            // 방향 저역 필터: 척력이 순간적으로 튀어도 heading 이 흔들리지 않게
            if (smoothedForce.sqrMagnitude < 1e-6f) smoothedForce = f;
            smoothedForce = Vector3.Lerp(smoothedForce, f, Mathf.Clamp01(forceSmoothing));
            f = smoothedForce.sqrMagnitude > 1e-6f ? smoothedForce : f;

            // ---- 힘 → (v, w)
            float e = NavMath.RelativeAngle(transform, transform.position + f);
            float w = Mathf.Clamp(turnGain * e, -maxAngularSpeed, maxAngularSpeed);
            float v = maxLinearSpeed * Mathf.Clamp01(Mathf.Cos(e) * 1.2f);     // 20° 안이면 최대 속도
            if (Mathf.Abs(e) > stopAndTurnAngle * Mathf.Deg2Rad) v = 0f;       // 거의 뒤를 봐야 할 때만 제자리 회전
            // 감속: 정면의 관람객(동적)에는 slowDistance 부터, 벽(정적)에는 stopDistance 바로 앞에서만
            float frontDyn = sensor != null && sensor.Ready ? sensor.MinDynamicRangeInSector(0f, 40f * Mathf.Deg2Rad) : float.PositiveInfinity;
            float near = Mathf.Clamp01((frontDyn - stopDistance) / Mathf.Max(0.1f, slowDistance - stopDistance));
            float nearWall = Mathf.Clamp01((front - stopDistance) / 0.3f);
            v *= Mathf.Min(near, nearWall);
            if (DistanceToGoal < 1.0f) v = Mathf.Min(v, 0.35f);              // 목표 근처 감속
            drive.SetCommand(v, w);
        }

        void Enter(EmergencyKind k)
        {
            if (State != NavState.Emergency || Emergency != k) Debug.Log("[RouteNav] 긴급: " + k + " (front " + FrontClearance.ToString("F2") + " m)");
            State = NavState.Emergency;
            Emergency = k;
            clearTimer = 0f;
            drive.SetCommand(0f, 0f);
        }

        void OnDrawGizmos()
        {
            if (!drawPath || !Application.isPlaying || path == null || path.Count == 0) return;
            Gizmos.color = new Color(0.2f, 0.8f, 1f, 0.9f);
            Vector3 prev = transform.position + Vector3.up * 0.05f;
            for (int i = pathIndex; i < path.Count; i++) { Vector3 p = path[i] + Vector3.up * 0.05f; Gizmos.DrawLine(prev, p); Gizmos.DrawWireSphere(p, 0.12f); prev = p; }
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(Carrot + Vector3.up * 0.05f, 0.2f);
            if (State == NavState.Emergency) { Gizmos.color = Color.red; Gizmos.DrawWireSphere(transform.position + Vector3.up * 0.3f, 0.6f); }
        }
    }
}
