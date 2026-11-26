// ARI Unity Lab - GridPlanner: 정적 지도 위 전역 경로 계획 (격자 A*)  (2026-11 개편)
//   씬의 정적 장애물(Obstacle·KeepOut 레이어: 벽·가벽·다이·작품 보호 구역)만 보고, 관람객(Visitor)은 보지 않는다.
//   격자 셀마다 Physics.CheckSphere(반지름 = inflateRadius) 로 막힘 여부를 미리 구해 둔다.
//   추가 기능
//     - forbiddenAreas : 지도에서 통째로 막을 사각형 (로봇용 지도 = Information 구역 금지)
//     - 벽 거리 지도   : 각 셀에서 가장 가까운 장애물까지 거리(m). PlanClear() 는 desiredClearance 보다 가까운 셀에 비용을 더해
//                        가능하면 벽에서 1~1.5 m 떨어진 길을 고르고, 문처럼 좁은 곳만 가까이 지나간다.
//     - A* 는 이진 힙 사용 (관람객 여러 명이 동시에 길을 찾아도 끊기지 않게)
//   경로는 8방향 A* 뒤 시야선(line of sight) 검사로 불필요한 꺾임을 없앤다 (벽 거리 기준도 함께 지킴).
using System.Collections.Generic;
using UnityEngine;

namespace ARILab
{
    public class GridPlanner : MonoBehaviour
    {
        [Header("지도 범위 (월드 x, z)")]
        public Vector2 origin = Vector2.zero;
        public Vector2 size = new Vector2(66.5f, 34.1f);
        [Tooltip("셀 크기 m")]
        public float cellSize = 0.5f;
        [Tooltip("장애물 팽창 반경 m (로봇 반폭 + 여유)")]
        public float inflateRadius = 0.45f;
        [Tooltip("검사 높이 m (LiDAR 높이 근처)")]
        public float checkHeight = 0.4f;
        [Tooltip("정적 장애물 레이어 (Obstacle 만, Visitor 제외)")]
        public LayerMask staticMask = ~0;
        [Tooltip("지도에서 통째로 막을 영역 (x, z 사각형). 로봇 지도 = Information 구역")]
        public List<Rect> forbiddenAreas = new List<Rect>();
        public bool drawBlocked = false;

        public bool Built { get; private set; }
        public int Cols { get; private set; }
        public int Rows { get; private set; }

        bool[] blocked;
        float[] clear;   // 셀 중심에서 가장 가까운 장애물까지 거리 m (근사)

        public static GridPlanner Instance { get; private set; }

        void Awake() { if (Instance == null) Instance = this; }
        void OnDestroy() { if (Instance == this) Instance = null; }
        void Start() { if (!Built) Build(); }   // 작품 바운더리 등 Awake 에서 만들어지는 콜라이더까지 포함

        public void Build()
        {
            Physics.SyncTransforms();
            Cols = Mathf.Max(2, Mathf.CeilToInt(size.x / cellSize));
            Rows = Mathf.Max(2, Mathf.CeilToInt(size.y / cellSize));
            blocked = new bool[Cols * Rows];
            int n = 0;
            for (int r = 0; r < Rows; r++)
                for (int c = 0; c < Cols; c++)
                {
                    Vector3 p = CellCenter(c, r);
                    bool b = InForbidden(p);
                    if (!b) { p.y = checkHeight; b = Physics.CheckSphere(p, inflateRadius, staticMask, QueryTriggerInteraction.Ignore); }
                    blocked[r * Cols + c] = b;
                    if (b) n++;
                }
            BuildClearance();
            Built = true;
            Debug.Log("[GridPlanner] " + name + " " + Cols + " x " + Rows + " 셀, 막힘 " + n + (forbiddenAreas.Count > 0 ? " (금지 구역 " + forbiddenAreas.Count + ")" : ""));
        }

        bool InForbidden(Vector3 p)
        {
            foreach (var a in forbiddenAreas) if (p.x >= a.xMin && p.x <= a.xMax && p.z >= a.yMin && p.z <= a.yMax) return true;
            return false;
        }

        /// <summary>2-pass 거리 변환 (chamfer). 막힌 셀까지 거리 + 팽창 반경 ≈ 실제 장애물까지 거리</summary>
        void BuildClearance()
        {
            int N = Cols * Rows;
            var d = new float[N];
            const float INF = 1e6f;
            for (int i = 0; i < N; i++) d[i] = blocked[i] ? 0f : INF;
            float a = 1f, b = 1.41421f;
            for (int r = 0; r < Rows; r++)
                for (int c = 0; c < Cols; c++)
                {
                    int i = r * Cols + c; float v = d[i];
                    if (v == 0f) continue;
                    if (c > 0) v = Mathf.Min(v, d[i - 1] + a);
                    if (r > 0)
                    {
                        v = Mathf.Min(v, d[i - Cols] + a);
                        if (c > 0) v = Mathf.Min(v, d[i - Cols - 1] + b);
                        if (c < Cols - 1) v = Mathf.Min(v, d[i - Cols + 1] + b);
                    }
                    d[i] = v;
                }
            for (int r = Rows - 1; r >= 0; r--)
                for (int c = Cols - 1; c >= 0; c--)
                {
                    int i = r * Cols + c; float v = d[i];
                    if (v == 0f) continue;
                    if (c < Cols - 1) v = Mathf.Min(v, d[i + 1] + a);
                    if (r < Rows - 1)
                    {
                        v = Mathf.Min(v, d[i + Cols] + a);
                        if (c < Cols - 1) v = Mathf.Min(v, d[i + Cols + 1] + b);
                        if (c > 0) v = Mathf.Min(v, d[i + Cols - 1] + b);
                    }
                    d[i] = v;
                }
            clear = new float[N];
            for (int i = 0; i < N; i++) clear[i] = blocked[i] ? 0f : Mathf.Min(50f, d[i] * cellSize - cellSize * 0.5f + inflateRadius);
        }

        public Vector3 CellCenter(int c, int r)
        {
            return new Vector3(origin.x + (c + 0.5f) * cellSize, 0f, origin.y + (r + 0.5f) * cellSize);
        }

        public bool ToCell(Vector3 p, out int c, out int r)
        {
            c = Mathf.FloorToInt((p.x - origin.x) / cellSize);
            r = Mathf.FloorToInt((p.z - origin.y) / cellSize);
            return c >= 0 && r >= 0 && c < Cols && r < Rows;
        }

        public bool IsBlocked(int c, int r)
        {
            if (c < 0 || r < 0 || c >= Cols || r >= Rows) return true;
            return blocked[r * Cols + c];
        }

        public bool IsBlocked(Vector3 p)
        {
            if (!Built) Build();
            int c, r;
            return !ToCell(p, out c, out r) || IsBlocked(c, r);
        }

        /// <summary>점 p 에서 가장 가까운 정적 장애물까지 거리 (m, 근사)</summary>
        public float ClearanceAt(Vector3 p)
        {
            if (!Built) Build();
            int c, r;
            if (!ToCell(p, out c, out r)) return 0f;
            return clear[r * Cols + c];
        }

        /// <summary>막힌 셀이면 가장 가까운 빈 셀로 옮긴다</summary>
        bool NearestFree(int c, int r, out int fc, out int fr)
        {
            fc = c; fr = r;
            if (!IsBlocked(c, r)) return true;
            for (int rad = 1; rad <= 8; rad++)
                for (int dr = -rad; dr <= rad; dr++)
                    for (int dc = -rad; dc <= rad; dc++)
                    {
                        if (Mathf.Abs(dr) != rad && Mathf.Abs(dc) != rad) continue;
                        if (!IsBlocked(c + dc, r + dr)) { fc = c + dc; fr = r + dr; return true; }
                    }
            return false;
        }

        /// <summary>막힌 점이면 가장 가까운 빈 칸의 중심 (월드)</summary>
        public Vector3 NearestFreePoint(Vector3 p)
        {
            if (!Built) Build();
            int c, r, fc, fr;
            if (!ToCell(p, out c, out r)) return p;
            if (!IsBlocked(c, r)) return p;
            return NearestFree(c, r, out fc, out fr) ? CellCenter(fc, fr) : p;
        }

        /// <summary>from → to 전역 경로 (월드 점 목록, from 제외 to 포함). 실패하면 빈 목록</summary>
        public List<Vector3> Plan(Vector3 from, Vector3 to) { return PlanClear(from, to, 0f, 0f); }

        /// <summary>
        /// 벽 거리를 고려한 경로. desiredClearance(m) 보다 벽에 가까운 셀은 (부족한 비율² × clearanceWeight) 만큼 비용을 더한다.
        /// 넓은 곳에서는 벽에서 떨어져 가고, 문처럼 좁은 곳은 그래도 지나간다.
        /// </summary>
        public List<Vector3> PlanClear(Vector3 from, Vector3 to, float desiredClearance, float clearanceWeight) { return PlanClear(from, to, desiredClearance, clearanceWeight, null); }

        /// <summary>extraCost[셀] 만큼 이동 비용을 더 곱함 (예: 이미 만든 경로 근처 → 경로끼리 겹치거나 엇갈리지 않게)</summary>
        public List<Vector3> PlanClear(Vector3 from, Vector3 to, float desiredClearance, float clearanceWeight, float[] extraCost)
        {
            var result = new List<Vector3>();
            if (!Built) Build();
            int sc, sr, gc, gr;
            if (!ToCell(from, out sc, out sr) || !ToCell(to, out gc, out gr)) return result;
            if (!NearestFree(sc, sr, out sc, out sr) || !NearestFree(gc, gr, out gc, out gr)) return result;

            int N = Cols * Rows;
            var g = new float[N]; var parent = new int[N]; var closed = new bool[N];
            for (int i = 0; i < N; i++) { g[i] = float.PositiveInfinity; parent[i] = -1; }
            int start = sr * Cols + sc, goal = gr * Cols + gc;
            g[start] = 0f;
            var heap = new MinHeap(256);
            heap.Push(start, H(sc, sr, gc, gr));
            int[] dc8 = { 1, -1, 0, 0, 1, 1, -1, -1 };
            int[] dr8 = { 0, 0, 1, -1, 1, -1, 1, -1 };
            bool found = false;
            while (heap.Count > 0)
            {
                int cur = heap.Pop();
                if (closed[cur]) continue;
                if (cur == goal) { found = true; break; }
                closed[cur] = true;
                int cc = cur % Cols, cr = cur / Cols;
                for (int k = 0; k < 8; k++)
                {
                    int nc = cc + dc8[k], nr = cr + dr8[k];
                    if (IsBlocked(nc, nr)) continue;
                    if (k >= 4 && (IsBlocked(cc + dc8[k], cr) || IsBlocked(cc, cr + dr8[k]))) continue;   // 모서리 끼어 지나가기 금지
                    int ni = nr * Cols + nc;
                    if (closed[ni]) continue;
                    float step = k < 4 ? 1f : 1.41421f;
                    if (desiredClearance > 0f && clearanceWeight > 0f)
                    {
                        float lack = Mathf.Clamp01((desiredClearance - clear[ni]) / desiredClearance);
                        step *= 1f + clearanceWeight * lack * lack;
                    }
                    if (extraCost != null) step *= 1f + extraCost[ni];
                    float ng = g[cur] + step;
                    if (ng < g[ni])
                    {
                        g[ni] = ng; parent[ni] = cur;
                        heap.Push(ni, ng + H(nc, nr, gc, gr));
                    }
                }
            }
            if (!found) return result;

            var cells = new List<int>();
            for (int i = goal; i != -1; i = parent[i]) cells.Add(i);
            cells.Reverse();
            // 시야선 단순화 (벽 거리: 원래 경로가 지키던 만큼은 지킴)
            int a = 0;
            while (a < cells.Count - 1)
            {
                int b = cells.Count - 1;
                while (b > a + 1 && !LineOk(cells, a, b, desiredClearance)) b--;
                result.Add(CellCenter(cells[b] % Cols, cells[b] / Cols));
                a = b;
            }
            if (result.Count > 0) result[result.Count - 1] = new Vector3(to.x, 0f, to.z);   // 마지막은 정확한 목표점
            return result;
        }

        bool LineOk(List<int> cells, int a, int b, float desired)
        {
            float need = -1f;
            if (desired > 0f)
            {
                float m = float.PositiveInfinity;
                for (int i = a; i <= b; i++) m = Mathf.Min(m, clear[cells[i]]);
                // 원래 경로가 지키던 벽 거리에서 0.3 m 까지만 양보 (지그재그 없이 곧게), 단 0.9 m 아래로는 안 내려감
                need = Mathf.Max(Mathf.Min(desired, m) - 0.3f, Mathf.Min(m, 0.9f));
            }
            return LineFree(cells[a], cells[b], need);
        }

        static float H(int c, int r, int gc, int gr)
        {
            int dx = Mathf.Abs(c - gc), dy = Mathf.Abs(r - gr);
            return (dx + dy) + (1.41421f - 2f) * Mathf.Min(dx, dy);
        }

        bool CellOk(int c, int r, float need)
        {
            if (IsBlocked(c, r)) return false;
            return need <= 0f || clear[r * Cols + c] >= need;
        }

        bool LineFree(int ia, int ib, float need)
        {
            int c0 = ia % Cols, r0 = ia / Cols, c1 = ib % Cols, r1 = ib / Cols;
            int dx = Mathf.Abs(c1 - c0), dy = Mathf.Abs(r1 - r0);
            int sx = c0 < c1 ? 1 : -1, sy = r0 < r1 ? 1 : -1;
            int err = dx - dy, c = c0, r = r0;
            int guard = 0;
            while (guard++ < 10000)
            {
                if (!CellOk(c, r, need)) return false;
                if (c == c1 && r == r1) return true;
                int e2 = 2 * err;
                bool stepX = e2 > -dy, stepY = e2 < dx;
                if (stepX && stepY)
                {
                    // 대각 한 칸: 양옆 직교 셀이 모두 비어 있어야 모서리를 스치지 않음
                    if (!CellOk(c + sx, r, need) || !CellOk(c, r + sy, need)) return false;
                }
                if (stepX) { err -= dy; c += sx; }
                if (stepY) { err += dx; r += sy; }
            }
            return false;
        }

        /// <summary>이미 만든 경로들(polylines) 근처 radius 안 셀에 cost 를 준 배열. free 점들 주변 freeRadius 는 0 (구간 시작·끝은 겹칠 수밖에 없음)</summary>
        public float[] NearPathCost(List<List<Vector3>> paths, float radius, float cost, Vector3 freeA, Vector3 freeB, float freeRadius)
        {
            if (!Built) Build();
            var m = new float[Cols * Rows];
            if (paths == null) return m;
            foreach (var L in paths)
                for (int k = 0; k + 1 < L.Count; k++)
                {
                    Vector3 a = NavMath.Flat(L[k]), b = NavMath.Flat(L[k + 1]);
                    int c0, r0, c1, r1;
                    ToCell(Vector3.Min(a, b) - new Vector3(radius, 0f, radius), out c0, out r0);
                    ToCell(Vector3.Max(a, b) + new Vector3(radius, 0f, radius), out c1, out r1);
                    c0 = Mathf.Clamp(c0, 0, Cols - 1); c1 = Mathf.Clamp(c1, 0, Cols - 1); r0 = Mathf.Clamp(r0, 0, Rows - 1); r1 = Mathf.Clamp(r1, 0, Rows - 1);
                    Vector3 ab = b - a; float len2 = Mathf.Max(ab.sqrMagnitude, 1e-6f);
                    for (int r = r0; r <= r1; r++)
                        for (int c = c0; c <= c1; c++)
                        {
                            Vector3 p = CellCenter(c, r);
                            float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / len2);
                            if ((p - (a + ab * t)).magnitude < radius) m[r * Cols + c] = cost;
                        }
                }
            for (int r = 0; r < Rows; r++)
                for (int c = 0; c < Cols; c++)
                {
                    Vector3 p = CellCenter(c, r);
                    if ((p - NavMath.Flat(freeA)).magnitude < freeRadius || (p - NavMath.Flat(freeB)).magnitude < freeRadius) m[r * Cols + c] = 0f;
                }
            return m;
        }

        // ------------------------------------------------------------ 경로점을 벽에서 밀어내기
        /// <summary>
        /// 이미 만든 경로(첫 점·끝 점 고정)의 중간 점들을 벽 거리 지도의 오르막 방향으로 조금씩 옮겨 desired(m)에 가깝게 한다.
        /// 긴 구간은 spacing 마다 점을 넣어 함께 밀고, 끝에서 endExclusion 안(작품 앞 접근)은 그대로 둔다.
        /// 원래 자리에서 maxMove 이상은 옮기지 않으며, 옮긴 뒤 벽 거리를 잃지 않는 점은 다시 지워 곧게 만든다.
        /// </summary>
        public List<Vector3> PushFromWalls(List<Vector3> leg, float desired, float maxMove, float endExclusion, float spacing)
        {
            if (!Built) Build();
            if (leg == null || leg.Count < 2) return leg;
            Vector3 s = NavMath.Flat(leg[0]), e = NavMath.Flat(leg[leg.Count - 1]);
            var D = new List<Vector3> { s };
            for (int k = 0; k + 1 < leg.Count; k++)
            {
                Vector3 a = NavMath.Flat(leg[k]), b = NavMath.Flat(leg[k + 1]);
                int n = Mathf.FloorToInt((b - a).magnitude / spacing);
                for (int j = 1; j <= n; j++) D.Add(a + (b - a) * j / (n + 1));
                D.Add(b);
            }
            var orig = new List<Vector3>(D);
            Vector3 dx = new Vector3(0.3f, 0f, 0f), dz = new Vector3(0f, 0f, 0.3f);
            for (int it = 0; it < 40; it++)
                for (int i = 1; i < D.Count - 1; i++)
                {
                    Vector3 p = D[i];
                    if ((p - s).magnitude < endExclusion || (p - e).magnitude < endExclusion) continue;
                    if (ClearanceAt(p) >= desired) continue;
                    Vector3 g = new Vector3(ClearanceAt(p + dx) - ClearanceAt(p - dx), 0f, ClearanceAt(p + dz) - ClearanceAt(p - dz));
                    if (g.sqrMagnitude < 1e-8f) continue;
                    Vector3 q = p + g.normalized * 0.15f;
                    if ((q - orig[i]).magnitude > maxMove) continue;
                    if (BodyOk(D[i - 1], q) && BodyOk(q, D[i + 1])) D[i] = q;
                }
            bool changed = true;
            int guard = 0;
            while (changed && guard++ < 500)
            {
                changed = false;
                for (int i = 1; i < D.Count - 1; i++)
                {
                    Vector3 a = D[i - 1], b = D[i], c = D[i + 1];
                    float keep = Mathf.Min(SegMinClear(a, b, s, e, endExclusion), SegMinClear(b, c, s, e, endExclusion));
                    if (BodyOk(a, c) && SegMinClear(a, c, s, e, endExclusion) >= Mathf.Min(keep, desired) - 0.05f) { D.RemoveAt(i); changed = true; break; }
                }
            }
            return D;
        }

        float SegMinClear(Vector3 a, Vector3 b, Vector3 s, Vector3 e, float endEx)
        {
            float m = 99f;
            int n = Mathf.Max(2, Mathf.CeilToInt((b - a).magnitude / 0.25f));
            for (int k = 0; k <= n; k++)
            {
                Vector3 p = Vector3.Lerp(a, b, k / (float)n);
                if ((p - s).magnitude < endEx || (p - e).magnitude < endEx) continue;
                m = Mathf.Min(m, ClearanceAt(p));
            }
            return m;
        }

        /// <summary>로봇 몸이 지나갈 수 있는 직선인지 (막힌 칸 없이 팽창 반경 + 5 cm)</summary>
        bool BodyOk(Vector3 a, Vector3 b)
        {
            int n = Mathf.Max(2, Mathf.CeilToInt((b - a).magnitude / 0.2f));
            for (int k = 0; k <= n; k++) if (ClearanceAt(Vector3.Lerp(a, b, k / (float)n)) < inflateRadius + 0.05f) return false;
            return true;
        }

        /// <summary>두 점 사이 직선이 막히지 않았는지 (월드 좌표)</summary>
        public bool LineFree(Vector3 a, Vector3 b)
        {
            if (!Built) Build();
            int ca, ra, cb, rb;
            if (!ToCell(a, out ca, out ra) || !ToCell(b, out cb, out rb)) return false;
            return LineFree(ra * Cols + ca, rb * Cols + cb, -1f);
        }

        class MinHeap
        {
            int[] items; float[] keys; int n;
            public MinHeap(int cap) { items = new int[cap]; keys = new float[cap]; }
            public int Count { get { return n; } }
            public void Push(int item, float key)
            {
                if (n == items.Length) { System.Array.Resize(ref items, n * 2); System.Array.Resize(ref keys, n * 2); }
                int i = n++;
                while (i > 0)
                {
                    int p = (i - 1) >> 1;
                    if (keys[p] <= key) break;
                    items[i] = items[p]; keys[i] = keys[p]; i = p;
                }
                items[i] = item; keys[i] = key;
            }
            public int Pop()
            {
                int top = items[0];
                n--;
                if (n > 0)
                {
                    int it = items[n]; float k = keys[n];
                    int i = 0;
                    while (true)
                    {
                        int l = 2 * i + 1;
                        if (l >= n) break;
                        int m = (l + 1 < n && keys[l + 1] < keys[l]) ? l + 1 : l;
                        if (keys[m] >= k) break;
                        items[i] = items[m]; keys[i] = keys[m]; i = m;
                    }
                    items[i] = it; keys[i] = k;
                }
                return top;
            }
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 1f, 0f, 0.6f);
            Gizmos.DrawWireCube(new Vector3(origin.x + size.x * 0.5f, 0.02f, origin.y + size.y * 0.5f), new Vector3(size.x, 0.01f, size.y));
            if (!drawBlocked || blocked == null) return;
            Gizmos.color = new Color(1f, 0f, 0f, 0.25f);
            for (int r = 0; r < Rows; r++)
                for (int c = 0; c < Cols; c++)
                    if (blocked[r * Cols + c]) Gizmos.DrawCube(CellCenter(c, r) + Vector3.up * 0.02f, new Vector3(cellSize, 0.02f, cellSize) * 0.9f);
        }

        // ------------------------------------------------------------------ 로봇·관람객 공용 지도 (Play 중 처음 필요할 때 만든다)
        static GridPlanner robotMap, visitorMap;

        /// <summary>로봇용 지도: Information 금지, 팽창 0.4 m</summary>
        public static GridPlanner RobotMap
        {
            get
            {
                if (robotMap == null) robotMap = Create("NavGrid_Robot (runtime)", 0.4f, ExhibitionLayout.RobotForbidden);
                return robotMap;
            }
        }

        /// <summary>관람객용 지도: 금지 구역 없음, 팽창 0.3 m</summary>
        public static GridPlanner VisitorMap
        {
            get
            {
                if (visitorMap == null) visitorMap = Create("NavGrid_Visitor (runtime)", 0.3f, null);
                return visitorMap;
            }
        }

        public static GridPlanner Create(string goName, float inflate, List<Rect> forbidden)
        {
            var go = new GameObject(goName);
            var gp = go.AddComponent<GridPlanner>();
            gp.origin = new Vector2(-0.5f, -0.5f);
            gp.size = new Vector2(ExhibitionLayout.Width + 1f, ExhibitionLayout.Depth + 1f);
            gp.inflateRadius = inflate;
            gp.staticMask = SimLayers.StaticMapMask;
            gp.forbiddenAreas = forbidden != null ? forbidden : new List<Rect>();
            gp.Build();
            return gp;
        }
    }
}
