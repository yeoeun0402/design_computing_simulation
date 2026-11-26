// ARI Unity Lab - 관리 앱 연동 A안: 지금 열린 씬 한 버전의 맵 + 작품별 해설 위치를 JSON 으로 내보내기 (형식 ari-unity-scene-v1)
//   메뉴 "ARI Lab/10. 관리 앱용 내보내기 (맵 + 해설 위치 JSON)" → 프로젝트 폴더 Exports/ 에 저장 (Assets 밖이라 임포트되지 않음)
//     Exports/ari_unity_scene_<씬>_<배치해시>.json   + Exports/ari_unity_scene_latest.json (같은 내용)
//
//   stops (투어 방문 순서 = Exhibit.TourRank 오름차순)
//     x, z    = Exhibit.PresenterPosition (Unity 월드 m),  yawDeg = Exhibit.PresenterRotation 의 y (+z 기준 시계방향)
//     거리 값  = Play 때 실제로 쓰는 값: distanceProfile >= 3 이면 Inspector 값, 아니면 DocentTour.Begin 과 같은 권장값(RecommendedDistance)
//                → 씬의 Exhibit 은 건드리지 않고, 숨긴 임시 복사본에 권장값을 넣어 계산한 뒤 지운다
//   map    = 관리 앱 공통 맵 형식 (MAP_FORMAT.md, schemaVersion 1): walls(중심선 · 두께) · plinths(바닥 다각형) · exhibitPlacements(position · yawDeg)
//            · doors · noGoZones · docks · gatheringPoints. 원점 = Unity 월드 (0, 0) = 건물 남서쪽 모서리, bounds 0~66.5 × 0~34.1
//            콜라이더 → 형식 변환: 건물 벽 · 유리 · 틀 · 가벽 → walls(긴 축 = 중심선, 짧은 축 = 두께), 다이 · 가구 · 작품 물체 → plinths
//            그 밖에 확인용으로 unityColliders(원래 상자 · 원), keepOutZones, zones, points 를 함께 둠 (앱 형식 검사는 모르는 필드를 그대로 둠)
//   validation = 기존 내비게이션 그대로: GridPlanner 로봇 지도(팽창 0.4 m, Information 금지)로
//                집결 위치 → 각 해설 위치 A*(PlanClear) 도달 여부, DocentRoute.Compute 구간 길이
//   ※ 설치팀 원본 형식, 앱 → Unity 반영(B안), 수동 조종 안전층은 확인 중 — 이 메뉴와 무관
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

#pragma warning disable 0618
namespace ARILab.EditorTools
{
    public static partial class ARILabMenu
    {
        const string ExportFormat = "ari-unity-scene-v1";

        [MenuItem("ARI Lab/10. 관리 앱용 내보내기 (맵 + 해설 위치 JSON)", false, 100)]
        public static void ExportForApp()
        {
            if (EditorApplication.isPlaying) { EditorUtility.DisplayDialog("ARI Lab", "Play 를 멈춘 뒤 실행하세요.", "OK"); return; }
            var scene = SceneManager.GetActiveScene();
            if (SceneQuery.FindAll<Exhibit>().Count == 0) { EditorUtility.DisplayDialog("ARI Lab", "씬에 작품(Exhibit)이 없습니다. 메뉴 2 를 먼저 실행하세요.", "OK"); return; }
            if (scene.isDirty)
            {
                int c = EditorUtility.DisplayDialogComplex("ARI Lab", "씬에 저장하지 않은 변경이 있습니다.\n내보낸 파일의 씬 버전은 저장된 씬 파일 기준으로 기록됩니다.", "저장 후 내보내기", "취소", "저장하지 않고 내보내기");
                if (c == 1) return;
                if (c == 0) EditorSceneManager.SaveScene(scene);
            }
            string json, revision, layoutHash;
            string summary = BuildAppExport(scene, out json, out revision, out layoutHash);
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Exports"));
            Directory.CreateDirectory(dir);
            string file = Path.Combine(dir, "ari_unity_scene_" + scene.name + "_" + layoutHash + ".json");
            File.WriteAllText(file, json, new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(dir, "ari_unity_scene_latest.json"), json, new UTF8Encoding(false));
            Debug.Log("[ARI Lab] 관리 앱용 내보내기 → " + file + "\n  씬 버전: " + revision + "\n" + summary);
            EditorUtility.RevealInFinder(file);
        }

        // ------------------------------------------------------------------ 본체
        static string BuildAppExport(Scene scene, out string json, out string revision, out string layoutHash)
        {
            var temps = new List<GameObject>();
            var report = new StringBuilder();
            try
            {
                // ---- 작품: Play 때와 같은 유효 거리 값으로 계산한 복사본 (씬 Exhibit 은 그대로)
                var exhibits = SceneQuery.FindAll<Exhibit>();
                exhibits.Sort((a, b) => a.TourRank.CompareTo(b.TourRank));
                var eff = new List<Exhibit>();
                var source = new List<string>();
                foreach (var ex in exhibits)
                {
                    string src;
                    eff.Add(EffectiveExhibit(ex, temps, out src));
                    source.Add(src);
                }
                var docent = SceneQuery.FindFirst<DocentTour>();
                Vector3 gather = docent != null ? docent.gatherRobotPosition : ExhibitionLayout.GatherRobotPosition;
                Vector3 gatherZone = docent != null ? docent.gatherZoneCenter : ExhibitionLayout.GatherZoneCenter;
                float gatherR = docent != null ? docent.gatherZoneRadius : ExhibitionLayout.GatherZoneRadius;
                float wallGap = docent != null ? docent.wallGap : 3f;
                Transform exitT = docent != null && docent.exitPoint != null ? docent.exitPoint : (GameObject.Find("ExitPoint") != null ? GameObject.Find("ExitPoint").transform : null);
                Vector3 exit = exitT != null ? NavMath.Flat(exitT.position) : new Vector3(57f, 0f, 6.5f);
                float exitYaw = exitT != null ? exitT.eulerAngles.y : 180f;

                // ---- 맵 (씬 콜라이더)
                var walls = new StringBuilder(); var obstacles = new StringBuilder(); var keepOut = new StringBuilder();
                var mfWalls = new StringBuilder(); var mfPlinths = new StringBuilder();
                int nWall = 0, nObs = 0, nKeep = 0, nSkipped = 0, nMfWall = 0, nMfPlinth = 0, seq = 0;
                int obsLayer = SimLayers.ObstacleLayer, keepLayer = SimLayers.KeepOutLayer;
                var cols = SceneQuery.FindAll<Collider>();
                cols.Sort((a, b) => string.CompareOrdinal(PathOf(a.transform), PathOf(b.transform)));
                foreach (var col in cols)
                {
                    if (col == null || !col.enabled || col.isTrigger || !col.gameObject.activeInHierarchy) continue;
                    int layer = col.gameObject.layer;
                    if (layer != obsLayer && layer != keepLayer) continue;
                    if (col.GetComponentInParent<RobotController>() != null || col.GetComponentInParent<RandomWalker>() != null) continue;
                    string shape = ShapeJson(col);
                    if (shape == null) { nSkipped++; continue; }
                    string path = PathOf(col.transform);
                    string root = col.transform.root.name;
                    if (layer == keepLayer)
                    {
                        var ex = col.GetComponentInParent<Exhibit>();
                        var fx = col.GetComponentInParent<DisplayFixture>();
                        string kind = fx != null ? "fixture-clearance" : ex != null ? "exhibit-keepout" : "keepout";
                        string exId = ex != null ? "\"ex-" + ex.order + "\"" : (fx != null && fx.exhibit != null ? "\"ex-" + fx.exhibit.order + "\"" : "null");
                        Sep(keepOut, ref nKeep).Append("{ \"id\": ").Append(Q(path)).Append(", \"kind\": \"").Append(kind).Append("\", \"exhibitId\": ").Append(exId).Append(", ").Append(shape).Append(" }");
                    }
                    else if (root == "Building" || root == "InnerWalls")
                    {
                        string n = col.name;
                        string kind = n.Contains("Glass") ? "glass" : (n.StartsWith("Mullion") || n.Contains("Sill") || n.Contains("Transom") || n.Contains("Head") || n.StartsWith("Post") || n.StartsWith("Corner")) ? "frame" : "wall";
                        Sep(walls, ref nWall).Append("{ \"id\": ").Append(Q(path)).Append(", \"kind\": \"").Append(kind).Append("\", ").Append(shape).Append(" }");
                        Geo g; if (GeoOf(col, out g)) MfWall(mfWalls, ref nMfWall, MfId("w", ++seq, col.name), "wall", g);
                    }
                    else
                    {
                        var fx = col.GetComponentInParent<DisplayFixture>();
                        var ex = col.GetComponentInParent<Exhibit>();
                        string kind = fx != null ? (fx.type == DisplayFixture.FixtureType.Die ? "die" : "partition") : ex != null ? "exhibit-object" : "furniture";
                        Exhibit link = fx != null && fx.exhibit != null ? fx.exhibit : ex;
                        Sep(obstacles, ref nObs).Append("{ \"id\": ").Append(Q(path)).Append(", \"kind\": \"").Append(kind).Append("\", \"zone\": \"").Append(root)
                            .Append("\", \"exhibitId\": ").Append(link != null ? "\"ex-" + link.order + "\"" : "null").Append(", ").Append(shape).Append(" }");
                        Geo g;
                        if (GeoOf(col, out g))
                        {
                            if (kind == "partition") MfWall(mfWalls, ref nMfWall, MfId("p", ++seq, (fx != null ? fx.name : col.name)), "partition", g);
                            else MfPlinth(mfPlinths, ref nMfPlinth, MfId(kind == "die" ? "die" : kind == "furniture" ? "f" : "ex", ++seq, (fx != null ? fx.name : col.name)), g);
                        }
                    }
                }

                // ---- 검증: 기존 로봇 지도 · 경로 생성 그대로 (임시 지도, 씬에 남기지 않음)
                var map = GridPlanner.Create("tmp_AppExport_RobotMap", 0.4f, ExhibitionLayout.RobotForbidden);
                map.gameObject.hideFlags = HideFlags.HideAndDontSave;
                temps.Add(map.gameObject);
                List<List<Vector3>> legs = DocentRoute.Compute(map, gather, eff, exit, wallGap);

                // ---- stops · placements · validation
                var stops = new StringBuilder(); var places = new StringBuilder(); var valid = new StringBuilder();
                int ns = 0, np = 0, nv = 0, unreachable = 0;
                for (int i = 0; i < eff.Count; i++)
                {
                    var e = eff[i]; var orig = exhibits[i];
                    Vector3 p = NavMath.Flat(e.PresenterPosition);
                    float yaw = Norm360(e.PresenterRotation.eulerAngles.y);
                    Sep(stops, ref ns).Append("{ \"order\": ").Append(orig.order).Append(", \"tourRank\": ").Append(F(orig.TourRank)).Append(", \"x\": ").Append(F(p.x)).Append(", \"z\": ").Append(F(p.z))
                        .Append(", \"yawDeg\": ").Append(F(yaw)).Append(" }");
                    Vector3 c = orig.FloorCenter;
                    Sep(places, ref np).Append("{ \"exhibitId\": \"ex-").Append(orig.order).Append("\", \"order\": ").Append(orig.order).Append(", \"title\": ").Append(Q(orig.titleKo))
                        .Append(", \"kind\": \"").Append(orig.kind).Append("\", \"position\": { \"x\": ").Append(F(c.x)).Append(", \"z\": ").Append(F(c.z)).Append(" }")
                        .Append(", \"yawDeg\": ").Append(F(Norm360(Quaternion.LookRotation(orig.FrontNormal).eulerAngles.y)))
                        .Append(", \"artWidth\": ").Append(F(orig.artSize.x)).Append(", \"artHeight\": ").Append(F(orig.artSize.y)).Append(", \"centerHeight\": ").Append(F(orig.transform.position.y))
                        .Append(", \"freeStanding\": ").Append(orig.IsFreeStanding ? "true" : "false").Append(" }");
                    var path = map.PlanClear(gather, p, 0f, 0f);
                    bool reach = path.Count > 0;
                    if (!reach) unreachable++;
                    float legLen = i < legs.Count ? Length(legs[i]) : 0f;
                    Vector3 vc = NavMath.Flat(e.VisitorCenter);
                    Sep(valid, ref nv).Append("{ \"order\": ").Append(orig.order).Append(", \"distanceSource\": \"").Append(source[i]).Append("\", \"distanceProfile\": ").Append(orig.distanceProfile)
                        .Append(", \"robotDistance\": ").Append(F(e.robotDistance)).Append(", \"robotSideGap\": ").Append(F(e.robotSideGap)).Append(", \"presenterSide\": \"").Append(e.presenterSide)
                        .Append("\", \"sculptureAngle\": ").Append(F(e.sculptureAngle)).Append(", \"visitorDistance\": ").Append(F(e.visitorDistance)).Append(", \"visitorZoneRadius\": ").Append(F(e.visitorZoneRadius))
                        .Append(", \"visitorCenter\": [").Append(F(vc.x)).Append(", ").Append(F(vc.z)).Append("], \"dwellTime\": ").Append(F(e.dwellTime))
                        .Append(", \"reachableFromGather\": ").Append(reach ? "true" : "false").Append(", \"stopCellBlocked\": ").Append(map.IsBlocked(p) ? "true" : "false")
                        .Append(", \"clearanceM\": ").Append(F(map.ClearanceAt(p))).Append(", \"legFromPreviousM\": ").Append(F(legLen)).Append(" }");
                }

                // ---- 씬 버전
                string scenePath = scene.path;
                string full = Path.GetFullPath(Path.Combine(Application.dataPath, "..", scenePath));
                string saved = File.Exists(full) ? File.GetLastWriteTime(full).ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture) : "unsaved";
                string layoutText = walls.ToString() + obstacles + keepOut + mfWalls + mfPlinths + stops + places;
                layoutHash = ShortHash(layoutText);
                revision = scene.name + " @ " + saved + (scene.isDirty ? " (+저장 안 된 변경)" : "") + " · layout " + layoutHash;

                // ---- 조립
                var sb = new StringBuilder();
                sb.Append("{\n  \"format\": \"").Append(ExportFormat).Append("\",\n");
                sb.Append("  \"exportedAt\": \"").Append(System.DateTime.Now.ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture)).Append("\",\n");
                sb.Append("  \"generator\": \"Unity ").Append(Application.unityVersion).Append(" · ARILabMenu.ExportForApp\",\n");
                sb.Append("  \"scene\": { \"name\": ").Append(Q(scene.name)).Append(", \"path\": ").Append(Q(scenePath)).Append(", \"guid\": ").Append(Q(AssetDatabase.AssetPathToGUID(scenePath)))
                  .Append(", \"savedAt\": ").Append(Q(saved)).Append(", \"unsavedChanges\": ").Append(scene.isDirty ? "true" : "false").Append(", \"revision\": ").Append(Q(revision)).Append(" },\n");
                sb.Append("  \"units\": \"m\", \"axes\": \"x = 서→동, z = 남→북, yawDeg = +z 기준 시계방향 (Unity eulerAngles.y)\",\n");
                sb.Append("  \"map\": {\n");
                sb.Append("    \"schemaVersion\": 1, \"mapId\": ").Append(Q(MfId("unity", 0, scene.name).Substring(0, Mathf.Min(64, MfId("unity", 0, scene.name).Length)))).Append(", \"revision\": 1, \"units\": \"m\", \"axes\": \"unity-xz\",\n");
                sb.Append("    \"origin\": { \"x\": 0, \"z\": 0 },\n");
                sb.Append("    \"bounds\": { \"min\": { \"x\": 0, \"z\": 0 }, \"max\": { \"x\": ").Append(F(W)).Append(", \"z\": ").Append(F(D)).Append(" } },\n");
                sb.Append("    \"walls\": [\n").Append(mfWalls).Append("\n    ],\n");
                sb.Append("    \"plinths\": [\n").Append(mfPlinths).Append("\n    ],\n");
                sb.Append("    \"doors\": [\n").Append(OpeningsJson()).Append("\n    ],\n");
                Rect ia = ExhibitionLayout.InfoArea;
                float ix0 = Mathf.Max(0f, ia.xMin), iz0 = Mathf.Max(0f, ia.yMin), ix1 = Mathf.Min(W, ia.xMax), iz1 = Mathf.Min(D, ia.yMax);
                sb.Append("    \"noGoZones\": [\n      { \"id\": \"robot-forbidden-information\", \"footprint\": [").Append(Pt(ix0, iz0)).Append(", ").Append(Pt(ix1, iz0)).Append(", ").Append(Pt(ix1, iz1)).Append(", ").Append(Pt(ix0, iz1))
                  .Append("], \"note\": \"ExhibitionLayout.InfoArea 를 맵 경계로 자름. Unity 판단은 원래 사각형 + 가상 벽 그대로\" }\n    ],\n");
                sb.Append("    \"docks\": [").Append(DocksJson()).Append("],\n");
                sb.Append("    \"gatheringPoints\": [{ \"id\": \"tour-gather\", \"position\": ").Append(Pt(gather.x, gather.z)).Append(" }],\n");
                sb.Append("    \"zones\": [ ")
                  .Append(ZoneJson("information", 0f, 0f, SPLIT, Z_STATION_S)).Append(", ")
                  .Append(ZoneJson("robot-station", 0f, Z_STATION_S, SPLIT, Z_STATION_N)).Append(", ")
                  .Append(ZoneJson("storage", 0f, Z_STATION_N, SPLIT, D)).Append(", ")
                  .Append(ZoneJson("main-display", SPLIT, 0f, W, D)).Append(" ],\n");
                sb.Append("    \"points\": {\n");
                sb.Append("      \"gatherRobot\": { \"x\": ").Append(F(gather.x)).Append(", \"z\": ").Append(F(gather.z)).Append(", \"yawDeg\": ").Append(F(Norm360(ExhibitionLayout.GatherRobotRotation.eulerAngles.y))).Append(" },\n");
                sb.Append("      \"gatherZone\": { \"x\": ").Append(F(gatherZone.x)).Append(", \"z\": ").Append(F(gatherZone.z)).Append(", \"radius\": ").Append(F(gatherR)).Append(" },\n");
                sb.Append("      \"exit\": { \"x\": ").Append(F(exit.x)).Append(", \"z\": ").Append(F(exit.z)).Append(", \"yawDeg\": ").Append(F(Norm360(exitYaw))).Append(" },\n");
                sb.Append("      \"gates\": [").Append(GatesJson()).Append("]\n    },\n");
                sb.Append("    \"keepOutZones\": [\n").Append(keepOut).Append("\n    ],\n");
                sb.Append("    \"unityColliders\": {\n      \"walls\": [\n").Append(walls).Append("\n      ],\n      \"obstacles\": [\n").Append(obstacles).Append("\n      ]\n    },\n");
                sb.Append("    \"exhibitPlacements\": [\n").Append(places).Append("\n    ]\n  },\n");
                sb.Append("  \"stops\": [\n").Append(stops).Append("\n  ],\n");
                sb.Append("  \"validation\": {\n    \"method\": \"GridPlanner 로봇 지도(셀 0.5 m, 팽창 0.4 m, Information 금지) · 집결 위치 → 해설 위치 A*(PlanClear) · 구간 길이 = DocentRoute.Compute(wallGap ")
                  .Append(F(wallGap)).Append(" m)\",\n    \"unreachableStops\": ").Append(unreachable).Append(",\n    \"perStop\": [\n").Append(valid).Append("\n    ]\n  },\n");
                sb.Append("  \"pending\": [\"설치팀 원본 맵 형식\", \"앱 → Unity 반영 (B안)\", \"수동 조종 사람 안전층\"]\n}\n");
                json = sb.ToString();

                report.Append("  작품 ").Append(eff.Count).Append("점 (권장값 적용 ").Append(source.FindAll(s => s != "inspector").Count).Append("점), 벽 ").Append(nWall)
                      .Append(", 장애물 ").Append(nObs).Append(", 접근 금지 ").Append(nKeep).Append(", 도달 불가 ").Append(unreachable)
                      .Append(nSkipped > 0 ? ", 형태를 못 읽은 콜라이더 " + nSkipped : "");
                return report.ToString();
            }
            finally
            {
                foreach (var t in temps) if (t != null) Object.DestroyImmediate(t);
            }
        }

        /// <summary>Play 때 DocentTour 가 쓰는 값과 같은 Exhibit. 저장된 프로필이면 원본, 아니면 숨긴 임시 복사본에 권장값 적용</summary>
        static Exhibit EffectiveExhibit(Exhibit ex, List<GameObject> temps, out string source)
        {
            if (ex.distanceProfile >= Exhibit.DistanceProfileVersion) { source = "inspector"; return ex; }
            var go = new GameObject("tmp_AppExport_" + ex.order) { hideFlags = HideFlags.HideAndDontSave };
            temps.Add(go);
            go.transform.SetPositionAndRotation(ex.transform.position, ex.transform.rotation);
            var c = go.AddComponent<Exhibit>();
            JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(ex), c);
            source = c.ApplyRecommendedDistance(false) ? "recommended" : "inspector";
            return c;
        }

        // ------------------------------------------------------------------ 도우미
        static string ShapeJson(Collider col)
        {
            var t = col.transform;
            Vector3 e = t.eulerAngles;
            bool upright = Mathf.Abs(Mathf.DeltaAngle(e.x, 0f)) < 0.5f && Mathf.Abs(Mathf.DeltaAngle(e.z, 0f)) < 0.5f;
            var box = col as BoxCollider;
            var cap = col as CapsuleCollider;
            Bounds wb = col.bounds;
            if (wb.max.x < -0.01f || wb.min.x > W + 0.01f || wb.max.z < -0.01f || wb.min.z > D + 0.01f) return null;   // 건물 밖
            if (box != null && upright)
            {
                Vector3 c = t.TransformPoint(box.center);
                Vector3 s = Vector3.Scale(box.size, t.lossyScale);
                return "\"shape\": \"box\", \"x\": " + F(c.x) + ", \"z\": " + F(c.z) + ", \"width\": " + F(Mathf.Abs(s.x)) + ", \"depth\": " + F(Mathf.Abs(s.z)) +
                       ", \"yawDeg\": " + F(Norm360(e.y)) + ", \"yMin\": " + F(c.y - Mathf.Abs(s.y) * 0.5f) + ", \"yMax\": " + F(c.y + Mathf.Abs(s.y) * 0.5f);
            }
            if (cap != null && upright && cap.direction == 1)
            {
                Vector3 c = t.TransformPoint(cap.center);
                float r = cap.radius * Mathf.Max(Mathf.Abs(t.lossyScale.x), Mathf.Abs(t.lossyScale.z));
                return "\"shape\": \"circle\", \"x\": " + F(c.x) + ", \"z\": " + F(c.z) + ", \"radius\": " + F(r) + ", \"yMin\": " + F(wb.min.y) + ", \"yMax\": " + F(wb.max.y);
            }
            return "\"shape\": \"aabb\", \"x\": " + F(wb.center.x) + ", \"z\": " + F(wb.center.z) + ", \"width\": " + F(wb.size.x) + ", \"depth\": " + F(wb.size.z) +
                   ", \"yawDeg\": 0, \"yMin\": " + F(wb.min.y) + ", \"yMax\": " + F(wb.max.y);
        }

        static string OpeningsJson()
        {
            var sb = new StringBuilder();
            int n = 0;
            System.Action<string, string, float, float, float, float, string> add = (id, kind, x0, z0, x1, z1, note) =>
            {
                if (n++ > 0) sb.Append(",\n");
                sb.Append("      { \"id\": \"").Append(id).Append("\", \"kind\": \"").Append(kind).Append("\", \"from\": ").Append(Pt(x0, z0))
                  .Append(", \"to\": ").Append(Pt(x1, z1)).Append(", \"width\": ").Append(F(Mathf.Abs(x1 - x0) + Mathf.Abs(z1 - z0))).Append(", \"note\": ").Append(Q(note)).Append(" }");
            };
            add("entrance-left", "entrance", ENT_L0, 0f, ENT_L1, 0f, "Information 출입구 (자동문, 항상 열림)");
            add("entrance-right", "entrance", ENT_R0, 0f, ENT_R1, 0f, "Main 출입구 (커튼월 통합)");
            add("shutter-station-storage", "shutter", SHUTTER_X0, Z_STATION_N, SHUTTER_X1, Z_STATION_N, "롤업 셔터, 로봇 5 m 안이면 열림 (AutoDoor, 경로 계획에서는 항상 열린 통로)");
            add("door-station-information", "door", STATION_DOOR_X0, Z_STATION_S, STATION_DOOR_X1, Z_STATION_S, "직원용 문 (로봇은 Information 금지)");
            if (OPEN_INFO_TO_MAIN) add("opening-information-main", "opening", SPLIT, INFO_MAIN_Z0, SPLIT, INFO_MAIN_Z1, "라운지 · 서브디스플레이 옆 개방 구간 (벽 없음)");
            add("door-storage-main", "sliding-door", SPLIT, STORAGE_DOOR_Z0, SPLIT, STORAGE_DOOR_Z1, "슬라이딩 도어, 로봇 3.6 m 안이면 열림");
            return sb.ToString();
        }

        static string DocksJson()
        {
            var sb = new StringBuilder();
            for (int i = 1; i <= 2; i++)
            {
                var d = GameObject.Find("Dock" + i);
                if (d == null) continue;
                if (sb.Length > 0) sb.Append(", ");
                sb.Append("{ \"id\": \"Dock").Append(i).Append("\", \"position\": ").Append(Pt(d.transform.position.x, d.transform.position.z)).Append(", \"yawDeg\": ").Append(F(Norm360(d.transform.eulerAngles.y))).Append(" }");
            }
            return sb.ToString();
        }

        static string GatesJson()
        {
            var sb = new StringBuilder();
            foreach (var g in ExhibitionLayout.GatesStationToMain())
            {
                if (sb.Length > 0) sb.Append(", ");
                sb.Append("{ \"name\": ").Append(Q(g.name)).Append(", \"x\": ").Append(F(g.position.x)).Append(", \"z\": ").Append(F(g.position.z)).Append(", \"narrow\": ").Append(g.narrow ? "true" : "false").Append(" }");
            }
            return sb.ToString();
        }

        // ---- 앱 공통 맵 형식 변환
        struct Geo { public bool circle; public float x, z, w, d, yaw, r; }

        static bool GeoOf(Collider col, out Geo g)
        {
            g = new Geo();
            var t = col.transform;
            Vector3 e = t.eulerAngles;
            bool upright = Mathf.Abs(Mathf.DeltaAngle(e.x, 0f)) < 0.5f && Mathf.Abs(Mathf.DeltaAngle(e.z, 0f)) < 0.5f;
            var box = col as BoxCollider;
            var cap = col as CapsuleCollider;
            if (box != null && upright)
            {
                Vector3 c = t.TransformPoint(box.center); Vector3 s = Vector3.Scale(box.size, t.lossyScale);
                g.x = c.x; g.z = c.z; g.w = Mathf.Abs(s.x); g.d = Mathf.Abs(s.z); g.yaw = e.y; return true;
            }
            if (cap != null && upright && cap.direction == 1)
            {
                Vector3 c = t.TransformPoint(cap.center);
                g.circle = true; g.x = c.x; g.z = c.z; g.r = cap.radius * Mathf.Max(Mathf.Abs(t.lossyScale.x), Mathf.Abs(t.lossyScale.z)); return true;
            }
            Bounds b = col.bounds;
            g.x = b.center.x; g.z = b.center.z; g.w = b.size.x; g.d = b.size.z; g.yaw = 0f; return true;
        }

        /// <summary>앱 ID 규칙 ^[A-Za-z0-9][A-Za-z0-9_-]{0,63}$</summary>
        static string MfId(string prefix, int n, string name)
        {
            var sb = new StringBuilder(prefix);
            if (n > 0) sb.Append('-').Append(n.ToString("000"));
            sb.Append('-');
            foreach (char ch in name ?? "") sb.Append((ch < 128 && char.IsLetterOrDigit(ch)) || ch == '-' || ch == '_' ? ch : '_');
            string r = sb.ToString();
            return r.Length > 64 ? r.Substring(0, 64) : r;
        }

        static Vector2 ClampMap(Vector2 p) { return new Vector2(Mathf.Clamp(p.x, 0f, W), Mathf.Clamp(p.y, 0f, D)); }
        static string Pt(float x, float z) { return "{ \"x\": " + F(x) + ", \"z\": " + F(z) + " }"; }

        static void MfWall(StringBuilder sb, ref int n, string id, string kind, Geo g)
        {
            if (g.circle) return;
            float y = g.yaw * Mathf.Deg2Rad;
            Vector2 right = new Vector2(Mathf.Cos(y), -Mathf.Sin(y)), fwd = new Vector2(Mathf.Sin(y), Mathf.Cos(y));
            bool alongZ = g.d >= g.w;
            Vector2 axis = alongZ ? fwd : right;
            float len = alongZ ? g.d : g.w, th = alongZ ? g.w : g.d;
            Vector2 c = new Vector2(g.x, g.z);
            Vector2 a = ClampMap(c - axis * len * 0.5f), b = ClampMap(c + axis * len * 0.5f);
            if ((a - b).magnitude < 0.01f) return;
            Sep(sb, ref n).Append("{ \"id\": ").Append(Q(id)).Append(", \"kind\": \"").Append(kind).Append("\", \"from\": ").Append(Pt(a.x, a.y)).Append(", \"to\": ").Append(Pt(b.x, b.y))
                .Append(", \"thickness\": ").Append(F(Mathf.Max(0.01f, th))).Append(" }");
        }

        static void MfPlinth(StringBuilder sb, ref int n, string id, Geo g)
        {
            var pts = new List<Vector2>();
            if (g.circle)
                for (int k = 0; k < 12; k++) { float a = k * Mathf.PI / 6f; pts.Add(ClampMap(new Vector2(g.x + Mathf.Cos(a) * g.r, g.z + Mathf.Sin(a) * g.r))); }
            else
            {
                float y = g.yaw * Mathf.Deg2Rad;
                Vector2 right = new Vector2(Mathf.Cos(y), -Mathf.Sin(y)) * (g.w * 0.5f), fwd = new Vector2(Mathf.Sin(y), Mathf.Cos(y)) * (g.d * 0.5f), c = new Vector2(g.x, g.z);
                pts.Add(ClampMap(c - right - fwd)); pts.Add(ClampMap(c + right - fwd)); pts.Add(ClampMap(c + right + fwd)); pts.Add(ClampMap(c - right + fwd));
            }
            float area = 0f;
            for (int k = 0; k < pts.Count; k++) { var p = pts[k]; var q = pts[(k + 1) % pts.Count]; area += p.x * q.y - q.x * p.y; }
            if (Mathf.Abs(area) < 1e-4f) return;
            Sep(sb, ref n).Append("{ \"id\": ").Append(Q(id)).Append(", \"footprint\": [");
            for (int k = 0; k < pts.Count; k++) sb.Append(k > 0 ? ", " : "").Append(Pt(pts[k].x, pts[k].y));
            sb.Append("] }");
        }

        static string ZoneJson(string id, float x0, float z0, float x1, float z1) { return "{ \"id\": \"" + id + "\", \"rect\": " + RectJson(x0, z0, x1, z1) + " }"; }
        static string RectJson(float x0, float z0, float x1, float z1) { return "{ \"x0\": " + F(x0) + ", \"z0\": " + F(z0) + ", \"x1\": " + F(x1) + ", \"z1\": " + F(z1) + " }"; }

        static StringBuilder Sep(StringBuilder sb, ref int n) { if (n++ > 0) sb.Append(",\n"); sb.Append("      "); return sb; }

        static string PathOf(Transform t)
        {
            var parts = new List<string>();
            for (var p = t; p != null; p = p.parent) parts.Add(p.name);
            parts.Reverse();
            return string.Join("/", parts.ToArray());
        }

        static float Length(List<Vector3> leg) { float L = 0f; for (int i = 1; i < leg.Count; i++) L += (leg[i] - leg[i - 1]).magnitude; return L; }
        static float Norm360(float a) { a %= 360f; if (a < 0f) a += 360f; if (a > 359.995f) a = 0f; return a; }
        static string F(float v) { return (Mathf.Abs(v) < 0.0005f ? 0f : v).ToString("0.###", CultureInfo.InvariantCulture); }

        static string Q(string s)
        {
            if (s == null) return "null";
            var sb = new StringBuilder("\"");
            foreach (char ch in s)
            {
                if (ch == '"' || ch == '\\') sb.Append('\\').Append(ch);
                else if (ch == '\n') sb.Append("\\n");
                else if (ch < 0x20) sb.Append("\\u").Append(((int)ch).ToString("x4"));
                else sb.Append(ch);
            }
            return sb.Append('"').ToString();
        }

        static string ShortHash(string s)
        {
            using (var sha = System.Security.Cryptography.SHA1.Create())
            {
                var h = sha.ComputeHash(Encoding.UTF8.GetBytes(s));
                var sb = new StringBuilder();
                for (int i = 0; i < 4; i++) sb.Append(h[i].ToString("x2"));
                return sb.ToString();
            }
        }
    }
}
