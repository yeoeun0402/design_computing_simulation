// ARI Unity Lab - DocentRoute: 도슨트 투어 경로점(waypoint)
//   구조:  DocentRoute
//            ├ Leg_01  (집결 → 1번 작품)   ├ WP_00 (구간 시작) ├ WP_01 … (자식 순서 = 지나가는 순서)
//            ├ Leg_02  (1번 → 2번)
//            …
//            └ Leg_08  (7번 → 출구 배웅 지점)
//   - 메뉴 "ARI Lab/6. 도슨트 경로(waypoint) 만들기" 로 Scene 에 저장하면, Scene 뷰에서 WP 오브젝트를 옮겨 경로를 직접 고칠 수 있다.
//   - 저장된 경로가 없으면 Play 때 로봇 지도(GridPlanner.RobotMap, Information 금지, 벽 거리 1.2 m 선호)로 자동 생성한다.
//   - L 키: 경로 선 보이기/숨기기
using System.Collections.Generic;
using UnityEngine;

namespace ARILab
{
    public class DocentRoute : MonoBehaviour
    {
        /// <summary>경로 생성 방식 버전. 2 = 지그재그 정리 + 앞 구간과 겹침·엇갈림 방지. 이보다 낮은 저장 경로는 Play 때 새로 만든다</summary>
        public const int CurrentAlgorithm = 5;   // 3: 모양을 잡은 뒤 경로점을 벽에서 밀어내 벽 거리(기본 3 m) 확보 · 4: 조각상 위치 변경 · 5: 7번 위치·방문 순서 변경(2026-11-05) → 예전 저장 경로 무효
        [Tooltip("이 경로를 만든 방식 버전 (메뉴 6 이 기록)")]
        public int algorithmVersion = 0;
        public float lineWidth = 0.05f;
        public Color lineColor = new Color(0.2f, 0.85f, 1f, 1f);

        public int LegCount { get { return transform.childCount; } }

        public List<Vector3> Leg(int i)
        {
            var list = new List<Vector3>();
            if (i < 0 || i >= transform.childCount) return list;
            var leg = transform.GetChild(i);
            for (int k = 0; k < leg.childCount; k++) list.Add(NavMath.Flat(leg.GetChild(k).position));
            return list;
        }

        public string LegName(int i) { return i >= 0 && i < transform.childCount ? transform.GetChild(i).name : ""; }

        bool lastShow = true;
        void Update()
        {
            bool show = ARINavigator.ShowLines;
            if (show == lastShow) return;
            lastShow = show;
            foreach (var lr in GetComponentsInChildren<LineRenderer>(true)) if (lr.enabled != show) lr.enabled = show;
            foreach (var r in GetComponentsInChildren<MeshRenderer>(true)) if (r.enabled != show) r.enabled = show;
        }

        /// <summary>집결 위치 → 작품 1~N 해설 위치 → 출구 배웅 지점 구간별 경로 (벽 거리 clearance 선호)</summary>
        public static List<List<Vector3>> Compute(GridPlanner map, Vector3 start, List<Exhibit> exhibits, Vector3 exit, float clearance)
        {
            var targets = new List<Vector3>();
            foreach (var ex in exhibits) targets.Add(ex.PresenterPosition);
            return ComputeFromStops(map, start, targets, exit, clearance);
        }

        public static List<List<Vector3>> ComputeFromStops(GridPlanner map, Vector3 start,
            IReadOnlyList<Vector3> stops, Vector3 exit, float clearance)
        {
            var legs = new List<List<Vector3>>();
            Vector3 from = NavMath.Flat(start);
            var targets = new List<Vector3>(stops.Count + 1);
            foreach (var stop in stops) targets.Add(NavMath.Flat(stop));
            targets.Add(NavMath.Flat(exit));
            foreach (var to in targets)
            {
                // 이미 만든 구간 1.3 m 안은 비용 ×3 → 구간끼리 겹치거나 엇갈리지 않게 (구간 시작·끝 1.8 m 는 예외)
                float[] near = legs.Count > 0 ? map.NearPathCost(legs, 1.3f, 2f, from, to, 1.8f) : null;
                // ① 곧고 겹치지 않는 모양 (벽 거리 2 m 기준)  ② 중간 점들을 벽에서 밀어내 clearance(기본 3 m)에 가깝게
                var path = map.PlanClear(from, to, Mathf.Min(clearance, 2f), 4f, near);
                if (path.Count == 0) { Debug.LogWarning("[DocentRoute] 경로를 찾지 못해 직선으로 둠: " + from + " → " + to); path.Add(to); }
                var leg = new List<Vector3> { from };
                leg.AddRange(path);
                if (clearance > 2f) leg = map.PushFromWalls(leg, clearance, 1.8f, 2.0f, 2.5f);
                legs.Add(leg);
                from = to;
            }
            int x = Crossings(legs), n = 0;
            foreach (var l in legs) n += l.Count;
            if (x > 0) Debug.LogWarning("[DocentRoute] 경로 구간끼리 " + x + "곳에서 엇갈립니다. 작품 Exhibit 의 presenterSide(로봇이 서는 쪽)를 바꿔 보세요.");
            else Debug.Log("[DocentRoute] 경로 " + legs.Count + " 구간, 경로점 " + n + "개, 엇갈림 없음 (벽 거리 목표 " + clearance.ToString("F1") + " m)");
            return legs;
        }

        /// <summary>구간끼리 엇갈리는 곳 수 (이웃 구간의 맞닿는 끝점은 제외)</summary>
        public static int Crossings(List<List<Vector3>> legs)
        {
            int count = 0;
            for (int i = 0; i < legs.Count; i++)
                for (int j = i + 1; j < legs.Count; j++)
                {
                    var A = legs[i]; var B = legs[j];
                    for (int a = 0; a + 1 < A.Count; a++)
                        for (int b = 0; b + 1 < B.Count; b++)
                        {
                            if (j == i + 1 && a == A.Count - 2 && b == 0) continue;
                            if (SegmentsCross(A[a], A[a + 1], B[b], B[b + 1])) count++;
                        }
                }
            return count;
        }

        static float Orient(Vector3 a, Vector3 b, Vector3 c) { return (b.x - a.x) * (c.z - a.z) - (b.z - a.z) * (c.x - a.x); }
        static bool SegmentsCross(Vector3 p1, Vector3 p2, Vector3 p3, Vector3 p4)
        {
            float d1 = Orient(p3, p4, p1), d2 = Orient(p3, p4, p2), d3 = Orient(p1, p2, p3), d4 = Orient(p1, p2, p4);
            return d1 * d2 < 0f && d3 * d4 < 0f;
        }

        public static List<string> LegNames(List<Exhibit> exhibits)
        {
            var names = new List<string>();
            string prev = "집결";
            foreach (var ex in exhibits) { names.Add(prev + " → " + ex.order + ". " + ex.titleKo); prev = ex.order + "번"; }
            names.Add(prev + " → 출구 배웅");
            return names;
        }

        public static DocentRoute CreateObject(string rootName, List<List<Vector3>> legs, List<string> names)
        {
            var root = new GameObject(rootName);
            var route = root.AddComponent<DocentRoute>();
            route.algorithmVersion = CurrentAlgorithm;
            var mat = ARIMaterials.Unlit(route.lineColor);
            mat.name = "ARI_DocentRoute";
            for (int i = 0; i < legs.Count; i++)
            {
                var leg = new GameObject("Leg_" + (i + 1).ToString("00") + "  " + (i < names.Count ? names[i] : ""));
                leg.transform.SetParent(root.transform, false);
                for (int k = 0; k < legs[i].Count; k++)
                {
                    var wp = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    wp.name = "WP_" + k.ToString("00");
                    var col = wp.GetComponent<Collider>();
                    if (col != null) { if (Application.isPlaying) Object.Destroy(col); else Object.DestroyImmediate(col); }
                    wp.transform.SetParent(leg.transform, false);
                    wp.transform.position = legs[i][k] + Vector3.up * 0.015f;
                    wp.transform.localScale = new Vector3(0.22f, 0.01f, 0.22f);
                    wp.GetComponent<MeshRenderer>().sharedMaterial = mat;
                    wp.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
                var lr = leg.AddComponent<LineRenderer>();
                lr.useWorldSpace = true; lr.widthMultiplier = route.lineWidth; lr.sharedMaterial = mat;
                lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; lr.receiveShadows = false;
                lr.positionCount = legs[i].Count;
                for (int k = 0; k < legs[i].Count; k++) lr.SetPosition(k, legs[i][k] + Vector3.up * 0.03f);
                leg.AddComponent<DocentRouteLeg>();
            }
            return route;
        }

        void OnDrawGizmos()
        {
            Gizmos.color = lineColor;
            for (int i = 0; i < transform.childCount; i++)
            {
                var leg = transform.GetChild(i);
                for (int k = 1; k < leg.childCount; k++) Gizmos.DrawLine(leg.GetChild(k - 1).position + Vector3.up * 0.05f, leg.GetChild(k).position + Vector3.up * 0.05f);
            }
        }
    }
}
