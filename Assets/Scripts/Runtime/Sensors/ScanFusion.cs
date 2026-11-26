// ARI Unity Lab - ScanFusion: 여러 센서의 스캔을 로봇 기준 360° 스캔 하나로 합친다.
//   실제 아리는 정면은 몸통 깊이 카메라(D435i → 레이저스캔 변환), 뒤·옆은 LiDAR(TG15) 가 보고
//   둘을 합친 /scan 으로 장애물을 피한다. 이 컴포넌트가 그 합치기 역할이다.
//   - 각 센서의 끝점(월드 좌표)을 기준 프레임의 방위각 빈(1° 간격)에 넣고, 같은 빈은 가장 가까운 장애물을 택한다
//   - 어느 센서도 못 보는 빈(두 센서 시야 사이의 틈)은 양옆이 모두 장애물이면 보간해서 메운다
using System.Collections.Generic;
using UnityEngine;

namespace ARILab
{
    public class ScanFusion : RangeScanSource
    {
        [Tooltip("합칠 센서들 (예: D435i 깊이 카메라, TG15 LiDAR)")]
        public List<RangeScanSource> sources = new List<RangeScanSource>();
        [Tooltip("360° 를 나누는 빈 개수 (360 = 1° 간격)")]
        public int binCount = 360;
        [Tooltip("센서 시야 사이의 틈이 이 각도(deg) 이하이면 양옆 장애물로 보간")]
        public float fillGapsDeg = 12f;
        public bool drawDebug = false;

        public int CoveredBins { get; private set; }

        bool[] covered;

        protected override void DoScan()
        {
            binCount = Mathf.Max(36, binCount);
            Allocate(binCount);
            if (covered == null || covered.Length != binCount) covered = new bool[binCount];

            float mr = 0f;
            foreach (var s in sources) if (s != null && s.isActiveAndEnabled && s.maxRange > mr) mr = s.maxRange;
            if (mr > 0f) maxRange = mr;

            float step = 2f * Mathf.PI / binCount;
            Vector3 origin = ReferenceOrigin;
            for (int i = 0; i < binCount; i++)
            {
                Angles[i] = -Mathf.PI + (i + 0.5f) * step;
                Ranges[i] = maxRange;
                Hit[i] = false;
                Dynamic[i] = false;
                covered[i] = false;
                Points[i] = origin + DirFromAngle(Angles[i]) * maxRange;
            }

            foreach (var src in sources)
            {
                if (src == null || !src.isActiveAndEnabled) continue;
                src.Scan();
                if (!src.Ready) continue;
                for (int j = 0; j < src.Ranges.Length; j++)
                {
                    float a, d;
                    Bearing(src.Points[j], out a, out d);
                    int b = (int)Mathf.Floor((a + Mathf.PI) / step);
                    b = ((b % binCount) + binCount) % binCount;
                    covered[b] = true;
                    if (src.Hit[j])
                    {
                        if (!Hit[b] || d < Ranges[b]) { Ranges[b] = d; Points[b] = src.Points[j]; Dynamic[b] = src.Dynamic != null && src.Dynamic[j]; }
                        Hit[b] = true;
                    }
                    else if (!Hit[b] && d < Ranges[b])
                    {
                        Ranges[b] = d;          // 여기까지는 비어 있는 것이 확인됨
                        Points[b] = src.Points[j];
                    }
                }
            }

            // 센서 시야 사이의 좁은 틈 메우기
            int maxGap = Mathf.RoundToInt(fillGapsDeg / (step * Mathf.Rad2Deg));
            CoveredBins = 0;
            for (int i = 0; i < binCount; i++)
            {
                if (covered[i]) { CoveredBins++; continue; }
                int left = -1, right = -1, dl = 0, dr = 0;
                for (int k = 1; k <= maxGap && left < 0; k++)
                {
                    int idx = ((i - k) % binCount + binCount) % binCount;
                    if (covered[idx]) { left = idx; dl = k; }
                }
                for (int k = 1; k <= maxGap && right < 0; k++)
                {
                    int idx = (i + k) % binCount;
                    if (covered[idx]) { right = idx; dr = k; }
                }
                if (left >= 0 && right >= 0 && Hit[left] && Hit[right])
                {
                    float t = (float)dl / (dl + dr);
                    Ranges[i] = Mathf.Lerp(Ranges[left], Ranges[right], t);
                    Hit[i] = true;
                    Points[i] = origin + DirFromAngle(Angles[i]) * Ranges[i];
                }
            }
        }

        void OnDrawGizmos()
        {
            if (!drawDebug || !Application.isPlaying) return;
            DrawScanGizmos(ReferenceOrigin + Vector3.up * 0.05f, Mathf.Max(1, binCount / 120));
        }
    }
}
