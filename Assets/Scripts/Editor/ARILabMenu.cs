// ARI Unity Lab - 에디터 메뉴 "ARI Lab" (2026-11 개편: 새 도면 · 디자인 · 규격 반영)
//   0. 전체 만들기 = 1 → 2 → 3 → 4
//   1. 전시장 맵 (도면 66.5 x 34.1 m, 존·문·셔터·안내데스크·라운지·서브디스플레이·창고·부속실·도크)
//      건축·인테리어 디자인(벽돌 매스 · 유리 커튼월 · 천장 · 재료 · 로비 · Station · Storage · 조경)은 ARILabMenu.Design.cs
//   1-b. 레퍼런스 디자인만 지금 씬에 다시 적용 (작품 · 로봇 · 관람객 · 경로 지점 유지)
//   2. 작품 7점 + 전시 다이(600x600x700) + 이동형 가벽(1200x100x2600) + 레일 조명
//   2-b. 조각상·미디어 아트 위치만 옮기기 (지금 씬 유지) — 조각상은 6번 아래 빈 곳, 미디어 아트는 1·2번 사이(방문도 1번 다음). 경로·관람객 위치도 정리
//   3. 아리 2대 (Robot Station 도크, 센서 5종, LED, 10.1" 터치스크린, 제스처) + 시나리오(숫자키) + HUD
//   4. 관람객 30명 (성인 21 · 어린이 9, 무작위 보행)   4-b. 지금 씬에 관람객 10명 추가
//   5. 선택한 오브젝트를 장애물로 (외부 에셋용)
//   6. 도슨트 경로(waypoint) 만들기 — Scene 에 저장, WP 를 옮겨 경로 수정 가능 (없으면 Play 때 자동 생성)
//   7. 작품별 거리 권장값 적용·저장 — 이후 각 작품 Exhibit 에서 고친 값이 그대로 유지됨
// 좌표: x = 서→동(왼쪽→오른쪽), z = 남→북(입구 쪽 → 위). 단위 m.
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
        // ------------------------------------------------------------------ 도면 치수
        const float W = 66.5f, D = 34.1f, SPLIT = 26.5f, Z_STATION_S = 13.1f, Z_STATION_N = 20.6f;
        const float OUTER_T = 0.45f, INNER_T = 0.3f, OUTER_H = 5.5f, INNER_H = 5.5f;   // 내벽도 천장(5.5 m)까지 (2026-11-16 디자인)
        // 문·개구부 (도면에서 읽은 값, 필요하면 여기만 고치면 됨)
        const float SHUTTER_X0 = 10.6f, SHUTTER_X1 = 16.6f, SHUTTER_H = 3.0f;        // Station ↔ Storage 6 m 셔터 (높이 3 m)
        const float STATION_DOOR_X0 = 1.0f, STATION_DOOR_X1 = 2.5f;                  // Station → Information 문
        const float STORAGE_DOOR_Z0 = 21.0f, STORAGE_DOOR_Z1 = 22.8f;                // Storage → Main 문
        const float ENT_L0 = 9.3f, ENT_L1 = 12.5f, ENT_R0 = 55.5f, ENT_R1 = 58.5f;   // 전면 출입구
        // Information ↔ Main: 도면에는 실선이 있지만 실제로는 라운지 · 서브디스플레이 옆(x 26.5, z 0~13.1)에 벽이 없는 개방형 (2026-11-25).
        //   false 면 예전처럼 막힌 벽
        static readonly bool OPEN_INFO_TO_MAIN = true;
        static readonly float INFO_MAIN_Z0 = 0f;
        const float INFO_MAIN_Z1 = Z_STATION_S;
        // 조각상(네페르티티) 다이 바닥 중심. 2026-11-05: (47, 13) → (52, 21) 6번(칸딘스키) 바로 아래, 사방이 빈 곳.
        //   관람 둘레(다이 + 2.5 m = 3.1 m) 밖으로 동대각 가벽 1.1 m · 6번 관람 영역 0.8 m · 나머지 4 m 이상 여유
        static readonly Vector3 SculptureFloor = new Vector3(52f, 0f, 21f);
        const float SculptureClearRadius = 3.6f;   // 이 반경 안 관람객은 옮김 (다이 0.6 + 관람 둘레 2.5 + 여유 0.5)
        // 7. 미디어 아트: 동대각 가벽 → 1번과 2번 사이. 서쪽 대각선 가벽((31,24)→(39,15))의 84 % 지점, 남서쪽 면(입구·집결 쪽을 봄).
        //   2번(별이 빛나는 밤)은 같은 가벽 북동쪽 면 가운데라 등을 맞댐. 투어 방문 순서 1 → 7 → 2 → … → 6 (MediaArtTourRank)
        static readonly Vector3 MediaArtFront = new Vector3(-9f, 0f, -8f).normalized;
        static readonly Vector3 MediaArtCenter = new Vector3(31f + 8f * 0.84f, 1.5f, 24f - 9f * 0.84f) + MediaArtFront * (DisplayFixture.PartitionSize.z * 0.5f + 0.06f);
        const float MediaArtTourRank = 1.5f;

        static string ScenePath { get { return "Assets/Scenes/ARI_Exhibition.unity"; } }
        const string TP = "Assets/ThirdParty/";

        // ------------------------------------------------------------------ 색 (디자인팀 자료: 붉은 벽돌 · 검정/회색 프레임 · 노출 콘크리트 · 흰 무광 다이/가벽)
        static readonly Color C_Brick = new Color(0.56f, 0.27f, 0.21f);
        static readonly Color C_Concrete = new Color(0.68f, 0.68f, 0.66f);
        static readonly Color C_White = new Color(0.95f, 0.95f, 0.94f);
        static readonly Color C_Floor = new Color(0.60f, 0.60f, 0.58f);
        static readonly Color C_Black = new Color(0.08f, 0.08f, 0.09f);
        static readonly Color C_Maroon = new Color(0.36f, 0.17f, 0.16f);
        static readonly Color C_Fixture = new Color(0.93f, 0.93f, 0.92f);
        static readonly Color C_Rack = new Color(0.45f, 0.47f, 0.50f);
        static readonly Color C_KeepClear = new Color(0.95f, 0.30f, 0.30f);

        static Dictionary<string, Material> mats = new Dictionary<string, Material>();

        static Material M(string key, Color c, float smooth = 0.2f, float metal = 0f)
        {
            Material m;
            if (mats.TryGetValue(key, out m) && m != null) return m;
            m = ARIMaterials.Lit(c, smooth, metal);
            m.name = "ARI_" + key;
            mats[key] = m;
            return m;
        }

        static Material MGlass()
        {
            Material m;
            if (mats.TryGetValue("glass", out m) && m != null) return m;
            m = ARIMaterials.Glass(new Color(0.72f, 0.84f, 0.9f, 0.22f));
            m.name = "ARI_glass";
            mats["glass"] = m;
            return m;
        }

        static void EnsureAllLayers() { int a = ObsLayer, b = VisLayer, c = KeepLayer; if (a + b + c < 0) Debug.Log("layers"); }

        static Material MUnlit(string key, Color c)
        {
            Material m;
            if (mats.TryGetValue(key, out m) && m != null) return m;
            m = ARIMaterials.Unlit(c);
            m.name = "ARI_" + key;
            mats[key] = m;
            return m;
        }

        // ------------------------------------------------------------------ 레이어
        static int EnsureLayer(string name, int preferred)
        {
            int existing = LayerMask.NameToLayer(name);
            if (existing >= 0) return existing;
            var assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset");
            if (assets == null || assets.Length == 0) return 0;
            var tm = new SerializedObject(assets[0]);
            var layers = tm.FindProperty("layers");
            int slot = -1;
            if (preferred >= 8 && string.IsNullOrEmpty(layers.GetArrayElementAtIndex(preferred).stringValue)) slot = preferred;
            for (int i = 8; i < 32 && slot < 0; i++) if (string.IsNullOrEmpty(layers.GetArrayElementAtIndex(i).stringValue)) slot = i;
            if (slot < 0) { Debug.LogError("[ARI Lab] 빈 레이어 슬롯이 없습니다: " + name); return 0; }
            layers.GetArrayElementAtIndex(slot).stringValue = name;
            tm.ApplyModifiedProperties();
            Debug.Log("[ARI Lab] 레이어 '" + name + "' 생성 (index " + slot + ")");
            return slot;
        }

        static int ObsLayer { get { return EnsureLayer(SimLayers.Obstacle, 8); } }
        static int VisLayer { get { return EnsureLayer(SimLayers.Visitor, 9); } }
        static int KeepLayer { get { return EnsureLayer(SimLayers.KeepOut, 10); } }

        static void SetLayerRecursive(GameObject go, int layer)
        {
            go.layer = layer;
            foreach (Transform t in go.transform) SetLayerRecursive(t.gameObject, layer);
        }

        // ------------------------------------------------------------------ 도형 도우미
        static GameObject Box(string name, Transform parent, Vector3 center, Vector3 size, Material m, int layer, bool collider = true, Quaternion? rot = null)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = center;
            go.transform.rotation = rot ?? Quaternion.identity;
            go.transform.localScale = size;
            go.layer = layer;
            go.isStatic = true;
            if (!collider) Object.DestroyImmediate(go.GetComponent<Collider>());
            go.GetComponent<Renderer>().sharedMaterial = m;
            return go;
        }

        static GameObject Cyl(string name, Transform parent, Vector3 basePos, float diameter, float height, Material m, int layer, bool collider = true)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = basePos + Vector3.up * (height * 0.5f);
            go.transform.localScale = new Vector3(diameter, height * 0.5f, diameter);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            if (collider) go.AddComponent<MeshCollider>();
            go.layer = layer;
            go.isStatic = true;
            go.GetComponent<Renderer>().sharedMaterial = m;
            return go;
        }

        /// <summary>a→b 선분을 따라 두께 th, 높이 y0~y1 인 벽 상자</summary>
        static GameObject WallBox(string name, Transform parent, Vector2 a, Vector2 b, float th, float y0, float y1, Material m, int layer, bool collider = true)
        {
            Vector3 A = new Vector3(a.x, 0f, a.y), B = new Vector3(b.x, 0f, b.y);
            Vector3 d = B - A;
            if (d.magnitude < 0.01f) return null;
            var go = Box(name, parent, (A + B) * 0.5f + Vector3.up * ((y0 + y1) * 0.5f), new Vector3(th, y1 - y0, d.magnitude), m, layer, collider,
                         Quaternion.LookRotation(d.normalized, Vector3.up));
            return go;
        }

        /// <summary>바닥 위 얇은 판 (충돌 없음)</summary>
        static GameObject Patch(string name, Transform parent, float x0, float z0, float x1, float z1, Material m, float y = 0.003f)
        {
            return Box(name, parent, new Vector3((x0 + x1) * 0.5f, y, (z0 + z1) * 0.5f), new Vector3(Mathf.Abs(x1 - x0), 0.006f, Mathf.Abs(z1 - z0)), m, 0, false);
        }

        /// <summary>바닥 사각 테두리 선</summary>
        static void Outline(string name, Transform parent, float x0, float z0, float x1, float z1, Material m, float w = 0.08f)
        {
            var g = new GameObject(name).transform;
            g.SetParent(parent, false);
            Patch("S", g, x0, z0, x1, z0 + w, m, 0.006f);
            Patch("N", g, x0, z1 - w, x1, z1, m, 0.006f);
            Patch("W", g, x0, z0, x0 + w, z1, m, 0.006f);
            Patch("E", g, x1 - w, z0, x1, z1, m, 0.006f);
        }

        static TextMesh Label(string text, Transform parent, Vector3 pos, Quaternion rot, float charSize, Color c, bool billboard = false)
        {
            var go = new GameObject("Label_" + text.Replace("\n", " "));
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.rotation = rot;
            var tm = go.AddComponent<TextMesh>();
            tm.text = text;
            tm.fontSize = 64;
            tm.characterSize = charSize;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.color = c;
            ARIFonts.ApplyDepthTested(tm);
            go.AddComponent<KoreanLabel>().billboard = billboard;
            return tm;
        }

        static TextMesh FloorLabel(string text, Transform parent, float x, float z, float charSize, Color c)
        {
            return Label(text, parent, new Vector3(x, 0.012f, z), Quaternion.Euler(90f, 0f, 0f), charSize, c);
        }

        static void MarkDirty() { EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene()); }

        static T FindInScene<T>() where T : Component { return SceneQuery.FindFirst<T>(); }

        static void RemoveIfExists(string name)
        {
            var old = GameObject.Find(name);
            if (old != null) Undo.DestroyObjectImmediate(old);
        }

        // ------------------------------------------------------------------ ThirdParty 임포트 설정 확인 (스크립트보다 FBX 가 먼저 임포트된 경우 대비)
        static void EnsureThirdPartyImport()
        {
            foreach (var path in new[] { TP + "People/Visitor_Xbot.fbx", TP + "Sculpture/Nefertiti.fbx", TP + "Relief/TactileRelief_GreatWave.fbx" })
            {
                var mi = AssetImporter.GetAtPath(path) as ModelImporter;
                if (mi == null) continue;
                bool people = path.Contains("/People/");
                var wantAnim = people ? ModelImporterAnimationType.Legacy : ModelImporterAnimationType.None;
                bool changed = false;
                if (mi.animationType != wantAnim) { mi.animationType = wantAnim; changed = true; }
                if (mi.importAnimation != people) { mi.importAnimation = people; changed = true; }
                if (mi.materialImportMode != ModelImporterMaterialImportMode.None) { mi.materialImportMode = ModelImporterMaterialImportMode.None; changed = true; }
                if (people)
                {
                    var clips = mi.clipAnimations != null && mi.clipAnimations.Length > 0 ? mi.clipAnimations : mi.defaultClipAnimations;
                    foreach (var c in clips) if (!c.loopTime || c.wrapMode != WrapMode.Loop) { c.loopTime = true; c.wrapMode = WrapMode.Loop; changed = true; }
                    if (changed) mi.clipAnimations = clips;
                }
                if (changed) { mi.SaveAndReimport(); Debug.Log("[ARI Lab] 임포트 설정 갱신: " + path); }
            }
            var ti = AssetImporter.GetAtPath(TP + "Sculpture/Nefertiti_Normal.jpg") as TextureImporter;
            if (ti != null && ti.textureType != TextureImporterType.NormalMap) { ti.textureType = TextureImporterType.NormalMap; ti.SaveAndReimport(); }
        }

        // ================================================================== 0. 전체
        [MenuItem("ARI Lab/0. 전체 만들기 (맵 + 작품 + 로봇 + 관람객)", false, 0)]
        public static void BuildAll()
        {
            if (!BuildMapInternal()) return;
            BuildExhibitsInternal();
            BuildRobotsInternal();
            BuildVisitorsInternal();
            EditorSceneManager.SaveScene(SceneManager.GetActiveScene(), ScenePath);
            Debug.Log("[ARI Lab] 전체 완료 → " + ScenePath + "  Play: 방향키 조종 / 0 로봇 전환 / 1 도슨트 / 2 상황 / Esc 수동");
        }

        // ================================================================== 1. 맵
        [MenuItem("ARI Lab/1. 전시장 맵 만들기 (도면 66.5 x 34.1 m)", false, 1)]
        public static void BuildMap()
        {
            if (BuildMapInternal()) Debug.Log("[ARI Lab] 맵 완료. 다음: 메뉴 2 (작품) → 3 (로봇) → 4 (관람객)");
        }

        static bool BuildMapInternal()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return false;
            mats.Clear(); tileOf.Clear();
            EnsureAllLayers();
            int obs = ObsLayer;
            EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

            // ---- 해 · 앰비언트 + 건축 (바닥 · 외벽 · 내벽 · 셔터 · 문 · 구역 가구 · 도크 · 천장 · 조경) — ARILabMenu.Design.cs
            ApplySceneLighting();
            BuildArchitecture(obs, null);

            // ---- 시나리오 지점
            var pts = new GameObject("ScenarioPoints").transform;
            var gather = new GameObject("GatherPoint");
            gather.transform.SetParent(pts, false);
            gather.transform.SetPositionAndRotation(ExhibitionLayout.GatherRobotPosition, ExhibitionLayout.GatherRobotRotation);   // 라운지 집결 구역을 바라봄
            var exitP = new GameObject("ExitPoint");
            exitP.transform.SetParent(pts, false);
            exitP.transform.SetPositionAndRotation(new Vector3(57f, 0f, 6.5f), Quaternion.Euler(0f, 180f, 0f)); // 오른쪽 출입구를 향함

            // ---- 전역 경로 계획 지도 (다음 단계 이동 알고리즘용)
            var gridGo = new GameObject("NavGrid");
            var grid = gridGo.AddComponent<GridPlanner>();
            grid.origin = new Vector2(-0.5f, -0.5f); grid.size = new Vector2(W + 1f, D + 1f);
            grid.staticMask = SimLayers.StaticMapMask;

            // ---- 카메라 · HUD
            var cam = Camera.main;
            if (cam != null)
            {
                cam.transform.position = new Vector3(19f, 5f, 9f);
                cam.transform.rotation = Quaternion.Euler(28f, 20f, 0f);
                cam.farClipPlane = 400f;
                var fc = cam.gameObject.AddComponent<FollowCamera>();
                fc.topDownCenter = new Vector3(W * 0.5f - 2f, 0f, D * 0.5f);
                fc.topDownHeight = 52f;
            }
            new GameObject("SimHUD").AddComponent<SimHUD>();

            if (!AssetDatabase.IsValidFolder("Assets/Scenes")) AssetDatabase.CreateFolder("Assets", "Scenes");
            EditorSceneManager.SaveScene(SceneManager.GetActiveScene(), ScenePath);
            return true;
        }

        // ================================================================== 전시 다이 / 가벽 (규격)
        /// <summary>전시 다이 1개 600 x 600 x 700. pos = 바닥 중심</summary>
        static GameObject MakeDie(string name, Transform parent, Vector3 pos, float yaw, Exhibit ex)
        {
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
            var s = DisplayFixture.DieSize;
            var body = Box("Body", root.transform, pos + Vector3.up * (s.y * 0.5f), s, M("fixture", C_Fixture, 0.12f), ObsLayer, true, root.transform.rotation);
            body.transform.SetParent(root.transform, true);
            var f = root.AddComponent<DisplayFixture>();
            f.type = DisplayFixture.FixtureType.Die; f.exhibit = ex; f.robotClearance = 0.3f;
            f.Refresh();
            return root;
        }

        /// <summary>다이 1 / 2(가로) / 4(2x2) 조합. center = 바닥 중심. 소품 여부</summary>
        static List<GameObject> MakeDieGroup(string name, Transform parent, Vector3 center, float yaw, int count, Exhibit ex, bool props)
        {
            var list = new List<GameObject>();
            var g = new GameObject(name).transform;
            g.SetParent(parent, false);
            g.SetPositionAndRotation(center, Quaternion.Euler(0f, yaw, 0f));
            var offs = new List<Vector3>();
            float h = DisplayFixture.DieSize.x * 0.5f + 0.002f;
            if (count == 1) offs.Add(Vector3.zero);
            else if (count == 2) { offs.Add(new Vector3(-h, 0f, 0f)); offs.Add(new Vector3(h, 0f, 0f)); }
            else { offs.Add(new Vector3(-h, 0f, -h)); offs.Add(new Vector3(h, 0f, -h)); offs.Add(new Vector3(-h, 0f, h)); offs.Add(new Vector3(h, 0f, h)); }
            for (int i = 0; i < offs.Count; i++) list.Add(MakeDie("Die_" + i, g, g.TransformPoint(offs[i]), yaw, ex));
            if (props)
            {
                // 서브 디스플레이 소품 (도자기·오브제)
                var colors = new[] { new Color(0.75f, 0.55f, 0.4f), new Color(0.3f, 0.4f, 0.5f), new Color(0.85f, 0.8f, 0.7f) };
                for (int i = 0; i < offs.Count; i++)
                    Cyl("Object_" + i, g, g.TransformPoint(offs[i]) + Vector3.up * 0.7f, 0.18f + 0.04f * (i % 2), 0.25f + 0.1f * (i % 3), M("prop" + (i % 3), colors[i % 3], 0.5f), ObsLayer, false);
            }
            return list;
        }

        /// <summary>이동형 가벽 1장 1200 x 100 x 2600 (+ 받침 다리). pos = 바닥 중심, yaw = 판 방향</summary>
        static GameObject MakePartition(string name, Transform parent, Vector3 pos, float yaw, Exhibit ex)
        {
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
            var s = DisplayFixture.PartitionSize;
            var body = Box("Body", root.transform, root.transform.TransformPoint(new Vector3(0f, s.y * 0.5f + 0.04f, 0f)), new Vector3(s.x, s.y - 0.08f, s.z), M("fixture", C_Fixture, 0.12f), ObsLayer, true, root.transform.rotation);
            body.transform.SetParent(root.transform, true);
            for (int k = 0; k < 2; k++)
            {
                float lx = (k == 0 ? -1f : 1f) * (s.x * 0.5f - 0.12f);
                var foot = Box("Foot_" + k, root.transform, root.transform.TransformPoint(new Vector3(lx, 0.02f, 0f)), new Vector3(0.05f, 0.04f, 0.42f), M("feet", new Color(0.85f, 0.85f, 0.85f), 0.4f, 0.5f), 0, false, root.transform.rotation);
                foot.transform.SetParent(root.transform, true);
            }
            var f = root.AddComponent<DisplayFixture>();
            f.type = DisplayFixture.FixtureType.Partition; f.exhibit = ex; f.robotClearance = 0.2f;
            f.Refresh();
            return root;
        }

        /// <summary>a→b 선을 따라 가벽을 이어 붙임 (개수 = 길이 / 1.2 반올림, 선 중앙 정렬)</summary>
        static List<GameObject> PartitionLine(string name, Transform parent, Vector2 a, Vector2 b)
        {
            var list = new List<GameObject>();
            var g = new GameObject(name).transform;
            g.SetParent(parent, false);
            Vector3 A = new Vector3(a.x, 0f, a.y), B = new Vector3(b.x, 0f, b.y);
            Vector3 d = (B - A);
            float len = d.magnitude;
            Vector3 dir = d / len;
            int n = Mathf.Max(1, Mathf.RoundToInt(len / DisplayFixture.PartitionSize.x));
            float step = DisplayFixture.PartitionSize.x + 0.004f;
            Vector3 mid = (A + B) * 0.5f;
            float yaw = Quaternion.LookRotation(Vector3.Cross(dir, Vector3.up), Vector3.up).eulerAngles.y;   // 판의 가로(x)가 선 방향
            for (int i = 0; i < n; i++)
            {
                Vector3 p = mid + dir * ((i - (n - 1) * 0.5f) * step);
                list.Add(MakePartition(name + "_" + (i + 1), g, p, yaw, null));
            }
            return list;
        }

        // ================================================================== 2. 작품 + 다이 + 가벽 + 조명
        [MenuItem("ARI Lab/2. 작품 7점 + 전시 다이·가벽 + 조명 배치", false, 2)]
        public static void BuildExhibits()
        {
            if (GameObject.Find("Zones") == null) { EditorUtility.DisplayDialog("ARI Lab", "먼저 메뉴 1 (전시장 맵)을 실행하세요.", "OK"); return; }
            BuildExhibitsInternal();
            EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
        }

        // ------------------------------------------------------------------ 2-b. 조각상 · 미디어 아트 위치만 옮기기
        [MenuItem("ARI Lab/2-b. 조각상 · 미디어 아트 위치 옮기기 (지금 씬 유지)", false, 2)]
        public static void MoveSculptureInScene()
        {
            Exhibit sc = null, media = null;
            foreach (var ex in SceneQuery.FindAll<Exhibit>())
            {
                if (ex.IsFreeStanding) sc = ex;
                else if (ex.kind == Exhibit.Kind.MediaArt) media = ex;
            }
            if (sc == null && media == null) { EditorUtility.DisplayDialog("ARI Lab", "조각상 · 미디어 아트가 없습니다. 먼저 메뉴 2 (작품)를 실행하세요.", "OK"); return; }
            EnsureAllLayers();
            var log = new System.Text.StringBuilder();
            if (sc != null)
            {
                float d = MoveExhibitRigid(sc, SculptureFloor + Vector3.up * sc.transform.position.y, sc.transform.rotation);
                log.Append("조각상 → (" + SculptureFloor.x + ", " + SculptureFloor.z + ")" + (d > 0.01f ? " " + d.ToString("F1") + " m 이동" : " (이미 새 위치)"));
                Undo.RecordObject(sc, "Sculpture distance");
                sc.ApplyRecommendedDistance(true);   // 로봇이 관람객 왼쪽에 섬 (경로 엇갈림 방지)
                sc.EnsureKeepOut();
                foreach (var f in sc.GetComponentsInChildren<DisplayFixture>(true)) f.Refresh();
                EditorUtility.SetDirty(sc);
            }
            if (media != null)
            {
                float d = MoveExhibitRigid(media, MediaArtCenter, Quaternion.LookRotation(MediaArtFront, Vector3.up));
                log.Append(" · 미디어 아트 → 1·2번 사이 서쪽 대각선 가벽 (" + MediaArtCenter.x.ToString("F1") + ", " + MediaArtCenter.z.ToString("F1") + "), 방문 순서 1 → 7 → 2" + (d > 0.01f ? ", " + d.ToString("F1") + " m 이동" : " (이미 새 위치)"));
                // 걸린 가벽 연결 바꾸기: 이전 가벽에서 떼고 서쪽 대각선 가벽에 붙임
                foreach (var f in SceneQuery.FindAll<DisplayFixture>())
                {
                    if (f.exhibit == media && f.type == DisplayFixture.FixtureType.Partition) { Undo.RecordObject(f, "Unlink"); f.exhibit = null; f.Refresh(); EditorUtility.SetDirty(f); }
                }
                var dw = GameObject.Find("Wall_Diagonal_West");
                if (dw != null)
                {
                    // 2번이 걸린 판은 그대로 두고, 미디어 아트 가까운 판만 연결
                    var line = new List<GameObject>();
                    foreach (Transform t in dw.transform)
                    {
                        var f = t.GetComponent<DisplayFixture>();
                        if (f != null && f.exhibit == null) line.Add(t.gameObject);
                    }
                    foreach (var go in line) Undo.RecordObject(go.GetComponent<DisplayFixture>(), "Link");
                    LinkPartitions(line, media);
                }
                Undo.RecordObject(media, "Media distance");
                media.tourRank = MediaArtTourRank;
                media.ApplyRecommendedDistance(true);
                media.EnsureKeepOut();
                EditorUtility.SetDirty(media);
            }
            int moved = ClearVisitorsAround(SculptureFloor, SculptureClearRadius) + ClearVisitorsAround(NavMath.Flat(MediaArtCenter) + MediaArtFront * 0.5f, 1.0f);
            MarkDirty();
            bool hadRoute = SceneQuery.FindAll<DocentRoute>().Count > 0;
            if (hadRoute) BakeDocentRoute();     // 해설 위치가 바뀌었으므로 저장된 경로도 다시 만듦 (없으면 Play 때 자동 생성)
            else EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
            if (sc != null) Selection.activeGameObject = sc.gameObject;
            Debug.Log("[ARI Lab] " + log + ". 주변 관람객 " + moved + "명 옮김" + (hadRoute ? ", 도슨트 경로 다시 저장" : ""));
        }

        /// <summary>작품을 새 위치·방향으로 통째로 옮김 (자식인 다이·모델·명판·KeepOut 은 따라오고, TrackLights 아래 레일·스포트라이트도 같이). 이동 거리 반환</summary>
        static float MoveExhibitRigid(Exhibit ex, Vector3 newPos, Quaternion newRot)
        {
            var t = ex.transform;
            float dist = NavMath.Flat(newPos - t.position).magnitude;
            float ang = Quaternion.Angle(t.rotation, newRot);
            if (dist < 0.01f && ang < 0.1f) return 0f;
            Matrix4x4 xf = Matrix4x4.TRS(newPos, newRot, Vector3.one) * Matrix4x4.TRS(t.position, t.rotation, Vector3.one).inverse;
            Quaternion dq = newRot * Quaternion.Inverse(t.rotation);
            var lights = GameObject.Find("TrackLights");
            if (lights != null)
                foreach (Transform l in lights.transform)
                    if (l.name == "Rail_" + ex.order || l.name.StartsWith("Spot_" + ex.order + "_"))
                    {
                        Undo.RecordObject(l, "Move exhibit light");
                        l.SetPositionAndRotation(xf.MultiplyPoint3x4(l.position), dq * l.rotation);
                    }
            Undo.RecordObject(t, "Move exhibit");
            t.SetPositionAndRotation(newPos, newRot);
            return dist;
        }

        /// <summary>center 반경 radius 안에 서 있는 관람객을 바깥(radius + 0.6 m)의 빈 자리로 옮김. 옮긴 수</summary>
        static int ClearVisitorsAround(Vector3 center, float radius)
        {
            Physics.SyncTransforms();
            int moved = 0;
            center = NavMath.Flat(center);
            int mask = SimLayers.StaticMapMask;
            foreach (var w in SceneQuery.FindAll<RandomWalker>())
            {
                Vector3 p = w.transform.position;
                Vector3 d = NavMath.Flat(p - center);
                if (d.magnitude >= radius) continue;
                Vector3 dir = d.sqrMagnitude > 1e-4f ? d.normalized : Vector3.back;
                Vector3 best = p; bool found = false;
                for (int k = 0; k < 24 && !found; k++)
                {
                    // 원래 방향부터 좌우로 15° 씩 넓혀 가며 빈 곳을 찾음
                    float ang = ((k + 1) / 2) * 15f * (k % 2 == 0 ? 1f : -1f);
                    Vector3 q = center + Quaternion.AngleAxis(ang, Vector3.up) * dir * (radius + 0.6f);
                    q.y = p.y;
                    if (!Physics.CheckSphere(new Vector3(q.x, 0.9f, q.z), 0.4f, mask, QueryTriggerInteraction.Collide)) { best = q; found = true; }
                }
                if (!found) continue;
                Undo.RecordObject(w.transform, "Move visitor");
                w.transform.position = best;
                moved++;
            }
            return moved;
        }

        static void BuildExhibitsInternal()
        {
            EnsureThirdPartyImport();
            RemoveIfExists("MainDisplay");
            EnsureAllLayers();
            var root = new GameObject("MainDisplay").transform;
            Undo.RegisterCreatedObjectUndo(root.gameObject, "Create MainDisplay");
            var walls = new GameObject("Partitions").transform; walls.SetParent(root, false);
            var exRoot = new GameObject("Exhibits").transform; exRoot.SetParent(root, false);
            var lights = new GameObject("TrackLights").transform; lights.SetParent(root, false);

            // ---- 가벽 선 (이전 배치와 같은 자리, 규격 가벽 1.2 m 단위로 구성)
            var lineN = PartitionLine("Wall_Long_North", walls, new Vector2(31f, 29f), new Vector2(60f, 29f));
            var lineS = PartitionLine("Wall_Long_South", walls, new Vector2(31f, 6f), new Vector2(48f, 6f));
            var lineDW = PartitionLine("Wall_Diagonal_West", walls, new Vector2(31f, 24f), new Vector2(39f, 15f));
            var lineDE = PartitionLine("Wall_Diagonal_East", walls, new Vector2(55f, 24f), new Vector2(62f, 15f));
            var lineMid = PartitionLine("Panel_Mid", walls, new Vector2(44f, 17f), new Vector2(44f, 24f));
            PartitionLine("Panel_East", walls, new Vector2(51f, 9f), new Vector2(51f, 15f));
            // 입구 쪽 보조 다이 (QR 안내판)
            for (int i = 0; i < 4; i++)
            {
                var dg = MakeDieGroup("Info_Die_" + (i + 1), walls, new Vector3(33f + i * 4f, 0f, 2.5f), 0f, 1, null, false);
                Box("QR_Panel", dg[0].transform, new Vector3(33f + i * 4f, 0.86f, 2.5f), new Vector3(0.3f, 0.3f, 0.02f), M("qr", new Color(0.15f, 0.15f, 0.15f)), 0, false, Quaternion.Euler(-70f, 180f, 0f));
            }

            Vector3 nDW = new Vector3(9f, 0f, 8f).normalized;    // 서쪽 대각선 가벽의 북동쪽 면
            Vector3 nDE = new Vector3(-9f, 0f, -7f).normalized;  // 동쪽 대각선 가벽의 남서쪽 면
            float face = DisplayFixture.PartitionSize.z * 0.5f;

            // 1. 촉각 부조 — 다이 2개 + 가벽 조합, 호쿠사이 「높은 파도」 부조
            {
                var ex = NewExhibit(exRoot, 1, Exhibit.Kind.TactileRelief, "촉각 부조: 가나가와 해변의 높은 파도", "Tactile Relief: The Great Wave", "가쓰시카 호쿠사이", "c.1831",
                    "목판화의 파도 선을 손끝으로 느낄 수 있게 부조로 만든 작품입니다. 높게 솟은 파도와 멀리 작은 후지산을 만져 보세요.",
                    new Vector3(38f, 0.78f, 6f + face + 0.32f), Vector3.forward, new Vector2(1.2f, 0.6f));
                MakeDieGroup("Relief_Dies", ex.transform, new Vector3(38f, 0f, 6f + face + 0.32f), 0f, 2, ex, false);
                ReliefModel(ex.transform, new Vector3(38f, 0.705f, 6f + face + 0.32f));
                foreach (var p in lineS) if (Vector3.Distance(p.transform.position, new Vector3(38f, 0f, 6f)) < 1.3f) p.GetComponent<DisplayFixture>().exhibit = ex;
                Plaque(ex, new Vector3(39.4f, 1.25f, 6f + face + 0.01f), Vector3.forward);
                Spot(lights, ex, 1);
            }
            // 2. 풍경화 — 반 고흐 「별이 빛나는 밤」 (서쪽 대각선 가벽)
            {
                Vector3 c = new Vector3(35f, 1.5f, 19.5f) + nDW * (face + 0.03f);
                var ex = NewExhibit(exRoot, 2, Exhibit.Kind.Painting, "풍경화: 별이 빛나는 밤", "The Starry Night", "빈센트 반 고흐", "1889",
                    "생레미 요양원 창밖의 밤 풍경을 소용돌이치는 붓질로 그렸습니다. 1 m 앞에서 붓 터치를 살펴보세요.", c, nDW, new Vector2(1.44f, 0.9f));
                Painting(ex, TP + "Paintings/VanGogh_StarryNight_1889.jpg", true, Vector2.one, Vector2.zero);
                LinkPartitions(lineDW, ex);
                Plaque(ex, c - ex.VisitorsRightDir * 1.05f + Vector3.down * 0.25f, nDW);
                Spot(lights, ex, 1);
            }
            // 3. 대형 벽화 — 터너 「미노타우로스호의 난파」 (북쪽 긴 가벽, 5.4 x 2.1 m 로 크롭)
            {
                Vector3 c = new Vector3(37f, 1.35f, 29f - face - 0.02f);
                var ex = NewExhibit(exRoot, 3, Exhibit.Kind.Mural, "대형 벽화: 미노타우로스호의 난파", "The Wreck of a Transport Ship (mural)", "J. M. W. 터너", "c.1810",
                    "폭 5 m 가 넘는 벽화로 확대한 바다 그림입니다. 전체 구도를 보려면 3 m 이상 물러서서 감상하세요.", c, Vector3.back, new Vector2(5.4f, 2.1f));
                float aspectImg = 1000f / 690f, aspectWall = 5.4f / 2.1f;
                float sy = aspectImg / aspectWall;
                Painting(ex, TP + "Paintings/Turner_ShipwreckOfTheMinotaur_1810.jpg", false, new Vector2(1f, sy), new Vector2(0f, (1f - sy) * 0.5f));
                LinkPartitions(lineN, ex);
                Plaque(ex, c - ex.VisitorsRightDir * 3.2f + Vector3.down * 0.05f, Vector3.back);
                Spot(lights, ex, 2);
            }
            // 4. 초상화 — 마티스 「모자를 쓴 여인」 (가운데 패널)
            {
                Vector3 c = new Vector3(44f - face - 0.03f, 1.5f, 21f);
                var ex = NewExhibit(exRoot, 4, Exhibit.Kind.Portrait, "초상화: 모자를 쓴 여인", "Woman with a Hat", "앙리 마티스", "1905",
                    "야수파를 알린 초상화입니다. 얼굴의 초록·보라색 붓 자국이 보이도록 가까이서 감상하세요.", c, Vector3.left, new Vector2(0.66f, 0.9f));
                Painting(ex, TP + "Paintings/Matisse_WomanWithAHat_1905.jpg", true, Vector2.one, Vector2.zero);
                LinkPartitions(lineMid, ex);
                Plaque(ex, c - ex.VisitorsRightDir * 0.75f + Vector3.down * 0.2f, Vector3.left);
                Spot(lights, ex, 1);
            }
            // 5. 조각상 — 네페르티티 흉상 (다이 4개 조합 위)
            {
                Vector3 floor = SculptureFloor;   // 사방 5 m 이상 빈 곳 (위 상수 설명)
                float h = 0.55f;
                var ex = NewExhibit(exRoot, 5, Exhibit.Kind.Sculpture, "조각상: 네페르티티 흉상", "Bust of Nefertiti (replica scan)", "투트모세 (고대 이집트)", "c.1345 BC",
                    "고대 이집트 왕비 네페르티티의 채색 석회암 흉상(복제 스캔)입니다. 다이 둘레 2.5 m 밖에서 한 바퀴 돌며 감상하세요.",
                    floor + Vector3.up * (0.7f + h * 0.55f), Vector3.back, new Vector2(1.2f, h));
                MakeDieGroup("Sculpture_Dies", ex.transform, floor, 0f, 4, ex, false);
                SculptureModel(ex.transform, floor + Vector3.up * 0.705f, h, 180f);
                Plaque(ex, floor + new Vector3(0.32f, 0.45f, -0.6f), Vector3.back);   // 다이 앞면에 붙인 명판
                Spot(lights, ex, 1);
            }
            // 6. 추상화 — 칸딘스키 「구성 VII」 (북쪽 긴 가벽 동쪽)
            {
                Vector3 c = new Vector3(53f, 1.45f, 29f - face - 0.03f);
                var ex = NewExhibit(exRoot, 6, Exhibit.Kind.Abstract, "추상화: 구성 VII", "Composition VII", "바실리 칸딘스키", "1913",
                    "형태와 색이 음악처럼 부딪히는 칸딘스키의 대표 추상화입니다. 2 m 떨어져 색면의 대비를 보세요.", c, Vector3.back, new Vector2(2.4f, 1.6f));
                Painting(ex, TP + "Paintings/Kandinsky_CompositionVII_1913.jpg", false, Vector2.one, Vector2.zero);
                LinkPartitions(lineN, ex);
                Plaque(ex, c - ex.VisitorsRightDir * 1.55f + Vector3.down * 0.15f, Vector3.back);
                Spot(lights, ex, 1);
            }
            // 7. 미디어 아트 — 뭉크 「절규」 를 일렁이는 화면으로 (1·2번 사이: 서쪽 대각선 가벽 남서쪽 면, 세로형 디스플레이. 방문은 1번 다음)
            {
                Vector3 c = MediaArtCenter;
                var ex = NewExhibit(exRoot, 7, Exhibit.Kind.MediaArt, "미디어 아트: 움직이는 절규", "The Scream — moving image", "에드바르 뭉크 (재해석)", "1893 / 2026",
                    "뭉크의 「절규」 하늘과 강물이 실제로 일렁이도록 만든 영상 작품입니다. 화면 앞 2 m 에서 감상하세요.", c, MediaArtFront, new Vector2(0.86f, 1.1f));
                MediaScreen(ex, TP + "Paintings/Munch_TheScream_1893.jpg");
                ex.tourRank = MediaArtTourRank;
                LinkPartitions(lineDW, ex);
                Plaque(ex, c - ex.VisitorsRightDir * 0.8f + Vector3.down * 0.3f, MediaArtFront);
                Spot(lights, ex, 1);
            }
            foreach (var ex in exRoot.GetComponentsInChildren<Exhibit>()) { ex.ApplyRecommendedDistance(true); ex.EnsureKeepOut(); }
            ClearVisitorsAround(SculptureFloor, SculptureClearRadius);
            ClearVisitorsAround(NavMath.Flat(MediaArtCenter) + MediaArtFront * 0.5f, 1.0f);
            Selection.activeGameObject = exRoot.gameObject;
            MarkDirty();
            Debug.Log("[ARI Lab] 작품 7점 + 가벽·다이 배치 완료. 각 작품의 Exhibit 컴포넌트에서 로봇 거리·측면 간격·관람 거리를 조절할 수 있습니다 (Scene 뷰 파란 원 = 로봇 해설 위치).");
        }

        static Exhibit NewExhibit(Transform parent, int order, Exhibit.Kind kind, string ko, string en, string artist, string year, string desc, Vector3 center, Vector3 front, Vector2 size)
        {
            var go = new GameObject("Exhibit_" + order + "_" + kind);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(center, Quaternion.LookRotation(NavMath.Flat(front).normalized, Vector3.up));
            var ex = go.AddComponent<Exhibit>();
            ex.order = order; ex.kind = kind; ex.titleKo = ko; ex.titleEn = en; ex.artist = artist; ex.year = year; ex.description = desc; ex.artSize = size;
            ex.ApplyKindDefaults();
            return ex;
        }

        static void LinkPartitions(List<GameObject> line, Exhibit ex)
        {
            foreach (var p in line)
            {
                Vector3 d = NavMath.Flat(p.transform.position - ex.FloorCenter);
                if (d.magnitude < ex.artSize.x * 0.5f + 0.7f) p.GetComponent<DisplayFixture>().exhibit = ex;
                p.GetComponent<DisplayFixture>().Refresh();
            }
        }

        static Texture2D Tex(string path)
        {
            var t = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (t == null) Debug.LogWarning("[ARI Lab] 텍스처 없음: " + path);
            return t;
        }

        /// <summary>벽 그림: 캔버스 쿼드 + (선택) 검정 얇은 액자</summary>
        static void Painting(Exhibit ex, string texPath, bool frame, Vector2 uvScale, Vector2 uvOffset)
        {
            var t = ex.transform;
            Vector3 n = ex.FrontNormal;
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            q.name = "Canvas";
            Object.DestroyImmediate(q.GetComponent<Collider>());
            q.transform.SetParent(t, false);
            q.transform.position = t.position;
            q.transform.rotation = Quaternion.LookRotation(-n, Vector3.up);   // 쿼드 앞면(-Z)이 관람객 쪽
            q.transform.localScale = new Vector3(ex.artSize.x, ex.artSize.y, 1f);
            var m = ARIMaterials.Textured(Tex(texPath), Color.white, 0.1f);
            m.name = "ARI_Art_" + ex.order;
            if (m.HasProperty("_BaseMap")) { m.SetTextureScale("_BaseMap", uvScale); m.SetTextureOffset("_BaseMap", uvOffset); }
            if (m.HasProperty("_MainTex")) { m.SetTextureScale("_MainTex", uvScale); m.SetTextureOffset("_MainTex", uvOffset); }
            q.GetComponent<Renderer>().sharedMaterial = m;
            // 뒤판 (캔버스 두께)
            Box("Stretcher", t, t.position - n * 0.02f, new Vector3(ex.artSize.x, ex.artSize.y, 0.035f), M("canvasBack", new Color(0.9f, 0.88f, 0.84f)), 0, false, Quaternion.LookRotation(n, Vector3.up));
            if (!frame) return;
            var fm = M("frameBlack", C_Black, 0.4f, 0.3f);
            float fw = 0.05f, w = ex.artSize.x, h = ex.artSize.y;
            Vector3 r = Vector3.Cross(Vector3.up, n).normalized;
            Quaternion rot = Quaternion.LookRotation(n, Vector3.up);
            Box("Frame_T", t, t.position + Vector3.up * (h * 0.5f + fw * 0.5f) - n * 0.005f, new Vector3(w + 2 * fw, fw, 0.05f), fm, 0, false, rot);
            Box("Frame_B", t, t.position - Vector3.up * (h * 0.5f + fw * 0.5f) - n * 0.005f, new Vector3(w + 2 * fw, fw, 0.05f), fm, 0, false, rot);
            Box("Frame_L", t, t.position + r * (w * 0.5f + fw * 0.5f) - n * 0.005f, new Vector3(fw, h, 0.05f), fm, 0, false, rot);
            Box("Frame_R", t, t.position - r * (w * 0.5f + fw * 0.5f) - n * 0.005f, new Vector3(fw, h, 0.05f), fm, 0, false, rot);
        }

        static void MediaScreen(Exhibit ex, string texPath)
        {
            var t = ex.transform;
            Vector3 n = ex.FrontNormal;
            Quaternion rot = Quaternion.LookRotation(n, Vector3.up);
            Box("Display_Bezel", t, t.position - n * 0.03f, new Vector3(ex.artSize.x + 0.06f, ex.artSize.y + 0.06f, 0.06f), M("frameBlack", C_Black, 0.4f, 0.3f), 0, false, rot);
            var go = new GameObject("MediaArtScreen");
            go.transform.SetParent(t, false);
            go.transform.position = t.position + n * 0.002f;
            go.transform.rotation = Quaternion.LookRotation(-n, Vector3.up);
            go.AddComponent<MeshFilter>();
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = ARIMaterials.Unlit(Color.white, Tex(texPath));
            mr.sharedMaterial.name = "ARI_MediaArt";
            var ma = go.AddComponent<MediaArtScreen>();
            ma.size = ex.artSize;
            ma.columns = 24; ma.rows = 30;
            ma.Build();
        }

        static void ReliefModel(Transform parent, Vector3 basePos)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(TP + "Relief/TactileRelief_GreatWave.fbx");
            if (prefab == null) { Debug.LogWarning("[ARI Lab] 부조 모델 없음"); return; }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            go.name = "TactileRelief_GreatWave";
            go.transform.SetParent(parent, true);
            go.transform.position = basePos;
            // 부조판이 관람객 쪽으로 15° 기울도록 (뒤쪽이 올라감)
            go.transform.rotation = parent.rotation * Quaternion.Euler(-15f, 0f, 0f);
            FitHeightOrSize(go, -1f, 1.0f);
            go.transform.position += Vector3.up * 0.08f;
            var m = ARIMaterials.Textured(Tex(TP + "Relief/Hokusai_GreatWave_1831.jpg"), new Color(0.92f, 0.9f, 0.86f), 0.35f);
            m.name = "ARI_Relief";
            foreach (var r in go.GetComponentsInChildren<Renderer>()) r.sharedMaterial = m;
            SetLayerRecursive(go, ObsLayer);
        }

        static void SculptureModel(Transform parent, Vector3 basePos, float height, float yaw)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(TP + "Sculpture/Nefertiti.fbx");
            if (prefab == null) { Debug.LogWarning("[ARI Lab] 조각 모델 없음"); return; }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            go.name = "Nefertiti";
            go.transform.SetParent(parent, true);
            go.transform.position = basePos;
            // DCS 2026-11-30: FBX 가 Z-up 이라 yaw 만 주면 얼굴을 바닥으로 하고 누웠음 → X축 +90° 로 세움 (yaw 180 = 얼굴이 -z 관람객 쪽)
            go.transform.rotation = Quaternion.AngleAxis(90f, Vector3.right) * Quaternion.Euler(0f, yaw, 0f);
            FitHeightOrSize(go, height, -1f);
            // 바닥을 다이 윗면에 맞춤
            var b = RendererBounds(go);
            go.transform.position += new Vector3(basePos.x - b.center.x, basePos.y - b.min.y, basePos.z - b.center.z);
            var m = ARIMaterials.Textured(Tex(TP + "Sculpture/Nefertiti_BaseColor.jpg"), Color.white, 0.25f, Tex(TP + "Sculpture/Nefertiti_Normal.jpg"));
            m.name = "ARI_Nefertiti";
            foreach (var r in go.GetComponentsInChildren<Renderer>()) r.sharedMaterial = m;
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>()) if (mf.GetComponent<Collider>() == null) mf.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
            SetLayerRecursive(go, ObsLayer);
        }

        static Bounds RendererBounds(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.zero);
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        /// <summary>높이(height>0) 또는 가로 최대 폭(width>0)이 주어진 값이 되도록 균일 스케일</summary>
        static void FitHeightOrSize(GameObject go, float height, float width)
        {
            var b = RendererBounds(go);
            float s = 1f;
            if (height > 0f && b.size.y > 1e-4f) s = height / b.size.y;
            else if (width > 0f) { float w = Mathf.Max(b.size.x, b.size.z); if (w > 1e-4f) s = width / w; }
            go.transform.localScale *= s;
        }

        static void Plaque(Exhibit ex, Vector3 pos, Vector3 front)
        {
            Vector3 n = NavMath.Flat(front).normalized;
            var p = Box("Plaque", ex.transform, pos - n * 0.005f, new Vector3(0.32f, 0.16f, 0.01f), M("plaque", new Color(0.97f, 0.97f, 0.95f)), 0, false, Quaternion.LookRotation(n, Vector3.up));
            var tm = Label(ex.order + ". " + ex.titleEn + "\n" + ex.artist + ", " + ex.year, ex.transform, pos + n * 0.004f, Quaternion.LookRotation(-n, Vector3.up), 0.006f, new Color(0.1f, 0.1f, 0.1f));
            tm.fontSize = 48;
            p.isStatic = true;
        }

        /// <summary>레일 조명 + 스포트라이트 (작품 앞 1.8 m, 높이 3.9 m)</summary>
        static void Spot(Transform parent, Exhibit ex, int count)
        {
            Vector3 n = ex.FrontNormal;
            Vector3 r = ex.VisitorsRightDir;
            float railLen = Mathf.Max(2.4f, ex.artSize.x + 1.2f);
            Vector3 railC = ex.FloorCenter + n * 1.8f + Vector3.up * 3.9f;
            Box("Rail_" + ex.order, parent, railC, new Vector3(railLen, 0.04f, 0.06f), M("frameBlack", C_Black, 0.4f, 0.3f), 0, false, Quaternion.LookRotation(n, Vector3.up));   // 레일은 벽과 나란히
            for (int i = 0; i < count; i++)
            {
                float off = count == 1 ? 0f : (i - (count - 1) * 0.5f) * (ex.artSize.x * 0.5f);
                Vector3 p = railC + r * off - Vector3.up * 0.12f;
                var go = new GameObject("Spot_" + ex.order + "_" + i);
                go.transform.SetParent(parent, false);
                go.transform.position = p;
                go.transform.rotation = Quaternion.LookRotation(ex.ArtCenter + r * off * 0.6f - p, Vector3.up);
                var l = go.AddComponent<Light>();
                l.type = LightType.Spot;
                l.range = 7f;
                l.spotAngle = count > 1 ? 70f : 48f;
                l.intensity = 3.2f;
                l.color = new Color(1f, 0.95f, 0.86f);
                l.shadows = LightShadows.None;
                var head = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                head.name = "SpotHead";
                Object.DestroyImmediate(head.GetComponent<Collider>());
                head.transform.SetParent(go.transform, false);
                head.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                head.transform.localScale = new Vector3(0.09f, 0.08f, 0.09f);
                head.GetComponent<Renderer>().sharedMaterial = M("frameBlack", C_Black, 0.4f, 0.3f);
            }
        }

        // ================================================================== 3. 로봇
        [MenuItem("ARI Lab/3. 아리 로봇 2대 (Robot Station 도크 + 센서 + 시나리오)", false, 3)]
        public static void BuildRobots()
        {
            if (GameObject.Find("Dock1") == null) { EditorUtility.DisplayDialog("ARI Lab", "먼저 메뉴 1 (전시장 맵)을 실행하세요.", "OK"); return; }
            BuildRobotsInternal();
            EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
        }

        static void BuildRobotsInternal()
        {
            foreach (var old in SceneQuery.FindAll<RobotController>()) Undo.DestroyObjectImmediate(old.gameObject);
            RemoveIfExists("Scenario");
            var selGo = new GameObject("Scenario");
            Undo.RegisterCreatedObjectUndo(selGo, "Create Scenario");
            var sel = selGo.AddComponent<ScenarioSelector>();
            var docent = selGo.AddComponent<DocentTour>();
            var situation = selGo.AddComponent<SituationScenario>();
            sel.docent = docent; sel.situation = situation;
            var gather = GameObject.Find("GatherPoint");
            var exitP = GameObject.Find("ExitPoint");
            if (gather != null) docent.gatherPoint = gather.transform;
            if (exitP != null) docent.exitPoint = exitP.transform;

            for (int i = 0; i < 2; i++)
            {
                var model = ARIUrdfLoader.Load(ARIUrdfLoader.DefaultUrdfPath);
                if (model == null) { Debug.LogError("[ARI Lab] URDF 로드 실패"); return; }
                Undo.RegisterCreatedObjectUndo(model, "Load ARI");
                var dock = GameObject.Find("Dock" + (i + 1));
                var rc = BuildRig(model.transform, "ARI_" + (i + 1), i + 1, dock != null ? dock.transform : null);
                sel.robots.Add(rc);
            }
            var cam = Camera.main;
            if (cam != null)
            {
                var fc = cam.GetComponent<FollowCamera>();
                if (fc == null) fc = cam.gameObject.AddComponent<FollowCamera>();
                fc.target = sel.robots[0].transform;
                sel.followCamera = fc;
            }
            var hud = FindInScene<SimHUD>();
            if (hud == null) hud = new GameObject("SimHUD").AddComponent<SimHUD>();
            hud.scenario = sel;
            EditorUtility.SetDirty(hud); EditorUtility.SetDirty(sel);
            Selection.activeGameObject = selGo;
            MarkDirty();
            Debug.Log("[ARI Lab] 아리 2대 → Dock1, Dock2 (Robot Station). Play: 방향키 조종, 0 로봇 전환, 1 도슨트, 2 상황, Esc 수동");
        }

        static RobotController BuildRig(Transform model, string name, int id, Transform dock)
        {
            int obs = ObsLayer, vis = VisLayer;
            int sensorMask = (1 << obs) | (1 << vis);

            var rigGo = new GameObject(name);
            Undo.RegisterCreatedObjectUndo(rigGo, "Create " + name);
            var rig = rigGo.transform;
            model.SetParent(rig, false);
            model.localPosition = Vector3.zero; model.localRotation = Quaternion.identity;
            if (dock != null) rig.SetPositionAndRotation(dock.position, dock.rotation);

            var rb = rigGo.AddComponent<Rigidbody>();
            rb.isKinematic = true; rb.useGravity = false; rb.interpolation = RigidbodyInterpolation.Interpolate;
            var cap = rigGo.AddComponent<CapsuleCollider>();
            cap.isTrigger = true; cap.direction = 1; cap.radius = 0.3f; cap.height = 1.6f; cap.center = new Vector3(0f, 0.85f, -0.22f);

            var drive = rigGo.AddComponent<DiffDriveController>();
            drive.keyboardControl = id == 1;
            var monitor = rigGo.AddComponent<CollisionMonitor>(); monitor.countMask = sensorMask;
            rigGo.AddComponent<ARIArmSwing>();
            var gesture = rigGo.AddComponent<ARIArmGesture>();
            var led = rigGo.AddComponent<StatusLed>();
            var screen = rigGo.AddComponent<ScreenDisplay>();

            // ---- 센서 5종 (PPT 제원): 정면 카메라(머리 RGB) · RGB-D(D435i) · 후면 카메라(T265) · 2D LiDAR · (출력) LED·터치스크린
            Transform torsoCamLink = NavMath.FindDeep(rig, "torso_front_camera_link");
            Transform headCamLink = NavMath.FindDeep(rig, "head_front_camera_link");
            Transform backCamLink = NavMath.FindDeep(rig, "torso_back_camera_pose_frame");

            var depthGo = new GameObject("Sensor_RGBD_D435i");
            if (torsoCamLink != null) { depthGo.transform.SetParent(torsoCamLink, false); depthGo.transform.rotation = Quaternion.LookRotation(torsoCamLink.forward, Vector3.up); }
            else { depthGo.transform.SetParent(rig, false); depthGo.transform.localPosition = new Vector3(0f, 1.10f, -0.10f); depthGo.transform.localRotation = Quaternion.Euler(42.5f, 0f, 0f); }
            var depth = depthGo.AddComponent<DepthCameraSensor>();
            depth.reference = rig; depth.obstacleMask = sensorMask; depth.visitorMask = 1 << vis; depth.maxRange = 6f; depth.hfovDeg = 87f; depth.vfovDeg = 58f; depth.displayName = "RGB-D (D435i)";

            var headGo = new GameObject("Sensor_FrontCamera_RGB");
            if (headCamLink != null) { headGo.transform.SetParent(headCamLink, false); headGo.transform.rotation = Quaternion.LookRotation(headCamLink.forward, Vector3.up); }
            else { headGo.transform.SetParent(rig, false); headGo.transform.localPosition = new Vector3(0f, 1.59f, -0.12f); }
            var view = headGo.AddComponent<RobotCameraView>();
            var frontDet = headGo.AddComponent<VisitorDetector>();
            frontDet.mask = sensorMask; frontDet.hfovDeg = 62f; frontDet.maxDistance = 8f;

            var rearGo = new GameObject("Sensor_RearCamera_T265");
            if (backCamLink != null) { rearGo.transform.SetParent(backCamLink, false); rearGo.transform.rotation = Quaternion.LookRotation(backCamLink.forward, Vector3.up); }
            else { rearGo.transform.SetParent(rig, false); rearGo.transform.localPosition = new Vector3(0f, 1.16f, -0.33f); rearGo.transform.localRotation = Quaternion.Euler(0f, 180f, 0f); }
            var rearDet = rearGo.AddComponent<VisitorDetector>();
            rearDet.mask = sensorMask; rearDet.hfovDeg = 163f; rearDet.maxDistance = 8f;

            var lidarGo = new GameObject("Sensor_2D_LiDAR");
            lidarGo.transform.SetParent(rig, false);
            lidarGo.transform.localPosition = new Vector3(0f, 0f, -0.22f);
            var lidar = lidarGo.AddComponent<RangeSensor2D>();
            lidar.reference = rig; lidar.height = 0.30f; lidar.minAngleDeg = -180f; lidar.maxAngleDeg = 180f; lidar.rayCount = 360;
            lidar.maxRange = 5f; lidar.updateHz = 10f; lidar.noiseStdDev = 0.01f; lidar.obstacleMask = sensorMask; lidar.visitorMask = 1 << vis;
            lidar.visitorExtraClearance = 0f; lidar.displayName = "2D LiDAR (360°, 5 m)";

            var fusion = rigGo.AddComponent<ScanFusion>();
            fusion.reference = rig; fusion.sources.Add(depth); fusion.sources.Add(lidar); fusion.displayName = "RGB-D + LiDAR";

            // 이전 단계 내비게이터 (사용 안 함, 꺼 둠)
            var nav = rigGo.AddComponent<RouteNavigator>();
            nav.scanSource = fusion; nav.enabled = false;
            // 도슨트 이동 알고리즘: Tangent Bug · Waypoint · APF · 정렬 · 도킹
            var arinav = rigGo.AddComponent<ARINavigator>();
            arinav.scanSource = fusion;

            var rc = rigGo.AddComponent<RobotController>();
            rc.robotName = name; rc.robotId = id; rc.dock = dock;
            rc.drive = drive; rc.led = led; rc.screen = screen; rc.gesture = gesture; rc.monitor = monitor;
            rc.lidar = lidar; rc.frontDepth = depth; rc.fusion = fusion; rc.frontDetector = frontDet; rc.rearDetector = rearDet; rc.cameraView = view; rc.nav = nav;
            return rc;
        }

        // ================================================================== 4. 관람객
        [MenuItem("ARI Lab/4. 관람객 30명 (성인 21 · 어린이 9)", false, 4)]
        public static void BuildVisitors()
        {
            if (GameObject.Find("Zones") == null) { EditorUtility.DisplayDialog("ARI Lab", "먼저 메뉴 1 (전시장 맵)을 실행하세요.", "OK"); return; }
            BuildVisitorsInternal();
            EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
        }

        [MenuItem("ARI Lab/4-b. 관람객 10명 추가 (지금 있는 사람은 그대로)", false, 5)]
        public static void AddTenVisitors()
        {
            if (GameObject.Find("Zones") == null) { EditorUtility.DisplayDialog("ARI Lab", "먼저 메뉴 1 (전시장 맵)을 실행하세요.", "OK"); return; }
            EnsureThirdPartyImport();
            var group = GameObject.Find("Visitors");
            if (group == null) { group = new GameObject("Visitors"); Undo.RegisterCreatedObjectUndo(group, "Create Visitors"); }
            int start = group.transform.childCount;
            SpawnVisitors(group.transform, start, 10, 3, 3, 20261102 + start * 31);
            Selection.activeGameObject = group;
            MarkDirty();
            EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
            Debug.Log("[ARI Lab] 관람객 10명 추가 (성인 7, 어린이 3; Main 7 · Information 3) → 총 " + group.transform.childCount + "명");
        }

        static readonly Rect VisitorMainArea = new Rect(27.0f, 0.7f, 39.0f, 32.9f);   // x 27~66, z 0.7~33.6
        static readonly Rect VisitorInfoArea = new Rect(0.6f, 0.7f, 25.3f, 11.9f);    // x 0.6~25.9, z 0.7~12.6

        static void BuildVisitorsInternal()
        {
            EnsureThirdPartyImport();
            RemoveIfExists("Visitors");
            var group = new GameObject("Visitors");
            Undo.RegisterCreatedObjectUndo(group, "Create Visitors");
            // 1차 20명 (이전과 같은 배치) + 2차 10명
            SpawnVisitors(group.transform, 0, 20, 6, 5, 20261102);
            SpawnVisitors(group.transform, 20, 10, 3, 3, 20261103);
            Selection.activeGameObject = group;
            MarkDirty();
            Debug.Log("[ARI Lab] 관람객 30명 생성 (성인 21, 어린이 9; Main 22 · Information 8). P = 일시정지");
        }

        /// <summary>관람객 count 명 생성. 이름 번호는 startIndex+1 부터, 앞쪽 inInfo 명은 Information 영역에서 시작</summary>
        static void SpawnVisitors(Transform group, int startIndex, int count, int children, int inInfo, int seed)
        {
            int vis = VisLayer;
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(TP + "People/Visitor_Xbot.fbx");
            if (prefab == null) Debug.LogWarning("[ARI Lab] 사람 모델이 없어 원기둥으로 대체합니다: " + TP + "People/Visitor_Xbot.fbx");

            var mainArea = VisitorMainArea;
            var infoArea = VisitorInfoArea;
            var rng = new System.Random(seed);
            var adultTints = new[] { new Color(0.20f, 0.27f, 0.45f), new Color(0.25f, 0.25f, 0.27f), new Color(0.62f, 0.55f, 0.45f), new Color(0.38f, 0.42f, 0.28f),
                                     new Color(0.50f, 0.20f, 0.22f), new Color(0.35f, 0.45f, 0.55f), new Color(0.70f, 0.70f, 0.72f) };
            var childTints = new[] { new Color(0.98f, 0.80f, 0.20f), new Color(0.40f, 0.75f, 1.00f), new Color(1.00f, 0.55f, 0.70f), new Color(0.55f, 0.85f, 0.35f) };

            for (int k = 0; k < count; k++)
            {
                int i = startIndex + k;
                bool child = k % 3 == 2 && children-- > 0;
                bool info = k < inInfo;
                Rect area = info ? infoArea : mainArea;
                Vector3 pos = FreeSpot(area, rng);
                float height = child ? Lerp(rng, 1.05f, 1.35f) : Lerp(rng, 1.58f, 1.86f);
                Color tint = child ? childTints[i % childTints.Length] : adultTints[i % adultTints.Length];
                string name = "Visitor_" + (i + 1).ToString("00") + (child ? "_Child" : "_Adult");
                var v = MakeVisitor(name, group, prefab, pos, (float)rng.NextDouble() * 360f, height, tint, child, vis);
                Undo.RegisterCreatedObjectUndo(v, "Create Visitor");
                var w = v.GetComponent<RandomWalker>();
                w.areas = new List<Rect> { mainArea, infoArea };
                w.randomSeed = 1000 + i;
                if (child) { w.age = RandomWalker.AgeGroup.Child; w.minSpeed = 0.5f; w.maxSpeed = 1.0f; w.exhibitAttraction = 0.4f; w.bodyRadius = 0.2f; w.robotKeepDistance = 1.0f; }
                else { w.age = RandomWalker.AgeGroup.Adult; w.minSpeed = 0.6f; w.maxSpeed = 1.1f; w.exhibitAttraction = 0.6f; }
                w.walkCycleSpeed = 1.25f * height / 1.8f;
            }
        }

        static float Lerp(System.Random r, float a, float b) { return a + (float)r.NextDouble() * (b - a); }

        static Vector3 FreeSpot(Rect area, System.Random rng)
        {
            Physics.SyncTransforms();
            for (int k = 0; k < 200; k++)
            {
                var p = new Vector3(Lerp(rng, area.xMin, area.xMax), 0f, Lerp(rng, area.yMin, area.yMax));
                if (!Physics.CheckSphere(p + Vector3.up * 0.9f, 0.6f, ~0, QueryTriggerInteraction.Collide)) return p;
            }
            return new Vector3(area.center.x, 0f, area.center.y);
        }

        static GameObject MakeVisitor(string name, Transform parent, GameObject prefab, Vector3 pos, float yaw, float height, Color tint, bool child, int layer)
        {
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
            float radius = child ? 0.2f : 0.25f;
            var col = root.AddComponent<CapsuleCollider>();
            col.radius = radius; col.height = height; col.center = new Vector3(0f, height * 0.5f, 0f);
            var rb = root.AddComponent<Rigidbody>();
            rb.isKinematic = true; rb.useGravity = false;
            var walker = root.AddComponent<RandomWalker>();

            if (prefab != null)
            {
                var model = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                model.name = "Model";
                model.transform.SetParent(root.transform, false);
                model.transform.localPosition = Vector3.zero;
                model.transform.localRotation = Quaternion.identity;
                // 얼굴 방향 맞추기: 눈 본이 머리 본보다 앞 → 그 방향을 로봇 루트의 +Z 로
                Transform head = FindBone(model.transform, "Head");
                Transform eye = FindBone(model.transform, "LeftEye");
                if (head != null && eye != null)
                {
                    Vector3 f = NavMath.Flat(eye.position - head.position);
                    if (f.sqrMagnitude > 1e-6f) model.transform.localRotation = Quaternion.Euler(0f, Vector3.SignedAngle(f, root.transform.forward, Vector3.up), 0f) * model.transform.localRotation;
                }
                // 키 맞추기
                var b = RendererBounds(model);
                if (b.size.y > 1e-3f) model.transform.localScale *= height / b.size.y;
                b = RendererBounds(model);
                model.transform.position += Vector3.up * (pos.y - b.min.y);
                // 색: 몸(Surface) = 옷 색, 관절(Joints) = 짙은 회색
                var body = ARIMaterials.Lit(tint, 0.3f); body.name = "Visitor_Body";
                var joints = ARIMaterials.Lit(new Color(0.18f, 0.18f, 0.2f), 0.4f); joints.name = "Visitor_Joints";
                foreach (var r in model.GetComponentsInChildren<Renderer>())
                    r.sharedMaterial = r.name.ToLowerInvariant().Contains("joint") ? joints : body;
                if (child && head != null) { walker.headBone = head; walker.headScale = 1.22f; }
                var anim = model.GetComponent<Animation>();
                if (anim == null) anim = model.GetComponentInChildren<Animation>();
                if (anim == null) Debug.LogWarning("[ARI Lab] 사람 모델에 Legacy Animation 이 없습니다 (ThirdParty 임포트 설정 확인). 걷기 동작 없이 움직입니다.");
            }
            else
            {
                var cyl = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                cyl.name = "Model";
                Object.DestroyImmediate(cyl.GetComponent<Collider>());
                cyl.transform.SetParent(root.transform, false);
                cyl.transform.localScale = new Vector3(radius * 2f, height * 0.5f, radius * 2f);
                cyl.transform.localPosition = Vector3.up * height * 0.5f;
                cyl.GetComponent<Renderer>().sharedMaterial = ARIMaterials.Lit(tint);
            }
            SetLayerRecursive(root, layer);
            return root;
        }

        static Transform FindBone(Transform root, string contains)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                string n = t.name;
                int colon = n.LastIndexOf(':');
                if (colon >= 0) n = n.Substring(colon + 1);
                if (n == contains) return t;
            }
            return null;
        }

        // ================================================================== 6. 도슨트 경로 (waypoint)
        [MenuItem("ARI Lab/6. 도슨트 경로(waypoint) 만들기 · Scene 에 저장", false, 6)]
        public static void BakeDocentRoute()
        {
            var exhibits = SceneQuery.FindAll<Exhibit>();
            if (exhibits.Count == 0) { EditorUtility.DisplayDialog("ARI Lab", "먼저 메뉴 2 (작품)을 실행하세요.", "OK"); return; }
            exhibits.Sort((a, b) => a.TourRank.CompareTo(b.TourRank));
            EnsureAllLayers();
            foreach (var ex in exhibits) ex.EnsureKeepOut();
            var exitGo = GameObject.Find("ExitPoint");
            Vector3 exit = exitGo != null ? exitGo.transform.position : new Vector3(57f, 0f, 6.5f);
            var docent = SceneQuery.FindFirst<DocentTour>();
            float clear = docent != null ? docent.wallGap : 3.0f;
            Vector3 start = docent != null ? docent.gatherRobotPosition : ExhibitionLayout.GatherRobotPosition;
            foreach (var old in SceneQuery.FindAll<DocentRoute>()) Undo.DestroyObjectImmediate(old.gameObject);
            var tmp = GridPlanner.Create("tmp_NavGrid", 0.4f, ExhibitionLayout.RobotForbidden);
            var legs = DocentRoute.Compute(tmp, start, exhibits, exit, clear);
            Object.DestroyImmediate(tmp.gameObject);
            var route = DocentRoute.CreateObject("DocentRoute", legs, DocentRoute.LegNames(exhibits));
            Undo.RegisterCreatedObjectUndo(route.gameObject, "Create DocentRoute");
            Selection.activeGameObject = route.gameObject;
            MarkDirty();
            EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
            int n = 0; foreach (var l in legs) n += l.Count;
            Debug.Log("[ARI Lab] 도슨트 경로 " + legs.Count + " 구간, 경로점 " + n + "개 저장 (Information 금지, 벽 거리 " + clear.ToString("F1") + " m 선호). WP_xx 를 옮기면 Play 때 그대로 따라갑니다.");
        }

        // ================================================================== 7. 작품별 거리
        [MenuItem("ARI Lab/7. 작품별 거리 권장값 적용 · 저장", false, 7)]
        public static void ApplyExhibitDistances()
        {
            var exhibits = SceneQuery.FindAll<Exhibit>();
            if (exhibits.Count == 0) { EditorUtility.DisplayDialog("ARI Lab", "먼저 메뉴 2 (작품)을 실행하세요.", "OK"); return; }
            exhibits.Sort((a, b) => a.TourRank.CompareTo(b.TourRank));
            var sb = new System.Text.StringBuilder();
            foreach (var ex in exhibits)
            {
                Undo.RecordObject(ex, "Exhibit distance");
                if (ex.ApplyRecommendedDistance(true))
                {
                    ex.EnsureKeepOut();
                    EditorUtility.SetDirty(ex);
                    sb.AppendLine(ex.order + ". " + ex.titleKo + " — 로봇 " + ex.robotDistance.ToString("F2") + " m, 측면 " + ex.robotSideGap.ToString("F2") + " m, 관람 " + ex.visitorDistance.ToString("F1") + " m  (" + ex.distanceNote + ")");
                }
            }
            MarkDirty();
            bool hadRoute = SceneQuery.FindAll<DocentRoute>().Count > 0;
            if (hadRoute) BakeDocentRoute();   // 해설 위치가 바뀌었으므로 저장된 경로도 다시 만듦
            else EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
            Debug.Log("[ARI Lab] 작품별 거리 저장 (이제 Exhibit Inspector 에서 고친 값이 Play 때 그대로 쓰임)\n" + sb);
        }

        // ================================================================== 5. 외부 에셋 장애물화
        [MenuItem("ARI Lab/5. 선택한 오브젝트를 장애물로 만들기 (외부 에셋용)", false, 50)]
        public static void MakeSelectedObstacle()
        {
            int obs = ObsLayer;
            foreach (var go in Selection.gameObjects)
            {
                Undo.RegisterFullObjectHierarchyUndo(go, "Make Obstacle");
                SetLayerRecursive(go, obs);
                foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
                    if (mf.GetComponent<Collider>() == null) mf.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
                foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.isStatic = true;
            }
            MarkDirty();
            Debug.Log("[ARI Lab] " + Selection.gameObjects.Length + "개 오브젝트를 Obstacle 레이어 + MeshCollider 로 설정");
        }
    }
}
