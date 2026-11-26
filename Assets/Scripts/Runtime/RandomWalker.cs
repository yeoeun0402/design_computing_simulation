// ARI Unity Lab - RandomWalker: 관람객 (성인·어린이) 무작위 보행 (2026-11 개편)
//   - 허용 영역(areas, 여러 개 가능) 안에서 무작위 지점 또는 작품 관람 위치(Exhibit.RandomViewingSpot)를 골라 걷고, 멈춰서 관람한다
//   - 벽·가벽·다이·접근 금지 영역(KeepOut)·다른 사람·로봇 앞에서는 멈췄다가 다른 곳을 고른다
//   - 사람 모델의 Legacy Animation(walk / idle)을 속도에 맞춰 재생, 어린이는 머리 비율을 키운다
//   - 시나리오용 강제 행동: ForceApproach(로봇에게 다가가기), ForceStayAround(특정 위치에 머물기)
//     ForcePatrol(두 점 왕복 — 로봇 앞을 가로지르는 사람), Place(순간 배치)
//   - 도슨트 투어 참가자: Script 모드 (TourGroup 이 목표점·속도·바라볼 곳을 매 프레임 지정)
//   - 로봇과 개인 공간 robotSpace(1.5 m) 유지: 목표를 고를 때 로봇 근처·로봇 옆을 지나는 길을 피하고,
//     로봇이 다가오면 뒤로 물러선다. 터치스크린·설문을 하러 가는 사람만 예외(allowCloseToRobot, TourGroup 이 켬)
//   - 로봇 안내 방송 "비켜주세요" (MakeWay) → 로봇 진행 경로 옆으로 비켜서서 로봇을 바라봄
//   P 키: 모든 관람객 일시정지 / 재개
using System.Collections.Generic;
using UnityEngine;

namespace ARILab
{
    public class RandomWalker : MonoBehaviour
    {
        public static readonly List<RandomWalker> All = new List<RandomWalker>();
        public enum AgeGroup { Adult, Child }

        public AgeGroup age = AgeGroup.Adult;

        [Header("걸어다닐 영역 (x, z 사각형들)")]
        public List<Rect> areas = new List<Rect> { new Rect(27f, 0.6f, 39f, 33f) };

        [Header("움직임 (튜닝)")]
        public float minSpeed = 0.6f;
        public float maxSpeed = 1.1f;
        [Tooltip("빈 곳에 도착한 뒤 멈추는 시간 s")]
        public Vector2 pauseRange = new Vector2(1f, 4f);
        [Tooltip("작품 앞에서 관람하는 시간 s")]
        public Vector2 viewingRange = new Vector2(4f, 12f);
        [Tooltip("목표를 고를 때 작품 관람 위치를 고를 확률")]
        [Range(0f, 1f)] public float exhibitAttraction = 0.55f;
        public Vector2 legLength = new Vector2(3f, 14f);
        public float turnSpeed = 240f;
        public float lookAhead = 0.8f;
        public float bodyRadius = 0.25f;
        [Tooltip("(이전 값, 사용 안 함) 대신 robotSpace 사용")]
        public float robotKeepDistance = 1.2f;
        [Header("로봇과 거리 (개인 공간)")]
        [Tooltip("터치스크린·설문 목적이 아니면 로봇과 이 거리 이상 유지 m")]
        public float robotSpace = 1.5f;
        [Tooltip("true = 터치스크린·설문하러 로봇 앞까지 감 (TourGroup 이 켬)")]
        public bool allowCloseToRobot;
        [Tooltip("allowCloseToRobot 일 때 로봇 쪽으로 걸어가다 멈추는 거리 m (TourGroup 이 정함 — 설문은 화면 가까이 오도록 더 작게)")]
        public float closeStopDistance = 0.55f;
        public float blockedRepath = 1.5f;
        public int randomSeed = 0;

        [Header("모델 / 애니메이션")]
        [Tooltip("walk 클립이 속도 1 일 때의 보행 속도 m/s")]
        public float walkCycleSpeed = 1.25f;
        [Tooltip("어린이 머리 비율 (머리 본 스케일)")]
        public Transform headBone;
        public float headScale = 1f;

        public bool paused;
        public float CurrentSpeed { get; private set; }
        public Vector3 Target { get { return target; } }
        public bool Forced { get { return force != ForceMode.None; } }

        enum ForceMode { None, Approach, Stay, Script, Patrol }
        ForceMode force;
        Transform forceTarget;
        float forceSpeed, forceStop;
        Vector3 stayLook;
        Vector3 scriptTarget, scriptLook;
        bool scriptMove, scriptHasLook;
        float scriptSpeed;
        public bool IsScripted { get { return force == ForceMode.Script; } }
        public bool ScriptMoving { get { return force == ForceMode.Script && scriptMove; } }
        /// <summary>시나리오가 붙잡아 둔 사람 (Approach·Stay·Patrol) — 투어 참가자 후보에서 뺌</summary>
        public bool ScenarioForced { get { return force == ForceMode.Approach || force == ForceMode.Stay || force == ForceMode.Patrol; } }
        /// <summary>ForceApproach 로 다가온 사람이 목표(로봇) 앞 정지 거리에 도착했는지</summary>
        public bool ApproachArrived { get; private set; }
        Vector3 patrolA, patrolB; bool patrolToB; float patrolPause;

        Vector3 target, lookPoint;
        bool hasLook;
        float speed, wait, blockedTimer;
        System.Random rng;
        // Play 중 스크립트가 다시 컴파일되면(hot reload) System.Random 은 복원되지 않아 null 이 된다 → 필요할 때 다시 만든다
        System.Random Rng
        {
            get
            {
                if (rng == null) rng = new System.Random(randomSeed != 0 ? randomSeed : (Mathf.RoundToInt(transform.position.x * 73f + transform.position.z * 131f) * 7919) ^ System.Environment.TickCount);
                return rng;
            }
        }
        Animation anim;
        string walkClip, idleClip;
        static List<Exhibit> exhibits;

        void OnEnable() { if (!All.Contains(this)) All.Add(this); }
        void OnDisable() { All.Remove(this); }

        void Start()
        {
            int autoSeed = Mathf.RoundToInt(transform.position.x * 73f + transform.position.z * 131f) + transform.GetSiblingIndex() * 7919;
            rng = new System.Random(randomSeed != 0 ? randomSeed : autoSeed);
            target = transform.position;
            wait = Rnd(0f, 2f);
            pickWhenWaitEnds = true;
            if (exhibits == null || exhibits.Count == 0 || exhibits[0] == null) exhibits = SceneQuery.FindAll<Exhibit>();
            anim = GetComponentInChildren<Animation>();
            if (anim != null)
            {
                foreach (AnimationState st in anim)
                {
                    string n = st.name.ToLowerInvariant();
                    if (walkClip == null && n.Contains("walk")) walkClip = st.name;
                    if (idleClip == null && n.Contains("idle")) idleClip = st.name;
                    st.wrapMode = WrapMode.Loop;
                }
                anim.playAutomatically = false;
                if (idleClip != null) anim.Play(idleClip);
            }
        }

        float Rnd(float a, float b) { return a + (float)Rng.NextDouble() * (b - a); }

        float EyeHeight { get { return age == AgeGroup.Child ? 0.6f : 0.85f; } }
        Vector3 Eye { get { return new Vector3(transform.position.x, EyeHeight, transform.position.z); } }

        bool InAreas(Vector3 p)
        {
            foreach (var r in areas) if (p.x >= r.xMin && p.x <= r.xMax && p.z >= r.yMin && p.z <= r.yMax) return true;
            return false;
        }

        bool Reachable(Vector3 p)
        {
            Vector3 from = Eye;
            Vector3 to = new Vector3(p.x, EyeHeight, p.z);
            Vector3 d = to - from;
            float len = d.magnitude;
            if (len < 0.3f) return false;
            if (Physics.SphereCast(from, bodyRadius + 0.05f, d / len, out RaycastHit _, len, ~0, QueryTriggerInteraction.Ignore)) return false;
            if (Physics.CheckSphere(to, bodyRadius + 0.2f, ~0, QueryTriggerInteraction.Ignore)) return false;
            return true;
        }

        // ------------------------------------------------------------ 로봇과 거리
        static DiffDriveController NearestRobot(Vector3 p, out float dist)
        {
            DiffDriveController best = null; dist = float.PositiveInfinity;
            foreach (var rb in DiffDriveController.All)
            {
                if (rb == null) continue;
                float d = NavMath.Flat(rb.transform.position - p).magnitude;
                if (d < dist) { dist = d; best = rb; }
            }
            return best;
        }

        /// <summary>목표 p 와 그곳까지의 직선이 로봇 개인 공간을 침범하지 않는지</summary>
        bool RespectsRobotSpace(Vector3 from, Vector3 p)
        {
            if (allowCloseToRobot) return true;
            Vector3 a = NavMath.Flat(from), b = NavMath.Flat(p), ab = b - a;
            foreach (var rb in DiffDriveController.All)
            {
                if (rb == null) continue;
                Vector3 r = NavMath.Flat(rb.transform.position);
                if ((b - r).magnitude < robotSpace + 0.3f) return false;
                float t = ab.sqrMagnitude > 1e-6f ? Mathf.Clamp01(Vector3.Dot(r - a, ab) / ab.sqrMagnitude) : 0f;
                if ((a + ab * t - r).magnitude < robotSpace && (a - r).magnitude >= robotSpace) return false;   // 로봇 옆을 스쳐 가는 길
            }
            return true;
        }

        /// <summary>로봇이 개인 공간 안으로 들어왔으면 한 걸음 물러섬. 물러서는 중이면 true</summary>
        bool BackAwayFromRobot()
        {
            if (allowCloseToRobot || force == ForceMode.Approach || force == ForceMode.Stay || force == ForceMode.Patrol) return false;
            float d;
            var rb = NearestRobot(transform.position, out d);
            if (rb == null || d >= robotSpace - 0.1f) return false;
            Vector3 away = NavMath.Flat(transform.position - rb.transform.position);
            away = away.sqrMagnitude > 1e-4f ? away.normalized : -NavMath.Flat(transform.forward).normalized;
            // 뒤가 막혔으면 옆으로
            Vector3[] dirs = { away, Quaternion.Euler(0f, 60f, 0f) * away, Quaternion.Euler(0f, -60f, 0f) * away, Quaternion.Euler(0f, 100f, 0f) * away, Quaternion.Euler(0f, -100f, 0f) * away };
            foreach (var dir in dirs)
            {
                if (Physics.SphereCast(Eye, bodyRadius * 0.8f, dir, out RaycastHit _, 0.5f, SimLayers.ObstacleMask, QueryTriggerInteraction.Ignore)) continue;
                Turn(dir);
                if (Vector3.Angle(transform.forward, dir) < 80f)
                {
                    transform.position += transform.forward * 0.9f * Time.deltaTime;
                    CurrentSpeed = 0.9f;
                }
                break;
            }
            if (force == ForceMode.None) { target = transform.position; wait = Rnd(0.5f, 1.5f); pickWhenWaitEnds = true; hasLook = false; }
            return true;
        }

        void PickTarget()
        {
            hasLook = false;
            // 1) 작품 관람
            if (exhibits != null && exhibits.Count > 0 && Rng.NextDouble() < exhibitAttraction)
            {
                for (int i = 0; i < 6; i++)
                {
                    var ex = exhibits[Rng.Next(exhibits.Count)];
                    if (ex == null) continue;
                    Vector3 p = ex.RandomViewingSpot(Rng);
                    if (!InAreas(p) || !Reachable(p) || !RespectsRobotSpace(transform.position, p)) continue;
                    SetTarget(p);
                    lookPoint = ex.ArtCenter; hasLook = true;
                    return;
                }
            }
            // 2) 영역 안 무작위 지점
            for (int i = 0; i < 40; i++)
            {
                float ang = Rnd(0f, 2f * Mathf.PI);
                Vector3 p = transform.position + new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * Rnd(legLength.x, legLength.y);
                if (!InAreas(p) || !Reachable(p) || !RespectsRobotSpace(transform.position, p)) continue;
                SetTarget(p);
                return;
            }
            target = transform.position;
            wait = 1f;
            pickWhenWaitEnds = true;
        }

        void SetTarget(Vector3 p)
        {
            target = new Vector3(p.x, transform.position.y, p.z);
            speed = Rnd(minSpeed, maxSpeed);
        }

        // ------------------------------------------------------------ 시나리오용
        public void ForceApproach(Transform t, float spd, float stopDistance)
        {
            force = ForceMode.Approach; forceTarget = t; forceSpeed = spd; forceStop = stopDistance; wait = 0f; ApproachArrived = false;
        }

        /// <summary>시나리오: a ↔ b 를 spd 로 왕복 (로봇 앞을 가로지르거나 마주 오는 관람객). 로봇이 0.6 m 앞에 있을 때만 멈춤</summary>
        public void ForcePatrol(Vector3 a, Vector3 b, float spd)
        {
            force = ForceMode.Patrol; wait = 0f; yieldTimer = 0f;
            patrolA = new Vector3(a.x, transform.position.y, a.z); patrolB = new Vector3(b.x, transform.position.y, b.z);
            patrolToB = true; patrolPause = 0f; forceSpeed = spd;
            transform.position = patrolA;
        }

        /// <summary>시나리오용 순간 이동 (자리 배치)</summary>
        public void Place(Vector3 p, Vector3 look)
        {
            transform.position = new Vector3(p.x, transform.position.y, p.z);
            target = transform.position;
            Vector3 d = NavMath.Flat(look - transform.position);
            if (d.sqrMagnitude > 1e-4f) transform.rotation = Quaternion.LookRotation(d.normalized, Vector3.up);
        }

        public void ForceStayAround(Vector3 spot, Vector3 look)
        {
            force = ForceMode.Stay; stayLook = look; wait = 0f;
            Vector3 p = spot; p.y = transform.position.y;
            transform.position = p;   // 혼잡 연출: 바로 그 자리로
            target = p;
        }

        /// <summary>투어 참가자: 이 점으로 걸어감 (도착하면 멈춤)</summary>
        public void ScriptMoveTo(Vector3 p, float spd)
        {
            if (force != ForceMode.Script) { force = ForceMode.Script; wait = 0f; hasLook = false; }
            scriptTarget = new Vector3(p.x, transform.position.y, p.z); scriptSpeed = spd; scriptMove = true;
        }

        /// <summary>투어 참가자: 제자리에 서서 look 을 바라봄</summary>
        public void ScriptHold(Vector3 look)
        {
            if (force != ForceMode.Script) { force = ForceMode.Script; wait = 0f; hasLook = false; }
            scriptMove = false; scriptLook = look; scriptHasLook = true;
        }

        // ------------------------------------------------------------ 로봇 안내 방송에 반응 ("비켜주세요")
        Vector3 yieldTarget; float yieldTimer;
        public bool Yielding { get { return yieldTimer > 0f; } }

        Vector3 yieldLook;

        /// <summary>
        /// 안내 방송 "아리가 지나갈 수 있게 비켜주세요" 를 들었을 때: 로봇이 갈 길(로봇 앞 직선)에서 옆으로
        /// 개인 공간 + 0.6 m 이상 벗어날 때까지 비켜선 뒤 로봇을 바라본다. 시나리오로 다가오는 사람(Approach)은 제외.
        /// heading = 로봇이 가려는 방향 (없으면 로봇 정면)
        /// </summary>
        public void MakeWay(Vector3 robotPos, Vector3 heading)
        {
            if (force == ForceMode.Approach) return;
            if (force == ForceMode.Stay || force == ForceMode.Patrol) force = ForceMode.None;   // 몰려 있던 사람도 안내 방송을 들으면 비킴
            Vector3 f = NavMath.Flat(heading).normalized;
            Vector3 r = Vector3.Cross(Vector3.up, f);
            Vector3 rel = NavMath.Flat(transform.position - robotPos);
            float lateral = Vector3.Dot(rel, r);
            float need = robotSpace + 0.6f;
            float side = lateral >= 0f ? 1f : -1f;
            yieldLook = robotPos + Vector3.up * 1.2f;
            for (int k = 0; k < 3; k++)
            {
                Vector3 p;
                if (k < 2)
                {
                    float sd = k == 0 ? side : -side;
                    float move = Mathf.Max(0.6f, need - Mathf.Abs(lateral) * (k == 0 ? 1f : -1f));
                    p = transform.position + r * sd * move + f * Rnd(-0.2f, 0.3f);
                }
                else p = transform.position + NavMath.Flat(rel).normalized * 1.2f;   // 옆이 막혔으면 뒤로
                if (k == 2 || Reachable(p)) { yieldTarget = new Vector3(p.x, transform.position.y, p.z); yieldTimer = 5f; return; }
            }
        }

        public void ReleaseForce() { force = ForceMode.None; forceTarget = null; ApproachArrived = false; wait = Rnd(0.5f, 2f); pickWhenWaitEnds = true; target = transform.position; }

        // ------------------------------------------------------------ 갱신
        void Update()
        {
            if (InputCompat.Down(KeyCode.P)) paused = !paused;
            CurrentSpeed = 0f;
            if (paused) { Animate(); return; }

            if (yieldTimer > 0f)
            {
                yieldTimer -= Time.deltaTime;
                Vector3 yd = NavMath.Flat(yieldTarget - transform.position);
                if (yd.magnitude > 0.1f)
                {
                    Turn(yd.normalized);
                    if (Vector3.Angle(transform.forward, yd) < 70f && !Physics.SphereCast(Eye, bodyRadius * 0.8f, transform.forward, out RaycastHit _, 0.4f, SimLayers.ObstacleMask, QueryTriggerInteraction.Ignore))
                    {
                        transform.position += transform.forward * Mathf.Min(1.1f * Time.deltaTime, yd.magnitude);
                        CurrentSpeed = 1.1f;
                    }
                }
                else Face(yieldLook);   // 비켜선 뒤 로봇이 지나가는 것을 봄
                if (yieldTimer <= 0f && force == ForceMode.None) { target = transform.position; wait = Rnd(1f, 2f); pickWhenWaitEnds = true; }
                Animate();
                return;
            }

            if (BackAwayFromRobot()) { Animate(); return; }

            if (force == ForceMode.Script)
            {
                if (scriptMove)
                {
                    Vector3 sd = NavMath.Flat(scriptTarget - transform.position);
                    float sdist = sd.magnitude;
                    if (sdist > 0.08f)
                    {
                        Turn(sd / sdist);
                        float spd = scriptSpeed;
                        float stopAt = allowCloseToRobot ? closeStopDistance : robotSpace;   // 터치스크린 사용자는 화면 앞까지
                        foreach (var rb in DiffDriveController.All)
                        {
                            if (rb == null) continue;
                            Vector3 tr = NavMath.Flat(rb.transform.position - transform.position);
                            if (tr.magnitude < stopAt && Vector3.Dot(transform.forward, tr) > 0f) spd = 0f;     // 로봇 쪽으로는 개인 공간 안으로 안 들어감
                            if (!allowCloseToRobot && NavMath.Flat(rb.transform.position - scriptTarget).magnitude < robotSpace - 0.1f) spd = 0f;   // 목표가 로봇 바로 옆이면 그 자리에서 기다림
                        }
                        foreach (var o in All)
                        {
                            if (o == null || o == this) continue;
                            Vector3 to = NavMath.Flat(o.transform.position - transform.position);
                            if (to.magnitude < 0.5f && Vector3.Dot(transform.forward, to) > 0.2f) spd *= 0.35f;   // 앞사람과 겹치지 않게
                        }
                        if (spd > 0f && Vector3.Angle(transform.forward, sd) < 70f)
                        {
                            transform.position += transform.forward * Mathf.Min(spd * Time.deltaTime, sdist);
                            CurrentSpeed = spd;
                        }
                    }
                    else if (scriptHasLook) Face(scriptLook);
                }
                else if (scriptHasLook) Face(scriptLook);
                Animate();
                return;
            }
            if (force == ForceMode.Stay)
            {
                Face(stayLook);
                Animate();
                return;
            }
            if (force == ForceMode.Approach && forceTarget != null)
            {
                Vector3 to = NavMath.Flat(forceTarget.position - transform.position);
                if (to.magnitude > forceStop + 0.02f)
                {
                    Turn(to.normalized);
                    transform.position += transform.forward * Mathf.Min(forceSpeed * Time.deltaTime, to.magnitude - forceStop);
                    CurrentSpeed = forceSpeed;
                }
                else { ApproachArrived = true; Face(forceTarget.position + Vector3.up * 1.2f); }
                Animate();
                return;
            }
            if (force == ForceMode.Patrol)
            {
                if (patrolPause > 0f) { patrolPause -= Time.deltaTime; Animate(); return; }
                Vector3 goal = patrolToB ? patrolB : patrolA;
                Vector3 pd = NavMath.Flat(goal - transform.position);
                if (pd.magnitude < 0.15f) { patrolToB = !patrolToB; patrolPause = Rnd(0.5f, 1.5f); Animate(); return; }
                Turn(pd.normalized);
                float spd = forceSpeed;
                foreach (var rb in DiffDriveController.All)
                {
                    if (rb == null) continue;
                    Vector3 tr = NavMath.Flat(rb.transform.position - transform.position);
                    if (tr.magnitude < 0.6f && Vector3.Dot(transform.forward, tr) > 0f) spd = 0f;   // 로봇과 부딪히기 직전에만 멈춤
                }
                if (spd > 0f && Vector3.Angle(transform.forward, pd) < 70f)
                {
                    transform.position += transform.forward * Mathf.Min(spd * Time.deltaTime, pd.magnitude);
                    CurrentSpeed = spd;
                }
                Animate();
                return;
            }

            if (wait > 0f)
            {
                wait -= Time.deltaTime;
                if (hasLook) Face(lookPoint);
                if (wait <= 0f && pickWhenWaitEnds) { pickWhenWaitEnds = false; PickTarget(); }
                Animate();
                return;
            }

            Vector3 d = target - transform.position; d.y = 0f;
            float dist = d.magnitude;
            if (dist < 0.2f)
            {
                // 도착: 작품 앞이면 관람 시간, 아니면 잠깐 멈춘 뒤 다음 목표
                wait = hasLook ? Rnd(viewingRange.x, viewingRange.y) : Rnd(pauseRange.x, pauseRange.y);
                pickWhenWaitEnds = true;
                Animate();
                return;
            }

            if (!Turn(d / dist)) { Animate(); return; }

            foreach (var rb in DiffDriveController.All)
            {
                if (rb == null) continue;
                Vector3 toRobot = NavMath.Flat(rb.transform.position - transform.position);
                if (toRobot.magnitude < robotSpace + 0.2f && Vector3.Dot(transform.forward, toRobot) > 0f) { Blocked(); Animate(); return; }
            }
            if (Physics.SphereCast(Eye, bodyRadius, transform.forward, out RaycastHit _, lookAhead, ~0, QueryTriggerInteraction.Collide)) { Blocked(); Animate(); return; }
            blockedTimer = 0f;

            float step = Mathf.Min(speed * Time.deltaTime, dist);
            transform.position += transform.forward * step;
            CurrentSpeed = speed;
            Animate();
        }

        bool pickWhenWaitEnds;

        void LateUpdate()
        {
            // 어린이: 애니메이션이 끝난 뒤 머리 비율 적용
            if (headBone != null && Mathf.Abs(headScale - 1f) > 0.001f) headBone.localScale = Vector3.one * headScale;
        }

        void Blocked()
        {
            blockedTimer += Time.deltaTime;
            if (blockedTimer > blockedRepath) { blockedTimer = 0f; PickTarget(); }
        }

        /// <summary>방향으로 몸을 돌림. 충분히 돌았으면 true (걷기 시작)</summary>
        bool Turn(Vector3 dir)
        {
            if (dir.sqrMagnitude < 1e-6f) return true;
            Quaternion look = Quaternion.LookRotation(dir, Vector3.up);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, look, turnSpeed * Time.deltaTime);
            return Vector3.Angle(transform.forward, dir) < 45f;
        }

        void Face(Vector3 p)
        {
            Vector3 d = NavMath.Flat(p - transform.position);
            if (d.sqrMagnitude > 0.01f) Turn(d.normalized);
        }

        void Animate()
        {
            if (anim == null) return;
            if (CurrentSpeed > 0.05f && walkClip != null)
            {
                if (!anim.IsPlaying(walkClip)) anim.CrossFade(walkClip, 0.2f);
                anim[walkClip].speed = CurrentSpeed / Mathf.Max(0.1f, walkCycleSpeed);
            }
            else if (idleClip != null)
            {
                if (!anim.IsPlaying(idleClip)) anim.CrossFade(idleClip, 0.25f);
            }
            else if (walkClip != null && anim.IsPlaying(walkClip)) anim.Stop();
        }

        void OnDrawGizmosSelected()
        {
            if (!Application.isPlaying) return;
            Gizmos.color = new Color(0.3f, 0.6f, 1f);
            Gizmos.DrawLine(transform.position, target);
            Gizmos.DrawWireSphere(target, 0.2f);
        }
    }
}
