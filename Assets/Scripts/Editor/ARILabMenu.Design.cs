// ARI Unity Lab - 전시장 건축 · 인테리어 디자인 (2026-11-16, 최신 레퍼런스 이미지 5장 + 조감도 이미지 · 영상 반영)
//   메뉴 1 (전시장 맵 새로 만들기) 과 메뉴 1-b (지금 씬에 디자인만 다시 적용) 가 함께 쓰는 생성 코드. (ARILabMenu 의 partial)
//   평면(벽 선 · 문 · 개구부 · 셔터 · 도크 · 관문 · 작품 위치)은 도면 값 그대로 두고, 외관 · 재료 · 조명 · 가구만 바꾼다.
//
//   외관      왼쪽 적갈색 벽돌 매스(높이 6.8 m) + 오른쪽 길고 낮은 유리 커튼월(5.5 m, 검은 수직 멀리언 1.5 m 간격 반복)
//             벽돌 쪽 별도 유리 개구부(x 1.0~14.5 = 로비 창 + 왼쪽 출입구, 위는 벽돌 인방), 커튼월에 통합된 오른쪽 주출입구,
//             동쪽 벽 남측 16 m 유리. 전면 보행 포장(젖은 노면 반사) · 낮은 식재 띠 · 노란 은행나무 가로수 · 차도
//   공통      어두운 갈색 패널 천장(5.5 m) + 검은 트랙 · 원통 스폿 반복(메시 1개로 합침), 벽면 스캘럽(가산 합성 빛 무늬),
//             구역별 바닥 재료 · 반사(목재 2종 · 광택 콘크리트 · 밝은 콘크리트), 남서쪽 낮은 해 → 유리로 긴 빛
//             천장은 CeilingVisibility 로 카메라가 천장 위(탑뷰)일 때만 숨김 → 탑뷰는 이전처럼 실내 배치가 보인다
//   Main      밝은 오크 플랭크 바닥, 따뜻한 흰 벽, 남 · 동쪽 통유리 너머 가로수 (작품 · 가벽 · 다이 · 레일 조명은 메뉴 2 그대로)
//   Info      따뜻한 베이지 벽, 진한 톤 목재 바닥, 창가 낮은 벤치 2개, 서쪽 벽 작품 3점 + 캡션 + 액센트 조명,
//             YONSEI EXHIBITION 입체 레터링(북쪽 벽), 검은 석재 낮은 카운터(이전 L 데스크 자리 그대로) + 하부 간접조명
//   Station   광택 콘크리트, 가운데 금속 롤업 셔터(로봇이 5 m 안에 오면 열림 — AutoDoor), 셔터 앞뒤 노랑 · 검정 안전 띠,
//             노란 도크 구획선, 셔터 옆 조작 패널, ROBOT CHARGING STATION 사인, 흰 충전기 2대(도크 위치 · 방향 그대로), 장비 캐비닛
//   Storage   밝은 콘크리트, 벽 쪽 높은 흰 수납장, 서쪽 벽 계단식 흰 모듈(보관 다이), 가벽 묶음, 비워 둔 중앙 바닥,
//             Main 쪽 문은 슬라이딩 도어(로봇이 오면 열림)
//   충돌 · 경로: 벽 선 · 문 폭 · 관문은 그대로. 새 가구 콜라이더는 Information(로봇 금지 구역) · Station 서쪽 · Storage 벽 쪽에만 있고
//             로봇 동선(도크 → 셔터 → Storage 문)과 Pick & Drop 구역은 비워 둠. 천장 · 트랙 · 사인 · 셔터 · 문짝 · 나무 · 식재는 콜라이더 없음.
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

#pragma warning disable 0618
namespace ARILab.EditorTools
{
    public static partial class ARILabMenu
    {
        // ------------------------------------------------------------------ 디자인 치수
        const float CEIL_H = 5.5f;             // 실내 천장 (= 유리 홀 외벽 높이)
        const float BRICK_H = 6.8f;            // 왼쪽 벽돌 매스 (유리 홀보다 1.3 m 높게)
        const float LOBBY_GLASS_X0 = 1.0f;     // 벽돌 쪽 유리 개구부 시작 (로비 창 1.0~6.5 + 출입구 6.5~14.5)
        const float LOBBY_GLASS_TOP = 4.35f;   // 개구부 높이 (그 위는 벽돌 인방)
        const float EAST_GLASS_Z1 = 16.0f;     // 동쪽 벽 유리 구간 z 0~16
        const float MULLION_STEP = 1.5f;       // 커튼월 멀리언 간격
        const float SHUTTER_SENSOR_R = 5.0f, STORAGE_DOOR_SENSOR_R = 3.6f;   // 로봇이 이 거리 안이면 문이 열림

        const string DesignRoot = "Assets/ARI_Design";
        const string DesignTex = DesignRoot + "/Textures/";
        const string DesignMeshFolder = DesignRoot + "/Meshes";

        // 해: 남서쪽 낮은 각도의 따뜻한 빛 (커튼월 멀리언 그림자가 목재 바닥에 길게). 메뉴 8 (ARIRenderLook) 도 이 값을 쓴다.
        internal static readonly Vector3 SunEuler = new Vector3(35f, 35f, 0f);   // 고도 35° · 남서쪽 → 남쪽 유리로 6 m 넘게 들어오는 빛
        internal static readonly Color SunColor = new Color(1f, 0.86f, 0.70f);
        internal const float SunIntensity = 1.6f;

        static readonly Dictionary<Material, Vector2> tileOf = new Dictionary<Material, Vector2>();
        static readonly Vector3[] DockPositions = { new Vector3(18.0f, 0f, 14.2f), new Vector3(21.0f, 0f, 14.2f) };

        // ================================================================== 1-b. 지금 씬에 디자인만 다시 적용
        [MenuItem("ARI Lab/1-b. 레퍼런스 디자인 적용 (지금 씬 유지 · 작품 · 로봇 · 관람객 그대로)", false, 1)]
        public static void ApplyDesignInScene()
        {
            if (EditorApplication.isPlaying) { EditorUtility.DisplayDialog("ARI Lab", "Play 를 멈춘 뒤 실행하세요.", "OK"); return; }
            if (GameObject.Find("Zones") == null && GameObject.Find("Building") == null)
            { EditorUtility.DisplayDialog("ARI Lab", "전시장 맵이 없습니다. 메뉴 0 (전체) 또는 1 (맵)을 먼저 실행하세요.", "OK"); return; }
            Undo.IncrementCurrentGroup();
            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("ARI 레퍼런스 디자인 적용");
            mats.Clear(); tileOf.Clear();
            EnsureAllLayers();
            int obs = ObsLayer;
            // 맵 그룹은 새로 만들고, 작품(MainDisplay) · 로봇 · 관람객 · ScenarioPoints · NavGrid · 카메라 · HUD 는 그대로 둔다
            foreach (var n in new[] { "Site", "Zones", "Building", "InnerWalls", "Information", "Storage", "ArchDesign" }) RemoveIfExists(n);
            // RobotStation 은 Dock1 · Dock2 오브젝트를 유지 (로봇의 RobotController.dock 이 가리킴) — 모양만 다시 만든다
            var stGo = GameObject.Find("RobotStation");
            if (stGo != null)
                for (int i = stGo.transform.childCount - 1; i >= 0; i--)
                {
                    var c = stGo.transform.GetChild(i);
                    if (!c.name.StartsWith("Dock")) Undo.DestroyObjectImmediate(c.gameObject);
                }
            ApplySceneLighting(true);
            var created = BuildArchitecture(obs, stGo != null ? stGo.transform : null);
            foreach (var go in created) if (go != null) Undo.RegisterCreatedObjectUndo(go, "ARI 디자인");
            int moved = RelocateVisitorsFromObstacles();
            ApplyLoungeGather();
            Undo.CollapseUndoOperations(undoGroup);
            MarkDirty();
            bool hadRoute = SceneQuery.FindAll<DocentRoute>().Count > 0;
            if (hadRoute) BakeDocentRoute();      // 저장된 경로가 있으면 새 콜라이더 기준으로 다시 저장 (없으면 Play 때 자동 생성)
            else EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
            Debug.Log("[ARI Lab] 레퍼런스 디자인 적용 완료 — 벽돌 매스 · 유리 커튼월 · 천장 · 구역별 재료 · Information 로비 · Robot Station · Storage · 외부 조경. " +
                      "작품 · 로봇 · 관람객 · 퇴장 지점 · 관문은 그대로, 집결은 라운지. 새 가구와 겹친 관람객 " + moved + "명 옮김" + (hadRoute ? ", 도슨트 경로 다시 저장" : ""));
        }

        /// <summary>집결 구역 · 로봇 집결 위치를 라운지로 (ExhibitionLayout 값) — DocentTour 설정 · GatherPoint 오브젝트 (2026-11-25)</summary>
        static void ApplyLoungeGather()
        {
            foreach (var d in SceneQuery.FindAll<DocentTour>())
            {
                Undo.RecordObject(d, "라운지 집결");
                d.UseLayoutGather();
                EditorUtility.SetDirty(d);
            }
            var gp = GameObject.Find("GatherPoint");
            if (gp != null)
            {
                Undo.RecordObject(gp.transform, "라운지 집결");
                gp.transform.SetPositionAndRotation(ExhibitionLayout.GatherRobotPosition, ExhibitionLayout.GatherRobotRotation);
            }
            var ring = GameObject.Find("GatherZone (집결 구역)");
            if (ring != null) Undo.DestroyObjectImmediate(ring);   // Play 때 새 위치로 다시 그림
        }

        /// <summary>해 · 앰비언트 (메뉴 1, 1-b)</summary>
        static void ApplySceneLighting(bool undo = false)
        {
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.74f, 0.77f, 0.84f);
            RenderSettings.ambientEquatorColor = new Color(0.64f, 0.61f, 0.57f);
            RenderSettings.ambientGroundColor = new Color(0.36f, 0.33f, 0.30f);
            Light sun = null;
            foreach (var l in SceneQuery.FindAll<Light>())
            {
                if (l.type != LightType.Directional || l.name == "ARI_FillLight" || l.name == "ARI_BounceLight") continue;
                if (undo) { Undo.RecordObject(l, "Sun"); Undo.RecordObject(l.transform, "Sun"); }
                l.transform.rotation = Quaternion.Euler(SunEuler);
                l.intensity = SunIntensity;
                l.color = SunColor;
                l.shadows = LightShadows.Soft;
                l.shadowStrength = 0.85f;
                if (sun == null) sun = l;
            }
            if (sun != null) RenderSettings.sun = sun;
            var fill = GameObject.Find("ARI_FillLight");   // 메뉴 8 보조광이 있으면 해 반대편으로
            if (fill != null) { if (undo) Undo.RecordObject(fill.transform, "Fill"); fill.transform.rotation = Quaternion.Euler(35f, SunEuler.y + 180f, 0f); }
        }

        /// <summary>맵 전체 (바닥 · 외벽 · 내벽 · 구역 가구 · 천장 · 조경). 새로 만든 루트(또는 기존 RobotStation 아래 새 자식) 목록을 돌려줌</summary>
        static List<GameObject> BuildArchitecture(int obs, Transform existingStation)
        {
            EnsureDesignTextures();
            var created = new List<GameObject>();
            created.Add(BuildSite());
            created.Add(BuildZones());
            created.Add(BuildShell(obs));
            created.Add(BuildInnerWalls(obs));
            created.Add(BuildInformation(obs));
            BuildStation(obs, existingStation, created);
            created.Add(BuildStorage(obs));
            created.Add(BuildArchDesign());
            return created;
        }

        // ================================================================== 재질 · 텍스처
        static void EnsureDesignTextures()
        {
            if (!AssetDatabase.IsValidFolder(DesignRoot + "/Textures")) { Debug.LogWarning("[ARI Lab] " + DesignRoot + "/Textures 폴더가 없어 단색 재질로 만듭니다."); return; }
            var folders = new List<string> { DesignRoot + "/Textures" };
            if (AssetDatabase.IsValidFolder(DesignRoot + "/Trees")) folders.Add(DesignRoot + "/Trees");
            foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", folders.ToArray()))
            {
                string p = AssetDatabase.GUIDToAssetPath(guid);
                var ti = AssetImporter.GetAtPath(p) as TextureImporter;
                if (ti == null) continue;
                bool normal = p.Contains("_N.");
                bool leaves = p.Contains("Leaves");
                bool clamp = p.Contains("Scallop") || p.Contains("LobbyArt") || p.Contains("Glow") || leaves;
                bool changed = false;
                if (normal && ti.textureType != TextureImporterType.NormalMap) { ti.textureType = TextureImporterType.NormalMap; changed = true; }
                if (leaves && (!ti.alphaIsTransparency || !ti.mipMapsPreserveCoverage))
                { ti.alphaIsTransparency = true; ti.mipMapsPreserveCoverage = true; ti.alphaTestReferenceValue = 0.5f; changed = true; }   // 멀리서도 잎이 사라지지 않게
                var wrap = clamp ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
                if (ti.wrapMode != wrap) { ti.wrapMode = wrap; changed = true; }
                if (!clamp && ti.anisoLevel < 8) { ti.anisoLevel = 8; changed = true; }   // 비스듬히 보는 바닥 선명하게
                if (changed) ti.SaveAndReimport();
            }
            // 가로수 OBJ: 재질은 코드에서 지정, 콜라이더 · 애니메이션 없음
            if (AssetDatabase.IsValidFolder(DesignRoot + "/Trees"))
                foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { DesignRoot + "/Trees" }))
                {
                    var mi = AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(guid)) as ModelImporter;
                    if (mi == null) continue;
                    bool changed = false;
                    if (mi.materialImportMode != ModelImporterMaterialImportMode.None) { mi.materialImportMode = ModelImporterMaterialImportMode.None; changed = true; }
                    if (mi.addCollider) { mi.addCollider = false; changed = true; }
                    if (mi.importAnimation) { mi.importAnimation = false; changed = true; }
                    if (mi.animationType != ModelImporterAnimationType.None) { mi.animationType = ModelImporterAnimationType.None; changed = true; }
                    if (changed) mi.SaveAndReimport();
                }
        }

        static Texture2D DT(string file)
        {
            string p = file.StartsWith("Assets/") ? file : DesignTex + file;
            var t = AssetDatabase.LoadAssetAtPath<Texture2D>(p);
            if (t == null && System.IO.File.Exists(p))
            {
                AssetDatabase.ImportAsset(p, ImportAssetOptions.ForceSynchronousImport);
                t = AssetDatabase.LoadAssetAtPath<Texture2D>(p);
            }
            if (t == null) Debug.LogWarning("[ARI Lab] 디자인 텍스처를 찾지 못해 단색으로 만듭니다: " + p);
            return t;
        }

        /// <summary>텍스처 재질. tileMeters = 텍스처 1장이 덮는 실제 크기 (m, 월드 UV 용)</summary>
        static Material DMat(string key, string tex, Color tint, float smooth, float metal, Vector2 tileMeters, string normal = null, float bump = 1f)
        {
            Material m;
            if (!mats.TryGetValue(key, out m) || m == null)
            {
                Texture2D t = tex != null ? DT(tex) : null;
                Texture2D n = normal != null ? DT(normal) : null;
                m = ARIMaterials.Textured(t, tint, smooth, n);
                if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metal);
                if (n != null && m.HasProperty("_BumpScale")) m.SetFloat("_BumpScale", bump);
                m.name = "ARI_" + key;
                mats[key] = m;
            }
            if (tileMeters.x > 0f) tileOf[m] = tileMeters;
            return m;
        }

        /// <summary>가산 합성 (검정 = 영향 없음). 벽 스캘럽 · 바닥 간접광</summary>
        static Material MAdd(string key, string tex, Color tint)
        {
            Material m;
            if (mats.TryGetValue(key, out m) && m != null) return m;
            m = ARIMaterials.Unlit(tint, tex != null ? DT(tex) : null);
            if (m.HasProperty("_Surface"))
            {
                m.SetFloat("_Surface", 1f);
                if (m.HasProperty("_Blend")) m.SetFloat("_Blend", 2f);   // Additive
                m.SetOverrideTag("RenderType", "Transparent");
                m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                m.SetFloat("_DstBlend", (float)BlendMode.One);
                if (m.HasProperty("_SrcBlendAlpha")) m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
                if (m.HasProperty("_DstBlendAlpha")) m.SetFloat("_DstBlendAlpha", (float)BlendMode.One);
                m.SetFloat("_ZWrite", 0f);
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.renderQueue = (int)RenderQueue.Transparent;
            }
            m.name = "ARI_" + key;
            mats[key] = m;
            return m;
        }

        // 이름이 ARI_D_ 로 시작하는 재질은 메뉴 8 이 금속 · 광택값을 덮어쓰지 않는다
        static Material MatBrick() { return DMat("D_Brick", "ARI_Brick.jpg", Color.white, 0.1f, 0f, new Vector2(1.125f, 1.2f), "ARI_Brick_N.png", 0.8f); }
        static Material MatConcExt() { return DMat("D_ConcreteExt", "ARI_Concrete.jpg", new Color(0.9f, 0.9f, 0.88f), 0.12f, 0f, new Vector2(4f, 4f)); }
        static Material MatWoodMain() { return DMat("D_WoodMain", "ARI_WoodPlanks.jpg", Color.white, 0.42f, 0f, new Vector2(2.4f, 2.4f)); }
        static Material MatWoodInfo() { return DMat("D_WoodInfo", "ARI_WoodPlanks.jpg", new Color(1.0f, 0.86f, 0.72f), 0.36f, 0f, new Vector2(2.4f, 2.4f)); }
        static Material MatConcStation() { return DMat("D_ConcreteStation", "ARI_Concrete.jpg", new Color(0.80f, 0.81f, 0.83f), 0.64f, 0f, new Vector2(4f, 4f)); }
        static Material MatConcStorage() { return DMat("D_ConcreteStorage", "ARI_Concrete.jpg", new Color(1f, 1f, 0.98f), 0.3f, 0f, new Vector2(4f, 4f)); }
        static Material MatCeiling() { return DMat("D_Ceiling", "ARI_CeilingPanel.jpg", Color.white, 0.22f, 0f, new Vector2(2.4f, 2.4f)); }
        static Material MatStone() { return DMat("D_StoneBlack", "ARI_StoneBlack.jpg", Color.white, 0.78f, 0f, new Vector2(1.2f, 1.2f)); }
        static Material MatPaving() { return DMat("D_PavingWet", "ARI_Paving.jpg", new Color(0.82f, 0.82f, 0.82f), 0.74f, 0f, new Vector2(2.4f, 2.4f)); }
        static Material MatAsphalt() { return DMat("D_AsphaltWet", "ARI_Asphalt.jpg", Color.white, 0.68f, 0f, new Vector2(4f, 4f)); }
        static Material MatShutter() { return DMat("D_ShutterSlats", "ARI_ShutterSlats.jpg", Color.white, 0.55f, 0.55f, new Vector2(1f, 0.6f), "ARI_ShutterSlats_N.png", 1f); }
        static Material MatHazard() { return DMat("D_Hazard", "ARI_Hazard.jpg", Color.white, 0.35f, 0f, new Vector2(0.8f, 0.2f)); }
        static Material MatOak() { return DMat("D_Oak", "ARI_WoodPlanks.jpg", new Color(0.95f, 0.85f, 0.72f), 0.45f, 0f, new Vector2(2.4f, 2.4f)); }
        static Material MatWallMain() { return DMat("D_WallMain", "ARI_Plaster.jpg", new Color(0.72f, 0.67f, 0.61f), 0.12f, 0f, new Vector2(3f, 3f)); }      // 차분한 토프 미장
        static Material MatWallInfo() { return DMat("D_WallInfo", "ARI_Plaster.jpg", new Color(0.78f, 0.69f, 0.58f), 0.14f, 0f, new Vector2(3f, 3f)); }      // 따뜻한 베이지 미장
        static Material MatWallStation() { return DMat("D_WallStation", "ARI_Plaster.jpg", new Color(0.66f, 0.64f, 0.61f), 0.15f, 0f, new Vector2(3f, 3f)); }
        static Material MatWallStorage() { return DMat("D_WallStorage", "ARI_Plaster.jpg", new Color(0.84f, 0.83f, 0.80f), 0.12f, 0f, new Vector2(3f, 3f)); }
        static Material MatYellow() { return M("D_SafetyYellow", new Color(0.98f, 0.76f, 0.08f), 0.35f); }
        static Material MatSteel() { return M("D_SteelGrey", new Color(0.42f, 0.44f, 0.47f), 0.5f, 0.6f); }
        static Material MatSteelDark() { return M("D_SteelDark", new Color(0.16f, 0.17f, 0.18f), 0.45f, 0.5f); }
        static Material MatFabric() { return M("D_FabricBeige", new Color(0.76f, 0.68f, 0.56f), 0.08f); }

        /// <summary>벽 안쪽 마감 색: 점 p(x, z) 가 속한 구역</summary>
        static Material ZoneWallMat(Vector2 p)
        {
            if (p.x < 0f) return M("D_WallAnnex", new Color(0.88f, 0.89f, 0.90f), 0.3f);
            if (p.x > SPLIT) return MatWallMain();
            if (p.y < Z_STATION_S) return MatWallInfo();
            if (p.y < Z_STATION_N) return MatWallStation();
            return MatWallStorage();
        }

        // ================================================================== 도형 도우미
        /// <summary>월드 좌표 기준 UV (벽 · 바닥이 길어도 텍스처가 늘어나지 않고 이웃 상자와 이어짐)</summary>
        static void WorldUV(GameObject go)
        {
            if (go == null) return;
            var r = go.GetComponent<Renderer>();
            var mf = go.GetComponent<MeshFilter>();
            if (r == null || mf == null || mf.sharedMesh == null || r.sharedMaterial == null) return;
            Vector2 tile;
            if (!tileOf.TryGetValue(r.sharedMaterial, out tile)) return;
            var mesh = Object.Instantiate(mf.sharedMesh);
            mesh.name = go.name + "_WorldUV";
            var v = mesh.vertices; var n = mesh.normals; var uv = new Vector2[v.Length];
            var t = go.transform;
            for (int i = 0; i < v.Length; i++)
            {
                Vector3 wp = t.TransformPoint(v[i]);
                Vector3 wn = t.TransformDirection(n[i]).normalized;
                Vector2 p;
                if (Mathf.Abs(wn.y) > 0.7f) p = new Vector2(wp.x, wp.z);
                else { Vector3 tan = Vector3.Cross(Vector3.up, wn).normalized; p = new Vector2(Vector3.Dot(wp, tan), wp.y); }
                uv[i] = new Vector2(p.x / tile.x, p.y / tile.y);
            }
            mesh.uv = uv;
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            mf.sharedMesh = mesh;
        }

        static GameObject TBox(string name, Transform parent, Vector3 center, Vector3 size, Material m, int layer, bool collider = true, Quaternion? rot = null)
        {
            var go = Box(name, parent, center, size, m, layer, collider, rot);
            WorldUV(go);
            return go;
        }

        static GameObject TWall(string name, Transform parent, Vector2 a, Vector2 b, float th, float y0, float y1, Material m, int layer, bool collider = true)
        {
            var go = WallBox(name, parent, a, b, th, y0, y1, m, layer, collider);
            WorldUV(go);
            return go;
        }

        static GameObject DPatch(string name, Transform parent, float x0, float z0, float x1, float z1, Material m, float y = 0.003f)
        {
            var go = Patch(name, parent, x0, z0, x1, z1, m, y);
            WorldUV(go);
            return go;
        }

        /// <summary>장식 상자 (콜라이더 없음)</summary>
        static GameObject Deco(string name, Transform parent, Vector3 center, Vector3 size, Material m, Quaternion? rot = null)
        {
            return Box(name, parent, center, size, m, 0, false, rot);
        }

        static GameObject NoShadow(GameObject go)
        {
            if (go == null) return null;
            foreach (var r in go.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = ShadowCastingMode.Off;
            return go;
        }

        static void SetStaticRecursive(GameObject go, bool s)
        {
            go.isStatic = s;
            foreach (Transform t in go.transform) SetStaticRecursive(t.gameObject, s);
        }

        /// <summary>얇은 사각 면 (콜라이더 · 그림자 없음). 앞면 = rot 의 -Z 방향</summary>
        static GameObject QuadAt(string name, Transform parent, Vector3 center, Quaternion rot, Vector2 size, Material m)
        {
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            q.name = name;
            Object.DestroyImmediate(q.GetComponent<Collider>());
            q.transform.SetParent(parent, false);
            q.transform.SetPositionAndRotation(center, rot);
            q.transform.localScale = new Vector3(size.x, size.y, 1f);
            var r = q.GetComponent<Renderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            q.isStatic = true;
            return q;
        }

        static Mesh PrimitiveMesh(PrimitiveType t)
        {
            var go = GameObject.CreatePrimitive(t);
            var m = go.GetComponent<MeshFilter>().sharedMesh;
            Object.DestroyImmediate(go);
            return m;
        }

        static CombineInstance CI(Mesh m, Matrix4x4 x) { return new CombineInstance { mesh = m, transform = x }; }

        /// <summary>여러 조각을 메시 1개로 합쳐 Assets/ARI_Design/Meshes 에 저장 (씬 파일이 커지지 않게)</summary>
        static GameObject CombinedRenderer(string name, Transform parent, List<CombineInstance> parts, Material m, string assetName)
        {
            var mesh = new Mesh { name = assetName, indexFormat = IndexFormat.UInt32 };
            mesh.CombineMeshes(parts.ToArray(), true, true);
            mesh.RecalculateBounds();
            mesh = SaveMeshAsset(mesh, assetName);
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = ShadowCastingMode.Off;
            return go;
        }

        static Mesh SaveMeshAsset(Mesh mesh, string assetName)
        {
            if (!AssetDatabase.IsValidFolder(DesignRoot)) AssetDatabase.CreateFolder("Assets", "ARI_Design");
            if (!AssetDatabase.IsValidFolder(DesignMeshFolder)) AssetDatabase.CreateFolder(DesignRoot, "Meshes");
            string path = DesignMeshFolder + "/" + assetName + ".asset";
            var old = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (old != null)
            {
                EditorUtility.CopySerialized(mesh, old);   // GUID 유지 (다른 씬의 참조도 그대로)
                old.name = assetName;
                EditorUtility.SetDirty(old);
                AssetDatabase.SaveAssets();
                return old;
            }
            AssetDatabase.CreateAsset(mesh, path);
            AssetDatabase.SaveAssets();
            return mesh;
        }

        /// <summary>a→b 선분의 벽 안쪽 마감을 구역 경계(x 0 · 26.5, z 13.1 · 20.6)에서 나눠 구역 색으로 붙임 (콜라이더 · 그림자 없음)</summary>
        static void SkinSegments(string name, Transform parent, Vector2 a, Vector2 b, Vector2 side, float y0, float y1)
        {
            if (y1 <= y0 + 0.01f) return;
            Vector2 d = b - a;
            var ts = new List<float> { 0f, 1f };
            System.Action<float, float, float> cut = (va, vd, c) =>
            {
                if (Mathf.Abs(vd) < 1e-4f) return;
                float t = (c - va) / vd;
                if (t > 0.001f && t < 0.999f) ts.Add(t);
            };
            cut(a.x, d.x, SPLIT); cut(a.x, d.x, 0f); cut(a.y, d.y, Z_STATION_S); cut(a.y, d.y, Z_STATION_N);
            ts.Sort();
            for (int i = 0; i + 1 < ts.Count; i++)
            {
                Vector2 p0 = a + d * ts[i], p1 = a + d * ts[i + 1];
                Vector2 probe = (p0 + p1) * 0.5f + side.normalized * 0.5f;
                NoShadow(TWall(name + (ts.Count > 2 ? "_" + i : ""), parent, p0, p1, 0.01f, y0, y1, ZoneWallMat(probe), 0, false));
            }
        }

        /// <summary>외벽: 바깥 재질(벽돌 / 콘크리트, 월드 UV) + 안쪽 구역별 마감 (천장 높이까지)</summary>
        static void OuterWall(string name, Transform parent, Vector2 a, Vector2 b, Vector2 inward, Material ext, int obs, float y0, float y1, bool collider = true)
        {
            TWall(name, parent, a, b, OUTER_T, y0, y1, ext, collider ? obs : 0, collider);
            Vector2 o = inward.normalized * (OUTER_T * 0.5f + 0.006f);
            SkinSegments(name + "_InnerSkin", parent, a + o, b + o, inward, y0, Mathf.Min(y1, CEIL_H) - 0.02f);
        }

        /// <summary>내벽 300 mm (천장까지) + 양쪽 구역별 마감</summary>
        static void InnerWall(string name, Transform parent, Vector2 a, Vector2 b, int obs, float y0 = 0f, float y1 = INNER_H, bool collider = true)
        {
            TWall(name, parent, a, b, INNER_T, y0, y1, MatWallMain(), collider ? obs : 0, collider);
            Vector2 d = (b - a).normalized;
            Vector2 n = new Vector2(-d.y, d.x);
            Vector2 o = n * (INNER_T * 0.5f + 0.006f);
            float s1 = Mathf.Min(y1, CEIL_H) - 0.02f;
            SkinSegments(name + "_SkinA", parent, a + o, b + o, n, y0, s1);
            SkinSegments(name + "_SkinB", parent, a - o, b - o, -n, y0, s1);
        }

        /// <summary>검은 수직 멀리언 (벽 밖으로 깊은 핀). inward = 실내 방향</summary>
        static void Mullions(Transform g, Vector2 a, Vector2 b, Vector2 inward, float y0, float y1, float step, int layer, bool collider = true)
        {
            var frame = M("frameBlack", C_Black, 0.4f, 0.3f);
            Vector2 d = b - a;
            float len = d.magnitude;
            if (len < 0.01f) return;
            int n = Mathf.Max(1, Mathf.RoundToInt(len / step));
            Vector3 outward = new Vector3(-inward.x, 0f, -inward.y).normalized;
            Quaternion rot = Quaternion.LookRotation(outward, Vector3.up);
            for (int i = 0; i <= n; i++)
            {
                Vector2 p = a + d * (i / (float)n);
                Box("Mullion_" + i, g, new Vector3(p.x, (y0 + y1) * 0.5f, p.y) + outward * 0.06f, new Vector3(0.07f, y1 - y0, 0.32f), frame, collider ? layer : 0, collider, rot);
            }
        }

        /// <summary>바닥~천장 유리 커튼월 (하부 틀 · 유리 · 상부 틀 · 멀리언). 유리는 그림자를 만들지 않음 → 햇빛이 들어옴</summary>
        static void CurtainWall(string name, Transform parent, Vector2 a, Vector2 b, Vector2 inward, int obs)
        {
            var g = new GameObject(name).transform;
            g.SetParent(parent, false);
            var frame = M("frameBlack", C_Black, 0.4f, 0.3f);
            WallBox("Sill", g, a, b, OUTER_T, 0f, 0.15f, frame, obs);
            NoShadow(WallBox("Glass", g, a, b, 0.03f, 0.15f, OUTER_H - 0.35f, MGlass(), obs));
            WallBox("Transom", g, a, b, OUTER_T, OUTER_H - 0.35f, OUTER_H, frame, obs);
            Mullions(g, a, b, inward, 0f, OUTER_H, MULLION_STEP, obs);
        }

        /// <summary>벽돌 매스의 유리 개구부 (로비 창)</summary>
        static void GlassBay(string name, Transform parent, float x0, float x1, float top, int obs)
        {
            var g = new GameObject(name).transform;
            g.SetParent(parent, false);
            var frame = M("frameBlack", C_Black, 0.4f, 0.3f);
            Vector2 a = new Vector2(x0, 0f), b = new Vector2(x1, 0f);
            WallBox("Sill", g, a, b, OUTER_T, 0f, 0.15f, frame, obs);
            NoShadow(WallBox("Glass", g, a, b, 0.03f, 0.15f, top - 0.15f, MGlass(), obs));
            WallBox("Head", g, a, b, OUTER_T, top - 0.15f, top, frame, obs);
            Mullions(g, a, b, Vector2.up, 0f, top, 1.4f, obs);
        }

        /// <summary>출입구 8 m: 기둥 · 상부 틀 · 위쪽 유리(top 까지) · 열린 자동문 · 매트</summary>
        static void EntranceFrame(string name, Transform parent, float x0, float x1, float top)
        {
            var g = new GameObject(name).transform;
            g.SetParent(parent, false);
            var frame = M("frameBlack", C_Black, 0.4f, 0.3f);
            float headH = top >= CEIL_H - 0.01f ? 0.35f : 0.15f;
            Box("Post_W", g, new Vector3(x0, 1.4f, 0f), new Vector3(0.12f, 2.8f, 0.25f), frame, ObsLayer);
            Box("Post_E", g, new Vector3(x1, 1.4f, 0f), new Vector3(0.12f, 2.8f, 0.25f), frame, ObsLayer);
            Box("Header", g, new Vector3((x0 + x1) * 0.5f, 2.9f, 0f), new Vector3(x1 - x0, 0.2f, 0.25f), frame, 0, false);
            NoShadow(Box("Glass_Above", g, new Vector3((x0 + x1) * 0.5f, (3f + top - headH) * 0.5f, 0f), new Vector3(x1 - x0, top - headH - 3f, 0.03f), MGlass(), 0, false));
            Box("Head", g, new Vector3((x0 + x1) * 0.5f, top - headH * 0.5f, 0f), new Vector3(x1 - x0, headH, OUTER_T), frame, 0, false);
            Mullions(g, new Vector2(x0, 0f), new Vector2(x1, 0f), Vector2.up, 3.0f, top, 1.6f, 0, false);
            // 열린 자동문 (양옆으로 밀려 있음, 충돌 없음)
            NoShadow(Box("SlidingDoor_W", g, new Vector3(x0 + 0.9f, 1.3f, -0.12f), new Vector3(1.6f, 2.6f, 0.03f), MGlass(), 0, false));
            NoShadow(Box("SlidingDoor_E", g, new Vector3(x1 - 0.9f, 1.3f, -0.12f), new Vector3(1.6f, 2.6f, 0.03f), MGlass(), 0, false));
            Patch("EntranceMat", g, x0 + 0.3f, OUTER_T * 0.5f + 0.05f, x1 - 0.3f, 1.8f, M("mat", new Color(0.22f, 0.22f, 0.23f), 0.05f), 0.008f);
        }

        static void DoorLeaf(string name, Transform parent, Vector3 hinge, Vector3 openDir, float width)
        {
            // 90° 열린 문짝 (충돌 없음)
            var go = Box(name, parent, hinge + openDir * (width * 0.5f) + Vector3.up * 1.05f, new Vector3(0.04f, 2.1f, width), M("D_DoorLeaf", new Color(0.86f, 0.86f, 0.84f), 0.35f), 0, false,
                         Quaternion.LookRotation(openDir, Vector3.up));
            go.isStatic = true;
        }

        // ================================================================== 대지 · 외부 조경
        static GameObject BuildSite()
        {
            var site = new GameObject("Site").transform;
            Box("Ground", site, new Vector3(W * 0.5f, -0.06f, D * 0.5f - 4f), new Vector3(W + 50f, 0.1f, D + 40f), M("D_Ground", new Color(0.30f, 0.33f, 0.27f), 0.2f), 0);
            Box("Floor", site, new Vector3(W * 0.5f - 3.3f, -0.05f, D * 0.5f), new Vector3(W + 6.6f, 0.1f, D), M("floor", C_Floor, 0.45f), 0);

            var ext = new GameObject("Exterior").transform;
            ext.SetParent(site, false);
            // 보행 포장 (젖은 노면: 광택 0.74) — 남쪽 전면 · 동쪽 · 서쪽 부속실 앞
            var pav = MatPaving();
            TBox("Paving_South", ext, new Vector3(33.25f, -0.008f, -4.7f), new Vector3(116.5f, 0.012f, 9.4f), pav, 0, false);
            TBox("Paving_East", ext, new Vector3(W + 6.5f, -0.008f, D * 0.5f), new Vector3(13f, 0.012f, D), pav, 0, false);
            TBox("Paving_West", ext, new Vector3(-10.3f, -0.008f, Z_STATION_S * 0.5f), new Vector3(7.4f, 0.012f, Z_STATION_S), pav, 0, false);
            // 차도 · 연석 · 차선
            TBox("Road", ext, new Vector3(33.25f, -0.009f, -13.75f), new Vector3(116.5f, 0.012f, 8.3f), MatAsphalt(), 0, false);
            Box("Curb", ext, new Vector3(33.25f, 0.05f, -9.5f), new Vector3(116.5f, 0.12f, 0.22f), M("D_Curb", new Color(0.62f, 0.62f, 0.60f), 0.3f), 0, false);
            var lane = M("D_LaneWhite", new Color(0.86f, 0.86f, 0.84f), 0.5f);
            var dashes = new GameObject("LaneDashes").transform; dashes.SetParent(ext, false);
            for (float x = -22f; x < 90f; x += 6f) Box("Dash", dashes, new Vector3(x, -0.001f, -13.75f), new Vector3(3f, 0.012f, 0.15f), lane, 0, false);
            // 낮은 식재 띠 (출입구 앞은 비움) — 남쪽 전면 · 동쪽 유리 앞
            var curb = M("D_PlanterCurb", new Color(0.58f, 0.58f, 0.56f), 0.25f);
            var soil = M("D_Soil", new Color(0.17f, 0.13f, 0.10f), 0.05f);
            var h1 = M("D_Hedge", new Color(0.20f, 0.30f, 0.15f), 0.08f);
            var h2 = M("D_Hedge2", new Color(0.30f, 0.37f, 0.17f), 0.08f);
            var beds = new[] { new Vector2(-6.9f, ENT_L0 - 0.6f), new Vector2(ENT_L1 + 0.6f, ENT_R0 - 0.6f), new Vector2(ENT_R1 + 0.6f, W + 0.2f) };
            for (int i = 0; i < beds.Length; i++)
                PlantingBed("Planting_S" + i, ext, new Vector2(beds[i].x, -1.55f), new Vector2(beds[i].y, -0.45f), curb, soil, h1, h2, 31 + i);
            PlantingBed("Planting_E", ext, new Vector2(W + 0.45f, 0.6f), new Vector2(W + 1.45f, D - 0.6f), curb, soil, h1, h2, 41);
            // 노란 은행나무 가로수 (유리 너머로 보임). 콜라이더 없음
            var bark = M("D_Bark", new Color(0.24f, 0.19f, 0.15f), 0.15f);
            var leaf = new[] { M("D_Ginkgo1", new Color(0.96f, 0.74f, 0.13f), 0.25f), M("D_Ginkgo2", new Color(0.99f, 0.84f, 0.26f), 0.25f), M("D_Ginkgo3", new Color(0.86f, 0.60f, 0.10f), 0.25f) };
            var grate = M("D_TreeGrate", new Color(0.12f, 0.12f, 0.12f), 0.4f, 0.5f);
            var trees = new GameObject("StreetTrees").transform; trees.SetParent(ext, false);
            int ti = 0;
            for (float x = -4f; x <= 70f; x += 8f) Ginkgo("Ginkgo_S" + ti, trees, new Vector3(x, 0f, -6.4f), bark, leaf, grate, 100 + ti++);
            for (float z = 4f; z <= 32f; z += 7f) Ginkgo("Ginkgo_E" + ti, trees, new Vector3(W + 5.5f, 0f, z), bark, leaf, grate, 100 + ti++);
            return site.gameObject;
        }

        static void PlantingBed(string name, Transform parent, Vector2 a, Vector2 b, Material curb, Material soil, Material h1, Material h2, int seed)
        {
            var g = new GameObject(name).transform;
            g.SetParent(parent, false);
            float x0 = Mathf.Min(a.x, b.x), x1 = Mathf.Max(a.x, b.x), z0 = Mathf.Min(a.y, b.y), z1 = Mathf.Max(a.y, b.y);
            Vector3 c = new Vector3((x0 + x1) * 0.5f, 0f, (z0 + z1) * 0.5f);
            float sx = x1 - x0, sz = z1 - z0;
            Box("Curb", g, c + Vector3.up * 0.15f, new Vector3(sx, 0.3f, sz), curb, 0, false);
            Box("Soil", g, c + Vector3.up * 0.305f, new Vector3(sx - 0.12f, 0.02f, sz - 0.12f), soil, 0, false);
            Box("Hedge", g, c + Vector3.up * 0.55f, new Vector3(sx - 0.25f, 0.5f, sz - 0.3f), h1, 0, false);
            var rng = new System.Random(seed);
            bool alongX = sx >= sz;
            float len = alongX ? sx : sz;
            for (float s = 0.7f; s < len - 0.5f; s += 1.6f)
            {
                float j = (float)rng.NextDouble();
                Vector3 p = alongX ? new Vector3(x0 + s, 0f, c.z + (j - 0.5f) * 0.3f) : new Vector3(c.x + (j - 0.5f) * 0.3f, 0f, z0 + s);
                var tuft = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                tuft.name = "Shrub";
                Object.DestroyImmediate(tuft.GetComponent<Collider>());
                tuft.transform.SetParent(g, false);
                float dia = 0.75f + 0.3f * j;
                tuft.transform.position = p + Vector3.up * (0.68f + 0.1f * j);
                tuft.transform.localScale = new Vector3(dia, 0.55f + 0.2f * j, dia);
                tuft.GetComponent<Renderer>().sharedMaterial = rng.Next(3) == 0 ? h1 : h2;
                tuft.isStatic = true;
            }
        }

        static readonly string[] StreetTreeModels = { "ARI_StreetTree_A", "ARI_StreetTree_B", "ARI_StreetTree_C" };

        static Material MatTreeBark()
        {
            return DMat("D_TreeBark", DesignRoot + "/Trees/ARI_TreeBark_Color.jpg", new Color(0.78f, 0.74f, 0.70f), 0.15f, 0f, Vector2.zero, DesignRoot + "/Trees/ARI_TreeBark_N.jpg", 1f);
        }

        /// <summary>노란 잎 카드: 알파 컷아웃 + 양면</summary>
        static Material MatTreeLeaves()
        {
            Material m;
            if (mats.TryGetValue("D_TreeLeaves", out m) && m != null) return m;
            m = ARIMaterials.Textured(DT(DesignRoot + "/Trees/ARI_TreeLeaves.png"), new Color(1f, 0.95f, 0.82f), 0.25f);
            if (m.HasProperty("_AlphaClip")) m.SetFloat("_AlphaClip", 1f);
            if (m.HasProperty("_Cutoff")) m.SetFloat("_Cutoff", 0.45f);
            m.EnableKeyword("_ALPHATEST_ON");
            if (m.HasProperty("_Cull")) m.SetFloat("_Cull", 0f);     // 양면
            m.SetOverrideTag("RenderType", "TransparentCutout");
            m.renderQueue = (int)RenderQueue.AlphaTest;
            m.doubleSidedGI = true;
            m.name = "ARI_D_TreeLeaves";
            mats["D_TreeLeaves"] = m;
            return m;
        }

        /// <summary>가로수: Assets/ARI_Design/Trees 의 무료 나무 모델(ez-tree, MIT) 3종 중 하나. 모델이 없으면 구 모양 나무로 대체. 콜라이더 없음</summary>
        static void Ginkgo(string name, Transform parent, Vector3 basePos, Material bark, Material[] leaf, Material grate, int seed)
        {
            var g = new GameObject(name).transform;
            g.SetParent(parent, false);
            g.position = basePos;
            var rng = new System.Random(seed);
            Box("Grate", g, basePos + Vector3.up * 0.002f, new Vector3(1.4f, 0.01f, 1.4f), grate, 0, false);
            string model = StreetTreeModels[seed % StreetTreeModels.Length];
            var barkPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(DesignRoot + "/Trees/" + model + "_Bark.obj");
            var leafPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(DesignRoot + "/Trees/" + model + "_Leaves.obj");
            if (barkPrefab != null && leafPrefab != null)
            {
                Quaternion yaw = Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f);
                float sc = 0.9f + 0.2f * (float)rng.NextDouble();
                foreach (var pair in new[] { new KeyValuePair<GameObject, Material>(barkPrefab, MatTreeBark()), new KeyValuePair<GameObject, Material>(leafPrefab, MatTreeLeaves()) })
                {
                    var go = (GameObject)PrefabUtility.InstantiatePrefab(pair.Key);
                    go.transform.SetParent(g, false);
                    go.transform.SetPositionAndRotation(basePos, yaw);
                    go.transform.localScale = Vector3.one * sc;
                    foreach (var c in go.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
                    foreach (var r in go.GetComponentsInChildren<Renderer>())
                    {
                        var arr = new Material[r.sharedMaterials.Length];
                        for (int i = 0; i < arr.Length; i++) arr[i] = pair.Value;
                        r.sharedMaterials = arr;
                        r.shadowCastingMode = ShadowCastingMode.On;
                    }
                    SetStaticRecursive(go, true);
                }
                return;
            }
            // 대체: 구를 쌓은 단순한 나무
            float h = 3.2f + (float)rng.NextDouble() * 0.8f;
            Cyl("Trunk", g, basePos, 0.3f, h, bark, 0, false);
            for (int k = 0; k < 6; k++)
            {
                float t = k / 5f;
                float r = Mathf.Lerp(1.9f, 0.9f, t) * (0.85f + 0.3f * (float)rng.NextDouble());
                Vector3 off = new Vector3(((float)rng.NextDouble() - 0.5f) * 0.9f, h - 0.6f + t * 3.6f, ((float)rng.NextDouble() - 0.5f) * 0.9f);
                var s = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                s.name = "Leaves_" + k;
                Object.DestroyImmediate(s.GetComponent<Collider>());
                s.transform.SetParent(g, false);
                s.transform.position = basePos + off;
                s.transform.localScale = new Vector3(r * 2f, r * 1.6f, r * 2f);
                s.GetComponent<Renderer>().sharedMaterial = leaf[rng.Next(leaf.Length)];
                s.isStatic = true;
            }
        }

        // ================================================================== 구역 바닥 · 표시선
        static GameObject BuildZones()
        {
            var zones = new GameObject("Zones").transform;
            DPatch("Floor_Storage", zones, 0f, Z_STATION_N, SPLIT, D, MatConcStorage());
            DPatch("Floor_RobotStation", zones, 0f, Z_STATION_S, SPLIT, Z_STATION_N, MatConcStation());
            DPatch("Floor_Information", zones, 0f, 0f, SPLIT, Z_STATION_S, MatWoodInfo());
            DPatch("Floor_MainDisplay", zones, SPLIT, 0f, W, D, MatWoodMain());
            Color txt = new Color(0.33f, 0.30f, 0.28f);
            FloorLabel("STORAGE", zones, 8f, 27f, 0.09f, txt);
            FloorLabel("ROBOT STATION", zones, 7f, 17.6f, 0.08f, txt);
            FloorLabel("INFORMATION", zones, 5f, 7.5f, 0.07f, txt);
            FloorLabel("MAIN DISPLAY ZONE", zones, 46.5f, 32.2f, 0.10f, txt);
            // 서브 디스플레이 · 라운지
            Outline("Zone_SubDisplay", zones, 16f, 7.6f, SPLIT - INNER_T * 0.5f, Z_STATION_S - INNER_T * 0.5f, M("subdisp", new Color(0.70f, 0.60f, 0.95f)));
            FloorLabel("SUB DISPLAY", zones, 21.2f, 8.1f, 0.05f, new Color(0.45f, 0.38f, 0.7f));
            Outline("Zone_Lounge", zones, 16f, OUTER_T * 0.5f, SPLIT - INNER_T * 0.5f, 5.1f, M("lounge", new Color(1f, 0.78f, 0.45f)));
            FloorLabel("LOUNGE", zones, 21.2f, 4.7f, 0.05f, new Color(0.7f, 0.5f, 0.2f));
            // 비워 둘 구역: 출입구 앞 8 x 5 m (빨강) · 셔터 앞뒤 6 x 3 m · 창고 문 앞 2.85 x 3.5 m (노란 안전선)
            var kc = M("keepClear", C_KeepClear);
            var yl = MatYellow();
            Outline("KeepClear_EntranceLeft", zones, ENT_L0, OUTER_T * 0.5f, ENT_L1, 5f, kc, 0.06f);
            Outline("KeepClear_EntranceRight", zones, ENT_R0, OUTER_T * 0.5f, ENT_R1, 5f, kc, 0.06f);
            Outline("KeepClear_Shutter_Station", zones, SHUTTER_X0, Z_STATION_N - 3f, SHUTTER_X1, Z_STATION_N - INNER_T * 0.5f, yl, 0.08f);
            Outline("KeepClear_Shutter_Storage", zones, SHUTTER_X0, Z_STATION_N + INNER_T * 0.5f, SHUTTER_X1, Z_STATION_N + 3f, yl, 0.08f);
            Outline("KeepClear_StorageDoor", zones, SPLIT - INNER_T * 0.5f - 2.85f, 22.9f, SPLIT - INNER_T * 0.5f, 26.4f, yl, 0.08f);
            Outline("PickAndDropZone", zones, SPLIT - INNER_T * 0.5f - 7f, D - OUTER_T * 0.5f - 7f, SPLIT - INNER_T * 0.5f, D - OUTER_T * 0.5f, M("pickdrop", new Color(0.55f, 0.62f, 0.95f)), 0.1f);
            FloorLabel("PICK & DROP ZONE\n7 x 7 m", zones, SPLIT - 3.65f, D - 3.8f, 0.06f, new Color(0.35f, 0.42f, 0.8f));
            return zones.gameObject;
        }

        // ================================================================== 외벽 (벽돌 매스 + 유리 홀)
        static GameObject BuildShell(int obs)
        {
            var shell = new GameObject("Building").transform;
            var brick = MatBrick();
            var conc = MatConcExt();
            // ---- 남쪽 왼쪽: 벽돌 매스 (기둥 0~1 m · 유리 개구부 1~14.5 m · 벽돌 14.5~26.5 m)
            OuterWall("Wall_S_Pier", shell, new Vector2(0f, 0f), new Vector2(LOBBY_GLASS_X0, 0f), Vector2.up, brick, obs, 0f, BRICK_H);
            GlassBay("LobbyWindow", shell, LOBBY_GLASS_X0, ENT_L0, LOBBY_GLASS_TOP, obs);
            EntranceFrame("Entrance_Left", shell, ENT_L0, ENT_L1, LOBBY_GLASS_TOP);
            OuterWall("Wall_S_Lintel", shell, new Vector2(LOBBY_GLASS_X0, 0f), new Vector2(ENT_L1, 0f), Vector2.up, brick, obs, LOBBY_GLASS_TOP, BRICK_H, false);
            OuterWall("Wall_S_Info2", shell, new Vector2(ENT_L1, 0f), new Vector2(SPLIT, 0f), Vector2.up, brick, obs, 0f, BRICK_H);
            // ---- 남쪽 오른쪽: 길고 낮은 유리 커튼월 + 통합 주출입구
            CurtainWall("CurtainWall_S1", shell, new Vector2(SPLIT, 0f), new Vector2(ENT_R0, 0f), Vector2.up, obs);
            EntranceFrame("Entrance_Right", shell, ENT_R0, ENT_R1, CEIL_H);
            CurtainWall("CurtainWall_S2", shell, new Vector2(ENT_R1, 0f), new Vector2(W, 0f), Vector2.up, obs);
            // ---- 북쪽
            OuterWall("Wall_N_Left", shell, new Vector2(0f, D), new Vector2(SPLIT, D), Vector2.down, brick, obs, 0f, BRICK_H);
            OuterWall("Wall_N_Main", shell, new Vector2(SPLIT, D), new Vector2(W, D), Vector2.down, conc, obs, 0f, OUTER_H);
            // ---- 동쪽: 남쪽 16 m 유리 (가로수가 보임) + 콘크리트
            CurtainWall("CurtainWall_E", shell, new Vector2(W, 0f), new Vector2(W, EAST_GLASS_Z1), Vector2.left, obs);
            OuterWall("Wall_E", shell, new Vector2(W, EAST_GLASS_Z1), new Vector2(W, D), Vector2.left, conc, obs, 0f, OUTER_H);
            Box("Corner_SE", shell, new Vector3(W, OUTER_H * 0.5f, 0f), new Vector3(0.36f, OUTER_H, 0.36f), M("frameBlack", C_Black, 0.4f, 0.3f), obs);
            // ---- 서쪽 (부속실 문 2곳: z 2.6~3.8, 11.0~12.2)
            OuterWall("Wall_W_1", shell, new Vector2(0f, 0f), new Vector2(0f, 2.6f), Vector2.right, brick, obs, 0f, BRICK_H);
            OuterWall("Wall_W_2", shell, new Vector2(0f, 3.8f), new Vector2(0f, 11.0f), Vector2.right, brick, obs, 0f, BRICK_H);
            OuterWall("Wall_W_3", shell, new Vector2(0f, 12.2f), new Vector2(0f, D), Vector2.right, brick, obs, 0f, BRICK_H);
            OuterWall("Wall_W_Header1", shell, new Vector2(0f, 2.6f), new Vector2(0f, 3.8f), Vector2.right, brick, obs, 2.2f, BRICK_H);
            OuterWall("Wall_W_Header2", shell, new Vector2(0f, 11.0f), new Vector2(0f, 12.2f), Vector2.right, brick, obs, 2.2f, BRICK_H);
            // ---- 유리 홀 지붕 위로 보이는 벽돌 매스 동쪽 면 · 갓돌 · 유리 홀 상부 검은 띠
            TWall("BrickMass_EastParapet", shell, new Vector2(SPLIT, 0f), new Vector2(SPLIT, D), INNER_T + 0.1f, CEIL_H, BRICK_H, brick, 0, false);
            var cap = M("D_Coping", new Color(0.55f, 0.53f, 0.50f), 0.3f);
            Deco("Coping_S", shell, new Vector3(SPLIT * 0.5f, BRICK_H + 0.04f, 0f), new Vector3(SPLIT + 0.1f, 0.08f, OUTER_T + 0.1f), cap);
            Deco("Coping_N", shell, new Vector3(SPLIT * 0.5f, BRICK_H + 0.04f, D), new Vector3(SPLIT + 0.1f, 0.08f, OUTER_T + 0.1f), cap);
            Deco("Coping_W", shell, new Vector3(0f, BRICK_H + 0.04f, D * 0.5f), new Vector3(OUTER_T + 0.1f, 0.08f, D + 0.1f), cap);
            Deco("Coping_E", shell, new Vector3(SPLIT, BRICK_H + 0.04f, D * 0.5f), new Vector3(INNER_T + 0.2f, 0.08f, D + 0.1f), cap);
            var black = M("frameBlack", C_Black, 0.4f, 0.3f);
            Deco("Fascia_S", shell, new Vector3((SPLIT + W) * 0.5f, OUTER_H + 0.2f, -0.05f), new Vector3(W - SPLIT, 0.4f, OUTER_T + 0.2f), black);
            Deco("Fascia_E", shell, new Vector3(W + 0.05f, OUTER_H + 0.2f, D * 0.5f), new Vector3(OUTER_T + 0.2f, 0.4f, D), black);
            Deco("Fascia_N", shell, new Vector3((SPLIT + W) * 0.5f, OUTER_H + 0.2f, D), new Vector3(W - SPLIT, 0.4f, OUTER_T + 0.1f), cap);
            BuildAnnex(shell, obs);
            return shell.gameObject;
        }

        // ---- 부속실 (도면 왼쪽: 화장실 2 + 기계실), 낮은 벽돌 볼륨
        static void BuildAnnex(Transform shell, int obs)
        {
            var g = new GameObject("Annex_Restrooms").transform;
            g.SetParent(shell, false);
            var brick = MatBrick();
            float x0 = -6.6f;
            OuterWall("Annex_W", g, new Vector2(x0, 0f), new Vector2(x0, Z_STATION_S), Vector2.right, brick, obs, 0f, OUTER_H);
            OuterWall("Annex_S", g, new Vector2(x0, 0f), new Vector2(0f, 0f), Vector2.up, brick, obs, 0f, OUTER_H);
            OuterWall("Annex_N", g, new Vector2(x0, Z_STATION_S), new Vector2(0f, Z_STATION_S), Vector2.down, brick, obs, 0f, OUTER_H);
            InnerWall("Annex_Wall_1", g, new Vector2(x0, 4.6f), new Vector2(0f, 4.6f), obs);
            InnerWall("Annex_Wall_2", g, new Vector2(x0, 8.3f), new Vector2(0f, 8.3f), obs);
            Box("Utility_Box", g, new Vector3(-1.55f, 1.5f, 6.45f), new Vector3(3.0f, 3.0f, 2.9f), M("D_WallAnnex", new Color(0.88f, 0.89f, 0.90f), 0.3f), obs);
            Patch("Annex_Floor", g, x0, 0f, 0f, Z_STATION_S, M("tile", new Color(0.72f, 0.76f, 0.78f), 0.5f), 0.002f);
            FloorLabel("RESTROOM", g, -3.3f, 2.3f, 0.05f, new Color(0.3f, 0.3f, 0.35f));
            FloorLabel("RESTROOM", g, -3.3f, 10.7f, 0.05f, new Color(0.3f, 0.3f, 0.35f));
            FloorLabel("UTILITY", g, -4.8f, 6.45f, 0.04f, new Color(0.3f, 0.3f, 0.35f));
            DoorLeaf("Door_Restroom_S", g, new Vector3(-OUTER_T * 0.5f, 0f, 3.8f), Vector3.left, 1.2f);
            DoorLeaf("Door_Restroom_N", g, new Vector3(-OUTER_T * 0.5f, 0f, 12.2f), Vector3.left, 1.2f);
        }

        // ================================================================== 내벽 · 셔터 · 문
        static GameObject BuildInnerWalls(int obs)
        {
            var inner = new GameObject("InnerWalls").transform;
            float zn = Z_STATION_N, zs = Z_STATION_S;
            // Storage ↔ Station (z 20.6), 6 m 금속 롤업 셔터
            InnerWall("Wall_StorageStation_W", inner, new Vector2(0f, zn), new Vector2(SHUTTER_X0, zn), obs);
            InnerWall("Wall_StorageStation_E", inner, new Vector2(SHUTTER_X1, zn), new Vector2(SPLIT, zn), obs);
            InnerWall("Shutter_Header", inner, new Vector2(SHUTTER_X0, zn), new Vector2(SHUTTER_X1, zn), obs, SHUTTER_H, INNER_H);
            RollUpShutter(inner);
            // Station ↔ Information (z 13.1), 문
            InnerWall("Wall_StationInfo_W", inner, new Vector2(0f, zs), new Vector2(STATION_DOOR_X0, zs), obs);
            InnerWall("Wall_StationInfo_E", inner, new Vector2(STATION_DOOR_X1, zs), new Vector2(SPLIT, zs), obs);
            InnerWall("Door_Station_Header", inner, new Vector2(STATION_DOOR_X0, zs), new Vector2(STATION_DOOR_X1, zs), obs, 2.2f, INNER_H);
            DoorLeaf("Door_Station", inner, new Vector3(STATION_DOOR_X1, 0f, zs + INNER_T * 0.5f), Vector3.forward, STATION_DOOR_X1 - STATION_DOOR_X0);
            // 왼쪽 열 ↔ Main (x 26.5)
            if (OPEN_INFO_TO_MAIN)
            {
                // 라운지 · 서브디스플레이 옆은 벽 없이 개방 (z 0~13.1). 남은 구간이 있을 때만 벽
                if (INFO_MAIN_Z0 > 0.05f) InnerWall("Wall_Divider_Info1", inner, new Vector2(SPLIT, 0f), new Vector2(SPLIT, INFO_MAIN_Z0), obs);
                if (INFO_MAIN_Z1 < zs - 0.05f)
                {
                    InnerWall("Wall_Divider_Info2", inner, new Vector2(SPLIT, INFO_MAIN_Z1), new Vector2(SPLIT, zs), obs);
                    InnerWall("Opening_InfoMain_Header", inner, new Vector2(SPLIT, INFO_MAIN_Z0), new Vector2(SPLIT, INFO_MAIN_Z1), obs, 2.6f, INNER_H);
                }
            }
            else InnerWall("Wall_Divider_Info", inner, new Vector2(SPLIT, 0f), new Vector2(SPLIT, zs), obs);
            InnerWall("Wall_Divider_Station", inner, new Vector2(SPLIT, zs), new Vector2(SPLIT, zn), obs);
            InnerWall("Wall_Divider_Storage1", inner, new Vector2(SPLIT, zn), new Vector2(SPLIT, STORAGE_DOOR_Z0), obs);
            InnerWall("Wall_Divider_Storage2", inner, new Vector2(SPLIT, STORAGE_DOOR_Z1), new Vector2(SPLIT, D), obs);
            InnerWall("Door_Storage_Header", inner, new Vector2(SPLIT, STORAGE_DOOR_Z0), new Vector2(SPLIT, STORAGE_DOOR_Z1), obs, 2.4f, INNER_H);
            SlidingDoor(inner);
            return inner.gameObject;
        }

        /// <summary>6 m 금속 롤업 셔터: 커튼은 벽 두께 안에서 오르내림 (열리면 아랫단 0.5 m 만 보임). 콜라이더 없음</summary>
        static void RollUpShutter(Transform parent)
        {
            float cx = (SHUTTER_X0 + SHUTTER_X1) * 0.5f, w = SHUTTER_X1 - SHUTTER_X0, zn = Z_STATION_N;
            var dark = MatSteelDark();
            Deco("Shutter_Housing", parent, new Vector3(cx, SHUTTER_H + 0.27f, zn - 0.42f), new Vector3(w + 0.3f, 0.54f, 0.54f), MatSteel());
            for (int s = 0; s < 2; s++)
                Deco("Shutter_Rail_" + s, parent, new Vector3(s == 0 ? SHUTTER_X0 + 0.05f : SHUTTER_X1 - 0.05f, SHUTTER_H * 0.5f, zn), new Vector3(0.1f, SHUTTER_H, 0.34f), dark);
            var root = new GameObject("Shutter_RollUp");
            root.transform.SetParent(parent, false);
            root.transform.position = new Vector3(cx, 0f, zn);
            var panel = new GameObject("Curtain").transform;   // 원점 = 커튼 아래 끝
            panel.SetParent(root.transform, false);
            Vector3 closed = Vector3.zero, open = new Vector3(0f, SHUTTER_H - 0.5f, 0f);
            panel.localPosition = open;                         // 편집 중에는 열린 모습
            TBox("Slats", panel, panel.position + Vector3.up * (SHUTTER_H * 0.5f), new Vector3(w - 0.1f, SHUTTER_H, 0.03f), MatShutter(), 0, false);
            Deco("BottomBar", panel, panel.position + Vector3.up * 0.04f, new Vector3(w - 0.1f, 0.08f, 0.07f), dark);
            SetStaticRecursive(root, false);
            var door = root.AddComponent<AutoDoor>();
            door.panel = panel;
            door.closedLocalPosition = closed;
            door.openLocalPosition = open;
            door.sensorCenter = new Vector3(cx, 0f, zn);
            door.sensorRadius = SHUTTER_SENSOR_R;
            door.speed = 1.0f;
            door.openAmount = 1f;
        }

        /// <summary>Storage → Main 슬라이딩 도어 (Storage 쪽 벽면을 따라 북쪽으로 열림). 콜라이더 없음</summary>
        static void SlidingDoor(Transform parent)
        {
            float z0 = STORAGE_DOOR_Z0, z1 = STORAGE_DOOR_Z1, zc = (z0 + z1) * 0.5f, w = z1 - z0;
            float x = SPLIT - INNER_T * 0.5f - 0.045f;
            var dark = MatSteelDark();
            Deco("SlidingDoor_Track", parent, new Vector3(x, 2.47f, (z0 - 0.05f + z1 + w + 0.15f) * 0.5f), new Vector3(0.07f, 0.09f, 2f * w + 0.2f), dark);
            var root = new GameObject("Door_Storage");
            root.transform.SetParent(parent, false);
            root.transform.position = new Vector3(x, 0f, zc);
            var panel = new GameObject("Leaf").transform;
            panel.SetParent(root.transform, false);
            Vector3 closed = Vector3.zero, open = new Vector3(0f, 0f, w + 0.08f);
            panel.localPosition = open;
            Deco("Panel", panel, panel.position + Vector3.up * 1.2f, new Vector3(0.04f, 2.36f, w + 0.04f), M("D_DoorLeaf", new Color(0.86f, 0.86f, 0.84f), 0.35f));
            Deco("Handle", panel, panel.position + new Vector3(-0.04f, 1.05f, -w * 0.5f + 0.12f), new Vector3(0.03f, 0.5f, 0.03f), dark);
            SetStaticRecursive(root, false);
            var door = root.AddComponent<AutoDoor>();
            door.panel = panel;
            door.closedLocalPosition = closed;
            door.openLocalPosition = open;
            door.sensorCenter = new Vector3(SPLIT, 0f, zc);
            door.sensorRadius = STORAGE_DOOR_SENSOR_R;
            door.speed = 1.2f;
            door.openAmount = 1f;
        }

        // ================================================================== Information 로비
        static GameObject BuildInformation(int obs)
        {
            var g = new GameObject("Information").transform;
            // ---- 검은 석재 낮은 카운터 (이전 L 데스크 4.5 x 0.8 + 0.8 x 1.6 자리 그대로, 높이 1.05 → 0.94 m) + 하부 간접조명
            var desk = new GameObject("InfoDesk_L").transform;
            desk.SetParent(g, false);
            StoneCounter("Desk_Long", desk, new Vector3(10.25f, 0f, 9.2f), new Vector2(4.5f, 0.8f), obs);
            StoneCounter("Desk_Short", desk, new Vector3(12.1f, 0f, 10.4f), new Vector2(0.8f, 1.6f), obs);
            // ---- YONSEI EXHIBITION 입체 레터링 (북쪽 벽, 카운터 뒤)
            float wz = Z_STATION_S - INNER_T * 0.5f - 0.016f;   // 베이지 마감면
            Lettering3D(g, new Vector3(9.5f, 3.22f, wz), Vector3.back, "YONSEI", 0.085f);
            Lettering3D(g, new Vector3(9.5f, 2.70f, wz), Vector3.back, "E X H I B I T I O N", 0.03f);
            // ---- 서쪽 벽 작품 3점 + 캡션
            var art = new GameObject("LobbyArt").transform;
            art.SetParent(g, false);
            float wx = OUTER_T * 0.5f + 0.016f;
            string[] titles = { "Rhythm of Earth I", "Rhythm of Earth II", "Rhythm of Earth III" };
            float[] az = { 5.0f, 7.4f, 9.8f };
            for (int i = 0; i < 3; i++) LobbyPainting(art, "LobbyArt_" + (i + 1), wx, az[i], new Vector2(0.9f, 1.125f), "ARI_LobbyArt_" + (i + 1) + ".jpg", titles[i]);
            // ---- 액센트 조명 (작품 3점 · 레터링)
            var lights = new GameObject("AccentLights").transform;
            lights.SetParent(g, false);
            for (int i = 0; i < 3; i++) AccentSpot(lights, "Spot_LobbyArt_" + (i + 1), new Vector3(1.9f, CEIL_H - 0.3f, az[i]), new Vector3(wx, 1.6f, az[i]), 36f, 2.6f, 6.5f);
            AccentSpot(lights, "Spot_Lettering", new Vector3(9.5f, CEIL_H - 0.3f, 11.3f), new Vector3(9.5f, 3.0f, wz), 62f, 2.4f, 7f);
            // ---- 창가 낮은 벤치 (로비 유리 앞)
            var benches = new GameObject("WindowBenches").transform;
            benches.SetParent(g, false);
            WindowBench(benches, "Bench_1", new Vector3(2.35f, 0f, 0.72f), 2.0f, obs);
            WindowBench(benches, "Bench_2", new Vector3(5.05f, 0f, 0.72f), 2.0f, obs);

            // ---- 서브 디스플레이: "다이 2개 + 가벽" 조합 2세트 + 다이 1개 · 2개 조합 (자리 그대로)
            var sub = new GameObject("SubDisplay").transform;
            sub.SetParent(g, false);
            MakePartition("SubPartition_1", sub, new Vector3(18.2f, 0f, 12.55f), 0f, null);
            MakeDieGroup("SubDies_1", sub, new Vector3(18.2f, 0f, 12.05f), 0f, 2, null, true);
            MakePartition("SubPartition_2", sub, new Vector3(22.4f, 0f, 12.55f), 0f, null);
            MakeDieGroup("SubDies_2", sub, new Vector3(22.4f, 0f, 12.05f), 0f, 2, null, true);
            MakeDieGroup("SubDie_Single", sub, new Vector3(18.0f, 0f, 9.2f), 0f, 1, null, true);
            MakeDieGroup("SubDies_Pair", sub, new Vector3(22.6f, 0f, 9.2f), 0f, 2, null, true);

            // ---- 라운지: 베이지 패브릭 모듈 소파 + 오크 테이블 + 러그 (자리 그대로)
            var lounge = new GameObject("Lounge").transform;
            lounge.SetParent(g, false);
            var fabric = MatFabric();
            for (int i = 0; i < 3; i++)
            {
                Sofa("Sofa_S" + i, lounge, new Vector3(18.2f + i * 1.9f, 0f, 1.35f), 0f, fabric, obs);
                Sofa("Sofa_N" + i, lounge, new Vector3(18.2f + i * 1.9f, 0f, 3.95f), 180f, fabric, obs);
            }
            TBox("LoungeTable", lounge, new Vector3(20.1f, 0.2f, 2.65f), new Vector3(3.6f, 0.4f, 0.7f), MatOak(), obs);
            BlockVolume(lounge, new Vector3(20.1f, 0f, 2.65f), new Vector3(3.6f, 1.0f, 0.7f), obs);
            Patch("LoungeRug", lounge, 17.0f, 0.75f, 23.2f, 4.55f, M("D_Rug", new Color(0.55f, 0.47f, 0.39f), 0.05f), 0.007f);
            return g.gameObject;
        }

        static void Sofa(string name, Transform parent, Vector3 pos, float yaw, Material m, int obs)
        {
            var s = new GameObject(name).transform;
            s.SetParent(parent, false);
            s.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
            var seat = Box("Seat", s, Vector3.zero, new Vector3(1.7f, 0.42f, 0.85f), m, obs);
            seat.transform.localPosition = new Vector3(0f, 0.21f, 0f);
            var back = Box("Back", s, Vector3.zero, new Vector3(1.7f, 0.4f, 0.22f), m, obs);
            back.transform.localPosition = new Vector3(0f, 0.6f, -0.32f);
            var foot = Box("Base", s, Vector3.zero, new Vector3(1.6f, 0.06f, 0.75f), MatSteelDark(), 0, false);
            foot.transform.localPosition = new Vector3(0f, 0.03f, 0f);
        }

        /// <summary>검은 석재 카운터: 들어간 받침 + 몸체 + 상판, 받침 위 숨은 LED + 바닥에 번지는 간접광</summary>
        static void StoneCounter(string name, Transform parent, Vector3 c, Vector2 s, int obs)
        {
            var g = new GameObject(name).transform;
            g.SetParent(parent, false);
            var stone = MatStone();
            const float plinthH = 0.12f, bodyTop = 0.90f, topT = 0.04f, inset = 0.08f;
            Box("Plinth", g, c + Vector3.up * (plinthH * 0.5f), new Vector3(s.x - 2f * inset, plinthH, s.y - 2f * inset), M("D_PlinthDark", new Color(0.05f, 0.05f, 0.05f), 0.2f), obs);
            TBox("Body", g, c + Vector3.up * ((plinthH + bodyTop) * 0.5f), new Vector3(s.x, bodyTop - plinthH, s.y), stone, obs);
            TBox("Top", g, c + Vector3.up * (bodyTop + topT * 0.5f), new Vector3(s.x + 0.06f, topT, s.y + 0.06f), stone, 0, false);
            var led = MUnlit("D_LedWarm", new Color(1.9f, 1.5f, 1.0f));
            var glow = MAdd("D_FloorGlow", "ARI_GlowEdge.png", new Color(0.85f, 0.75f, 0.6f));
            foreach (var d in new[] { Vector3.back, Vector3.forward, Vector3.left, Vector3.right })
            {
                bool sideZ = Mathf.Abs(d.z) > 0.5f;          // 남 · 북 면
                float half = sideZ ? s.y * 0.5f : s.x * 0.5f;
                float len = sideZ ? s.x : s.y;
                Vector3 face = c + d * (half - inset);
                NoShadow(Box("Led", g, face + d * 0.008f + Vector3.up * (plinthH - 0.01f), sideZ ? new Vector3(len - 2f * inset, 0.012f, 0.012f) : new Vector3(0.012f, 0.012f, len - 2f * inset), led, 0, false));
                const float depth = 0.5f;
                float yaw = Mathf.Atan2(-d.x, -d.z) * Mathf.Rad2Deg;   // 텍스처의 밝은 쪽이 카운터를 향함
                QuadAt("FloorGlow", g, c + d * (half + depth * 0.5f - 0.06f) + Vector3.up * 0.009f, Quaternion.Euler(90f, yaw, 0f), new Vector2(len + 0.3f, depth), glow);
            }
        }

        /// <summary>입체 레터링: TextMesh 를 벽에서 앞으로 겹겹이 쌓아 두께를 냄 + 벽에 옅은 그림자</summary>
        static void Lettering3D(Transform parent, Vector3 wallFace, Vector3 outward, string text, float charSize)
        {
            var g = new GameObject("Lettering_" + text.Replace(" ", "")).transform;
            g.SetParent(parent, false);
            Quaternion rot = Quaternion.LookRotation(-outward, Vector3.up);   // 앞에서 읽힘
            Vector3 right = Vector3.Cross(Vector3.up, -outward).normalized;
            Label(text, g, wallFace + outward * 0.002f + right * 0.014f + Vector3.down * 0.022f, rot, charSize, new Color(0f, 0f, 0f, 0.22f)).name = "Shadow";
            const int layers = 9;
            for (int i = 0; i < layers; i++)
            {
                bool front = i == layers - 1;
                var tm = Label(text, g, wallFace + outward * (0.005f + i * 0.0045f), rot, charSize, front ? new Color(0.11f, 0.10f, 0.09f) : new Color(0.30f, 0.26f, 0.22f));
                tm.name = front ? "Face" : "Depth_" + i;
            }
        }

        static void LobbyPainting(Transform parent, string name, float wallX, float z, Vector2 size, string tex, string title)
        {
            var g = new GameObject(name).transform;
            g.SetParent(parent, false);
            Vector3 n = Vector3.right;
            Vector3 c = new Vector3(wallX + 0.044f, 1.6f, z);
            Deco("Frame", g, new Vector3(wallX + 0.021f, 1.6f, z), new Vector3(size.x + 0.06f, size.y + 0.06f, 0.04f), MatOak(), Quaternion.LookRotation(n));
            var q = QuadAt("Canvas", g, c, Quaternion.LookRotation(-n, Vector3.up), size, DMat("D_" + name, tex, Color.white, 0.12f, 0f, Vector2.zero));
            q.GetComponent<Renderer>().receiveShadows = true;
            Vector3 right = Vector3.Cross(Vector3.up, -n).normalized;   // 보는 사람의 오른쪽 (+z)
            Vector3 pc = new Vector3(wallX + 0.004f, 1.32f, z) + right * (size.x * 0.5f + 0.25f);
            Deco("Caption", g, pc, new Vector3(0.24f, 0.11f, 0.008f), M("plaque", new Color(0.97f, 0.97f, 0.95f)), Quaternion.LookRotation(n));
            var tm = Label(title + "\nARI Lab Collection, 2026", g, pc + n * 0.006f, Quaternion.LookRotation(-n, Vector3.up), 0.0045f, new Color(0.12f, 0.12f, 0.12f));
            tm.fontSize = 48;
        }

        static void AccentSpot(Transform parent, string name, Vector3 pos, Vector3 target, float angle, float intensity, float range)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.rotation = Quaternion.LookRotation(target - pos, Vector3.up);
            var l = go.AddComponent<Light>();
            l.type = LightType.Spot;
            l.spotAngle = angle;
            l.innerSpotAngle = angle * 0.55f;
            l.intensity = intensity;
            l.range = range;
            l.color = new Color(1f, 0.92f, 0.80f);
            l.shadows = LightShadows.None;
        }

        static void WindowBench(Transform parent, string name, Vector3 floorCenter, float len, int obs)
        {
            var g = new GameObject(name).transform;
            g.SetParent(parent, false);
            TBox("Seat", g, floorCenter + Vector3.up * 0.43f, new Vector3(len, 0.06f, 0.45f), MatOak(), obs);
            for (int s = 0; s < 2; s++)
                Deco("Leg_" + s, g, floorCenter + new Vector3((s == 0 ? -1f : 1f) * (len * 0.5f - 0.18f), 0.2f, 0f), new Vector3(0.05f, 0.4f, 0.4f), MatSteelDark());
            BlockVolume(g, floorCenter, new Vector3(len, 1.0f, 0.45f), obs);
        }

        /// <summary>보이지 않는 장애물 부피 (낮은 가구도 관람객의 눈높이 감지(0.6~0.85 m)와 경로 계획에 걸리게)</summary>
        static void BlockVolume(Transform parent, Vector3 floorCenter, Vector3 size, int obs)
        {
            var go = new GameObject("BlockVolume");
            go.transform.SetParent(parent, false);
            go.transform.position = floorCenter + Vector3.up * (size.y * 0.5f);
            go.AddComponent<BoxCollider>().size = size;
            go.layer = obs;
            go.isStatic = true;
        }

        // ================================================================== Robot Station
        static void BuildStation(int obs, Transform existing, List<GameObject> created)
        {
            Transform g = existing;
            if (g == null) { g = new GameObject("RobotStation").transform; created.Add(g.gameObject); }
            for (int i = 0; i < DockPositions.Length; i++)
            {
                Transform dock = existing != null ? existing.Find("Dock" + (i + 1)) : null;
                bool isNew = dock == null;
                if (isNew)
                {
                    dock = new GameObject("Dock" + (i + 1)).transform;
                    dock.SetParent(g, false);
                    dock.SetPositionAndRotation(DockPositions[i], Quaternion.identity);   // 도킹했을 때 로봇이 바라보는 방향 = 북쪽 셔터
                    if (existing != null) created.Add(dock.gameObject);
                }
                else for (int k = dock.childCount - 1; k >= 0; k--) Undo.DestroyObjectImmediate(dock.GetChild(k).gameObject);
                var parts = StyleDock(dock, i + 1);
                if (existing != null && !isNew) created.AddRange(parts);
            }

            var deco = new GameObject("StationDesign").transform;
            deco.SetParent(g, false);
            if (existing != null) created.Add(deco.gameObject);
            var steel = MatSteel();
            var dark = MatSteelDark();
            float pz = Z_STATION_N - INNER_T * 0.5f;   // 셔터 벽의 Station 쪽 면
            // ---- 정비 작업대 · 부품 캐비닛 (자리 · 크기 그대로)
            Box("MaintenanceBench", deco, new Vector3(23.0f, 0.41f, 19.95f), new Vector3(4.0f, 0.82f, 0.7f), M("D_BenchBlue", new Color(0.24f, 0.33f, 0.45f), 0.45f, 0.3f), obs);
            TBox("BenchTop", deco, new Vector3(23.0f, 0.845f, 19.95f), new Vector3(4.04f, 0.05f, 0.74f), MatOak(), 0, false);
            Deco("Pegboard", deco, new Vector3(23.0f, 1.6f, pz - 0.03f), new Vector3(3.8f, 1.1f, 0.03f), M("D_Pegboard", new Color(0.30f, 0.31f, 0.33f), 0.3f));
            var toolRed = M("D_ToolRed", new Color(0.70f, 0.14f, 0.10f), 0.4f);
            for (int t = 0; t < 7; t++)
                Deco("Tool_" + t, deco, new Vector3(21.4f + t * 0.52f, 1.45f + (t % 3) * 0.18f, pz - 0.06f), new Vector3(0.05f, 0.3f + (t % 2) * 0.12f, 0.03f), t % 3 == 0 ? toolRed : dark);
            Box("PartsCabinet", deco, new Vector3(25.85f, 0.9f, 16.55f), new Vector3(0.6f, 1.8f, 1.6f), steel, obs);
            Deco("PartsCabinet_Seam", deco, new Vector3(25.545f, 0.95f, 16.55f), new Vector3(0.012f, 1.6f, 0.012f), dark);   // 2026-12-01 정비대 x −0.5 · 캐비닛 z +0.55: 동쪽 벽에 설치 로봇 충전 독 4개 (DcsStationRobots)
            // ---- 장비 캐비닛 3개 (서쪽 북측 벽 앞: 도크 · 셔터 동선과 6 m 이상 떨어짐)
            string[] tags = { "BATTERY", "TOOLS", "SPARE PARTS" };
            for (int i = 0; i < 3; i++) EquipmentLocker(deco, "Locker_" + (i + 1), new Vector3(3.5f + i * 1.5f, 0f, pz - 0.32f), tags[i], obs);
            // ---- 셔터 옆 조작 패널
            var cp = new GameObject("Shutter_ControlPanel").transform;
            cp.SetParent(deco, false);
            float px = SHUTTER_X1 + 0.65f;
            Deco("Box", cp, new Vector3(px, 1.35f, pz - 0.06f), new Vector3(0.42f, 0.6f, 0.1f), M("D_PanelGrey", new Color(0.62f, 0.64f, 0.66f), 0.4f, 0.3f));
            Deco("Face", cp, new Vector3(px, 1.33f, pz - 0.112f), new Vector3(0.34f, 0.46f, 0.006f), dark);
            Deco("Display", cp, new Vector3(px, 1.47f, pz - 0.116f), new Vector3(0.22f, 0.09f, 0.004f), MUnlit("D_ScreenBlue", new Color(0.25f, 0.6f, 1.1f)));
            Deco("Btn_Open", cp, new Vector3(px - 0.08f, 1.29f, pz - 0.122f), new Vector3(0.06f, 0.06f, 0.02f), MUnlit("D_BtnGreen", new Color(0.2f, 0.95f, 0.35f)));
            Deco("Btn_Close", cp, new Vector3(px + 0.08f, 1.29f, pz - 0.122f), new Vector3(0.06f, 0.06f, 0.02f), MUnlit("D_BtnRed", new Color(1.0f, 0.2f, 0.15f)));
            Deco("Btn_Stop", cp, new Vector3(px, 1.17f, pz - 0.124f), new Vector3(0.09f, 0.09f, 0.025f), MatYellow());
            Label("SHUTTER", cp, new Vector3(px, 1.58f, pz - 0.118f), Quaternion.identity, 0.006f, new Color(0.1f, 0.1f, 0.1f));
            // ---- ROBOT CHARGING STATION 사인 (셔터 위)
            float cx = (SHUTTER_X0 + SHUTTER_X1) * 0.5f;
            Deco("Sign_Panel", deco, new Vector3(cx, 4.15f, pz - 0.03f), new Vector3(4.0f, 0.62f, 0.03f), M("D_SignDark", new Color(0.09f, 0.10f, 0.11f), 0.4f));
            Label("ROBOT CHARGING STATION", deco, new Vector3(cx, 4.22f, pz - 0.05f), Quaternion.identity, 0.036f, new Color(0.96f, 0.96f, 0.94f));
            Label("AUTHORIZED ROBOTS ONLY  ·  ARI DOCK 1 · 2", deco, new Vector3(cx, 3.96f, pz - 0.05f), Quaternion.identity, 0.013f, new Color(0.98f, 0.78f, 0.1f));
            // ---- 바닥 노란 안전 마킹: 셔터 앞뒤 노랑 · 검정 띠, 도크 구획선, KEEP CLEAR
            var hz = MatHazard();
            DPatch("Hazard_StationSide", deco, SHUTTER_X0, pz - 0.55f, SHUTTER_X1, pz, hz, 0.0085f);
            DPatch("Hazard_StorageSide", deco, SHUTTER_X0, Z_STATION_N + INNER_T * 0.5f, SHUTTER_X1, Z_STATION_N + INNER_T * 0.5f + 0.55f, hz, 0.0085f);
            var yl = MatYellow();
            for (int i = 0; i < DockPositions.Length; i++)
                Outline("DockBay_" + (i + 1), deco, DockPositions[i].x - 0.9f, Z_STATION_S + INNER_T * 0.5f + 0.05f, DockPositions[i].x + 0.9f, 15.7f, yl, 0.07f);
            FloorLabel("KEEP CLEAR", deco, cx, 18.9f, 0.05f, new Color(0.85f, 0.65f, 0.05f));
        }

        static List<GameObject> StyleDock(Transform dock, int idx)
        {
            Vector3 p = dock.position;
            Quaternion r = dock.rotation;
            System.Func<float, float, float, Vector3> L = (x, y, z) => p + r * new Vector3(x, y, z);
            Cyl("DockRing", dock, p + Vector3.up * 0.001f, 1.34f, 0.006f, MatYellow(), 0, false);
            Cyl("DockPad", dock, p + Vector3.up * 0.004f, 1.18f, 0.008f, M("D_DockPad", new Color(0.20f, 0.21f, 0.23f), 0.55f, 0.2f), 0, false);
            // 흰 충전기 (로봇 뒤쪽 = 벽 쪽) — 후면 카메라가 보는 표식
            Box("DockBody", dock, L(0f, 0.55f, -0.83f), new Vector3(0.62f, 1.1f, 0.22f), M("D_ChargerWhite", new Color(0.93f, 0.94f, 0.95f), 0.62f), 0, false, r);
            Box("DockCap", dock, L(0f, 1.12f, -0.83f), new Vector3(0.64f, 0.04f, 0.24f), MatSteelDark(), 0, false, r);
            Box("DockScreen", dock, L(0f, 0.86f, -0.716f), new Vector3(0.36f, 0.22f, 0.01f), MUnlit("D_ScreenBlue", new Color(0.25f, 0.6f, 1.1f)), 0, false, r);
            Box("DockLed", dock, L(0f, 0.64f, -0.716f), new Vector3(0.4f, 0.02f, 0.01f), MUnlit("D_LedGreen", new Color(0.3f, 1.4f, 0.55f)), 0, false, r);
            for (int s = 0; s < 2; s++)
                Box("Contact_" + s, dock, L(s == 0 ? -0.12f : 0.12f, 0.24f, -0.70f), new Vector3(0.07f, 0.035f, 0.04f), M("D_Copper", new Color(0.72f, 0.45f, 0.25f), 0.6f, 0.9f), 0, false, r);
            Label(idx.ToString(), dock, L(0f, 0.38f, -0.716f), r * Quaternion.Euler(0f, 180f, 0f), 0.05f, new Color(0.25f, 0.30f, 0.40f));
            Label(dock.name, dock, p + Vector3.up * 0.012f + r * new Vector3(0f, 0f, 0.95f), Quaternion.Euler(90f, r.eulerAngles.y, 0f), 0.035f, new Color(0.2f, 0.35f, 0.7f));
            var list = new List<GameObject>();
            foreach (Transform t in dock) list.Add(t.gameObject);
            return list;
        }

        static void EquipmentLocker(Transform parent, string name, Vector3 floorCenter, string tag, int obs)
        {
            var g = new GameObject(name).transform;
            g.SetParent(parent, false);
            var beige = M("D_LockerBeige", new Color(0.84f, 0.79f, 0.70f), 0.35f);
            var dark = MatSteelDark();
            Box("Body", g, floorCenter + Vector3.up * 0.8f, new Vector3(1.1f, 1.6f, 0.6f), beige, obs);
            float fz = floorCenter.z - 0.3f;   // 앞면 (남쪽)
            Deco("Seam", g, new Vector3(floorCenter.x, 0.75f, fz - 0.004f), new Vector3(0.01f, 1.3f, 0.008f), dark);
            Deco("Kick", g, new Vector3(floorCenter.x, 0.04f, fz + 0.03f), new Vector3(1.06f, 0.08f, 0.02f), dark);
            for (int s = 0; s < 2; s++) Deco("Handle_" + s, g, new Vector3(floorCenter.x + (s == 0 ? -0.06f : 0.06f), 0.95f, fz - 0.015f), new Vector3(0.02f, 0.22f, 0.02f), dark);
            Deco("Screen", g, new Vector3(floorCenter.x + 0.32f, 1.38f, fz - 0.005f), new Vector3(0.24f, 0.14f, 0.01f), MUnlit("D_ScreenBlue", new Color(0.25f, 0.6f, 1.1f)));
            Label(tag, g, new Vector3(floorCenter.x - 0.18f, 1.40f, fz - 0.008f), Quaternion.identity, 0.009f, new Color(0.15f, 0.15f, 0.15f));
        }

        // ================================================================== Storage
        static GameObject BuildStorage(int obs)
        {
            var g = new GameObject("Storage").transform;
            float wallN = D - OUTER_T * 0.5f, wallW = OUTER_T * 0.5f;
            // ---- 벽 쪽 높은 흰 수납장: 북쪽 벽 11칸 (x 1.0~12.0) · 서쪽 벽 북측 4칸 (z 29.4~33.3)
            var cabs = new GameObject("TallCabinets").transform;
            cabs.SetParent(g, false);
            for (int i = 0; i < 11; i++) Cabinet(cabs, "Cabinet_N" + i, new Vector3(1.5f + i * 1.0f, 0f, wallN - 0.31f), 0.98f, 2.4f, 0.6f, Vector3.back, obs);
            for (int i = 0; i < 4; i++) Cabinet(cabs, "Cabinet_W" + i, new Vector3(wallW + 0.31f, 0f, 29.9f + i * 0.98f), 0.96f, 2.4f, 0.6f, Vector3.right, obs);
            // ---- 서쪽 벽 계단식 흰 모듈 (보관 중인 전시 다이 600 x 600 x 700): 뒷줄 3단, 앞줄 1 · 2단 번갈아
            var mods = new GameObject("StoredModules").transform;
            mods.SetParent(g, false);
            float step = DisplayFixture.DieSize.x + 0.02f;
            for (int k = 0; k < 10; k++)
            {
                float z = 22.6f + k * step;
                for (int row = 0; row < 2; row++)
                {
                    float x = wallW + 0.32f + row * step;
                    int levels = row == 0 ? 3 : (k % 2 == 0 ? 2 : 1);
                    for (int lv = 0; lv < levels; lv++)
                    {
                        var d = MakeDie("Module_" + k + "_" + row + "_" + lv, mods, new Vector3(x, lv * DisplayFixture.DieSize.y, z), 0f, null);
                        var f = d.GetComponent<DisplayFixture>();
                        f.robotClearance = lv == 0 ? 0.2f : 0f;
                        f.Refresh();
                    }
                }
            }
            // ---- 보관 가벽 묶음 (북쪽 벽 앞, 세워서 겹침)
            var parts = new GameObject("StoredPartitions").transform;
            parts.SetParent(g, false);
            for (int i = 0; i < 6; i++)
            {
                var p = MakePartition("Stored_Partition_" + i, parts, new Vector3(13.4f, 0f, wallN - 0.75f + i * 0.11f), 0f, null);
                var f = p.GetComponent<DisplayFixture>();
                f.robotClearance = 0.2f;
                f.Refresh();
            }
            // 가운데 바닥 (x 3~19, z 21~32)과 Pick & Drop 구역은 비워 둠 — 로봇 동선: 셔터 (13.6, 23.4) → 문 (24.4, 21.9)
            return g.gameObject;
        }

        /// <summary>높은 흰 수납장 1칸: 몸체(장애물) + 문 틈 · 손잡이 · 걸레받이. front = 문이 향하는 방향</summary>
        static void Cabinet(Transform parent, string name, Vector3 floorCenter, float w, float h, float d, Vector3 front, int obs)
        {
            var g = new GameObject(name).transform;
            g.SetParent(parent, false);
            Quaternion rot = Quaternion.LookRotation(front, Vector3.up);   // 로컬 +z = 앞
            var white = M("D_ModuleWhite", new Color(0.95f, 0.95f, 0.94f), 0.25f);
            var dark = MatSteelDark();
            Box("Body", g, floorCenter + Vector3.up * (h * 0.5f + 0.04f), new Vector3(w, h - 0.08f, d), white, obs, true, rot);
            Vector3 f = floorCenter + front * (d * 0.5f);
            Deco("Kick", g, f - front * 0.04f + Vector3.up * 0.04f, new Vector3(w - 0.02f, 0.08f, 0.02f), dark, rot);
            Deco("Seam", g, f + front * 0.003f + Vector3.up * (h * 0.5f + 0.04f), new Vector3(0.008f, h - 0.16f, 0.006f), dark, rot);
            Vector3 side = rot * Vector3.right;
            for (int s = 0; s < 2; s++)
                Deco("Handle_" + s, g, f + front * 0.015f + side * (s == 0 ? -0.05f : 0.05f) + Vector3.up * 1.05f, new Vector3(0.018f, 0.3f, 0.02f), dark, rot);
        }

        // ================================================================== 천장 · 트랙 조명 · 벽 스캘럽
        static GameObject BuildArchDesign()
        {
            var root = new GameObject("ArchDesign").transform;
            // ---- 천장 (카메라가 천장 위면 숨김 → 탑뷰는 실내가 보임, 실내 카메라에는 천장 · 그늘이 보임)
            var ceil = new GameObject("Ceiling").transform;
            ceil.SetParent(root, false);
            TBox("Ceiling_Main", ceil, new Vector3(W * 0.5f, CEIL_H + 0.025f, D * 0.5f), new Vector3(W, 0.05f, D), MatCeiling(), 0, false);
            Box("Ceiling_Annex", ceil, new Vector3(-3.3f, OUTER_H + 0.025f, Z_STATION_S * 0.5f), new Vector3(6.6f, 0.05f, Z_STATION_S), M("D_CeilingWhite", new Color(0.86f, 0.86f, 0.85f), 0.2f), 0, false);
            BuildTracks(ceil);
            SetStaticRecursive(ceil.gameObject, false);
            ceil.gameObject.AddComponent<CeilingVisibility>().hideAboveY = CEIL_H - 0.1f;
            // ---- 벽면 스캘럽: 벽 가까이 천장에서 아래로 비추는 실제 스폿 조명 (빛 무늬가 벽 재질 · 그림자와 자연스럽게 섞임)
            BuildScallops(root);
            // ---- 천장 다운라이트 (실내 전체 밝기) · 구역별 반사 프로브 (목재 · 석재 · 콘크리트 반사)
            BuildDownlights(root);
            BuildReflectionProbes(root);
            return root.gameObject;
        }

        /// <summary>검은 트랙 + 원통 스폿 (어댑터 · 몸통 · 렌즈) 을 메시 2개로 합침. 콜라이더 · 그림자 없음</summary>
        static void BuildTracks(Transform parent)
        {
            var cube = PrimitiveMesh(PrimitiveType.Cube);
            var cyl = PrimitiveMesh(PrimitiveType.Cylinder);   // 높이 2, 지름 1
            var black = new List<CombineInstance>();
            var lens = new List<CombineInstance>();
            var rng = new System.Random(20261116);
            var lines = new List<Vector3>();   // (x0, x1, z)
            for (float z = 2.5f; z < D - 1f; z += 4f) lines.Add(new Vector3(SPLIT + 0.8f, W - 0.8f, z));          // Main 8줄
            foreach (float z in new[] { 3.0f, 7.0f, 11.0f }) lines.Add(new Vector3(0.8f, SPLIT - 0.8f, z));      // Information
            foreach (float z in new[] { 15.6f, 18.6f }) lines.Add(new Vector3(0.8f, SPLIT - 0.8f, z));           // Robot Station
            foreach (float z in new[] { 24.0f, 28.0f, 32.0f }) lines.Add(new Vector3(0.8f, SPLIT - 0.8f, z));    // Storage
            float ty = CEIL_H - 0.03f;
            foreach (var L in lines)
            {
                black.Add(CI(cube, Matrix4x4.TRS(new Vector3((L.x + L.y) * 0.5f, ty, L.z), Quaternion.identity, new Vector3(L.y - L.x, 0.035f, 0.045f))));
                for (float x = L.x + 1.0f; x < L.y - 0.5f; x += 2.4f)
                {
                    Vector3 p = new Vector3(x + ((float)rng.NextDouble() - 0.5f) * 0.4f, ty - 0.02f, L.z);
                    float yaw = rng.Next(4) * 90f + ((float)rng.NextDouble() - 0.5f) * 40f;
                    float tilt = 15f + (float)rng.NextDouble() * 20f;
                    Quaternion q = Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(tilt, 0f, 0f);
                    black.Add(CI(cube, Matrix4x4.TRS(p + Vector3.down * 0.03f, Quaternion.identity, new Vector3(0.05f, 0.06f, 0.05f))));    // 어댑터
                    Vector3 pivot = p + Vector3.down * 0.06f;
                    black.Add(CI(cyl, Matrix4x4.TRS(pivot + q * new Vector3(0f, -0.11f, 0f), q, new Vector3(0.1f, 0.1f, 0.1f))));         // 원통 (길이 0.2)
                    lens.Add(CI(cyl, Matrix4x4.TRS(pivot + q * new Vector3(0f, -0.212f, 0f), q, new Vector3(0.078f, 0.004f, 0.078f))));   // 렌즈
                }
            }
            CombinedRenderer("Tracks_Spots", parent, black, M("D_TrackBlack", new Color(0.04f, 0.04f, 0.045f), 0.5f, 0.6f), "ARI_Ceiling_TracksSpots");
            CombinedRenderer("Spot_Lenses", parent, lens, MUnlit("D_LensWarm", new Color(2.2f, 1.95f, 1.6f)), "ARI_Ceiling_SpotLenses");
        }

        static void BuildScallops(Transform root)
        {
            var g = new GameObject("WallWashers").transform;
            g.SetParent(root, false);
            float inner = INNER_T * 0.5f + 0.016f, outer = OUTER_T * 0.5f + 0.016f;
            for (float x = 28.2f; x < W - 0.8f; x += 2.4f) Scallop(g, new Vector3(x, 0f, D - outer), Vector3.back);                      // Main 북쪽 벽
            for (float z = EAST_GLASS_Z1 + 1.4f; z < D - 0.8f; z += 2.4f) Scallop(g, new Vector3(W - outer, 0f, z), Vector3.left);       // Main 동쪽 벽 (콘크리트)
            foreach (float z in new[] { 1.6f, 3.9f, 9.3f, 11.7f, 14.1f, 16.5f, 18.9f, 25.0f, 27.4f, 29.8f, 32.2f })                       // Main 서쪽 (칸막이, 통로 · 문 제외)
                if (!OPEN_INFO_TO_MAIN || z < INFO_MAIN_Z0 || z > INFO_MAIN_Z1)   // 라운지 옆 개방 구간에는 벽이 없음
                    Scallop(g, new Vector3(SPLIT + inner, 0f, z), Vector3.right);
            foreach (float x in new[] { 3.4f, 5.6f, 13.6f, 15.9f, 20.3f, 24.6f })                                                        // Information 북쪽 벽 (레터링 주변 제외)
                Scallop(g, new Vector3(x, 0f, Z_STATION_S - inner), Vector3.back);
            foreach (float x in new[] { 16.2f, 18.6f, 21.0f, 23.4f, 25.6f })                                                             // Information 남쪽 벽 (라운지 뒤)
                Scallop(g, new Vector3(x, 0f, outer), Vector3.forward);
            foreach (float x in new[] { 4.5f, 8.5f, 12.5f, 18.0f, 21.0f, 24.5f })                                                        // Robot Station 남쪽 벽
                Scallop(g, new Vector3(x, 0f, Z_STATION_S + inner), Vector3.forward);
        }

        /// <summary>벽에서 0.75 m 떨어진 천장 스폿이 벽 아래쪽을 비춤 → 위가 둥근 빛 무늬 (그림자 없음)</summary>
        static void Scallop(Transform parent, Vector3 wallPoint, Vector3 n)
        {
            Vector3 pos = new Vector3(wallPoint.x, CEIL_H - 0.22f, wallPoint.z) + n * 0.75f;
            Vector3 aim = new Vector3(wallPoint.x, 2.0f, wallPoint.z);
            var go = new GameObject("WallWash");
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(aim - pos, Vector3.up));
            var l = go.AddComponent<Light>();
            l.type = LightType.Spot;
            l.spotAngle = 72f;
            l.innerSpotAngle = 34f;
            l.range = 7.5f;
            l.intensity = 2.6f;
            l.color = new Color(1f, 0.87f, 0.70f);
            l.shadows = LightShadows.None;
        }

        /// <summary>천장 다운라이트: 넓은 각도 스폿 (그림자 없음)</summary>
        static void BuildDownlights(Transform root)
        {
            var g = new GameObject("Downlights").transform;
            g.SetParent(root, false);
            var pts = new List<Vector3>();
            foreach (float x in new[] { 31f, 41f, 51f, 61f }) foreach (float z in new[] { 6f, 17f, 28f }) pts.Add(new Vector3(x, 0f, z));   // Main 12
            foreach (float x in new[] { 6f, 19f }) foreach (float z in new[] { 4f, 10f }) pts.Add(new Vector3(x, 0f, z));                   // Information 4
            pts.Add(new Vector3(7f, 0f, 17f)); pts.Add(new Vector3(20f, 0f, 17.5f));                                                          // Station 2
            pts.Add(new Vector3(7f, 0f, 27.5f)); pts.Add(new Vector3(19f, 0f, 27.5f));                                                        // Storage 2
            foreach (var p in pts)
            {
                var go = new GameObject("Downlight");
                go.transform.SetParent(g, false);
                go.transform.SetPositionAndRotation(new Vector3(p.x, CEIL_H - 0.1f, p.z), Quaternion.Euler(90f, 0f, 0f));
                var l = go.AddComponent<Light>();
                l.type = LightType.Spot;
                l.spotAngle = 120f;
                l.innerSpotAngle = 60f;
                l.range = 9f;
                l.intensity = 1.1f;
                l.color = new Color(1f, 0.92f, 0.82f);
                l.shadows = LightShadows.None;
            }
        }

        /// <summary>구역별 박스 투영 반사 프로브 (실시간, Play 시작 때 1회 촬영)</summary>
        static void BuildReflectionProbes(Transform root)
        {
            var g = new GameObject("ReflectionProbes").transform;
            g.SetParent(root, false);
            Probe(g, "Probe_Main", new Vector3((SPLIT + W) * 0.5f, CEIL_H * 0.5f, D * 0.5f), new Vector3(W - SPLIT, CEIL_H, D));
            Probe(g, "Probe_Information", new Vector3(SPLIT * 0.5f, CEIL_H * 0.5f, Z_STATION_S * 0.5f), new Vector3(SPLIT, CEIL_H, Z_STATION_S));
            Probe(g, "Probe_Station", new Vector3(SPLIT * 0.5f, CEIL_H * 0.5f, (Z_STATION_S + Z_STATION_N) * 0.5f), new Vector3(SPLIT, CEIL_H, Z_STATION_N - Z_STATION_S));
            Probe(g, "Probe_Storage", new Vector3(SPLIT * 0.5f, CEIL_H * 0.5f, (Z_STATION_N + D) * 0.5f), new Vector3(SPLIT, CEIL_H, D - Z_STATION_N));
        }

        static void Probe(Transform parent, string name, Vector3 center, Vector3 size)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = new Vector3(center.x, 1.6f, center.z);   // 눈높이에서 촬영
            var p = go.AddComponent<ReflectionProbe>();
            p.mode = ReflectionProbeMode.Realtime;
            p.refreshMode = ReflectionProbeRefreshMode.OnAwake;
            p.timeSlicingMode = ReflectionProbeTimeSlicingMode.AllFacesAtOnce;
            p.boxProjection = true;
            p.size = size;
            p.center = new Vector3(0f, center.y - 1.6f, 0f);
            p.resolution = 128;
            p.importance = 1;
            p.blendDistance = 1f;
        }

        // ================================================================== 9. 촬영 시점 (Scene 뷰 + Main Camera)
        [MenuItem("ARI Lab/9. 촬영 시점/1. 외관 (길 건너편)", false, 90)] static void ShotExterior() { Shot("외관", new Vector3(36f, 1.7f, -15.5f), new Vector3(36f, 3.2f, 0f)); }
        [MenuItem("ARI Lab/9. 촬영 시점/2. Information 로비", false, 91)] static void ShotLobby() { Shot("로비", new Vector3(16.5f, 1.6f, 5.0f), new Vector3(0f, 2.1f, 8.5f)); }
        [MenuItem("ARI Lab/9. 촬영 시점/3. Robot Station 셔터", false, 92)] static void ShotStation() { Shot("Station", new Vector3(24.5f, 1.6f, 14.0f), new Vector3(13.6f, 2.0f, 20.6f)); }
        [MenuItem("ARI Lab/9. 촬영 시점/4. 메인 홀", false, 93)] static void ShotMain() { Shot("메인 홀", new Vector3(29.0f, 1.6f, 2.2f), new Vector3(50f, 2.2f, 20f)); }
        [MenuItem("ARI Lab/9. 촬영 시점/5. 조감도", false, 94)] static void ShotAerial() { Shot("조감도", new Vector3(-14f, 28f, -26f), new Vector3(30f, 0f, 15f)); }

        /// <summary>Scene 뷰와 Main Camera 를 같은 시점으로. Play 를 누르면 자유 카메라가 이 자리에서 시작</summary>
        static void Shot(string label, Vector3 pos, Vector3 target)
        {
            Quaternion rot = Quaternion.LookRotation(target - pos, Vector3.up);
            var sv = SceneView.lastActiveSceneView;
            if (sv != null)
            {
                var tmp = new GameObject("tmp_shot");
                tmp.transform.SetPositionAndRotation(pos, rot);
                sv.AlignViewToObject(tmp.transform);
                Object.DestroyImmediate(tmp);
                sv.Repaint();
            }
            var cam = Camera.main;
            if (cam != null)
            {
                Undo.RecordObject(cam.transform, "Shot " + label);
                cam.transform.SetPositionAndRotation(pos, rot);
                MarkDirty();
            }
            Debug.Log("[ARI Lab] 촬영 시점: " + label + " — Scene 뷰와 Main Camera 를 옮겼습니다 (Game 뷰 = 후처리 포함 화면).");
        }

        // ================================================================== 관람객 위치 정리 (1-b)
        /// <summary>새 가구(Obstacle)와 겹친 관람객을 가까운 빈 자리로 옮김. 옮긴 수</summary>
        static int RelocateVisitorsFromObstacles()
        {
            Physics.SyncTransforms();
            int mask = 1 << ObsLayer;
            int moved = 0;
            foreach (var w in SceneQuery.FindAll<RandomWalker>())
            {
                Vector3 p = w.transform.position;
                if (!SpotBlocked(p, mask)) continue;
                bool found = false;
                Vector3 best = p;
                for (float r = 0.5f; r <= 4.01f && !found; r += 0.5f)
                    for (int k = 0; k < 16 && !found; k++)
                    {
                        float a = k * Mathf.PI / 8f;
                        Vector3 q = p + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * r;
                        if (!InVisitorArea(q) || SpotBlocked(q, mask)) continue;
                        best = q;
                        found = true;
                    }
                if (!found) continue;
                Undo.RecordObject(w.transform, "Move visitor");
                w.transform.position = best;
                moved++;
            }
            return moved;
        }

        static bool SpotBlocked(Vector3 p, int mask) { return Physics.CheckSphere(new Vector3(p.x, 0.5f, p.z), 0.4f, mask, QueryTriggerInteraction.Ignore); }

        static bool InVisitorArea(Vector3 p)
        {
            var q = new Vector2(p.x, p.z);
            return VisitorMainArea.Contains(q) || VisitorInfoArea.Contains(q);
        }
    }
}
