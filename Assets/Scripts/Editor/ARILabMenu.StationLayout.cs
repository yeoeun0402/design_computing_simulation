using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace ARILab.EditorTools
{
    public static partial class ARILabMenu
    {
        const string StationScene = "Assets/Scenes/ARI_Exhibition.unity";
        const string StationAssetFolder = "Assets/ARI_Design/RobotStation/";
        const string StationFurniture = "DesignTeam_Furniture";

        // Design team's plan, scaled to the existing 26.5 × 7.5 m station. North is +Z.
        static readonly float[] StationAriX = { 2.55f, 4.6f, 6.6f };
        static readonly float[] StationInstallX = { 19.3f, 24.4f };
        static readonly float[] StationBenchX = { 5.7f, 8.55f };
        static readonly float[] StationCabinetX = { 11.1f, 12.85f, 14.55f };

        [MenuItem("ARI Lab/Robot Station/Apply design team layout")]
        public static void ApplyDesignTeamStation()
        {
            string report = SaveStationLayout(null);
            Debug.Log(report);
        }

        static string SaveStationLayout(string previewPath)
        {
            var scene = SceneManager.GetActiveScene();
            if (EditorApplication.isPlayingOrWillChangePlaymode || scene.path != StationScene ||
                SceneManager.sceneCount != 1 || scene.isDirty)
                throw new InvalidOperationException("Open and save only ARI_Exhibition in Edit mode before applying the station layout.");

            var station = SceneQuery.FindAll<Transform>().Single(item => item.name == "RobotStation");
            var design = RequireChild(station, "StationDesign");
            var install = SceneQuery.FindAll<Transform>().Single(item => item.name.StartsWith("InstallRobots_Charging", StringComparison.Ordinal));
            var docks = new[] { RequireChild(station, "Dock1"), RequireChild(station, "Dock2") };
            var aris = docks.Select(dock => SceneQuery.FindAll<RobotController>().Single(robot => robot.dock == dock)).ToArray();
            var installDocks = Enumerable.Range(1, 4).Select(i => RequireChild(install, "ChargingDock_" + i)).ToArray();
            var installRobots = Enumerable.Range(1, 4).Select(i => install.Cast<Transform>()
                .Single(child => child.name.StartsWith("InstallRobot_" + i + " (", StringComparison.Ordinal))).ToArray();
            if (aris[0].robotId != 1 || aris[1].robotId != 2)
                throw new InvalidOperationException("The two ARI robots are not paired with Dock1 and Dock2.");

            var mesh = AssetDatabase.LoadAllAssetsAtPath(StationAssetFolder + "ARI_Charger.obj").OfType<Mesh>().Single();
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(StationAssetFolder + "ARI_Charger_BaseColor.jpg");
            var benchMesh = AssetDatabase.LoadAllAssetsAtPath(StationAssetFolder + "Station_Workbench.obj").OfType<Mesh>().Single();
            var benchTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(StationAssetFolder + "Station_Workbench_BaseColor.jpg");
            if (mesh.vertexCount == 0 || texture == null || benchMesh.vertexCount == 0 || benchTexture == null)
                throw new InvalidOperationException("The ARI charger and workbench models and textures must import before applying the layout.");
            var material = StationAssetMaterial("ARI_Charger", texture);
            var benchMaterial = StationAssetMaterial("Station_Workbench", benchTexture);

            Undo.IncrementCurrentGroup();
            int undo = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Design team robot station layout");
            try
            {
                RemoveStationParts(design, "MaintenanceBench", "BenchTop", "Pegboard", "PartsCabinet", "PartsCabinet_Seam", StationFurniture);
                foreach (var child in design.Cast<Transform>().Where(child => child.name.StartsWith("Tool_", StringComparison.Ordinal) ||
                    child.name.StartsWith("Locker_", StringComparison.Ordinal) || child.name.StartsWith("DockBay_", StringComparison.Ordinal)).ToArray())
                    Undo.DestroyObjectImmediate(child.gameObject);

                var furniture = NewStationPart(StationFurniture, design);
                for (int i = 0; i < StationBenchX.Length; i++)
                    BuildStationWorkbench(furniture, i + 1, StationBenchX[i], benchMesh, benchMaterial);
                for (int i = 0; i < StationCabinetX.Length; i++)
                    BuildStationCabinet(furniture, i + 1, StationCabinetX[i]);

                Quaternion south = Quaternion.Euler(0f, 180f, 0f);
                for (int i = 0; i < StationAriX.Length; i++)
                {
                    var dock = i < docks.Length ? docks[i] : station.Find("Dock3") ?? NewStationPart("Dock3", station);
                    MoveStationTransform(dock, new Vector3(StationAriX[i], 0f, 18.95f), south);
                    RemoveStationParts(dock, "DockBody", "DockCap", "DockScreen", "DockLed", "Contact_0", "Contact_1", "DesignTeam_Charger");
                    foreach (var text in dock.GetComponentsInChildren<TextMesh>())
                        if (text.text == (i + 1).ToString()) Undo.DestroyObjectImmediate(text.gameObject);
                    if (i >= docks.Length && dock.Find("DockPad") == null)
                    {
                        var pad = Cyl("DockPad", dock, dock.position + Vector3.up * 0.004f, 1.18f, 0.008f,
                            M("D_DockPad", new Color(0.20f, 0.21f, 0.23f), 0.55f, 0.2f), 0, false);
                        Undo.RegisterCreatedObjectUndo(pad, "Third ARI charging bay");
                    }
                    BuildStationAriCharger(dock, mesh, material);
                    if (i < aris.Length)
                        MoveStationTransform(aris[i].transform, dock.position, dock.rotation);
                }

                // Both rows retain their existing antennas, charging poses, obstacle boxes and markers.
                for (int i = 0; i < installDocks.Length; i++)
                {
                    var dock = installDocks[i];
                    var robot = installRobots[i];
                    Vector3 offset = dock.InverseTransformPoint(robot.position);
                    Quaternion relativeRotation = Quaternion.Inverse(dock.rotation) * robot.rotation;
                    bool north = i >= 2;
                    MoveStationTransform(dock, new Vector3(StationInstallX[i % 2], 0f, north ? 20.45f : 13.25f),
                        north ? south : Quaternion.identity);
                    MoveStationTransform(robot, dock.TransformPoint(offset), dock.rotation * relativeRotation);
                }

                var sign = design.GetComponentsInChildren<TextMesh>().FirstOrDefault(text => text.text.StartsWith("AUTHORIZED ROBOTS ONLY", StringComparison.Ordinal));
                if (sign != null)
                {
                    Undo.RecordObject(sign, "Station sign");
                    sign.text = "AUTHORIZED ROBOTS ONLY  ·  ARI DOCK 1 · 2 · 3";
                }

                string report = ValidateStationLayout(station, aris);
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene, previewPath ?? scene.path, previewPath != null))
                    throw new InvalidOperationException("Unity could not save the station layout.");
                if (previewPath == null)
                    Undo.CollapseUndoOperations(undo);
                else
                    EditorSceneManager.OpenScene(StationScene, OpenSceneMode.Single);
                return report;
            }
            catch
            {
                Undo.RevertAllDownToGroup(undo);
                throw;
            }
        }

        static Material StationAssetMaterial(string name, Texture2D texture)
        {
            string path = StationAssetFolder + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) throw new InvalidOperationException("The station uses URP/Lit.");
            material = new Material(shader);
            material.SetTexture("_BaseMap", texture);
            material.SetFloat("_Smoothness", 0.28f);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        static void BuildStationAriCharger(Transform dock, Mesh mesh, Material material)
        {
            var model = NewStationPart("DesignTeam_Charger", dock);
            SetStationModel(model, mesh, material, 0.318f, new Vector3(0f, 0f, -0.81f));
        }

        static void BuildStationCabinet(Transform parent, int index, float x)
        {
            var cabinet = NewStationPart("PartsCabinet_" + index, parent);
            cabinet.position = new Vector3(x, 0f, 13.72f);
            var white = M("Station_Cabinet_White", new Color(0.82f, 0.84f, 0.85f), 0.34f, 0.25f);
            var bins = M("Station_Cabinet_Drawers", new Color(0.40f, 0.47f, 0.52f), 0.42f, 0.22f);
            var dark = MatSteelDark();
            Box("CabinetBody", cabinet, cabinet.position + new Vector3(0f, 0.97f, 0f), new Vector3(1.58f, 1.82f, 0.64f), white, ObsLayer);
            StationDetail(cabinet, "DrawerFronts", 0f, 1.20f, 0.328f, 1.45f, 1.27f, 0.025f, bins);
            for (int row = 0; row <= 12; row++)
                StationDetail(cabinet, "DrawerRow_" + row, 0f, 0.57f + 0.105f * row, 0.346f, 1.45f, 0.018f, 0.012f, white);
            for (int column = -2; column <= 2; column++)
                StationDetail(cabinet, "DrawerDivider_" + column, column * 0.244f, 1.20f, 0.346f, 0.018f, 1.29f, 0.012f, white);
            for (int side = -1; side <= 1; side += 2)
            {
                StationDetail(cabinet, "LowerDrawer_" + side, 0.38f * side, 0.32f, 0.332f, 0.73f, 0.40f, 0.035f, white);
                StationDetail(cabinet, "Handle_" + side, 0.38f * side, 0.36f, 0.357f, 0.19f, 0.055f, 0.018f, dark);
                for (int end = -1; end <= 1; end += 2)
                    StationDetail(cabinet, $"Caster_{side}_{end}", 0.63f * side, 0.045f, 0.23f * end, 0.10f, 0.09f, 0.10f, dark);
            }
        }

        static void BuildStationWorkbench(Transform parent, int index, float x, Mesh mesh, Material material)
        {
            var table = NewStationPart("Workbench_" + index, parent);
            table.position = new Vector3(x, 0f, 14.45f);
            var model = NewStationPart("DesignTeam_Workbench", table);
            // The tall pegboard is the back of the supplied bench. Keep it toward the south wall.
            var rearVertices = mesh.vertices.Where(vertex => vertex.y > mesh.bounds.min.y + mesh.bounds.size.y * 0.65f &&
                vertex.y < mesh.bounds.max.y - mesh.bounds.size.y * 0.08f).ToArray();
            if (rearVertices.Length > 0 && rearVertices.Average(vertex => vertex.z) > mesh.bounds.center.z)
                model.localRotation = Quaternion.Euler(0f, 180f, 0f);
            SetStationModel(model, mesh, material, 2.36f, Vector3.zero);
            var footprint = NewStationPart("Footprint", table).gameObject;
            footprint.layer = ObsLayer;
            var collider = footprint.AddComponent<BoxCollider>();
            collider.center = new Vector3(0f, 0.8f, 0f);
            collider.size = new Vector3(2.36f, 1.6f, mesh.bounds.size.z * model.localScale.x);
        }

        static void SetStationModel(Transform model, Mesh mesh, Material material, float width, Vector3 floorCenter)
        {
            float scale = width / mesh.bounds.size.x;
            Vector3 center = new Vector3(mesh.bounds.center.x, mesh.bounds.min.y, mesh.bounds.center.z);
            model.localScale = Vector3.one * scale;
            model.localPosition = floorCenter - model.localRotation * (center * scale);
            model.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = model.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        static void StationDetail(Transform parent, string name, float x, float y, float z, float width, float height, float depth, Material material)
        {
            Deco(name, parent, parent.position + new Vector3(x, y, z), new Vector3(width, height, depth), material);
        }

        static Transform NewStationPart(string name, Transform parent)
        {
            var part = new GameObject(name);
            part.transform.SetParent(parent, false);
            Undo.RegisterCreatedObjectUndo(part, "Robot station layout");
            return part.transform;
        }

        static Transform RequireChild(Transform parent, string name) => parent.Find(name) ??
            throw new InvalidOperationException($"Station object {parent.name}/{name} is missing.");

        static void RemoveStationParts(Transform parent, params string[] names)
        {
            foreach (var name in names)
            {
                var child = parent.Find(name);
                if (child != null) Undo.DestroyObjectImmediate(child.gameObject);
            }
        }

        static void MoveStationTransform(Transform item, Vector3 position, Quaternion rotation)
        {
            Undo.RecordObject(item, "Robot station position");
            item.SetPositionAndRotation(position, rotation);
            if (PrefabUtility.IsPartOfPrefabInstance(item))
                PrefabUtility.RecordPrefabInstancePropertyModifications(item);
        }

        static string ValidateStationLayout(Transform station, RobotController[] aris)
        {
            Physics.SyncTransforms();
            var grid = GridPlanner.Create("Station_layout_validation", 0.4f, ExhibitionLayout.RobotForbidden);
            try
            {
                for (int i = 0; i < StationAriX.Length; i++)
                {
                    var dock = RequireChild(station, "Dock" + (i + 1));
                    Vector3 approach = dock.position + dock.forward * 1.4f;
                    if (grid.IsBlocked(dock.position) || grid.IsBlocked(approach) || grid.Plan(dock.position, approach).Count == 0 ||
                        grid.Plan(approach, ExhibitionLayout.ShutterStationSide).Count == 0)
                        throw new InvalidOperationException($"Dock {i + 1} does not have a clear path to the shutter.");
                }
                var gates = ExhibitionLayout.GatesStationToMain();
                for (int i = 1; i < gates.Count; i++)
                    if (grid.IsBlocked(gates[i].position) || grid.Plan(gates[i - 1].position, gates[i].position).Count == 0)
                        throw new InvalidOperationException("The station-to-gallery route is blocked at " + gates[i].name);
                if (aris.Any(robot => !robot.IsDocked)) throw new InvalidOperationException("An ARI robot is not on its assigned dock.");
                return "[Station layout] 3 ARI chargers, 4 installation robot chargers, 3 cabinets, 2 workbenches. Both ARI start on their assigned docks; all 3 dock approaches and the shutter-to-gallery route are open.";
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(grid.gameObject);
            }
        }
    }
}
