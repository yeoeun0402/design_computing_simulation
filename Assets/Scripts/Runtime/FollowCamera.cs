// ARI Unity Lab - FollowCamera: Play 화면 카메라 조작 (2026-11 개편, 4가지 모드)
//   Play 를 누르면 [자유 이동] 으로 시작. 단축키로 로봇 시점으로 넘어가고, 같은 키를 다시 누르면 자유 이동으로 돌아온다.
//     V : 로봇 시점 (머리 카메라 1인칭)  ↔ 자유 이동
//     F : 로봇 추적 (뒤에서 따라가는 3인칭) ↔ 자유 이동
//     T : 탑뷰                            ↔ 자유 이동
//     C : 모드 순환 (자유 이동 → 로봇 추적 → 로봇 시점 → 탑뷰)
//     3 : 사람 시점 (ScenarioSelector 가 EnterVisitorView 호출, 2026-11-11) — 투어 참가자 한 명이 되어 도슨트를 따라감
//
//   [사람 시점]  기본 = 자동: 집결 지점에서 기다리다가 로봇이 지나간 길을 따라 걷고, 작품 앞에서는 관람 위치에 서서
//                작품과 로봇을 본다 (눈높이 1.6 m, 걸을 때 머리가 살짝 흔들림). 마우스 드래그 = 잠깐 둘러보기.
//                Esc 또는 Space = 직접 걷기 ↔ 자동 (Esc 는 ScenarioSelector 가 TogglePovManual 호출):
//                방향키·WASD ↑↓ 걷기, ←→ 몸 돌리기, Shift 빠르게, 마우스 드래그 둘러보기.
//                벽·작품 보호 구역·다른 관람객은 지나갈 수 없고 로봇에게 0.6 m 보다 가까이 가지 않는다.
//
//   [자유 이동]  방향키/WASD = 이동, Q/E = 내려가기/올라가기, Shift = 빠르게
//                마우스 오른쪽(또는 왼쪽) 드래그 = 둘러보기, 가운데 드래그 = 평행 이동, 휠 = 앞뒤 이동
//   [로봇 추적]  방향키/WASD = 로봇 조종, 마우스 드래그 = 로봇 주위로 돌려보기, 휠 = 확대/축소
//   [로봇 시점]  방향키/WASD = 로봇 조종, 마우스 드래그 = 잠깐 둘러보기 (놓으면 정면으로 돌아옴)
//   [탑뷰]       전시장 전체로 시작. 방향키/WASD 또는 드래그 = 이동, 휠 또는 +/- = 확대/축소, Home = 전체 보기
//   자유 이동·탑뷰에서는 방향키가 카메라를 움직이므로 로봇 키보드 조종은 꺼진다 (CapturesKeyboard).
using System.Collections.Generic;
using UnityEngine;

namespace ARILab
{
    public class FollowCamera : MonoBehaviour
    {
        public enum Mode { Free, Follow, RobotEye, TopDown, Visitor, Cinematic }   // Cinematic = 촬영 모드 (N, 2026-11-25)

        [Tooltip("로봇 추적 · 탑뷰 기준이 되는 로봇 (ScenarioSelector 가 선택 로봇으로 바꿈)")]
        public Transform target;
        [Tooltip("로봇 시점 카메라 위치 (머리 정면 카메라). 비어 있으면 target 머리 높이 사용")]
        public Transform eyeTarget;
        [Tooltip("Play 시작 모드")]
        public Mode startMode = Mode.Free;
        public Mode mode = Mode.Free;

        [Header("로봇 추적 (궤도)")]
        public float distance = 7f;
        public float minDistance = 1.5f, maxDistance = 35f;
        [Tooltip("내려다보는 각도 deg")]
        public float pitch = 25f;
        [Tooltip("로봇 뒤쪽 기준 좌우 회전 deg (마우스로 바뀜)")]
        public float yawOffset = 0f;
        public float lookHeight = 1.1f;
        [Tooltip("위치 추종 속도 (클수록 빠르게 따라감)")]
        public float smooth = 10f;
        [Tooltip("카메라와 로봇 사이에 벽이 있으면 앞으로 당김")]
        public bool avoidWalls = true;

        [Header("촬영 모드 (N) - 영상용 로봇 추적. 거리 · 각도 · 마우스는 로봇 추적(F)과 같은 값 사용")]
        [Tooltip("로봇이 방향을 바꿀 때 카메라가 뒤로 돌아가는 속도 (작을수록 천천히 돎)")]
        public float yawFollowSpeed = 1.5f;
        [Tooltip("벽까지 이 거리 m 만큼 여유를 두고 미리 조금씩 당김")]
        public float wallLookAhead = 1.0f;
        [Tooltip("벽 때문에 당긴 뒤, 벽이 사라져도 이 시간(초) 동안 거리 유지")]
        public float wallHoldTime = 2.0f;
        [Tooltip("미리 당기는 속도 (클수록 빠름)")]
        public float pullInRate = 4f;
        [Tooltip("벽을 벗어난 뒤 원래 거리로 물러나는 속도 (작을수록 천천히)")]
        public float releaseRate = 0.7f;
        [Tooltip("뒤가 막히면 먼저 좌우로 비켜 서는 속도 (작을수록 천천히)")]
        public float swingSpeed = 1.0f;
        [Tooltip("그래도 가까워지면 카메라를 이만큼(deg) 더 높여 내려다봄 → 등만 꽉 차지 않음")]
        public float craneMaxPitch = 28f;
        [Tooltip("카메라 최고 높이 m (천장 5.5 m 아래)")]
        public float maxCameraHeight = 4.6f;
        [Tooltip("이동 중에는 로봇보다 이만큼(m) 앞을 바라봄 → 로봇이 화면 아래쪽에, 가는 길이 보임")]
        public float lookAheadMove = 1.4f;

        [Header("촬영 모드 (N) - 집결 · 해설 때 앞모습")]
        [Tooltip("로봇이 서서 집결 · 맞이 · 정렬 · 해설할 때는 비스듬히 앞에서 얼굴 · 작품 · 관람객이 보이게")]
        public bool frontViewWhenPresenting = true;
        public float presentDistance = 4.8f;
        public float presentPitch = 16f;

        [Header("로봇 시점")]
        [Tooltip("머리 카메라에서 앞으로 띄우는 거리 m (자기 머리가 안 보이게)")]
        public float eyeForward = 0.06f;
        public float eyeNearClip = 0.03f;

        [Header("자유 이동")]
        public float moveSpeed = 6f;
        public float fastMultiplier = 3f;
        [Tooltip("마우스 감도 deg/픽셀")]
        public float lookSensitivity = 0.18f;

        [Header("탑뷰")]
        public float topDownHeight = 52f;
        public float minHeight = 6f, maxHeight = 95f;
        [Tooltip("탑뷰 카메라가 내려다볼 지점")]
        public Vector3 topDownCenter = Vector3.zero;

        [Header("사람 시점 (키 3)")]
        [Tooltip("사람 눈높이 m")]
        public float povEyeHeight = 1.6f;
        [Tooltip("자동으로 따라갈 때 걷는 속도 m/s / 뒤처졌을 때")]
        public float povAutoSpeed = 0.95f, povCatchUpSpeed = 1.35f;
        [Tooltip("직접 걷기 속도 m/s / Shift")]
        public float povWalkSpeed = 1.3f, povRunSpeed = 2.4f;
        [Tooltip("직접 걷기 ←→ 회전 속도 deg/s")]
        public float povTurnSpeed = 95f;
        [Tooltip("자동일 때 로봇과 유지하는 최소 거리 m")]
        public float povKeepFromRobot = 1.6f;
        [Tooltip("걸을 때 머리 흔들림 m")]
        public float povBob = 0.022f;
        public float povNearClip = 0.05f;
        [Tooltip("따라갈 도슨트 (ScenarioSelector 가 넣음)")]
        public DocentTour docent;

        [Header("단축키")]
        public KeyCode eyeKey = KeyCode.V;
        public KeyCode followKey = KeyCode.F;
        public KeyCode topKey = KeyCode.T;
        public KeyCode cycleKey = KeyCode.C;
        [Tooltip("촬영 모드: 벽을 피해 비켜 서고 · 서서 안내할 때 앞모습을 보여 주는 영상용 추적")]
        public KeyCode cinematicKey = KeyCode.N;

        /// <summary>true 면 방향키·WASD 를 카메라가 쓰므로 로봇 조종을 끈다</summary>
        public bool CapturesKeyboard { get { return mode == Mode.Free || mode == Mode.TopDown || mode == Mode.Visitor; } }

        /// <summary>사람 시점에서 직접 걷는 중 (Space 로 전환)</summary>
        public bool PovManual { get; private set; }
        /// <summary>사람 시점 상태 문장 (HUD)</summary>
        public string PovStatus { get; private set; } = "";

        public string ModeLabel
        {
            get
            {
                switch (mode)
                {
                    case Mode.Follow: return "로봇 추적 (3인칭)";
                    case Mode.Cinematic: return "촬영 모드 (영상용 추적)";
                    case Mode.RobotEye: return "로봇 시점 (머리 카메라)";
                    case Mode.TopDown: return "탑뷰";
                    case Mode.Visitor: return PovManual ? "사람 시점 (직접 걷기)" : "사람 시점 (자동 따라가기)";
                    default: return "자유 이동";
                }
            }
        }

        float freeYaw, freePitch;
        float eyeYaw, eyePitch;
        Vector3 topCenter;
        float topZoom = 1f;
        bool savedTopProjection;
        bool previousOrthographic;
        float previousOrthographicSize;

        internal static Bounds ExhibitionTopBounds
        {
            get
            {
                const float annexWidth = 6.6f;
                const float margin = 1.2f;
                var center = new Vector3((ExhibitionLayout.Width - annexWidth) * 0.5f, 0f, ExhibitionLayout.Depth * 0.5f);
                var size = new Vector3(ExhibitionLayout.Width + annexWidth + 2f * margin, 0f, ExhibitionLayout.Depth + 2f * margin);
                return new Bounds(center, size);
            }
        }

        internal static float FitTopBounds(Bounds bounds, float aspect) =>
            Mathf.Max(bounds.extents.z, bounds.extents.x / Mathf.Max(0.01f, aspect));

        float smoothedDist;
        float followYaw, wallHold;
        bool followYawInit;
        float autoYaw, autoYawTarget, craneExtra, searchTimer, docentLookup;
        bool wasPresenting;
        DocentTour followDocent;
        static readonly float[] MoveYaws = { 0f, 22f, -22f, 45f, -45f, 70f, -70f };
        static readonly float[] PresentYaws = { 145f, -145f, 120f, -120f, 165f, -165f, 95f, -95f };
        float normalNearClip = 0.3f;
        Camera cam;
        readonly RaycastHit[] hits = new RaycastHit[16];

        void Start()
        {
            cam = GetComponent<Camera>();
            if (cam != null) normalNearClip = cam.nearClipPlane;
            topCenter = topDownCenter;
            smoothedDist = distance;
            Vector3 e = transform.eulerAngles;
            freeYaw = e.y; freePitch = NormalizePitch(e.x);
            mode = Mode.Free;
            ignoreMouseFrames = 3;
            Sanitize();
            SetMode(startMode);
            if (mode == Mode.Follow) SnapFollow();
        }

        static float NormalizePitch(float x) { x = Safe(x); if (x > 180f) x -= 360f; return Mathf.Clamp(x, -85f, 85f); }

        // 마우스 입력이 비정상(NaN·무한대·한 프레임에 큰 점프)이면 무시 — Play 시작 직후 NaN 값이 들어와 카메라가 사라지던 문제 방지
        static bool Finite(float v) { return !float.IsNaN(v) && !float.IsInfinity(v); }
        static float Safe(float v, float fallback = 0f) { return Finite(v) ? v : fallback; }
        static bool Finite(Vector3 v) { return Finite(v.x) && Finite(v.y) && Finite(v.z); }
        int ignoreMouseFrames = 3;
        void SetPos(Vector3 p) { if (Finite(p)) transform.position = p; }
        void SetRot(Quaternion q) { if (Finite(q.x) && Finite(q.y) && Finite(q.z) && Finite(q.w)) transform.rotation = q; }
        float TargetYaw { get { return target != null ? Safe(target.eulerAngles.y) : 0f; } }

        void Sanitize()
        {
            yawOffset = Safe(yawOffset); pitch = Mathf.Clamp(Safe(pitch, 25f), 3f, 85f);
            distance = Mathf.Clamp(Safe(distance, 7f), minDistance, maxDistance); smoothedDist = Safe(smoothedDist, distance);
            freeYaw = Safe(freeYaw); freePitch = Mathf.Clamp(Safe(freePitch), -85f, 85f);
            eyeYaw = Safe(eyeYaw); eyePitch = Safe(eyePitch);
            if (!Finite(topCenter)) topCenter = ExhibitionTopBounds.center;
            if (!Finite(transform.position)) transform.position = new Vector3(topDownCenter.x, 20f, topDownCenter.z);
        }

        public void SetMode(Mode m)
        {
            if (m == mode) return;
            if ((m == Mode.Follow || m == Mode.RobotEye || m == Mode.Cinematic) && target == null) m = Mode.Free;
            if (m == Mode.Free)
            {
                // 지금 보던 자리·방향 그대로 자유 이동 시작
                Vector3 e = transform.eulerAngles;
                freeYaw = e.y; freePitch = NormalizePitch(e.x);
            }
            if (m == Mode.TopDown && cam != null)
            {
                previousOrthographic = cam.orthographic;
                previousOrthographicSize = cam.orthographicSize;
                savedTopProjection = true;
                cam.orthographic = true;
                ResetTopView();
            }
            else if (savedTopProjection && cam != null)
            {
                cam.orthographic = previousOrthographic;
                cam.orthographicSize = previousOrthographicSize;
                savedTopProjection = false;
            }
            if (m == Mode.RobotEye) { eyeYaw = 0f; eyePitch = 0f; }
            ignoreMouseFrames = 2;
            if (m == Mode.Cinematic) { smoothedDist = Mathf.Max(minDistance, NavMath.Flat(transform.position - (target != null ? target.position : transform.position)).magnitude); followYawInit = false; wallHold = 0f; autoYaw = autoYawTarget = 0f; craneExtra = 0f; searchTimer = 0f; wasPresenting = false; }
            if (cam != null) cam.nearClipPlane = m == Mode.RobotEye ? eyeNearClip : m == Mode.Visitor ? povNearClip : normalNearClip;
            mode = m;
        }

        /// <summary>같은 키를 다시 누르면 자유 이동으로</summary>
        void Toggle(Mode m) { SetMode(mode == m ? Mode.Free : m); }

        void SnapFollow()
        {
            if (target == null) return;
            Vector3 pivot = target.position + Vector3.up * lookHeight;
            Quaternion rot = Quaternion.Euler(pitch, TargetYaw + yawOffset, 0f);
            SetPos(pivot - rot * Vector3.forward * distance); SetRot(rot);
            smoothedDist = distance;
            followYaw = TargetYaw; followYawInit = true; wallHold = 0f;
        }

        void LateUpdate()
        {
            if (InputCompat.Down(eyeKey)) Toggle(Mode.RobotEye);
            if (InputCompat.Down(followKey)) Toggle(Mode.Follow);
            if (InputCompat.Down(cinematicKey)) Toggle(Mode.Cinematic);
            if (InputCompat.Down(topKey)) ToggleTopView();
            if (InputCompat.Down(cycleKey))
                SetMode(mode == Mode.Free ? Mode.Follow : mode == Mode.Follow ? Mode.RobotEye : mode == Mode.RobotEye ? Mode.TopDown : Mode.Free);
            if (mode == Mode.Visitor && InputCompat.Down(KeyCode.Space)) SetPovManual(!PovManual);
            if (target == null && mode != Mode.Free && mode != Mode.Visitor && mode != Mode.TopDown) SetMode(Mode.Free);

            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);   // 일시정지(timeScale 0)에도 카메라는 움직이게
            bool inScreen = InputCompat.MouseInScreen();
            Vector2 md = inScreen ? InputCompat.MouseDelta() : Vector2.zero;
            float wheel = inScreen ? Safe(InputCompat.Scroll()) : 0f;
            if (!Finite(md.x) || !Finite(md.y) || md.sqrMagnitude > 400f * 400f || ignoreMouseFrames > 0) md = Vector2.zero;
            if (ignoreMouseFrames > 0) { ignoreMouseFrames--; wheel = 0f; }
            Sanitize();
            bool dragLook = InputCompat.MouseHeld(1) || InputCompat.MouseHeld(0);
            bool dragPan = InputCompat.MouseHeld(2);

            switch (mode)
            {
                case Mode.Follow: UpdateFollow(dt, md, wheel, dragLook); break;
                case Mode.Cinematic: UpdateCinematic(dt, md, wheel, dragLook); break;
                case Mode.RobotEye: UpdateEye(dt, md, dragLook); break;
                case Mode.TopDown: UpdateTop(dt, md, wheel, dragLook || dragPan); break;
                case Mode.Visitor: UpdateVisitor(dt, md, dragLook); break;
                default: UpdateFree(dt, md, wheel, dragLook, dragPan); break;
            }
        }

        void UpdateFollow(float dt, Vector2 md, float wheel, bool drag)
        {
            if (drag)
            {
                yawOffset += md.x * lookSensitivity;
                pitch = Mathf.Clamp(pitch - md.y * lookSensitivity, 3f, 85f);
            }
            if (Mathf.Abs(wheel) > 0.01f) distance = Mathf.Clamp(distance * Mathf.Pow(0.88f, wheel), minDistance, maxDistance);

            Vector3 pivot = target.position + Vector3.up * lookHeight;
            Quaternion rot = Quaternion.Euler(pitch, TargetYaw + yawOffset, 0f);
            Vector3 back = -(rot * Vector3.forward);
            float want = distance;
            if (avoidWalls)
            {
                int mask = SimLayers.ObstacleMask;
                if (mask != 0)
                {
                    int n = Physics.SphereCastNonAlloc(pivot, 0.25f, back, hits, distance, mask, QueryTriggerInteraction.Ignore);
                    for (int i = 0; i < n; i++)
                    {
                        var h = hits[i];
                        if (h.collider == null || h.distance <= 0f) continue;
                        if (h.collider.transform.IsChildOf(target)) continue;   // 로봇 자기 몸은 무시
                        want = Mathf.Min(want, Mathf.Max(minDistance * 0.6f, h.distance - 0.15f));
                    }
                }
            }
            // 벽에 가까워질 때는 바로, 멀어질 때는 천천히
            smoothedDist = want < smoothedDist ? want : Mathf.Lerp(smoothedDist, want, 1f - Mathf.Exp(-3f * dt));
            Vector3 desired = pivot + back * smoothedDist;
            desired.y = Mathf.Max(desired.y, 0.4f);
            float k = 1f - Mathf.Exp(-smooth * dt);
            SetPos(Vector3.Lerp(transform.position, desired, k));
            Vector3 look = pivot - transform.position;
            if (look.sqrMagnitude > 1e-4f) SetRot(Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(look, Vector3.up), k));
        }

        /// <summary>촬영 모드 (N): 마우스 · 휠은 로봇 추적과 같이 각도 · 거리 조절</summary>
        void UpdateCinematic(float dt, Vector2 md, float wheel, bool drag)
        {
            if (drag)
            {
                yawOffset += md.x * lookSensitivity;
                pitch = Mathf.Clamp(pitch - md.y * lookSensitivity, 3f, 85f);
            }
            if (Mathf.Abs(wheel) > 0.01f) distance = Mathf.Clamp(distance * Mathf.Pow(0.88f, wheel), minDistance, maxDistance);
            UpdateFollowCinematic(dt);
        }

        // ------------------------------------------------------------ 영상 촬영용 추적 (2026-11-25)
        //   1) 로봇이 돌아도 카메라는 천천히 뒤로 돎  2) 뒤가 막히면 먼저 좌우로 비켜 섬 (막히지 않은 각도 후보)
        //   3) 그래도 가까우면 위로 올려 내려다봄  4) 마지막으로만 거리를 당김 (벽 뒤로는 절대 안 감)
        //   5) 이동 중엔 로봇 앞을 보고, 서서 안내할 때(집결 · 맞이 · 정렬 · 해설)는 비스듬히 앞에서 얼굴이 보이게
        void UpdateFollowCinematic(float dt)
        {
            Vector3 pivot = target.position + Vector3.up * lookHeight;
            if (!followYawInit || !Finite(followYaw)) { followYaw = TargetYaw; followYawInit = true; }
            followYaw = Mathf.LerpAngle(followYaw, TargetYaw, 1f - Mathf.Exp(-Mathf.Max(0.05f, yawFollowSpeed) * dt));
            bool presenting = frontViewWhenPresenting && IsPresenting();
            float dWant = presenting ? Mathf.Clamp(presentDistance, minDistance, maxDistance) : distance;
            float pBase = presenting ? presentPitch : pitch;
            float baseYaw = followYaw + yawOffset;
            float[] cands = presenting ? PresentYaws : MoveYaws;
            float minD = minDistance * 0.6f;

            // 각도 후보 고르기 (0.25 s 마다, 지금 각도보다 확실히 나을 때만 바꿈)
            searchTimer -= dt;
            if (searchTimer <= 0f || presenting != wasPresenting)
            {
                searchTimer = 0.25f;
                float pCheck = Mathf.Clamp(pBase + craneExtra, 3f, 75f);
                float bestScore = float.NegativeInfinity, bestYaw = autoYawTarget, curScore = float.NegativeInfinity;
                for (int i = 0; i < cands.Length; i++)
                {
                    float free = FreeDistance(pivot, BackDir(pCheck, baseYaw + cands[i]), dWant);
                    float score = free / dWant - i * 0.03f;
                    if (score > bestScore) { bestScore = score; bestYaw = cands[i]; }
                    if (Mathf.Abs(Mathf.DeltaAngle(cands[i], autoYawTarget)) < 0.5f) curScore = score;
                }
                if (presenting != wasPresenting || float.IsNegativeInfinity(curScore) || bestScore > curScore + 0.15f) autoYawTarget = bestYaw;
                wasPresenting = presenting;
            }
            autoYaw = Mathf.LerpAngle(autoYaw, autoYawTarget, 1f - Mathf.Exp(-Mathf.Max(0.05f, swingSpeed) * dt));

            // 남는 거리만큼 위로 (crane)
            float freeNow = FreeDistance(pivot, BackDir(Mathf.Clamp(pBase + craneExtra, 3f, 75f), baseYaw + autoYaw), dWant);
            float craneWant = Mathf.Max(0f, craneMaxPitch) * Mathf.Clamp01(1f - freeNow / dWant);
            craneExtra = Mathf.Lerp(craneExtra, craneWant, 1f - Mathf.Exp(-(craneWant > craneExtra ? 3f : 1f) * dt));
            float pNow = Mathf.Clamp(pBase + craneExtra, 3f, 75f);
            Vector3 back = BackDir(pNow, baseYaw + autoYaw);

            // 거리: hard = 벽 앞까지 (즉시), soft = 여유를 둔 목표 (부드럽게 · 잠시 유지)
            float hard = FreeDistance(pivot, back, dWant);
            if (back.y > 0.01f) hard = Mathf.Min(hard, (maxCameraHeight - pivot.y) / back.y);   // 천장 아래
            hard = Mathf.Clamp(hard, minD, dWant);
            float soft = Mathf.Clamp(hard - Mathf.Max(0f, wallLookAhead) * 0.5f, minD, dWant);
            if (soft < dWant - 0.05f) wallHold = Mathf.Max(0f, wallHoldTime); else wallHold = Mathf.Max(0f, wallHold - dt);
            if (soft < smoothedDist) smoothedDist = Mathf.Lerp(smoothedDist, soft, 1f - Mathf.Exp(-Mathf.Max(0.1f, pullInRate) * dt));
            else if (wallHold <= 0f || smoothedDist < soft - 1.5f) smoothedDist = Mathf.Lerp(smoothedDist, soft, 1f - Mathf.Exp(-Mathf.Max(0.05f, releaseRate) * dt));
            smoothedDist = Mathf.Clamp(Mathf.Min(smoothedDist, hard), minD, Mathf.Max(dWant, minD));

            Vector3 desired = pivot + back * smoothedDist;
            desired.y = Mathf.Clamp(desired.y, 0.4f, maxCameraHeight);
            float k = 1f - Mathf.Exp(-smooth * dt);
            SetPos(Vector3.Lerp(transform.position, desired, k));
            Vector3 fwd = Quaternion.Euler(0f, followYaw, 0f) * Vector3.forward;
            Vector3 lookAt = pivot + (presenting ? Vector3.zero : fwd * Mathf.Max(0f, lookAheadMove));
            Vector3 look = lookAt - transform.position;
            if (look.sqrMagnitude > 1e-4f) SetRot(Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(look, Vector3.up), k));
        }

        static Vector3 BackDir(float pitchDeg, float yawDeg) { return -(Quaternion.Euler(pitchDeg, yawDeg, 0f) * Vector3.forward); }

        /// <summary>pivot 에서 dir 로 카메라를 둘 수 있는 거리 (장애물 앞 0.15 m, 로봇 자기 몸 무시)</summary>
        float FreeDistance(Vector3 pivot, Vector3 dir, float len)
        {
            if (!avoidWalls) return len;
            int mask = SimLayers.ObstacleMask;
            if (mask == 0) return len;
            float free = len;
            int n = Physics.SphereCastNonAlloc(pivot, 0.3f, dir, hits, len, mask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var h = hits[i];
                if (h.collider == null || h.distance <= 0f) continue;
                if (h.collider.transform.IsChildOf(target)) continue;
                free = Mathf.Min(free, h.distance - 0.15f);
            }
            return Mathf.Max(0f, free);
        }

        /// <summary>따라가는 로봇이 서서 안내 중인지 (집결 · 맞이 · 정렬 · 해설)</summary>
        bool IsPresenting()
        {
            docentLookup -= Time.unscaledDeltaTime;
            if (followDocent == null || followDocent.Robot == null || followDocent.Robot.transform != target)
            {
                if (docentLookup > 0f) return false;
                docentLookup = 1f;
                followDocent = null;
                if (docent != null && docent.Robot != null && docent.Robot.transform == target) followDocent = docent;
                else foreach (var d in SceneQuery.FindAll<DocentTour>()) if (d != null && d.Robot != null && d.Robot.transform == target) { followDocent = d; break; }
                if (followDocent == null) return false;
            }
            if (!followDocent.Running) return false;
            var st = followDocent.CurrentStep;
            return st == DocentTour.Step.Gather || st == DocentTour.Step.Greet || st == DocentTour.Step.Align || st == DocentTour.Step.Explain;
        }

        void UpdateEye(float dt, Vector2 md, bool drag)
        {
            Vector3 pos; Quaternion baseRot;
            if (eyeTarget != null)
            {
                baseRot = Quaternion.LookRotation(eyeTarget.forward, Vector3.up);   // 카메라 광축(z), 화면은 수평 유지
                pos = eyeTarget.position;
            }
            else
            {
                baseRot = Quaternion.Euler(0f, TargetYaw, 0f);
                pos = target.position + Vector3.up * 1.45f;
            }
            if (drag)
            {
                eyeYaw = Mathf.Clamp(eyeYaw + md.x * lookSensitivity, -120f, 120f);
                eyePitch = Mathf.Clamp(eyePitch - md.y * lookSensitivity, -60f, 60f);
            }
            else
            {
                float r = 1f - Mathf.Exp(-4f * dt);   // 놓으면 정면으로 돌아옴
                eyeYaw = Mathf.Lerp(eyeYaw, 0f, r);
                eyePitch = Mathf.Lerp(eyePitch, 0f, r);
            }
            Quaternion rot = Quaternion.AngleAxis(eyeYaw, Vector3.up) * baseRot * Quaternion.Euler(eyePitch, 0f, 0f);
            SetPos(pos + baseRot * Vector3.forward * eyeForward); SetRot(rot);
        }

        Vector2 MoveKeys()
        {
            float x = 0f, y = 0f;
            if (InputCompat.UpHeld()) y += 1f;
            if (InputCompat.DownHeld()) y -= 1f;
            if (InputCompat.RightHeld()) x += 1f;
            if (InputCompat.LeftHeld()) x -= 1f;
            return new Vector2(x, y);
        }

        bool Fast { get { return InputCompat.Held(KeyCode.LeftShift) || InputCompat.Held(KeyCode.RightShift); } }

        void UpdateFree(float dt, Vector2 md, float wheel, bool dragLook, bool dragPan)
        {
            if (dragLook)
            {
                freeYaw += md.x * lookSensitivity;
                freePitch = Mathf.Clamp(freePitch - md.y * lookSensitivity, -85f, 85f);
            }
            Quaternion rot = Quaternion.Euler(freePitch, freeYaw, 0f);
            float boost = Fast ? fastMultiplier : 1f;
            Vector2 mk = MoveKeys();
            float up = 0f;
            if (InputCompat.Held(KeyCode.E) || InputCompat.Held(KeyCode.KeypadPlus)) up += 1f;
            if (InputCompat.Held(KeyCode.Q) || InputCompat.Held(KeyCode.KeypadMinus)) up -= 1f;
            Vector3 move = (rot * new Vector3(mk.x, 0f, mk.y) + Vector3.up * up) * moveSpeed * boost * dt;
            move += rot * Vector3.forward * wheel * 1.5f * boost;
            if (dragPan) move += rot * new Vector3(-md.x, -md.y, 0f) * 0.02f * boost;
            Vector3 p = transform.position + move;
            p.y = Mathf.Clamp(p.y, 0.3f, 120f);
            SetPos(p); SetRot(rot);
        }

        internal void ToggleTopView() => Toggle(Mode.TopDown);

        internal void ResetTopView()
        {
            topCenter = ExhibitionTopBounds.center;
            topZoom = 1f;
            cam.orthographicSize = FitTopBounds(ExhibitionTopBounds, cam.aspect);
            SetPos(new Vector3(topCenter.x, Mathf.Max(8f, Safe(topDownHeight, 52f)), topCenter.z));
            SetRot(Quaternion.Euler(90f, 0f, 0f));
        }

        internal void ZoomTopView(float steps) => SetTopZoom(topZoom * Mathf.Pow(0.88f, steps));

        void SetTopZoom(float zoom)
        {
            float height = Mathf.Max(8f, Safe(topDownHeight, 52f));
            topZoom = Mathf.Clamp(zoom, Mathf.Clamp(minHeight / height, 0.05f, 1f), Mathf.Max(1f, maxHeight / height));
            cam.orthographicSize = FitTopBounds(ExhibitionTopBounds, cam.aspect) * topZoom;
        }

        void UpdateTop(float dt, Vector2 md, float wheel, bool drag)
        {
            if (cam == null) return;
            if (InputCompat.Down(KeyCode.Home)) ResetTopView();

            float keyboardZoom = 0f;
            if (InputCompat.Held(KeyCode.Equals) || InputCompat.Held(KeyCode.KeypadPlus)) keyboardZoom += dt;
            if (InputCompat.Held(KeyCode.Minus) || InputCompat.Held(KeyCode.KeypadMinus)) keyboardZoom -= dt;
            SetTopZoom(topZoom * Mathf.Pow(0.88f, wheel) * Mathf.Exp(-keyboardZoom));

            float metersPerPixel = 2f * cam.orthographicSize / Mathf.Max(1, cam.pixelHeight);
            if (drag) topCenter -= new Vector3(md.x, 0f, md.y) * metersPerPixel;
            Vector2 movement = MoveKeys();
            topCenter += new Vector3(movement.x, 0f, movement.y) * cam.orthographicSize * (Fast ? fastMultiplier : 1f) * dt;
            Vector3 desired = new Vector3(topCenter.x, Mathf.Max(8f, Safe(topDownHeight, 52f)), topCenter.z);
            float k = 1f - Mathf.Exp(-12f * dt);
            SetPos(Vector3.Lerp(transform.position, desired, k));
            SetRot(Quaternion.Slerp(transform.rotation, Quaternion.Euler(90f, 0f, 0f), k));
        }

        // ================================================================ 사람 시점 (키 3)
        Vector3 povPos;                       // 발 위치 (y = 0)
        float povYaw, povPitch;               // 몸이 보는 방향
        float povLookYaw, povLookPitch;       // 마우스로 잠깐 둘러보는 양 (자동일 때 놓으면 돌아옴)
        float povBobPhase, povSpeedNow;
        readonly List<Vector3> povPath = new List<Vector3>();
        int povPi;
        Vector3 povGoal = new Vector3(float.PositiveInfinity, 0f, 0f);
        // 로봇이 지나간 길 (투어 참가자처럼 이 길을 따라 걸어 벽을 뚫지 않음)
        readonly List<Vector3> povTrail = new List<Vector3>();
        readonly List<float> povCum = new List<float>();
        bool povFollowing, povOnTrail;
        float povProgress;
        Exhibit povExhibit;
        Vector3 povViewSpot;
        readonly System.Random povRng = new System.Random(20261111);

        Transform PovRobot
        {
            get
            {
                if (docent != null && docent.Robot != null) return docent.Robot.transform;
                return target;
            }
        }

        /// <summary>사람 시점 시작. 투어 시작 전이면 집결 지점에서, 진행 중이면 로봇 뒤에서 시작</summary>
        public void EnterVisitorView(DocentTour d)
        {
            docent = d;
            Transform r = PovRobot;
            var map = GridPlanner.VisitorMap;
            Vector3 start;
            Vector3 look;
            DocentTour.Step st = docent != null ? docent.CurrentStep : DocentTour.Step.Idle;
            bool early = docent == null || !docent.Running || st == DocentTour.Step.Standby || st == DocentTour.Step.Depart || st == DocentTour.Step.Gather;
            if (early && docent != null)
            {
                Vector3 c = NavMath.Flat(docent.gatherZoneCenter);
                start = c + new Vector3((float)povRng.NextDouble() - 0.5f, 0f, (float)povRng.NextDouble() - 0.5f) * 1.6f;
                look = r != null ? r.position + Vector3.up * 1.3f : c + Vector3.forward;
            }
            else if (r != null)
            {
                start = NavMath.Flat(r.position - NavMath.Flat(r.forward).normalized * 3f);
                look = r.position + Vector3.up * 1.3f;
            }
            else { start = NavMath.Flat(transform.position); look = start + transform.forward; }
            if (map != null && map.IsBlocked(start)) start = map.NearestFreePoint(start);
            povPos = NavMath.Flat(start);
            Vector3 dl = NavMath.Flat(look - povPos);
            povYaw = dl.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(dl.normalized, Vector3.up).eulerAngles.y : transform.eulerAngles.y;
            povPitch = 0f; povLookYaw = 0f; povLookPitch = 0f;
            PovManual = false;
            ResetPovAuto();
            povExhibit = null;
            mode = Mode.Free;      // SetMode 가 같은 모드면 무시하므로
            SetMode(Mode.Visitor);
            transform.SetPositionAndRotation(povPos + Vector3.up * povEyeHeight, Quaternion.Euler(povPitch, povYaw, 0f));
        }

        /// <summary>사람 시점: 직접 조작 ↔ 자동 따라가기 (Esc, ScenarioSelector)</summary>
        public void TogglePovManual() { if (mode == Mode.Visitor) SetPovManual(!PovManual); }

        void SetPovManual(bool manual)
        {
            PovManual = manual;
            povLookYaw = 0f; povLookPitch = 0f;
            if (!manual) ResetPovAuto();
        }

        void ResetPovAuto()
        {
            povPath.Clear(); povPi = 0;
            povGoal = new Vector3(float.PositiveInfinity, 0f, 0f);
            povFollowing = false; povOnTrail = false;
            povTrail.Clear(); povCum.Clear();
        }

        void UpdateVisitor(float dt, Vector2 md, bool drag)
        {
            float moved;
            Vector3 lookPoint;
            bool hasLook;
            if (PovManual)
            {
                moved = PovManualWalk(dt, md, drag);
                hasLook = false; lookPoint = Vector3.zero;
            }
            else
            {
                moved = PovAutoWalk(Time.deltaTime, out lookPoint, out hasLook);
                // 바라볼 곳으로 천천히 고개·몸을 돌림
                if (hasLook)
                {
                    Vector3 eye = povPos + Vector3.up * povEyeHeight;
                    Vector3 d = lookPoint - eye;
                    Vector3 flat = NavMath.Flat(d);
                    if (flat.sqrMagnitude > 1e-3f)
                    {
                        float wantYaw = Quaternion.LookRotation(flat.normalized, Vector3.up).eulerAngles.y;
                        float wantPitch = Mathf.Clamp(-Mathf.Atan2(d.y, flat.magnitude) * Mathf.Rad2Deg, -35f, 35f);
                        float k = 1f - Mathf.Exp(-2.5f * dt);
                        povYaw = Mathf.LerpAngle(povYaw, wantYaw, k);
                        povPitch = Mathf.Lerp(povPitch, wantPitch, k);
                    }
                }
                if (drag)
                {
                    povLookYaw = Mathf.Clamp(povLookYaw + md.x * lookSensitivity, -150f, 150f);
                    povLookPitch = Mathf.Clamp(povLookPitch - md.y * lookSensitivity, -60f, 60f);
                }
                else
                {
                    float r = 1f - Mathf.Exp(-3f * dt);
                    povLookYaw = Mathf.Lerp(povLookYaw, 0f, r);
                    povLookPitch = Mathf.Lerp(povLookPitch, 0f, r);
                }
            }
            // 걸음에 맞춘 머리 흔들림
            float spd = dt > 1e-5f ? moved / dt : 0f;
            povSpeedNow = Mathf.Lerp(povSpeedNow, spd, 1f - Mathf.Exp(-8f * dt));
            povBobPhase += povSpeedNow * dt * Mathf.PI * 2f / 1.3f;   // 한 걸음 주기 ≈ 1.3 m (두 발)
            float bobAmt = povBob * Mathf.Clamp01(povSpeedNow / 1.0f);
            float bobY = Mathf.Abs(Mathf.Sin(povBobPhase)) * bobAmt * 2f - bobAmt;
            float bobX = Mathf.Sin(povBobPhase) * bobAmt * 0.6f;
            Quaternion body = Quaternion.Euler(0f, povYaw, 0f);
            Quaternion rot = Quaternion.Euler(Mathf.Clamp(povPitch + povLookPitch, -80f, 80f), povYaw + povLookYaw, 0f);
            SetPos(povPos + Vector3.up * (povEyeHeight + bobY) + body * Vector3.right * bobX);
            SetRot(rot);
        }

        // ---------------------------------------------------------------- 직접 걷기
        float PovManualWalk(float dt, Vector2 md, bool drag)
        {
            Vector2 mk = MoveKeys();
            povYaw += mk.x * povTurnSpeed * dt;
            if (drag)
            {
                povYaw += md.x * lookSensitivity;
                povPitch = Mathf.Clamp(povPitch - md.y * lookSensitivity, -60f, 60f);
            }
            float spd = Fast ? povRunSpeed : povWalkSpeed;
            Vector3 fwd = Quaternion.Euler(0f, povYaw, 0f) * Vector3.forward;
            Vector3 before = povPos;
            if (Mathf.Abs(mk.y) > 0.01f) PovTryMove(fwd * mk.y * spd * dt, true);
            PovStatus = "직접 걷기: ↑↓ 걷기 · ←→ 돌기 · Shift 빠르게 · 마우스 드래그 둘러보기 · [Esc]/[Space] 자동으로";
            return NavMath.Flat(povPos - before).magnitude;
        }

        bool PovFree(Vector3 p, bool blockPeople)
        {
            int mask = SimLayers.StaticMapMask | (blockPeople ? SimLayers.VisitorMask : 0);
            if (mask != 0 && Physics.CheckCapsule(p + Vector3.up * 0.35f, p + Vector3.up * 1.5f, 0.22f, mask, QueryTriggerInteraction.Ignore)) return false;
            Transform r = PovRobot;
            if (r != null && NavMath.Flat(r.position - p).magnitude < 0.6f) return false;
            return true;
        }

        /// <summary>막히면 벽을 따라 미끄러지듯 한 축으로만 움직임</summary>
        void PovTryMove(Vector3 delta, bool blockPeople)
        {
            delta.y = 0f;
            if (delta.sqrMagnitude < 1e-10f) return;
            bool stuck = !PovFree(povPos, blockPeople);   // 이미 겹쳐 있으면 빠져나오게 허용
            Vector3 p = povPos + delta;
            if (stuck || PovFree(p, blockPeople)) { povPos = p; return; }
            Vector3 px = povPos + new Vector3(delta.x, 0f, 0f), pz = povPos + new Vector3(0f, 0f, delta.z);
            if (Mathf.Abs(delta.x) >= Mathf.Abs(delta.z)) { if (PovFree(px, blockPeople)) povPos = px; else if (PovFree(pz, blockPeople)) povPos = pz; }
            else { if (PovFree(pz, blockPeople)) povPos = pz; else if (PovFree(px, blockPeople)) povPos = px; }
        }

        // ---------------------------------------------------------------- 자동 따라가기
        float PovAutoWalk(float dt, out Vector3 look, out bool hasLook)
        {
            Transform r = PovRobot;
            Vector3 before = povPos;
            hasLook = r != null;
            look = r != null ? r.position + Vector3.up * 1.3f : povPos + Vector3.forward;
            if (r == null) { PovStatus = "사람 시점: 따라갈 로봇이 없음"; return 0f; }
            Vector3 rp = NavMath.Flat(r.position), rf = NavMath.Flat(r.forward).normalized;
            float robotSpeed = 0f;
            var rc = r.GetComponent<RobotController>();
            if (rc != null && rc.drive != null) robotSpeed = Mathf.Abs(rc.drive.CurrentLinear);
            DocentTour.Step st = docent != null && docent.Running ? docent.CurrentStep : DocentTour.Step.Idle;
            int groupCount = docent != null && docent.Group != null ? docent.Group.Count : 3;

            bool follow = st == DocentTour.Step.Move || (st == DocentTour.Step.Farewell && robotSpeed > 0.05f && !povArrivedFarewell);
            if (st != DocentTour.Step.Farewell) povArrivedFarewell = false;
            if (follow)
            {
                if (!povFollowing) StartPovFollow(rp);
                RecordPovTrail(rp);
                float gap = 1.8f + (groupCount / 2 + 1) * 0.9f;
                PovFollowTrail(dt, gap, rp);
                PovStatus = "사람 시점 (자동): 아리를 따라 이동 중 — [Esc]/[Space] 직접 조작";
            }
            else
            {
                povFollowing = false;
                Vector3 goal = povPos;
                switch (st)
                {
                    case DocentTour.Step.Standby:
                    case DocentTour.Step.Depart:
                        goal = PovGatherSpot();
                        PovStatus = "사람 시점 (자동): 집결 지점에서 아리를 기다리는 중";
                        break;
                    case DocentTour.Step.Gather:
                    case DocentTour.Step.Greet:
                        goal = robotSpeed < 0.05f ? PovFrontSpot(rp, rf, 2.3f, 0.7f) : PovGatherSpot();
                        PovStatus = "사람 시점 (자동): 아리의 인사·안내를 듣는 중";
                        break;
                    case DocentTour.Step.Align:
                    case DocentTour.Step.Explain:
                        {
                            var ex = docent.CurrentExhibit;
                            if (ex != null)
                            {
                                if (ex != povExhibit) { povExhibit = ex; povViewSpot = PovPickViewSpot(ex, NavMath.Flat(ex.PresenterPosition)); }
                                goal = povViewSpot;
                                // 작품과 해설하는 아리를 함께 봄
                                look = Vector3.Lerp(ex.ArtCenter, r.position + Vector3.up * 1.3f, 0.35f);
                                PovStatus = "사람 시점 (자동): " + ex.titleKo + " 해설을 듣는 중";
                            }
                        }
                        break;
                    case DocentTour.Step.Farewell:
                        povArrivedFarewell = true;
                        goal = PovFrontSpot(rp, rf, 2.4f, -0.9f);
                        PovStatus = "사람 시점 (자동): 출구에서 배웅 · 설문";
                        break;
                    default:
                        PovStatus = "사람 시점 (자동): 제자리 — [Esc]/[Space] 직접 조작";
                        break;
                }
                bool walking = PovWalkTo(goal, dt, povAutoSpeed);
                if (walking && st != DocentTour.Step.Align && st != DocentTour.Step.Explain && povPi < povPath.Count)
                {
                    // 걸어가는 동안은 가는 쪽을 봄 (가까워지면 다시 아리·작품 쪽)
                    if (NavMath.Flat(goal - povPos).magnitude > 1.5f) look = povPath[povPi] + Vector3.up * povEyeHeight;
                }
            }
            // 로봇 개인 공간 존중: 너무 가까우면 물러섬
            Vector3 away = NavMath.Flat(povPos - rp);
            float dist = away.magnitude;
            if (dist < povKeepFromRobot && dist > 1e-3f && !(st == DocentTour.Step.Move && robotSpeed > 0.05f))
                PovTryMove(away / dist * Mathf.Min(povKeepFromRobot - dist, 0.7f * dt), false);
            return NavMath.Flat(povPos - before).magnitude;
        }

        bool povArrivedFarewell;

        Vector3 PovGatherSpot()
        {
            if (docent == null) return povPos;
            Vector3 c = NavMath.Flat(docent.gatherZoneCenter);
            // 이미 집결 구역 안이면 그 자리
            if (NavMath.Flat(povPos - c).magnitude < 2.2f) return povPos;
            return c;
        }

        Vector3 PovFrontSpot(Vector3 rp, Vector3 rf, float ahead, float side)
        {
            Vector3 right = Vector3.Cross(Vector3.up, rf);
            Vector3 want = rp + rf * ahead + right * side;
            // 지금 자리가 이미 로봇 앞 적당한 거리면 움직이지 않음
            Vector3 rel = povPos - rp;
            if (Vector3.Dot(rel, rf) > 1.2f && rel.magnitude < 3.6f && rel.magnitude > povKeepFromRobot) return povPos;
            var map = GridPlanner.VisitorMap;
            if (map != null && map.IsBlocked(want)) want = map.NearestFreePoint(want);
            return want;
        }

        Vector3 PovPickViewSpot(Exhibit ex, Vector3 robotSpot)
        {
            var map = GridPlanner.VisitorMap;
            Vector3 best = NavMath.Flat(ex.ArtCenter + ex.FrontNormal * ex.visitorDistance);
            for (int k = 0; k < 50; k++)
            {
                Vector3 p = NavMath.Flat(ex.RandomViewingSpot(povRng));
                if (map != null && map.IsBlocked(p)) continue;
                if (NavMath.Flat(p - robotSpot).magnitude < 1.8f) continue;
                if (Physics.CheckSphere(p + Vector3.up * 0.9f, 0.45f, SimLayers.VisitorMask, QueryTriggerInteraction.Ignore)) continue;
                return p;
            }
            if (map != null && map.IsBlocked(best)) best = map.NearestFreePoint(best);
            return best;
        }

        /// <summary>goal 까지 관람객 지도(A*)로 걸어감. 걷는 중이면 true</summary>
        bool PovWalkTo(Vector3 goal, float dt, float speed)
        {
            goal = NavMath.Flat(goal);
            if (NavMath.Flat(goal - povPos).magnitude < 0.2f) { povPath.Clear(); povPi = 0; povGoal = goal; return false; }
            if (float.IsInfinity(povGoal.x) || NavMath.Flat(goal - povGoal).magnitude > 0.5f || povPi >= povPath.Count)
            {
                povGoal = goal;
                povPath.Clear(); povPi = 0;
                var map = GridPlanner.VisitorMap;
                if (map != null) povPath.AddRange(map.Plan(povPos, goal));
                if (povPath.Count == 0) povPath.Add(goal);
                povPath[povPath.Count - 1] = goal;
            }
            while (povPi < povPath.Count && NavMath.Flat(povPath[povPi] - povPos).magnitude < (povPi == povPath.Count - 1 ? 0.15f : 0.4f)) povPi++;
            if (povPi >= povPath.Count) return false;
            Vector3 to = NavMath.Flat(povPath[povPi] - povPos);
            float step = Mathf.Min(speed * dt, to.magnitude);
            if (to.sqrMagnitude > 1e-6f) PovTryMove(to.normalized * step, false);
            return true;
        }

        void StartPovFollow(Vector3 rp)
        {
            povFollowing = true; povOnTrail = false; povProgress = 0f;
            povTrail.Clear(); povCum.Clear();
            povTrail.Add(rp); povCum.Add(0f);
            povPath.Clear(); povPi = 0;
            var map = GridPlanner.VisitorMap;
            if (map != null) povPath.AddRange(map.Plan(povPos, rp));
            if (povPath.Count == 0) povPath.Add(rp);
            povGoal = rp;
        }

        void RecordPovTrail(Vector3 rp)
        {
            if (povTrail.Count == 0) { povTrail.Add(rp); povCum.Add(0f); return; }
            float d = (rp - povTrail[povTrail.Count - 1]).magnitude;
            if (d >= 0.25f) { povTrail.Add(rp); povCum.Add(povCum[povCum.Count - 1] + d); }
        }

        float PovRobotS { get { return povCum.Count > 0 ? povCum[povCum.Count - 1] : 0f; } }

        Vector3 PovTrailPoint(float s)
        {
            if (povTrail.Count == 0) return povPos;
            if (povTrail.Count == 1 || s <= 0f) return povTrail[0];
            for (int i = 1; i < povTrail.Count; i++)
                if (povCum[i] >= s) return Vector3.Lerp(povTrail[i - 1], povTrail[i], Mathf.InverseLerp(povCum[i - 1], povCum[i], s));
            return povTrail[povTrail.Count - 1];
        }

        void PovFollowTrail(float dt, float gap, Vector3 rp)
        {
            float sT = PovRobotS - gap;
            if (!povOnTrail)
            {
                if (PovRobotS < 1.6f) return;                 // 로봇이 자리를 뜬 뒤 출발
                while (povPi < povPath.Count && NavMath.Flat(povPath[povPi] - povPos).magnitude < 0.4f) povPi++;
                if (povPi < povPath.Count)
                {
                    Vector3 to = NavMath.Flat(povPath[povPi] - povPos);
                    PovTryMove(to.normalized * Mathf.Min(povCatchUpSpeed * dt, to.magnitude), false);
                    return;
                }
                povOnTrail = true; povProgress = 0f;
            }
            // 지금 위치를 자취 위 진행 거리로
            float best = povProgress, bd = float.PositiveInfinity;
            for (int i = 0; i < povTrail.Count; i++)
            {
                if (povCum[i] < povProgress - 1f || povCum[i] > povProgress + 3f) continue;
                float d = (povTrail[i] - povPos).sqrMagnitude;
                if (d < bd) { bd = d; best = povCum[i]; }
            }
            povProgress = Mathf.Max(povProgress, best);
            float behind = sT - povProgress;
            if (behind < 0.25f) return;
            Vector3 p = PovTrailPoint(Mathf.Min(povProgress + 0.9f, sT));
            Vector3 dir = NavMath.Flat(p - povPos);
            float spd = behind > 2.5f ? povCatchUpSpeed : povAutoSpeed;
            if (dir.sqrMagnitude > 1e-6f) PovTryMove(dir.normalized * Mathf.Min(spd * dt, dir.magnitude), false);
        }
    }
}
