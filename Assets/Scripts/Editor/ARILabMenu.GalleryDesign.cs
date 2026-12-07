using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ARILab.EditorTools
{
    public static partial class ARILabMenu
    {
        const float LobbyGlazingStart = 6.35f, LobbyGlazingEnd = 15.45f, LobbyGlazingTop = 4.1f;
        const float GalleryGlazingTop = 4.82f, AnnexRoofHeight = 4.25f;
        const float RestroomCenterZ = Z_STATION_S * 0.5f, RestroomWidth = 2.5f, RestroomHeight = 2.75f;
        const float RestroomZ0 = RestroomCenterZ - RestroomWidth * 0.5f, RestroomZ1 = RestroomCenterZ + RestroomWidth * 0.5f;

        [MenuItem("ARI Lab/전시장 디자인/레퍼런스 레이아웃 적용")]
        public static void ApplyGalleryDesign()
        {
            if (Application.isBatchMode)
                EditorSceneManager.OpenScene(StationScene, OpenSceneMode.Single);
            Debug.Log(SaveGalleryDesign(null));
        }

        static string SaveGalleryDesign(string previewPath)
        {
            var scene = SceneManager.GetActiveScene();
            if (EditorApplication.isPlayingOrWillChangePlaymode || scene.path != StationScene ||
                SceneManager.sceneCount != 1 || scene.isDirty)
                throw new InvalidOperationException("Open and save only ARI_Exhibition in Edit mode before applying the gallery layout.");

            var shell = GalleryRoot(scene, "Building");
            var information = GalleryRoot(scene, "Information");
            var exterior = RequireChild(GalleryRoot(scene, "Site"), "Exterior");
            var zones = GalleryRoot(scene, "Zones");
            var oldStorage = GalleryRoot(scene, "Storage");
            var annexCeiling = SceneQuery.FindAll<Transform>().Single(item => item.name == "Ceiling_Annex");
            var washers = SceneQuery.FindAll<Transform>().Single(item => item.name == "WallWashers");
            int obs = ObsLayer;
            for (int i = 1; i <= 3; i++)
                if (AssetDatabase.LoadAssetAtPath<Texture2D>(DesignTex + "ARI_SubDisplay_" + i + ".jpg") == null)
                    throw new InvalidOperationException("Import all three Sub Display posters before applying the gallery layout.");

            Undo.IncrementCurrentGroup();
            int undo = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Gallery reference layout");
            try
            {
                var baseline = CheckGalleryRoute();
                ApplyGalleryRearWallFinish(shell);
                ReplaceGalleryChildren(shell, child => child.name == "GalleryFacade" || child.name == "GalleryWestWall" ||
                    child.name == "Annex_Restrooms" || child.name == "Corner_SE" || child.name == "Fascia_S" ||
                    child.name.StartsWith("CurtainWall_", StringComparison.Ordinal) ||
                    child.name.StartsWith("Entrance_", StringComparison.Ordinal) ||
                    child.name.StartsWith("Wall_S_", StringComparison.Ordinal) ||
                    child.name.StartsWith("Wall_W_", StringComparison.Ordinal) ||
                    child.name.StartsWith("LobbyWindow", StringComparison.Ordinal) ||
                    child.name == "Wall_E" || child.name.StartsWith("Wall_E_InnerSkin", StringComparison.Ordinal), () =>
                {
                    BuildGalleryFacade(shell, obs);
                    BuildLobbyRestroomWall(shell, obs);
                    BuildAnnex(shell, obs);
                });
                ReplaceGalleryChildren(information, child => child.name == "SubDisplay" || child.name == "Lounge" ||
                    child.name == "WindowBenches" || child.name == "LobbyArt" || child.name == "AccentLights" ||
                    child.name.StartsWith("Lettering_", StringComparison.Ordinal), () =>
                {
                    BuildGalleryLobbyDecor(information, obs);
                    BuildGallerySubDisplay(information, obs);
                    BuildGalleryLounge(information, obs);
                });
                ReplaceGalleryChildren(exterior, child => child.name.StartsWith("Planting_S", StringComparison.Ordinal),
                    () => BuildGallerySouthPlanting(exterior));
                ReplaceGalleryChildren(zones, child => child.name.StartsWith("KeepClear_Entrance", StringComparison.Ordinal) ||
                    child.name == "Zone_SubDisplay" || child.name == "Label_SUB DISPLAY", () => BuildGalleryEntryZones(zones));

                Undo.DestroyObjectImmediate(oldStorage.gameObject);
                Undo.RegisterCreatedObjectUndo(BuildStorage(obs), "Arrange exhibition storage");
                Undo.RecordObject(annexCeiling, "Lower restroom annex roof");
                Vector3 center = annexCeiling.position;
                center.y = AnnexRoofHeight + 0.025f;
                annexCeiling.position = center;
                ReplaceGalleryChildren(washers, child => child.name == "GalleryEastWallWashers", () =>
                {
                    var newWashers = GalleryGroup(washers, "GalleryEastWallWashers");
                    for (float z = 1.4f; z < 17f; z += 2.4f)
                        Scallop(newWashers, new Vector3(W - OUTER_T * 0.5f - 0.016f, 0f, z), Vector3.left);
                });

                string report = ValidateGalleryLayout(information, baseline);
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene, previewPath ?? scene.path, previewPath != null))
                    throw new InvalidOperationException("Unity could not save the gallery layout.");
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

        static void ApplyGalleryRearWallFinish(Transform shell)
        {
            var wall = RequireChild(shell, "Wall_N_Main");
            var renderer = wall.GetComponent<MeshRenderer>();
            var meshFilter = wall.GetComponent<MeshFilter>();
            var brick = MatBrick();
            if (renderer.sharedMaterial != null && renderer.sharedMaterial.name == brick.name) return;
            Undo.RecordObjects(new UnityEngine.Object[] { renderer, meshFilter }, "Rear exterior brick finish");
            renderer.sharedMaterial = brick;
            WorldUV(wall.gameObject);
        }

        static Transform GalleryRoot(Scene scene, string name) =>
            scene.GetRootGameObjects().Single(root => root.name == name).transform;

        static void ReplaceGalleryChildren(Transform parent, Func<Transform, bool> remove, Action build)
        {
            foreach (var child in parent.Cast<Transform>().Where(remove).ToArray())
                Undo.DestroyObjectImmediate(child.gameObject);
            var existing = new HashSet<Transform>(parent.Cast<Transform>());
            try
            {
                build();
            }
            finally
            {
                foreach (var child in parent.Cast<Transform>().Where(child => !existing.Contains(child)))
                    Undo.RegisterCreatedObjectUndo(child.gameObject, "Gallery reference layout");
            }
        }

        static (int reachable, int legs, int crossings) CheckGalleryRoute()
        {
            Physics.SyncTransforms();
            var docent = SceneQuery.FindFirst<DocentTour>();
            var exhibits = SceneQuery.FindAll<Exhibit>().OrderBy(exhibit => exhibit.TourRank).ToList();
            Vector3 start = docent != null ? docent.gatherRobotPosition : ExhibitionLayout.GatherRobotPosition;
            var exitPoint = docent != null && docent.exitPoint != null ? docent.exitPoint : GameObject.Find("ExitPoint")?.transform;
            Vector3 exit = exitPoint != null ? NavMath.Flat(exitPoint.position) : new Vector3(57f, 0f, 6.5f);
            var grid = GridPlanner.Create("tmp_GalleryRouteCheck", 0.4f, ExhibitionLayout.RobotForbidden);
            try
            {
                Vector3 from = start;
                int reachable = 0;
                foreach (var stop in exhibits.Select(exhibit => exhibit.PresenterPosition).Append(exit))
                {
                    if (grid.Plan(from, stop).Count > 0) reachable++;
                    from = stop;
                }
                var route = DocentRoute.Compute(grid, start, exhibits, exit, docent != null ? docent.wallGap : 3f);
                return (reachable, route.Count, DocentRoute.Crossings(route));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(grid.gameObject);
            }
        }

        static string ValidateGalleryLayout(Transform information, (int reachable, int legs, int crossings) baseline)
        {
            Physics.SyncTransforms();
            int mask = 1 << ObsLayer;
            for (float z = 0.5f; z < D; z += 0.5f)
                if (!Physics.Raycast(new Vector3(W + 0.8f, 1.2f, z), Vector3.left, 1.55f, mask, QueryTriggerInteraction.Ignore))
                    throw new InvalidOperationException("East wall has an opening at z = " + z);
            foreach (float x in new[] { 10.5f, 57f })
                if (Physics.CheckCapsule(new Vector3(x, 1f, -0.4f), new Vector3(x, 1f, 0.45f), 0.38f, mask, QueryTriggerInteraction.Ignore))
                    throw new InvalidOperationException("Blocked south entrance at x = " + x);
            if (Physics.CheckCapsule(new Vector3(0.58f, 1f, RestroomCenterZ), new Vector3(-2.5f, 1f, RestroomCenterZ),
                0.35f, mask, QueryTriggerInteraction.Ignore))
                throw new InvalidOperationException("Blocked restroom entrance.");
            foreach (float z in new[] { 4.6f, 8.3f })
                if (Physics.CheckCapsule(new Vector3(-2.475f, 1f, z - 0.35f), new Vector3(-2.475f, 1f, z + 0.35f),
                    0.30f, mask, QueryTriggerInteraction.Ignore))
                    throw new InvalidOperationException("Blocked passage from the restroom vestibule at z = " + z);

            var posters = RequireChild(information, "SubDisplay").GetComponentsInChildren<MeshRenderer>()
                .Where(renderer => renderer.name == "GraduationPoster").ToArray();
            if (posters.Length != 3 || posters.Any(renderer => renderer.sharedMaterial.GetTexture("_BaseMap") == null))
                throw new InvalidOperationException("A Sub Display poster is missing its texture.");
            var labels = SceneQuery.FindAll<KoreanLabel>();
            foreach (var label in labels)
            {
                var text = label.GetComponent<TextMesh>();
                var renderer = label.GetComponent<MeshRenderer>();
                if (renderer.sharedMaterial != null && renderer.sharedMaterial.shader.name == "DCS/Text Depth Tested") continue;
                Undo.RecordObjects(new UnityEngine.Object[] { text, renderer }, "Enable text depth test");
                ARIFonts.ApplyDepthTested(text);
                if (renderer.sharedMaterial == null || renderer.sharedMaterial.shader.name != "DCS/Text Depth Tested")
                    throw new InvalidOperationException("A gallery label could not use the text depth shader.");
            }
            var current = CheckGalleryRoute();
            if (current.reachable < baseline.reachable || current.legs != baseline.legs || current.crossings > baseline.crossings)
                throw new InvalidOperationException("Gallery layout changed ARI route validation from " + baseline + " to " + current);
            return "[Gallery Design] Saved. Three textured panels, full east wall, two exterior entrances, centered restroom and " +
                labels.Count + " depth-tested labels validated. ARI route (reachable, legs, crossings) " + baseline + " -> " + current + ".";
        }

        static void BuildGalleryEntryZones(Transform zones)
        {
            var keepClear = M("keepClear", C_KeepClear);
            Outline("KeepClear_EntranceLeft", zones, ENT_L0, OUTER_T * 0.5f, ENT_L1, 5f, keepClear, 0.06f);
            Outline("KeepClear_EntranceRight", zones, ENT_R0, OUTER_T * 0.5f, ENT_R1, 5f, keepClear, 0.06f);
        }

        static Transform GalleryGroup(Transform parent, string name)
        {
            var group = new GameObject(name).transform;
            group.SetParent(parent, false);
            return group;
        }

        static void BuildGalleryFacade(Transform shell, int obs)
        {
            var front = GalleryGroup(shell, "GalleryFacade");
            var brick = MatBrick();
            OuterWall("Wall_S_Pier", front, new Vector2(0f, 0f), new Vector2(LobbyGlazingStart, 0f), Vector2.up, brick, obs, 0f, BRICK_H);
            GlassBay("LobbyWindow_West", front, LobbyGlazingStart, ENT_L0, LobbyGlazingTop, obs);
            EntranceFrame("Entrance_Left", front, ENT_L0, ENT_L1, LobbyGlazingTop);
            GlassBay("LobbyWindow_East", front, ENT_L1, LobbyGlazingEnd, LobbyGlazingTop, obs);
            OuterWall("Wall_S_Lintel", front, new Vector2(LobbyGlazingStart, 0f), new Vector2(LobbyGlazingEnd, 0f), Vector2.up, brick, obs, LobbyGlazingTop, BRICK_H, false);
            OuterWall("Wall_S_Info2", front, new Vector2(LobbyGlazingEnd, 0f), new Vector2(SPLIT, 0f), Vector2.up, brick, obs, 0f, BRICK_H);

            float[] bayEnds = { SPLIT, 35.15f, 43.8f, 52.65f };
            for (int i = 0; i < bayEnds.Length - 1; i++)
                CurtainWall("GalleryGlass_" + (i + 1), front, new Vector2(bayEnds[i], 0f), new Vector2(bayEnds[i + 1], 0f), Vector2.up, obs, GalleryGlazingTop, 2.8f);
            GlassBay("MainEntry_Sidelight_W", front, bayEnds[3], ENT_R0, GalleryGlazingTop, obs);
            EntranceFrame("Entrance_Right", front, ENT_R0, ENT_R1, GalleryGlazingTop);
            GlassBay("MainEntry_Sidelight_E", front, ENT_R1, 60.85f, GalleryGlazingTop, obs);
            CurtainWall("GalleryGlass_End", front, new Vector2(60.85f, 0f), new Vector2(W, 0f), Vector2.up, obs, GalleryGlazingTop, 2.7f);
            var frame = MatSteelDark();
            foreach (float x in new[] { bayEnds[0], bayEnds[1], bayEnds[2], bayEnds[3], 60.85f, W })
                Box("FacadePier", front, new Vector3(x, GalleryGlazingTop * 0.5f, 0f), new Vector3(0.42f, GalleryGlazingTop, 0.52f), frame, obs);
            OuterWall("GalleryBrickFascia", front, new Vector2(SPLIT, 0f), new Vector2(W, 0f), Vector2.up, brick, obs, GalleryGlazingTop, OUTER_H, false);
            Deco("GalleryFasciaCoping", front, new Vector3((W + SPLIT) * 0.5f, OUTER_H + 0.035f, 0f), new Vector3(W - SPLIT, 0.07f, OUTER_T + 0.12f), frame);

            OuterWall("Wall_E", front, new Vector2(W, 0f), new Vector2(W, D), Vector2.left, brick, obs, 0f, OUTER_H);
        }

        static void BuildLobbyRestroomWall(Transform shell, int obs)
        {
            var west = GalleryGroup(shell, "GalleryWestWall");
            var brick = MatBrick();
            OuterWall("Wall_W_1", west, Vector2.zero, new Vector2(0f, RestroomZ0), Vector2.right, brick, obs, 0f, BRICK_H);
            OuterWall("Wall_W_2", west, new Vector2(0f, RestroomZ1), new Vector2(0f, D), Vector2.right, brick, obs, 0f, BRICK_H);
            OuterWall("Wall_W_RestroomHeader", west, new Vector2(0f, RestroomZ0), new Vector2(0f, RestroomZ1), Vector2.right, brick, obs, RestroomHeight, BRICK_H, false);

            var portal = GalleryGroup(west, "Restroom_CentralEntrance");
            var plaster = MatWallInfo();
            foreach (float z in new[] { RestroomZ0 + 0.04f, RestroomZ1 - 0.04f })
                Deco("PortalReveal", portal, new Vector3(-0.17f, RestroomHeight * 0.5f, z), new Vector3(0.81f, RestroomHeight, 0.08f), plaster);
            Deco("PortalSoffit", portal, new Vector3(-0.17f, RestroomHeight - 0.025f, RestroomCenterZ), new Vector3(0.81f, 0.05f, RestroomWidth), plaster);
            DPatch("RestroomThreshold", portal, -3.6f, RestroomZ0, OUTER_T * 0.5f, RestroomZ1, MatWoodInfo(), 0.007f);
            AccentSpot(portal, "PortalDownlight", new Vector3(-0.65f, RestroomHeight - 0.10f, RestroomCenterZ),
                new Vector3(-1.1f, 0f, RestroomCenterZ), 85f, 1.6f, 4f);
        }

        static void BuildGallerySouthPlanting(Transform exterior)
        {
            var curb = M("D_PlanterCurb", new Color(0.58f, 0.58f, 0.56f), 0.25f);
            var soil = M("D_Soil", new Color(0.17f, 0.13f, 0.10f), 0.05f);
            var hedge = M("D_Hedge", new Color(0.20f, 0.30f, 0.15f), 0.08f);
            var second = M("D_Hedge2", new Color(0.30f, 0.37f, 0.17f), 0.08f);
            var beds = new[] { new Vector2(-6.25f, LobbyGlazingStart - 0.8f), new Vector2(LobbyGlazingEnd + 0.8f, 52.3f), new Vector2(61.05f, W - 0.35f) };
            for (int i = 0; i < beds.Length; i++)
                PlantingBed("Planting_S" + i, exterior, new Vector2(beds[i].x, -1.55f), new Vector2(beds[i].y, -0.45f), curb, soil, hedge, second, 31 + i);
        }

        static void BuildGalleryLobbyDecor(Transform information, int obs)
        {
            float wall = Z_STATION_S - INNER_T * 0.5f - 0.022f;
            Lettering3D(information, new Vector3(10.1f, 3.36f, wall), Vector3.back, "YONSEI", 0.098f);
            Lettering3D(information, new Vector3(10.1f, 2.65f, wall), Vector3.back, "GALLERY", 0.098f);

            var lights = GalleryGroup(information, "AccentLights");
            AccentSpot(lights, "Spot_Lettering", new Vector3(10.1f, CEIL_H - 0.3f, 11.1f), new Vector3(10.1f, 3f, wall), 62f, 2.5f, 7f);

            var bench = GalleryGroup(information, "WindowBenches");
            var upholstery = GalleryUpholstery();
            for (int i = 0; i < 5; i++)
                GalleryRoundedBox(bench, "BenchModule_" + (i + 1), new Vector3(0.65f, 0.28f, 1.05f + i * 0.70f),
                    new Vector3(0.65f, 0.45f, 0.68f), 0.08f, upholstery);
            BlockVolume(bench, new Vector3(0.65f, 0f, 2.45f), new Vector3(0.65f, 0.7f, 3.48f), obs);
        }

        static void BuildGallerySubDisplay(Transform information, int obs)
        {
            var sub = GalleryGroup(information, "SubDisplay");
            var paint = M("D_Gallery_Partition", new Color(0.93f, 0.91f, 0.88f), 0.12f);
            var ink = new Color(0.06f, 0.055f, 0.05f);
            string[] names = { "시각디자인학전공", "산업디자인학전공", "디지털아트학전공" };
            for (int i = 0; i < names.Length; i++)
            {
                float x = 17.88f + i * 3.44f;
                const float z = 12.65f, height = 2.84f;
                var panel = GalleryGroup(sub, "GraduationPanel_" + (i + 1));
                Box("WhitePartition", panel, new Vector3(x, height * 0.5f, z), new Vector3(3.41f, height, 0.14f), paint, obs);
                var title = Label("연세대학교 디자인예술학부\n" + names[i] + "\n제" + (i == 2 ? "16" : "22") + "회 졸업작품전시회", panel,
                    new Vector3(x - 1.45f, 2.58f, z - 0.079f), Quaternion.identity, 0.016f, ink);
                title.anchor = TextAnchor.UpperLeft;
                title.alignment = TextAlignment.Left;
                title.fontStyle = FontStyle.Bold;
                float posterX = x + 0.84f;
                Deco("PosterBacking", panel, new Vector3(posterX, 1.22f, z - 0.079f), new Vector3(1.30f, 1.75f, 0.025f), paint);
                var poster = DMat("D_SubDisplayPoster_" + i, "ARI_SubDisplay_" + (i + 1) + ".jpg", Color.white, 0.18f, 0f, Vector2.zero);
                // The center reference poster is partially covered at its right edge.
                if (i == 1) poster.SetTextureScale("_BaseMap", new Vector2(0.92f, 1f));
                QuadAt("GraduationPoster", panel, new Vector3(posterX, 1.22f, z - 0.094f), Quaternion.identity,
                    new Vector2(1.27f, 1.72f), poster);
            }
        }

        static Material GalleryUpholstery() => M("D_Gallery_IvoryUpholstery", new Color(0.91f, 0.86f, 0.79f), 0.27f);

        static void BuildGalleryLounge(Transform information, int obs)
        {
            var lounge = GalleryGroup(information, "Lounge");
            var fabric = GalleryUpholstery();
            for (int i = 0; i < 3; i++)
            {
                float x = 18.0f + i * 2.55f;
                var sofa = GalleryGroup(lounge, "WallSofa_" + (i + 1));
                sofa.position = new Vector3(x, 0f, 0.86f);
                GalleryRoundedBox(sofa, "RecessedBase", new Vector3(0f, 0.09f, 0f), new Vector3(2.20f, 0.16f, 0.86f), 0.045f, MatSteelDark());
                for (int seat = -1; seat <= 1; seat += 2)
                {
                    float u = seat * 0.61f;
                    GalleryRoundedBox(sofa, "Seat_" + seat, new Vector3(u, 0.31f, 0.05f), new Vector3(1.20f, 0.47f, 1.04f), 0.12f, fabric);
                    GalleryRoundedBox(sofa, "Backrest_" + seat, new Vector3(u, 0.63f, -0.39f), new Vector3(1.20f, 0.55f, 0.28f), 0.105f, fabric);
                }
                BlockVolume(sofa, sofa.position, new Vector3(2.42f, 0.89f, 1.13f), obs);
            }

            GalleryArmchair(lounge, "Armchair_W", new Vector3(18.77f, 0f, 3.22f), 83f, fabric, obs);
            GalleryArmchair(lounge, "Armchair_E", new Vector3(22.42f, 0f, 3.22f), -83f, fabric, obs);
            var table = GalleryGroup(lounge, "RoundCoffeeTable");
            table.position = new Vector3(20.59f, 0f, 3.22f);
            var top = M("D_Gallery_CoffeeTable", new Color(0.91f, 0.86f, 0.79f), 0.37f);
            GalleryTaper(table, "Pedestal", 0.27f, 0.20f, 0.04f, 0.43f, top);
            Cyl("CircularTop", table, table.position + Vector3.up * 0.43f, 1.21f, 0.075f, top, 0, false);
            BlockVolume(table, table.position, new Vector3(1.21f, 0.8f, 1.21f), obs);
            Deco("BookLower", table, table.position + new Vector3(0.07f, 0.526f, 0.02f), new Vector3(0.30f, 0.037f, 0.22f), MatSteelDark());
            Deco("BookUpper", table, table.position + new Vector3(0.04f, 0.557f, 0.03f), new Vector3(0.25f, 0.028f, 0.18f), top, Quaternion.Euler(0f, 12f, 0f));
        }

        static void GalleryArmchair(Transform parent, string name, Vector3 position, float yaw, Material fabric, int obs)
        {
            var chair = GalleryGroup(parent, name);
            chair.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            Cyl("DarkPlinth", chair, position + Vector3.up * 0.04f, 0.94f, 0.09f, MatSteelDark(), 0, false);
            GalleryRoundedBox(chair, "SeatCushion", new Vector3(0f, 0.27f, 0.015f), new Vector3(0.91f, 0.39f, 0.94f), 0.18f, fabric);

            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            const int steps = 28;
            for (int step = 0; step <= steps; step++)
            {
                float t = step / (float)steps;
                float angle = Mathf.Lerp(63f, 297f, t) * Mathf.Deg2Rad;
                Vector3 radial = new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle));
                float upper = 0.58f + 0.24f * Mathf.Sin(t * Mathf.PI);
                vertices.Add(radial * 0.53f + Vector3.up * 0.14f);
                vertices.Add(radial * 0.53f + Vector3.up * (upper - 0.055f));
                vertices.Add(radial * 0.477f + Vector3.up * upper);
                vertices.Add(radial * 0.422f + Vector3.up * (upper - 0.06f));
                vertices.Add(radial * 0.415f + Vector3.up * 0.17f);
                if (step == 0) continue;
                for (int edge = 0; edge < 4; edge++)
                {
                    int a = (step - 1) * 5 + edge;
                    GalleryQuad(triangles, a, a + 5, a + 6, a + 1);
                }
            }
            GalleryQuad(triangles, 0, 1, 3, 4);
            triangles.AddRange(new[] { 1, 2, 3 });
            int end = steps * 5;
            GalleryQuad(triangles, end, end + 4, end + 3, end + 1);
            triangles.AddRange(new[] { end + 1, end + 3, end + 2 });
            GalleryMesh(chair, "CurvedBackAndArms", Vector3.zero, vertices, triangles, fabric);
            BlockVolume(chair, position, new Vector3(1.06f, 0.86f, 1.03f), obs);
        }

        static void GalleryTaper(Transform parent, string name, float bottom, float top, float y0, float y1, Material material)
        {
            const int sides = 32;
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            for (int i = 0; i < sides; i++)
            {
                float angle = 2f * Mathf.PI * i / sides;
                Vector3 radius = new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle));
                vertices.Add(radius * bottom + Vector3.up * y0);
                vertices.Add(radius * top + Vector3.up * y1);
                int next = (i + 1) % sides;
                GalleryQuad(triangles, 2 * i, 2 * next, 2 * next + 1, 2 * i + 1);
            }
            GalleryMesh(parent, name, Vector3.zero, vertices, triangles, material);
        }

        static void GalleryRoundedBox(Transform parent, string name, Vector3 localCenter, Vector3 size, float radius, Material material)
        {
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var triangles = new List<int>();
            Vector3 half = size * 0.5f;
            Vector3 inner = half - Vector3.one * radius;
            const int grid = 10;
            foreach (var normal in new[] { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back })
            {
                Vector3 across = Vector3.Cross(Mathf.Abs(normal.y) > 0.5f ? Vector3.forward : Vector3.up, normal);
                Vector3 up = Vector3.Cross(normal, across);
                int start = vertices.Count;
                for (int row = 0; row <= grid; row++)
                    for (int col = 0; col <= grid; col++)
                    {
                        Vector3 point = Vector3.Scale(half, normal + across * (2f * col / grid - 1f) + up * (2f * row / grid - 1f));
                        Vector3 bevel = new Vector3(Mathf.Clamp(point.x, -inner.x, inner.x), Mathf.Clamp(point.y, -inner.y, inner.y), Mathf.Clamp(point.z, -inner.z, inner.z));
                        Vector3 outward = (point - bevel).normalized;
                        vertices.Add(bevel + outward * radius);
                        normals.Add(outward);
                        if (row < grid && col < grid)
                        {
                            int i = start + row * (grid + 1) + col;
                            GalleryQuad(triangles, i, i + 1, i + grid + 2, i + grid + 1);
                        }
                    }
            }
            GalleryMesh(parent, name, localCenter, vertices, triangles, material).SetNormals(normals);
        }

        static void GalleryQuad(List<int> triangles, int a, int b, int c, int d)
        {
            triangles.Add(a); triangles.Add(b); triangles.Add(c);
            triangles.Add(a); triangles.Add(c); triangles.Add(d);
        }

        static Mesh GalleryMesh(Transform parent, string name, Vector3 position, List<Vector3> vertices, List<int> triangles, Material material)
        {
            var node = GalleryGroup(parent, name);
            node.localPosition = position;
            var mesh = new Mesh { name = name };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            node.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            node.gameObject.AddComponent<MeshRenderer>().sharedMaterial = material;
            node.gameObject.isStatic = true;
            return mesh;
        }
    }
}
