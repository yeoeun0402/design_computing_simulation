// ARI Unity Lab - RangeSensor2D: 레이캐스트 2D LiDAR
//   기본값(360°, 높이 0.3 m, 5 m)이면 로봇 중심의 "이상적인 센서".
//   minAngleDeg/maxAngleDeg 와 자기 Transform 의 위치·회전으로 실제 LiDAR 장착을 흉내낼 수 있다.
//   예) YDLIDAR TG15 (아리 자율주행 팩): 베이스 뒤쪽 x −0.40 m, 높이 0.39 m, 뒤를 보게 200° 돌려 장착,
//       시야 −145° ~ +100° → 로봇 기준으로 뒤와 양옆을 보고 정면은 못 본다 (정면은 깊이 카메라 담당).
// 각도 규약: 0 = 센서 정면, + = 왼쪽(반시계), 단위 rad (ROS LaserScan 과 동일)
using UnityEngine;

namespace ARILab
{
    public class RangeSensor2D : RangeScanSource
    {
        [Header("레이")]
        [Tooltip("레이 개수 (360° 에 360 이면 1° 간격)")]
        public int rayCount = 360;
        [Tooltip("센서 자체 기준 시야 시작 각도 (deg, 왼쪽 +)")]
        public float minAngleDeg = -180f;
        [Tooltip("센서 자체 기준 시야 끝 각도 (deg)")]
        public float maxAngleDeg = 180f;
        [Tooltip("센서 오브젝트 위치에서 위로 띄우는 높이 m (ARI_Rig 에 직접 붙였을 때 0.3, 자식 오브젝트면 0)")]
        public float height = 0.3f;
        [Tooltip("장애물로 인식할 레이어 (기본: Obstacle + Visitor)")]
        public LayerMask obstacleMask = ~0;

        [Header("관람객 바운더리")]
        [Tooltip("관람객 레이어. 이 레이어에 맞은 레이는 거리를 visitorExtraClearance 만큼 줄여서 보고한다 → 내비게이션이 사람에게서 벽보다 더 멀리 떨어져 지나감")]
        public LayerMask visitorMask = 0;
        [Tooltip("관람객에게 추가로 유지할 거리 m")]
        public float visitorExtraClearance = 0.5f;

        [Header("현실성")]
        [Tooltip("갱신 주기 Hz (0 = 물리 스텝마다). TG15 는 10 Hz")]
        public float updateHz = 0f;
        [Tooltip("거리 측정 잡음 표준편차 m (0 = 없음)")]
        public float noiseStdDev = 0f;
        public bool drawRays = true;

        float[] sensorAngles;
        float lastRealScan = -10f;

        public Vector3 SensorOrigin { get { return transform.position + Vector3.up * height; } }
        public override Vector3 Origin { get { return SensorOrigin; } }

        Vector3 SensorFlatForward
        {
            get
            {
                Vector3 f = transform.forward;
                f.y = 0f;
                return f.sqrMagnitude > 1e-8f ? f.normalized : Vector3.forward;
            }
        }

        Vector3 SensorDir(float a)
        {
            return Quaternion.AngleAxis(-a * Mathf.Rad2Deg, Vector3.up) * SensorFlatForward;
        }

        void Awake()
        {
            if (visitorMask.value == 0) { int v = LayerMask.NameToLayer("Visitor"); if (v >= 0) visitorMask = 1 << v; }   // 이전 씬 호환
            AllocateRays();
        }

        void AllocateRays()
        {
            rayCount = Mathf.Max(8, rayCount);
            Allocate(rayCount);
            sensorAngles = new float[rayCount];
            float span = (maxAngleDeg - minAngleDeg) * Mathf.Deg2Rad;
            bool full = span >= 2f * Mathf.PI - 1e-3f;
            float step = full ? span / rayCount : span / (rayCount - 1);
            for (int i = 0; i < rayCount; i++)
            {
                sensorAngles[i] = minAngleDeg * Mathf.Deg2Rad + i * step;
                Angles[i] = sensorAngles[i];
                Ranges[i] = maxRange;
                Hit[i] = false;
                Points[i] = SensorOrigin + SensorDir(sensorAngles[i]) * maxRange;
            }
        }

        protected override void DoScan()
        {
            if (sensorAngles == null || sensorAngles.Length != rayCount || Ranges == null || Ranges.Length != rayCount) AllocateRays();
            if (updateHz > 0f && Time.time - lastRealScan < 1f / updateHz) return;
            lastRealScan = Time.time;

            Vector3 o = SensorOrigin;
            for (int i = 0; i < rayCount; i++)
            {
                Vector3 dir = SensorDir(sensorAngles[i]);
                RaycastHit h;
                float r;
                if (Physics.Raycast(o, dir, out h, maxRange, obstacleMask, QueryTriggerInteraction.Ignore))
                {
                    r = h.distance;
                    bool dyn = ((1 << h.collider.gameObject.layer) & visitorMask.value) != 0;
                    Dynamic[i] = dyn;
                    if (dyn) r = Mathf.Max(0.05f, r - visitorExtraClearance);
                    if (noiseStdDev > 0f) r = Mathf.Clamp(r + NavMath.Gaussian() * noiseStdDev, 0.01f, maxRange);
                    Hit[i] = true;
                }
                else
                {
                    r = maxRange;
                    Hit[i] = false;
                    Dynamic[i] = false;
                }
                Points[i] = o + dir * r;
                // 기준 프레임(ARI_Rig)에서 본 방위각과 수평 거리
                Bearing(Points[i], out Angles[i], out Ranges[i]);
            }
        }

        void OnDrawGizmos()
        {
            if (!drawRays || !Application.isPlaying) return;
            DrawScanGizmos(SensorOrigin, Mathf.Max(1, rayCount / 90));
        }
    }
}
