using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace FindTheExit.EditorTools
{
    /// <summary>
    /// Builds the "Office" scene: a bright, cartoony office, a corridor and an EXIT door,
    /// furnished with the model packs in this project and played in first person.
    ///
    /// Menu: Find The Exit > Build Office Scene. It also runs once automatically the first
    /// time this script compiles (if the scene doesn't exist yet).
    /// </summary>
    public static class OfficeSceneBuilder
    {
        public const string ScenePath = "Assets/Scenes/Office.unity";
        const string OldNightScenePath = "Assets/Scenes/OfficeNight.unity"; // first (night) version, removed on rebuild
        const string GenDir = "Assets/FindTheExit/Generated";
        const string MatDir = GenDir + "/Materials";
        const string Kenney = "Assets/Art Packs/Kenney/Retro Textures Liminal/PNG/";
        const string OfficePack = "Assets/Art Packs/Cartoon Office Pack/Cartoon_Office_Pack_Free/";
        const string WarehousePack = "Assets/Art Packs/Cartoon Warehouse Pack/Cartoon_Warehouse_Pack_Free/";
        const string OfficeFreePack = "Assets/Art Packs/Office Free Pack/";
        const string MetalPack = "Assets/Art Packs/Free Metal Pack/";

        // The cartoon packs face -X in their source files, which ends up as +X in Unity.
        // "Facing" angles below are yaw angles where 0 = +Z (north). Adjust if a pack looks backwards.
        const float CartoonFront = -90f;
        const float CharacterFront = 0f;

        // Room dimensions (metres).
        const float OfficeH = 3f;
        const float CorridorH = 2.6f;
        const float CorridorEndZ = 21f;
        // One copy of the level runs from the office's south wall (z -5.2..-5) to the end of the corridor (z 21).
        // The next copy's south wall sits exactly where this corridor ends.
        const float ModuleLength = CorridorEndZ + 5.2f;
        const float EyeHeight = 1.42f;

        static readonly Color SkyColor = new Color(0.55f, 0.76f, 0.98f);
        static readonly Color FluoroColor = new Color(1f, 0.96f, 0.88f);

        static float cartoonScale = 1f;
        static Material officeAtlas, warehouseAtlas;
        static readonly Dictionary<string, Material> matCache = new Dictionary<string, Material>();
        static System.Random rng;

        // ------------------------------------------------------------------ entry points

        // The scene is now designed by hand, so this builder never runs on its own any more.
        [MenuItem("Find The Exit/Rebuild Starter Scene (overwrites Office.unity)")]
        public static void BuildFromMenu()
        {
            if (File.Exists(ScenePath) &&
                !EditorUtility.DisplayDialog("Find The Exit",
                    "This throws away " + ScenePath + " and builds the original starter level again.\n\n" +
                    "Everything you changed in that scene by hand will be lost.", "Overwrite it", "Cancel"))
                return;
            Build(true);
        }

        public static bool Build(bool interactive)
        {
            if (interactive && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return false;

            matCache.Clear();
            rng = new System.Random(1234);
            EnsureFolder(GenDir);
            EnsureFolder(MatDir);
            PrepareTextures();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            officeAtlas = Mat("OfficeAtlas", OfficePack + "Cartoon_Office_Pack_Atlas.png", Color.white, 0.15f);
            warehouseAtlas = Mat("WarehouseAtlas", WarehousePack + "Cartoon_Warehouse_Pack_Atlas.png", Color.white, 0.15f);
            cartoonScale = ComputeCartoonScale();

            SetupEnvironment();
            var world = new GameObject("World").transform;
            BuildGround(world);

            // One level. The "next loop" copy past the exit is made automatically from it (LevelLoopSetup).
            var (levelRoot, exitDoor, entrance) = BuildLevel(world);
            var player = BuildPlayer();
            exitDoor.player = player;

            var loop = new GameObject("LevelLoop").AddComponent<LevelLoop>();
            loop.player = player;
            loop.level = levelRoot;
            loop.exitDoor = exitDoor;
            loop.entrance = entrance;

            BuildPostProcessing();
            LevelLoopSetup.RefreshCopy(scene, true);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
            RemoveOldNightVersion();
            AddSceneToBuildSettings();
            AssetDatabase.SaveAssets();
            Debug.Log("[Find The Exit] Built " + ScenePath + ". Press Play to walk around.");
            return true;
        }

        // ------------------------------------------------------------------ environment

        static void SetupEnvironment()
        {
            // Soft, bright, cartoony daylight: a cheerful sky, a warm sun and lots of coloured ambient
            // so nothing is ever really dark.
            var sky = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/Sky.mat");
            if (sky == null)
            {
                sky = new Material(Shader.Find("Skybox/Procedural"));
                AssetDatabase.CreateAsset(sky, MatDir + "/Sky.mat");
            }
            sky.SetFloat("_SunSize", 0.05f);
            sky.SetFloat("_AtmosphereThickness", 0.75f);
            sky.SetColor("_SkyTint", new Color(0.45f, 0.65f, 1f));
            sky.SetColor("_GroundColor", new Color(0.62f, 0.66f, 0.7f));
            sky.SetFloat("_Exposure", 1.35f);
            EditorUtility.SetDirty(sky);
            RenderSettings.skybox = sky;

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.78f, 0.84f, 0.98f);
            RenderSettings.ambientEquatorColor = new Color(0.8f, 0.74f, 0.66f);
            RenderSettings.ambientGroundColor = new Color(0.5f, 0.46f, 0.42f);
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
            RenderSettings.reflectionIntensity = 0.5f;
            RenderSettings.fog = false;

            // Warm sun, angled so it pours in through the office windows.
            var sunGo = new GameObject("Sun");
            sunGo.transform.rotation = Quaternion.Euler(38f, -105f, 0f);
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.93f, 0.8f);
            sun.intensity = 1.5f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.55f; // soft, readable cartoon shadows
            RenderSettings.sun = sun;
        }

        static void RemoveOldNightVersion()
        {
            // The first version of this builder made a night scene. Clean its leftovers up.
            foreach (var p in new[] { OldNightScenePath, GenDir + "/NightVolumeProfile.asset", MatDir + "/Moon.mat",
                                      MatDir + "/EmergencyRed.mat", MatDir + "/LampBulb.mat", MatDir + "/Path.mat",
                                      MatDir + "/LampPole.mat" })
                if (AssetDatabase.LoadMainAssetAtPath(p) != null) AssetDatabase.DeleteAsset(p);
        }

        // ------------------------------------------------------------------ level module (one loop)

        /// <summary>Builds one full copy of the level (office + corridor + exit door) and moves it into place.
        /// Every copy uses the same random seed, so they're identical and the loop is seamless.</summary>
        /// <summary>Builds the level (office + corridor + end wall with the EXIT door + closed entrance door).</summary>
        static (Transform root, ExitDoor exit, Transform entrance) BuildLevel(Transform world)
        {
            rng = new System.Random(1234);
            var root = new GameObject("Level").transform;
            root.SetParent(world, false);

            BuildOffice(root);
            BuildCorridor(root);
            BuildEndCap(root);
            // The exit door sits just behind the end wall, inside where the next loop's entrance doorway goes.
            var door = BuildExitDoor(root);
            // The doorway you come in by has a closed door in it (the loop copy leaves it out).
            var entrance = DoorPanel(root, "SouthDoor (closed)", new Vector3(-DoorPanelW * 0.5f, 0f, -5.1f));
            return (root, door, entrance);
        }

        const float DoorPanelW = 1.134f, DoorPanelH = 2.267f;
        const float EndWallFront = CorridorEndZ - 0.2f;

        // ------------------------------------------------------------------ office

        static void BuildOffice(Transform world)
        {
            var root = new GameObject("Office").transform;
            root.SetParent(world, false);

            var floor = Mat("Office_Carpet", Kenney + "carpet_green.png", new Color(0.95f, 1f, 0.95f), 0.05f);
            var wall = Mat("Office_Wall", Kenney + "wall_yellow_pattern_panel.png", new Color(1f, 0.98f, 0.94f), 0.1f);
            var ceil = Mat("Office_Ceiling", Kenney + "ceiling_large.png", Color.white, 0.05f);
            var metal = Mat("Window_Frame", Kenney + "metal_structure.png", new Color(0.95f, 0.95f, 0.97f), 0.4f);

            Vector2 wallTile = new Vector2(1.5f, OfficeH);
            // Floor and ceiling
            Box("Floor", root, new Vector3(-6.2f, -0.1f, -5.2f), new Vector3(6.2f, 0f, 5.2f), floor, new Vector2(1f, 1f), 3f);
            Box("Ceiling", root, new Vector3(-6.2f, OfficeH, -5.2f), new Vector3(6.2f, OfficeH + 0.1f, 5.2f), ceil, new Vector2(1.5f, 1.5f), 3f);
            // South wall, with the doorway you come in through (the previous loop's exit door sits in it)
            Box("Wall_S_L", root, new Vector3(-6.2f, 0, -5.2f), new Vector3(-0.55f, OfficeH, -5f), wall, wallTile, 3f);
            Box("Wall_S_R", root, new Vector3(0.55f, 0, -5.2f), new Vector3(6.2f, OfficeH, -5f), wall, wallTile, 3f);
            Box("Wall_S_Top", root, new Vector3(-0.55f, 2.2f, -5.2f), new Vector3(0.55f, OfficeH, -5f), wall, wallTile, 3f);
            var frame = Mat("DoorFrame", null, new Color(0.12f, 0.12f, 0.13f), 0.5f);
            Box("SouthDoorFrame_L", root, new Vector3(-0.62f, 0, -5f), new Vector3(-0.55f, 2.25f, -4.97f), frame, Vector2.one, 99f);
            Box("SouthDoorFrame_R", root, new Vector3(0.55f, 0, -5f), new Vector3(0.62f, 2.25f, -4.97f), frame, Vector2.one, 99f);
            Box("SouthDoorFrame_T", root, new Vector3(-0.62f, 2.2f, -5f), new Vector3(0.62f, 2.27f, -4.97f), frame, Vector2.one, 99f);
            // West wall

            Box("Wall_W", root, new Vector3(-6.2f, 0, -5f), new Vector3(-6f, OfficeH, 5f), wall, wallTile, 3f);
            // North wall with the doorway into the corridor
            Box("Wall_N_L", root, new Vector3(-6.2f, 0, 5f), new Vector3(-1f, OfficeH, 5.2f), wall, wallTile, 3f);
            Box("Wall_N_R", root, new Vector3(1f, 0, 5f), new Vector3(6.2f, OfficeH, 5.2f), wall, wallTile, 3f);
            Box("Wall_N_Top", root, new Vector3(-1f, 2.4f, 5f), new Vector3(1f, OfficeH, 5.2f), wall, wallTile, 3f);
            // East wall with two windows (moonlight comes through these)
            float wx0 = 6f, wx1 = 6.2f, sill = 1.0f, head = 2.3f;
            Box("Wall_E_1", root, new Vector3(wx0, 0, -5f), new Vector3(wx1, OfficeH, -3.6f), wall, wallTile, 3f);
            Box("Wall_E_2", root, new Vector3(wx0, 0, -1.6f), new Vector3(wx1, OfficeH, 1.6f), wall, wallTile, 3f);
            Box("Wall_E_3", root, new Vector3(wx0, 0, 3.6f), new Vector3(wx1, OfficeH, 5f), wall, wallTile, 3f);
            foreach (var (z0, z1, n) in new[] { (-3.6f, -1.6f, "A"), (1.6f, 3.6f, "B") })
            {
                Box("Wall_E_Below" + n, root, new Vector3(wx0, 0, z0), new Vector3(wx1, sill, z1), wall, wallTile, 3f);
                Box("Wall_E_Above" + n, root, new Vector3(wx0, head, z0), new Vector3(wx1, OfficeH, z1), wall, wallTile, 3f);
                float zc = (z0 + z1) * 0.5f, yc = (sill + head) * 0.5f;
                Box("WindowSill" + n, root, new Vector3(wx0 - 0.08f, sill - 0.04f, z0), new Vector3(wx1, sill, z1), metal, Vector2.one, 99f);
                Box("WindowBarV" + n, root, new Vector3(wx0 + 0.07f, sill, zc - 0.025f), new Vector3(wx0 + 0.13f, head, zc + 0.025f), metal, Vector2.one, 99f);
                Box("WindowBarH" + n, root, new Vector3(wx0 + 0.07f, yc - 0.025f, z0), new Vector3(wx0 + 0.13f, yc + 0.025f, z1), metal, Vector2.one, 99f);
            }

            // Ceiling lights: all on, warm and even.
            var lights = new GameObject("CeilingLights").transform;
            lights.SetParent(root, false);
            foreach (float lx in new[] { -3.2f, 3.0f })
            foreach (float lz in new[] { -2.4f, 1.4f })
                CeilingLight(lights, new Vector3(lx, OfficeH, lz), 1.2f, 1.1f, 7.5f);
            CeilingLight(lights, new Vector3(0f, OfficeH, -0.5f), 1.2f, 0.8f, 6.5f);
            CeilingLight(lights, new Vector3(0f, OfficeH, 3.9f), 1.2f, 0.8f, 6f);

            // Desks
            var furniture = new GameObject("Furniture").transform;
            furniture.SetParent(root, false);
            Workstation(furniture, "Workstation_1", new Vector3(-3.3f, 0, -2.4f), 0f, lampOn: true, screen: 0);
            Workstation(furniture, "Workstation_2", new Vector3(-3.3f, 0, 1.2f), 0f, lampOn: false, screen: 1);
            Workstation(furniture, "Workstation_3", new Vector3(3.0f, 0, -2.4f), 0f, lampOn: false, screen: 1);
            Workstation(furniture, "Workstation_4", new Vector3(3.0f, 0, 1.2f), 0f, lampOn: true, screen: 0);

            // Filing cabinets along the west wall
            float z = -4.7f;
            for (int i = 0; i < 3; i++)
            {
                var cab = Cartoon("Filing_Cabinet", furniture, new Vector3(-5.75f, 0, 0), 90f, true);
                var b = WorldBounds(cab);
                z += b.size.z * 0.5f;
                cab.transform.position = new Vector3(-6f + b.size.x * 0.5f + 0.02f, 0, z);
                z += b.size.z * 0.5f + 0.03f;
            }

            Cartoon("Plant_Tall", furniture, new Vector3(5.45f, 0, -4.45f), 0f, true);
            Cartoon("Plant_Tall", furniture, new Vector3(-5.45f, 0, 0.3f), 40f, true);
            Cartoon("Water_Cooler", furniture, new Vector3(5.55f, 0, 4.5f), -90f, true);
            var clock = Cartoon("Wall_Clock", furniture, new Vector3(1.8f, 2.05f, -4.95f), 0f, false);
            SnapToWallMinZ(clock, -5f);

            // Reception desk with the night security officer
            var desk = Spawn(OfficeFreePack + "office tiny desk empty.fbx", furniture, new Vector3(-3.6f, 0, 4.0f), 180f,
                             FitScale(OfficeFreePack + "office tiny desk empty.fbx", width: 1.4f), CharacterFront, true, null, OfficeFreePack);
            if (desk != null)
            {
                var db = WorldBounds(desk);
                Spawn(OfficeFreePack + "computer.fbx", furniture, new Vector3(db.center.x + 0.25f, db.max.y, db.center.z), 180f,
                      FitScale(OfficeFreePack + "computer.fbx", height: 0.42f), CharacterFront, false, null, OfficeFreePack);
            }
            var officer = Spawn(MetalPack + "worker with hat.fbx", furniture, new Vector3(-3.6f, 0, 4.65f), 180f,
                                FitScale(MetalPack + "worker with hat.fbx", height: 1.75f), CharacterFront, true, null, MetalPack);
            if (officer != null) officer.name = "Officer";
            var worker = Spawn(OfficeFreePack + "worker no hat.fbx", furniture, new Vector3(4.75f, 0, 4.2f), 70f,
                               FitScale(OfficeFreePack + "worker no hat.fbx", height: 1.7f), CharacterFront, true, null, OfficeFreePack);
            if (worker != null) worker.name = "OfficeWorker";

            // EXIT sign above the doorway on the office side, so you know where to go.
            ExitSign(root, new Vector3(0f, 2.68f, 4.96f));
        }

        static void Workstation(Transform parent, string name, Vector3 pos, float yaw, bool lampOn, int screen)
        {
            // Built at the origin facing north (+Z = away from the sitter), then moved into place.
            var ws = new GameObject(name).transform;

            var desk = Cartoon("Desk", ws, Vector3.zero, 180f, true);
            var db = WorldBounds(desk);
            float top = db.max.y, front = db.min.z, d = db.size.z, w = db.size.x;

            var monitor = Cartoon("CRT_Monitor", ws, new Vector3(-w * 0.05f, top, db.center.z + d * 0.12f), 180f + Jitter(4f), false);
            Cartoon("Keyboard", ws, new Vector3(-w * 0.05f, top, front + d * 0.2f), 180f + Jitter(5f), false);
            Cartoon("Mouse", ws, new Vector3(w * 0.2f, top, front + d * 0.2f), 180f + Jitter(15f), false);
            var tower = Cartoon("Computer_Tower", ws, Vector3.zero, 180f, true);
            var tb = WorldBounds(tower);
            tower.transform.position = new Vector3(db.max.x + tb.size.x * 0.5f + 0.05f, 0, db.center.z);
            var lamp = Cartoon("Desk_Lamp", ws, new Vector3(db.min.x + 0.18f, top, db.center.z + d * 0.2f), 150f, false);
            Cartoon("Desk_Phone", ws, new Vector3(db.max.x - 0.2f, top, db.center.z + d * 0.15f), 200f, false);
            if (rng.NextDouble() < 0.7) Cartoon("Mug", ws, new Vector3(w * 0.32f, top, front + d * 0.3f), Jitter(180f), false);
            Cartoon("Paper_Stack", ws, new Vector3(db.min.x + 0.22f, top, front + d * 0.28f), 180f + Jitter(20f), false);
            Cartoon("Office_Chair_Blue", ws, new Vector3(Jitter(0.12f), 0, front - 0.38f), Jitter(25f), true);
            Cartoon("Trash_Bin", ws, new Vector3(db.min.x - 0.25f, 0, front + 0.15f), Jitter(180f), true);

            if (lampOn && lamp != null)
            {
                var lb = WorldBounds(lamp);
                AddLight("DeskLampLight", ws, new Vector3(lb.center.x, lb.max.y - 0.05f, lb.center.z - 0.08f),
                         LightType.Point, new Color(1f, 0.8f, 0.55f), 0.9f, 2.5f, false);
            }

            if (screen >= 0 && monitor != null)
            {
                var mb = WorldBounds(monitor);
                var glow = screen == 0 ? new Color(0.45f, 0.75f, 1f) : new Color(0.55f, 1f, 0.7f);
                var scr = GameObject.CreatePrimitive(PrimitiveType.Cube);
                scr.name = "ScreenGlow";
                Object.DestroyImmediate(scr.GetComponent<Collider>());
                scr.transform.SetParent(ws, false);
                scr.transform.position = new Vector3(mb.center.x, mb.min.y + mb.size.y * 0.56f, mb.min.z - 0.004f);
                scr.transform.localScale = new Vector3(mb.size.x * 0.6f, mb.size.y * 0.46f, 0.004f);
                var r = scr.GetComponent<MeshRenderer>();
                r.sharedMaterial = Mat(screen == 0 ? "Screen_Blue" : "Screen_Green", null, glow * 0.5f, 0.9f, glow * 1.1f);
                r.shadowCastingMode = ShadowCastingMode.Off;
            }

            ws.SetPositionAndRotation(pos, Quaternion.Euler(0, yaw, 0));
            ws.SetParent(parent, true);
        }

        // ------------------------------------------------------------------ corridor

        static void BuildCorridor(Transform world)
        {
            var root = new GameObject("Corridor").transform;
            root.SetParent(world, false);

            var floor = Mat("Corridor_Carpet", Kenney + "carpet_red.png", Color.white, 0.05f);
            var wall = Mat("Corridor_Wall", Kenney + "wall_blue_stripes_panel.png", Color.white, 0.1f);
            var ceil = Mat("Corridor_Ceiling", Kenney + "ceiling_medium.png", Color.white, 0.05f);
            Vector2 wallTile = new Vector2(1.3f, CorridorH);
            float zEnd = CorridorEndZ;

            // The corridor stops at z = 21; the wall at its end is the next loop's office south wall.
            Box("Floor", root, new Vector3(-1.2f, -0.1f, 5.2f), new Vector3(1.2f, 0f, zEnd), floor, new Vector2(1f, 1f), 3f);
            Box("Ceiling", root, new Vector3(-1.2f, CorridorH, 5.2f), new Vector3(1.2f, CorridorH + 0.1f, zEnd), ceil, new Vector2(1f, 1f), 3f);
            Box("Wall_L", root, new Vector3(-1.2f, 0, 5.2f), new Vector3(-1f, CorridorH, zEnd), wall, wallTile, 3f);
            Box("Wall_R", root, new Vector3(1f, 0, 5.2f), new Vector3(1.2f, CorridorH, zEnd), wall, wallTile, 3f);

            var lights = new GameObject("CeilingLights").transform;
            lights.SetParent(root, false);
            for (float lz = 7f; lz < zEnd; lz += 3.5f)
                CeilingLight(lights, new Vector3(0, CorridorH, lz), 0.8f, 0.9f, 5f, medium: true);

            // Some clutter left in the corridor.
            var props = new GameObject("Props").transform;
            props.SetParent(root, false);
            var bigBox = Warehouse("Box_Large", props, new Vector3(0.6f, 0, 9.4f), 12f, true);
            if (bigBox != null)
            {
                var bb = WorldBounds(bigBox);
                Warehouse("Box_Small", props, new Vector3(bb.center.x - 0.05f, bb.max.y, bb.center.z), -20f, true);
            }
            Warehouse("Box_Medium", props, new Vector3(0.62f, 0, 10.3f), -8f, true);
            Cartoon("Trash_Bin", props, new Vector3(-0.75f, 0, 12.6f), 30f, true);
            Cartoon("Plant_Tall", props, new Vector3(-0.72f, 0, 6.0f), 0f, true);
            Warehouse("Box_Medium", props, new Vector3(-0.6f, 0, 16.2f), 40f, true);
            Warehouse("Traffic_Cone", props, new Vector3(0.7f, 0, 19.8f), 0f, true);

            // Big glowing EXIT sign above the door.
            ExitSign(root, new Vector3(0f, 2.43f, EndWallFront - 0.034f));
        }

        // ------------------------------------------------------------------ exit door + ground

        static ExitDoor BuildExitDoor(Transform parent)
        {
            float z = EndWallFront;
            var hinge = DoorPanel(parent, "ExitDoor", new Vector3(-DoorPanelW * 0.5f, 0f, CorridorEndZ + 0.1f));

            var frame = Mat("DoorFrame", null, new Color(0.12f, 0.12f, 0.13f), 0.5f);
            Box("DoorFrame_L", parent, new Vector3(-0.62f, 0, z - 0.03f), new Vector3(-0.55f, 2.25f, z), frame, Vector2.one, 99f);
            Box("DoorFrame_R", parent, new Vector3(0.55f, 0, z - 0.03f), new Vector3(0.62f, 2.25f, z), frame, Vector2.one, 99f);
            Box("DoorFrame_T", parent, new Vector3(-0.62f, 2.2f, z - 0.03f), new Vector3(0.62f, 2.27f, z), frame, Vector2.one, 99f);

            var door = hinge.gameObject.AddComponent<ExitDoor>();
            door.width = DoorPanelW;
            return door;
        }

        /// <summary>A hinged door: the returned transform is the hinge (left edge); the panel hangs off it to +X.</summary>
        static Transform DoorPanel(Transform parent, string name, Vector3 hingePos)
        {
            var hinge = new GameObject(name).transform;
            hinge.SetParent(parent, false);
            hinge.position = hingePos;

            var panel = new GameObject("DoorPanel");
            panel.transform.SetParent(hinge, false);
            // Slightly bigger than the 1.1 x 2.2 doorway so its edges tuck into the wall (no gaps).
            var size = new Vector3(DoorPanelW, DoorPanelH, 0.06f);
            panel.transform.localPosition = new Vector3(DoorPanelW * 0.5f, DoorPanelH * 0.5f + 0.001f, 0f);
            panel.AddComponent<MeshFilter>().sharedMesh = DoorMesh(size);
            panel.AddComponent<MeshRenderer>().sharedMaterial =
                Mat("ExitDoor", Kenney + "door_emergency_exit_sign.png", Color.white, 0.25f);
            panel.AddComponent<BoxCollider>().size = size;
            return hinge;
        }

        /// <summary>The wall at the end of the corridor, with the exit doorway in it.</summary>
        static void BuildEndCap(Transform parent)
        {
            var wall = Mat("Corridor_Wall", Kenney + "wall_blue_stripes_panel.png", Color.white, 0.1f);
            Vector2 wallTile = new Vector2(1.3f, CorridorH);
            float z0 = EndWallFront, z1 = CorridorEndZ;
            Box("EndCap_L", parent, new Vector3(-1.2f, 0, z0), new Vector3(-0.55f, CorridorH + 0.1f, z1), wall, wallTile, 3f);
            Box("EndCap_R", parent, new Vector3(0.55f, 0, z0), new Vector3(1.2f, CorridorH + 0.1f, z1), wall, wallTile, 3f);
            Box("EndCap_Top", parent, new Vector3(-0.55f, 2.2f, z0), new Vector3(0.55f, CorridorH + 0.1f, z1), wall, wallTile, 3f);
        }

        static void BuildGround(Transform world)
        {
            // Grass outside the windows. Its texture repeats exactly once per level copy so the loop is invisible.
            var ground = Mat("Ground", Kenney + "carpet_green.png", new Color(0.55f, 0.85f, 0.45f), 0.05f);
            float tile = ModuleLength / 16f;
            Box("Ground", world, new Vector3(-40f, -0.4f, -ModuleLength * 2.5f), new Vector3(40f, -0.02f, ModuleLength * 2.5f),
                ground, new Vector2(tile, tile), 12f);
        }

        // ------------------------------------------------------------------ player

        static Transform BuildPlayer()
        {
            var player = new GameObject("Player");
            player.transform.position = new Vector3(-4.6f, 0.05f, -4.2f);
            player.transform.rotation = Quaternion.Euler(0, 38f, 0);
            var cc = player.AddComponent<CharacterController>();
            cc.height = 1.55f;
            cc.radius = 0.28f;
            cc.center = new Vector3(0, cc.height * 0.5f, 0);
            cc.stepOffset = 0.3f;
            cc.slopeLimit = 50f;
            cc.skinWidth = 0.03f;

            var pivot = new GameObject("PlayerCamera");
            pivot.tag = "MainCamera";
            pivot.transform.SetParent(player.transform, false);
            pivot.transform.localPosition = new Vector3(0, EyeHeight, 0);
            var cam = pivot.AddComponent<Camera>();
            ConfigureCamera(cam);
            pivot.AddComponent<AudioListener>();

            var fpc = player.AddComponent<FirstPersonController>();
            fpc.cameraPivot = pivot.transform;
            return player.transform;
        }

        internal static void ConfigureCamera(Camera cam)
        {
            cam.clearFlags = CameraClearFlags.Skybox;
            cam.backgroundColor = SkyColor;
            cam.nearClipPlane = 0.03f;
            cam.farClipPlane = 200f;
            cam.fieldOfView = 72f;
            var data = cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
        }

        static void BuildPostProcessing()
        {
            string path = GenDir + "/OfficeVolumeProfile.asset";
            AssetDatabase.DeleteAsset(path);
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, path);

            // Gentle, punchy "cartoon" grade: soft glow on lights, richer colours, a hint of vignette.
            var bloom = profile.Add<Bloom>(true);
            bloom.threshold.value = 1.0f;
            bloom.intensity.value = 0.45f;
            bloom.scatter.value = 0.6f;
            var vignette = profile.Add<Vignette>(true);
            vignette.intensity.value = 0.15f;
            vignette.smoothness.value = 0.5f;
            var color = profile.Add<ColorAdjustments>(true);
            color.postExposure.value = 0.15f;
            color.contrast.value = 8f;
            color.saturation.value = 22f;
            var smh = profile.Add<ShadowsMidtonesHighlights>(true);
            smh.shadows.value = new Vector4(0.95f, 0.97f, 1.08f, 0.04f);   // slightly cool, lifted shadows
            smh.highlights.value = new Vector4(1.05f, 1.0f, 0.94f, 0f);    // warm highlights
            var tone = profile.Add<Tonemapping>(true);
            tone.mode.value = TonemappingMode.Neutral;
            foreach (var c in profile.components) AssetDatabase.AddObjectToAsset(c, profile);
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();

            var go = new GameObject("PostProcessing");
            var vol = go.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.sharedProfile = profile;
        }

        // ------------------------------------------------------------------ helpers: props

        static GameObject Cartoon(string name, Transform parent, Vector3 pos, float facing, bool collider) =>
            Spawn(OfficePack + "Individual/" + name + "/" + name + ".fbx", parent, pos, facing, cartoonScale, CartoonFront, collider, officeAtlas, null);

        static GameObject Warehouse(string name, Transform parent, Vector3 pos, float facing, bool collider) =>
            Spawn(WarehousePack + "Individual/" + name + "/" + name + ".fbx", parent, pos, facing, cartoonScale, CartoonFront, collider, warehouseAtlas, null);

        internal static float ComputeCartoonScale()
        {
            // The README says the desk is 1.5 m wide. Measure it so the import scale doesn't matter.
            var b = Measure(OfficePack + "Individual/Desk/Desk.fbx");
            float w = Mathf.Max(b.size.x, b.size.z);
            return w > 0.0001f ? 1.5f / w : 1f;
        }

        internal static float FitScale(string path, float width = 0f, float height = 0f)
        {
            var b = Measure(path);
            if (height > 0f && b.size.y > 0.0001f) return height / b.size.y;
            float w = Mathf.Max(b.size.x, b.size.z);
            return w > 0.0001f ? width / w : 1f;
        }

        static Bounds Measure(string path)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null) return new Bounds(Vector3.zero, Vector3.one);
            var inst = Object.Instantiate(prefab);
            inst.transform.position = Vector3.zero;
            var b = WorldBounds(inst);
            Object.DestroyImmediate(inst);
            return b;
        }

        /// <summary>
        /// Instantiates a model inside a holder whose origin is the model's bottom-centre,
        /// so pivots don't matter. "facing" is the yaw (0 = +Z) the model's front should point.
        /// </summary>
        internal static GameObject Spawn(string path, Transform parent, Vector3 pos, float facing, float scale, float frontOffset,
                                bool collider, Material forceMat, string fallbackTexDir)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null)
            {
                Debug.LogWarning("[Find The Exit] Missing model: " + path);
                return null;
            }

            var holder = new GameObject(prefab.name);
            var inst = Object.Instantiate(prefab);
            inst.name = prefab.name + "_Model";
            foreach (var c in inst.GetComponentsInChildren<Camera>(true)) Object.DestroyImmediate(c);
            foreach (var l in inst.GetComponentsInChildren<Light>(true)) Object.DestroyImmediate(l);
            foreach (var a in inst.GetComponentsInChildren<Animator>(true)) a.applyRootMotion = false;

            inst.transform.SetParent(holder.transform, false);
            inst.transform.localScale = Vector3.Scale(prefab.transform.localScale, Vector3.one * scale);
            FixMaterials(inst, forceMat, fallbackTexDir);

            var b = WorldBounds(inst);
            inst.transform.position -= new Vector3(b.center.x, b.min.y, b.center.z);
            if (collider)
            {
                var bc = holder.AddComponent<BoxCollider>();
                bc.center = new Vector3(0, b.size.y * 0.5f, 0);
                bc.size = b.size;
            }

            holder.transform.SetParent(parent, false);
            holder.transform.position = pos;
            holder.transform.rotation = Quaternion.Euler(0, facing + frontOffset, 0);
            return holder;
        }

        static void FixMaterials(GameObject inst, Material forceMat, string fallbackTexDir)
        {
            foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                    mats[i] = forceMat != null ? forceMat : ConvertMaterial(mats[i], fallbackTexDir);
                r.sharedMaterials = mats;
                r.shadowCastingMode = ShadowCastingMode.On;
            }
        }

        static Material ConvertMaterial(Material m, string fallbackTexDir)
        {
            bool isUrp = m != null && m.shader != null && m.shader.name.StartsWith("Universal Render Pipeline");
            // Shader Graph materials made for URP (e.g. the pipes pack's LitShader_RMAOv1) work as they are.
            if (m != null && m.shader != null && m.shader.isSupported && m.shader.name.StartsWith("Shader Graphs/")) return m;
            Texture tex = m != null ? m.mainTexture : null;
            if (tex == null && m != null)
                foreach (var slot in new[] { "_BaseMap", "_MainTex", "_ColorTexture", "_BaseColorMap", "_Albedo", "_AlbedoMap" })
                    if (m.HasProperty(slot) && m.GetTexture(slot) != null) { tex = m.GetTexture(slot); break; }
            if (isUrp && tex != null) return m;

            string texPath = null;
            if (tex == null && fallbackTexDir != null)
            {
                string lower = m != null ? m.name.ToLower() : "";
                bool face = lower.Contains("face") || lower.Contains("cara"); // "cara" = face (Spanish-named materials)
                texPath = fallbackTexDir + (face && File.Exists(fallbackTexDir + "face normal.png") ? "face normal.png" : "texture.png");
                if (!File.Exists(texPath)) texPath = null;
            }
            Color col = Color.white;
            if (texPath == null && tex == null && m != null)
                col = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : m.HasProperty("_Color") ? m.color : Color.white;

            string pack = fallbackTexDir != null ? Path.GetFileName(fallbackTexDir.TrimEnd('/')).Replace(' ', '_') : "misc";
            string key = "Conv_" + pack + "_" + (m != null ? m.name : "none").Replace(' ', '_');
            var mat = Mat(key, texPath, col, 0.15f);
            if (tex != null) { mat.SetTexture("_BaseMap", tex); mat.mainTexture = tex; }
            return mat;
        }

        internal static Bounds WorldBounds(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>(true);
            if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.zero);
            var b = rs[0].bounds;
            for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
            return b;
        }

        static void SnapToWallMinZ(GameObject go, float wallZ)
        {
            if (go == null) return;
            var b = WorldBounds(go);
            go.transform.position += new Vector3(0, 0, wallZ + 0.005f - b.min.z);
        }

        static float Jitter(float amount) => ((float)rng.NextDouble() * 2f - 1f) * amount;

        // ------------------------------------------------------------------ helpers: geometry + lights

        /// <summary>Axis-aligned box from min/max corners, split into chunks (helps URP's per-object light limit).
        /// UVs are world-space / tile so textures line up across pieces.</summary>
        internal static GameObject Box(string name, Transform parent, Vector3 min, Vector3 max, Material mat, Vector2 tile, float chunk)
        {
            var size = max - min;
            int nx = Mathf.Max(1, Mathf.CeilToInt(size.x / chunk - 0.001f));
            int nz = Mathf.Max(1, Mathf.CeilToInt(size.z / chunk - 0.001f));
            GameObject first = null;
            Transform container = parent;
            if (nx * nz > 1)
            {
                container = new GameObject(name).transform;
                container.SetParent(parent, false);
            }
            for (int ix = 0; ix < nx; ix++)
            for (int iz = 0; iz < nz; iz++)
            {
                var cmin = new Vector3(min.x + size.x * ix / nx, min.y, min.z + size.z * iz / nz);
                var cmax = new Vector3(min.x + size.x * (ix + 1) / nx, max.y, min.z + size.z * (iz + 1) / nz);
                var go = new GameObject(nx * nz > 1 ? name + "_" + ix + "_" + iz : name);
                go.transform.SetParent(container, false);
                var center = (cmin + cmax) * 0.5f;
                go.transform.position = center;
                go.AddComponent<MeshFilter>().sharedMesh = BoxMesh(cmax - cmin, center, tile);
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                go.AddComponent<BoxCollider>().size = cmax - cmin;
                GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
                if (first == null) first = go;
            }
            return container != parent ? container.gameObject : first;
        }

        static Mesh BoxMesh(Vector3 size, Vector3 worldCenter, Vector2 tile)
        {
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            Vector3 h = size * 0.5f;
            Vector3[] axes = { Vector3.right, Vector3.up, Vector3.forward };

            for (int a = 0; a < 3; a++)
            for (int s = -1; s <= 1; s += 2)
            {
                Vector3 n = axes[a] * s;
                Vector3 u = axes[(a + 1) % 3], v = axes[(a + 2) % 3];
                int start = verts.Count;
                Vector2[] corners = { new Vector2(-1, -1), new Vector2(1, -1), new Vector2(1, 1), new Vector2(-1, 1) };
                foreach (var c in corners)
                {
                    Vector3 p = Vector3.Scale(n, h) + Vector3.Scale(u * c.x, h) + Vector3.Scale(v * c.y, h);
                    verts.Add(p);
                    norms.Add(n);
                    Vector3 w = p + worldCenter;
                    Vector2 uv;
                    if (a == 0) uv = new Vector2(w.z / tile.x, w.y / tile.y);       // walls facing X
                    else if (a == 2) uv = new Vector2(w.x / tile.x, w.y / tile.y);  // walls facing Z
                    else uv = new Vector2(w.x / tile.x, w.z / tile.y);              // floors/ceilings
                    uvs.Add(uv);
                }
                int[] order = { 0, 1, 2, 0, 2, 3 };
                Vector3 cross = Vector3.Cross(verts[start + 1] - verts[start], verts[start + 2] - verts[start]);
                if (Vector3.Dot(cross, n) < 0) order = new[] { 0, 2, 1, 0, 3, 2 };
                foreach (int o in order) tris.Add(start + o);
            }

            var mesh = new Mesh { name = "Box" };
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            return mesh;
        }

        /// <summary>A door-shaped box whose front (-Z) and back (+Z) faces both show the whole texture the right way
        /// round when you look at them. The thin edges use a narrow strip from the texture's border.</summary>
        internal static Mesh DoorMesh(Vector3 size)
        {
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            Vector3 h = size * 0.5f;
            Vector3[] axes = { Vector3.right, Vector3.up, Vector3.forward };

            for (int a = 0; a < 3; a++)
            for (int s = -1; s <= 1; s += 2)
            {
                Vector3 n = axes[a] * s;
                Vector3 u = axes[(a + 1) % 3], v = axes[(a + 2) % 3];
                int start = verts.Count;
                Vector2[] corners = { new Vector2(-1, -1), new Vector2(1, -1), new Vector2(1, 1), new Vector2(-1, 1) };
                foreach (var c in corners)
                {
                    Vector3 p = Vector3.Scale(n, h) + Vector3.Scale(u * c.x, h) + Vector3.Scale(v * c.y, h);
                    verts.Add(p);
                    norms.Add(n);
                    float fx = (p.x + h.x) / size.x, fy = (p.y + h.y) / size.y;
                    if (a == 2) uvs.Add(new Vector2(s < 0 ? fx : 1f - fx, fy)); // front / back
                    else uvs.Add(new Vector2(0.02f, a == 0 ? fy : 0.5f));        // edges
                }
                int[] order = { 0, 1, 2, 0, 2, 3 };
                Vector3 cross = Vector3.Cross(verts[start + 1] - verts[start], verts[start + 2] - verts[start]);
                if (Vector3.Dot(cross, n) < 0) order = new[] { 0, 2, 1, 0, 3, 2 };
                foreach (int o in order) tris.Add(start + o);
            }

            var mesh = new Mesh { name = "Door" };
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            return mesh;
        }

        internal static Light AddLight(string name, Transform parent, Vector3 worldPos, LightType type, Color color, float intensity, float range, bool shadows)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = worldPos;
            var l = go.AddComponent<Light>();
            l.type = type;
            l.color = color;
            l.intensity = intensity;
            l.range = range;
            l.shadows = shadows ? LightShadows.Soft : LightShadows.None;
            l.shadowBias = 0.05f;
            return l;
        }

        static void CeilingLight(Transform parent, Vector3 ceilingPos, float size, float intensity, float range, bool medium = false)
        {
            string onTex = Kenney + (medium ? "ceiling_medium_light_on.png" : "ceiling_large_light_on.png");
            var onMat = Mat(medium ? "Panel_Med_On" : "Panel_On", onTex, Color.white, 0.3f, FluoroColor * 1.4f, true);

            var panel = GameObject.CreatePrimitive(PrimitiveType.Cube);
            panel.name = "LightPanel";
            Object.DestroyImmediate(panel.GetComponent<Collider>());
            panel.transform.SetParent(parent, false);
            panel.transform.position = ceilingPos - new Vector3(0, 0.02f, 0);
            panel.transform.localScale = new Vector3(size, 0.04f, size);
            var r = panel.GetComponent<MeshRenderer>();
            r.sharedMaterial = onMat;
            r.shadowCastingMode = ShadowCastingMode.Off;

            AddLight("CeilingLight", parent, ceilingPos - new Vector3(0, 0.3f, 0), LightType.Point, FluoroColor, intensity, range, false);
        }

        static void ExitSign(Transform parent, Vector3 pos)
        {
            var tex = ExitTexture();
            var mat = Mat("ExitSign", null, Color.white, 0.6f, new Color(0.25f, 1f, 0.4f) * 1.8f);
            mat.SetTexture("_BaseMap", tex);
            mat.SetTexture("_EmissionMap", tex);
            mat.mainTexture = tex;
            FlipX(mat);

            var sign = GameObject.CreatePrimitive(PrimitiveType.Cube);
            sign.name = "ExitSign";
            Object.DestroyImmediate(sign.GetComponent<Collider>());
            sign.transform.SetParent(parent, false);
            sign.transform.position = pos;
            sign.transform.localScale = new Vector3(0.72f, 0.26f, 0.06f);
            var r = sign.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            AddLight("ExitSignGlow", parent, pos + new Vector3(0, -0.1f, -0.35f), LightType.Point, new Color(0.35f, 1f, 0.5f), 0.6f, 2.5f, false);
        }

        // ------------------------------------------------------------------ helpers: assets

        internal static Material Mat(string name, string texPath, Color color, float smoothness, Color? emission = null, bool emissionUsesTexture = false)
        {
            if (matCache.TryGetValue(name, out var cached)) return cached;
            string path = MatDir + "/" + name + ".mat";
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.shader = shader;
            var tex = texPath != null ? AssetDatabase.LoadAssetAtPath<Texture2D>(texPath) : null;
            if (texPath != null && tex == null) Debug.LogWarning("[Find The Exit] Missing texture: " + texPath);
            mat.SetTexture("_BaseMap", tex);
            mat.mainTexture = tex;
            mat.SetTextureScale("_BaseMap", Vector2.one);
            mat.SetTextureOffset("_BaseMap", Vector2.zero);
            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_Smoothness", smoothness);
            mat.SetFloat("_Metallic", 0f);
            if (emission.HasValue)
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", emission.Value);
                mat.SetTexture("_EmissionMap", emissionUsesTexture ? tex : null);
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            else
            {
                mat.DisableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", Color.black);
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
            }
            EditorUtility.SetDirty(mat);
            matCache[name] = mat;
            return mat;
        }

        /// <summary>A cube's -Z face shows its texture rotated 180°; undo that so text reads correctly from that side.</summary>
        static void FlipX(Material mat)
        {
            mat.SetTextureScale("_BaseMap", new Vector2(-1f, -1f));
            mat.SetTextureOffset("_BaseMap", new Vector2(1f, 1f));
            EditorUtility.SetDirty(mat);
        }

        static void PrepareTextures()
        {
            string[] used =
            {
                "carpet_green", "carpet_red", "wall_yellow_pattern_panel", "wall_blue_stripes_panel", "ceiling_large",
                "ceiling_medium", "ceiling_large_light_on", "ceiling_large_light_off", "ceiling_medium_light_on",
                "ceiling_medium_light_off", "door_emergency_exit_sign", "metal_structure", "wall_concrete"
            };
            foreach (var n in used)
            {
                var ti = AssetImporter.GetAtPath(Kenney + n + ".png") as TextureImporter;
                if (ti == null) continue;
                if (ti.filterMode == FilterMode.Point && ti.wrapMode == TextureWrapMode.Repeat) continue;
                ti.filterMode = FilterMode.Point;
                ti.wrapMode = TextureWrapMode.Repeat;
                ti.mipmapEnabled = true;
                ti.SaveAndReimport();
            }
        }

        static Texture2D ExitTexture()
        {
            string path = GenDir + "/ExitSign.png";
            if (!File.Exists(path))
            {
                string[][] glyphs =
                {
                    new[] { "11111", "10000", "10000", "11110", "10000", "10000", "11111" }, // E
                    new[] { "10001", "10001", "01010", "00100", "01010", "10001", "10001" }, // X
                    new[] { "11111", "00100", "00100", "00100", "00100", "00100", "11111" }, // I
                    new[] { "11111", "00100", "00100", "00100", "00100", "00100", "00100" }, // T
                };
                const int W = 32, H = 13;
                var tex = new Texture2D(W, H, TextureFormat.RGBA32, false);
                var bg = new Color32(8, 30, 14, 255);
                var fg = new Color32(170, 255, 190, 255);
                var px = new Color32[W * H];
                for (int i = 0; i < px.Length; i++) px[i] = bg;
                for (int g = 0; g < 4; g++)
                for (int row = 0; row < 7; row++)
                for (int col = 0; col < 5; col++)
                {
                    if (glyphs[g][row][col] != '1') continue;
                    int x = 3 + g * 7 + col, y = H - 4 - row;
                    px[y * W + x] = fg;
                }
                // thin border
                for (int x = 0; x < W; x++) { px[x] = fg; px[(H - 1) * W + x] = fg; }
                for (int y = 0; y < H; y++) { px[y * W] = fg; px[y * W + W - 1] = fg; }
                tex.SetPixels32(px);
                File.WriteAllBytes(path, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(path);
                var ti = (TextureImporter)AssetImporter.GetAtPath(path);
                ti.filterMode = FilterMode.Point;
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.mipmapEnabled = false;
                ti.textureCompression = TextureImporterCompression.Uncompressed;
                ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        static void AddSceneToBuildSettings()
        {
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            scenes.RemoveAll(s => s.path == ScenePath);
            scenes.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        // ------------------------------------------------------------------ batch-mode preview renders

        /// <summary>Used from the command line to build the scene and save preview screenshots.
        /// Unity.exe -batchmode -projectPath ... -executeMethod FindTheExit.EditorTools.OfficeSceneBuilder.CaptureForCI -captureDir DIR</summary>
        public static void CaptureForCI()
        {
            string outDir = null;
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++) if (args[i] == "-captureDir") outDir = args[i + 1];
            if (outDir == null) outDir = Path.Combine(Application.dataPath, "../Captures");
            Directory.CreateDirectory(outDir);

            try
            {
                Build(false);
                LevelLoopSetup.CaptureViews(outDir);
                EditorApplication.Exit(0);
            }
            catch (System.Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }
    }
}
