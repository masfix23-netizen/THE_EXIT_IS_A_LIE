using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FindTheExit.EditorTools
{
    /// <summary>
    /// Builds the conference room. Two loops after the player unlocks the abandoned department's door, a door
    /// appears in the starting office's north wall (plain wall before that). Behind it, the room from the sketch
    /// (turned round so the door is at the near end):
    ///
    ///     ┌─────────────────────────────────────────┐
    ///     │ plant   o  o  o  o  o  o       cabinet  │
    ///  [w]│     o (      table        ) o           │[TV]
    ///     │         o  o  o  o  o  o                │
    ///     └──╡door╞─────────────────────────────────┘
    ///          (starting office below)
    ///
    /// Menu: Find The Exit > Build Conference Room. Runs by itself once per layout version.
    /// </summary>
    [InitializeOnLoad]
    public static class ConferenceRoomBuilder
    {
        public const string RootName = "Conference Room";
        const string HiddenTag = " (hidden - cut by conference room door)";
        const int LayoutVersion = 2;
        const int LoopsAfterUnlock = 2;

        const string Liminal = "Assets/Art Packs/Kenney/Retro Textures Liminal/PNG/";
        const string VnbDir = "Assets/Art Packs/VNB Office Set/Prefabs/";
        const float VnbScale = 0.85f;

        const float RoomLength = 8f, RoomWidth = 4.6f, Wall = 0.2f;
        const float OpeningW = 1.1f, OpeningH = 2.2f;
        const float TableLength = 5.6f, TableWidth = 1.3f, TableTop = 0.76f;

        static string AutoKey => "FindTheExit.ConferenceRoomBuilt.v" + LayoutVersion + ":" + Application.dataPath;
        static System.Random rng;
        static int waits;

        static ConferenceRoomBuilder()
        {
            if (Application.isBatchMode) return;
            if (!AutoBuildSwitch.Enabled) return;
            EditorApplication.delayCall += AutoBuildOnce;
            EditorApplication.playModeStateChanged += s => { if (s == PlayModeStateChange.EnteredEditMode) EditorApplication.delayCall += AutoBuildOnce; };
        }

        [MenuItem("Find The Exit/Build Conference Room (rebuilds it)")]
        public static void BuildMenu()
        {
            string result = Build(SceneManager.GetActiveScene());
            EditorUtility.DisplayDialog("Find The Exit", result, "OK");
        }

        static void AutoBuildOnce()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                EditorApplication.delayCall += AutoBuildOnce;
                return;
            }
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorPrefs.GetBool(AutoKey, false)) return;
            // Let the other rooms build first.
            if ((MaintenanceRoomBuilder.AutoBuildPending || AbandonedOfficeBuilder.AutoBuildPending) && waits++ < 60)
            {
                EditorApplication.delayCall += AutoBuildOnce;
                return;
            }
            var scene = SceneManager.GetActiveScene();
            var loop = FindLoop(scene);
            if (loop == null || loop.level == null) return;
            EditorPrefs.SetBool(AutoKey, true);
            string result = Build(scene);
            Debug.Log("[Find The Exit] " + result);
            EditorUtility.DisplayDialog("Find The Exit", result, "OK");
        }

        // ------------------------------------------------------------------ build

        public static string Build(Scene scene)
        {
            var loop = FindLoop(scene);
            if (loop == null || loop.level == null) return "Couldn't find the level. Run Find The Exit > Set Up Loop first.";
            var level = loop.level;
            rng = new System.Random(2207);

            Undo.SetCurrentGroupName("Build Conference Room");
            int undoGroup = Undo.GetCurrentGroup();
            Remove(level);

            var office = level.Find("Office");
            if (office == null) return "Couldn't find \"Office\" in the level.";

            // --- 1. the office's north wall, its height, and the corridor beside it
            var walls = office.GetComponentsInChildren<MeshFilter>(true)
                .Where(mf => mf.gameObject.activeInHierarchy && LevelLoopSetup.IsBoxWall(mf))
                .Select(mf => (mf, b: LevelLoopSetup.WorldBounds(mf.gameObject)))
                .Where(w => w.b.size.y >= 2.2f && w.b.size.z < 0.4f && w.b.size.x > 1f)
                .ToList();
            if (walls.Count == 0) return "Couldn't find the office's north wall.";
            float northMost = walls.Max(w => w.b.center.z);
            var north = walls.Where(w => w.b.center.z > northMost - 0.3f).ToList();
            float wallInner = north.Min(w => w.b.min.z), wallOuter = north.Max(w => w.b.max.z);
            float officeEast = walls.Max(w => w.b.max.x);

            var ceiling = office.Find("Ceiling");
            float H = ceiling != null ? LevelLoopSetup.WorldBounds(ceiling.gameObject).min.y : 3f;

            var corridor = level.Find("Corridor");
            float corridorEast = corridor != null ? LevelLoopSetup.WorldBounds(corridor.gameObject).max.x : wallOuter;

            // --- 2. the room: north of the office, just east of the corridor
            float x0 = corridorEast + 0.05f + Wall, x1 = x0 + RoomLength;     // inside faces, west and east
            float z0 = wallOuter + Wall, z1 = z0 + RoomWidth;                // inside faces, south and north

            // --- 3. a stretch of the north wall for the door, near the room's west end, with nothing in front of it
            // Anything standing in the scene (furniture, things you've added yourself), except the loop copy.
            var blockers = scene.GetRootGameObjects()
                .SelectMany(g => g.GetComponentsInChildren<Renderer>())
                .Where(r => r.GetComponentInParent<LevelLoopCopy>() == null)
                .Select(r => r.bounds).ToList();
            MeshFilter wallMf = null;
            Bounds wb = default;
            float doorX = 0f;
            for (float x = x0 + 0.9f; x < Mathf.Min(x1, officeEast) - 0.8f && wallMf == null; x += 0.25f)
            {
                foreach (var w in north)
                {
                    if (x - OpeningW * 0.5f - 0.2f < w.b.min.x || x + OpeningW * 0.5f + 0.2f > w.b.max.x) continue;
                    var clear = new Bounds(new Vector3(x, 1.1f, wallInner - 0.7f), new Vector3(OpeningW + 0.4f, 1.8f, 1.3f));
                    if (blockers.Any(b => b.Intersects(clear))) continue;
                    wallMf = w.mf; wb = w.b; doorX = x;
                    break;
                }
            }
            if (wallMf == null) return "Couldn't find a clear stretch of the office's north wall for the door " +
                                       "(something is standing in front of it).";

            var root = new GameObject(RootName).transform;
            root.SetParent(level, false);
            Transform Group(string name)
            {
                var t = new GameObject(name).transform;
                t.SetParent(root, false);
                return t;
            }
            var shell = Group("Shell");
            var doors = Group("Doors");
            var lights = Group("Lights");
            var furniture = Group("Furniture");
            var decor = Group("Decor");

            // --- 4. materials: a smarter room than the rest of the office
            PrepareTextures("carpet_red", "wall_blue_stripes_light_panel", "ceiling_large", "door_wood_light_ornate");
            var floorMat = OfficeSceneBuilder.Mat("Conf_Carpet", Liminal + "carpet_red.png", new Color(0.85f, 0.8f, 0.8f), 0.04f);
            var wallMat = OfficeSceneBuilder.Mat("Conf_Wall", Liminal + "wall_blue_stripes_light_panel.png", new Color(0.96f, 0.96f, 0.98f), 0.08f);
            var ceilMat = OfficeSceneBuilder.Mat("Conf_Ceiling", Liminal + "ceiling_large.png", Color.white, 0.05f);
            var doorMat = OfficeSceneBuilder.Mat("Conf_Door", Liminal + "door_wood_light_ornate.png", Color.white, 0.25f);
            var frameMat = OfficeSceneBuilder.Mat("DoorFrame", null, new Color(0.12f, 0.12f, 0.13f), 0.5f);
            var tableMat = OfficeSceneBuilder.Mat("Conf_TableTop", null, new Color(0.3f, 0.19f, 0.11f), 0.6f);
            var baseMat = OfficeSceneBuilder.Mat("Conf_TableBase", null, new Color(0.16f, 0.16f, 0.17f), 0.45f);
            Vector2 wallTile = new Vector2(1.5f, H), floorTile = new Vector2(1f, 1f);

            GameObject Box(Transform parent, string name, float ax, float bx, float ay, float by, float az, float bz, Material m, Vector2 tile) =>
                OfficeSceneBuilder.Box(name, parent, new Vector3(ax, ay, az), new Vector3(bx, by, bz), m, tile, 3f);

            // --- 5. the doorway: cut the office wall, a door like the EXIT door, and the switch between them
            var opening = new Bounds(new Vector3(doorX, OpeningH * 0.5f, wb.center.z), new Vector3(OpeningW, OpeningH, wb.size.z + 0.1f));
            var cutPieces = LevelLoopSetup.CutBox(wallMf, opening).ToList();
            foreach (var p in cutPieces) Undo.RegisterCreatedObjectUndo(p, "Cut conference room doorway");

            float hw = OpeningW * 0.5f, ft = 0.07f;
            var frame = new GameObject("Conference door - frame").transform;
            frame.SetParent(doors, false);
            Box(frame, "DoorFrame_L", doorX - hw - ft, doorX - hw, 0f, OpeningH + ft, wallInner - 0.03f, z0 + 0.03f, frameMat, Vector2.one);
            Box(frame, "DoorFrame_R", doorX + hw, doorX + hw + ft, 0f, OpeningH + ft, wallInner - 0.03f, z0 + 0.03f, frameMat, Vector2.one);
            Box(frame, "DoorFrame_T", doorX - hw - ft, doorX + hw + ft, OpeningH, OpeningH + ft, wallInner - 0.03f, z0 + 0.03f, frameMat, Vector2.one);
            var hinge = MaintenanceRoomBuilder.MakeDoor(doors, "Conference door", new Vector3(doorX, 0f, wb.center.z), Vector3.back, OpeningW, OpeningH, doorMat);
            var confDoor = hinge.gameObject.AddComponent<ExitDoor>();
            confDoor.width = OpeningW + 0.034f;
            confDoor.lockedUntilLever = true;

            Undo.RecordObject(wallMf.gameObject, "Hide cut wall");
            wallMf.gameObject.name += HiddenTag;
            wallMf.gameObject.SetActive(false);

            // --- 6. room shell (its own south wall sits right behind the office's north wall)
            Box(shell, "Room_Floor", x0 - Wall, x1 + Wall, -0.1f, 0f, wallOuter, z1 + Wall, floorMat, floorTile);
            Box(shell, "Room_Ceiling", x0 - Wall, x1 + Wall, H, H + 0.1f, wallOuter, z1 + Wall, ceilMat, new Vector2(1.5f, 1.5f));
            Box(shell, "Room_Wall_W", x0 - Wall, x0, 0f, H, wallOuter, z1 + Wall, wallMat, wallTile);
            Box(shell, "Room_Wall_E", x1, x1 + Wall, 0f, H, wallOuter, z1 + Wall, wallMat, wallTile);
            Box(shell, "Room_Wall_N", x0, x1, 0f, H, z1, z1 + Wall, wallMat, wallTile);
            Box(shell, "Room_Wall_S_L", x0, doorX - hw, 0f, H, wallOuter, z0, wallMat, wallTile);
            Box(shell, "Room_Wall_S_R", doorX + hw, x1, 0f, H, wallOuter, z0, wallMat, wallTile);
            Box(shell, "Room_Wall_S_Top", doorX - hw, doorX + hw, OpeningH, H, wallOuter, z0, wallMat, wallTile);

            // --- 7. lights: copies of the office's ceiling lights
            var revealed = new List<GameObject>(cutPieces) { frame.gameObject, hinge.gameObject };
            var officeLights = office.Find("CeilingLights");
            Transform panel = null, lamp = null;
            if (officeLights != null)
                foreach (Transform t in officeLights)
                {
                    if (panel == null && t.name.StartsWith("LightPanel")) panel = t;
                    if (lamp == null && t.GetComponent<Light>() != null) lamp = t;
                }
            float tableX = (x0 + x1) * 0.5f, tableZ = (z0 + z1) * 0.5f;
            foreach (float lx in new[] { tableX - TableLength * 0.28f, tableX + TableLength * 0.28f })
            {
                if (panel != null)
                {
                    var p = Object.Instantiate(panel.gameObject, lights);
                    p.name = "LightPanel";
                    p.transform.position = new Vector3(lx, H - 0.02f, tableZ);
                }
                if (lamp != null)
                {
                    var l = Object.Instantiate(lamp.gameObject, lights);
                    l.name = "CeilingLight";
                    l.transform.position = new Vector3(lx, H - 0.3f, tableZ);
                    revealed.Add(l);   // off until the door appears, so it can't shine through the office wall
                }
            }

            // --- 8. the long rounded table
            var table = new GameObject("Conference table").transform;
            table.SetParent(furniture, false);
            float r = TableWidth * 0.5f, straight = TableLength - TableWidth;
            Box(table, "Top", tableX - straight * 0.5f, tableX + straight * 0.5f, TableTop - 0.045f, TableTop, tableZ - r, tableZ + r, tableMat, Vector2.one);
            foreach (float end in new[] { -1f, 1f })
            {
                var cap = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                cap.name = "Top_End";
                Object.DestroyImmediate(cap.GetComponent<Collider>());
                cap.transform.SetParent(table, false);
                cap.transform.position = new Vector3(tableX + end * straight * 0.5f, TableTop - 0.0225f, tableZ);
                cap.transform.localScale = new Vector3(TableWidth, 0.0225f, TableWidth);
                cap.GetComponent<Renderer>().sharedMaterial = tableMat;
            }
            foreach (float end in new[] { -0.3f, 0.3f })
            {
                float px = tableX + end * straight;
                Box(table, "Pedestal", px - 0.35f, px + 0.35f, 0.05f, TableTop - 0.045f, tableZ - 0.22f, tableZ + 0.22f, baseMat, Vector2.one);
                Box(table, "Foot", px - 0.5f, px + 0.5f, 0f, 0.05f, tableZ - 0.42f, tableZ + 0.42f, baseMat, Vector2.one);
            }
            foreach (var c in table.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
            var tableCol = table.gameObject.AddComponent<BoxCollider>();
            tableCol.center = table.InverseTransformPoint(new Vector3(tableX, TableTop * 0.5f, tableZ));
            tableCol.size = new Vector3(TableLength, TableTop, TableWidth);

            // --- 9. chairs: six down each side and one at each end
            string[] chairs = { "Office/office_chair", "Office/office_chair", "Office/standard_office_chair_1" };
            for (int i = 0; i < 6; i++)
            {
                float cx = tableX - straight * 0.5f + straight * (i + 0.5f) / 6f;
                Vnb(chairs[rng.Next(chairs.Length)], furniture, new Vector3(cx + R(-0.06f, 0.06f), 0f, tableZ - r - 0.42f + R(-0.05f, 0.08f)), R(-10f, 10f));
                Vnb(chairs[rng.Next(chairs.Length)], furniture, new Vector3(cx + R(-0.06f, 0.06f), 0f, tableZ + r + 0.42f + R(-0.08f, 0.05f)), 180f + R(-10f, 10f));
            }
            Vnb("Office/office_chair", furniture, new Vector3(tableX - TableLength * 0.5f - 0.45f, 0f, tableZ), 90f);
            Vnb("Office/office_chair", furniture, new Vector3(tableX + TableLength * 0.5f + 0.45f, 0f, tableZ), -90f);

            // --- 10. on the table: a speakerphone in the middle, notepads, a few cups
            Vector3 OnTable(float along, float across) => new Vector3(tableX + along, TableTop + 0.001f, tableZ + across);
            Vnb("Office/phone", decor, OnTable(0f, 0f), R(0f, 360f), false);
            Vnb("Office/projector", decor, OnTable(-straight * 0.32f, 0.05f), 90f, false);
            foreach (float a in new[] { -1.4f, 0.1f, 1.6f })
            {
                Vnb("Office/notepad", decor, OnTable(a, -r + 0.25f), R(-15f, 15f), false);
                if (rng.NextDouble() < 0.6) Vnb("Food/coffee_cup", decor, OnTable(a + 0.3f, -r + 0.3f), R(0f, 360f), false);
            }
            Vnb("Office/notepad", decor, OnTable(0.9f, r - 0.25f), 180f + R(-15f, 15f), false);
            Vnb("Office/pen", decor, OnTable(0.75f, r - 0.3f), R(0f, 360f), false);

            // --- 11. on the walls and in the corners
            var tv = Vnb("Office/wall_tv", decor, new Vector3(x1 - 0.1f, 1.15f, tableZ), -90f, false);
            SnapX(tv, x1, -1f);
            var board = Vnb("Furniture/whiteboard_wall", decor, new Vector3(x0 + 0.1f, 0.85f, tableZ), 90f, false);
            SnapX(board, x0, 1f);
            var clock = Vnb("Office/clock", decor, new Vector3(tableX, 2.15f, z1 - 0.05f), 180f, false);
            SnapZ(clock, z1, -1f);
            var plant = Vnb("Deco/nature_deco_plant", decor, new Vector3(x0 + 0.45f, 0f, z1 - 0.45f), R(0f, 360f));
            var cabinet = Vnb("Furniture/file_cabinet_medium", decor, new Vector3(x1 - 0.5f, 0f, z1 - 0.35f), 180f);
            SnapZ(cabinet, z1, -1f);
            Vnb("Deco/trash_bin", decor, new Vector3(x1 - 0.35f, 0f, z0 + 0.35f), R(0f, 360f));
            Vnb("Deco/nature_deco_plant", decor, new Vector3(x1 - 0.45f, 0f, z0 + 0.9f), R(0f, 360f));

            // --- 12. the switch: plain wall until two loops after the abandoned department is unlocked
            var reveal = root.gameObject.AddComponent<LoopReveal>();
            reveal.afterKeyDoorUnlocked = true;
            reveal.firstLoop = LoopsAfterUnlock;
            reveal.before = new[] { wallMf.gameObject };
            reveal.from = revealed.ToArray();

            Undo.RegisterCreatedObjectUndo(root.gameObject, "Build Conference Room");
            Undo.CollapseUndoOperations(undoGroup);
            LevelLoopSetup.RefreshCopy(scene, true);
            EditorSceneManager.MarkSceneDirty(scene);

            return "Built the conference room!\n\n" +
                   "• A door appears in the starting office's north wall (\"" + wallMf.name.Replace(HiddenTag, "") + "\") " +
                   LoopsAfterUnlock + " loops after you unlock the abandoned department with the old key. Plain wall before that.\n" +
                   "• The door is locked until you pull the lever in the private rooms (behind the abandoned department's keypad door).\n" +
                   "• Behind it: the conference room from your sketch, with a long table, 14 chairs, a TV and a whiteboard " +
                   "(under \"" + RootName + "\" in the level).\n\n" +
                   "Press Ctrl+S to save the scene. Find The Exit > Build Conference Room rebuilds it.";
        }

        // ------------------------------------------------------------------ remove

        static void Remove(Transform level)
        {
            foreach (var t in level.GetComponentsInChildren<Transform>(true).ToList())
            {
                if (t == null || !t.name.EndsWith(HiddenTag)) continue;
                string original = t.name.Substring(0, t.name.Length - HiddenTag.Length);
                foreach (var suffix in new[] { " (left)", " (right)", " (top)", " (bottom)" })
                {
                    var piece = t.parent != null ? t.parent.Find(original + suffix) : null;
                    if (piece != null) Undo.DestroyObjectImmediate(piece.gameObject);
                }
                Undo.RecordObject(t.gameObject, "Restore wall");
                t.name = original;
                t.gameObject.SetActive(true);
            }
            var old = level.Find(RootName);
            if (old != null) Undo.DestroyObjectImmediate(old.gameObject);
        }

        // ------------------------------------------------------------------ helpers

        /// <summary>Places a VNB office model; their fronts face +Z, so `facing` is where the front should point.</summary>
        static GameObject Vnb(string name, Transform parent, Vector3 pos, float facing, bool collider = true)
        {
            var go = OfficeSceneBuilder.Spawn(VnbDir + name + ".prefab", parent, pos, facing, VnbScale, 0f, collider, null, null);
            if (go != null) go.name = name.Substring(name.LastIndexOf('/') + 1);
            return go;
        }

        static void SnapX(GameObject go, float wallX, float inward)
        {
            if (go == null) return;
            var b = OfficeSceneBuilder.WorldBounds(go);
            float edge = inward < 0f ? b.max.x : b.min.x;
            go.transform.position += new Vector3(wallX + inward * 0.01f - edge, 0f, 0f);
        }

        static void SnapZ(GameObject go, float wallZ, float inward)
        {
            if (go == null) return;
            var b = OfficeSceneBuilder.WorldBounds(go);
            float edge = inward < 0f ? b.max.z : b.min.z;
            go.transform.position += new Vector3(0f, 0f, wallZ + inward * 0.01f - edge);
        }

        static float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);

        static void PrepareTextures(params string[] names)
        {
            foreach (var n in names)
            {
                var ti = AssetImporter.GetAtPath(Liminal + n + ".png") as TextureImporter;
                if (ti == null || (ti.filterMode == FilterMode.Point && ti.wrapMode == TextureWrapMode.Repeat)) continue;
                ti.filterMode = FilterMode.Point;
                ti.wrapMode = TextureWrapMode.Repeat;
                ti.mipmapEnabled = true;
                ti.SaveAndReimport();
            }
        }

        static LevelLoop FindLoop(Scene scene)
        {
            if (!scene.IsValid() || !scene.isLoaded) return null;
            foreach (var root in scene.GetRootGameObjects())
            foreach (var l in root.GetComponentsInChildren<LevelLoop>(true))
                if (l.GetComponentInParent<LevelLoopCopy>(true) == null) return l;
            return null;
        }
    }
}
