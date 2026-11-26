// DCS - ReachyDcsSetup: Reachy 2 인포데스크를 ARI 전시장 씬에 배치하는 에디터 도구 (2026-11-26)
//   메뉴  DCS ▸ Reachy ▸ 1. 씬에 배치          : 재질 URP 변환 → 기존 Reachy_InfoStation 지우고 새로 배치 → 동선 점검 → 씬 저장
//         DCS ▸ Reachy ▸ 2. 동선 점검          : 관람객 동선이 벽·물체에 막히는지 검사 (Console 에 결과)
//         DCS ▸ Reachy ▸ Reachy 재질 URP 변환  : Reachy2/Materials 의 Built-in Standard 재질 → URP Lit
//   명령줄 (Unity 가 이 프로젝트를 열고 있지 않을 때)
//     Unity -batchmode -projectPath ~/DCS -executeMethod ReachyExhibition.EditorTools.ReachyDcsSetup.Batch -quit -logFile -
//
//   배치 (ARI 좌표 x = 서→동, z = 남→북)  — 2026-11-26 수정: Reachy 전용 데스크를 없애고 ARI 안내데스크(InfoDesk_L) 에 배치
//     Reachy 는 InfoDesk_L 긴 카운터(Desk_Long) 뒤 가운데, 카운터에서 0.30 m 떨어져 남쪽(왼쪽 입구) 을 바라봄.
//     위치·높이는 씬의 카운터 상판에서 계산 (ARI 기본값: Reachy (10.25, 0, 9.93), 상판 0.94 m).
//     카운터가 원본 Reachy 데스크 로봇 쪽 상판(0.68 m)보다 높은 만큼(0.26 m) 카운터 뒤에 받침을 두고 그 위에 Reachy 를 세움
//     → 팜플렛(로봇 앞 0.70 m, 상판 위)과 관람객 수령 자리는 원본 ReachyExhibitionVR 씬의 Reachy 기준 상대 위치 그대로.
using System.Collections.Generic;
using System.IO;
using Reachy2Controller;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace ReachyExhibition.EditorTools
{
    public static class ReachyDcsSetup
    {
        public const string ScenePath = "Assets/Scenes/ARI_Exhibition.unity";
        const string PrefabPath = "Assets/Reachy2/Prefabs/Reachy2.prefab";
        const string MaterialFolder = "Assets/Reachy2/Materials";
        const string OwnMaterials = "Assets/ReachyExhibition/Materials";
        const string RootName = "Reachy_InfoStation";
        const string CounterTopPath = "Information/InfoDesk_L/Desk_Long/Top";
        /// <summary>원본 Reachy 데스크의 로봇 쪽 상판 높이 (Reachy 바닥 기준). 녹화 클립이 이 높이에서 종이를 집음</summary>
        const float OriginalRobotSideTop = 0.68f;
        /// <summary>Reachy 중심 ~ 카운터 뒷면(로봇 쪽) 거리. Reachy 바닥판 앞 끝이 중심에서 0.25 m</summary>
        const float CounterGap = 0.30f;
        /// <summary>카운터를 찾지 못했을 때 쓰는 ARI 기본값 (Desk_Long 가운데 뒤)</summary>
        public static readonly Vector3 StationPosition = new Vector3(10.25f, 0f, 9.93f);
        public static readonly float StationYaw = 180f;

        // ------------------------------------------------------------ 메뉴
        [MenuItem("DCS/Reachy/1. 씬에 배치 (ARI 안내데스크)", false, 10)]
        static void MenuApply()
        {
            if (EditorApplication.isPlaying) { EditorUtility.DisplayDialog("Reachy", "Play 를 멈춘 뒤 실행하세요.", "확인"); return; }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            int problems = Apply(true);
            EditorUtility.DisplayDialog("Reachy 배치", problems == 0 ? "배치 완료, 동선 점검 이상 없음.\nPlay → [5] 로 Reachy 화면." : "배치 완료. 동선 점검 경고 " + problems + "개 — Console 을 확인하세요.", "확인");
        }

        [MenuItem("DCS/Reachy/2. 동선 점검", false, 11)]
        static void MenuValidate()
        {
            var station = Object.FindAnyObjectByType<ReachyStation>();
            if (station == null) { Debug.LogWarning("[Reachy setup] Reachy_InfoStation 이 씬에 없습니다. 먼저 1. 씬에 배치"); return; }
            int n = Validate(station);
            Debug.Log(n == 0 ? "[Reachy setup] 동선 점검: 이상 없음" : "[Reachy setup] 동선 점검: 경고 " + n + "개");
        }

        [MenuItem("DCS/Reachy/Reachy 재질 URP 변환", false, 30)]
        static void MenuConvert() { Debug.Log("[Reachy setup] URP 로 바꾼 재질: " + ConvertMaterials()); }

        /// <summary>명령줄 진입점: 배치 + 점검 + 저장. 점검 경고가 있어도 저장은 하고 로그로 알림</summary>
        public static void Batch()
        {
            int problems = Apply(true);
            Debug.Log("[Reachy setup] BATCH DONE problems=" + problems);
        }

        // ------------------------------------------------------------ 배치
        public static int Apply(bool save)
        {
            ConvertMaterials();
            var scene = SceneManager.GetActiveScene();
            if (scene.path != ScenePath) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

            foreach (var old in Object.FindObjectsByType<ReachyStation>(FindObjectsInactive.Include))
                Object.DestroyImmediate(old.gameObject);
            var leftover = GameObject.Find(RootName);
            if (leftover != null) Object.DestroyImmediate(leftover);

            // ---- ARI 안내데스크 긴 카운터 상판에서 자리·받침 높이 계산 (카운터는 동서로 길고, 관람객은 남쪽)
            Vector3 position = StationPosition; float counterTop = 0.94f;
            var topGo = GameObject.Find(CounterTopPath);
            var topR = topGo != null ? topGo.GetComponent<Renderer>() : null;
            if (topR != null)
            {
                var b = topR.bounds;
                counterTop = b.max.y;
                position = new Vector3(b.center.x, 0f, b.max.z + CounterGap);
            }
            else Debug.LogWarning("[Reachy setup] ARI 카운터(" + CounterTopPath + ")를 찾지 못해 기본 위치 사용");
            float rise = Mathf.Max(0f, counterTop - OriginalRobotSideTop);

            var root = new GameObject(RootName);
            root.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, StationYaw, 0f));
            var station = root.AddComponent<ReachyStation>();
            station.riserHeight = rise;
            station.counterTop = counterTop;

            // ---- Reachy 2 (원본 씬의 프리팹 덮어쓰기 값: 오른 어깨 first -90°, ball 0°)
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (prefab == null) { Debug.LogError("[Reachy setup] 프리팹 없음: " + PrefabPath); return 1; }
            var robot = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            robot.name = "Reachy2_HRI";
            robot.transform.SetParent(root.transform, false);
            robot.transform.localPosition = Vector3.up * rise;
            robot.transform.localRotation = Quaternion.identity;
            foreach (var body in robot.GetComponentsInChildren<ArticulationBody>(true))
            {
                if (body.name != "r_shoulder_first_link" && body.name != "r_shoulder_ball_link") continue;
                var drive = body.xDrive;
                drive.target = body.name == "r_shoulder_first_link" ? -90f : 0f;
                body.xDrive = drive;
                body.transform.localRotation = Quaternion.identity;
                PrefabUtility.RecordPrefabInstancePropertyModifications(body);
                PrefabUtility.RecordPrefabInstancePropertyModifications(body.transform);
            }
            // AmazingHand(손) 은 원본 프리팹에서 Unity 기본 재질(Default-Material, Built-in) → URP 에서 분홍색. URP 재질로 바꿈
            var handMat = OwnMaterial("Reachy_AmazingHand", new Color(0.86f, 0.86f, 0.84f), 0.45f, 0f);
            foreach (var r in robot.GetComponentsInChildren<Renderer>(true))
            {
                var rm = r.sharedMaterials; bool changed = false;
                for (int i = 0; i < rm.Length; i++)
                    if (rm[i] == null || rm[i].name == "Default-Material" || !rm[i].shader.name.StartsWith("Universal Render Pipeline"))
                    { rm[i] = handMat; changed = true; }
                if (changed) { r.sharedMaterials = rm; PrefabUtility.RecordPrefabInstancePropertyModifications(r); }
            }
            var handover = robot.AddComponent<Reachy2PamphletHandoverTest>();
            robot.AddComponent<ReachyHandoverReplay>();

            // ---- 받침: 카운터 뒤, Reachy 바닥판(중심 ±0.3 m) 아래. 앞 끝은 카운터 몸체에 닿지 않게 0.28 m. ARI 카운터와 같은 석재
            var mats = CounterMaterials();
            if (rise > 0.005f)
            {
                var riser = new GameObject("Reachy_Riser (받침 " + Mathf.RoundToInt(rise * 100f) + " cm)").transform;
                riser.SetParent(root.transform, false);
                MakeBox("Riser_Body", riser, new Vector3(0f, (rise + 0.04f) * 0.5f, -0.085f), new Vector3(0.80f, rise - 0.04f, 0.73f), mats[0]);
                MakeBox("Riser_Plinth", riser, new Vector3(0f, 0.02f, -0.085f), new Vector3(0.74f, 0.04f, 0.67f), mats[1]);
            }

            // ---- ARI 관람객(RandomWalker·격자 지도)이 카운터 뒤를 지나갈 때 Reachy 를 피하도록 Obstacle 층 차단 상자 (보이지 않음)
            //      Reachy 팔과는 Play 시작 때 충돌을 끔 (ReachyStation.Awake)
            var block = new GameObject("Reachy_BlockVolume (ARI 관람객 회피)");
            block.transform.SetParent(root.transform, false);
            block.transform.localPosition = new Vector3(0f, 0.9f, -0.15f);
            var blockCol = block.AddComponent<BoxCollider>();
            blockCol.size = new Vector3(0.9f, 1.8f, 0.6f);
            int obstacleLayer = LayerMask.NameToLayer("Obstacle");
            if (obstacleLayer >= 0) block.layer = obstacleLayer;
            block.isStatic = true;
            station.blockVolume = blockCol;

            // ---- 팜플렛 더미 (원본: Reachy 앞 0.70 m, 로봇 쪽 상판 위 0.71~0.80, 21 x 15 cm) → ARI 카운터 상판 위. 맨 위 장이 전달용
            var paperMat = OwnMaterial("Reachy_Pamphlet", new Color(0.95f, 0.75f, 0.18f), 0.5f, 0f);
            var stack = new GameObject("Pamphlet_Stack").transform;
            stack.SetParent(root.transform, false);
            float[] heights = { 0.71f, 0.728f, 0.746f, 0.764f, 0.782f };
            for (int i = 0; i < heights.Length; i++)
                MakeBox("Pamphlet_Stack_0" + (i + 1), stack, new Vector3(0f, rise + heights[i], 0.70f), new Vector3(0.21f, 0.012f, 0.15f), paperMat);
            var top = MakeBox("Pamphlet_Handover", root.transform, new Vector3(0f, rise + 0.80f, 0.70f), new Vector3(0.21f, 0.012f, 0.15f), paperMat);

            var so = new SerializedObject(handover);
            so.FindProperty("pamphlet").objectReferenceValue = top.transform;
            so.ApplyModifiedPropertiesWithoutUndo();
            station.handover = handover;
            station.pamphlet = top.transform;

            // ---- 관람객 무리 · 세션 기록 · 화면 전환 [5]
            new GameObject("Visitor groups (정원 30)").AddComponent<ExhibitionCrowd>().transform.SetParent(root.transform, false);
            new GameObject("Session recorder (JSONL)").AddComponent<ReachyDemonstrationRecorder>().transform.SetParent(root.transform, false);
            new GameObject("Reachy view [5]").AddComponent<ReachyViewController>().transform.SetParent(root.transform, false);

            EditorSceneManager.MarkSceneDirty(scene);
            int problems = Validate(station);
            if (save) EditorSceneManager.SaveScene(scene);
            Debug.Log("[Reachy setup] 배치 완료: " + root.name + " @ " + position.ToString("F2") + " (yaw " + StationYaw + "°), ARI 카운터 상판 " + counterTop.ToString("F2") + " m, 받침 " + rise.ToString("F2") + " m, 동선 경고 " + problems);
            return problems;
        }

        static GameObject MakeBox(string name, Transform parent, Vector3 localPos, Vector3 localScale, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = localScale;
            var r = go.GetComponent<MeshRenderer>();
            if (mat != null) r.sharedMaterial = mat;
            return go;
        }

        /// <summary>받침 재질: ARI 안내데스크(InfoDesk_L) 석재·받침 재질 그대로. 없으면 어두운 회색</summary>
        static Material[] CounterMaterials()
        {
            Material body = SceneMaterial("Information/InfoDesk_L/Desk_Long/Body"), plinth = SceneMaterial("Information/InfoDesk_L/Desk_Long/Plinth");
            if (body == null) body = OwnMaterial("Reachy_Riser", new Color(0.08f, 0.08f, 0.09f), 0.4f, 0f);
            if (plinth == null) plinth = body;
            return new[] { body, plinth };
        }

        static Material SceneMaterial(string path)
        {
            var go = GameObject.Find(path);
            var r = go != null ? go.GetComponent<Renderer>() : null;
            return r != null ? r.sharedMaterial : null;
        }

        static Material OwnMaterial(string name, Color color, float smoothness, float metallic)
        {
            if (!AssetDatabase.IsValidFolder(OwnMaterials)) AssetDatabase.CreateFolder("Assets/ReachyExhibition", "Materials");
            string path = OwnMaterials + "/" + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
            m.shader = Shader.Find("Universal Render Pipeline/Lit");
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Smoothness", smoothness);
            m.SetFloat("_Metallic", metallic);
            EditorUtility.SetDirty(m);
            return m;
        }

        // ------------------------------------------------------------ 재질 Built-in Standard → URP Lit
        public static int ConvertMaterials()
        {
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            if (lit == null) { Debug.LogError("[Reachy setup] URP Lit 셰이더를 찾지 못함"); return 0; }
            int n = 0;
            foreach (var guid in AssetDatabase.FindAssets("t:Material", new[] { MaterialFolder }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var m = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (m == null || m.shader == lit) continue;
                Color c = m.HasProperty("_Color") ? m.GetColor("_Color") : Color.white;
                Texture tex = m.HasProperty("_MainTex") ? m.GetTexture("_MainTex") : null;
                Vector2 ts = m.HasProperty("_MainTex") ? m.GetTextureScale("_MainTex") : Vector2.one, to = m.HasProperty("_MainTex") ? m.GetTextureOffset("_MainTex") : Vector2.zero;
                float gloss = m.HasProperty("_Glossiness") ? m.GetFloat("_Glossiness") : 0.5f;
                float metal = m.HasProperty("_Metallic") ? m.GetFloat("_Metallic") : 0f;
                float mode = m.HasProperty("_Mode") ? m.GetFloat("_Mode") : 0f;
                m.shader = lit;
                m.SetColor("_BaseColor", c);
                if (tex != null) { m.SetTexture("_BaseMap", tex); m.SetTextureScale("_BaseMap", ts); m.SetTextureOffset("_BaseMap", to); }
                m.SetFloat("_Smoothness", gloss);
                m.SetFloat("_Metallic", metal);
                if (mode >= 2f) MakeTransparent(m); else MakeOpaque(m);
                EditorUtility.SetDirty(m);
                n++;
            }
            if (n > 0) AssetDatabase.SaveAssets();
            return n;
        }

        static void MakeOpaque(Material m)
        {
            m.SetFloat("_Surface", 0f);
            m.SetOverrideTag("RenderType", "Opaque");
            m.SetFloat("_SrcBlend", (float)BlendMode.One);
            m.SetFloat("_DstBlend", (float)BlendMode.Zero);
            m.SetFloat("_ZWrite", 1f);
            m.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = -1;
        }

        static void MakeTransparent(Material m)
        {
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            if (m.HasProperty("_SrcBlendAlpha")) m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            if (m.HasProperty("_DstBlendAlpha")) m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.SetShaderPassEnabled("DepthOnly", false);
            m.SetShaderPassEnabled("ShadowCaster", false);
            m.renderQueue = (int)RenderQueue.Transparent;
        }

        // ------------------------------------------------------------ 동선 점검
        /// <summary>관람객 동선의 각 구간을 사람 크기 캡슐로 훑어 벽·물체에 걸리는지 본다. 반환 = 경고 수</summary>
        public static int Validate(ReachyStation s)
        {
            Physics.SyncTransforms();
            int problems = 0;
            var legs = new List<(string, Vector3, Vector3)>();
            for (int slot = 0; slot < 3; slot++) legs.Add(("밖 줄 " + (slot + 1) + " → 입구", s.QueueSlot(slot), s.doorOutside));
            legs.Add(("입구 통과", s.doorOutside, s.doorInside));
            for (int g = 0; g < 4; g++) legs.Add(("입구 → 대기 " + (g + 1), s.doorInside, s.WaitSpot(g)));
            for (int g = 0; g < 4; g++) legs.Add(("대기 " + (g + 1) + " → 데스크 앞", s.WaitSpot(g), s.DeskApproach));
            legs.Add(("데스크 앞 → 수령 자리", s.DeskApproach, s.DeskSpot));
            legs.Add(("수령 자리 → 물러남", s.DeskSpot, s.DeskLeave));
            Vector3 prev = s.DeskLeave;
            for (int i = 0; i < s.toMainRoute.Length; i++) { legs.Add(("Main 가는 길 " + (i + 1), prev, s.toMainRoute[i])); prev = s.toMainRoute[i]; }

            foreach (var (name, a, b) in legs)
            {
                var hit = FirstBlock(a, b, s.transform);
                if (hit != null) { problems++; Debug.LogWarning("[Reachy setup] 동선 막힘: " + name + " (" + a + " → " + b + ") — " + PathOf(hit.transform)); }
            }
            // Reachy·받침 자리(카운터 뒤)가 기존 물체와 겹치는지. 앞 끝(로컬 +z 0.29)은 카운터 몸체 바로 앞에서 멈춤
            var overlaps = Physics.OverlapBox(s.transform.TransformPoint(new Vector3(0f, 0.9f, -0.085f)), new Vector3(0.45f, 0.85f, 0.37f), s.transform.rotation, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            foreach (var c in overlaps)
                if (!c.transform.IsChildOf(s.transform) && c.bounds.max.y > 0.05f) { problems++; Debug.LogWarning("[Reachy setup] 스테이션과 겹침: " + PathOf(c.transform)); }
            return problems;
        }

        static Collider FirstBlock(Vector3 a, Vector3 b, Transform ignoreRoot)
        {
            Vector3 d = b - a; d.y = 0f;
            float len = d.magnitude;
            if (len < 0.01f) return null;
            var hits = Physics.CapsuleCastAll(a + Vector3.up * 0.55f, a + Vector3.up * 1.6f, 0.3f, d / len, len, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            Collider best = null; float bestDist = float.MaxValue;
            foreach (var h in hits)
            {
                if (h.collider.transform.IsChildOf(ignoreRoot)) continue;
                if (h.collider.attachedRigidbody != null || h.collider.attachedArticulationBody != null) continue;
                if (IsVisitor(h.collider.transform)) continue;
                if (h.distance < bestDist) { bestDist = h.distance; best = h.collider; }
            }
            return best;
        }

        static bool IsVisitor(Transform t)
        {
            for (; t != null; t = t.parent) if (t.name == "Visitors") return true;   // ARI 관람객 (움직이므로 제외)
            return false;
        }

        static string PathOf(Transform t)
        {
            string p = t.name;
            while (t.parent != null) { t = t.parent; p = t.name + "/" + p; }
            return p;
        }
    }
}
