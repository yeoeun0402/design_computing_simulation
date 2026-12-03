// DCS - 창고 정리 로봇 · 설치 로봇 전시 배치 (2026-12-01)
//   ARI 전시장(DCS)에 다른 두 팀 로봇을 "쉬고 있는 모습"으로 둔다. 움직이지 않는 전시용이고 팀 코드는 넣지 않는다.
//   · 설치 로봇 (가벽 팀, Ridgeback + UR15 + SCHUNK LEG 760) 4대: Robot Station 동쪽 벽(x 26.5)의 WiBotic 무선 충전 독에
//     뒤로 붙어 충전 중. 팔은 주행 때 접는 자세(Stow: 어깨 −2.0, 팔꿈치 2.4 rad). 독 = 벽 송신 안테나 TC-200 · TR-302 · ArUco 마커(id 3·4·6·7)
//     (가벽 팀 ChargingDock.cs 치수 그대로), 충전 표시등은 파랗게 숨쉬기(ChargingGlow)
//   · 창고 정리 로봇 (창고 갠트리 팀 크레인) 1대: Storage 천장에 매달린 갠트리 크레인. 레일은 방 긴 쪽(x)으로,
//     브리지 · 트롤리는 서쪽 끝에 세워 두고 집게는 올린 상태(바닥에서 3.3 m)
//   · Robot Station 정비대(북쪽 벽)는 서쪽으로 0.5 m, 부품 캐비닛(동쪽 벽)은 북쪽으로 0.55 m 옮겨 충전 독 자리를 만든다
//     (메뉴 1-b 를 다시 해도 같은 자리: ARILabMenu.Design.cs 도 같이 고침)
//   · 로봇마다 보이지 않는 장애물 상자(Obstacle 레이어) → 아리 LiDAR · 경로 계획이 피해 간다. 크레인은 3 m 위라 장애물 아님
//   모델 출처: ~/DESIGN_COMPUTING_SIMULATION (가벽 팀 RidgebackUR15Sim_2026-11-17, 창고 팀 PavilionDCS_unity_2026-11-16)
//     Assets/MobileManip/ (프리팹 · 메시 · 재질 · 마커, GUID 그대로) · Assets/Pavilion/Models/GantryFusion/ (OBJ)
//     설치 로봇은 스크립트 · 카메라 · 콜라이더를 뺀 전시용 프리팹 Assets/TeamRobots/RidgebackUR15_LEG760_Display.prefab
//   실행: 처음 한 번은 ARI_Exhibition 씬이 열려 있으면 자동으로 배치 · 저장. 다시 하려면 메뉴 DCS ▸ 로봇 스테이션 ▸ 창고 · 설치 로봇 배치
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace DCS.EditorTools
{
    [InitializeOnLoad]
    public static class DcsStationRobots
    {
        const string RootName = "TeamRobots (창고 · 설치 로봇 전시)";
        const string ScenePath = "Assets/Scenes/ARI_Exhibition.unity";
        const string RobotPrefab = "Assets/TeamRobots/RidgebackUR15_LEG760_Display.prefab";
        const string Gen = "Assets/MobileManip/Generated/";
        const string GantryDir = "Assets/Pavilion/Models/GantryFusion/";
        static string PrefKey { get { return "DCS.StationRobots.v1." + Application.dataPath; } }

        // ---- 설치 로봇 충전 독 (Robot Station 동쪽 벽 안쪽 면 x = 26.5 − 0.15)
        const float WallX = 26.35f;
        static readonly float[] DockZ = { 13.95f, 15.15f, 17.95f, 19.15f };
        static readonly int[] MarkerId = { 3, 4, 6, 7 };
        // 가벽 팀 ChargingDock.cs 치수 (m)
        const float TxDiameter = 0.215f, TxThickness = 0.022f, AntennaHeight = 0.15f, DockGap = 0.020f;
        const float TrWidth = 0.320f, TrHeight = 0.147f, TrDepth = 0.095f, TrCentreHeight = 0.65f;
        const float MarkerSheet = 0.20f, MarkerHeight = 0.35f, MarkerProud = 0.0008f;
        /// <summary>로봇 원점 → 뒤쪽 수신 안테나(RC-100) 뒷면 거리 (프리팹: 안테나 중심 z −0.491, 두께 0.022)</summary>
        const float OriginToRear = 0.502f;

        // ---- 창고 크레인 (Storage 안쪽 x 0.225~26.35, z 20.75~33.875, 천장 5.5)
        static readonly Vector3 GantryRoot = new Vector3(13.29f, 0f, 27.43f);
        const float GantryYaw = 90f;      // 크레인 Z(주행) → 전시장 +x
        const float ParkTravel = -9.5f;   // 브리지 · 트롤리를 서쪽 끝에 세워 둠 (크레인 좌표 Z)
        const float ParkTraverse = 0f;

        static DcsStationRobots()
        {
            EditorApplication.delayCall += AutoRunOnce;
        }

        static void AutoRunOnce()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            if (EditorPrefs.GetBool(PrefKey, false)) return;
            var scene = SceneManager.GetActiveScene();
            if (scene.path != ScenePath) return;
            if (GameObject.Find(RootName) != null) { EditorPrefs.SetBool(PrefKey, true); return; }
            if (AssetDatabase.LoadAssetAtPath<GameObject>(RobotPrefab) == null) return;   // 아직 임포트 중
            EditorPrefs.SetBool(PrefKey, true);
            Debug.Log("[DCS 로봇 스테이션] 처음 한 번 자동 배치합니다 (다시 하려면 메뉴 DCS ▸ 로봇 스테이션)");
            Place(true);
        }

        [MenuItem("DCS/로봇 스테이션/창고 · 설치 로봇 배치")]
        public static void PlaceMenu()
        {
            if (EditorApplication.isPlaying) { EditorUtility.DisplayDialog("로봇 스테이션", "Play 를 멈춘 뒤 실행하세요.", "확인"); return; }
            if (SceneManager.GetActiveScene().path != ScenePath)
            { EditorUtility.DisplayDialog("로봇 스테이션", "ARI_Exhibition 씬을 연 뒤 실행하세요.", "확인"); return; }
            Place(true);
        }

        static void Place(bool save)
        {
            var robotAsset = AssetDatabase.LoadAssetAtPath<GameObject>(RobotPrefab);
            if (robotAsset == null) { Debug.LogError("[DCS 로봇 스테이션] 설치 로봇 프리팹이 없습니다: " + RobotPrefab); return; }
            Undo.IncrementCurrentGroup();
            int undo = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("창고 · 설치 로봇 배치");

            var old = GameObject.Find(RootName);
            if (old != null) Undo.DestroyObjectImmediate(old);
            MakeRoomInStation();

            var root = new GameObject(RootName);
            Undo.RegisterCreatedObjectUndo(root, "TeamRobots");
            int obstacle = LayerMask.NameToLayer("Obstacle");

            // ---------------- 설치 로봇 4대 + 충전 독
            var install = new GameObject("InstallRobots_Charging (가벽 팀 Ridgeback + UR15)").transform;
            install.SetParent(root.transform, false);
            var antennaMat = AssetDatabase.LoadAssetAtPath<Material>(Gen + "WiBotic_Antenna_BlackNylon.mat");
            var trMat = AssetDatabase.LoadAssetAtPath<Material>(Gen + "WiBotic_TR302_Metal.mat");
            var bayMat = Unlit(new Color(0.95f, 0.75f, 0.1f));
            var glowMat = Unlit(new Color(0.25f, 0.6f, 1.6f));
            for (int i = 0; i < DockZ.Length; i++)
            {
                var dock = BuildDock(install, "ChargingDock_" + (i + 1), WallX, DockZ[i], MarkerId[i], antennaMat, trMat, bayMat, glowMat, i);
                var robot = (GameObject)PrefabUtility.InstantiatePrefab(robotAsset, install);
                robot.name = "InstallRobot_" + (i + 1) + " (충전 중)";
                // 뒤(수신 안테나)를 벽 쪽으로, 앞은 방 안쪽(−x)
                float x = WallX - TxThickness - DockGap - OriginToRear;
                robot.transform.SetPositionAndRotation(new Vector3(x, 0f, DockZ[i]), Quaternion.Euler(0f, -90f, 0f));
                AddObstacle(robot, obstacle);
                dock.transform.SetAsLastSibling();
            }

            // ---------------- 창고 크레인
            BuildGantry(root.transform);

            Undo.CollapseUndoOperations(undo);
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            if (save) EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
            Selection.activeGameObject = root;
            Debug.Log("[DCS 로봇 스테이션] 설치 로봇 4대(동쪽 벽 충전 독) · 창고 크레인 1대(Storage 천장) 배치" + (save ? " · 씬 저장" : ""));
        }

        // ------------------------------------------------------------ Robot Station 가구 자리 옮기기
        static void MakeRoomInStation()
        {
            var st = GameObject.Find("RobotStation");
            if (st == null) return;
            var design = st.transform.Find("StationDesign");
            if (design == null) return;
            // 정비대 묶음: 중심 x 23.5 → 23.0 (공구 21.9 + 0.52 t → 21.4 + 0.52 t)
            foreach (var n in new[] { "MaintenanceBench", "BenchTop", "Pegboard" }) SetX(design.Find(n), 23.0f);
            for (int t = 0; t < 8; t++) SetX(design.Find("Tool_" + t), 21.4f + t * 0.52f);
            // 부품 캐비닛: z 16.0 → 16.55 (충전 독 두 쌍 사이)
            foreach (var n in new[] { "PartsCabinet", "PartsCabinet_Seam" }) SetZ(design.Find(n), 16.55f);
        }

        static void SetX(Transform t, float x)
        {
            if (t == null) return;
            Undo.RecordObject(t, "Station");
            var p = t.position; p.x = x; t.position = p;
        }

        static void SetZ(Transform t, float z)
        {
            if (t == null) return;
            Undo.RecordObject(t, "Station");
            var p = t.position; p.z = z; t.position = p;
        }

        // ------------------------------------------------------------ 충전 독 (가벽 팀 ChargingDock.Build 와 같은 모양 + 바닥 자리 · 충전 표시등)
        static GameObject BuildDock(Transform parent, string name, float wallX, float z, int markerId, Material antenna, Material tr,
                                    Material bay, Material glow, int index)
        {
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(new Vector3(wallX, 0f, z), Quaternion.Euler(0f, -90f, 0f));   // 앞 = −x (방 안쪽)

            var tx = Prim(PrimitiveType.Cylinder, "TC-200_transmitter_antenna", root.transform);
            tx.transform.localPosition = new Vector3(0f, AntennaHeight, TxThickness * 0.5f);
            tx.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            tx.transform.localScale = new Vector3(TxDiameter, TxThickness * 0.5f, TxDiameter);
            if (antenna != null) tx.GetComponent<Renderer>().sharedMaterial = antenna;

            var box = Prim(PrimitiveType.Cube, "TR-302_transmitter", root.transform);
            box.transform.localPosition = new Vector3(0f, TrCentreHeight, TrDepth * 0.5f);
            box.transform.localScale = new Vector3(TrWidth, TrHeight, TrDepth);
            if (tr != null) box.GetComponent<Renderer>().sharedMaterial = tr;

            var markerMat = AssetDatabase.LoadAssetAtPath<Material>(Gen + "ArUco_dock_id" + markerId + ".mat");
            if (markerMat != null)
            {
                var q = Prim(PrimitiveType.Quad, "aruco_id" + markerId, root.transform);
                q.transform.localPosition = new Vector3(0f, MarkerHeight, MarkerProud);
                q.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                q.transform.localScale = new Vector3(MarkerSheet, MarkerSheet, 1f);
                var r = q.GetComponent<Renderer>();
                r.sharedMaterial = markerMat;
                r.shadowCastingMode = ShadowCastingMode.Off;
            }

            // 충전 표시등 (TR-302 앞면 아래쪽 띠, 파랗게 숨쉬기)
            var led = Prim(PrimitiveType.Cube, "ChargingLed", root.transform);
            led.transform.localPosition = new Vector3(0f, TrCentreHeight - TrHeight * 0.32f, TrDepth + 0.002f);
            led.transform.localScale = new Vector3(TrWidth * 0.7f, 0.012f, 0.004f);
            var lr = led.GetComponent<Renderer>();
            lr.sharedMaterial = glow;
            lr.shadowCastingMode = ShadowCastingMode.Off;
            var g = led.AddComponent<ARILab.ChargingGlow>();
            g.phase = index * 0.27f;

            // 바닥 자리 (노란 테두리 폭 1.0 m, 벽에서 1.5 m 까지)
            const float w = 1.0f, d = 1.5f, t = 0.05f;
            Line(root.transform, "Bay_Front", new Vector3(0f, 0.006f, d), new Vector3(w, 0.004f, t), bay);
            Line(root.transform, "Bay_L", new Vector3(-w * 0.5f, 0.006f, d * 0.5f), new Vector3(t, 0.004f, d), bay);
            Line(root.transform, "Bay_R", new Vector3(w * 0.5f, 0.006f, d * 0.5f), new Vector3(t, 0.004f, d), bay);

            // 이름표 (바닥, 자리 앞)
            var lab = new GameObject("Label_CHARGING_" + (index + 1));
            lab.transform.SetParent(root.transform, false);
            lab.transform.localPosition = new Vector3(0f, 0.008f, d + 0.25f);
            lab.transform.localRotation = Quaternion.Euler(90f, 180f, 0f);
            var tm = lab.AddComponent<TextMesh>();
            tm.text = "INSTALL ROBOT " + (index + 1) + "  ·  CHARGING";
            tm.characterSize = 0.03f; tm.fontSize = 48; tm.anchor = TextAnchor.MiddleCenter; tm.alignment = TextAlignment.Center;
            tm.color = new Color(0.35f, 0.62f, 1f);
            lab.AddComponent<ARILab.KoreanLabel>();
            return root;
        }

        static GameObject Prim(PrimitiveType type, string name, Transform parent)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            return go;
        }

        static void Line(Transform parent, string name, Vector3 pos, Vector3 size, Material m)
        {
            var go = Prim(PrimitiveType.Cube, name, parent);
            go.transform.localPosition = pos;
            go.transform.localScale = size;
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = ShadowCastingMode.Off;
        }

        static Material Unlit(Color c)
        {
            var sh = Shader.Find("Universal Render Pipeline/Unlit");
            if (sh == null) sh = Shader.Find("Unlit/Color");
            var m = new Material(sh);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            return m;
        }

        /// <summary>로봇 전체를 덮는 보이지 않는 상자 (Obstacle 레이어) → 아리 LiDAR · 경로 계획 · 관람객이 피함</summary>
        static void AddObstacle(GameObject robot, int layer)
        {
            var rs = robot.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return;
            Bounds b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            var go = new GameObject("ObstacleBox");
            go.transform.SetParent(robot.transform, false);
            go.layer = layer >= 0 ? layer : 0;
            var bc = go.AddComponent<BoxCollider>();
            // 로봇은 y 축으로만 돌아가 있으므로 월드 경계 → 로컬 상자
            Vector3 c = robot.transform.InverseTransformPoint(b.center);
            Vector3 e = robot.transform.InverseTransformVector(b.size);
            bc.center = c;
            bc.size = new Vector3(Mathf.Abs(e.x), Mathf.Abs(e.y), Mathf.Abs(e.z));
        }

        // ------------------------------------------------------------ 창고 크레인 (OBJ 그룹을 내보낸 자세 그대로 + 주차 위치로 이동)
        static void BuildGantry(Transform parent)
        {
            var g = new GameObject("StorageGantry_Parked (창고 팀 크레인)").transform;
            g.SetParent(parent, false);
            g.SetPositionAndRotation(GantryRoot, Quaternion.Euler(0f, GantryYaw, 0f));
            float dz = ParkTravel, dx = ParkTraverse;
            Model(g, "gantry_static", Vector3.zero);
            Model(g, "gantry_bridge", new Vector3(0f, 0f, dz));
            Model(g, "gantry_bridge_spin", new Vector3(0f, 0f, dz));
            Model(g, "gantry_trolley", new Vector3(dx, 0f, dz));
            Model(g, "gantry_trolley_spin", new Vector3(dx, 0f, dz));
            Model(g, "gantry_eoat", new Vector3(dx, 0f, dz));

            // 체인 4가닥 (트롤리 체인 상자 입구 y 4.14 → 집게 위 고리 3.3 + 0.17) · 리프트 케이블 (3.5 → 4.03)
            var chainMat = AssetDatabase.LoadAssetAtPath<Material>(Gen + "Real_262626FF.mat");
            float[] sx = { -0.196f, -0.196f, 0.196f, 0.196f }, sz = { -0.279f, 0.279f, -0.279f, 0.279f };
            for (int i = 0; i < 4; i++) Rod(g, "Chain_" + i, new Vector3(dx + sx[i], 0f, dz + sz[i]), 3.47f, 4.14f, 0.014f, chainMat);
            Rod(g, "LiftCable", new Vector3(dx, 0f, dz), 3.5f, 4.03f, 0.012f, chainMat);
        }

        static void Model(Transform parent, string file, Vector3 localPos)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(GantryDir + file + ".obj");
            if (asset == null) { Debug.LogWarning("[DCS 로봇 스테이션] 크레인 모델 없음: " + file); return; }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(asset, parent);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;
            foreach (var c in go.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
        }

        static void Rod(Transform parent, string name, Vector3 baseLocal, float y0, float y1, float dia, Material m)
        {
            var go = Prim(PrimitiveType.Cylinder, name, parent);
            go.transform.localPosition = new Vector3(baseLocal.x, (y0 + y1) * 0.5f, baseLocal.z);
            go.transform.localScale = new Vector3(dia, (y1 - y0) * 0.5f, dia);
            if (m != null) go.GetComponent<Renderer>().sharedMaterial = m;
        }
    }
}
