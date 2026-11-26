// ARI Unity Lab - RangeScanSource: 2D 거리 스캔(ROS 의 LaserScan 에 해당)을 내는 센서의 공통 부모 클래스
//   RangeSensor2D     : 레이캐스트 LiDAR (이상적 360° 센서, 또는 TG15 처럼 시야가 제한된 LiDAR)
//   DepthCameraSensor : 깊이 카메라(D435i) → 깊이 영상을 2D 스캔으로 변환
//   ScanFusion        : 여러 센서의 스캔을 하나의 360° 스캔으로 합침
// 모든 스캔은 reference(보통 ARI_Rig) 기준의 평면 좌표로 표현된다.
//   Angles[i] = 기준 정면에서 잰 방위각 (rad, 왼쪽 = +, ROS 규약)
//   Ranges[i] = 기준점에서 끝점까지의 수평 거리 (m)
//   Hit[i]    = 장애물에 맞았는지
//   Points[i] = 끝점의 월드 좌표 (맞았으면 충돌점, 아니면 최대 거리 지점)
using UnityEngine;

namespace ARILab
{
    public abstract class RangeScanSource : MonoBehaviour
    {
        [Tooltip("스캔을 표현할 기준 좌표계. 비우면 자기 자신. 보통 ARI_Rig")]
        public Transform reference;
        [Tooltip("최대 측정 거리 m")]
        public float maxRange = 5f;
        [Tooltip("HUD 에 표시할 이름")]
        public string displayName = "scan";

        [HideInInspector] public float[] Ranges;
        [HideInInspector] public float[] Angles;
        [HideInInspector] public bool[] Hit;
        [HideInInspector] public Vector3[] Points;
        /// <summary>맞은 것이 동적 장애물(관람객, Visitor 레이어)인지. 로컬 회피(APF)는 이 점들만 쓴다</summary>
        [HideInInspector] public bool[] Dynamic;

        float lastScanTime = -1f;

        public Transform Reference { get { return reference != null ? reference : transform; } }

        /// <summary>기준점 (바닥 높이로 투영)</summary>
        public Vector3 ReferenceOrigin
        {
            get { Vector3 p = Reference.position; p.y = 0f; return p; }
        }

        /// <summary>기즈모를 그릴 때 쓰는 센서 원점</summary>
        public virtual Vector3 Origin { get { return transform.position; } }

        public Vector3 FlatForward
        {
            get
            {
                Vector3 f = Reference.forward;
                f.y = 0f;
                return f.sqrMagnitude > 1e-8f ? f.normalized : Vector3.forward;
            }
        }

        /// <summary>기준 정면에서 각도 a(rad, 왼쪽 +) 방향의 월드 단위 벡터</summary>
        public Vector3 DirFromAngle(float a)
        {
            return Quaternion.AngleAxis(-a * Mathf.Rad2Deg, Vector3.up) * FlatForward;
        }

        /// <summary>월드 점 p 의 기준 프레임 방위각(rad, 왼쪽 +)과 수평 거리</summary>
        public void Bearing(Vector3 p, out float angle, out float dist)
        {
            Vector3 v = p - Reference.position;
            v.y = 0f;
            dist = v.magnitude;
            angle = dist > 1e-6f ? -Vector3.SignedAngle(FlatForward, v, Vector3.up) * Mathf.Deg2Rad : 0f;
        }

        public bool Ready { get { return Ranges != null && Ranges.Length > 0; } }

        /// <summary>센서 값을 갱신한다. 같은 시각(프레임)에 두 번 불리면 두 번째는 건너뛴다.</summary>
        public void Scan()
        {
            if (lastScanTime == Time.time) return;   // 같은 물리 스텝/프레임이면 건너뜀
            lastScanTime = Time.time;
            DoScan();
        }

        protected abstract void DoScan();

        /// <summary>center ± halfAngle (rad) 범위 안에서 장애물까지의 최소 거리. 없으면 +Infinity</summary>
        public float MinRangeInSector(float center, float halfAngle)
        {
            float m = float.PositiveInfinity;
            if (!Ready) return m;
            for (int i = 0; i < Ranges.Length; i++)
            {
                if (!Hit[i]) continue;
                if (Mathf.Abs(NavMath.WrapPi(Angles[i] - center)) <= halfAngle && Ranges[i] < m) m = Ranges[i];
            }
            return m;
        }

        public int HitCount
        {
            get
            {
                int n = 0;
                if (!Ready) return 0;
                for (int i = 0; i < Hit.Length; i++) if (Hit[i]) n++;
                return n;
            }
        }

        public float MinRange { get { return MinRangeInSector(0f, Mathf.PI); } }

        protected void Allocate(int n)
        {
            if (Ranges != null && Ranges.Length == n) return;
            Ranges = new float[n];
            Angles = new float[n];
            Hit = new bool[n];
            Points = new Vector3[n];
            Dynamic = new bool[n];
        }

        /// <summary>center ± halfAngle 안의 동적 장애물(관람객)까지 최소 거리. 없으면 +Infinity</summary>
        public float MinDynamicRangeInSector(float center, float halfAngle)
        {
            float m = float.PositiveInfinity;
            if (!Ready || Dynamic == null) return m;
            for (int i = 0; i < Ranges.Length; i++)
            {
                if (!Hit[i] || !Dynamic[i]) continue;
                if (Mathf.Abs(NavMath.WrapPi(Angles[i] - center)) <= halfAngle && Ranges[i] < m) m = Ranges[i];
            }
            return m;
        }

        /// <summary>디버그용: 맞은 레이는 빨강, 빈 레이는 연두</summary>
        protected void DrawScanGizmos(Vector3 from, int stride)
        {
            if (!Ready) return;
            for (int i = 0; i < Ranges.Length; i += Mathf.Max(1, stride))
            {
                Gizmos.color = Hit[i] ? new Color(1f, 0.2f, 0.2f, 0.8f) : new Color(0.2f, 1f, 0.2f, 0.2f);
                Gizmos.DrawLine(from, Points[i]);
            }
        }
    }
}
