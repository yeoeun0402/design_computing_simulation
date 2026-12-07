// ARI Unity Lab - 차동구동(Differential Drive) 베이스 컨트롤러
// ARI 는 두 개의 구동 바퀴(wheel_left/right, 반지름 0.125 m, 간격 0.44 m)를 가진 차동구동 로봇이다.
// 이 스크립트는 (선속도 v, 각속도 w) 명령을 받아 로봇을 움직인다. ROS 의 cmd_vel 과 같은 개념.
//   v > 0 : 전진,  w > 0 : 왼쪽(반시계) 회전  (ROS 규약)
// 조작: ↑/↓(또는 W/S) 전진/후진, ←/→(또는 A/D) 회전, Space 정지. (R = 도크 복귀는 ScenarioSelector 가 처리)
// keyboardControl 은 ScenarioSelector 가 "선택된 로봇" 에만 켠다. 키보드 입력은 자율주행 명령보다 우선(수동 개입).
using UnityEngine;

namespace ARILab
{
    [RequireComponent(typeof(Rigidbody))]
    public class DiffDriveController : MonoBehaviour
    {
        [Header("속도 제한 (튜닝 파라미터)")]
        [Tooltip("최대 선속도 m/s (실제 ARI 는 약 1 m/s 이하)")]
        public float maxLinearSpeed = 1.0f;
        [Tooltip("최대 각속도 rad/s")]
        public float maxAngularSpeed = 1.5f;
        [Tooltip("선가속도 m/s^2 (작을수록 부드럽게 출발/정지)")]
        public float linearAccel = 1.5f;
        [Tooltip("각가속도 rad/s^2")]
        public float angularAccel = 4.0f;

        [Header("기구학 (ARI URDF 값)")]
        public float wheelRadius = 0.125f;
        public float wheelSeparation = 0.44f;
        public string leftWheelName = "wheel_left_link";
        public string rightWheelName = "wheel_right_link";

        [Header("키보드 조작")]
        public bool keyboardControl = true;
        [Tooltip("수동 조종 앞으로 속도 배율 (상황 4 안전 보조가 사람 가까이서 줄임. 1 = 제한 없음)")]
        [Range(0f, 1f)] public float manualForwardScale = 1f;
        [Tooltip("방향키로 조작 (기본)")]
        public bool useArrowKeys = true;

        public float CurrentLinear { get; private set; }
        public float CurrentAngular { get; private set; }
        public float LeftWheelOmega { get; private set; }
        public float RightWheelOmega { get; private set; }
        public bool ManualOverride { get; private set; }
        public float Odometer { get; private set; }

        /// <summary>씬의 모든 로봇 (관람객이 거리를 둘 때 사용)</summary>
        public static readonly System.Collections.Generic.List<DiffDriveController> All = new System.Collections.Generic.List<DiffDriveController>();
        void OnEnable() { if (!All.Contains(this)) All.Add(this); }
        void OnDisable() { All.Remove(this); }

        public bool AppControlActive { get; set; }

        Rigidbody rb;
        RobotController controller;
        float appLinear, appAngular;
        double lastAppCommand = double.NegativeInfinity;
        Transform leftWheel, rightWheel;
        float cmdV, cmdW;
        float lastCmdTime = -100f;
        float manualV, manualW;
        Vector3 startPos;
        Quaternion startRot;

        void Awake()
        {
            rb = GetComponent<Rigidbody>();
            controller = GetComponent<RobotController>();
            rb.isKinematic = true;
            rb.useGravity = false;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            leftWheel = NavMath.FindDeep(transform, leftWheelName);
            rightWheel = NavMath.FindDeep(transform, rightWheelName);
            startPos = transform.position;
            startRot = transform.rotation;
        }

        /// <summary>자율주행 스크립트가 매 프레임 호출하는 속도 명령 (cmd_vel)</summary>
        public void SetCommand(float v, float w)
        {
            cmdV = v;
            cmdW = w;
            lastCmdTime = Time.time;
        }

        public void SetAppCommand(float linear, float angular)
        {
            appLinear = linear;
            appAngular = angular;
            lastAppCommand = Time.realtimeSinceStartupAsDouble;
        }

        public void StopImmediately()
        {
            CurrentLinear = CurrentAngular = LeftWheelOmega = RightWheelOmega = 0f;
            cmdV = cmdW = appLinear = appAngular = 0f;
            lastCmdTime = -100f;
            lastAppCommand = double.NegativeInfinity;
        }

        public void ResetPose()
        {
            transform.SetPositionAndRotation(startPos, startRot);
            rb.position = startPos;
            rb.rotation = startRot;
            CurrentLinear = 0f;
            CurrentAngular = 0f;
            cmdV = cmdW = 0f;
        }

        void Update()
        {
            manualV = 0f;
            manualW = 0f;
            ManualOverride = false;
            if (!keyboardControl) return;

            // 방향키 · WASD · 숫자패드 8/2/4/6 (InputCompat.UpHeld 등)
            if (InputCompat.UpHeld()) manualV += 1f;
            if (InputCompat.DownHeld()) manualV -= 1f;
            if (InputCompat.LeftHeld()) manualW += 1f;
            if (InputCompat.RightHeld()) manualW -= 1f;
            bool stop = InputCompat.Held(KeyCode.Space);
            ManualOverride = stop || manualV != 0f || manualW != 0f;
        }

        void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;
            if (controller != null && controller.EmergencyLatched)
            {
                StopImmediately();
                return;
            }
            float targetV, targetW;
            if (AppControlActive)
            {
                if (Time.realtimeSinceStartupAsDouble - lastAppCommand >= 0.25)
                {
                    StopImmediately();
                    return;
                }
                targetV = appLinear;
                targetW = appAngular;
            }
            else if (ManualOverride)
            {
                targetV = manualV * maxLinearSpeed * (manualV > 0f ? manualForwardScale : 1f);
                targetW = manualW * maxAngularSpeed;
            }
            else if (Time.time - lastCmdTime < 0.25f)
            {
                targetV = cmdV;
                targetW = cmdW;
            }
            else
            {
                targetV = 0f;
                targetW = 0f;
            }

            targetV = Mathf.Clamp(targetV, -maxLinearSpeed, maxLinearSpeed);
            targetW = Mathf.Clamp(targetW, -maxAngularSpeed, maxAngularSpeed);
            CurrentLinear = Mathf.MoveTowards(CurrentLinear, targetV, linearAccel * dt);
            CurrentAngular = Mathf.MoveTowards(CurrentAngular, targetW, angularAccel * dt);

            // 유니사이클 모델 적분 (중간 각도 사용). Unity 의 +yaw 는 시계방향이라 부호 반전.
            float dYawDeg = -CurrentAngular * Mathf.Rad2Deg * dt;
            Quaternion mid = rb.rotation * Quaternion.Euler(0f, dYawDeg * 0.5f, 0f);
            Vector3 newPos = rb.position + (mid * Vector3.forward) * (CurrentLinear * dt);
            newPos.y = rb.position.y;
            rb.MovePosition(newPos);
            rb.MoveRotation(rb.rotation * Quaternion.Euler(0f, dYawDeg, 0f));
            Odometer += Mathf.Abs(CurrentLinear) * dt;

            // 역기구학: 바퀴 각속도 = (v -/+ w*L/2) / r
            float half = wheelSeparation * 0.5f;
            LeftWheelOmega = (CurrentLinear - CurrentAngular * half) / wheelRadius;
            RightWheelOmega = (CurrentLinear + CurrentAngular * half) / wheelRadius;
            Vector3 axle = transform.right;
            if (leftWheel != null) leftWheel.Rotate(axle, LeftWheelOmega * Mathf.Rad2Deg * dt, Space.World);
            if (rightWheel != null) rightWheel.Rotate(axle, RightWheelOmega * Mathf.Rad2Deg * dt, Space.World);
        }
    }
}
