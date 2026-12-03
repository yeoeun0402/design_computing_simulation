// DCS: 조각상(네페르티티 흉상) 바로 세우기 (2026-11-30)
//   문제: FBX 가 Z-up 이라 ARI 메뉴(2. 작품)로 만든 흉상이 다이 위에 얼굴을 바닥으로 하고 누워 있었음 (왕관이 관람객 쪽).
//   수정: 세로로 세워(X축 +90°) 얼굴이 작품 정면(관람객 쪽 = Exhibit.forward)을 보게 하고, 높이를 맞춘 뒤 다이 윗면 가운데에 다시 올림.
//   메뉴 DCS ▸ 작품 ▸ 조각상 바로 세우기. 이미 서 있으면 아무것도 하지 않음 (여러 번 눌러도 안전).
//   명령줄: -executeMethod DCS.EditorTools.DcsStatueFix.RunAndSave
using ARILab;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DCS.EditorTools
{
    public static class DcsStatueFix
    {
        const string ScenePath = "Assets/Scenes/ARI_Exhibition.unity";
        const float BustHeight = 0.55f;

        [MenuItem("DCS/작품/조각상 바로 세우기 (얼굴이 관람객 쪽)", false, 40)]
        static void Menu()
        {
            string msg = Fix();
            if (msg.StartsWith("수정")) EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            EditorUtility.DisplayDialog("DCS", msg + (msg.StartsWith("수정") ? "\n\n씬을 저장하세요 (Ctrl+S)." : ""), "OK");
        }

        public static void RunAndSave()
        {
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            string msg = Fix();
            Debug.Log("[StatueFix] " + msg);
            if (msg.StartsWith("수정")) EditorSceneManager.SaveScene(scene);
            EditorApplication.Exit(msg.StartsWith("실패") ? 1 : 0);
        }

        public static string Fix()
        {
            Exhibit ex = null;
            foreach (var e in Object.FindObjectsByType<Exhibit>(FindObjectsInactive.Include))
                if (e.kind == Exhibit.Kind.Sculpture) { ex = e; break; }
            if (ex == null) return "실패: 조각상 작품(Exhibit Sculpture)이 없습니다";
            Transform bust = ex.transform.Find("Nefertiti");
            if (bust == null) return "실패: " + ex.name + " 아래 Nefertiti 가 없습니다";

            Vector3 front = ex.transform.forward; front.y = 0f; front.Normalize();
            var mesh = bust.GetComponentInChildren<MeshFilter>();
            if (mesh == null || mesh.sharedMesh == null) return "실패: 흉상 메시가 없습니다";

            // 지금 흉상의 "위"(왕관 쪽) 방향 = 메시 로컬 축 중 가장 긴 축을 월드로. 이미 위를 보면 그대로 둠
            Bounds lb = mesh.sharedMesh.bounds;
            Vector3 longAxis = lb.size.x >= lb.size.y && lb.size.x >= lb.size.z ? Vector3.right : lb.size.y >= lb.size.z ? Vector3.up : Vector3.forward;
            Vector3 worldLong = mesh.transform.TransformDirection(longAxis).normalized;
            if (Mathf.Abs(Vector3.Dot(worldLong, Vector3.up)) > 0.9f && Vector3.Dot(FaceDir(mesh), front) > 0.5f)
                return "이미 바로 서 있습니다 (변경 없음)";

            Undo.RecordObject(bust, "Stand statue upright");
            Bounds before = RendererBounds(bust.gameObject);
            float dieTop = before.min.y;
            Vector3 centerXZ = new Vector3(before.center.x, 0f, before.center.z);

            // 누운 흉상: 왕관이 정면(-front), 얼굴이 아래 → 정면 축을 기준으로 90° 세우면 왕관이 위, 얼굴이 정면
            //   (front=-z 이면 +x 축으로 +90°: 정면(-z)을 향하던 왕관 → 위, 아래(-y)를 향하던 얼굴 → 정면)
            Vector3 axis = Vector3.Cross(front, Vector3.up);
            bust.rotation = Quaternion.AngleAxis(90f, axis) * bust.rotation;
            Vector3 nowLong = mesh.transform.TransformDirection(longAxis).normalized;
            if (Mathf.Abs(Vector3.Dot(nowLong, Vector3.up)) < 0.7f) return "실패: 세운 뒤에도 흉상의 긴 축이 세로가 아닙니다 (Undo 로 되돌리세요)";
            // 세운 뒤 왕관이 아래로 갔으면(모델마다 다를 수 있음) 반대로
            if (RendererBounds(bust.gameObject).size.y < 1e-4f) return "실패: 흉상 크기를 잴 수 없습니다";
            if (Vector3.Dot(FaceDir(mesh), front) < 0f) bust.rotation = Quaternion.AngleAxis(180f, Vector3.up) * bust.rotation;

            // 높이 맞추고 다이 윗면 가운데에 올림
            Bounds b = RendererBounds(bust.gameObject);
            bust.localScale *= BustHeight / b.size.y;
            b = RendererBounds(bust.gameObject);
            bust.position += new Vector3(centerXZ.x - b.center.x, dieTop - b.min.y, centerXZ.z - b.center.z);
            foreach (var mc in bust.GetComponentsInChildren<MeshCollider>()) { mc.enabled = false; mc.enabled = true; }
            Physics.SyncTransforms();
            return "수정: " + ex.name + " 흉상을 세워 관람객 쪽(" + front.ToString("F0") + ")을 보게 했습니다. 높이 " + BustHeight + " m";
        }

        /// <summary>얼굴 방향 추정: 흉상 아래쪽 절반(목·얼굴)의 정점 무게중심이 전체 중심에서 어느 쪽으로 치우쳤나 (얼굴·코가 앞으로 나옴, 왕관은 뒤로 뻗음)</summary>
        static Vector3 FaceDir(MeshFilter mf)
        {
            var v = mf.sharedMesh.vertices;
            var tr = mf.transform;
            Vector3 c = Vector3.zero; float minY = float.MaxValue, maxY = float.MinValue;
            var w = new Vector3[v.Length];
            for (int i = 0; i < v.Length; i++) { w[i] = tr.TransformPoint(v[i]); c += w[i]; minY = Mathf.Min(minY, w[i].y); maxY = Mathf.Max(maxY, w[i].y); }
            c /= Mathf.Max(1, v.Length);
            // 왕관(위 40 %)은 뒤로 뻗고, 그 아래 얼굴은 앞으로 나옴 → 위 40 % 중심에서 아래 60 % 중심으로 가는 수평 방향 = 얼굴 쪽
            float cut = Mathf.Lerp(minY, maxY, 0.6f);
            Vector3 top = Vector3.zero, low = Vector3.zero; int nt = 0, nl = 0;
            for (int i = 0; i < w.Length; i++) { if (w[i].y > cut) { top += w[i]; nt++; } else { low += w[i]; nl++; } }
            if (nt == 0 || nl == 0) return Vector3.zero;
            Vector3 d = low / nl - top / nt; d.y = 0f;
            return d.sqrMagnitude > 1e-8f ? d.normalized : Vector3.zero;
        }

        static Bounds RendererBounds(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.zero);
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }
    }
}
