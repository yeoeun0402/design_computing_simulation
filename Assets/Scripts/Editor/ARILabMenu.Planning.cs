// ARI Unity Lab - 관리 앱 "새 전시 동선 생성" 연결 (PLANNING_EXCHANGE.md 계약, 2026-11-18)
//   11. ari_plan_request.json → 계산용 씬 Assets/Scenes/Plans/ARI_Plan_<전시>_<요청>.unity 생성 → ari_plan_result.json
//       · 지금 열린 씬 = 참조 씬. 요청의 referenceScene.revision 과 메뉴 10 과 같은 방식으로 다시 구한 버전이 같아야 함
//       · 참조 씬은 수정하지 않는다. 작품 설정만 복사해 계산용 씬에서 새 설치 맵 위에 세운다 (ARILabPlanningEngine)
//       · 결과 파일은 요청 파일과 같은 폴더에 저장, 끝나면 참조 씬으로 돌아갈지 고름
//   12. ari_plan_approved.json → 같은 요청의 계산용 씬을 열어 AriPlanningExchange.LoadApproved 로 버전 대조
//       → 승인된 구간 경로를 DocentRoute (승인) 로, 해설 위치를 ApprovedStops 로 계산용 씬에 저장
//   확인 중(이 메뉴 범위 밖): 설치팀 원본 형식, 승인 동선으로 로봇 · 관람객 · 터치스크린 콘텐츠를 Play 하는 씬 구성, 수동 조종 안전층
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using AriManagement;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

#pragma warning disable 0618
namespace ARILab.EditorTools
{
    public static partial class ARILabMenu
    {
        const string PlanSceneFolder = "Assets/Scenes/Plans";

        static string ExportsDir { get { return Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Exports")); } }

        static string SafeName(string s)
        {
            var sb = new StringBuilder();
            foreach (char c in s ?? "") sb.Append(char.IsLetterOrDigit(c) || c == '-' || c == '_' ? c : '_');
            string r = sb.ToString();
            return r.Length > 40 ? r.Substring(0, 40) : r;
        }

        static string PlanScenePath(string exhibitionId, string requestId)
        {
            return PlanSceneFolder + "/ARI_Plan_" + SafeName(exhibitionId) + "_" + SafeName(requestId) + ".unity";
        }

        // ================================================================== 11. 계산
        [MenuItem("ARI Lab/11. 새 전시 동선 계산 (ari_plan_request.json → ari_plan_result.json)", false, 110)]
        public static void PlanFromRequest()
        {
            if (EditorApplication.isPlaying) { EditorUtility.DisplayDialog("ARI Lab", "Play 를 멈춘 뒤 실행하세요.", "OK"); return; }
            if (SceneQuery.FindFirst<AriPlanInfo>() != null) { EditorUtility.DisplayDialog("ARI Lab", "지금 열린 씬은 계산용 씬입니다. 참조 씬(ARI_Exhibition)을 연 뒤 실행하세요.", "OK"); return; }
            var scene = SceneManager.GetActiveScene();
            if (SceneQuery.FindAll<Exhibit>().Count == 0) { EditorUtility.DisplayDialog("ARI Lab", "참조 씬에 작품(Exhibit)이 없습니다.", "OK"); return; }
            Directory.CreateDirectory(ExportsDir);
            string path = EditorUtility.OpenFilePanel("관리 앱 계산 요청 (ari_plan_request.json)", ExportsDir, "json");
            if (string.IsNullOrEmpty(path)) return;
            if (scene.isDirty)
            {
                if (!EditorUtility.DisplayDialog("ARI Lab", "참조 씬에 저장하지 않은 변경이 있습니다. 씬 버전은 저장된 파일로 대조하므로 먼저 저장합니다.", "저장 후 계속", "취소")) return;
                EditorSceneManager.SaveScene(scene);
            }

            // ---- 참조 씬 버전 (메뉴 10 과 같은 계산) · 요청 검증
            string exportJson, refRevision, layoutHash;
            BuildAppExport(scene, out exportJson, out refRevision, out layoutHash);
            string text = File.ReadAllText(path);
            AriPlanningRequest req;
            try { req = AriPlanningExchange.LoadRequest(path, scene.name, refRevision); }
            catch (Exception e)
            {
                var peek = SafePeek<AriPlanningRequest>(text);
                string want = peek != null && peek.referenceScene != null ? peek.referenceScene.name + " / " + peek.referenceScene.revision : "(없음)";
                EditorUtility.DisplayDialog("ARI Lab", "요청 파일을 쓸 수 없습니다: " + e.Message + "\n\n요청의 참조 씬: " + want + "\n지금 씬: " + scene.name + " / " + refRevision +
                                            "\n\n버전이 다르면 메뉴 10 으로 다시 내보내 앱에 올린 뒤 계산 요청을 새로 받으세요.", "OK");
                return;
            }
            string refPath = scene.path;
            string sourceName = scene.name;
            AriPlanningResult result;
            ARILabPlanningEngine engine;
            string planPath;
            try { result = CalculateScenePlan(scene, req, refRevision, out engine, out planPath); }
            catch (Exception error)
            {
                Debug.LogException(error);
                if (SceneManager.GetActiveScene().path != refPath) EditorSceneManager.OpenScene(refPath);
                EditorUtility.DisplayDialog("ARI Lab", "계산 실패: " + error.Message, "OK");
                return;
            }

            string outPath = Path.Combine(Path.GetDirectoryName(path), "ari_plan_result.json");
            string saveError = null;
            try { AriPlanningExchange.SaveResult(outPath, req, result); }
            catch (Exception error) { saveError = error.Message; }

            // ---- 보고
            var sb = new StringBuilder();
            sb.Append("[ARI Lab] 새 전시 동선 계산 ").Append(saveError == null ? "완료 → " + outPath : "결과 검증 실패: " + saveError).Append('\n');
            sb.Append("  참조 씬 ").Append(sourceName).Append(" / ").Append(refRevision).Append('\n');
            sb.Append("  적용 배치 ").Append(result.scene.revision).Append("  (계산용 씬 ").Append(planPath).Append(")\n");
            sb.Append("  집결: ").Append(engine.gatherSource).Append(" · 퇴장: ").Append(engine.exitSource).Append('\n');
            for (int i = 0; i < result.stops.Length; i++)
            {
                var s = result.stops[i];
                sb.Append("  ").Append(i + 1).Append(". ").Append(s.exhibitId).Append(" (Unity ").Append(s.unityOrder).Append(") x ").Append(F(s.x)).Append(" z ").Append(F(s.z))
                  .Append(" yaw ").Append(F(s.yawDeg)).Append(s.stopCellBlocked ? " · 막힌 칸" : "").Append('\n');
            }
            int bad = 0;
            foreach (var g in result.segments) { if (!g.reachable) bad++; sb.Append("  구간 ").Append(g.from).Append(" → ").Append(g.to).Append(g.reachable ? " 도달" : " 도달 불가").Append(" (점 ").Append(g.points.Length).Append(")\n"); }
            foreach (var n in engine.notes) sb.Append("  참고: ").Append(n).Append('\n');
            Debug.Log(sb.ToString());
            bool stay = EditorUtility.DisplayDialog("ARI Lab", (saveError == null ? "ari_plan_result.json 저장 완료" : "결과 파일 검증 실패: " + saveError) +
                "\n작품 " + result.stops.Length + "점 · 도달 불가 구간 " + bad + "개\n자세한 내용은 Console.", "계산용 씬 보기", "참조 씬으로 돌아가기");
            if (!stay) EditorSceneManager.OpenScene(refPath);
        }

        static AriPlanningResult CalculateScenePlan(Scene scene, AriPlanningRequest req, string refRevision,
            out ARILabPlanningEngine engine, out string planPath)
        {
            // ---- 참조 씬 값 복사 (참조 씬은 수정하지 않음)
            var refs = new List<ARILabPlanningEngine.ReferenceExhibit>();
            foreach (var ex in SceneQuery.FindAll<Exhibit>())
                refs.Add(new ARILabPlanningEngine.ReferenceExhibit { order = ex.order, json = JsonUtility.ToJson(ex), position = ex.transform.position, rotation = ex.transform.rotation });
            var docent = SceneQuery.FindFirst<DocentTour>();
            Vector3 gatherRef = docent != null ? docent.gatherRobotPosition : ExhibitionLayout.GatherRobotPosition;
            var exitGo = docent != null && docent.exitPoint != null ? docent.exitPoint.gameObject : GameObject.Find("ExitPoint");
            Vector3 exitRef = exitGo != null ? exitGo.transform.position : new Vector3(57f, 0f, 6.5f);
            float wallGap = docent != null ? docent.wallGap : 3f;
            string refPath = scene.path;

            // ---- 계산용 씬
            var plan = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var eGo = new GameObject("ARI_PlanEngine");
            engine = eGo.AddComponent<ARILabPlanningEngine>();
            var info = eGo.AddComponent<AriPlanInfo>();
            engine.reference = refs;
            engine.referenceGatherWorld = gatherRef;
            engine.referenceExitWorld = exitRef;
            engine.wallGap = wallGap;
            engine.doors = new List<AriWall>(req.map.doors ?? Array.Empty<AriWall>());
            var result = engine.Calculate(req);

            // ---- 새 설치 배치 버전 (맵 · 작품 연결 · 계산된 해설 위치로 정해짐)
            var key = new StringBuilder(JsonUtility.ToJson(req.map));
            foreach (var b in req.bindings) key.Append('|').Append(b.exhibitId).Append(',').Append(b.installationExhibitId).Append(',').Append(b.unityOrder);
            foreach (var s in result.stops) key.Append('|').Append(F(s.x)).Append(',').Append(F(s.z)).Append(',').Append(F(s.yawDeg));
            string applied = req.referenceScene.name + "+plan " + req.map.mapId + " r" + req.map.revision + " · " + req.requestId + " · layout " + ShortHash(key.ToString());
            result.scene = new AriPlanScene { name = req.referenceScene.name, revision = applied };

            info.referenceSceneName = req.referenceScene.name; info.referenceSceneRevision = refRevision; info.referenceScenePath = refPath;
            info.requestId = req.requestId; info.exhibitionId = req.exhibitionId; info.mapId = req.map.mapId; info.mapRevision = req.map.revision;
            info.appliedRevision = applied; info.calculatedAt = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:sszzz");
            info.resultJson = JsonUtility.ToJson(result, true);
            DrawPlanMarkers(eGo.transform, req, result, "PlanReview (계산 결과)", new Color(0.2f, 0.75f, 1f));

            AriPlanningExchange.ValidateResult(req, result, false);
            if (!AssetDatabase.IsValidFolder(PlanSceneFolder)) AssetDatabase.CreateFolder("Assets/Scenes", "Plans");
            planPath = PlanScenePath(req.exhibitionId, req.requestId);
            if (!EditorSceneManager.SaveScene(plan, planPath))
                throw new IOException("계산용 씬을 저장할 수 없습니다.");
            return result;
        }

        // ================================================================== 12. 승인 파일
        [MenuItem("ARI Lab/12. 승인한 전시 동선 적용 (ari_plan_approved.json)", false, 111)]
        public static void ApplyApprovedPlan()
        {
            if (EditorApplication.isPlaying) { EditorUtility.DisplayDialog("ARI Lab", "Play 를 멈춘 뒤 실행하세요.", "OK"); return; }
            string path = EditorUtility.OpenFilePanel("관리 앱 승인 파일 (ari_plan_approved.json)", ExportsDir, "json");
            if (string.IsNullOrEmpty(path)) return;
            string text = File.ReadAllText(path);
            var peek = SafePeek<AriApprovedPlan>(text);
            if (peek == null || peek.request == null) { EditorUtility.DisplayDialog("ARI Lab", "승인 파일 형식이 아닙니다.", "OK"); return; }
            string planPath = PlanScenePath(peek.request.exhibitionId, peek.request.requestId);
            if (!File.Exists(Path.GetFullPath(Path.Combine(Application.dataPath, "..", planPath))))
            { EditorUtility.DisplayDialog("ARI Lab", "이 승인 파일의 계산용 씬이 없습니다:\n" + planPath + "\n같은 요청을 메뉴 11 로 먼저 계산하세요.", "OK"); return; }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var sc = EditorSceneManager.OpenScene(planPath);
            var info = SceneQuery.FindFirst<AriPlanInfo>();
            if (info == null) { EditorUtility.DisplayDialog("ARI Lab", "계산용 씬 정보(AriPlanInfo)가 없습니다.", "OK"); return; }
            AriApprovedPlan ap;
            try { ap = AriPlanningExchange.LoadApproved(path, info.referenceSceneName, info.appliedRevision); }
            catch (Exception e) { EditorUtility.DisplayDialog("ARI Lab", "승인 파일 검증 실패: " + e.Message + "\n이 씬의 배치 버전: " + info.appliedRevision, "OK"); return; }
            // 이 씬이 계산한 결과와 같은지
            var mine = SafePeek<AriPlanningResult>(info.resultJson);
            if (mine != null)
                for (int i = 0; i < mine.stops.Length && i < ap.result.stops.Length; i++)
                {
                    var a = mine.stops[i]; var b = ap.result.stops[i];
                    if (a.exhibitId != b.exhibitId || Mathf.Abs(a.x - b.x) > 0.01f || Mathf.Abs(a.z - b.z) > 0.01f || Mathf.Abs(Mathf.DeltaAngle(a.yawDeg, b.yawDeg)) > 0.1f)
                    { EditorUtility.DisplayDialog("ARI Lab", "승인 파일의 " + b.exhibitId + " 해설 위치가 이 씬에서 계산한 값과 다릅니다. 앱에서 다시 계산 요청을 받으세요.", "OK"); return; }
                }

            try
            {
                Selection.activeGameObject = ApplyPlanToScene(sc, info, ap, text).gameObject;
                Debug.Log("[ARI Lab] 승인 동선 적용 → " + planPath + " · " + info.appliedRevision);
            }
            catch (IOException error) { EditorUtility.DisplayDialog("ARI Lab", error.Message, "OK"); }
        }

        static DocentRoute ApplyPlanToScene(Scene sc, AriPlanInfo info, AriApprovedPlan ap, string text)
        {
            // ---- 적용: 승인 경로 · 해설 위치를 계산용 씬에 저장
            foreach (var n in new[] { "DocentRoute (승인)", "ApprovedStops" }) { var o = GameObject.Find(n); if (o != null) Undo.DestroyObjectImmediate(o); }
            var map = ap.request.map;
            Vector3 O = new Vector3(map.origin.x, 0f, map.origin.z);
            var legs = new List<List<Vector3>>(); var names = new List<string>();
            foreach (var g in ap.result.segments)
            {
                var leg = new List<Vector3>();
                foreach (var p in g.points) leg.Add(O + new Vector3(p.x, 0f, p.z));
                legs.Add(leg); names.Add(g.from + " → " + g.to);
            }
            var route = DocentRoute.CreateObject("DocentRoute (승인)", legs, names);
            Undo.RegisterCreatedObjectUndo(route.gameObject, "Approved route");
            var stopsRoot = new GameObject("ApprovedStops");
            Undo.RegisterCreatedObjectUndo(stopsRoot, "Approved stops");
            foreach (var s in ap.result.stops)
            {
                var go = new GameObject(s.exhibitId);
                go.transform.SetParent(stopsRoot.transform, false);
                go.transform.SetPositionAndRotation(O + new Vector3(s.x, 0f, s.z), Quaternion.Euler(0f, s.yawDeg, 0f));
            }
            info.approvedJson = text;
            info.approvedAt = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:sszzz");
            EditorUtility.SetDirty(info);
            EditorSceneManager.MarkSceneDirty(sc);
            if (!EditorSceneManager.SaveScene(sc))
                throw new IOException("승인 동선을 계산용 씬에 저장할 수 없습니다.");
            return route;
        }

        // ------------------------------------------------------------------ 도우미
        static T SafePeek<T>(string text) where T : class
        {
            try { return JsonUtility.FromJson<T>(text); } catch { return null; }
        }

        /// <summary>검토용 표시: 해설 위치(원기둥 + 방향 막대) · 구간 선. 콜라이더 없음</summary>
        static void DrawPlanMarkers(Transform parent, AriPlanningRequest req, AriPlanningResult res, string name, Color color)
        {
            var root = new GameObject(name).transform;
            root.SetParent(parent, false);
            Vector3 O = new Vector3(req.map.origin.x, 0f, req.map.origin.z);
            var mat = ARIMaterials.Unlit(color);
            var bad = ARIMaterials.Unlit(new Color(1f, 0.25f, 0.2f));
            for (int i = 0; i < res.stops.Length; i++)
            {
                var s = res.stops[i];
                var c = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                c.name = (i + 1) + ". " + s.exhibitId;
                UnityEngine.Object.DestroyImmediate(c.GetComponent<Collider>());
                c.transform.SetParent(root, false);
                c.transform.position = O + new Vector3(s.x, 0.02f, s.z);
                c.transform.localScale = new Vector3(0.6f, 0.02f, 0.6f);
                c.GetComponent<Renderer>().sharedMaterial = s.stopCellBlocked ? bad : mat;
                var arrow = GameObject.CreatePrimitive(PrimitiveType.Cube);
                arrow.name = "yaw " + F(s.yawDeg);
                UnityEngine.Object.DestroyImmediate(arrow.GetComponent<Collider>());
                arrow.transform.SetParent(root, false);
                Quaternion q = Quaternion.Euler(0f, s.yawDeg, 0f);
                arrow.transform.SetPositionAndRotation(O + new Vector3(s.x, 0.05f, s.z) + q * Vector3.forward * 0.5f, q);
                arrow.transform.localScale = new Vector3(0.08f, 0.04f, 0.7f);
                arrow.GetComponent<Renderer>().sharedMaterial = mat;
            }
            foreach (var g in res.segments)
            {
                var leg = new GameObject("Segment " + g.from + " → " + g.to + (g.reachable ? "" : " (도달 불가)"));
                leg.transform.SetParent(root, false);
                var lr = leg.AddComponent<LineRenderer>();
                lr.useWorldSpace = true; lr.widthMultiplier = 0.08f; lr.sharedMaterial = g.reachable ? mat : bad;
                lr.positionCount = g.points.Length;
                for (int k = 0; k < g.points.Length; k++) lr.SetPosition(k, O + new Vector3(g.points[k].x, 0.06f, g.points[k].z));
            }
        }
    }
}
