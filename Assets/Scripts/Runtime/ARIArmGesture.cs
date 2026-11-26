// ARI Unity Lab - ARIArmGesture: 도슨트 팔·머리 동작 (운동학적, 2026-11 개편)
//   PointAt(점)   : 작품 쪽 팔을 뻗어 "작품 중심"을 가리킨다. 몸은 관람객을 향한 채 (작품 측면에 서서 해설)
//   LookAt(점)    : 머리(head_1 좌우, head_2 상하)로 관람객을 바라본다
//   Present(작품) : PointAt(작품 중심) 의 별칭
//   Wave()        : 오른팔 인사 (맞이·배웅)
//   Rest()        : 팔 내림 (머리 시선은 유지, ClearLook 으로 정면 복귀)
//   어깨 링크(arm_*_1_link)를 "쉬는 팔 방향(어깨→손목) → 원하는 방향" 으로 회전시킨다.
//   가리킬 때는 팔을 그 방향 축으로 비틀어 손바닥이 하늘을 보게 한다 (안내하듯 펼친 손).
//     손바닥 방향 = 손가락이 굽는 쪽: ari.urdf 의 hand_right_1 은 +z 축으로 굽고 손가락이 −x 로 뻗으므로 −y(ROS) 쪽,
//     hand_left_1 은 −z 축이라 +y(ROS) 쪽. Unity 로 바꾸면 각각 링크 로컬 +X / −X.
//   팔꿈치 (2026-11-11): 팔을 쭉 편 채 가리키면 뻣뻣해 보여서 팔꿈치(arm_*_4_joint)를 굽힌다.
//     가리키기 presentElbowDeg(기본 45°), 인사 waveElbowDeg(기본 45°), 쉬기 0°. (Inspector 에서 0~90°)
//   안내 자세 (2026-11-12, 레퍼런스: 사람 도슨트가 손바닥을 펴 작품 쪽을 가리키는 자세):
//     "어깨 → 손끝" 선은 작품을 향하고, 그 선을 축으로 팔을 돌려 팔꿈치가 아래·바깥쪽으로 처지게 한다
//     → 위팔은 몸 옆으로 비스듬히 내려가고, 아래팔이 위로 올라가 손이 작품 쪽에 오는 모양 (elbowDownWhenPointing).
//     손을 조금 들어 올린 높이로 가리키도록 위아래 각도에 presentLift 를 더한다.
//     굽힌 상태에서 "어깨 → 손끝(arm_*_tool_link)" 선이 목표를 향하도록 어깨 회전을 다시 계산한다.
//     URDF 관절축 → Unity: 회전축 = −RosToUnity(axis) (ARIUrdfLoader 의 RpyToUnity 와 같은 변환)
//       arm_right_4_joint axis (0 0 1) → Unity (0,−1,0),  arm_left_4_joint axis (0 0 −1) → Unity (0,1,0)
using UnityEngine;

namespace ARILab
{
    public class ARIArmGesture : MonoBehaviour
    {
        public enum Mode { Rest, Point, Wave }

        [Header("링크 이름 (ari.urdf)")]
        public string leftShoulder = "arm_left_1_link";
        public string leftWrist = "arm_left_4_link";
        public string rightShoulder = "arm_right_1_link";
        public string rightWrist = "arm_right_4_link";
        public string headPanLink = "head_1_link";
        public string headTiltLink = "head_2_link";

        [Header("동작")]
        [Tooltip("관절 이동 시간상수 s")]
        public float moveTime = 0.45f;
        [Tooltip("가리킬 때 몸 정면 기준 최대 좌우 각도 deg (작품이 옆·뒤쪽에 있어도 여기까지만)")]
        public float maxPointYaw = 125f;
        [Tooltip("가리킬 때 위/아래 최대 각도 deg")]
        public float maxPointElevation = 40f;
        [Tooltip("머리 좌우 한계 deg / 상하 한계 deg")]
        public float maxHeadPan = 70f, maxHeadTilt = 25f;
        public float waveElevation = 60f, waveAmplitude = 18f, waveSpeed = 4f;
        [Tooltip("가리킬 때 손바닥이 하늘을 보게 팔을 비틂")]
        public bool palmUpWhenPointing = true;
        public string leftHand = "hand_left_1_link";
        public string rightHand = "hand_right_1_link";

        [Header("팔꿈치 (arm_*_4_joint, 양수 = 굽힘)")]
        [Tooltip("가리킬 때 팔꿈치 굽힘 deg (0~45)")]
        [Range(0f, 90f)] public float presentElbowDeg = 45f;   // (이전 이름 pointElbowDeg — 씬에 저장된 예전 값 30 이 덮어쓰지 않도록 이름을 바꿈)
        [Tooltip("인사할 때 팔꿈치 굽힘 deg (0~45)")]
        [Range(0f, 90f)] public float waveElbowDeg = 45f;
        [Tooltip("쉬는 자세 팔꿈치 굽힘 deg")]
        [Range(0f, 90f)] public float restElbowDeg = 0f;
        [Tooltip("가리킬 때 팔꿈치가 아래·바깥으로 처지게 팔을 돌림 (끄면 손바닥이 하늘을 보게 돌림)")]
        public bool elbowDownWhenPointing = true;
        [Tooltip("팔꿈치가 처지는 방향: 0 = 바로 아래, 1 = 아래와 바깥(몸 옆) 반반")]
        [Range(0f, 1.5f)] public float elbowOutward = 0.6f;
        [Tooltip("가리키는 높이를 이만큼 들어 올림 deg (손이 어깨보다 조금 위에서 작품을 가리키게)")]
        [Range(0f, 30f)] public float presentLift = 12f;
        public string leftTool = "arm_left_tool_link";
        public string rightTool = "arm_right_tool_link";
        const float MaxElbowDeg = 90f;

        public Mode Current { get; private set; }
        public bool Busy { get; private set; }
        /// <summary>지금 가리키는 팔 (true = 오른팔)</summary>
        public bool PointingWithRight { get; private set; }
        public Vector3 PointTarget { get { return pointTf != null ? pointTf.position : pointPos; } }

        Transform pointTf, lookTf;
        Vector3 pointPos, lookPos;
        bool hasLook;
        Arm left, right;
        Transform headPan, headTilt;
        Quaternion headPanInit, headTiltInit;
        float pan, tilt;

        class Arm
        {
            public Transform shoulder, wrist;
            public Quaternion init, goal;
            public Vector3 restDirLocal;
            public Vector3 palmInShoulder;   // 손바닥 법선 (어깨 로컬)
            public bool hasPalm;
            // 팔꿈치
            public Transform elbow, tip;
            public Quaternion elbowInit;
            public Vector3 elbowAxisLocal;
            public float elbowDeg;
            public bool valid { get { return shoulder != null && wrist != null; } }
        }

        void Start()
        {
            left = Setup(leftShoulder, leftWrist, leftHand, Vector3.left, leftTool, Vector3.up);
            right = Setup(rightShoulder, rightWrist, rightHand, Vector3.right, rightTool, Vector3.down);
            headPan = NavMath.FindDeep(transform, headPanLink);
            headTilt = NavMath.FindDeep(transform, headTiltLink);
            if (headPan != null) headPanInit = headPan.localRotation;
            if (headTilt != null) headTiltInit = headTilt.localRotation;
        }

        Arm Setup(string sh, string wr, string hand, Vector3 palmLocalInHand, string tool, Vector3 elbowAxisUnity)
        {
            var a = new Arm { shoulder = NavMath.FindDeep(transform, sh), wrist = NavMath.FindDeep(transform, wr) };
            if (!a.valid) return a;
            a.elbow = a.wrist;                       // arm_*_4_link = 팔꿈치 관절 프레임
            a.elbowInit = a.elbow.localRotation;
            a.elbowAxisLocal = elbowAxisUnity;
            a.tip = NavMath.FindDeep(transform, tool);
            if (a.tip == null) a.tip = NavMath.FindDeep(transform, hand);
            Transform h = NavMath.FindDeep(transform, hand);
            if (h != null)
            {
                a.palmInShoulder = Quaternion.Inverse(a.shoulder.rotation) * h.TransformDirection(palmLocalInHand);
                a.hasPalm = true;
            }
            a.init = a.shoulder.localRotation;
            Vector3 d = a.wrist.position - a.shoulder.position;
            if (d.sqrMagnitude < 1e-6f) d = Vector3.down;
            a.restDirLocal = a.shoulder.parent.InverseTransformDirection(d.normalized);
            a.goal = a.init;
            return a;
        }

        // ------------------------------------------------------------ API
        public void PointAt(Vector3 worldPoint) { pointTf = null; pointPos = worldPoint; Current = Mode.Point; }
        public void PointAt(Transform t) { pointTf = t; if (t != null) pointPos = t.position; Current = t != null ? Mode.Point : Mode.Rest; }
        public void Present(Exhibit ex) { if (ex != null) PointAt(ex.ArtCenter); else Rest(); }
        public void Wave() { Current = Mode.Wave; }
        public void Rest() { pointTf = null; Current = Mode.Rest; }
        public void LookAt(Vector3 worldPoint) { lookTf = null; lookPos = worldPoint; hasLook = true; }
        public void LookAt(Transform t) { lookTf = t; hasLook = t != null; }
        public void ClearLook() { lookTf = null; hasLook = false; }

        void LateUpdate()
        {
            if (left == null || right == null) return;
            Vector3 fwd = NavMath.Flat(transform.forward).normalized;
            Vector3 rightDir = Vector3.Cross(Vector3.up, fwd);
            Vector3 dirR = Vector3.zero, dirL = Vector3.zero;   // zero = 쉬기
            switch (Current)
            {
                case Mode.Point:
                    {
                        Vector3 tgt = PointTarget;
                        bool useRight = Vector3.Dot(rightDir, NavMath.Flat(tgt - transform.position)) >= 0f;
                        PointingWithRight = useRight;
                        Arm a = useRight ? right : left;
                        if (a.valid)
                        {
                            Vector3 d = ClampDirection(fwd, tgt - a.shoulder.position);
                            if (useRight) dirR = d; else dirL = d;
                        }
                        palmUpNow = palmUpWhenPointing;
                    }
                    break;
                case Mode.Wave:
                    {
                        Vector3 d = Quaternion.AngleAxis(-waveElevation, rightDir) * fwd;
                        d = Quaternion.AngleAxis(Mathf.Sin(Time.time * waveSpeed) * waveAmplitude, Vector3.up) * d;
                        dirR = d;
                    }
                    break;
            }
            float elbowR = restElbowDeg, elbowL = restElbowDeg;
            if (Current == Mode.Point) { if (PointingWithRight) elbowR = presentElbowDeg; else elbowL = presentElbowDeg; }
            else if (Current == Mode.Wave) elbowR = waveElbowDeg;
            bool movingR = Aim(right, dirR, palmUpNow, elbowR, rightDir), movingL = Aim(left, dirL, palmUpNow, elbowL, -rightDir);
            palmUpNow = false;
            UpdateHead(fwd);
            Busy = Current != Mode.Rest || movingR || movingL;
        }

        Vector3 ClampDirection(Vector3 fwd, Vector3 to)
        {
            if (to.sqrMagnitude < 1e-6f) return fwd;
            Vector3 flat = NavMath.Flat(to);
            float yaw = Vector3.SignedAngle(fwd, flat.sqrMagnitude > 1e-6f ? flat : fwd, Vector3.up);
            yaw = Mathf.Clamp(yaw, -maxPointYaw, maxPointYaw);
            float elev = Mathf.Atan2(to.y, Mathf.Max(0.05f, flat.magnitude)) * Mathf.Rad2Deg + presentLift;
            elev = Mathf.Clamp(elev, -maxPointElevation, maxPointElevation);
            Vector3 h = Quaternion.AngleAxis(yaw, Vector3.up) * fwd;
            Vector3 side = Vector3.Cross(Vector3.up, h);
            return Quaternion.AngleAxis(-elev, side) * h;
        }

        void UpdateHead(Vector3 fwd)
        {
            if (headPan == null) return;
            float k = 1f - Mathf.Exp(-Time.deltaTime / Mathf.Max(0.05f, moveTime));
            float wantPan = 0f, wantTilt = 0f;
            if (hasLook)
            {
                Vector3 tgt = lookTf != null ? lookTf.position + Vector3.up * 1.4f : lookPos;
                Vector3 eye = headTilt != null ? headTilt.position : headPan.position;
                Vector3 d = tgt - eye;
                Vector3 flat = NavMath.Flat(d);
                if (flat.sqrMagnitude > 1e-4f)
                {
                    wantPan = Mathf.Clamp(Vector3.SignedAngle(fwd, flat, Vector3.up), -maxHeadPan, maxHeadPan);
                    wantTilt = Mathf.Clamp(Mathf.Atan2(-d.y, flat.magnitude) * Mathf.Rad2Deg, -maxHeadTilt, maxHeadTilt);
                }
            }
            pan = Mathf.Lerp(pan, wantPan, k);
            tilt = Mathf.Lerp(tilt, wantTilt, k);
            // 좌우: 월드 위쪽 축 회전 (head_1_joint 는 수직축), 상하: 돌아간 머리의 오른쪽 축 회전
            Quaternion panWorld = Quaternion.AngleAxis(pan, Vector3.up) * (headPan.parent.rotation * headPanInit);
            headPan.localRotation = Quaternion.Inverse(headPan.parent.rotation) * panWorld;
            if (headTilt != null)
            {
                Vector3 r = Quaternion.AngleAxis(pan, Vector3.up) * transform.right;
                Quaternion tiltWorld = Quaternion.AngleAxis(tilt, r) * (headTilt.parent.rotation * headTiltInit);
                headTilt.localRotation = Quaternion.Inverse(headTilt.parent.rotation) * tiltWorld;
            }
        }

        /// <summary>팔을 월드 방향 dirWorld 로 (zero 면 쉬는 자세로) 보간. 쉬는 자세로 돌아오는 중이면 true</summary>
        bool palmUpNow;

        /// <summary>팔꿈치를 deg 만큼 굽힌다 (0 = URDF 영점, 양수 = 굽힘)</summary>
        void SetElbow(Arm a, float deg)
        {
            if (a.elbow == null) return;
            a.elbow.localRotation = a.elbowInit * Quaternion.AngleAxis(Mathf.Clamp(deg, -5f, MaxElbowDeg), a.elbowAxisLocal);
        }

        /// <summary>어깨가 init 일 때 "어깨 → 손끝" 방향 (어깨 부모 기준). 팔꿈치는 지금 각도.</summary>
        Vector3 RestPointingDir(Arm a)
        {
            if (a.tip == null) return a.restDirLocal;
            Vector3 tipInShoulder = a.shoulder.InverseTransformPoint(a.tip.position);
            Vector3 s = a.shoulder.lossyScale;
            tipInShoulder = Vector3.Scale(tipInShoulder, s);
            if (tipInShoulder.sqrMagnitude < 1e-6f) return a.restDirLocal;
            return (a.init * tipInShoulder).normalized;
        }

        bool Aim(Arm a, Vector3 dirWorld, bool palmUp, float elbowDeg, Vector3 outwardWorld)
        {
            if (!a.valid) return false;
            float k = 1f - Mathf.Exp(-Time.deltaTime / Mathf.Max(0.05f, moveTime));
            float prevElbow = a.elbowDeg;
            a.elbowDeg = Mathf.Lerp(a.elbowDeg, Mathf.Clamp(elbowDeg, 0f, MaxElbowDeg), k);
            if (Mathf.Abs(a.elbowDeg) < 0.05f && Mathf.Abs(prevElbow) < 0.05f) a.elbowDeg = 0f;
            SetElbow(a, a.elbowDeg);
            Quaternion want = a.init;
            bool on = dirWorld.sqrMagnitude > 1e-6f;
            if (on)
            {
                Vector3 dirLocal = a.shoulder.parent.InverseTransformDirection(dirWorld.normalized);
                want = Quaternion.FromToRotation(RestPointingDir(a), dirLocal) * a.init;
                bool twisted = false;
                if (elbowDownWhenPointing && a.elbowDeg > 8f && a.elbow != null)
                {
                    // 팔 축(dirLocal)을 중심으로 돌려 팔꿈치가 아래·바깥쪽에 오게 (레퍼런스 안내 자세)
                    Vector3 elbowInShoulder = Vector3.Scale(a.shoulder.InverseTransformPoint(a.elbow.position), a.shoulder.lossyScale);
                    Vector3 elbowNow = Vector3.ProjectOnPlane(want * elbowInShoulder, dirLocal);
                    Vector3 wantWorld = Vector3.down + NavMath.Flat(outwardWorld).normalized * elbowOutward;
                    Vector3 elbowWant = Vector3.ProjectOnPlane(a.shoulder.parent.InverseTransformDirection(wantWorld.normalized), dirLocal);
                    if (elbowNow.sqrMagnitude > 1e-6f && elbowWant.sqrMagnitude > 1e-6f)
                    {
                        want = Quaternion.AngleAxis(Vector3.SignedAngle(elbowNow, elbowWant, dirLocal), dirLocal) * want;
                        twisted = true;
                    }
                }
                if (!twisted && palmUp && a.hasPalm)
                {
                    // 팔 축(dirLocal)을 중심으로 비틀어 손바닥 법선을 하늘(위) 쪽으로
                    Vector3 palm = Vector3.ProjectOnPlane(want * a.palmInShoulder, dirLocal);
                    Vector3 up = Vector3.ProjectOnPlane(a.shoulder.parent.InverseTransformDirection(Vector3.up), dirLocal);
                    if (palm.sqrMagnitude > 1e-6f && up.sqrMagnitude > 1e-6f)
                        want = Quaternion.AngleAxis(Vector3.SignedAngle(palm, up, dirLocal), dirLocal) * want;
                }
            }
            a.goal = Quaternion.Slerp(a.goal, want, k);
            bool moving = on || Quaternion.Angle(a.goal, a.init) > 0.5f || a.elbowDeg > 0.5f;
            if (moving) a.shoulder.localRotation = a.goal;
            return moving && !on;
        }
    }
}
