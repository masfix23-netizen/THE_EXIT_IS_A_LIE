using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace FindTheExit.EditorTools
{
    /// <summary>
    /// Builds the last two rooms.
    ///
    /// • The Observation Room: two loops after the conference room's door appears, a door appears in the
    ///   conference room's north wall. Behind it, a dark concrete security room: a wall of monitors showing live
    ///   security cameras from around the building, a long control desk, a pulsing red light and an old terminal.
    /// • The Supervisor's Office: through the observation room's east door. A big executive office (meeting
    ///   table, the supervisor's desk, a lounge corner) with plenty of open floor left for puzzles.
    ///
    ///     ┌──────────────┐┌──────────────────────────────────────┐
    ///     │ ▣▣▣  ●  ▣▣▣  ││  meeting table         ┃             │
    ///     │ ═══console══ ││                        ┃   desk      │
    ///     │              ╞╡      (open floor)      ┃  ▐chair     │
    ///     │ ▣            ││                        ┃  bookcases  │
    ///     └──╡door╞──────┘│  sofa                  ┃             │
    ///      conference room└──────────────────────────────────────┘
    ///
    /// Menu: Find The Exit > Build Observation Room + Supervisor's Office. Runs by itself once per layout version.
    /// </summary>
    [InitializeOnLoad]
    public static class FinalRoomsBuilder
    {
        public const string ObsName = "Observation Room";
        public const string BossName = "Supervisor's Office";
        const string HiddenTag = " (hidden - cut by observation room door)";
        const string HiddenTagBoss = " (hidden - cut by supervisor's door)";
        const string PuzzleTag = "[Puzzle] ";   // keys, keycard... made by this builder outside its two rooms
        const int LayoutVersion = 2;
        const int ConferenceLoops = 2;   // the conference room appears 2 loops after the old-key door is unlocked...
        const int LoopsAfterConference = 2;   // ...the observation room 2 loops after that...
        const int LoopsAfterObservation = 2;  // ...and the supervisor's office 2 loops after that

        const string Liminal = "Assets/Art Packs/Kenney/Retro Textures Liminal/PNG/";
        const string VnbDir = "Assets/Art Packs/VNB Office Set/Prefabs/";
        const string KitDir = "Assets/Art Packs/Kenney/Furniture Kit/";
        const string OutDir = "Assets/FindTheExit/Generated/Final Rooms";
        const string LabelFontPath = "Assets/Art Packs/Kenney/UI Pack/Font/Kenney Future Narrow.ttf";
        const string PlateFontPath = "Assets/FindTheExit/Resources/Fonts/MAIN FONT.otf";
        const float VnbScale = 0.85f, Wall = 0.2f, DoorW = 1.1f, DoorH = 2.2f;

        // Inside sizes in metres. Both rooms are big on purpose: room for puzzles later.
        const float ObsLength = 12f, ObsDepth = 8f, ObsH = 3.4f;
        const float BossLength = 20f, BossDepth = 12f, BossH = 3.8f;   // depth: keeps its loop copy clear of the observation room

        static string AutoKey => "FindTheExit.FinalRoomsBuilt.v" + LayoutVersion + ":" + Application.dataPath;
        static System.Random rng;
        static int waits;
        static Font labelFont, plateFont;
        static Material labelMat, plateTextMat;

        static FinalRoomsBuilder()
        {
            if (Application.isBatchMode) return;
            if (!AutoBuildSwitch.Enabled) return;
            EditorApplication.delayCall += AutoBuildOnce;
            EditorApplication.playModeStateChanged += s => { if (s == PlayModeStateChange.EnteredEditMode) EditorApplication.delayCall += AutoBuildOnce; };
        }

        [MenuItem("Find The Exit/Build Observation Room + Supervisor's Office (rebuilds them)")]
        public static void BuildMenu()
        {
            var scene = SceneManager.GetActiveScene();
            string result = Build(scene);
            if (result.StartsWith("Built")) EditorSceneManager.SaveScene(scene);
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
            var scene = SceneManager.GetActiveScene();
            var loop = FindLoop(scene);
            if (loop == null || loop.level == null) return;
            if (loop.level.Find(ConferenceRoomBuilder.RootName) == null)   // the conference room comes first
            {
                if (waits++ < 60) EditorApplication.delayCall += AutoBuildOnce;
                return;
            }
            EditorPrefs.SetBool(AutoKey, true);
            string result = Build(scene);
            if (result.StartsWith("Built")) EditorSceneManager.SaveScene(scene);
            Debug.Log("[Find The Exit] " + result);
            File.WriteAllText("Logs/FinalRoomsReport.txt", result);
        }

        // ------------------------------------------------------------------ build

        public static string Build(Scene scene)
        {
            var loop = FindLoop(scene);
            if (loop == null || loop.level == null) return "Couldn't find the level. Run Find The Exit > Set Up Loop first.";
            var level = loop.level;
            var conf = level.Find(ConferenceRoomBuilder.RootName);
            if (conf == null) return "Build the conference room first (Find The Exit > Build Conference Room).";
            rng = new System.Random(5150);

            Undo.SetCurrentGroupName("Build final rooms");
            int undoGroup = Undo.GetCurrentGroup();
            Remove(level);
            if (!AssetDatabase.IsValidFolder(OutDir)) AssetDatabase.CreateFolder("Assets/FindTheExit/Generated", "Final Rooms");

            // --- 1. the conference room's north wall, and a clear stretch of it for the door
            var confShell = conf.Find("Shell");
            var walls = conf.GetComponentsInChildren<MeshFilter>(true)
                .Where(mf => mf.gameObject.activeInHierarchy && mf.name.StartsWith("Room_Wall_N") && LevelLoopSetup.IsBoxWall(mf))
                .Select(mf => (mf, b: LevelLoopSetup.WorldBounds(mf.gameObject)))
                .OrderByDescending(w => w.b.center.x).ToList();
            if (walls.Count == 0) return "Couldn't find the conference room's north wall.";
            float wallInner = walls.Min(w => w.b.min.z), wallOuter = walls.Max(w => w.b.max.z);
            var eastWalls = conf.GetComponentsInChildren<MeshFilter>(true).Where(mf => mf.name.StartsWith("Room_Wall_E"))
                .Select(mf => LevelLoopSetup.WorldBounds(mf.gameObject)).ToList();
            float confEast = eastWalls.Count > 0 ? eastWalls.Min(b => b.min.x) : walls.Max(w => w.b.max.x);

            var blockers = scene.GetRootGameObjects()
                .SelectMany(g => g.GetComponentsInChildren<Renderer>())
                .Where(r => r.GetComponentInParent<LevelLoopCopy>() == null && (confShell == null || !r.transform.IsChildOf(confShell)))
                .Select(r => r.bounds).ToList();
            MeshFilter wallMf = null;
            Bounds wb = default;
            float doorX = 0f;
            foreach (var w in walls)   // east end first: closest to where the room goes
            {
                for (float x = w.b.max.x - DoorW * 0.5f - 0.2f; x >= w.b.min.x + DoorW * 0.5f + 0.2f; x -= 0.05f)
                {
                    var clear = new Bounds(new Vector3(x, 1.1f, wallInner - 0.4f), new Vector3(DoorW + 0.3f, 1.8f, 0.7f));
                    if (blockers.Any(b => b.Intersects(clear))) continue;
                    wallMf = w.mf; wb = w.b; doorX = x;
                    break;
                }
                if (wallMf != null) break;
            }
            if (wallMf == null) return "Couldn't find a clear stretch of the conference room's north wall for the door " +
                                       "(something stands in front of it all along).";

            // --- 2. where everything goes: the observation room north of the conference room...
            float ox0 = Mathf.Min(confEast - 3.6f, doorX - 2f), ox1 = ox0 + ObsLength;   // inside faces
            float oz0 = wallOuter + Wall, oz1 = oz0 + ObsDepth;
            float ez = (oz0 + oz1) * 0.5f;
            float cx = (ox0 + ox1) * 0.5f;

            // ...and the supervisor's office behind the windows in the starting office's east wall.
            var office = level.Find("Office");
            if (office == null) return "Couldn't find \"Office\" in the level.";
            var east = OfficeEastWall(office, out float eIn, out float eOut, out float eZMin, out float eZMax);
            if (east.Count == 0) return "Couldn't find the starting office's east wall.";
            var officeCeiling = office.Find("Ceiling");
            float ceilTop = officeCeiling != null ? LevelLoopSetup.WorldBounds(officeCeiling.gameObject).max.y : 3.1f;
            float sx0 = eOut, sx1 = sx0 + BossLength;
            var confSouth = conf.GetComponentsInChildren<MeshFilter>(true).Where(mf => mf.name.StartsWith("Room_Wall_S"))
                .Select(mf => LevelLoopSetup.WorldBounds(mf.gameObject).min.z).DefaultIfEmpty(eZMax).Min();
            float sz1 = Mathf.Min(eZMax, confSouth) - Wall, sz0 = sz1 - BossDepth;   // its north wall stops at the conference room's

            // The door goes in the middle of the longest stretch of plain wall (between the windows), clear of furniture.
            var stretch = LongestStretch(east);
            float doorZ = float.NaN;
            for (float off = 0f; off < stretch.y - stretch.x && float.IsNaN(doorZ); off += 0.05f)
                foreach (float z in new[] { (stretch.x + stretch.y) * 0.5f + off, (stretch.x + stretch.y) * 0.5f - off })
                {
                    if (z - DoorW * 0.5f - 0.15f < stretch.x || z + DoorW * 0.5f + 0.15f > stretch.y) continue;
                    var clear = new Bounds(new Vector3(eIn - 0.4f, 1.1f, z), new Vector3(0.7f, 1.8f, DoorW + 0.3f));
                    if (blockers.Any(bb => bb.Intersects(clear))) continue;
                    doorZ = z;
                    break;
                }
            if (float.IsNaN(doorZ)) return "Couldn't find a clear stretch of the starting office's east wall for the supervisor's door.";

            var obs = NewRoot(ObsName, level, new Vector3(cx, 0f, ez));
            var boss = NewRoot(BossName, level, new Vector3((sx0 + sx1) * 0.5f, 0f, (sz0 + sz1) * 0.5f));

            labelFont = AssetDatabase.LoadAssetAtPath<Font>(LabelFontPath);
            plateFont = AssetDatabase.LoadAssetAtPath<Font>(PlateFontPath);
            labelMat = TextMat("Label", labelFont);
            plateTextMat = TextMat("Plate", plateFont);
            PrepareTextures("wall_concrete_dirt", "wall_concrete", "wall_concrete_small", "door_wood", "door_wood_ornate",
                            "ceiling_large", "ceiling_large_light_on");
            var frameMat = OfficeSceneBuilder.Mat("DoorFrame", null, new Color(0.12f, 0.12f, 0.13f), 0.5f);
            var silver = OfficeSceneBuilder.Mat("Key_Silver", null, new Color(0.75f, 0.77f, 0.8f), 0.85f);
            var gold = OfficeSceneBuilder.Mat("Key_Gold", null, new Color(0.85f, 0.65f, 0.2f), 0.85f);

            // --- 3. the doorway from the conference room (plain wall until its loop), locked by a card reader
            var revealed = new List<GameObject>();
            var opening = new Bounds(new Vector3(doorX, DoorH * 0.5f, wb.center.z), new Vector3(DoorW, DoorH, wb.size.z + 0.1f));
            var cutPieces = LevelLoopSetup.CutBox(wallMf, opening).ToList();
            foreach (var p in cutPieces) Undo.RegisterCreatedObjectUndo(p, "Cut observation room doorway");
            revealed.AddRange(cutPieces);
            Undo.RecordObject(wallMf.gameObject, "Hide cut wall");
            wallMf.gameObject.name += HiddenTag;
            wallMf.gameObject.SetActive(false);

            var obsDoors = Group(obs, "Doors");
            revealed.Add(Frame(obsDoors, "Observation door - frame", true, doorX, wallInner - 0.03f, oz0 + 0.03f, frameMat));
            var obsDoorMat = OfficeSceneBuilder.Mat("Obs_Door", Liminal + "door_wood.png", new Color(0.75f, 0.75f, 0.75f), 0.2f);
            var hinge = MaintenanceRoomBuilder.MakeDoor(obsDoors, "Observation room door", new Vector3(doorX, 0f, wb.center.z), Vector3.back, DoorW, DoorH, obsDoorMat);
            var obsDoor = hinge.gameObject.AddComponent<ExitDoor>();
            obsDoor.width = DoorW + 0.034f;
            obsDoor.lockedMessage = "It's locked. There's a card reader next to it.";
            revealed.Add(hinge.gameObject);
            // The reader goes on the conference room side, whichever side of the door is clear.
            float readerX = doorX + DoorW * 0.5f + 0.3f;
            if (blockers.Any(bb => bb.Intersects(new Bounds(new Vector3(readerX, 1.3f, wallInner - 0.2f), new Vector3(0.2f, 0.4f, 0.3f)))))
                readerX = doorX - DoorW * 0.5f - 0.3f;
            revealed.Add(CardReader(obsDoors, "Card reader (observation room)", new Vector3(readerX, 1.3f, wallInner), Vector3.back, obsDoor, "observation card reader"));

            // --- 4. the observation room
            var room = BuildObservationRoom(obs, ox0, ox1, oz0, oz1, wallOuter, doorX, ez, out var oLights);
            revealed.Add(oLights.gameObject);

            // --- 5. the supervisor's office, behind the windows, and its door with all its locks
            var bossRevealed = new List<GameObject>();
            var bossBefore = new List<GameObject>();
            var cutFaces = new List<Bounds>();
            var bossOpening = new Bounds(new Vector3((eIn + eOut) * 0.5f, DoorH * 0.5f, doorZ), new Vector3(eOut - eIn + 0.1f, DoorH, DoorW));
            foreach (var w in east.Where(w => w.b.size.y > 2f && w.b.min.z < bossOpening.max.z && w.b.max.z > bossOpening.min.z))
            {
                var pieces = LevelLoopSetup.CutBox(w.mf, bossOpening).ToList();
                foreach (var p in pieces) Undo.RegisterCreatedObjectUndo(p, "Cut supervisor's doorway");
                bossRevealed.AddRange(pieces);
                cutFaces.AddRange(pieces.Select(pc => LevelLoopSetup.WorldBounds(pc)));
                Undo.RecordObject(w.mf.gameObject, "Hide cut wall");
                w.mf.gameObject.name += HiddenTagBoss;
                w.mf.gameObject.SetActive(false);
                bossBefore.Add(w.mf.gameObject);
            }

            var bossDoors = Group(boss, "Doors");
            bossRevealed.Add(Frame(bossDoors, "Supervisor's door - frame", false, doorZ, eIn - 0.03f, eOut + 0.03f, frameMat));
            var bossDoorMat = OfficeSceneBuilder.Mat("Boss_Door", Liminal + "door_wood_ornate.png", Color.white, 0.3f);
            float hingeX = (eIn + eOut) * 0.5f;
            var bossHinge = MaintenanceRoomBuilder.MakeDoor(bossDoors, "Supervisor's office door", new Vector3(hingeX, 0f, doorZ), Vector3.left, DoorW, DoorH, bossDoorMat);
            var bossDoor = bossHinge.gameObject.AddComponent<ExitDoor>();
            bossDoor.width = DoorW + 0.034f;
            bossDoor.lockedUntilCode = true;
            bossDoor.lockedMessage = "It's locked. Very, very locked.";
            bossRevealed.Add(bossHinge.gameObject);
            bossRevealed.Add(NamePlate(bossDoors, "SUPERVISOR", new Vector3(eIn, DoorH + 0.32f, doorZ), Vector3.left, 1.3f));

            // Facing the door from the office: card reader on the right, keypad on the left, two padlocks on the door.
            bossRevealed.Add(CardReader(bossDoors, "Card reader (supervisor's door)", new Vector3(eIn, 1.3f, doorZ - DoorW * 0.5f - 0.3f), Vector3.left, bossDoor, "supervisor card reader"));
            var keypad = MakeKeypad(bossDoors, new Vector3(eIn, 1.35f, doorZ + DoorW * 0.5f + 0.35f), Vector3.left, bossDoor, room.codeNote);
            bossRevealed.Add(keypad);
            float doorFace = hingeX - 0.025f;
            Padlock(bossHinge, bossDoor, new Vector3(doorFace, 1.4f, doorZ - 0.36f), "silver_key", "the silver key", silver, "supervisor padlock silver");
            Padlock(bossHinge, bossDoor, new Vector3(doorFace, 1.05f, doorZ - 0.36f), "gold_key", "the gold key", gold, "supervisor padlock gold");

            var westFaces = east.Where(w => w.mf.gameObject.activeSelf).Select(w => w.b).Concat(cutFaces).ToList();
            BuildSupervisorsOffice(boss, sx0, sx1, sz0, sz1, doorZ, eIn, eOut, eZMin, ceilTop, westFaces, out var bossParts);
            bossRevealed.AddRange(bossParts);

            // --- 6. security cameras around the building, shown on the monitors
            int live = SetUpCameras(level, conf, obs, room, ox0, ox1, oz0, oz1, sx0, sx1, sz0, sz1, boss.Find("Lights"));

            // --- 7. drawers open like everywhere else (before the keys go in them)
            OfficeUpdates.SetUpOpenables(obs);
            OfficeUpdates.SetUpOpenables(boss);

            // --- 8. the keys and the keycard

            string lewy = SetUpLewy(scene, level, conf, gold, out var lewyCabinet);
            var silverKey = MakeKey("Silver key (supervisor's door)", "silver_key", "Silver key", room.cabinet != null ? room.cabinet : obs, silver);
            string silverAt = PlaceInDrawer(silverKey, room.cabinet) ? "in a drawer of the observation room's filing cabinet" : "NOT placed (no drawer found)";


            // --- 9. the switches: plain wall until their loops
            var reveal = obs.gameObject.AddComponent<LoopReveal>();
            reveal.afterKeyDoorUnlocked = true;
            reveal.firstLoop = ConferenceLoops + LoopsAfterConference;
            reveal.before = new[] { wallMf.gameObject };
            reveal.from = revealed.ToArray();
            var bossReveal = boss.gameObject.AddComponent<LoopReveal>();
            bossReveal.afterKeyDoorUnlocked = true;
            bossReveal.firstLoop = ConferenceLoops + LoopsAfterConference + LoopsAfterObservation;
            bossReveal.before = bossBefore.ToArray();
            bossReveal.from = bossRevealed.ToArray();

            // Your keyboards and mice, and mesh colliders on the chairs and desks.
            var touchUps = new StringBuilder();
            PropSwap.Apply(obs, touchUps);
            PropSwap.Apply(boss, touchUps);

            Undo.RegisterCreatedObjectUndo(obs.gameObject, "Build Observation Room");
            Undo.RegisterCreatedObjectUndo(boss.gameObject, "Build Supervisor's Office");
            Undo.CollapseUndoOperations(undoGroup);
            LevelLoopSetup.RefreshCopy(scene, true);
            EditorSceneManager.MarkSceneDirty(scene);

            int obsLoop = ConferenceLoops + LoopsAfterConference;
            return "Built the observation room and the supervisor's office!\n\n" +
                   "THE CHAIN\n" + lewy + "\n" +
                   "• The keycard opens the observation room: its door appears in the conference room's north wall " + obsLoop +
                   " loops after the old-key door is unlocked, with a card reader beside it.\n" +
                   "• Observation room: " + live + " live cameras, the supervisor's door code on a sticky note on the control desk, " +
                   "and the silver key " + silverAt + ".\n" +
                   "• The supervisor's office appears behind the windows in the starting office's east wall " + LoopsAfterObservation +
                   " loops after the observation room (loop " + (obsLoop + LoopsAfterObservation) + " after the old key). Its door needs " +
                   "the code (keypad), the keycard (reader) and both keys (silver and gold padlocks).\n" +
                   "• Notes are wiped when a keypad opens.\n\n" +
                   "The scene has been saved. Find The Exit > Build Observation Room + Supervisor's Office rebuilds all of this.";
        }
        // ------------------------------------------------------------------ the observation room

        class ObsParts { public ObservationRoom script; public Transform codeNote, cabinet; public List<(Vector3 c, Vector3 facing, float w, float h)> screens = new List<(Vector3, Vector3, float, float)>(); }

        static ObsParts BuildObservationRoom(Transform obs, float x0, float x1, float z0, float z1, float zSouthOuter, float doorX, float ez, out Transform lights)
        {
            var parts = new ObsParts();
            float cx = (x0 + x1) * 0.5f, H = ObsH;
            var shell = Group(obs, "Shell");
            var furniture = Group(obs, "Furniture");
            var decor = Group(obs, "Decor");
            lights = Group(obs, "Lights");

            var wallMat = OfficeSceneBuilder.Mat("Obs_Wall", Liminal + "wall_concrete_dirt.png", new Color(0.5f, 0.5f, 0.52f), 0.05f);
            var floorMat = OfficeSceneBuilder.Mat("Obs_Floor", Liminal + "wall_concrete.png", new Color(0.36f, 0.36f, 0.37f), 0.2f);
            var ceilMat = OfficeSceneBuilder.Mat("Obs_Ceiling", Liminal + "wall_concrete_small.png", new Color(0.3f, 0.3f, 0.31f), 0.05f);
            var metal = OfficeSceneBuilder.Mat("Obs_Metal", null, new Color(0.16f, 0.17f, 0.18f), 0.45f);
            var darkMetal = OfficeSceneBuilder.Mat("Obs_DarkMetal", null, new Color(0.06f, 0.065f, 0.07f), 0.4f);
            var deskTop = OfficeSceneBuilder.Mat("Obs_DeskTop", null, new Color(0.24f, 0.25f, 0.26f), 0.35f);
            var panelMat = OfficeSceneBuilder.Mat("Obs_Panel", null, new Color(0.2f, 0.21f, 0.22f), 0.3f);
            var bezel = OfficeSceneBuilder.Mat("Obs_Bezel", null, new Color(0.07f, 0.07f, 0.075f), 0.35f);
            var red = OfficeSceneBuilder.Mat("Obs_LedRed", null, new Color(0.5f, 0.05f, 0.04f), 0.6f, new Color(1f, 0.08f, 0.05f) * 2f);
            var green = OfficeSceneBuilder.Mat("Obs_LedGreen", null, new Color(0.05f, 0.4f, 0.1f), 0.6f, new Color(0.1f, 1f, 0.25f) * 1.6f);
            var amber = OfficeSceneBuilder.Mat("Obs_LedAmber", null, new Color(0.5f, 0.3f, 0.05f), 0.6f, new Color(1f, 0.6f, 0.1f) * 1.6f);
            var off = OfficeSceneBuilder.Mat("Obs_LedOff", null, new Color(0.12f, 0.1f, 0.1f), 0.6f);
            var alarmMat = OfficeSceneBuilder.Mat("Obs_Alarm", null, new Color(0.6f, 0.05f, 0.04f), 0.7f, new Color(1f, 0.05f, 0.03f) * 2f);
            var crtMat = OfficeSceneBuilder.Mat("Obs_Crt", null, new Color(0.55f, 0.53f, 0.47f), 0.3f);
            var termScreen = OfficeSceneBuilder.Mat("Obs_TerminalScreen", null, new Color(0.01f, 0.05f, 0.02f), 0.85f, new Color(0.03f, 0.22f, 0.07f));
            Vector2 tile = new Vector2(2f, 2f);

            // Shell.
            Box(shell, "Room_Floor", x0 - Wall, x1 + Wall, -0.1f, 0f, zSouthOuter, z1 + Wall, floorMat, tile);
            Box(shell, "Room_Ceiling", x0 - Wall, x1 + Wall, H, H + 0.1f, zSouthOuter, z1 + Wall, ceilMat, tile);
            Box(shell, "Room_Wall_W", x0 - Wall, x0, 0f, H, zSouthOuter, z1 + Wall, wallMat, tile);
            Box(shell, "Room_Wall_N", x0, x1, 0f, H, z1, z1 + Wall, wallMat, tile);
            WallAlongX(shell, "Room_Wall_S", x0, x1, zSouthOuter, z0, H, doorX, wallMat, tile);
            Box(shell, "Room_Wall_E", x1, x1 + Wall, 0f, H, zSouthOuter, z1 + Wall, wallMat, tile);
            Box(shell, "Skirting", x0, x1, 0f, 0.1f, z1 - 0.02f, z1, darkMetal, Vector2.one, false);

            // Cable trays along the ceiling.
            Box(decor, "Cable tray", x0, x1, H - 0.2f, H - 0.12f, z0 + 1.1f, z0 + 1.35f, darkMetal, Vector2.one, false);
            Box(decor, "Cable tray", x0, x1, H - 0.2f, H - 0.12f, z1 - 1.9f, z1 - 1.65f, darkMetal, Vector2.one, false);
            Box(decor, "Pipe", x0 + 0.15f, x0 + 0.27f, 0f, H, z1 - 0.3f, z1 - 0.18f, metal, Vector2.one, false);

            // --- the monitor wall: two rows of screens either side of the red light
            foreach (var (y0, y1) in new[] { (1.25f, 2.15f), (2.3f, 3.2f) })
                foreach (float side in new[] { -1f, 1f })
                    for (int k = 0; k < 3; k++)
                    {
                        float sc = cx + side * (0.5f + 0.7f + k * 1.52f);
                        parts.screens.Add((new Vector3(sc, (y0 + y1) * 0.5f, z1), Vector3.back, 1.4f, y1 - y0));
                    }
            // ...and two more on the west wall.
            foreach (float dz in new[] { -0.85f, 0.85f })
                parts.screens.Add((new Vector3(x0, 1.8f, ez + dz), Vector3.right, 1.5f, 0.9f));
            foreach (var s in parts.screens)
            {
                Vector3 right = Vector3.Cross(Vector3.up, -s.facing);
                Vector3 a = s.c - right * (s.w * 0.5f) - Vector3.up * (s.h * 0.5f);
                Vector3 b = s.c + right * (s.w * 0.5f) + Vector3.up * (s.h * 0.5f) + s.facing * 0.14f;
                Box(decor, "Monitor", a.x, b.x, a.y, b.y, a.z, b.z, bezel, Vector2.one, false);
            }

            // The red light, between the screens.
            var alarm = Prim(PrimitiveType.Cylinder, "Red light", decor, new Vector3(cx, 2.75f, z1 - 0.09f), new Vector3(0.22f, 0.07f, 0.22f), alarmMat);
            alarm.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            Box(decor, "Red light base", cx - 0.15f, cx + 0.15f, 2.6f, 2.9f, z1 - 0.03f, z1, darkMetal, Vector2.one, false);
            Prim(PrimitiveType.Cube, "Intercom", decor, new Vector3(cx, 1.7f, z1 - 0.04f), new Vector3(0.3f, 0.45f, 0.08f), metal);
            for (int i = 0; i < 5; i++)
                Prim(PrimitiveType.Cube, "Intercom grille", decor, new Vector3(cx, 1.8f - i * 0.05f, z1 - 0.085f), new Vector3(0.22f, 0.015f, 0.01f), darkMetal);
            Prim(PrimitiveType.Cube, "Intercom light", decor, new Vector3(cx, 1.53f, z1 - 0.085f), new Vector3(0.03f, 0.03f, 0.01f), green);

            // --- the control desk, all along the monitor wall
            float dz0 = z1 - 1.16f, panelZ = z1 - 0.36f, backZ = z1 - 0.16f;
            float dx0 = x0 + 1.1f, dx1 = x1 - 1.1f;
            var desk = new GameObject("Control desk").transform;
            desk.SetParent(furniture, false);
            Box(desk, "Desk_Kick", dx0 + 0.05f, dx1 - 0.05f, 0f, 0.08f, dz0 + 0.12f, backZ, darkMetal, Vector2.one);
            Box(desk, "Desk_Base", dx0, dx1, 0.08f, 0.76f, dz0 + 0.05f, backZ, metal, Vector2.one);
            Box(desk, "Desk_Top", dx0 - 0.03f, dx1 + 0.03f, 0.76f, 0.82f, dz0, backZ, deskTop, Vector2.one);
            Box(desk, "Desk_Panel", dx0, dx1, 0.82f, 1.14f, panelZ, backZ, panelMat, Vector2.one);
            Box(desk, "Desk_Panel_Lip", dx0, dx1, 1.14f, 1.17f, panelZ - 0.02f, backZ, darkMetal, Vector2.one, false);

            // Lights and dials on the panel's front.
            Material[] ledMats = { red, green, amber, off, green, off };
            for (float sx = dx0 + 0.25f; sx < dx1 - 0.5f; sx += 0.9f)
            {
                int n = 4 + rng.Next(5);
                for (int row = 0; row < 2; row++)
                    for (int i = 0; i < n; i++)
                    {
                        float lx = sx + i * 0.06f, ly = 0.9f + row * 0.07f;
                        Box(desk, "Light", lx - 0.012f, lx + 0.012f, ly - 0.012f, ly + 0.012f, panelZ - 0.012f, panelZ, ledMats[rng.Next(ledMats.Length)], Vector2.one, false);
                    }
                for (int i = 0; i < 2; i++)
                {
                    var dial = Prim(PrimitiveType.Cylinder, "Dial", desk, new Vector3(sx + n * 0.06f + 0.08f + i * 0.11f, 0.95f, panelZ - 0.012f), new Vector3(0.07f, 0.012f, 0.07f), darkMetal);
                    dial.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
                }
            }

            // Three operator places: the terminal in the middle, old monitors either side.
            float top = 0.82f;
            foreach (float px in new[] { cx - 3.3f, cx, cx + 3.3f })
            {
                Vnb("Office/old_keyboard", furniture, new Vector3(px, top, dz0 + 0.14f), 180f + R(-4f, 4f), false);
                Vnb("Office/office_chair", furniture, new Vector3(px + R(-0.15f, 0.15f), 0f, dz0 - 0.55f), R(-15f, 15f));
                if (px != cx) Vnb(rng.NextDouble() < 0.5 ? "Office/old_monitor" : "Office/old_monitor_2", furniture, new Vector3(px, top, dz0 + 0.5f), 180f, false);
            }
            Vnb("Office/phone", decor, new Vector3(cx + 1.4f, top, dz0 + 0.3f), 160f, false);
            Vnb("Office/pile_of_paper_small", decor, new Vector3(cx - 1.5f, top, dz0 + 0.35f), R(0f, 360f), false);
            Vnb("Office/paper_stray", decor, new Vector3(cx - 4.6f, top, dz0 + 0.3f), R(0f, 360f), false);
            Vnb("Office/paper_stray_alt", decor, new Vector3(cx + 2.2f, top, dz0 + 0.25f), R(0f, 360f), false);
            Vnb("Food/coffee_cup", decor, new Vector3(cx + 3.9f, top, dz0 + 0.3f), R(0f, 360f), false);
            Vnb("Office/notepad", decor, new Vector3(cx - 2.6f, top, dz0 + 0.22f), R(-20f, 20f), false);
            Vnb("Office/pen", decor, new Vector3(cx - 2.45f, top, dz0 + 0.25f), R(0f, 360f), false);
            // The supervisor's door code is written on this one.
            var codeNote = Vnb("Deco/sticky_note_b", decor, new Vector3(cx + 0.75f, top, dz0 + 0.3f), 180f + R(-20f, 20f), false);
            if (codeNote != null) { codeNote.name = "Sticky note (supervisor's door code)"; parts.codeNote = codeNote.transform; }

            // The terminal: an old beige CRT with green writing.
            float tz0 = dz0 + 0.3f, tz1 = dz0 + 0.76f;
            Box(desk, "Terminal", cx - 0.3f, cx + 0.3f, top, top + 0.5f, tz0, tz1, crtMat, Vector2.one);
            var scr = Prim(PrimitiveType.Quad, "Terminal screen", desk, new Vector3(cx, top + 0.27f, tz0 - 0.002f), new Vector3(0.46f, 0.34f, 1f), termScreen);
            scr.transform.rotation = Quaternion.identity;
            var term = Text(desk, "Terminal text", "> WATCHING EMPLOYEE", new Vector3(cx - 0.21f, top + 0.42f, tz0 - 0.004f), Vector3.back,
                            0.03f, new Color(0.35f, 1f, 0.45f), labelMat, labelFont, TextAnchor.UpperLeft);
            Box(desk, "Terminal keys", cx - 0.25f, cx + 0.25f, top, top + 0.035f, dz0 + 0.05f, dz0 + 0.24f, crtMat, Vector2.one, false);

            // West side: filing cabinets under the side screens; a whiteboard by the door to the supervisor.
            var cab1 = Vnb("Furniture/file_cabinet_medium", furniture, new Vector3(x0 + 0.3f, 0f, z0 + 0.8f), 90f);
            SnapX(cab1, x0, 1f);
            if (cab1 != null) parts.cabinet = cab1.transform;
            var cab2 = Vnb("Furniture/file_cabinet_small", furniture, new Vector3(x0 + 0.3f, 0f, z0 + 1.5f), 90f);
            SnapX(cab2, x0, 1f);
            var board = Vnb("Furniture/whiteboard_wall", decor, new Vector3(x1 - 2.6f, 0.85f, z0 + 0.1f), 0f, false);
            SnapZ(board, z0, 1f);
            Kit("Coat Rack Standing", "coatRackStanding", decor, new Vector3(x1 - 0.4f, 0f, z0 + 0.4f), R(0f, 360f), 1.75f);
            Vnb("Deco/trash_bin", decor, new Vector3(dx1 + 0.4f, 0f, dz0 + 0.3f), R(0f, 360f));

            // Lights: one dim lamp, a glow off the screens, the terminal's green, and the pulsing red light.
            Box(decor, "Lamp cord", cx - 0.01f, cx + 0.01f, H - 0.55f, H, ez + 0.49f, ez + 0.51f, darkMetal, Vector2.one, false);
            Prim(PrimitiveType.Cylinder, "Lamp shade", decor, new Vector3(cx, H - 0.6f, ez + 0.5f), new Vector3(0.4f, 0.06f, 0.4f), darkMetal);
            var bulbMat = OfficeSceneBuilder.Mat("Obs_Bulb", null, Color.white, 0.5f, new Color(1f, 0.95f, 0.85f) * 2f);
            Prim(PrimitiveType.Sphere, "Lamp bulb", decor, new Vector3(cx, H - 0.7f, ez + 0.5f), Vector3.one * 0.09f, bulbMat);
            OfficeSceneBuilder.AddLight("Lamp", lights, new Vector3(cx, H - 0.8f, ez + 0.5f), LightType.Point, new Color(0.85f, 0.9f, 1f), 0.5f, 6.5f, false);
            OfficeSceneBuilder.AddLight("Screen glow", lights, new Vector3(cx - 3.2f, 1.9f, z1 - 1.4f), LightType.Point, new Color(0.55f, 0.7f, 0.75f), 0.45f, 4.2f, false);
            OfficeSceneBuilder.AddLight("Screen glow", lights, new Vector3(cx + 3.2f, 1.9f, z1 - 1.4f), LightType.Point, new Color(0.55f, 0.7f, 0.75f), 0.45f, 4.2f, false);
            OfficeSceneBuilder.AddLight("Terminal glow", lights, new Vector3(cx, top + 0.3f, tz0 - 0.4f), LightType.Point, new Color(0.2f, 1f, 0.35f), 0.4f, 2f, false);
            var alarmLight = OfficeSceneBuilder.AddLight("Red light", lights, new Vector3(cx, 2.75f, z1 - 0.45f), LightType.Point, new Color(1f, 0.1f, 0.06f), 1.5f, 5.5f, false);

            parts.script = obs.gameObject.AddComponent<ObservationRoom>();
            parts.script.alarm = alarmLight;
            parts.script.alarmBulb = alarm.GetComponent<Renderer>();
            parts.script.terminal = term;
            return parts;
        }

        // ------------------------------------------------------------------ the supervisor's office

        /// <summary>
        /// The room east of the starting office. Its west wall is the office's own east wall (with your windows in it),
        /// so it only adds a wood facing on this side, the wall above the office ceiling, and the bit south of the office.
        /// </summary>
        static void BuildSupervisorsOffice(Transform boss, float x0, float x1, float z0, float z1, float ez, float eIn, float eOut,
                                           float eZMin, float ceilTop, List<Bounds> westFaces, out List<GameObject> parts)
        {
            float H = BossH, cz = (z0 + z1) * 0.5f;
            var shell = Group(boss, "Shell");
            var furniture = Group(boss, "Furniture");
            var decor = Group(boss, "Decor");
            var lights = Group(boss, "Lights");
            parts = new List<GameObject> { shell.gameObject, furniture.gameObject, decor.gameObject, lights.gameObject };

            var floorMat = OfficeSceneBuilder.Mat("Boss_Floor", MakeTexture("Wood floor", WoodFloor()), Color.white, 0.45f);
            var wallMat = OfficeSceneBuilder.Mat("Boss_Wall", MakeTexture("Wood block wall", WoodBlocks()), Color.white, 0.25f);
            var ceilMat = OfficeSceneBuilder.Mat("Boss_Ceiling", Liminal + "ceiling_large.png", Color.white, 0.05f);
            var darkWood = OfficeSceneBuilder.Mat("Boss_DarkWood", null, new Color(0.16f, 0.09f, 0.06f), 0.6f);
            var trim = OfficeSceneBuilder.Mat("Boss_Trim", null, new Color(0.06f, 0.05f, 0.045f), 0.5f);
            var gloss = OfficeSceneBuilder.Mat("Boss_BlackGloss", null, new Color(0.025f, 0.025f, 0.03f), 0.9f);
            var glow = OfficeSceneBuilder.Mat("Boss_TableGlow", null, new Color(0.2f, 0.15f, 0.6f), 0.5f, new Color(0.35f, 0.25f, 1f) * 2.5f);
            var glass = OfficeSceneBuilder.Mat("Boss_WindowGlass", null, new Color(0.7f, 0.75f, 0.8f), 0.9f, new Color(0.75f, 0.8f, 0.85f) * 0.9f);
            var slatMat = OfficeSceneBuilder.Mat("Boss_Blinds", null, new Color(0.62f, 0.6f, 0.56f), 0.3f);
            var brass = OfficeSceneBuilder.Mat("Boss_Brass", null, new Color(0.6f, 0.45f, 0.18f), 0.75f);
            Vector2 tile = new Vector2(2.4f, 2.4f);

            // Shell.
            Box(shell, "Room_Floor", x0, x1 + Wall, -0.1f, 0f, z0 - Wall, z1 + Wall, floorMat, tile);
            Box(shell, "Room_Ceiling", eIn, x1 + Wall, H, H + 0.1f, z0 - Wall, z1 + Wall, ceilMat, new Vector2(1.5f, 1.5f));
            float officeSouth = eZMin - Wall;   // the office's south wall covers the corner
            Box(shell, "Room_Wall_W_South", eIn, eOut, 0f, H, z0 - Wall, officeSouth, wallMat, tile);
            Box(shell, "Room_Wall_W_Top", eIn, eOut, ceilTop, H, officeSouth, z1 + Wall, wallMat, tile);
            // A wood facing over the office wall on this side, leaving its windows and the door open.
            foreach (var f in westFaces)
                Box(shell, "Wall facing", eOut, eOut + 0.015f, f.min.y, f.max.y, f.min.z, f.max.z, wallMat, tile, false);
            Box(shell, "Wall facing", eOut, eOut + 0.015f, Mathf.Min(ceilTop, westFaces.Count > 0 ? westFaces.Max(f => f.max.y) : ceilTop), H, eZMin, z1, wallMat, tile, false);
            Box(shell, "Room_Wall_E", x1, x1 + Wall, 0f, H, z0 - Wall, z1 + Wall, wallMat, tile);
            Box(shell, "Room_Wall_N", x0, x1, 0f, H, z1, z1 + Wall, wallMat, tile);
            Box(shell, "Room_Wall_S", x0, x1, 0f, H, z0 - Wall, z0, wallMat, tile);
            // Skirting boards.
            Box(shell, "Skirting", x0, x1, 0f, 0.12f, z1 - 0.025f, z1, trim, Vector2.one, false);
            Box(shell, "Skirting", x0, x1, 0f, 0.12f, z0, z0 + 0.025f, trim, Vector2.one, false);
            Box(shell, "Skirting", x1 - 0.025f, x1, 0f, 0.12f, z0, z1, trim, Vector2.one, false);
            Box(shell, "Skirting", x0, x0 + 0.025f, 0f, 0.12f, z0, ez - DoorW * 0.5f, trim, Vector2.one, false);
            Box(shell, "Skirting", x0, x0 + 0.025f, 0f, 0.12f, ez + DoorW * 0.5f, z1, trim, Vector2.one, false);

            // Two dark pillars and a beam split off the supervisor's own corner.
            float px = x1 - 6.8f;
            Box(shell, "Pillar", px - 0.3f, px + 0.3f, 0f, H, z0, z0 + 0.6f, trim, Vector2.one);
            Box(shell, "Pillar", px - 0.3f, px + 0.3f, 0f, H, z1 - 0.6f, z1, trim, Vector2.one);
            Box(shell, "Beam", px - 0.3f, px + 0.3f, H - 0.4f, H, z0, z1, trim, Vector2.one, false);
            for (float sy = 0.25f; sy < H - 0.5f; sy += 0.18f)
                foreach (float pz in new[] { z0 + 0.3f, z1 - 0.3f })
                    Box(decor, "Pillar slat", px - 0.33f, px + 0.33f, sy, sy + 0.05f, pz - 0.27f, pz + 0.27f, darkWood, Vector2.one, false);

            // --- the supervisor's desk, facing the door
            float dx = x1 - 3.2f, dz = cz;
            var desk = new GameObject("Supervisor's desk").transform;
            desk.SetParent(furniture, false);
            Box(desk, "Top", dx - 0.55f, dx + 0.55f, 0.74f, 0.79f, dz - 1.35f, dz + 1.35f, darkWood, Vector2.one);
            foreach (float s in new[] { -1f, 1f })
            {
                float pz0 = dz + s * 0.75f, pz1 = dz + s * 1.3f;
                Box(desk, "Pedestal", dx - 0.48f, dx + 0.48f, 0.06f, 0.74f, Mathf.Min(pz0, pz1), Mathf.Max(pz0, pz1), darkWood, Vector2.one);
                Box(desk, "Plinth", dx - 0.46f, dx + 0.46f, 0f, 0.06f, Mathf.Min(pz0, pz1) + 0.02f, Mathf.Max(pz0, pz1) - 0.02f, trim, Vector2.one, false);
                // Raised panels on the front, like old executive desks.
                foreach (var (y0, y1) in new[] { (0.14f, 0.4f), (0.46f, 0.68f) })
                    Box(desk, "Panel", dx - 0.5f, dx - 0.48f, y0, y1, Mathf.Min(pz0, pz1) + 0.06f, Mathf.Max(pz0, pz1) - 0.06f, trim, Vector2.one, false);
            }
            Box(desk, "Modesty panel", dx - 0.46f, dx - 0.42f, 0.2f, 0.74f, dz - 0.75f, dz + 0.75f, darkWood, Vector2.one);
            Box(desk, "Panel", dx - 0.48f, dx - 0.46f, 0.3f, 0.66f, dz - 0.6f, dz + 0.6f, trim, Vector2.one, false);
            float top = 0.79f;
            Vnb("Office/standard_office_chair_1", furniture, new Vector3(dx + 0.95f, 0f, dz), -90f);
            Vnb("Office/office_chair", furniture, new Vector3(dx - 1.25f, 0f, dz - 0.6f), 90f + R(-10f, 10f));
            Vnb("Office/office_chair", furniture, new Vector3(dx - 1.25f, 0f, dz + 0.6f), 90f + R(-10f, 10f));
            Vnb("Office/new_monitor", decor, new Vector3(dx - 0.25f, top, dz + 0.5f), 90f, false);
            Vnb("Office/new_keyboard", decor, new Vector3(dx + 0.15f, top, dz + 0.5f), 90f, false);
            Vnb("Office/new_mouse", decor, new Vector3(dx + 0.15f, top, dz + 0.9f), 90f, false);
            Vnb("Office/phone", decor, new Vector3(dx + 0.15f, top, dz - 0.85f), -70f, false);
            Vnb("Furniture/lamp_small", decor, new Vector3(dx + 0.3f, top, dz - 1.15f), -90f, false);
            Vnb("Office/pile_of_paper_small", decor, new Vector3(dx - 0.1f, top, dz - 0.35f), R(-15f, 15f), false);
            Vnb("Office/pencil_holder", decor, new Vector3(dx + 0.3f, top, dz + 1.15f), 0f, false);
            Vnb("Office/stapler", decor, new Vector3(dx + 0.05f, top, dz - 0.05f), R(0f, 360f), false);
            // His name plate, for visitors to read.
            Box(decor, "Desk plate", dx - 0.42f, dx - 0.36f, top, top + 0.07f, dz - 0.28f, dz + 0.28f, brass, Vector2.one, false);
            Text(decor, "Desk plate text", "THE SUPERVISOR", new Vector3(dx - 0.423f, top + 0.035f, dz), Vector3.left, 0.04f,
                 new Color(0.08f, 0.06f, 0.03f), plateTextMat, plateFont, TextAnchor.MiddleCenter, 0.5f);
            OfficeSceneBuilder.AddLight("Desk lamp", lights, new Vector3(dx + 0.3f, top + 0.45f, dz - 1.15f), LightType.Point, new Color(1f, 0.8f, 0.55f), 0.6f, 2.5f, false);

            // Behind him: bookshelves either side of a big painting, plants in the corners, a rug under it all.
            foreach (float s in new[] { -1f, 1f })
            {
                var shelf = Vnb("Furniture/bookshelf", furniture, new Vector3(x1 - 0.3f, 0f, dz + s * 2.3f), -90f);
                SnapX(shelf, x1, -1f);
                Vnb("Deco/bigger_bamboo_deco", decor, new Vector3(x1 - 0.5f, 0f, s < 0 ? z0 + 0.5f : z1 - 0.5f), R(0f, 360f));
            }
            var painting = Vnb("Deco/big_painting", decor, new Vector3(x1 - 0.05f, 1.35f, dz), -90f, false);
            SnapX(painting, x1, -1f);
            Vnb("Deco/rug_a", decor, new Vector3(dx - 0.8f, 0.002f, dz), 90f, false);

            // --- the meeting table near the windows: black and glossy, with a glow underneath
            float tx = x0 + (px - 0.3f - x0) * 0.5f, tz = z1 - 2.6f, tl = 6.2f, tw = 1.4f;
            var table = new GameObject("Meeting table").transform;
            table.SetParent(furniture, false);
            Box(table, "Top", tx - tl * 0.5f, tx + tl * 0.5f, 0.72f, 0.77f, tz - tw * 0.5f, tz + tw * 0.5f, gloss, Vector2.one);
            Box(table, "Glow", tx - tl * 0.5f + 0.25f, tx + tl * 0.5f - 0.25f, 0.68f, 0.72f, tz - tw * 0.5f + 0.15f, tz + tw * 0.5f - 0.15f, glow, Vector2.one, false);
            foreach (float s in new[] { -1f, 1f })
                Box(table, "Leg", tx + s * tl * 0.32f - 0.3f, tx + s * tl * 0.32f + 0.3f, 0f, 0.68f, tz - 0.35f, tz + 0.35f, gloss, Vector2.one);
            for (int i = 0; i < 5; i++)
            {
                float cxp = tx - tl * 0.5f + tl * (i + 0.5f) / 5f;
                Vnb("Office/office_chair", furniture, new Vector3(cxp + R(-0.05f, 0.05f), 0f, tz - tw * 0.5f - 0.4f), R(-10f, 10f));
                Vnb("Office/office_chair", furniture, new Vector3(cxp + R(-0.05f, 0.05f), 0f, tz + tw * 0.5f + 0.4f), 180f + R(-10f, 10f));
            }
            Vnb("Office/office_chair", furniture, new Vector3(tx - tl * 0.5f - 0.45f, 0f, tz), 90f);
            Vnb("Office/notepad", decor, new Vector3(tx - 1.5f, 0.77f, tz - 0.4f), R(-15f, 15f), false);
            Vnb("Office/notepad", decor, new Vector3(tx + 0.9f, 0.77f, tz + 0.4f), 180f + R(-15f, 15f), false);
            Vnb("Food/cup_filled", decor, new Vector3(tx - 1.2f, 0.77f, tz - 0.35f), R(0f, 360f), false);
            Vnb("Office/phone", decor, new Vector3(tx, 0.77f, tz), R(0f, 360f), false);
            OfficeSceneBuilder.AddLight("Table glow", lights, new Vector3(tx, 0.3f, tz), LightType.Point, new Color(0.4f, 0.3f, 1f), 1.2f, 2.8f, false);

            // Windows with the blinds down, behind the table.
            foreach (float wx in new[] { tx - 1.9f, tx + 1.9f })
            {
                float ww = 2f, wy0 = 1.0f, wy1 = 2.7f;
                Box(decor, "Window glass", wx - ww * 0.5f, wx + ww * 0.5f, wy0, wy1, z1 - 0.01f, z1, glass, Vector2.one, false);
                Box(decor, "Window frame", wx - ww * 0.5f - 0.06f, wx + ww * 0.5f + 0.06f, wy0 - 0.06f, wy0, z1 - 0.07f, z1, trim, Vector2.one, false);
                Box(decor, "Window frame", wx - ww * 0.5f - 0.06f, wx + ww * 0.5f + 0.06f, wy1, wy1 + 0.06f, z1 - 0.07f, z1, trim, Vector2.one, false);
                Box(decor, "Window frame", wx - ww * 0.5f - 0.06f, wx - ww * 0.5f, wy0, wy1, z1 - 0.07f, z1, trim, Vector2.one, false);
                Box(decor, "Window frame", wx + ww * 0.5f, wx + ww * 0.5f + 0.06f, wy0, wy1, z1 - 0.07f, z1, trim, Vector2.one, false);
                for (float sy = wy0 + 0.04f; sy < wy1 - 0.02f; sy += 0.075f)
                    Box(decor, "Blind slat", wx - ww * 0.5f + 0.01f, wx + ww * 0.5f - 0.01f, sy, sy + 0.05f, z1 - 0.05f, z1 - 0.035f, slatMat, Vector2.one, false);
            }

            // --- a lounge corner: sofa, armchair, coffee table, rug, floor lamp
            float lx = x0 + 4.6f;
            var sofa = Kit("Lounge Sofa Long", "loungeSofaLong", furniture, new Vector3(lx, 0f, z0 + 0.5f), 0f, 0.85f);
            SnapZ(sofa, z0, 1f);
            Kit("Lounge Chair", "loungeChair", furniture, new Vector3(lx + 2.3f, 0f, z0 + 1.9f), -90f + R(-10f, 10f), 0.85f);
            var coffee = Vnb("Furniture/coffee_table", furniture, new Vector3(lx, 0f, z0 + 1.9f), 0f);
            Vnb("Deco/rug_b", decor, new Vector3(lx, 0.002f, z0 + 1.7f), 0f, false);
            if (coffee != null)
                Vnb("Deco/pile_of_books_(organized)", decor, new Vector3(lx - 0.2f, OfficeSceneBuilder.WorldBounds(coffee).max.y, z0 + 1.9f), R(0f, 360f), false);
            Kit("Lamp Round Floor", "lampRoundFloor", decor, new Vector3(lx - 1.7f, 0f, z0 + 0.4f), 0f, 1.65f);
            OfficeSceneBuilder.AddLight("Floor lamp", lights, new Vector3(lx - 1.7f, 1.5f, z0 + 0.45f), LightType.Point, new Color(1f, 0.82f, 0.6f), 0.7f, 3f, false);
            Vnb("Deco/nature_deco_plant", decor, new Vector3(x0 + 0.5f, 0f, z0 + 0.5f), R(0f, 360f));
            Vnb("Deco/nature_deco_plant", decor, new Vector3(x0 + 0.5f, 0f, z1 - 0.5f), R(0f, 360f));

            // A bookcase by the door, paintings on the walls, a clock above the door.
            // (The west wall has the windows and the door in it, so most things go on the other walls.)
            var books = Kit("Bookcase Closed Doors", "bookcaseClosedDoors", furniture, new Vector3(lx + 4.2f, 0f, z0 + 0.3f), 0f, 2.0f);
            SnapZ(books, z0, 1f);
            var p1 = Vnb("Deco/small_painting", decor, new Vector3(lx + 6.6f, 1.45f, z0 + 0.05f), 0f, false);
            SnapZ(p1, z0, 1f);
            var p2 = Vnb("Deco/small_painting_2", decor, new Vector3(x0 + 0.05f, 1.45f, z0 + 1.3f), 90f, false);
            SnapX(p2, x0 + 0.015f, 1f);
            var clock = Vnb("Office/clock", decor, new Vector3(x0 + 0.05f, DoorH + 0.35f, ez), 90f, false);
            SnapX(clock, x0 + 0.015f, 1f);

            // Ceiling lights: six panels, kept back from the walls so they don't shine through into the office or conference room.
            foreach (float lxp in new[] { x0 + 4.5f, x0 + 9f, x0 + 13.5f })
                foreach (float lzp in new[] { z0 + 4f, z1 - 4f })
                {
                    Panel(lights, new Vector3(lxp, H, lzp), 1.2f);
                    OfficeSceneBuilder.AddLight("Ceiling light", lights, new Vector3(lxp, H - 0.3f, lzp), LightType.Point, new Color(1f, 0.94f, 0.84f), 1.1f, 5.5f, false);
                }
        }

        // ------------------------------------------------------------------ security cameras

        /// <summary>Puts a security camera high in a corner of each part of the building, each drawing to its own monitor.</summary>
        static int SetUpCameras(Transform level, Transform conf, Transform obs, ObsParts room,
                                float ox0, float ox1, float oz0, float oz1, float sx0, float sx1, float sz0, float sz1,
                                Transform bossParent)
        {
            Physics.SyncTransforms();
            var cams = Group(obs, "Security cameras");
            var body = OfficeSceneBuilder.Mat("Cam_Body", null, new Color(0.82f, 0.82f, 0.8f), 0.4f);
            var lens = OfficeSceneBuilder.Mat("Cam_Lens", null, new Color(0.02f, 0.02f, 0.025f), 0.9f);
            var led = OfficeSceneBuilder.Mat("Obs_LedRed", null, new Color(0.5f, 0.05f, 0.04f), 0.6f, new Color(1f, 0.08f, 0.05f) * 2f);

            var spots = new List<(string label, Vector3 pos, Vector3 look)>();
            var aband = level.Find("Abandoned Department");
            var maint = level.Find("My Maintenance Room") ?? level.Find("Secret Maintenance Room");
            foreach (var (label, root, skip) in new (string, Transform, string)[]
                     {
                         ("OFFICE", level.Find("Office"), null), ("CORRIDOR", level.Find("Corridor"), null),
                         ("CONFERENCE", conf, null), ("MAINTENANCE", maint, null),
                         ("ABANDONED DEPT", aband, "Private Offices"), ("PRIVATE OFFICES", aband != null ? aband.Find("Private Offices") : null, null)
                     })
                if (FindCameraSpot(root, skip, out var pos, out var look)) spots.Add((label, pos, look));
            float ocx = (ox0 + ox1) * 0.5f;
            spots.Add(("OBSERVATION", new Vector3(ox0 + 0.45f, ObsH - 0.35f, oz0 + 0.45f), new Vector3(ocx, 0.9f, oz1 - 1.6f)));
            spots.Add(("SUPERVISOR", new Vector3(sx0 + 0.5f, BossH - 0.35f, sz1 - 0.5f), new Vector3(sx1 - 3.2f, 0.8f, (sz0 + sz1) * 0.5f)));

            // Which screen shows what: a shuffled mix of live cameras and snow.
            var shader = Shader.Find("FindTheExit/CCTV");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
            var order = Enumerable.Range(0, room.screens.Count).OrderBy(_ => rng.Next()).ToList();
            var feeds = new List<Camera>();
            for (int i = 0; i < room.screens.Count; i++)
            {
                var s = room.screens[order[i]];
                bool isLive = i < spots.Count;
                Material mat;
                string label;
                if (isLive)
                {
                    var rt = Asset(OutDir + "/Feed " + (i + 1) + ".renderTexture", () => new RenderTexture(256, 192, 16));
                    mat = Asset(OutDir + "/CCTV Feed " + (i + 1) + ".mat", () => new Material(shader));
                    mat.shader = shader;
                    mat.mainTexture = rt;
                    if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", rt);
                    EditorUtility.SetDirty(mat);
                    // (the supervisor's camera hangs in his office, so it stays hidden with the room until it appears)
                    feeds.Add(SecurityCamera(spots[i].label == "SUPERVISOR" && bossParent != null ? bossParent : cams, spots[i].label, spots[i].pos, spots[i].look, rt, body, lens, led));
                    label = "CAM " + (i + 1).ToString("00") + "  " + spots[i].label;
                }
                else
                {
                    int seed = i % 3;
                    mat = Asset(OutDir + "/CCTV Static " + (seed + 1) + ".mat", () => new Material(shader));
                    mat.shader = shader;
                    if (mat.HasProperty("_Static")) mat.SetFloat("_Static", 1f);
                    if (mat.HasProperty("_Seed")) mat.SetFloat("_Seed", seed * 17.3f + 3f);
                    EditorUtility.SetDirty(mat);
                    label = "CAM " + (i + 1).ToString("00") + "  NO SIGNAL";
                }

                var quad = Prim(PrimitiveType.Quad, "Screen", obs.Find("Decor"), s.c + s.facing * 0.142f, new Vector3(s.w - 0.1f, s.h - 0.1f, 1f), mat);
                quad.transform.rotation = Quaternion.LookRotation(-s.facing);
                quad.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
                Vector3 right = Vector3.Cross(Vector3.up, -s.facing);
                Vector3 corner = s.c + s.facing * 0.145f + Vector3.up * (s.h * 0.5f - 0.09f);
                Text(obs.Find("Decor"), "Screen label", label, corner - right * (s.w * 0.5f - 0.1f), s.facing, 0.05f,
                     new Color(0.9f, 0.95f, 0.9f), labelMat, labelFont, TextAnchor.UpperLeft);
                if (isLive)
                    Text(obs.Find("Decor"), "Screen label", "REC", corner + right * (s.w * 0.5f - 0.1f), s.facing, 0.05f,
                         new Color(1f, 0.2f, 0.15f), labelMat, labelFont, TextAnchor.UpperRight);
            }
            room.script.feeds = feeds.ToArray();
            AssetDatabase.SaveAssets();
            return feeds.Count;
        }

        /// <summary>A high corner of a room that can see a long way across it.</summary>
        static bool FindCameraSpot(Transform root, string notUnder, out Vector3 pos, out Vector3 look)
        {
            pos = look = Vector3.zero;
            if (root == null) return false;
            Transform skip = notUnder != null ? root.Find(notUnder) : null;
            var floors = new List<Bounds>();
            float ceiling = float.MaxValue;
            foreach (var r in root.GetComponentsInChildren<Renderer>())
            {
                if (skip != null && r.transform.IsChildOf(skip)) continue;
                if (r.bounds.size.y > 0.3f) continue;
                if (r.name.Contains("Floor")) floors.Add(r.bounds);
                if (r.name.Contains("Ceiling")) ceiling = Mathf.Min(ceiling, r.bounds.min.y);
            }
            if (floors.Count == 0) return false;
            if (ceiling == float.MaxValue) ceiling = 3f;
            var main = floors.Where(f => f.size.x * f.size.z > 1f).ToList();
            if (main.Count == 0) main = floors;

            var targets = main.Select(f => new Vector3(f.center.x, 1.1f, f.center.z)).ToList();
            var all = main[0];
            foreach (var f in main) all.Encapsulate(f);
            targets.Add(new Vector3(all.center.x, 1.1f, all.center.z));

            float best = 0f;
            foreach (var f in main)
                for (int c = 0; c < 4; c++)
                {
                    var p = new Vector3(c % 2 == 0 ? f.min.x + 0.45f : f.max.x - 0.45f, ceiling - 0.3f, c < 2 ? f.min.z + 0.45f : f.max.z - 0.45f);
                    if (!main.Any(g => p.x > g.min.x + 0.3f && p.x < g.max.x - 0.3f && p.z > g.min.z + 0.3f && p.z < g.max.z - 0.3f)) continue;
                    if (Physics.CheckSphere(p, 0.15f, ~0, QueryTriggerInteraction.Ignore)) continue;
                    foreach (var t in targets)
                    {
                        float d = Vector3.Distance(p, t);
                        if (d > best && !Physics.Linecast(p, t, ~0, QueryTriggerInteraction.Ignore)) { best = d; pos = p; look = t; }
                    }
                }
            return best > 2f;
        }

        static Camera SecurityCamera(Transform parent, string label, Vector3 pos, Vector3 lookAt, RenderTexture rt, Material body, Material lens, Material led)
        {
            Vector3 dir = (lookAt - pos).normalized;
            var holder = new GameObject("Security camera - " + label).transform;
            holder.SetParent(parent, false);
            holder.position = pos;
            holder.rotation = Quaternion.LookRotation(dir);

            Vector3 flat = new Vector3(dir.x, 0f, dir.z).normalized;
            var arm = Prim(PrimitiveType.Cube, "Bracket", holder, pos + Vector3.up * 0.16f - flat * 0.12f, new Vector3(0.04f, 0.3f, 0.04f), body);
            arm.transform.rotation = Quaternion.LookRotation(flat);
            var box = Prim(PrimitiveType.Cube, "Body", holder, holder.TransformPoint(new Vector3(0f, 0f, -0.13f)), new Vector3(0.11f, 0.1f, 0.24f), body);
            box.transform.rotation = holder.rotation;
            var glassPart = Prim(PrimitiveType.Cylinder, "Lens", holder, holder.TransformPoint(new Vector3(0f, 0f, -0.005f)), new Vector3(0.07f, 0.015f, 0.07f), lens);
            glassPart.transform.rotation = holder.rotation * Quaternion.Euler(90f, 0f, 0f);
            var light = Prim(PrimitiveType.Cube, "Recording light", holder, holder.TransformPoint(new Vector3(0.04f, 0.035f, -0.01f)), Vector3.one * 0.015f, led);
            light.transform.rotation = holder.rotation;
            foreach (var r in holder.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = ShadowCastingMode.Off;

            var camGo = new GameObject("Camera");
            camGo.transform.SetParent(holder, false);
            camGo.transform.localPosition = new Vector3(0f, 0f, 0.03f);
            var cam = camGo.AddComponent<Camera>();
            cam.targetTexture = rt;
            cam.fieldOfView = 80f;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 40f;
            cam.enabled = false;   // ObservationRoom switches them on one at a time
            var data = cam.GetUniversalAdditionalCameraData();
            data.renderShadows = false;
            data.renderPostProcessing = false;
            return cam;
        }

        // ------------------------------------------------------------------ generated textures

        internal static string MakeTexture(string name, System.Func<int, int, Color> pixel)
        {
            const int S = 512;
            string path = OutDir + "/" + name + ".png";
            if (!File.Exists(path))
            {
                var tex = new Texture2D(S, S, TextureFormat.RGB24, false);
                var px = new Color[S * S];
                for (int y = 0; y < S; y++)
                    for (int x = 0; x < S; x++) px[y * S + x] = pixel(x, y);
                tex.SetPixels(px);
                tex.Apply();
                File.WriteAllBytes(path, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(path);
            }
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti != null && (ti.wrapMode != TextureWrapMode.Repeat || ti.anisoLevel < 4))
            {
                ti.wrapMode = TextureWrapMode.Repeat;
                ti.anisoLevel = 4;
                ti.mipmapEnabled = true;
                ti.SaveAndReimport();
            }
            return path;
        }

        /// <summary>Light oak boards of different lengths, with grain and dark gaps. Tiles seamlessly.</summary>
        internal static System.Func<int, int, Color> WoodFloor()
        {
            const int S = 512, PW = 64, N = S / PW;
            var r = new System.Random(77);
            var offset = new int[N];
            var starts = new List<int>[N];
            var tints = new List<float>[N];
            for (int p = 0; p < N; p++)
            {
                offset[p] = r.Next(S);
                starts[p] = new List<int>();
                tints[p] = new List<float>();
                for (int y = 0; y < S;)
                {
                    starts[p].Add(y);
                    tints[p].Add(0.8f + (float)r.NextDouble() * 0.3f);
                    int len = 140 + r.Next(240);
                    if (S - (y + len) < 100) len = S - y;
                    y += len;
                }
            }
            var oak = new Color(0.69f, 0.5f, 0.33f);
            return (x, y) =>
            {
                int p = x / PW, lx = x % PW;
                int yy = (y + offset[p]) % S;
                int seg = starts[p].Count - 1;
                while (starts[p][seg] > yy) seg--;
                int ly = yy - starts[p][seg];
                float lines = 0.5f + 0.5f * Mathf.Sin(lx * 0.75f + Mathf.PerlinNoise(p * 9.1f + seg * 3.3f, yy * 0.012f) * 14f);
                float blotch = Mathf.PerlinNoise(lx * 0.06f + p * 17.3f + seg * 5.1f, yy * 0.02f);
                Color c = oak * (tints[p][seg] * (0.86f + 0.1f * lines + 0.14f * (blotch - 0.5f)));
                if (lx < 2 || lx >= PW - 1 || ly < 2) c *= 0.45f;   // the gaps between boards
                c.a = 1f;
                return c;
            };
        }

        /// <summary>A patchwork of dark wood blocks (slate, brown, mauve) with burnt streaks, like the reference picture.</summary>
        static System.Func<int, int, Color> WoodBlocks()
        {
            const int S = 512, RH = 64, N = S / RH;
            var r = new System.Random(91);
            Color[] palette =
            {
                new Color(0.23f, 0.21f, 0.25f), new Color(0.31f, 0.23f, 0.18f), new Color(0.19f, 0.18f, 0.21f),
                new Color(0.35f, 0.31f, 0.33f), new Color(0.28f, 0.21f, 0.16f), new Color(0.26f, 0.25f, 0.29f)
            };
            var offset = new int[N];
            var starts = new List<int>[N];
            var cols = new List<Color>[N];
            var seeds = new List<float>[N];
            for (int row = 0; row < N; row++)
            {
                offset[row] = r.Next(S);
                starts[row] = new List<int>();
                cols[row] = new List<Color>();
                seeds[row] = new List<float>();
                for (int x = 0; x < S;)
                {
                    starts[row].Add(x);
                    cols[row].Add(palette[r.Next(palette.Length)] * (0.85f + (float)r.NextDouble() * 0.3f));
                    seeds[row].Add((float)r.NextDouble() * 100f);
                    int len = 64 + r.Next(160);
                    if (S - (x + len) < 64) len = S - x;
                    x += len;
                }
            }
            var burn = new Color(0.62f, 0.38f, 0.14f);
            return (x, y) =>
            {
                int row = y / RH, ly = y % RH;
                int xx = (x + offset[row]) % S;
                int b = starts[row].Count - 1;
                while (starts[row][b] > xx) b--;
                int lx = xx - starts[row][b];
                float s = seeds[row][b];
                float lines = 0.5f + 0.5f * Mathf.Sin(ly * 0.9f + Mathf.PerlinNoise(s, xx * 0.01f) * 12f);
                Color c = cols[row][b] * (0.85f + 0.2f * lines);
                float streak = Mathf.PerlinNoise(xx * 0.035f + s, ly * 0.25f + s);
                if (streak > 0.68f) c = Color.Lerp(c, burn, (streak - 0.68f) * 2.2f);
                if (ly < 3 || lx < 3) c = new Color(0.05f, 0.045f, 0.05f);   // grooves
                else if (ly < 6) c *= 1.18f;                                   // light catching the top edge
                c.a = 1f;
                return c;
            };
        }

        // ------------------------------------------------------------------ the puzzle: keys, keycard, locks

        static GameObject userKey;   // the key you put in the conference room; the other keys are copies of it

        /// <summary>The pieces of the starting office's east wall (with your windows in it).</summary>
        static List<(MeshFilter mf, Bounds b)> OfficeEastWall(Transform office, out float xIn, out float xOut, out float zMin, out float zMax)
        {
            var all = office.GetComponentsInChildren<MeshFilter>(true)
                .Where(mf => mf.gameObject.activeInHierarchy && mf.name.StartsWith("Wall_E") && mf.sharedMesh != null)
                .Select(mf => (mf, b: LevelLoopSetup.WorldBounds(mf.gameObject))).Where(w => w.b.size.x < 0.6f).ToList();
            xIn = xOut = zMin = zMax = 0f;
            if (all.Count == 0) return all;
            float eastMost = all.Max(w => w.b.center.x);
            all = all.Where(w => w.b.center.x > eastMost - 0.3f).ToList();
            xIn = all.Min(w => w.b.min.x); xOut = all.Max(w => w.b.max.x);
            zMin = all.Min(w => w.b.min.z); zMax = all.Max(w => w.b.max.z);
            return all;
        }

        /// <summary>The longest run of full-height wall (no window in it), as (zMin, zMax).</summary>
        static Vector2 LongestStretch(List<(MeshFilter mf, Bounds b)> east)
        {
            var runs = east.Where(w => w.b.min.y < 0.1f && w.b.size.y > 2.5f).Select(w => new Vector2(w.b.min.z, w.b.max.z)).OrderBy(v => v.x).ToList();
            var best = Vector2.zero;
            for (int i = 0; i < runs.Count; i++)
            {
                var run = runs[i];
                while (i + 1 < runs.Count && runs[i + 1].x <= run.y + 0.02f) run.y = Mathf.Max(run.y, runs[++i].y);
                if (run.y - run.x > best.y - best.x) best = run;
            }
            return best;
        }

        /// <summary>A wall card reader: hold the keycard and press E on it (or on the door).</summary>
        static GameObject CardReader(Transform parent, string name, Vector3 wallPoint, Vector3 facing, ExitDoor door, string lockId)
        {
            var root = new GameObject(name).transform;
            root.SetParent(parent, false);
            root.position = wallPoint + facing * 0.015f;
            root.rotation = Quaternion.LookRotation(-facing);
            var bodyMat = OfficeSceneBuilder.Mat("Reader_Body", null, new Color(0.08f, 0.08f, 0.09f), 0.55f);
            var slotMat = OfficeSceneBuilder.Mat("Reader_Slot", null, new Color(0.01f, 0.01f, 0.01f), 0.2f);
            var ledMat = OfficeSceneBuilder.Mat("Lock_Led", null, new Color(1f, 0.08f, 0.05f), 0.6f, new Color(1f, 0.08f, 0.05f) * 2f);
            var body = Prim(PrimitiveType.Cube, "Body", root, root.position, Vector3.one, bodyMat);
            body.transform.localRotation = Quaternion.identity;
            body.transform.localScale = new Vector3(0.09f, 0.14f, 0.03f);
            var slot = Prim(PrimitiveType.Cube, "Card slot", root, root.TransformPoint(new Vector3(0f, -0.02f, -0.016f)), Vector3.one, slotMat);
            slot.transform.localRotation = Quaternion.identity;
            slot.transform.localScale = new Vector3(0.065f, 0.006f, 0.004f);
            var led = Prim(PrimitiveType.Cube, "Status light", root, root.TransformPoint(new Vector3(0f, 0.045f, -0.016f)), Vector3.one, ledMat);
            led.transform.localRotation = Quaternion.identity;
            led.transform.localScale = new Vector3(0.02f, 0.012f, 0.004f);
            Text(root, "Label", "SCAN CARD", root.TransformPoint(new Vector3(0f, 0.0f, -0.017f)), facing, 0.012f,
                 new Color(0.75f, 0.78f, 0.8f), labelMat, labelFont, TextAnchor.MiddleCenter, 0.08f);
            root.gameObject.AddComponent<BoxCollider>().size = new Vector3(0.12f, 0.17f, 0.06f);

            var l = root.gameObject.AddComponent<DoorLock>();
            l.door = door;
            l.requiredItem = "keycard";
            l.itemName = "the keycard";
            l.keepItem = true;
            l.lockId = lockId;
            l.unlockMessage = "*beep* The light turns green.";
            l.statusLight = led.GetComponent<Renderer>();
            var scan = root.gameObject.AddComponent<LockScanner>();
            scan.lockToOpen = l;
            return root.gameObject;
        }

        /// <summary>A keypad like the one in the abandoned department, on the wall beside a door.</summary>
        static GameObject MakeKeypad(Transform parent, Vector3 wallPoint, Vector3 facing, ExitDoor door, Transform codeNote)
        {
            const string path = "Assets/keypad.fbx";
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            GameObject go;
            if (model != null)
            {
                go = (GameObject)PrefabUtility.InstantiatePrefab(model);
                go.transform.SetParent(parent, true);
                // The first keypad faces +X with this rotation; turn it to face the way we want.
                var faceX = new Quaternion(-0.7071068f, -0.7071068f, 0f, 0f);
                go.transform.rotation = Quaternion.Euler(0f, Vector3.SignedAngle(Vector3.right, facing, Vector3.up), 0f) * faceX;
                go.transform.localScale = Vector3.one * 0.27522f;
                go.transform.position = wallPoint;
                var b = OfficeSceneBuilder.WorldBounds(go);
                float back = Vector3.Dot(b.center, facing) - Vector3.Dot(b.extents, new Vector3(Mathf.Abs(facing.x), Mathf.Abs(facing.y), Mathf.Abs(facing.z)));
                go.transform.position += facing * (Vector3.Dot(wallPoint, facing) + 0.005f - back);
            }
            else
            {
                go = Prim(PrimitiveType.Cube, "Keypad", parent, wallPoint + facing * 0.02f, new Vector3(0.1f, 0.15f, 0.1f), null);
                go.transform.rotation = Quaternion.LookRotation(-facing);
                go.transform.localScale = new Vector3(0.1f, 0.15f, 0.03f);
            }
            go.name = "Keypad (supervisor's door)";
            var ledMat = OfficeSceneBuilder.Mat("Lock_Led", null, new Color(1f, 0.08f, 0.05f), 0.6f, new Color(1f, 0.08f, 0.05f) * 2f);
            var kb = OfficeSceneBuilder.WorldBounds(go);
            var led = Prim(PrimitiveType.Cube, "Status light", go.transform, new Vector3(0f, kb.max.y + 0.02f, 0f), Vector3.one, ledMat);
            led.transform.position = new Vector3(kb.center.x, kb.max.y + 0.025f, kb.center.z) + facing * (kb.extents.x * Mathf.Abs(facing.x) + kb.extents.z * Mathf.Abs(facing.z) - 0.01f);
            led.transform.rotation = Quaternion.LookRotation(-facing);
            led.transform.localScale = Vector3.one;
            led.transform.localScale = new Vector3(0.03f / go.transform.lossyScale.x, 0.015f / go.transform.lossyScale.y, 0.01f / go.transform.lossyScale.z);
            var k = go.AddComponent<Keypad>();
            k.randomCode = true;
            k.door = door;
            k.codeNote = codeNote;
            k.statusLight = led.GetComponent<Renderer>();
            k.hintLine = "A 4 digit code... He'd have written it down somewhere he sits and watches everyone.";
            return go;
        }

        /// <summary>A padlock on the office side of the door. It swings with the door and vanishes once unlocked.</summary>
        static void Padlock(Transform hinge, ExitDoor door, Vector3 pos, string itemId, string itemName, Material mat, string lockId)
        {
            const string path = "Assets/Art Packs/Devils Workshop/3D/Prefabs/lock.prefab";
            var holder = new GameObject("Padlock - " + itemName).transform;
            holder.SetParent(hinge, true);
            holder.position = pos;
            var dark = OfficeSceneBuilder.Mat("Padlock_Hasp", null, new Color(0.12f, 0.12f, 0.13f), 0.7f);
            var model = OfficeSceneBuilder.Spawn(path, holder, pos + Vector3.down * 0.06f, 270f, OfficeSceneBuilder.FitScale(path, height: 0.12f), 0f, false, mat, null);
            if (model == null)
                model = Prim(PrimitiveType.Cube, "Padlock", holder, pos + Vector3.left * 0.03f, new Vector3(0.04f, 0.08f, 0.06f), mat);
            SnapX(model, pos.x, -1f);
            var hasp = Prim(PrimitiveType.Cube, "Hasp", holder, pos + new Vector3(-0.006f, 0.04f, 0f), new Vector3(0.012f, 0.03f, 0.1f), dark);
            hasp.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;

            var l = holder.gameObject.AddComponent<DoorLock>();
            l.door = door;
            l.requiredItem = itemId;
            l.itemName = itemName;
            l.keepItem = false;
            l.lockId = lockId;
            l.unlockMessage = "*click* The " + itemName.Replace("the ", "").Replace(" key", "") + " padlock falls open.";
            l.hideWhenOpen = new[] { model, hasp };
        }

        /// <summary>A key you can pick up: a copy of your conference room key, in another colour.</summary>
        static GameObject MakeKey(string name, string itemId, string displayName, Transform parent, Material mat)
        {
            GameObject go;
            if (userKey != null)
            {
                go = Object.Instantiate(userKey);
                foreach (var c in go.GetComponents<Component>())
                    if (c is Pickup || c is Collider) Object.DestroyImmediate(c);
                go.transform.SetParent(parent, true);
            }
            else
            {
                const string path = "Assets/Art Packs/Devils Workshop/3D/Prefabs/key.prefab";
                go = OfficeSceneBuilder.Spawn(path, parent, parent.position, 0f, OfficeSceneBuilder.FitScale(path, width: 0.1f), 0f, false, mat, null);
                go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            }
            go.name = PuzzleTag + name;
            foreach (var r in go.GetComponentsInChildren<Renderer>()) r.sharedMaterial = mat;
            MakePickup(go, itemId, displayName, PuzzleTag + name);
            return go;
        }

        static void MakePickup(GameObject go, string itemId, string displayName, string uniqueId)
        {
            if (go.GetComponent<Collider>() == null)
            {
                var b = OfficeSceneBuilder.WorldBounds(go);
                var col = go.AddComponent<BoxCollider>();
                col.isTrigger = true;
                Vector3 s = go.transform.lossyScale;
                col.center = go.transform.InverseTransformPoint(b.center);
                var size = go.transform.InverseTransformVector(b.size + Vector3.one * 0.03f);
                col.size = new Vector3(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z));
            }
            var p = go.GetComponent<Pickup>() ?? go.AddComponent<Pickup>();
            p.itemId = itemId;
            p.displayName = displayName;
            p.uniqueId = uniqueId;
        }

        /// <summary>Puts an item inside a closed drawer of a cabinet (the drawer carries it out when opened).</summary>
        internal static bool PlaceInDrawer(GameObject item, Transform furniture, int which = 1)
        {
            if (item == null || furniture == null) return false;
            var drawers = furniture.GetComponentsInChildren<Openable>(true).Where(o => o.enabled && !o.wholeObject && !o.swing)
                                   .OrderBy(o => MeshBounds(o.gameObject).center.y).ToList();
            if (drawers.Count == 0) return false;
            var d = drawers[Mathf.Clamp(which, 0, drawers.Count - 1)];
            var mine = MeshBounds(d.gameObject);
            var body = MeshBounds(furniture.gameObject);
            Vector3 dir = d.openOffset.sqrMagnitude > 0f ? d.openOffset.normalized : (mine.center - body.center).normalized;
            dir.y = 0f;
            dir.Normalize();
            // In line with the drawer, but pushed back into the cabinet so it's hidden while it's shut.
            Vector3 spot = mine.center - dir * Vector3.Dot(mine.center - body.center, dir) * 0.8f;
            var ib = MeshBounds(item, false);
            item.transform.position += new Vector3(spot.x - ib.center.x, mine.min.y + 0.03f - ib.min.y, spot.z - ib.center.z);
            item.transform.SetParent(furniture.parent, true);
            return true;
        }

        /// <summary>
        /// World bounds worked out from the meshes themselves, so they're right even for hidden objects or ones
        /// that have just been moved (a renderer's own bounds can lag behind). Pickups lying inside are left out.
        /// </summary>
        internal static Bounds MeshBounds(GameObject go, bool skipPickups = true)
        {
            bool any = false;
            var b = new Bounds(go.transform.position, Vector3.zero);
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                var pickup = mf.GetComponentInParent<Pickup>(true);
                if (skipPickups && pickup != null && pickup.gameObject != go) continue;
                var mb = mf.sharedMesh.bounds;
                var m = mf.transform.localToWorldMatrix;
                for (int i = 0; i < 8; i++)
                {
                    var p = m.MultiplyPoint3x4(mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)));
                    if (!any) { b = new Bounds(p, Vector3.zero); any = true; }
                    else b.Encapsulate(p);
                }
            }
            return b;
        }

        /// <summary>Your conference room key opens Lewy's office; his filing cabinet has the keycard, his desk the gold key.</summary>
        static string SetUpLewy(Scene scene, Transform level, Transform conf, Material gold, out Transform cabinet)
        {
            cabinet = null;
            var report = new StringBuilder();
            // Your key: at the scene root the first time, under the level after that (so it's in the loop copy too).
            userKey = scene.GetRootGameObjects().FirstOrDefault(g => g.name == "Key" && g.GetComponent<MeshFilter>() != null);
            if (userKey == null)
                userKey = level.GetComponentsInChildren<Pickup>(true).Where(p => p.itemId == "lewy_key").Select(p => p.gameObject).FirstOrDefault();
            if (userKey != null)
            {
                Undo.SetTransformParent(userKey.transform, level, "Move key into the level");
                userKey.name = "Lewy's key";
                MakePickup(userKey, "lewy_key", "Lewy's key", "lewy_key");
                report.Append("• Your key in the conference room (now \"Lewy's key\", moved under the level so it loops) opens Lewy's office.\n");
            }
            else report.Append("• COULDN'T FIND your key (a \"Key\" object at the top of the scene), so Lewy's door just needs any \"lewy_key\" item.\n");

            var priv = level.Find("Abandoned Department/Private Offices");
            var office = priv != null ? priv.Find("David's office") : null;
            var doorT = priv != null ? priv.Find("Doors/DAVID door") : null;
            var door = doorT != null ? doorT.GetComponent<ExitDoor>() : null;
            if (office == null || door == null)
            {
                report.Append("• COULDN'T FIND Lewy's office (\"David's office\") or its door (\"DAVID door\").\n");
                return report.ToString();
            }
            Undo.RecordObject(door, "Lock Lewy's door");
            door.lockedMessage = "It's locked. The plate says LEWY.";
            var lockT = new GameObject(PuzzleTag + "Lock (Lewy's door)").transform;
            lockT.SetParent(doorT, false);
            var keyhole = OfficeSceneBuilder.Mat("Lewy_Keyhole", null, new Color(0.55f, 0.42f, 0.18f), 0.8f);
            var panel = doorT.Find("DoorPanel");
            var col = panel != null ? panel.GetComponent<BoxCollider>() : null;
            if (col != null)
                foreach (float side in new[] { -1f, 1f })
                {
                    var plate = Prim(PrimitiveType.Cube, "Keyhole plate", lockT, doorT.TransformPoint(new Vector3(col.size.x - 0.12f, 1.0f, side * (col.size.z * 0.5f + 0.004f))), Vector3.one, keyhole);
                    plate.transform.rotation = doorT.rotation;
                    plate.transform.localScale = new Vector3(0.05f, 0.11f, 0.006f);
                }
            var l = lockT.gameObject.AddComponent<DoorLock>();
            l.door = door;
            l.requiredItem = "lewy_key";
            l.itemName = "Lewy's key";
            l.lockId = "lewy door";
            l.unlockMessage = "*click* The key turns. Lewy's office is open.";
            if (door.lockedUntilLever || door.lockedUntilCode)
                report.Append("  (Note: that door was already set to need " + (door.lockedUntilLever ? "the lever" : "a code") + " as well.)\n");

            // The keycard, in one of his filing cabinets.
            var cabs = office.GetComponentsInChildren<Transform>(true).Where(t => t.name == "file_cabinet_small" && t.GetComponentInChildren<Openable>(true) != null).ToList();
            cabinet = cabs.FirstOrDefault(c => c.GetComponentsInChildren<Openable>(true).Any(o => o.enabled));
            var cardMat = OfficeSceneBuilder.Mat("Keycard", null, new Color(0.85f, 0.88f, 0.92f), 0.6f);
            var stripeMat = OfficeSceneBuilder.Mat("Keycard_Stripe", null, new Color(0.15f, 0.35f, 0.8f), 0.5f);
            var card = new GameObject(PuzzleTag + "Keycard").transform;
            card.SetParent(office, false);
            var cb = Prim(PrimitiveType.Cube, "Card", card, card.position, new Vector3(0.086f, 0.003f, 0.054f), cardMat);
            Prim(PrimitiveType.Cube, "Stripe", card, card.position + new Vector3(0f, 0.0016f, 0.012f), new Vector3(0.086f, 0.0008f, 0.012f), stripeMat);
            MakePickup(card.gameObject, "keycard", "Keycard", "keycard");
            card.GetComponent<BoxCollider>().size = new Vector3(0.1f, 0.03f, 0.07f);
            card.rotation = Quaternion.Euler(0f, R(-25f, 25f), 0f);
            report.Append(PlaceInDrawer(card.gameObject, cabinet)
                ? "• The keycard is in the middle drawer of one of the filing cabinets in Lewy's office.\n"
                : "• COULDN'T PUT the keycard in a filing cabinet drawer in Lewy's office (it's left in the office).\n");

            // The gold key, in his desk.
            var desk = office.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name.StartsWith("desk") && t.GetComponentsInChildren<Openable>(true).Any(o => o.enabled && !o.wholeObject));
            var goldKey = MakeKey("Gold key (supervisor's door)", "gold_key", "Gold key", office, gold);
            report.Append(PlaceInDrawer(goldKey, desk, 0)
                ? "• The gold key (for the supervisor's door) is in a drawer of Lewy's desk.\n"
                : "• COULDN'T PUT the gold key in Lewy's desk (it's left in his office).\n");
            return report.ToString();
        }
        // ------------------------------------------------------------------ remove

        static void Remove(Transform level)
        {
            foreach (var t in level.GetComponentsInChildren<Transform>(true).ToList())
            {
                if (t == null) continue;
                string tag = t.name.EndsWith(HiddenTag) ? HiddenTag : t.name.EndsWith(HiddenTagBoss) ? HiddenTagBoss : null;
                if (tag == null) continue;
                string original = t.name.Substring(0, t.name.Length - tag.Length);
                foreach (var suffix in new[] { " (left)", " (right)", " (top)", " (bottom)" })
                {
                    var piece = t.parent != null ? t.parent.Find(original + suffix) : null;
                    if (piece != null) Undo.DestroyObjectImmediate(piece.gameObject);
                }
                Undo.RecordObject(t.gameObject, "Restore wall");
                t.name = original;
                t.gameObject.SetActive(true);
            }
            foreach (var name in new[] { ObsName, BossName })
            {
                var old = level.Find(name);
                if (old != null) Undo.DestroyObjectImmediate(old.gameObject);
            }
            // The keys, the keycard and the lock on Lewy's door (the user's own key stays; it's set up again).
            foreach (var t in level.GetComponentsInChildren<Transform>(true).ToList())
                if (t != null && t.name.StartsWith(PuzzleTag)) Undo.DestroyObjectImmediate(t.gameObject);
            foreach (var l in level.GetComponentsInChildren<DoorLock>(true).ToList())
                if (l != null) Undo.DestroyObjectImmediate(l);
        }

        // ------------------------------------------------------------------ helpers

        static Transform NewRoot(string name, Transform level, Vector3 pos)
        {
            var t = new GameObject(name).transform;
            t.SetParent(level, false);
            t.position = pos;
            return t;
        }

        static Transform Group(Transform root, string name)
        {
            var t = new GameObject(name).transform;
            t.SetParent(root, false);
            return t;
        }

        static GameObject Box(Transform p, string name, float ax, float bx, float ay, float by, float az, float bz, Material m, Vector2 tile, bool collider = true)
        {
            var go = OfficeSceneBuilder.Box(name, p, new Vector3(Mathf.Min(ax, bx), Mathf.Min(ay, by), Mathf.Min(az, bz)),
                                            new Vector3(Mathf.Max(ax, bx), Mathf.Max(ay, by), Mathf.Max(az, bz)), m, tile, 3f);
            if (!collider) foreach (var c in go.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
            return go;
        }

        /// <summary>A wall running along X with a doorway in it at <paramref name="doorAt"/>.</summary>
        static void WallAlongX(Transform p, string name, float x0, float x1, float zA, float zB, float h, float doorAt, Material m, Vector2 tile)
        {
            float hw = DoorW * 0.5f;
            Box(p, name + "_L", x0, doorAt - hw, 0f, h, zA, zB, m, tile);
            Box(p, name + "_R", doorAt + hw, x1, 0f, h, zA, zB, m, tile);
            Box(p, name + "_Top", doorAt - hw, doorAt + hw, DoorH, h, zA, zB, m, tile);
        }

        /// <summary>A wall running along Z with a doorway in it at <paramref name="doorAt"/>.</summary>
        static void WallAlongZ(Transform p, string name, float z0, float z1, float xA, float xB, float h, float doorAt, Material m, Vector2 tile)
        {
            float hw = DoorW * 0.5f;
            Box(p, name + "_L", xA, xB, 0f, h, z0, doorAt - hw, m, tile);
            Box(p, name + "_R", xA, xB, 0f, h, doorAt + hw, z1, m, tile);
            Box(p, name + "_Top", xA, xB, DoorH, h, doorAt - hw, doorAt + hw, m, tile);
        }

        /// <summary>A dark frame around a doorway; t0..t1 is the wall's thickness.</summary>
        static GameObject Frame(Transform parent, string name, bool wallAlongX, float c, float t0, float t1, Material m)
        {
            var f = new GameObject(name).transform;
            f.SetParent(parent, false);
            float hw = DoorW * 0.5f, ft = 0.07f;
            void Piece(string n, float a0, float a1, float y0, float y1)
            {
                if (wallAlongX) Box(f, n, a0, a1, y0, y1, t0, t1, m, Vector2.one);
                else Box(f, n, t0, t1, y0, y1, a0, a1, m, Vector2.one);
            }
            Piece("DoorFrame_L", c - hw - ft, c - hw, 0f, DoorH + ft);
            Piece("DoorFrame_R", c + hw, c + hw + ft, 0f, DoorH + ft);
            Piece("DoorFrame_T", c - hw - ft, c + hw + ft, DoorH, DoorH + ft);
            return f.gameObject;
        }

        static GameObject Prim(PrimitiveType type, string name, Transform parent, Vector3 pos, Vector3 scale, Material m)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = m;
            return go;
        }

        /// <summary>A ceiling light panel (the glowing tile).</summary>
        static void Panel(Transform parent, Vector3 ceilingPos, float size)
        {
            var mat = OfficeSceneBuilder.Mat("Final_Panel_On", Liminal + "ceiling_large_light_on.png", Color.white, 0.3f, new Color(1f, 0.96f, 0.88f) * 1.4f, true);
            var p = Prim(PrimitiveType.Cube, "LightPanel", parent, ceilingPos - new Vector3(0f, 0.02f, 0f), new Vector3(size, 0.04f, size), mat);
            p.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
        }

        /// <summary>Flat text on a wall or screen. <paramref name="facing"/> is the way it faces (towards the reader).</summary>
        static TextMesh Text(Transform parent, string name, string text, Vector3 pos, Vector3 facing, float lineHeight, Color color,
                             Material mat, Font font, TextAnchor anchor, float maxWidth = 0f)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.rotation = Quaternion.LookRotation(-facing);
            var tm = go.AddComponent<TextMesh>();
            tm.text = text;
            if (font != null) tm.font = font;
            tm.fontSize = 64;
            tm.characterSize = lineHeight * 10f / 64f;
            if (maxWidth > 0f) tm.characterSize = Mathf.Min(tm.characterSize, maxWidth * 0.85f / (3.84f * text.Length));
            tm.anchor = anchor;
            tm.alignment = anchor == TextAnchor.UpperRight ? TextAlignment.Right : anchor == TextAnchor.UpperLeft ? TextAlignment.Left : TextAlignment.Center;
            tm.color = color;
            var r = go.GetComponent<MeshRenderer>();
            if (mat != null) r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            return tm;
        }

        static GameObject NamePlate(Transform parent, string text, Vector3 wallPoint, Vector3 facing, float width)
        {
            parent = Group(parent, "Name plate " + text);
            var plate = OfficeSceneBuilder.Mat("Boss_Brass", null, new Color(0.6f, 0.45f, 0.18f), 0.75f);
            Vector3 right = Vector3.Cross(Vector3.up, -facing);
            Vector3 a = wallPoint - right * (width * 0.5f) + Vector3.down * 0.1f;
            Vector3 b = wallPoint + right * (width * 0.5f) + Vector3.up * 0.1f + facing * 0.02f;
            Box(parent, "Name plate", a.x, b.x, a.y, b.y, a.z, b.z, plate, Vector2.one, false);
            Text(parent, "Name plate text", text, wallPoint + facing * 0.023f, facing, 0.12f, new Color(0.08f, 0.06f, 0.03f),
                 plateTextMat, plateFont, TextAnchor.MiddleCenter, width);
            return parent.gameObject;
        }

        static Material TextMat(string name, Font font)
        {
            if (font == null) return null;
            var shader = Shader.Find("FindTheExit/World Text");
            var mat = Asset(OutDir + "/Text " + name + ".mat", () => new Material(shader));
            if (shader != null) mat.shader = shader;
            mat.mainTexture = font.material.mainTexture;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static T Asset<T>(string path, System.Func<T> make) where T : Object
        {
            var a = AssetDatabase.LoadAssetAtPath<T>(path);
            if (a != null) return a;
            a = make();
            AssetDatabase.CreateAsset(a, path);
            return a;
        }

        /// <summary>Places a VNB office model; their fronts face +Z, so `facing` is where the front should point.</summary>
        static GameObject Vnb(string name, Transform parent, Vector3 pos, float facing, bool collider = true)
        {
            var go = OfficeSceneBuilder.Spawn(VnbDir + name + ".prefab", parent, pos, facing, VnbScale, 0f, collider, null, null);
            if (go != null) go.name = name.Substring(name.LastIndexOf('/') + 1);
            return go;
        }

        /// <summary>Places a Kenney Furniture Kit model at the given height (they face -Z, hence the extra 180°).</summary>
        static GameObject Kit(string folder, string file, Transform parent, Vector3 pos, float facing, float height, bool collider = true)
        {
            string path = KitDir + folder + "/" + file + ".obj";
            var go = OfficeSceneBuilder.Spawn(path, parent, pos, facing, OfficeSceneBuilder.FitScale(path, height: height), 180f, collider, null, null);
            if (go != null) go.name = file;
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
