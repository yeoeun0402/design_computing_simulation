// ARI Unity Lab - RobotController: 아리 1대의 허브 (2026-11 개편)
//   - 센서·구동·LED·터치스크린·팔 제스처 참조를 한 곳에 모은다 (메뉴 3 이 자동 연결)
//   - LED 색을 우선순위로 결정: 긴급 > 주의 > 도슨트 > 이동 > 충전/대기
//       긴급 : 사람(Visitor)이 LiDAR 기준 emergencyDistance 이내 / 긴급 정지 버튼(latched)
//       주의 : 사람이 cautionDistance 이내로 다가옴 / 시나리오가 주의 상황을 걸었을 때
//       도슨트: 시나리오가 해설 중일 때 (흰색)
//       이동 : 실제로 움직이는 중 (초록)
//   - 로봇 이동 알고리즘(경로 계획·회피)은 다음 단계에서 붙인다. 지금은 수동 조작(방향키)과 시나리오 골격만.
using UnityEngine;

namespace ARILab
{
    public class RobotController : MonoBehaviour
    {
        public enum Activity { Docked, Manual, Docent, Situation }

        [Header("식별")]
        public string robotName = "ARI_1";
        public int robotId = 1;
        public Transform dock;

        [Header("구성 요소 (메뉴 3 이 연결)")]
        public DiffDriveController drive;
        public StatusLed led;
        public ScreenDisplay screen;
        public ARIArmGesture gesture;
        public CollisionMonitor monitor;
        public RangeSensor2D lidar;
        public DepthCameraSensor frontDepth;
        public ScanFusion fusion;
        public VisitorDetector frontDetector;
        public VisitorDetector rearDetector;
        public RobotCameraView cameraView;
        [Tooltip("다음 단계(이동 알고리즘)에서 사용할 내비게이터. 지금은 꺼져 있음")]
        public RouteNavigator nav;

        [Header("배터리 (간이 모델)")]
        [Range(0f, 100f)] public float battery = 100f;
        [Tooltip("1 m 이동당 소모 %")]
        public float drainPerMeter = 0.05f;
        [Tooltip("도크 위에서 초당 충전 %")]
        public float chargePerSecond = 0.5f;

        [Header("안전 LED 판단 (LiDAR, 사람 기준)")]
        [Tooltip("이 거리 안에 사람이 있으면 긴급 (빨강 깜빡임) m")]
        public float emergencyDistance = 0.5f;
        [Tooltip("이 거리 안으로 사람이 다가오면 주의 (주황) m")]
        public float cautionDistance = 1.0f;

        public Activity CurrentActivity { get; set; }
        public bool EmergencyLatched { get; set; }
        /// <summary>false = 로봇이 서서 맞이·해설·배웅 중 → 사람이 가까이 와도 주의/긴급 LED 를 켜지 않음 (DocentTour 가 설정)</summary>
        public bool ProximityAlerts { get; set; } = true;
        /// <summary>시나리오가 거는 LED 요청 (Off = 없음)</summary>
        public StatusLed.State ScenarioLed { get; set; }
        public string StatusLine { get; set; }
        public float NearestPerson { get; private set; } = float.PositiveInfinity;
        public bool IsDocked { get { return dock != null && NavMath.Flat(transform.position - dock.position).magnitude < 0.35f; } }

        float lastOdo;

        void Start()
        {
            if (drive == null) drive = GetComponent<DiffDriveController>();
            if (led == null) led = GetComponent<StatusLed>();
            if (screen == null) screen = GetComponent<ScreenDisplay>();
            if (gesture == null) gesture = GetComponent<ARIArmGesture>();
            if (drive != null) lastOdo = drive.Odometer;
            CurrentActivity = IsDocked ? Activity.Docked : Activity.Manual;
            if (screen != null) screen.ShowPage(TouchPage.Standby(IsDocked ? "충전 중" : "대기 중", "투어 참가자는 라운지 집결 구역으로 모여 주세요", IsDocked ? "대기 · 충전 중" : "대기"));
        }

        void Update()
        {
            UpdateBattery();
            NearestPerson = MeasureNearestPerson();
            if (led != null) led.Set(DecideLed());
        }

        void UpdateBattery()
        {
            if (drive == null) return;
            float d = drive.Odometer - lastOdo;
            lastOdo = drive.Odometer;
            battery = Mathf.Clamp(battery - d * drainPerMeter, 0f, 100f);
            if (IsDocked && Mathf.Abs(drive.CurrentLinear) < 0.01f) battery = Mathf.Min(100f, battery + chargePerSecond * Time.deltaTime);
        }

        /// <summary>LiDAR 가 본 "사람" 중 가장 가까운 거리 (벽은 제외)</summary>
        float MeasureNearestPerson()
        {
            RangeScanSource src = lidar != null ? (RangeScanSource)lidar : fusion;
            if (src == null || !src.Ready) return float.PositiveInfinity;
            return src.MinDynamicRangeInSector(0f, Mathf.PI);
        }

        public StatusLed.State DecideLed()
        {
            bool near = ProximityAlerts;
            if (EmergencyLatched || (near && NearestPerson < emergencyDistance)) return StatusLed.State.Emergency;
            if (ScenarioLed == StatusLed.State.Emergency) return StatusLed.State.Emergency;
            if (ScenarioLed == StatusLed.State.Caution || (near && NearestPerson < cautionDistance)) return StatusLed.State.Caution;
            if (ScenarioLed == StatusLed.State.Docent) return StatusLed.State.Docent;
            bool moving = drive != null && (Mathf.Abs(drive.CurrentLinear) > 0.03f || Mathf.Abs(drive.CurrentAngular) > 0.05f);
            if (moving || ScenarioLed == StatusLed.State.Moving) return StatusLed.State.Moving;
            if (IsDocked) return StatusLed.State.Charging;
            return StatusLed.State.Idle;
        }

        /// <summary>미리보기용 순간 이동 (이동 알고리즘을 붙이기 전 시나리오 확인용)</summary>
        public void TeleportTo(Vector3 position, Quaternion rotation)
        {
            position.y = transform.position.y;
            var rb = GetComponent<Rigidbody>();
            transform.SetPositionAndRotation(position, rotation);
            if (rb != null) { rb.position = position; rb.rotation = rotation; }
        }

        public void ReturnToDock()
        {
            if (dock != null) TeleportTo(dock.position, dock.rotation);
            if (gesture != null) { gesture.Rest(); gesture.ClearLook(); }
            ScenarioLed = StatusLed.State.Off;
            CurrentActivity = Activity.Docked;
        }
    }
}
