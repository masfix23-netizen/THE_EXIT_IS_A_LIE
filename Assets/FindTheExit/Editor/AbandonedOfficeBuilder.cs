using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace FindTheExit.EditorTools
{
    /// <summary>
    /// Builds the abandoned office department. From loop 5 an old wooden door appears in the office's west wall
    /// (plain wall before that). It's locked: the old key lies on the shelf in the secret maintenance room.
    /// Behind it a short dusty passage leads into a long, forgotten open-plan office, laid out like the sketch:
    ///
    ///      plants · boarded windows · plants · boarded windows · ...
    ///     ┌──────────────────────────────────────────────────────────┐
    ///     │ [desks] [desks] [desks] [desks] [desks] [desks]          │
    ///  in ═   o       o       o       o       o       o              ═ exit (won't budge)
    ///     │   o       o       o       o       o       o              │
    ///     │ [desks] [desks] [desks] [desks] [desks] [kitchen + water]│
    ///     └──────────────────────────────────────────────────────────┘
    ///
    /// Dozens of desks with old computers, paperwork everywhere, toppled chairs, dead plants, belongings left
    /// behind, venetian blinds hanging crooked, a few dead ceiling lights and one that flickers.
    /// Menu: Find The Exit > Build Abandoned Department. Runs by itself once per layout version.
    /// </summary>
    [InitializeOnLoad]
    public static class AbandonedOfficeBuilder
    {
        public const string RootName = "Abandoned Department";
        public const string KeyItem = "old_key";
        public const string KeyPart = "C_Key_B";
        const string HiddenTag = " (hidden - cut by loop 5 door)";
        const int DoorLoop = 5;
        const int LayoutVersion = 6;
        const string DoorCode = "1406";
        const string SignFontPath = "Assets/FindTheExit/Resources/Fonts/MAIN FONT.otf";
        // Door pack: the classic panelled door and its frame (the "OLD" plank doors looked like a shed).
        // Doors: built like the level's EXIT door (same slab, size and thin dark frame), with other textures.
        static Material OfficeDoorMat => OfficeSceneBuilder.Mat("Door_Wood", Liminal + "door_wood.png", Color.white, 0.25f);
        static Material InnerDoorMat => OfficeSceneBuilder.Mat("Door_WoodLight_Aged", Liminal + "door_wood_light.png", new Color(0.9f, 0.88f, 0.84f), 0.2f);

        const string GenDir = "Assets/FindTheExit/Generated";
        const string MatDir = GenDir + "/Materials";
        const string Liminal = "Assets/Art Packs/Kenney/Retro Textures Liminal/PNG/";
        const string VnbDir = "Assets/Art Packs/VNB Office Set/Prefabs/";
        const string KitDir = "Assets/Art Packs/Kenney/Furniture Kit/";
        const string CartoonOffice = "Assets/Art Packs/Cartoon Office Pack/Cartoon_Office_Pack_Free/Individual/";
        const string DoorFbx = "Assets/Art Packs/Door and Key Pack/source/doors.fbx";
        const string DoorTex = "Assets/Art Packs/Door and Key Pack/textures/";
        const float CartoonFront = -90f;
        const float VnbScale = 0.85f;

        // Sizes (metres). u runs from the room's entrance wall (0) to its exit wall (RoomLength), westwards.
        const float PassageLength = 2.4f, PassageHalfWidth = 0.95f, PassageHeight = 2.5f;
        const float RoomLength = 28f, RoomWidth = 13f, RoomHeight = 3.2f, Wall = 0.2f;
        const float OpeningW = 1.1f, OpeningH = 2.2f;    // same doorway as the level's EXIT door
        const float Sill = 0.95f, Head = 2.4f;

        static string AutoKey => "FindTheExit.AbandonedOfficeBuilt.v" + LayoutVersion + ":" + Application.dataPath;
        internal static bool AutoBuildPending => !EditorPrefs.GetBool(AutoKey, false);
        static System.Random rng;

        static AbandonedOfficeBuilder()
        {
            if (Application.isBatchMode) return;
            if (!AutoBuildSwitch.Enabled) return;
            EditorApplication.delayCall += AutoBuildOnce;
            EditorApplication.playModeStateChanged += s => { if (s == PlayModeStateChange.EnteredEditMode) EditorApplication.delayCall += AutoBuildOnce; };
        }

        [MenuItem("Find The Exit/Build Abandoned Department (rebuilds it)")]
        public static void BuildMenu()
        {
            string result = Build(SceneManager.GetActiveScene());
            EditorUtility.DisplayDialog("Find The Exit", result, "OK");
        }

        static int waits;
        static void AutoBuildOnce()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                EditorApplication.delayCall += AutoBuildOnce;
                return;
            }
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorPrefs.GetBool(AutoKey, false)) return;
            // Let the maintenance room build first (this room keeps clear of it).
            if (MaintenanceRoomBuilder.AutoBuildPending && waits++ < 30)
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
            rng = new System.Random(5150);
            agedCache.Clear();

            Undo.SetCurrentGroupName("Build Abandoned Department");
            int undoGroup = Undo.GetCurrentGroup();
            Remove(level);

            // --- 1. the office's west wall, and a clear stretch of it for the door
            var office = level.Find("Office");
            if (office == null) return "Couldn't find \"Office\" in the level.";
            var walls = office.GetComponentsInChildren<MeshFilter>(true)
                .Where(mf => mf.gameObject.activeInHierarchy && LevelLoopSetup.IsBoxWall(mf))
                .Select(mf => (mf, b: LevelLoopSetup.WorldBounds(mf.gameObject)))
                .Where(w => w.b.size.y >= 2.4f && w.b.size.x < 0.4f && w.b.size.z > 1f)
                .ToList();
            if (walls.Count == 0) return "Couldn't find the office's side walls.";
            float westMost = walls.Min(w => w.b.center.x);
            var west = walls.Where(w => w.b.center.x < westMost + 0.5f).ToList();
            float outerX = west.Min(w => w.b.min.x), innerX = west.Max(w => w.b.max.x);
            float zMin = west.Min(w => w.b.min.z), zMax = west.Max(w => w.b.max.z);

            var furniture0 = office.Find("Furniture");
            var blockers = furniture0 != null
                ? furniture0.Cast<Transform>().Select(t => LevelLoopSetup.WorldBounds(t.gameObject)).ToList()
                : new List<Bounds>();

            float preferred = Mathf.Lerp(zMin, zMax, 0.27f);
            MeshFilter wallMf = null;
            Bounds wb = default;
            float c = 0f;
            for (int i = 0; i <= 40 && wallMf == null; i++)
            {
                float z = preferred + (i % 2 == 0 ? 1 : -1) * ((i + 1) / 2) * 0.25f;
                foreach (var w in west)
                {
                    if (z - OpeningW * 0.5f - 0.2f < w.b.min.z || z + OpeningW * 0.5f + 0.2f > w.b.max.z) continue;
                    var clear = new Bounds(new Vector3(innerX + 0.65f, 1f, z), new Vector3(1.3f, 2f, OpeningW + 0.5f));
                    if (blockers.Any(p => p.Intersects(clear))) continue;
                    wallMf = w.mf; wb = w.b; c = z;
                    break;
                }
            }
            if (wallMf == null) return "Couldn't find a clear stretch of the office's west wall for the door.";

            // --- 2. where the room goes: west of the office, clear of the maintenance room
            float xE = outerX - PassageLength - Wall;   // inside face of the room's entrance wall
            float zc = c;
            foreach (var other in new[] { MaintenanceRoomBuilder.RootName, MaintenanceRoomBuilder.MyRoomName })
            {
                var t = level.Find(other);
                if (t == null) continue;
                var mb = OfficeSceneBuilder.WorldBounds(t.gameObject);
                if (mb.max.x < xE - RoomLength - Wall || mb.min.x > xE + Wall) continue;
                if (mb.center.z > zc) zc = Mathf.Min(zc, mb.min.z - 2.2f - RoomWidth * 0.5f - Wall);
                else zc = Mathf.Max(zc, mb.max.z + 2.2f + RoomWidth * 0.5f + Wall);
            }
            zc = Mathf.Clamp(zc, c - RoomWidth * 0.5f + 1.3f, c + RoomWidth * 0.5f - 1.3f);
            float vN = zc + RoomWidth * 0.5f, vS = zc - RoomWidth * 0.5f;
            float L = RoomLength, H = RoomHeight, w0 = Wall;
            Vector3 P(float u, float y, float z) => new Vector3(xE - u, y, z);

            var root = new GameObject(RootName).transform;
            root.SetParent(level, false);
            Transform Group(string name, Transform parent = null)
            {
                var t = new GameObject(name).transform;
                t.SetParent(parent != null ? parent : root, false);
                return t;
            }
            var shell = Group("Shell");
            var windows = Group("Windows");
            var doors = Group("Doors");
            var lights = Group("Lights");
            var furniture = Group("Furniture");
            var clutter = Group("Clutter");
            var decor = Group("Decor");

            // Box in room space: u0..u1 along the room (westwards), y, and world z.
            GameObject B(Transform parent, string name, float u0, float u1, float y0, float y1, float z0, float z1, Material m, Vector2 tile)
            {
                var a = P(u0, y0, z0); var b = P(u1, y1, z1);
                return OfficeSceneBuilder.Box(name, parent, Vector3.Min(a, b), Vector3.Max(a, b), m, tile, 3f);
            }

            // --- 3. materials
            // Same family of textures as the starting office, just older: faded, a bit dirtier, damaged panels.
            PrepareTextures("carpet_green_detail", "wall_yellow_pattern_light_panel_damaged", "wall_yellow_pattern_light_damaged", "ceiling_large",
                            "ceiling_large_light_on", "ceiling_large_light_off", "ceiling_large_open", "wall_concrete", "carpet_red_detail",
                            "metal_structure", "door_wood", "door_wood_light");
            var floorMat = OfficeSceneBuilder.Mat("Aband_Carpet", Liminal + "carpet_green_detail.png", new Color(0.8f, 0.82f, 0.74f), 0.03f);
            var wallMat = OfficeSceneBuilder.Mat("Aband_Wall", Liminal + "wall_yellow_pattern_light_panel_damaged.png", new Color(0.9f, 0.88f, 0.82f), 0.06f);
            var passMat = OfficeSceneBuilder.Mat("Aband_PassageWall", Liminal + "wall_yellow_pattern_light_damaged.png", new Color(0.82f, 0.8f, 0.74f), 0.05f);
            var passFloor = OfficeSceneBuilder.Mat("Aband_PassageFloor", Liminal + "carpet_red_detail.png", new Color(0.72f, 0.66f, 0.62f), 0.03f);
            var ceilMat = OfficeSceneBuilder.Mat("Aband_Ceiling", Liminal + "ceiling_large.png", new Color(0.88f, 0.86f, 0.8f), 0.04f);
            var holeMat = OfficeSceneBuilder.Mat("Aband_CeilingHole", Liminal + "ceiling_large_open.png", new Color(0.7f, 0.68f, 0.64f), 0.02f);
            var pillarMat = OfficeSceneBuilder.Mat("Aband_Pillar", Liminal + "wall_concrete.png", new Color(0.86f, 0.85f, 0.82f), 0.05f);
            var glassMat = OfficeSceneBuilder.Mat("Aband_Glass", null, new Color(0.5f, 0.56f, 0.6f), 0.85f, new Color(0.62f, 0.7f, 0.78f) * 0.35f);
            var frameMetal = OfficeSceneBuilder.Mat("Aband_WindowFrame", Liminal + "metal_structure.png", new Color(0.8f, 0.8f, 0.8f), 0.4f);
            var blindMat = OfficeSceneBuilder.Mat("Aband_Blinds", null, new Color(0.78f, 0.76f, 0.7f), 0.15f);
            var lightOffMat = OfficeSceneBuilder.Mat("Aband_PanelOff", Liminal + "ceiling_large_light_off.png", new Color(0.8f, 0.8f, 0.76f), 0.2f);
            var tubeColor = new Color(1f, 0.95f, 0.84f);
            var lightOnMat = OfficeSceneBuilder.Mat("Aband_PanelOn", Liminal + "ceiling_large_light_on.png", Color.white, 0.3f, tubeColor * 1.1f, true);
            Vector2 wallTile = new Vector2(1.5f, 3f), floorTile = new Vector2(1f, 1f);

            // --- 4. the door in the office (loop 5+), the cut wall, and the switch between them
            var opening = new Bounds(new Vector3(wb.center.x, OpeningH * 0.5f, c), new Vector3(wb.size.x + 0.1f, OpeningH, OpeningW));
            var cutPieces = LevelLoopSetup.CutBox(wallMf, opening).ToList();
            foreach (var p in cutPieces) Undo.RegisterCreatedObjectUndo(p, "Cut loop 5 doorway");
            var officeDoor = ExitStyleDoor(doors, "Loop 5 door (locked - old key)", wb.min.x, wb.max.x, c, Vector3.right, OfficeDoorMat);
            if (officeDoor.hinge != null)
            {
                var kd = officeDoor.hinge.gameObject.AddComponent<KeyDoor>();
                kd.requiredItem = KeyItem;
                kd.openTowards = Vector3.left;
                kd.lockedMessage = "It seems to be locked.";
                kd.unlockMessage = "The old key fits... it turns, stiffly.";
            }
            Undo.RecordObject(wallMf.gameObject, "Hide cut wall");
            wallMf.gameObject.name += HiddenTag;
            wallMf.gameObject.SetActive(false);
            var reveal = root.gameObject.AddComponent<LoopReveal>();
            reveal.firstLoop = DoorLoop;
            reveal.before = new[] { wallMf.gameObject };
            var revealed = new List<GameObject>(cutPieces);
            if (officeDoor.frame != null) revealed.Add(officeDoor.frame);
            if (officeDoor.hinge != null) revealed.Add(officeDoor.hinge.gameObject);
            reveal.from = revealed.ToArray();

            // --- 5. passage (from the office wall to the room's entrance wall)
            var passage = Group("Passage", shell);
            float pw = PassageHalfWidth;
            {
                var a = new Vector3(xE + w0, -0.1f, c - pw - w0);
                var b = new Vector3(outerX, 0f, c + pw + w0);
                OfficeSceneBuilder.Box("Passage_Floor", passage, a, b, passFloor, floorTile, 3f);
                OfficeSceneBuilder.Box("Passage_Ceiling", passage, new Vector3(a.x, PassageHeight, a.z), new Vector3(b.x, PassageHeight + 0.1f, b.z), ceilMat, Vector2.one, 3f);
                OfficeSceneBuilder.Box("Passage_Wall_N", passage, new Vector3(a.x, 0f, c + pw), new Vector3(b.x, PassageHeight, c + pw + w0), passMat, wallTile, 3f);
                OfficeSceneBuilder.Box("Passage_Wall_S", passage, new Vector3(a.x, 0f, c - pw - w0), new Vector3(b.x, PassageHeight, c - pw), passMat, wallTile, 3f);
            }

            // --- 6. room shell
            B(shell, "Room_Floor", -w0, L + w0, -0.1f, 0f, vS - w0, vN + w0, floorMat, floorTile);
            B(shell, "Room_Ceiling", -w0, L + w0, H, H + 0.1f, vS - w0, vN + w0, ceilMat, new Vector2(1.5f, 1.5f));
            float ho = OpeningW * 0.5f;
            // Entrance wall (east) and exit wall (west), each with a door-sized opening.
            foreach (var (u0, u1, zDoor, nm) in new[] { (-w0, 0f, c, "Entrance"), (L, L + w0, zc, "Exit") })
            {
                B(shell, "Room_Wall_" + nm + "_S", u0, u1, 0f, H, vS - w0, zDoor - ho, wallMat, wallTile);
                B(shell, "Room_Wall_" + nm + "_N", u0, u1, 0f, H, zDoor + ho, vN + w0, wallMat, wallTile);
                B(shell, "Room_Wall_" + nm + "_Top", u0, u1, OpeningH, H, zDoor - ho, zDoor + ho, wallMat, wallTile);
            }
            // Long walls with windows (spans along u, from the sketch).
            var northWins = new[] { (1.0f, 3.5f), (6.6f, 9.2f), (12.6f, 15.5f), (20.6f, 23.5f) };
            var southWins = new[] { (2.4f, 6.2f), (9.4f, 13.4f), (18.0f, 21.4f), (23.9f, 26.2f) };
            void LongWall(string nm, float z0, float z1, (float a, float b)[] wins, float inward)
            {
                float u = -w0;
                int n = 0;
                float zin = inward > 0 ? z1 : z0;   // the room-side face
                foreach (var (a, b) in wins)
                {
                    B(shell, "Room_Wall_" + nm, u, a, 0f, H, z0, z1, wallMat, wallTile);
                    B(shell, "Room_Wall_" + nm + "_Below", a, b, 0f, Sill, z0, z1, wallMat, wallTile);
                    B(shell, "Room_Wall_" + nm + "_Above", a, b, Head, H, z0, z1, wallMat, wallTile);
                    Window(nm + "_" + (++n), a, b, (z0 + z1) * 0.5f, zin, inward);
                    u = b;
                }
                B(shell, "Room_Wall_" + nm, u, L + w0, 0f, H, z0, z1, wallMat, wallTile);
            }
            void Window(string nm, float a, float b, float zMid, float zIn, float inward)
            {
                var win = Group("Window_" + nm, windows);
                B(win, "Glass", a, b, Sill, Head, zMid - 0.015f, zMid + 0.015f, glassMat, Vector2.one);
                var glass = win.GetComponentInChildren<Renderer>();
                if (glass != null) glass.shadowCastingMode = ShadowCastingMode.Off;
                float f0 = zIn + inward * 0.005f, f1 = zIn + inward * 0.05f;
                float fz0 = Mathf.Min(f0, f1), fz1 = Mathf.Max(f0, f1);
                B(win, "Sill", a - 0.04f, b + 0.04f, Sill - 0.05f, Sill, Mathf.Min(zIn, zIn + inward * 0.12f), Mathf.Max(zIn, zIn + inward * 0.12f), frameMetal, Vector2.one);
                B(win, "Frame_Top", a, b, Head - 0.05f, Head, fz0, fz1, frameMetal, Vector2.one);
                B(win, "Transom", a, b, 1.72f, 1.76f, fz0, fz1, frameMetal, Vector2.one);
                int bays = Mathf.Max(1, Mathf.RoundToInt((b - a) / 0.9f));
                for (int k = 0; k <= bays; k++)
                {
                    float mu = Mathf.Lerp(a, b, k / (float)bays);
                    B(win, "Mullion", mu - 0.025f, mu + 0.025f, Sill, Head, fz0, fz1, frameMetal, Vector2.one);
                }
                // Old office venetian blinds: pulled down to different heights, slats tilted, some crooked or missing.
                var blinds = Group("Blinds", win);
                float bz = zIn + inward * 0.09f;
                float drop = Mathf.Lerp(Head - 0.35f, Sill + 0.08f, (float)rng.NextDouble());
                if (rng.NextDouble() < 0.2) drop = Head - 0.12f;    // pulled right up
                bool crooked = rng.NextDouble() < 0.3;               // one cord snapped: hangs lower at one end
                float sag = crooked ? R(-0.35f, 0.35f) : 0f;
                float tilt = R(25f, 70f) * (rng.NextDouble() < 0.5 ? 1f : -1f);
                B(blinds, "Headrail", a + 0.02f, b - 0.02f, Head - 0.07f, Head - 0.02f, Mathf.Min(bz - 0.03f, bz + 0.03f), Mathf.Max(bz - 0.03f, bz + 0.03f), blindMat, Vector2.one);
                float bw = b - a - 0.06f;
                for (float y = Head - 0.11f; y > drop; y -= 0.065f)
                {
                    if (rng.NextDouble() < 0.04) continue;           // missing slat
                    var slat = Prim(PrimitiveType.Cube, "Slat", blinds, P((a + b) * 0.5f, y, bz), new Vector3(bw, 0.006f, 0.05f), blindMat);
                    float fall = (Head - y) / Mathf.Max(0.1f, Head - Sill);
                    float zRot = Mathf.Atan2(sag * fall, bw) * Mathf.Rad2Deg + (rng.NextDouble() < 0.05 ? R(-12f, 12f) : 0f);
                    slat.transform.rotation = Quaternion.Euler(tilt + R(-4f, 4f), 0f, zRot);
                    slat.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
                }
                // Bottom rail.
                var rail = Prim(PrimitiveType.Cube, "BottomRail", blinds, P((a + b) * 0.5f, drop, bz), new Vector3(bw, 0.02f, 0.05f), blindMat);
                rail.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(sag * (Head - drop) / Mathf.Max(0.1f, Head - Sill), bw) * Mathf.Rad2Deg);
                // Pale daylight through the dirty glass.
                OfficeSceneBuilder.AddLight("WindowLight", lights, P((a + b) * 0.5f, 1.7f, zIn + inward * 1.2f), LightType.Point,
                                            new Color(0.8f, 0.87f, 0.95f), 0.45f, 3.0f, false);
            }
            LongWall("North", vN, vN + w0, northWins, -1f);
            LongWall("South", vS - w0, vS, southWins, 1f);

            // Pillars: two rows down the middle.
            float[] pillarU = { 2.6f, 6.8f, 11.3f, 15.4f, 20.3f, 24.2f };
            var pillars = Group("Pillars", shell);
            var pillarSpots = new List<Vector3>();
            foreach (float pz in new[] { vN - 5.2f, vS + 4.0f })
            foreach (float pu in pillarU)
            {
                var at = P(pu, 0f, pz);
                pillarSpots.Add(at);
                var col = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                col.name = "Pillar";
                col.transform.SetParent(pillars, false);
                col.transform.position = at + Vector3.up * (H * 0.5f);
                col.transform.localScale = new Vector3(0.5f, H * 0.5f, 0.5f);
                col.GetComponent<Renderer>().sharedMaterial = pillarMat;
                var foot = Prim(PrimitiveType.Cylinder, "PillarFoot", pillars, at + Vector3.up * 0.06f, new Vector3(0.58f, 0.06f, 0.58f), pillarMat);
                foot.isStatic = true;
                col.isStatic = true;
            }

            // --- 7. lights: a grid of ceiling panels, a few of them dead
            float[] lampU = { 2.5f, 6.7f, 10.9f, 15.1f, 19.3f, 23.5f };
            var dead = new HashSet<(int, int)> { (0, 2), (1, 0), (1, 4), (0, 5) };
            for (int row = 0; row < 2; row++)
            for (int i = 0; i < lampU.Length; i++)
            {
                float lz = row == 0 ? vN - 2.6f : vS + 2.4f;
                bool on = !dead.Contains((row, i));
                var panel = Prim(PrimitiveType.Cube, on ? "LightPanel" : "LightPanel (dead)", lights, P(lampU[i], H - 0.02f, lz), new Vector3(1.0f, 0.04f, 1.0f), on ? lightOnMat : lightOffMat);
                panel.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
                if (!on) continue;
                var l = OfficeSceneBuilder.AddLight("CeilingLight", lights, P(lampU[i], H - 0.35f, lz), LightType.Point, tubeColor, 1.0f, 4.8f, false);
                if (row == 1 && i == 3)
                {
                    var f = l.gameObject.AddComponent<FlickerLight>();
                    f.tube = panel.GetComponent<Renderer>();
                    f.tubeEmission = tubeColor * 1.1f;
                    f.calmTime = new Vector2(2.5f, 7f);
                }
            }
            // A few missing ceiling tiles, and the tiles on the floor below them.
            var tileHoles = new List<Vector3>();
            for (int k = 0; k < 8; k++)
            {
                float u = R(1.5f, L - 1.5f), z = R(vS + 1f, vN - 1f);
                if (lampU.Any(lu => Mathf.Abs(lu - u) < 1.2f)) u += 1.6f;
                var hole = Prim(PrimitiveType.Cube, "CeilingHole", decor, P(u, H - 0.004f, z), new Vector3(0.6f, 0.006f, 0.6f), holeMat);
                hole.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
                var fallen = Prim(PrimitiveType.Cube, "FallenCeilingTile", decor, P(u + R(-0.4f, 0.4f), 0.05f, z + R(-0.4f, 0.4f)), new Vector3(0.6f, 0.02f, 0.6f), ceilMat);
                fallen.transform.rotation = Quaternion.Euler(R(-12f, 12f), R(0f, 360f), R(-8f, 8f));
                tileHoles.Add(fallen.transform.position);
            }

            // --- 8. desks: rows of 4-desk clusters along both long walls (the bottom-right one is the kitchen)
            float[] topU = { 2.6f, 6.8f, 11.1f, 15.4f, 19.7f, 24.4f };
            float[] botU = { 2.8f, 7.1f, 11.8f, 16.5f, 20.9f };
            int clusterNo = 0;
            foreach (float u in topU) Cluster(furniture, P(u, 0f, vN - 2.1f), ++clusterNo);
            foreach (float u in botU) Cluster(furniture, P(u, 0f, vS + 1.95f), ++clusterNo);

            // --- 9. along the walls: cabinets, boxes, dead plants, kitchen corner, belongings
            var east = Vector3.right; // from the exit wall back towards the entrance
            for (int k = 0; k < 2; k++)
            {
                Vnb("Furniture/file_cabinet_medium", furniture, P(0.32f, 0f, c + 1.0f + k * 0.52f), Yaw(Vector3.left));
                Vnb("Furniture/file_cabinet_medium", furniture, P(0.32f, 0f, c - 1.0f - k * 0.52f), Yaw(Vector3.left));
            }
            var toppled = Vnb("Furniture/file_cabinet_medium", furniture, P(0.6f, 0f, c - 2.6f), Yaw(Vector3.left) + 20f);
            Topple(toppled, 0f, 88f);
            var wb1 = Vnb("Furniture/whiteboard_wall", decor, P(0.04f, 1.05f, c + 3.6f), Yaw(Vector3.left), false);
            SnapX(wb1, xE, -1f);
            var clock = Vnb("Office/clock", decor, P(0.03f, 2.45f, c), Yaw(Vector3.left), false);
            SnapX(clock, xE, -1f);
            var painting = Vnb("Deco/big_painting", decor, P(16.5f, 1.55f, vS + 0.03f), Yaw(Vector3.forward), false);
            if (painting != null) { painting.transform.rotation *= Quaternion.Euler(0f, 0f, 7f); SnapZ(painting, vS, 1f); }

            // Dead plants between the desk clusters, by the windows.
            foreach (float pu in new[] { 4.7f, 9.0f, 13.3f, 17.6f, 22.1f })
            {
                Plant(P(pu, 0f, vN - 0.55f));
                Plant(P(pu + 0.3f, 0f, vS + 0.55f));
            }
            // Boxes stacked against the walls.
            foreach (var (bu, bz) in new[] { (0.7f, vN - 0.5f), (26.7f, vN - 0.6f), (18.9f, vN - 0.45f), (14.6f, vS + 0.5f), (0.8f, vS + 0.6f) })
            {
                var box = Vnb("Deco/box", clutter, P(bu, 0f, bz), R(0f, 360f));
                if (box != null && rng.NextDouble() < 0.7)
                {
                    var bb = OfficeSceneBuilder.WorldBounds(box);
                    Vnb("Deco/box", clutter, new Vector3(bb.center.x + R(-0.08f, 0.08f), bb.max.y, bb.center.z + R(-0.08f, 0.08f)), R(0f, 360f));
                }
                Kit("Cardboard Box Open", "cardboardBoxOpen", P(bu + 0.75f, 0f, bz + R(-0.2f, 0.2f)), R(0f, 360f), 0.42f, true);
            }
            // Kitchen corner (bottom right in the sketch): counters, coffee machine, microwave and the water cooler.
            var counterA = Vnb("Furniture/counter_a_1", furniture, P(25.0f, 0f, vS + 0.35f), Yaw(Vector3.forward));
            var counterB = Vnb("Furniture/counter_a_2", furniture, P(25.85f, 0f, vS + 0.35f), Yaw(Vector3.forward));
            SnapZ(counterA, vS, 1f); SnapZ(counterB, vS, 1f);
            if (counterA != null)
            {
                float top = TopSurfaceY(counterA);
                var cb = OfficeSceneBuilder.WorldBounds(counterA);
                Vnb("Office/coffee_machine", clutter, new Vector3(cb.center.x, top, cb.center.z), Yaw(Vector3.forward), false);
            }
            if (counterB != null)
            {
                float top = TopSurfaceY(counterB);
                var cb = OfficeSceneBuilder.WorldBounds(counterB);
                Vnb("Office/microwave_old", clutter, new Vector3(cb.center.x, top, cb.center.z), Yaw(Vector3.forward), false);
                Vnb("Food/cup_empty", clutter, new Vector3(cb.min.x + 0.12f, top, cb.center.z + 0.1f), R(0f, 360f), false);
            }
            var cooler = OfficeSceneBuilder.Spawn(CartoonOffice + "Water_Cooler/Water_Cooler.fbx", furniture, P(L - 0.35f, 0f, vS + 1.9f), Yaw(east),
                                                  OfficeSceneBuilder.ComputeCartoonScale(), CartoonFront, true,
                                                  AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/OfficeAtlas.mat"), null);
            if (cooler != null) { cooler.name = "Water cooler"; SnapX(cooler, xE - L, 1f); Age(cooler); }
            Vnb("Furniture/table_circular", furniture, P(25.6f, 0f, vS + 2.3f), R(0f, 90f));
            var stool = Vnb("Furniture/stool_1", furniture, P(26.3f, 0f, vS + 2.6f), R(0f, 360f));
            if (rng.NextDouble() < 0.6) Topple(stool, 90f, 0f);
            for (int k = 0; k < 4; k++)
                Vnb("Food/cup_empty", clutter, P(R(24.6f, 27.2f), 0f, vS + R(0.9f, 2.9f)), R(0f, 360f), false);

            // --- 10. paperwork and belongings all over the floor
            for (int k = 0; k < 60; k++)
            {
                float u = R(0.5f, L - 0.5f), z = R(vS + 0.35f, vN - 0.35f);
                var at = P(u, 0.002f + (k % 7) * 0.0006f, z);
                if (pillarSpots.Any(p => (new Vector2(p.x, p.z) - new Vector2(at.x, at.z)).sqrMagnitude < 0.2f)) continue;
                // (paper_stray is a blue paper tray: only the odd one on the floor.)
                string[] papers = { "Office/pile_of_paper_small", "Office/paper_stray_alt_2", "Office/pile_of_paper_small", "Office/paper_stray_alt_2", "Office/pile_of_paper_small", "Office/paper_stray" };
                Vnb(papers[rng.Next(papers.Length)], clutter, at, R(0f, 360f), false);
            }
            for (int k = 0; k < 6; k++)
                Vnb("Office/pile_of_paper_b", clutter, P(R(1f, L - 1f), 0f, R(vS + 0.5f, vN - 0.5f)), R(0f, 360f), false);
            foreach (var (bu, bz) in new[] { (5.2f, vS + 3.6f), (13.9f, vN - 3.9f), (21.8f, zc + 0.6f) })
            {
                var bag = Vnb(rng.NextDouble() < 0.5 ? "Deco/briefcaase" : "Deco/briefcaase_2", clutter, P(bu, 0f, bz), R(0f, 360f));
                if (rng.NextDouble() < 0.5) Topple(bag, 0f, 90f);
            }
            var coat = Kit("Coat Rack Standing", "coatRackStanding", P(0.55f, 0f, vN - 0.55f), 0f, 1.75f, true);
            Topple(coat, 82f, 0f);
            Vnb("Deco/rug_a", clutter, P(8.9f, 0.003f, zc - 0.4f), 12f, false);

            // --- 11. doors at both ends of the room
            var hanging = ExitStyleDoor(doors, "Entrance door (hanging open)", xE, xE + w0, c, Vector3.left, InnerDoorMat);
            if (hanging.hinge != null)
            {
                float s = Vector3.Dot(-hanging.hinge.forward, Vector3.left) > 0f ? 1f : -1f;
                hanging.hinge.rotation *= Quaternion.Euler(0f, s * 72f, 0f);
            }
            var exit = ExitStyleDoor(doors, "Private offices door (keypad " + DoorCode + ")", xE - L - w0, xE - L, zc, Vector3.right, InnerDoorMat);
            ExitDoor exitDoor = null;
            if (exit.hinge != null)
            {
                exitDoor = exit.hinge.gameObject.AddComponent<ExitDoor>();
                exitDoor.width = OpeningW + 0.034f;
                exitDoor.lockedUntilCode = true;
                exitDoor.lockedMessage = "It's locked. There's a keypad next to it.";
            }

            // --- 12. the private offices behind the far door: a corridor, then David's office, Nan's meeting room and Phillippe's office
            var signFont = AssetDatabase.LoadAssetAtPath<Font>(SignFontPath);
            var signMat = SignTextMat(signFont);
            BuildPrivateOffices();

            // (No colour grade any more: the room uses the same look as the rest of the level.)
            if (AssetDatabase.LoadAssetAtPath<Object>(GenDir + "/AbandonedVolumeProfile.asset") != null)
                AssetDatabase.DeleteAsset(GenDir + "/AbandonedVolumeProfile.asset");

            Undo.RegisterCreatedObjectUndo(root.gameObject, "Build Abandoned Department");
            Undo.CollapseUndoOperations(undoGroup);
            LevelLoopSetup.RefreshCopy(scene, true);
            EditorSceneManager.MarkSceneDirty(scene);

            return "Built the abandoned department!\n\n" +
                   "• From loop 5 an old wooden door appears in the office's west wall (\"" + wallMf.name.Replace(HiddenTag, "") + "\"). " +
                   "It's locked: the old key is on the shelf in the secret maintenance room's storage cupboard.\n" +
                   "• Behind it: a long, forgotten open-plan office from your sketch, with " + (clusterNo * 4) + " desks " +
                   "(under \"" + RootName + "\" in the level).\n" +
                   "• Its far door has a keypad: the code is " + DoorCode + ", written on a sticky note on a desk near that door. " +
                   "Behind it are the private offices (David, Nan, Phillippe). The lever in Phillippe's office unlocks the conference room door.\n" +
                   "• Inventory: E picks things up (2 slots, bottom left), 1/2 or the mouse wheel to choose, G to drop.\n\n" +
                   "Press Ctrl+S to save the scene. Find The Exit > Build Abandoned Department rebuilds it.";

            // ---------------------------------------------------------- local helpers

            void Cluster(Transform parent, Vector3 center, int number)
            {
                var g = new GameObject("Desk cluster " + number).transform;
                g.SetParent(parent, false);
                const string deskPath = "Office/desk_1";
                var size = PrefabSize(VnbDir + deskPath + ".prefab") * VnbScale;
                float len = Mathf.Max(size.x, size.z), depth = Mathf.Min(size.x, size.z);
                for (int row = 0; row < 2; row++)
                for (int col = 0; col < 2; col++)
                {
                    var sitter = row == 0 ? Vector3.forward : Vector3.back;
                    var along = Vector3.right * ((col == 0 ? -1f : 1f) * (len * 0.5f + 0.04f));
                    var deskAt = center + along + sitter * (depth * 0.5f + 0.01f);
                    Desk(g, deskAt, sitter, len, depth, number * 4 + row * 2 + col);
                }
                // A filing cabinet at one end of most clusters.
                if (rng.NextDouble() < 0.7)
                {
                    var end = Vector3.right * ((rng.NextDouble() < 0.5 ? -1f : 1f) * (len + 0.4f));
                    Vnb("Furniture/file_cabinet_small", g, center + end, Yaw(rng.NextDouble() < 0.5 ? Vector3.forward : Vector3.back));
                }
            }

            void Desk(Transform parent, Vector3 at, Vector3 sitter, float len, float depth, int id)
            {
                float yaw = Yaw(sitter);
                var right = Vector3.Cross(Vector3.up, sitter);
                var desk = Vnb(rng.NextDouble() < 0.5 ? "Office/desk_1" : "Office/desk_1_alternative", parent, at, yaw);
                if (desk == null) return;
                float top = TopSurfaceY(desk);
                Vector3 T(float side, float fwd) => new Vector3(at.x, top, at.z) + right * side + sitter * fwd;

                if (rng.NextDouble() < 0.85)
                    Vnb(rng.NextDouble() < 0.55 ? "Office/computer_old" : "Office/computer_old_2", parent, T(R(-0.12f, 0.05f), -depth * 0.08f), yaw + R(-12f, 12f), false);
                int papers = rng.Next(0, 3);
                for (int k = 0; k < papers; k++)
                    Vnb(rng.NextDouble() < 0.5 ? "Office/paper_stray" : "Office/pile_of_paper_small", parent,
                        T(R(0.25f, len * 0.42f) * (rng.NextDouble() < 0.5 ? 1f : -1f), R(-0.1f, 0.15f)) + Vector3.up * (0.001f * k), R(0f, 360f), false);
                if (rng.NextDouble() < 0.35)
                {
                    var cup = Vnb(rng.NextDouble() < 0.5 ? "Food/coffee_cup" : "Food/cup_empty", parent, T(len * 0.36f, depth * 0.2f), R(0f, 360f), false);
                    if (id == 14) MakePickup(cup, "coffee_mug", "Cold coffee", "mug#abandoned", new Vector3(-15f, 0f, 0f));
                }
                if (rng.NextDouble() < 0.25) Vnb("Office/phone", parent, T(-len * 0.36f, 0f), yaw + R(-20f, 20f), false);
                if (rng.NextDouble() < 0.2) Vnb("Deco/sticky_note_a", parent, T(R(-0.3f, 0.3f), depth * 0.3f), R(0f, 360f), false);
                if (rng.NextDouble() < 0.12) Vnb("Furniture/lamp_small", parent, T(-len * 0.4f, -depth * 0.25f), yaw, false);
                if (id == 9) MakePickup(Vnb("Office/stapler", parent, T(len * 0.3f, depth * 0.25f), R(0f, 360f), false),
                                        "stapler", "Stapler", "stapler#abandoned", new Vector3(-20f, 30f, 0f));
                if (id == 25) CodeNote(parent, T(0.12f, depth * 0.28f), yaw + 8f);
                if (id == 26) MakePickup(Vnb("Deco/small_painting_2", parent, T(-len * 0.3f, -depth * 0.2f), yaw + 160f, false),
                                         "old_photo", "Old photo", "photo#abandoned", new Vector3(0f, 180f, 0f));
                if (rng.NextDouble() < 0.5)
                    Vnb("Office/old_pc_case", parent, new Vector3(at.x, 0f, at.z) + right * (len * 0.5f - 0.18f) - sitter * (depth * 0.15f), yaw);
                if (rng.NextDouble() < 0.3)
                {
                    var bin = Vnb("Deco/small_trash_bin", parent, new Vector3(at.x, 0f, at.z) - right * (len * 0.5f - 0.1f) + sitter * (depth * 0.6f), R(0f, 360f));
                    if (rng.NextDouble() < 0.4) Topple(bin, 90f, 0f);
                }
                if (rng.NextDouble() < 0.85)
                {
                    string[] chairs = { "Office/office_chair", "Office/simple_office_chair_variant", "Office/standard_office_chair_1" };
                    var chairAt = new Vector3(at.x, 0f, at.z) + sitter * (depth * 0.5f + R(0.25f, 0.75f)) + right * R(-0.35f, 0.35f);
                    var chair = Vnb(chairs[rng.Next(chairs.Length)], parent, chairAt, Yaw(-sitter) + R(-55f, 55f));
                    if (rng.NextDouble() < 0.13) Topple(chair, 0f, rng.NextDouble() < 0.5 ? 85f : -85f);
                }
            }

            // The sticky note with the keypad code, on a desk near the far door. E reads it.
            void CodeNote(Transform parent, Vector3 at, float yaw)
            {
                var note = Vnb("Deco/sticky_note_b", parent, at, yaw, false);
                if (note == null) return;
                note.name = "Sticky note (door code " + DoorCode + ")";
                note.transform.localScale *= 1.4f;
                var rot = note.transform.rotation;
                note.transform.rotation = Quaternion.identity;
                var nb = OfficeSceneBuilder.WorldBounds(note);
                var bc = note.AddComponent<BoxCollider>();
                bc.center = note.transform.InverseTransformPoint(nb.center);
                bc.size = Vector3.Max(nb.size + Vector3.one * 0.05f, Vector3.one * 0.12f);
                note.transform.rotation = rot;
                var n = note.AddComponent<Note>();
                n.lines = new[]
                {
                    "A sticky note, stuck to the desk.",
                    "It says: \"PRIVATE OFFICES - " + DoorCode + "\"",
                    "Great security."
                };
            }

            void BuildPrivateOffices()
            {
                var suite = Group("Private Offices");
                var sShell = Group("Shell", suite);
                var sDoors = Group("Doors", suite);
                var sLights = Group("Lights", suite);
                var david = Group("David's office", suite);
                var nan = Group("Nan's room", suite);
                var phil = Group("Phillippe's office", suite);

                const float Hs = 2.8f, corridorW = 1.6f, roomDepth = 4.2f, half = 5.8f;
                float xW = xE - L - w0;                    // outside face of the department's far wall
                float cx0 = xW - corridorW;                // west edge of the corridor
                float px0 = cx0 - w0;                      // room side of the corridor wall
                float rx0 = px0 - roomDepth;               // inside face of the back (west) wall
                float zS = zc - half, zN = zc + half;
                float zDavid = zc - 4.1f, zNan = zc, zPhil = zc + 4.1f;
                float ho2 = OpeningW * 0.5f;
                float roomMidX = (rx0 + px0) * 0.5f;

                GameObject WB(Transform p, string nm, float x0, float x1, float y0, float y1, float z0, float z1, Material m, Vector2 tile)
                    => OfficeSceneBuilder.Box(nm, p, new Vector3(x0, y0, z0), new Vector3(x1, y1, z1), m, tile, 3f);

                // Floor, ceiling and the outside walls.
                WB(sShell, "Floor", rx0 - w0, xW, -0.1f, 0f, zS - w0, zN + w0, passFloor, floorTile);
                WB(sShell, "Ceiling", rx0 - w0, xW, Hs, Hs + 0.1f, zS - w0, zN + w0, ceilMat, new Vector2(1.5f, 1.5f));
                WB(sShell, "Wall_Back", rx0 - w0, rx0, 0f, Hs, zS - w0, zN + w0, passMat, wallTile);
                WB(sShell, "Wall_South", rx0, xW, 0f, Hs, zS - w0, zS, passMat, wallTile);
                WB(sShell, "Wall_North", rx0, xW, 0f, Hs, zN, zN + w0, passMat, wallTile);

                // The corridor wall, with a door into each room.
                float z = zS;
                foreach (float dz in new[] { zDavid, zNan, zPhil })
                {
                    WB(sShell, "Wall_Corridor", px0, cx0, 0f, Hs, z, dz - ho2, passMat, wallTile);
                    WB(sShell, "Wall_Corridor_Top", px0, cx0, OpeningH, Hs, dz - ho2, dz + ho2, passMat, wallTile);
                    z = dz + ho2;
                }
                WB(sShell, "Wall_Corridor", px0, cx0, 0f, Hs, z, zN, passMat, wallTile);

                // Walls between the rooms.
                WB(sShell, "Wall_David_Nan", rx0, px0, 0f, Hs, zc - 2.4f, zc - 2.2f, passMat, wallTile);
                WB(sShell, "Wall_Nan_Phillippe", rx0, px0, 0f, Hs, zc + 2.2f, zc + 2.4f, passMat, wallTile);

                // Room doors (open with E) and name plates on the corridor side.
                foreach (var (dz, who) in new[] { (zDavid, "DAVID"), (zNan, "NAN"), (zPhil, "PHILLIPPE") })
                {
                    var d = ExitStyleDoor(sDoors, who + " door", px0, cx0, dz, Vector3.right, InnerDoorMat);
                    if (d.hinge != null) d.hinge.gameObject.AddComponent<ExitDoor>().width = OpeningW + 0.034f;
                    NamePlate(sDoors, who, new Vector3(cx0, 1.55f, dz + ho2 + 0.45f), Vector3.right, 0.6f);
                }
                NamePlate(doors, "PRIVATE OFFICES", new Vector3(xE - L, 2.45f, zc), Vector3.right, 1.3f);

                // Lights: two in the corridor (one flickers) and one per room.
                void Lamp(Transform p, float x, float lz, bool flicker)
                {
                    var panel = Prim(PrimitiveType.Cube, "LightPanel", p, new Vector3(x, Hs - 0.02f, lz), new Vector3(0.8f, 0.04f, 0.8f), lightOnMat);
                    panel.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
                    var l = OfficeSceneBuilder.AddLight("CeilingLight", p, new Vector3(x, Hs - 0.35f, lz), LightType.Point, tubeColor, 0.9f, 4.5f, false);
                    if (!flicker) return;
                    var f = l.gameObject.AddComponent<FlickerLight>();
                    f.tube = panel.GetComponent<Renderer>();
                    f.tubeEmission = tubeColor * 1.1f;
                    f.calmTime = new Vector2(3f, 8f);
                }
                Lamp(sLights, cx0 + corridorW * 0.5f, zc - 3.2f, false);
                Lamp(sLights, cx0 + corridorW * 0.5f, zc + 3.2f, true);
                Lamp(sLights, roomMidX, zDavid, false);
                Lamp(sLights, roomMidX, zNan, false);
                Lamp(sLights, roomMidX, zPhil, false);

                // The keypad, on the department side of the far wall, to the right of the door.
                var keypadMat = OfficeSceneBuilder.Mat("Keypad_Body", null, new Color(0.2f, 0.21f, 0.23f), 0.45f);
                var keyMat = OfficeSceneBuilder.Mat("Keypad_Key", null, new Color(0.78f, 0.78f, 0.74f), 0.3f);
                var statusMat = OfficeSceneBuilder.Mat("Keypad_Light", null, new Color(0.4f, 0.05f, 0.05f), 0.6f);
                float kx = xE - L, kz = zc + ho2 + 0.42f;
                var keypadRoot = new GameObject("Keypad (code " + DoorCode + ")").transform;
                keypadRoot.SetParent(doors, false);
                keypadRoot.position = new Vector3(kx, 1.3f, kz);
                OfficeSceneBuilder.Box("Keypad_Body", keypadRoot, new Vector3(kx, 1.15f, kz - 0.08f), new Vector3(kx + 0.035f, 1.45f, kz + 0.08f), keypadMat, Vector2.one, 99f);
                for (int row = 0; row < 4; row++)
                for (int col = 0; col < 3; col++)
                    Prim(PrimitiveType.Cube, "Key", keypadRoot, new Vector3(kx + 0.04f, 1.35f - row * 0.045f, kz - 0.04f + col * 0.04f), new Vector3(0.012f, 0.032f, 0.032f), keyMat);
                var status = Prim(PrimitiveType.Cube, "StatusLight", keypadRoot, new Vector3(kx + 0.04f, 1.415f, kz), new Vector3(0.01f, 0.016f, 0.1f), statusMat);
                var keypad = keypadRoot.gameObject.AddComponent<Keypad>();
                keypad.code = DoorCode;
                keypad.door = exitDoor;
                keypad.statusLight = status.GetComponent<Renderer>();

                // David's office (south): desk by the back wall, bookshelf, cabinet, plant.
                Office(david, zDavid, zc - 2.4f, zS, -1f);
                // Phillippe's office (north): the same, plus the lever.
                Office(phil, zPhil, zc + 2.4f, zN, 1f);

                // Nan's room (middle): a table with chairs round it, and a whiteboard.
                var table = Vnb("Furniture/table", nan, new Vector3(roomMidX, 0f, zNan), Yaw(Vector3.forward));
                if (table != null)
                {
                    var tb = OfficeSceneBuilder.WorldBounds(table);
                    float top = TopSurfaceY(table);
                    bool longX = tb.size.x >= tb.size.z;
                    Vector3 along = longX ? Vector3.right : Vector3.forward, across = longX ? Vector3.forward : Vector3.right;
                    float alongHalf = (longX ? tb.size.x : tb.size.z) * 0.5f, acrossHalf = (longX ? tb.size.z : tb.size.x) * 0.5f;
                    foreach (float s in new[] { -1f, 1f })
                    foreach (float a in new[] { -0.45f, 0.45f })
                    {
                        var at = tb.center + along * (alongHalf * a * 1.2f) + across * s * (acrossHalf + 0.35f);
                        Vnb("Furniture/simple_chair_1", nan, new Vector3(at.x, 0f, at.z), Yaw(-across * s) + R(-12f, 12f));
                    }
                    foreach (float s in new[] { -1f, 1f })
                    {
                        var at = tb.center + along * s * (alongHalf + 0.35f);
                        Vnb("Furniture/simple_chair_1", nan, new Vector3(at.x, 0f, at.z), Yaw(-along * s) + R(-12f, 12f));
                    }
                    Vnb("Office/notepad", nan, new Vector3(tb.center.x + 0.2f, top, tb.center.z - 0.15f), R(0f, 360f), false);
                    Vnb("Food/cup_empty", nan, new Vector3(tb.center.x - 0.3f, top, tb.center.z + 0.2f), R(0f, 360f), false);
                    Vnb("Office/pile_of_paper_small", nan, new Vector3(tb.center.x - 0.05f, top, tb.center.z - 0.25f), R(0f, 360f), false);
                }
                var board = Vnb("Furniture/whiteboard_wall", nan, new Vector3(rx0 + 0.04f, 1.05f, zNan), Yaw(Vector3.right), false);
                SnapX(board, rx0, 1f);
                Plant(new Vector3(rx0 + 0.45f, 0f, zc - 1.75f));
                Plant(new Vector3(rx0 + 0.45f, 0f, zc + 1.75f));
                var nanClock = Vnb("Office/clock", nan, new Vector3(px0 - 0.03f, 2.35f, zc + 1.4f), Yaw(Vector3.left), false);
                SnapX(nanClock, px0, -1f);

                // The lever, on the back wall of Phillippe's office. Pulling it unlocks the conference room door.
                var plateMat = OfficeSceneBuilder.Mat("Lever_Plate", null, new Color(0.35f, 0.36f, 0.38f), 0.5f);
                var handleMat = OfficeSceneBuilder.Mat("Lever_Handle", null, new Color(0.15f, 0.15f, 0.16f), 0.6f);
                var knobMat = OfficeSceneBuilder.Mat("Lever_Knob", null, new Color(0.75f, 0.1f, 0.08f), 0.5f);
                float lz = zPhil - 1.0f;
                var leverRoot = new GameObject("Lever (unlocks the conference room)").transform;
                leverRoot.SetParent(phil, false);
                leverRoot.position = new Vector3(rx0, 1.25f, lz);
                leverRoot.rotation = Quaternion.LookRotation(Vector3.right);
                OfficeSceneBuilder.Box("Lever_Plate", leverRoot, new Vector3(rx0, 0.95f, lz - 0.16f), new Vector3(rx0 + 0.05f, 1.55f, lz + 0.16f), plateMat, Vector2.one, 99f);
                var pivot = new GameObject("Handle pivot").transform;
                pivot.SetParent(leverRoot, false);
                pivot.localPosition = new Vector3(0f, 0f, 0.05f);
                Prim(PrimitiveType.Cube, "Handle", pivot, pivot.position + Vector3.right * 0.14f, new Vector3(0.035f, 0.035f, 0.26f), handleMat);
                Prim(PrimitiveType.Sphere, "Knob", pivot, pivot.position + Vector3.right * 0.28f, new Vector3(0.075f, 0.075f, 0.075f), knobMat);
                var lever = leverRoot.gameObject.AddComponent<Lever>();
                lever.handle = pivot;
                pivot.localRotation = Quaternion.Euler(lever.upAngle, 0f, 0f);
                NamePlate(phil, "CONFERENCE ROOM", new Vector3(rx0, 1.72f, lz), Vector3.right, 1.0f);

                // A small office: desk against the back wall, sitter facing the door.
                void Office(Transform p, float zMid, float zInner, float zOuter, float side)
                {
                    var desk = Vnb("Office/desk_3", p, new Vector3(rx0 + 1.3f, 0f, zMid + side * 0.2f), Yaw(Vector3.left));
                    if (desk != null)
                    {
                        float top = TopSurfaceY(desk);
                        var db = OfficeSceneBuilder.WorldBounds(desk);
                        Vnb("Office/computer_old", p, new Vector3(db.center.x, top, db.center.z - side * 0.15f), Yaw(Vector3.left), false);
                        Vnb("Furniture/lamp_small", p, new Vector3(db.center.x, top, db.center.z + side * 0.45f), Yaw(Vector3.left), false);
                        Vnb("Office/pile_of_paper_small", p, new Vector3(db.center.x + 0.1f, top, db.center.z + side * 0.2f), R(0f, 360f), false);
                        Vnb("Office/office_chair", p, new Vector3(db.min.x - 0.45f, 0f, db.center.z), Yaw(Vector3.right) + R(-20f, 20f));
                    }
                    var shelf = Vnb("Furniture/bookshelf", p, new Vector3(roomMidX + 0.6f, 0f, zOuter - side * 0.3f), Yaw(Vector3.back * side));
                    SnapZ(shelf, zOuter, -side);
                    var cab = Vnb("Furniture/file_cabinet_small", p, new Vector3(px0 - 0.4f, 0f, zOuter - side * 0.35f), Yaw(Vector3.left));
                    SnapX(cab, px0, -1f);
                    Plant(new Vector3(rx0 + 0.4f, 0f, zOuter - side * 0.45f));
                    var pic = Vnb("Deco/small_painting", p, new Vector3(roomMidX, 1.5f, zInner + side * 0.03f), Yaw(Vector3.forward * side), false);
                    SnapZ(pic, zInner, side);
                    Vnb("Deco/small_trash_bin", p, new Vector3(rx0 + 2.2f, 0f, zMid - side * 0.6f), R(0f, 360f));
                }
            }

            // A dark name plate with white letters on a wall (`facing` points out of the wall).
            void NamePlate(Transform parent, string text, Vector3 wallPoint, Vector3 facing, float width)
            {
                var plateMat = OfficeSceneBuilder.Mat("NamePlate", null, new Color(0.13f, 0.12f, 0.11f), 0.55f);
                var right = Vector3.Cross(Vector3.up, -facing);
                var a = wallPoint - right * (width * 0.5f) + Vector3.down * 0.08f;
                var b = wallPoint + right * (width * 0.5f) + Vector3.up * 0.08f + facing * 0.015f;
                OfficeSceneBuilder.Box("NamePlate " + text, parent, Vector3.Min(a, b), Vector3.Max(a, b), plateMat, Vector2.one, 99f);
                if (signFont == null) return;
                var go = new GameObject("NamePlate text " + text);
                go.transform.SetParent(parent, false);
                go.transform.position = wallPoint + facing * 0.018f;
                go.transform.rotation = Quaternion.LookRotation(-facing);
                var tm = go.AddComponent<TextMesh>();
                tm.text = text;
                tm.font = signFont;
                tm.fontSize = 64;
                tm.characterSize = Mathf.Min(0.016f, width * 0.85f / (3.84f * text.Length));
                tm.anchor = TextAnchor.MiddleCenter;
                tm.alignment = TextAlignment.Center;
                tm.color = new Color(0.92f, 0.9f, 0.84f);
                go.GetComponent<MeshRenderer>().sharedMaterial = signMat;
            }

            void Plant(Vector3 at)
            {
                var go = Vnb(rng.NextDouble() < 0.6 ? "Deco/nature_deco_plant" : "Deco/nature_deco_1", decor, at, R(0f, 360f), true, DeadPlantMat());
                if (go != null && rng.NextDouble() < 0.2) Topple(go, 80f, 0f);
            }

            GameObject Kit(string folder, string file, Vector3 pos, float facing, float height, bool collider)
            {
                string path = KitDir + folder + "/" + file + ".obj";
                var go = OfficeSceneBuilder.Spawn(path, clutter, pos, facing, OfficeSceneBuilder.FitScale(path, height: height), 180f, collider, null, null);
                if (go != null) { go.name = file; Age(go); }
                return go;
            }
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

        // ------------------------------------------------------------------ door pack

        /// <summary>Pulls named parts (e.g. "wood_door_OLD_D", "C_Key_B") out of the door pack FBX into a new holder.</summary>
        internal static GameObject DoorPackPart(Transform parent, string name, params string[] parts)
        {
            var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(DoorFbx);
            if (fbx == null)
            {
                Debug.LogWarning("[Find The Exit] Missing door pack: " + DoorFbx);
                return null;
            }
            var inst = Object.Instantiate(fbx);
            var holder = new GameObject(name).transform;
            holder.SetParent(parent, false);
            foreach (var p in parts)
            {
                var t = inst.GetComponentsInChildren<Transform>(true).FirstOrDefault(x => x.name == p);
                if (t != null) t.SetParent(holder, true);
                else Debug.LogWarning("[Find The Exit] Door pack has no part called " + p);
            }
            Object.DestroyImmediate(inst);
            var mat = DoorPackMat(false);
            foreach (var r in holder.GetComponentsInChildren<Renderer>(true))
            {
                var ms = r.sharedMaterials;
                for (int i = 0; i < ms.Length; i++) ms[i] = mat;
                r.sharedMaterials = ms;
            }
            return holder.gameObject;
        }

        /// <summary>
        /// A door like the level's EXIT door: the same thin slab hanging in a 1.1 x 2.2 doorway, with a thin dark
        /// frame round the opening (on both faces of the wall). For a wall that runs along Z, from wallX0 to wallX1,
        /// centred on z. The textured side (and painted hinges) faces <paramref name="viewSide"/>.
        /// Returns the frame and the hinge (the panel hangs off the hinge's local +X).
        /// </summary>
        static (GameObject frame, Transform hinge) ExitStyleDoor(Transform parent, string name, float wallX0, float wallX1, float z, Vector3 viewSide, Material mat)
        {
            var frameMat = OfficeSceneBuilder.Mat("DoorFrame", null, new Color(0.12f, 0.12f, 0.13f), 0.5f);
            var frame = new GameObject(name + " - frame").transform;
            frame.SetParent(parent, false);
            float x0 = Mathf.Min(wallX0, wallX1) - 0.03f, x1 = Mathf.Max(wallX0, wallX1) + 0.03f;
            float hw = OpeningW * 0.5f, t = 0.07f;
            OfficeSceneBuilder.Box("DoorFrame_L", frame, new Vector3(x0, 0f, z - hw - t), new Vector3(x1, OpeningH + t, z - hw), frameMat, Vector2.one, 99f);
            OfficeSceneBuilder.Box("DoorFrame_R", frame, new Vector3(x0, 0f, z + hw), new Vector3(x1, OpeningH + t, z + hw + t), frameMat, Vector2.one, 99f);
            OfficeSceneBuilder.Box("DoorFrame_T", frame, new Vector3(x0, OpeningH, z - hw - t), new Vector3(x1, OpeningH + t, z + hw + t), frameMat, Vector2.one, 99f);
            var hinge = MaintenanceRoomBuilder.MakeDoor(parent, name, new Vector3((wallX0 + wallX1) * 0.5f, 0f, z), viewSide, OpeningW, OpeningH, mat);
            return (frame.gameObject, hinge);
        }

        static Material DoorPackMat(bool aged)
        {
            string baseP = DoorTex + "doors_Material.001_BaseColor.png", nrmP = DoorTex + "doors_Material.001_Normal.png";
            PrepTexture(baseP, false);
            PrepTexture(nrmP, true);
            var m = OfficeSceneBuilder.Mat(aged ? "DoorPack_Aged" : "DoorPack", baseP, aged ? new Color(0.8f, 0.76f, 0.7f) : Color.white, 0.25f);
            var n = AssetDatabase.LoadAssetAtPath<Texture2D>(nrmP);
            if (n != null)
            {
                m.SetTexture("_BumpMap", n);
                m.EnableKeyword("_NORMALMAP");
            }
            return m;
        }

        static void PrepTexture(string path, bool normal)
        {
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti == null) return;
            bool dirty = false;
            if (normal && ti.textureType != TextureImporterType.NormalMap) { ti.textureType = TextureImporterType.NormalMap; dirty = true; }
            if (ti.maxTextureSize > 2048) { ti.maxTextureSize = 2048; dirty = true; }
            if (dirty) ti.SaveAndReimport();
        }

        // ------------------------------------------------------------------ pickups

        /// <summary>Makes an object pick-up-able: a trigger box around it (easy to aim at, nothing to bump into) and a Pickup.</summary>
        internal static Pickup MakePickup(GameObject go, string itemId, string displayName, string uniqueId, Vector3 previewEuler, float zoom = 1f)
        {
            if (go == null) return null;
            foreach (var col in go.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(col);
            var rot = go.transform.rotation;
            go.transform.rotation = Quaternion.identity;
            var b = OfficeSceneBuilder.WorldBounds(go);
            var bc = go.AddComponent<BoxCollider>();
            bc.isTrigger = true;
            bc.center = go.transform.InverseTransformPoint(b.center);
            bc.size = Vector3.Max(b.size + Vector3.one * 0.04f, Vector3.one * 0.16f);
            go.transform.rotation = rot;
            var p = go.AddComponent<Pickup>();
            p.itemId = itemId;
            p.displayName = displayName;
            p.uniqueId = uniqueId;
            p.previewEuler = previewEuler;
            p.previewZoom = zoom;
            return p;
        }

        // ------------------------------------------------------------------ VNB models: placing, facing, ageing

        static readonly Dictionary<string, Material> agedCache = new Dictionary<string, Material>();

        /// <summary>Places a VNB office model. Every VNB model's front (screen, seat, drawers) faces +Z, so
        /// `facing` is simply the direction its front should point.</summary>
        static GameObject Vnb(string name, Transform parent, Vector3 pos, float facing, bool collider = true, Material force = null)
        {
            string path = VnbDir + name + ".prefab";
            var go = OfficeSceneBuilder.Spawn(path, parent, pos, facing, VnbScale, 0f, collider, null, null);
            if (go == null) return null;
            go.name = name.Substring(name.LastIndexOf('/') + 1);
            Age(go, force);
            return go;
        }

        static Vector3 PrefabSize(string path)
        {
            var tmp = OfficeSceneBuilder.Spawn(path, null, Vector3.zero, 0f, 1f, 0f, false, null, null);
            if (tmp == null) return Vector3.one;
            var s = OfficeSceneBuilder.WorldBounds(tmp).size;
            Object.DestroyImmediate(tmp);
            return s;
        }

        static IEnumerable<(Vector3 a, Vector3 b, Vector3 c, Vector3 n, Material m)> Triangles(GameObject go)
        {
            foreach (var r in go.GetComponentsInChildren<MeshRenderer>(true))
            {
                var mf = r.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;
                var mesh = mf.sharedMesh;
                var v = mesh.vertices;
                var mats = r.sharedMaterials;
                var m = r.transform.localToWorldMatrix;
                float flip = m.determinant < 0f ? -1f : 1f;
                for (int s = 0; s < mesh.subMeshCount; s++)
                {
                    if (mesh.GetTopology(s) != MeshTopology.Triangles) continue;
                    var t = mesh.GetTriangles(s);
                    var mat = s < mats.Length ? mats[s] : null;
                    for (int i = 0; i + 2 < t.Length; i += 3)
                    {
                        var a = m.MultiplyPoint3x4(v[t[i]]);
                        var b = m.MultiplyPoint3x4(v[t[i + 1]]);
                        var c = m.MultiplyPoint3x4(v[t[i + 2]]);
                        yield return (a, b, c, Vector3.Cross(b - a, c - a) * (0.5f * flip), mat);
                    }
                }
            }
        }

        /// <summary>World height of the biggest upward-facing surface above knee height (a desk or counter top).</summary>
        static float TopSurfaceY(GameObject go)
        {
            var b = OfficeSceneBuilder.WorldBounds(go);
            var bins = new Dictionary<int, float>();
            foreach (var t in Triangles(go))
            {
                float ar = t.n.magnitude;
                if (ar <= 0f || t.n.y / ar < 0.9f) continue;
                float y = (t.a.y + t.b.y + t.c.y) / 3f;
                if (y < b.min.y + b.size.y * 0.3f) continue;
                int k = Mathf.RoundToInt(y * 100f);
                bins.TryGetValue(k, out var s);
                bins[k] = s + ar;
            }
            if (bins.Count == 0) return b.max.y;
            return bins.OrderByDescending(kv => kv.Value).First().Key / 100f;
        }

        /// <summary>Swaps the bright converted materials for faded, dusty ones (and switched-off screens).</summary>
        static void Age(GameObject go, Material force = null)
        {
            if (go == null) return;
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                var ms = r.sharedMaterials;
                for (int i = 0; i < ms.Length; i++)
                {
                    var m = ms[i];
                    if (m == null) continue;
                    if (force != null) { var tex = m.mainTexture; ms[i] = force; if (tex != null && force.mainTexture == null) { force.SetTexture("_BaseMap", tex); force.mainTexture = tex; } continue; }
                    if (!agedCache.TryGetValue(m.name, out var aged))
                    {
                        string baseName = m.name.StartsWith("Conv_") ? m.name.Substring(m.name.IndexOf('_', 5) + 1) : m.name;
                        if (baseName.ToLowerInvariant().Contains("screen"))
                            aged = OfficeSceneBuilder.Mat("Aged_Screen", null, new Color(0.035f, 0.045f, 0.045f), 0.85f);
                        else
                        {
                            var src = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : Color.white;
                            aged = OfficeSceneBuilder.Mat("Aged_" + baseName.Replace(' ', '_'), null,
                                                          new Color(src.r * 0.88f, src.g * 0.86f, src.b * 0.8f, 1f), 0.08f);
                            var tex = m.mainTexture;
                            if (tex != null) { aged.SetTexture("_BaseMap", tex); aged.mainTexture = tex; }
                        }
                        agedCache[m.name] = aged;
                    }
                    ms[i] = aged;
                }
                r.sharedMaterials = ms;
            }
        }

        /// <summary>Text material for the name plates: the font's own texture, but hidden behind walls like everything else.</summary>
        static Material SignTextMat(Font font)
        {
            if (font == null) return null;
            string path = MatDir + "/NamePlateText.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            var shader = Shader.Find("FindTheExit/World Text");
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            if (shader != null) mat.shader = shader;
            mat.mainTexture = font.material.mainTexture;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static Material DeadPlantMat() => OfficeSceneBuilder.Mat("Aged_DeadPlant", null, new Color(0.42f, 0.36f, 0.26f), 0.05f);

        // ------------------------------------------------------------------ small helpers

        static float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
        static float Yaw(Vector3 d) => Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;

        /// <summary>Tips something over (rotations in degrees about its own X and Z) and rests it on the floor.</summary>
        static void Topple(GameObject go, float aboutX, float aboutZ)
        {
            if (go == null) return;
            go.transform.rotation = go.transform.rotation * Quaternion.Euler(aboutX, 0f, aboutZ);
            var b = OfficeSceneBuilder.WorldBounds(go);
            go.transform.position += Vector3.up * (0.002f - b.min.y);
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

        static GameObject Prim(PrimitiveType type, string name, Transform parent, Vector3 pos, Vector3 scale, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            var col = go.GetComponent<Collider>();
            if (col != null) Object.DestroyImmediate(col);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            return go;
        }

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
            foreach (var r in scene.GetRootGameObjects())
            foreach (var l in r.GetComponentsInChildren<LevelLoop>(true))
                if (l.GetComponentInParent<LevelLoopCopy>(true) == null) return l;
            return null;
        }
    }
}
