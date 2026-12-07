// ARI Unity Lab - 관리 앱 "새 전시 동선 생성" 계산 엔진 (AriManagement.AriPlanningEngine 구현, 2026-11-18)
//   계산용 씬(참조 씬 ARI_Exhibition 은 그대로 둠)에서만 쓴다. 에디터 메뉴 "ARI Lab/11" 이 씬을 만들고 아래 필드를 채운 뒤 Calculate 를 부른다.
//
//   1) 정규화된 설치 맵(요청 map)을 이 씬에 세운다
//        walls      → Obstacle 레이어 상자 (중심선 from-to, 두께, 높이 wallHeight)
//        plinths    → Obstacle 레이어 다각형 기둥 (삼각형 프리즘 볼록 MeshCollider, 높이 plinthHeight)
//        noGoZones  → KeepOut 레이어 다각형 기둥 (높이 1.2 m, 보이지 않는 금지 영역 — Exhibit KeepOut 과 같은 방식)
//        ※ 참조 씬의 하드코딩 Information 금지 사각형(ExhibitionLayout.InfoArea)은 쓰지 않는다 (새 맵의 noGoZones 만)
//   2) 앱 작품 ID에 연결된 설치 위치와 정면으로 해설 위치를 계산한다. 기존 파일의 Unity 작품 번호는 거리 설정 복사에 사용한다.
//        정면 = placement.hasYaw ? placement.yawDeg : 참조 Exhibit 정면,  높이 = 참조 Exhibit 높이
//        distanceProfile < 3 이면 Play 때처럼 ApplyRecommendedDistance(false)  → Exhibit.PresenterPosition / PresenterRotation
//        자동 해설 위치가 막히면 작품 앞쪽의 안전한 인접 격자로 이동하고 관람객을 보는 방향을 다시 계산한다.
//        proposedStops 가 있으면 그 위치·방향을 그대로 두고 막힘을 반환한다.
//   3) GridPlanner (셀 0.5 m, 팽창 0.4 m = 로봇 지도와 같음, 금지 사각형 없음) → DocentRoute.Compute(집결 → 관람 순서 → 퇴장)
//      구간 도달성 = GridPlanner.PlanClear 경로가 있고, 시작·끝이 막힌 칸이면 가장 가까운 빈 칸이 maxSnap(1 m) 안일 것
//   좌표: 결과의 stops · segments 는 맵 내부 좌표 (월드 − origin)
using System;
using System.Collections.Generic;
using ARILab;
using UnityEngine;

namespace AriManagement
{
    public sealed class ARILabPlanningEngine : AriPlanningEngine
    {
        [Serializable] public sealed class ReferenceExhibit
        {
            public int order;
            public string json;          // JsonUtility 로 복사한 참조 Exhibit 설정
            public Vector3 position;
            public Quaternion rotation;
        }

        [Header("참조 씬에서 복사한 값 (메뉴 11 이 채움)")]
        public List<ReferenceExhibit> reference = new List<ReferenceExhibit>();
        public Vector3 referenceGatherWorld = new Vector3(31.8f, 0f, 11.8f);
        public Vector3 referenceExitWorld = new Vector3(57f, 0f, 6.5f);
        public float wallGap = 3f;
        [Tooltip("요청 map.doors (AriInstallMap 모델에 없는 필드라 메뉴가 따로 읽어 넣음)")]
        public List<AriWall> doors = new List<AriWall>();

        [Header("설치 맵 입체화")]
        public float wallHeight = 2.6f;
        public float plinthHeight = 0.8f;
        public float noGoHeight = 1.2f;
        [Tooltip("해설 위치 · 집결 · 퇴장이 막힌 칸일 때 허용하는 가장 가까운 빈 칸까지 거리 m")]
        public float maxSnap = 1.0f;
        const float MinStopClearance = 0.55f;

        [Header("계산 결과 (읽기용)")]
        public string gatherSource, exitSource;
        public List<string> notes = new List<string>();

        public override AriPlanningResult Calculate(AriPlanningRequest request)
        {
            notes.Clear();
            var map = request.map;
            var old = transform.Find("PlanLayout");
            if (old != null) DestroyImmediate(old.gameObject);
            var root = new GameObject("PlanLayout").transform;
            root.SetParent(transform, false);
            Vector3 O = new Vector3(map.origin.x, 0f, map.origin.z);
            int obs = SimLayers.ObstacleLayer, keep = SimLayers.KeepOutLayer;
            if (obs < 0 || keep < 0) throw new InvalidOperationException("Obstacle / KeepOut 레이어가 없습니다 (ARI Lab 메뉴 1 을 한 번 실행한 프로젝트여야 함).");

            // ---- 1) 설치 맵
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "Floor"; floor.transform.SetParent(root, false);
            DestroyImmediate(floor.GetComponent<Collider>());
            float bw = map.bounds.max.x - map.bounds.min.x, bd = map.bounds.max.z - map.bounds.min.z;
            floor.transform.position = O + new Vector3((map.bounds.min.x + map.bounds.max.x) * 0.5f, -0.05f, (map.bounds.min.z + map.bounds.max.z) * 0.5f);
            floor.transform.localScale = new Vector3(bw, 0.1f, bd);
            floor.GetComponent<Renderer>().sharedMaterial = Mat(new Color(0.78f, 0.76f, 0.72f));
            var wallMat = Mat(new Color(0.92f, 0.91f, 0.88f)); var partMat = Mat(new Color(0.97f, 0.97f, 0.96f));
            foreach (var w in map.walls ?? Array.Empty<AriWall>())
            {
                Vector3 a = O + new Vector3(w.from.x, 0f, w.from.z), b = O + new Vector3(w.to.x, 0f, w.to.z);
                Vector3 d = b - a;
                if (d.magnitude < 0.01f) continue;
                var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = "Wall_" + w.id; go.layer = obs; go.transform.SetParent(root, false);
                go.transform.SetPositionAndRotation((a + b) * 0.5f + Vector3.up * (wallHeight * 0.5f), Quaternion.LookRotation(d.normalized, Vector3.up));
                go.transform.localScale = new Vector3(Mathf.Max(0.05f, w.thickness), wallHeight, d.magnitude);
                go.GetComponent<Renderer>().sharedMaterial = w.kind == "partition" ? partMat : wallMat;
            }
            var plinthMat = Mat(new Color(0.95f, 0.95f, 0.94f)); var noGoMat = Mat(new Color(0.95f, 0.35f, 0.3f));
            foreach (var p in map.plinths ?? Array.Empty<AriArea>()) Prism("Plinth_" + p.id, root, O, p.footprint, plinthHeight, obs, plinthMat, true);
            foreach (var z in map.noGoZones ?? Array.Empty<AriArea>()) Prism("NoGo_" + z.id, root, O, z.footprint, noGoHeight, keep, noGoMat, false);

            // ---- 2) 작품 (관람 순서대로)
            var exRoot = new GameObject("Exhibits").transform; exRoot.SetParent(root, false);
            var placements = new Dictionary<string, AriPlacement>();
            foreach (var pl in map.exhibitPlacements ?? Array.Empty<AriPlacement>()) placements[pl.exhibitId] = pl;
            bool proposed = request.proposedStops != null && request.proposedStops.Length > 0;
            var exhibits = new List<Exhibit>();
            var targets = new List<Vector3>();
            var yaws = new List<float>();
            for (int i = 0; i < request.works.Length; i++)
            {
                var bind = request.bindings[i];
                var refEx = bind.unityOrder > 0 ? reference.Find(r => r.order == bind.unityOrder) : null;
                if (bind.unityOrder > 0 && refEx == null)
                    throw new FormatException("참조 씬에 Unity 작품 번호 " + bind.unityOrder + " 이(가) 없습니다.");
                var pl = placements[bind.installationExhibitId];
                var go = new GameObject("Exhibit_" + bind.exhibitId);
                go.transform.SetParent(exRoot, false);
                Quaternion rot = pl.hasYaw ? Quaternion.Euler(0f, pl.yawDeg, 0f) : refEx?.rotation ?? Quaternion.identity;
                go.transform.SetPositionAndRotation(O + new Vector3(pl.position.x, refEx?.position.y ?? 0f, pl.position.z), rot);
                var ex = go.AddComponent<Exhibit>();
                if (refEx != null)
                {
                    JsonUtility.FromJsonOverwrite(refEx.json, ex);
                    if (ex.distanceProfile < Exhibit.DistanceProfileVersion) ex.ApplyRecommendedDistance(false);
                }
                else
                {
                    ex.order = i + 1;
                    ex.titleKo = request.works[i].title;
                    if (Enum.TryParse(pl.kind, true, out Exhibit.Kind kind) && Enum.IsDefined(typeof(Exhibit.Kind), kind))
                        ex.kind = kind;
                    if (ex.kind == Exhibit.Kind.Sculpture)
                    {
                        ex.robotDistance = 2f;
                        ex.visitorDistance = 2.6f;
                    }
                }
                ex.EnsureKeepOut();
                exhibits.Add(ex);
                if (proposed)
                {
                    var ps = request.proposedStops[i];
                    targets.Add(O + new Vector3(ps.x, 0f, ps.z));
                    yaws.Add(ps.yawDeg);
                }
                else
                {
                    targets.Add(NavMath.Flat(ex.PresenterPosition));
                    yaws.Add(Norm360(ex.PresenterRotation.eulerAngles.y));
                }
            }
            Physics.SyncTransforms();

            // ---- 3) 격자 · 경로
            var gridGo = new GameObject("PlanGrid");
            gridGo.transform.SetParent(root, false);
            var grid = gridGo.AddComponent<GridPlanner>();
            grid.origin = new Vector2(O.x + map.bounds.min.x - 0.5f, O.z + map.bounds.min.z - 0.5f);
            grid.size = new Vector2(bw + 1f, bd + 1f);
            grid.inflateRadius = 0.4f;                       // GridPlanner.RobotMap 과 같은 팽창
            grid.staticMask = SimLayers.StaticMapMask;
            grid.forbiddenAreas = new List<Rect>();          // 하드코딩 Information 금지 사각형 미사용 (noGoZones 로 대체)
            grid.Build();

            Vector3 gather = ChooseGather(map, O, grid);
            Vector3 exit = ChooseExit(map, O, grid);

            if (!proposed)
            {
                for (int i = 0; i < targets.Count; i++)
                {
                    var preferred = targets[i];
                    if (StopIsClear(map, O, grid, preferred)) continue;
                    if (!TryFindPresentationStop(map, O, grid, exhibits[i], preferred, out var adjusted)) continue;
                    var look = NavMath.Flat(exhibits[i].VisitorCenter - adjusted);
                    if (look.sqrMagnitude < 0.04f) look = exhibits[i].FrontNormal;
                    targets[i] = adjusted;
                    yaws[i] = Norm360(Quaternion.LookRotation(look, Vector3.up).eulerAngles.y);
                    notes.Add(request.visitOrder[i] + ": 해설 위치를 " + (adjusted - preferred).magnitude.ToString("F2") + " m 이동");
                }
            }

            var legs = DocentRoute.ComputeFromStops(grid, gather, targets, exit, wallGap);

            // ---- 결과
            var result = new AriPlanningResult
            {
                requestId = request.requestId, exhibitionId = request.exhibitionId, mapId = map.mapId, mapRevision = map.revision,
                referenceSceneRevision = request.referenceScene.revision,
                stops = new AriPlannedStop[targets.Count], segments = new AriPlanSegment[targets.Count + 1],
            };
            for (int i = 0; i < targets.Count; i++)
            {
                Vector3 m = targets[i] - O;
                result.stops[i] = new AriPlannedStop
                {
                    exhibitId = request.visitOrder[i], unityOrder = request.bindings[i].unityOrder,
                    x = proposed ? request.proposedStops[i].x : Round(m.x), z = proposed ? request.proposedStops[i].z : Round(m.z),
                    yawDeg = proposed ? request.proposedStops[i].yawDeg : Round(yaws[i]) % 360f,
                    stopCellBlocked = !StopIsClear(map, O, grid, targets[i]),
                };
            }
            for (int i = 0; i <= targets.Count; i++)
            {
                Vector3 from = i == 0 ? gather : targets[i - 1];
                Vector3 to = i == targets.Count ? exit : targets[i];
                bool startClear = i == 0 ? SnapOk(grid, gather) : !result.stops[i - 1].stopCellBlocked;
                bool endClear = i == targets.Count ? SnapOk(grid, exit) : !result.stops[i].stopCellBlocked;
                bool reach = startClear && endClear && grid.PlanClear(from, to, 0f, 0f).Count > 0;
                var pts = new List<AriPoint>();
                if (reach && i < legs.Count)
                    foreach (var w in legs[i]) pts.Add(Clamp(map, w - O));
                else { pts.Add(Clamp(map, from - O)); pts.Add(Clamp(map, to - O)); }
                result.segments[i] = new AriPlanSegment
                {
                    from = i == 0 ? "gathering" : request.visitOrder[i - 1],
                    to = i == targets.Count ? "exit" : request.visitOrder[i],
                    reachable = reach, points = pts.ToArray(),
                };
                if (!reach) notes.Add("구간 " + result.segments[i].from + " → " + result.segments[i].to + " 도달 불가");
            }
            return result;
        }

        // ------------------------------------------------------------ 집결 · 퇴장 지점
        Vector3 ChooseGather(AriInstallMap map, Vector3 O, GridPlanner grid)
        {
            if (map.gatheringPoints != null && map.gatheringPoints.Length > 0 && map.gatheringPoints[0].position != null)
            {
                gatherSource = "map.gatheringPoints[" + map.gatheringPoints[0].id + "]";
                return O + new Vector3(map.gatheringPoints[0].position.x, 0f, map.gatheringPoints[0].position.z);
            }
            gatherSource = "참조 씬 집결 위치";
            notes.Add("설치 맵에 집결 위치가 없어 참조 씬 집결 위치 사용");
            return NavMath.Flat(referenceGatherWorld);
        }

        /// <summary>퇴장: 참조 씬 배웅 지점이 새 맵 안 빈 곳이면 그대로, 아니면 첫 출입구 가운데에서 맵 안쪽 1.5 m</summary>
        Vector3 ChooseExit(AriInstallMap map, Vector3 O, GridPlanner grid)
        {
            Vector3 r = NavMath.Flat(referenceExitWorld);
            Vector3 m = r - O;
            bool inside = m.x >= map.bounds.min.x && m.x <= map.bounds.max.x && m.z >= map.bounds.min.z && m.z <= map.bounds.max.z;
            if (inside && !grid.IsBlocked(r)) { exitSource = "참조 씬 배웅 지점"; return r; }
            if (doors != null && doors.Count > 0 && doors[0].from != null && doors[0].to != null)
            {
                Vector3 a = O + new Vector3(doors[0].from.x, 0f, doors[0].from.z), b = O + new Vector3(doors[0].to.x, 0f, doors[0].to.z);
                Vector3 mid = (a + b) * 0.5f, along = (b - a).normalized, n = new Vector3(-along.z, 0f, along.x);
                Vector3 c = O + new Vector3((map.bounds.min.x + map.bounds.max.x) * 0.5f, 0f, (map.bounds.min.z + map.bounds.max.z) * 0.5f);
                if (Vector3.Dot(c - mid, n) < 0f) n = -n;           // 맵 안쪽
                exitSource = "map.doors[" + doors[0].id + "] 안쪽 1.5 m";
                notes.Add("참조 씬 배웅 지점이 새 맵에서 막혀 있거나 밖이라 출입구 " + doors[0].id + " 안쪽 1.5 m 를 퇴장 지점으로 사용");
                return mid + n * 1.5f;
            }
            exitSource = "참조 씬 배웅 지점 (막힘)";
            notes.Add("출입구 정보가 없어 참조 씬 배웅 지점을 그대로 사용 (막힌 칸일 수 있음)");
            return r;
        }

        // ------------------------------------------------------------ 도우미
        static bool StopIsClear(AriInstallMap map, Vector3 origin, GridPlanner grid, Vector3 position)
        {
            Vector3 local = position - origin;
            float clearance = Mathf.Max(MinStopClearance, grid.inflateRadius);
            if (local.x < map.bounds.min.x + clearance || local.x > map.bounds.max.x - clearance ||
                local.z < map.bounds.min.z + clearance || local.z > map.bounds.max.z - clearance ||
                grid.IsBlocked(position)) return false;
            position.y = grid.checkHeight;
            return !Physics.CheckSphere(position, clearance, grid.staticMask, QueryTriggerInteraction.Ignore);
        }

        bool TryFindPresentationStop(AriInstallMap map, Vector3 origin, GridPlanner grid, Exhibit exhibit,
            Vector3 preferred, out Vector3 adjusted)
        {
            adjusted = preferred;
            if (!grid.ToCell(preferred, out int col, out int row)) return false;

            int radius = Mathf.CeilToInt(maxSnap / grid.cellSize);
            float bestDistance = maxSnap * maxSnap;
            bool found = false;
            for (int r = row - radius; r <= row + radius; r++)
            {
                for (int c = col - radius; c <= col + radius; c++)
                {
                    Vector3 candidate = grid.CellCenter(c, r);
                    float distance = (candidate - preferred).sqrMagnitude;
                    if (distance > bestDistance || (found && distance == bestDistance) ||
                        Vector3.Dot(candidate - exhibit.FloorCenter, exhibit.FrontNormal) <= 0f ||
                        !StopIsClear(map, origin, grid, candidate)) continue;
                    adjusted = candidate;
                    bestDistance = distance;
                    found = true;
                }
            }
            return found;
        }

        bool SnapOk(GridPlanner grid, Vector3 p)
        {
            if (!grid.IsBlocked(p)) return true;
            Vector3 f = grid.NearestFreePoint(p);
            return (NavMath.Flat(f) - NavMath.Flat(p)).magnitude <= maxSnap;
        }

        static AriPoint Clamp(AriInstallMap map, Vector3 m)
        {
            return new AriPoint { x = Round(Mathf.Clamp(m.x, map.bounds.min.x, map.bounds.max.x)), z = Round(Mathf.Clamp(m.z, map.bounds.min.z, map.bounds.max.z)) };
        }

        static float Round(float v) { return Mathf.Round(v * 1000f) / 1000f; }
        static float Norm360(float a) { a %= 360f; if (a < 0f) a += 360f; return a >= 359.9995f ? 0f : a; }

        static Material Mat(Color c) { var m = ARIMaterials.Lit(c, 0.15f); if (m.HasProperty("_Cull")) m.SetFloat("_Cull", 0f); return m; }

        /// <summary>다각형 바닥(외곽 순서)을 귀 자르기로 삼각형 나눔 → 삼각형마다 볼록 프리즘 콜라이더 + 보이는 메시</summary>
        void Prism(string name, Transform parent, Vector3 O, AriPoint[] fp, float h, int layer, Material m, bool visible)
        {
            if (fp == null || fp.Length < 3) return;
            var pts = new List<Vector2>();
            foreach (var p in fp) pts.Add(new Vector2(O.x + p.x, O.z + p.z));
            var tris = EarClip(pts);
            var g = new GameObject(name);
            g.transform.SetParent(parent, false);
            g.layer = layer;
            for (int t = 0; t < tris.Count; t += 3)
            {
                Vector2 a = pts[tris[t]], b = pts[tris[t + 1]], c = pts[tris[t + 2]];
                var mesh = new Mesh { name = name + "_" + t / 3 };
                mesh.vertices = new[] { V(a, 0f), V(b, 0f), V(c, 0f), V(a, h), V(b, h), V(c, h) };
                mesh.triangles = new[] { 0, 2, 1, 3, 4, 5, 0, 1, 4, 0, 4, 3, 1, 2, 5, 1, 5, 4, 2, 0, 3, 2, 3, 5 };
                mesh.RecalculateNormals(); mesh.RecalculateBounds();
                var part = new GameObject("Tri_" + t / 3);
                part.transform.SetParent(g.transform, false);
                part.layer = layer;
                var mc = part.AddComponent<MeshCollider>();
                mc.sharedMesh = mesh; mc.convex = true;
                if (visible || layer == SimLayers.KeepOutLayer)
                {
                    part.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var mr = part.AddComponent<MeshRenderer>();
                    mr.sharedMaterial = m;
                    mr.enabled = visible;   // 금지 영역은 보이지 않게 (Scene 뷰에서 켜서 확인 가능)
                }
            }
        }

        static Vector3 V(Vector2 p, float y) { return new Vector3(p.x, y, p.y); }

        static List<int> EarClip(List<Vector2> pts)
        {
            var idx = new List<int>();
            for (int i = 0; i < pts.Count; i++) idx.Add(i);
            float area = 0f;
            for (int i = 0; i < pts.Count; i++) { var a = pts[i]; var b = pts[(i + 1) % pts.Count]; area += a.x * b.y - b.x * a.y; }
            if (area < 0f) idx.Reverse();   // 반시계로 맞춤
            var tris = new List<int>();
            int guard = 0;
            while (idx.Count > 3 && guard++ < 1000)
            {
                bool cut = false;
                for (int i = 0; i < idx.Count; i++)
                {
                    int i0 = idx[(i + idx.Count - 1) % idx.Count], i1 = idx[i], i2 = idx[(i + 1) % idx.Count];
                    Vector2 a = pts[i0], b = pts[i1], c = pts[i2];
                    if ((b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x) <= 1e-6f) continue;   // 오목 꼭짓점
                    bool inside = false;
                    foreach (int k in idx) if (k != i0 && k != i1 && k != i2 && InTri(pts[k], a, b, c)) { inside = true; break; }
                    if (inside) continue;
                    tris.Add(i0); tris.Add(i1); tris.Add(i2);
                    idx.RemoveAt(i);
                    cut = true;
                    break;
                }
                if (!cut) break;
            }
            if (idx.Count == 3) { tris.Add(idx[0]); tris.Add(idx[1]); tris.Add(idx[2]); }
            return tris;
        }

        static bool InTri(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float d1 = (b.x - a.x) * (p.y - a.y) - (b.y - a.y) * (p.x - a.x);
            float d2 = (c.x - b.x) * (p.y - b.y) - (c.y - b.y) * (p.x - b.x);
            float d3 = (a.x - c.x) * (p.y - c.y) - (a.y - c.y) * (p.x - c.x);
            return d1 >= 0f && d2 >= 0f && d3 >= 0f;
        }
    }
}
