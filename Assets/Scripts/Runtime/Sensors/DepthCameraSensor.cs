// ARI Unity Lab - DepthCameraSensor: 카메라 정면 (아리 몸통 앞 Intel RealSense D435i) 깊이 모델
//   카메라 시야(가로 87°, 세로 58°) 안에 레이를 격자로 쏘아 깊이 영상(rows x columns)을 만들고,
//   실제 아리가 하는 것처럼(depthimage_to_laserscan) 각 열에서 가장 가까운 장애물을 골라 2D 스캔으로 바꾼다.
//   바닥에 맞은 점(높이 < floorClearance)은 장애물이 아니므로 버린다. 아리의 이 카메라는 아래로 42.5° 기울어져
//   있어서 맨 윗줄 레이도 약 4 m 앞에서 바닥에 닿는다 → 정면 탐지 거리가 약 4 m 로 제한된다.
// 이 오브젝트의 Transform = 카메라 자세 (z = 광축, y = 위). torso_front_camera_link 의 자식으로 붙인다.
using UnityEngine;

namespace ARILab
{
    public class DepthCameraSensor : RangeScanSource
    {
        [Header("Intel RealSense D435i 깊이 카메라 (레이캐스트 근사)")]
        [Tooltip("가로 시야 deg (D435 깊이: 87°)")]
        public float hfovDeg = 87f;
        [Tooltip("세로 시야 deg (D435 깊이: 58°)")]
        public float vfovDeg = 58f;
        [Tooltip("깊이 영상 가로 해상도 (= 스캔의 빈 개수)")]
        public int columns = 64;
        [Tooltip("깊이 영상 세로 해상도")]
        public int rows = 16;
        [Tooltip("최소 측정 거리 m (D435: 0.3 m). 이보다 가까우면 측정 불가")]
        public float minDepth = 0.3f;
        [Tooltip("갱신 주기 Hz")]
        public float updateHz = 20f;
        [Tooltip("이 높이(m) 아래의 점은 바닥으로 보고 장애물에서 제외")]
        public float floorClearance = 0.08f;
        public LayerMask obstacleMask = ~0;
        [Tooltip("관람객 레이어 (동적 장애물 표시용)")]
        public LayerMask visitorMask = 0;
        public bool drawDebug = true;

        /// <summary>깊이 영상 (row-major, 왼쪽 위부터). 0 = 너무 가까움, maxRange = 아무것도 없음</summary>
        [HideInInspector] public float[] Depth;
        public Texture2D DepthTexture { get; private set; }
        public int ObstacleColumns { get; private set; }
        public float NearestObstacle { get; private set; }

        float lastRealScan = -10f;
        float[] freeDist;
        Color32[] pixels;

        void Awake()
        {
            if (maxRange <= 0f) maxRange = 6f;
            if (visitorMask.value == 0) { int v = LayerMask.NameToLayer("Visitor"); if (v >= 0) visitorMask = 1 << v; }   // 이전 씬 호환
            Setup();
        }

        void Setup()
        {
            columns = Mathf.Max(4, columns);
            rows = Mathf.Max(2, rows);
            Allocate(columns);
            Depth = new float[rows * columns];
            freeDist = new float[columns];
            if (DepthTexture == null || DepthTexture.width != columns || DepthTexture.height != rows)
            {
                DepthTexture = new Texture2D(columns, rows, TextureFormat.RGB24, false);
                DepthTexture.filterMode = FilterMode.Point;
                pixels = new Color32[columns * rows];
            }
            float half = hfovDeg * 0.5f * Mathf.Deg2Rad;
            float binW = 2f * half / columns;
            for (int c = 0; c < columns; c++)
            {
                Angles[c] = -half + (c + 0.5f) * binW;
                Ranges[c] = maxRange;
                Hit[c] = false;
                Points[c] = ReferenceOrigin + DirFromAngle(Angles[c]) * maxRange;
            }
        }

        protected override void DoScan()
        {
            if (Depth == null || Depth.Length != rows * columns || Ranges == null || Ranges.Length != columns) Setup();
            if (updateHz > 0f && Time.time - lastRealScan < 1f / updateHz) return;
            lastRealScan = Time.time;

            float half = hfovDeg * 0.5f * Mathf.Deg2Rad;
            float binW = 2f * half / columns;
            for (int c = 0; c < columns; c++)
            {
                Angles[c] = -half + (c + 0.5f) * binW;
                Ranges[c] = maxRange;
                Hit[c] = false;
                Dynamic[c] = false;
                freeDist[c] = 0f;
            }

            Vector3 o = transform.position;
            NearestObstacle = float.PositiveInfinity;
            for (int r = 0; r < rows; r++)
            {
                float el = (vfovDeg * 0.5f - (r + 0.5f) * vfovDeg / rows) * Mathf.Deg2Rad;   // 윗줄이 +
                float ce = Mathf.Cos(el), se = Mathf.Sin(el);
                for (int c = 0; c < columns; c++)
                {
                    float az = (hfovDeg * 0.5f - (c + 0.5f) * hfovDeg / columns) * Mathf.Deg2Rad; // 영상 왼쪽 열이 +
                    Vector3 dirLocal = new Vector3(-Mathf.Sin(az) * ce, se, Mathf.Cos(az) * ce);
                    Vector3 dir = transform.TransformDirection(dirLocal);
                    RaycastHit h;
                    int idx = r * columns + c;
                    if (Physics.Raycast(o, dir, out h, maxRange, obstacleMask, QueryTriggerInteraction.Ignore))
                    {
                        float d = h.distance;
                        Depth[idx] = d < minDepth ? 0f : d;
                        float ang, dist;
                        Bearing(h.point, out ang, out dist);
                        int bin = Mathf.Clamp((int)((ang + half) / binW), 0, columns - 1);
                        if (h.point.y > floorClearance)
                        {
                            if (d >= minDepth && dist < Ranges[bin])
                            {
                                Ranges[bin] = dist;
                                Points[bin] = h.point;
                                Hit[bin] = true;
                                Dynamic[bin] = ((1 << h.collider.gameObject.layer) & visitorMask.value) != 0;
                                if (dist < NearestObstacle) NearestObstacle = dist;
                            }
                        }
                        else if (dist > freeDist[bin]) freeDist[bin] = dist;   // 바닥: 여기까지는 비어 있음
                    }
                    else
                    {
                        Depth[idx] = maxRange;
                        int cbin = columns - 1 - c;   // 영상 열 c 의 방위각에 해당하는 빈
                        if (maxRange > freeDist[cbin]) freeDist[cbin] = maxRange;
                    }
                }
            }

            ObstacleColumns = 0;
            for (int c = 0; c < columns; c++)
            {
                if (Hit[c]) { ObstacleColumns++; continue; }
                // 장애물이 없는 열: 바닥이 보인 거리까지만 "빈 공간"으로 보고
                float f = freeDist[c] > 0f ? freeDist[c] : maxRange;
                Ranges[c] = f;
                Points[c] = ReferenceOrigin + DirFromAngle(Angles[c]) * f;
            }
            UpdateTexture();
        }

        void UpdateTexture()
        {
            if (DepthTexture == null || pixels == null) return;
            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < columns; c++)
                {
                    float d = Depth[r * columns + c];
                    byte v;
                    if (d <= 0f) v = 0;                                   // 측정 불가 (너무 가까움)
                    else v = (byte)(255f * Mathf.Clamp01(1f - d / maxRange));   // 가까울수록 밝게
                    // Texture2D 는 아래쪽 행이 0 이므로 뒤집어서 넣는다
                    pixels[(rows - 1 - r) * columns + c] = new Color32(v, v, v, 255);
                }
            }
            DepthTexture.SetPixels32(pixels);
            DepthTexture.Apply(false);
        }

        void OnDestroy()
        {
            if (DepthTexture != null) Destroy(DepthTexture);
        }

        void OnDrawGizmos()
        {
            if (!drawDebug) return;
            // 시야 피라미드
            Gizmos.color = new Color(0.2f, 0.6f, 1f, 0.6f);
            float hh = hfovDeg * 0.5f * Mathf.Deg2Rad, hv = vfovDeg * 0.5f * Mathf.Deg2Rad;
            float L = Mathf.Min(maxRange, 2f);
            Vector3[] corners = new Vector3[4];
            int k = 0;
            foreach (float sa in new[] { -1f, 1f })
                foreach (float se in new[] { -1f, 1f })
                {
                    Vector3 dl = new Vector3(-Mathf.Sin(sa * hh) * Mathf.Cos(se * hv), Mathf.Sin(se * hv), Mathf.Cos(sa * hh) * Mathf.Cos(se * hv));
                    corners[k++] = transform.position + transform.TransformDirection(dl) * L;
                    Gizmos.DrawLine(transform.position, corners[k - 1]);
                }
            Gizmos.DrawLine(corners[0], corners[1]); Gizmos.DrawLine(corners[1], corners[3]);
            Gizmos.DrawLine(corners[3], corners[2]); Gizmos.DrawLine(corners[2], corners[0]);
            if (Application.isPlaying && Ready)
            {
                for (int c = 0; c < Ranges.Length; c++)
                {
                    if (!Hit[c]) continue;
                    Gizmos.color = new Color(1f, 0.5f, 0.1f, 0.9f);
                    Gizmos.DrawSphere(Points[c], 0.06f);
                }
            }
        }
    }
}
