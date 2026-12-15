using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FindTheExit.EditorTools
{
    /// <summary>
    /// Builds your apartment, where the game starts: a living room with a kitchen, a bedroom and a bathroom,
    /// with doors you can open. It's far away from the office, on its own (not part of the loop).
    /// Builds itself once; the menu item rebuilds it.
    ///
    ///   north (kitchen)              (bed)
    ///   +------------------------+-----------+
    ///   | fridge sink stove      |  bedroom  |
    ///   |          table         D           |
    ///   |  TV   table   sofa     +-----------+
    ///   F                        D bathroom  |
    ///   |       window           |  window   |
    ///   +------------------------+-----------+   F = front door, D = doors
    /// </summary>
    [InitializeOnLoad]
    public static class ApartmentBuilder
    {
        const int Version = 1;
        static string DoneKey => "FindTheExit.ApartmentBuilt.v" + Version + ":" + Application.dataPath;
        public const string RootName = "Apartment (start of the game)";
        const string OutDir = "Assets/FindTheExit/Generated/Apartment";
        const string KitDir = "Assets/Art Packs/Kenney/Furniture Kit/";
        const string Liminal = "Assets/Art Packs/Kenney/Retro Textures Liminal/PNG/";

        static readonly Vector3 Origin = new Vector3(-120f, 0f, 80f);   // well away from the office and its loop copy
        const float W = 9f, D = 7f, H = 2.7f, T = 0.15f;                 // inside size, height, wall thickness
        const float Split = 5.5f;                                       // the wall between the living room and the bed/bathroom
        const float Mid = 3f;                                           // the wall between the bathroom and the bedroom
        const float DoorW = 0.95f, DoorH = 2.1f;

        static Transform shell, furniture, decor, lights;
        static Material plaster, ceiling, wood, tiles, kitchenTiles, trim, night, curtain;

        static ApartmentBuilder()
        {
            if (Application.isBatchMode) return;
            if (!AutoBuildSwitch.Enabled) return;
            EditorApplication.delayCall += AutoBuildOnce;
        }

        static void AutoBuildOnce()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) { EditorApplication.delayCall += AutoBuildOnce; return; }
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorPrefs.GetBool(DoneKey, false)) return;
            var scene = SceneManager.GetActiveScene();
            if (!scene.isLoaded || Object.FindObjectOfType<LevelLoop>() == null) return;
            EditorPrefs.SetBool(DoneKey, true);
            string result = Build(scene);
            EditorSceneManager.SaveScene(scene);
            File.WriteAllText("Logs/ApartmentReport.txt", result);
            Debug.Log("[Find The Exit] " + result);
        }

        [MenuItem("Find The Exit/Build Apartment (start of the game, rebuilds it)")]
        public static void BuildMenu()
        {
            var scene = SceneManager.GetActiveScene();
            string result = Build(scene);
            EditorSceneManager.SaveScene(scene);
            EditorUtility.DisplayDialog("Find The Exit", result, "OK");
        }

        public static string Build(Scene scene)
        {
            var old = scene.GetRootGameObjects().FirstOrDefault(g => g.name == RootName);
            if (old != null) Undo.DestroyObjectImmediate(old);
            if (!AssetDatabase.IsValidFolder(OutDir)) AssetDatabase.CreateFolder("Assets/FindTheExit/Generated", "Apartment");

            var root = new GameObject(RootName).transform;
            root.position = Origin;
            shell = Group(root, "Shell");
            furniture = Group(root, "Furniture");
            decor = Group(root, "Decor");
            lights = Group(root, "Lights");

            plaster = OfficeSceneBuilder.Mat("Apt_Plaster", Tex("Plaster", 256, Plaster), new Color(0.93f, 0.88f, 0.8f), 0.08f);
            ceiling = OfficeSceneBuilder.Mat("Apt_Ceiling", Tex("Plaster", 256, Plaster), new Color(0.97f, 0.96f, 0.93f), 0.05f);
            wood = OfficeSceneBuilder.Mat("Apt_Wood", FinalRoomsBuilder.MakeTexture("Wood floor", FinalRoomsBuilder.WoodFloor()), new Color(0.95f, 0.88f, 0.8f), 0.35f);
            tiles = OfficeSceneBuilder.Mat("Apt_BathTiles", Tex("Bathroom tiles", 512, BathTiles), Color.white, 0.6f);
            kitchenTiles = OfficeSceneBuilder.Mat("Apt_KitchenTiles", Tex("Kitchen tiles", 512, Checker), Color.white, 0.45f);
            trim = OfficeSceneBuilder.Mat("Apt_Trim", null, new Color(0.92f, 0.91f, 0.88f), 0.35f);
            night = OfficeSceneBuilder.Mat("Apt_NightWindow", Tex("Night city", 512, NightCity), Color.white, 0.9f, Color.white * 0.85f, true);
            curtain = OfficeSceneBuilder.Mat("Apt_Curtain", null, new Color(0.32f, 0.36f, 0.46f), 0.05f);

            // --- furniture first: the kitchen window goes over wherever the sink ends up
            float sinkX = Kitchen();
            LivingRoom();
            Bedroom();
            Bathroom();
            Shell(sinkX);

            // --- where you start: just inside the front door
            var spawn = new GameObject("Spawn").transform;
            spawn.SetParent(root, false);
            spawn.position = P(0.9f, 0.05f, 1.2f);
            spawn.rotation = Quaternion.Euler(0f, 90f, 0f);
            root.gameObject.AddComponent<Apartment>().spawn = spawn;

            var report = new StringBuilder("Built your apartment (" + W + " x " + D + " m: living room + kitchen, bedroom, bathroom) at " + Origin +
                                           ". You start there; go to bed to wake up in the office.\n");
            PropSwap.Apply(root, report);
            Undo.RegisterCreatedObjectUndo(root.gameObject, "Build apartment");
            EditorSceneManager.MarkSceneDirty(scene);
            return report.ToString();
        }

        // ------------------------------------------------------------------ rooms

        static float Kitchen()
        {
            // Along the north wall, left to right: fridge, cabinet, sink, stove, drawers.
            float cursor = 0.05f, sinkX = 1.9f;
            GameObject first = null, last = null;
            foreach (var (folder, h) in new[] { ("Kitchen Fridge", 1.85f), ("Kitchen Cabinet", 0.92f), ("Kitchen Sink", 0.92f),
                                                 ("Kitchen Stove", 0.92f), ("Kitchen Cabinet Drawer", 0.92f) })
            {
                var go = Kit(folder, furniture, new Vector3(cursor + 0.3f, 0f, D - 0.4f), 180f, h, true);
                if (go == null) continue;
                var b = OfficeSceneBuilder.WorldBounds(go);
                go.transform.position += new Vector3(Origin.x + cursor - b.min.x, 0f, Origin.z + D - 0.01f - b.max.z);
                b = OfficeSceneBuilder.WorldBounds(go);
                cursor = b.max.x - Origin.x;
                if (folder == "Kitchen Fridge")
                    Note(go, "Leftover takeout. Again.", "I keep meaning to cook something. I never have the energy.");
                else if (first == null) first = go;
                if (folder == "Kitchen Sink") sinkX = b.center.x - Origin.x;
                last = go;
            }
            if (first != null)
            {
                var b = OfficeSceneBuilder.WorldBounds(first);
                Kit("Kitchen Microwave", decor, new Vector3(b.center.x - Origin.x, b.max.y, D - 0.3f), 180f, 0.5f, false, false);
            }
            if (last != null)
            {
                var b = OfficeSceneBuilder.WorldBounds(last);
                var coffee = Kit("Kitchen Coffee Machine", decor, new Vector3(b.center.x - Origin.x, b.max.y, D - 0.3f), 180f, 0.32f, true, false);
                Note(coffee, "The coffee machine. The only thing getting me through the week.");
            }

            // A little table for two.
            var table = Kit("Round Table", furniture, new Vector3(4.4f, 0f, 5.0f), 0f, 0.9f, false);
            Kit("Chair", furniture, new Vector3(3.65f, 0f, 5.0f), 90f, 0.9f, true);
            Kit("Chair", furniture, new Vector3(5.1f, 0f, 5.0f), -90f, 0.9f, true);
            if (table != null)
            {
                float top = OfficeSceneBuilder.WorldBounds(table).max.y - Origin.y;
                var laptop = Kit("Laptop", decor, new Vector3(4.35f, top, 5.15f), 200f, 0.36f, false, false);
                Note(laptop, "Fourteen unread emails from work.", "Not tonight.");
                Badge(new Vector3(4.6f, top, 4.75f));
            }
            OfficeSceneBuilder.AddLight("Kitchen light", lights, P(2.2f, H - 0.35f, 6.0f), LightType.Point, new Color(1f, 0.88f, 0.7f), 0.7f, 4f, false);
            Kit("Lamp Square Ceiling", decor, new Vector3(2.2f, H - 0.12f, 6.0f), 0f, 0.12f, true, false);
            return sinkX;
        }

        static void LivingRoom()
        {
            // TV against the west wall, sofa facing it, a coffee table and rug between.
            var tvStand = Kit("Cabinet Television", furniture, new Vector3(0.3f, 0f, 3.5f), 90f, 1.4f, false);
            SnapX(tvStand, 0f, 1f);
            if (tvStand != null)
            {
                var b = OfficeSceneBuilder.WorldBounds(tvStand);
                var tv = Kit("Television", decor, new Vector3(b.center.x - Origin.x, b.max.y, 3.5f), 90f, 1.05f, false, false);
                Note(tv, "Nothing on but the news.", "I can't keep my eyes open anyway.");
            }
            Kit("Lounge Sofa", furniture, new Vector3(3.4f, 0f, 3.5f), -90f, 2.0f, false);
            Kit("Table Coffee", furniture, new Vector3(2.0f, 0f, 3.5f), 90f, 1.0f, false);
            Kit("Rug Rectangle", decor, new Vector3(2.1f, 0.003f, 3.5f), 90f, 2.4f, false, false);
            Kit("Lamp Square Floor", decor, new Vector3(3.9f, 0f, 4.75f), 0f, 1.5f, true);
            OfficeSceneBuilder.AddLight("Floor lamp", lights, P(3.9f, 1.35f, 4.75f), LightType.Point, new Color(1f, 0.78f, 0.55f), 0.7f, 3f, false);
            Kit("Potted Plant", decor, new Vector3(5.1f, 0f, 0.4f), 30f, 1.0f, true);
            Kit("Coat Rack Standing", decor, new Vector3(0.35f, 0f, 2.25f), 90f, 1.75f, true);
            Kit("Rug Doormat", decor, new Vector3(0.45f, 0.003f, 1.2f), 90f, 0.8f, false, false);
            SnapZ(Kit("Bookcase Open Low", furniture, new Vector3(2.75f, 0f, 0.3f), 0f, 0.75f, true), 0f, 1f);   // under the window
            OfficeSceneBuilder.AddLight("Living room light", lights, P(2.6f, H - 0.35f, 3.2f), LightType.Point, new Color(1f, 0.85f, 0.64f), 1.0f, 6f, false);
            Kit("Lamp Square Ceiling", decor, new Vector3(2.6f, H - 0.12f, 3.2f), 0f, 0.12f, true, false);
            OfficeSceneBuilder.AddLight("Moonlight", lights, P(2.75f, 1.6f, 0.6f), LightType.Point, new Color(0.45f, 0.55f, 0.9f), 0.3f, 3f, false);

            // The front door: you're not going anywhere tonight.
            var doorMat = OfficeSceneBuilder.Mat("Apt_Door", Liminal + "door_wood.png", new Color(0.9f, 0.86f, 0.8f), 0.25f);
            var front = MaintenanceRoomBuilder.MakeDoor(decor, "Front door", P(0f, 0f, 1.2f), Vector3.right, DoorW, DoorH, doorMat);
            Note(front.gameObject, "I'm not going back out there tonight.", "I'm exhausted. I should just go to bed.");
            FrameAlongZ("Front door frame", 0.02f, 0.06f, 1.2f);
        }

        static void Bedroom()
        {
            var bed = Kit("Bed Double", furniture, new Vector3(7.35f, 0f, 6.0f), 180f, 2.1f, false);
            SnapZ(bed, D, -1f);
            if (bed != null)
            {
                bed.AddComponent<Bed>();
                var b = OfficeSceneBuilder.WorldBounds(bed);
                foreach (float side in new[] { -1f, 1f })
                {
                    float x = (side < 0 ? b.min.x : b.max.x) - Origin.x + side * 0.3f;
                    var stand = Kit("Side Table Drawers", furniture, new Vector3(x, 0f, D - 0.3f), 180f, 0.55f, true);
                    SnapZ(stand, D, -1f);
                    if (side < 0 && stand != null)
                    {
                        var sb = OfficeSceneBuilder.WorldBounds(stand);
                        Kit("Lamp Round Table", decor, new Vector3(sb.center.x - Origin.x, sb.max.y, sb.center.z - Origin.z), 0f, 0.42f, true, false);
                        OfficeSceneBuilder.AddLight("Bedside lamp", lights, new Vector3(sb.center.x, sb.max.y + 0.35f, sb.center.z), LightType.Point, new Color(1f, 0.75f, 0.5f), 0.6f, 2.5f, false);
                    }
                }
            }
            var wardrobe = Kit("Bookcase Closed Doors", furniture, new Vector3(8.3f, 0f, Mid + T + 0.3f), 0f, 2.0f, true);
            SnapZ(wardrobe, Mid + T, 1f);
            SnapX(wardrobe, W, -1f);
            Note(wardrobe, "Work shirts. All grey.", "When did I buy so many grey shirts?");
            Kit("Rug Round", decor, new Vector3(7.35f, 0.003f, 4.55f), 0f, 1.6f, false, false);
            OfficeSceneBuilder.AddLight("Bedroom light", lights, P(7.3f, H - 0.35f, 5.0f), LightType.Point, new Color(1f, 0.85f, 0.66f), 0.7f, 5f, false);
            Kit("Lamp Square Ceiling", decor, new Vector3(7.3f, H - 0.12f, 5.0f), 0f, 0.12f, true, false);
            OfficeSceneBuilder.AddLight("Moonlight", lights, P(W - 0.6f, 1.6f, 4.6f), LightType.Point, new Color(0.45f, 0.55f, 0.9f), 0.3f, 3f, false);
            // Curtains either side of the window.
            foreach (float z in new[] { 3.75f, 5.45f })
                Box(decor, "Curtain", W - 0.12f, W - 0.04f, 0.6f, 2.45f, z - 0.15f, z + 0.15f, curtain, Vector2.one, false);
            Box(decor, "Curtain rail", W - 0.1f, W - 0.06f, 2.45f, 2.48f, 3.5f, 5.7f, trim, Vector2.one, false);
        }

        static void Bathroom()
        {
            var tub = Kit("Bathtub", furniture, new Vector3(8.1f, 0f, 0.45f), 0f, 1.7f, false);
            AlongX(tub);
            SnapZ(tub, 0f, 1f);
            SnapX(tub, W, -1f);
            var toilet = Kit("Toilet", furniture, new Vector3(8.6f, 0f, 2.1f), -90f, 0.8f, true);
            SnapX(toilet, W, -1f);
            var sink = Kit("Bathroom Sink", furniture, new Vector3(6.6f, 0f, Mid - 0.3f), 180f, 0.92f, true);
            SnapZ(sink, Mid, -1f);
            var mirror = Kit("Bathroom Mirror", decor, new Vector3(6.6f, 1.25f, Mid - 0.05f), 180f, 0.6f, false, false);
            SnapZ(mirror, Mid, -1f);
            Note(mirror, "I look exhausted.", "When did I start looking like this?");
            Kit("Trashcan", decor, new Vector3(6.0f, 0f, 0.3f), 0f, 0.35f, true);
            OfficeSceneBuilder.AddLight("Bathroom light", lights, P(7.3f, H - 0.35f, 1.5f), LightType.Point, new Color(0.92f, 0.96f, 1f), 0.8f, 3.8f, false);
            Kit("Lamp Square Ceiling", decor, new Vector3(7.3f, H - 0.12f, 1.5f), 0f, 0.12f, true, false);
        }

        static void Shell(float sinkX)
        {
            // Floors: wood, tiles in the kitchen and bathroom. Ceiling over everything.
            Box(shell, "Floor", -T, Split, -0.1f, 0f, -T, 5.6f, wood, new Vector2(2.5f, 2.5f));
            Box(shell, "Floor (kitchen)", -T, Split, -0.1f, 0f, 5.6f, D + T, kitchenTiles, new Vector2(1.2f, 1.2f));
            Box(shell, "Floor (bedroom)", Split, W + T, -0.1f, 0f, Mid, D + T, wood, new Vector2(2.5f, 2.5f));
            Box(shell, "Floor (bathroom)", Split, W + T, -0.1f, 0f, -T, Mid, tiles, new Vector2(1.2f, 1.2f));
            Box(shell, "Ceiling", -T, W + T, H, H + 0.1f, -T, D + T, ceiling, new Vector2(2f, 2f));

            // Outside walls, with the windows. South: living room + bathroom. North: kitchen + bed. West: front door. East: bedroom.
            WallX("Wall_S", -T, W + T, -T, 0f, plaster, (2.75f, 2.2f, 0.85f, 2.15f), (8.1f, 0.8f, 1.55f, 2.15f));
            WallX("Wall_N", -T, W + T, D, D + T, plaster, (sinkX, 1.0f, 1.3f, 2.1f));
            WallZ("Wall_W", 0f, D, -T, 0f, plaster);
            WallZ("Wall_E", 0f, D, W, W + T, plaster, (4.6f, 1.4f, 0.9f, 2.1f));
            // Inside walls: living room | bed/bath (two doors), bathroom | bedroom.
            WallZ("Wall_Inner", 0f, D, Split, Split + T, plaster, (2.2f, DoorW, 0f, DoorH), (3.9f, DoorW, 0f, DoorH));
            Box(shell, "Wall_Bath", Split + T, W, 0f, H, Mid, Mid + T, plaster, new Vector2(2f, 2f));
            // Tiles up the bathroom walls.
            Box(decor, "Bath wall tiles", W - 0.01f, W, 0f, 1.4f, 0f, Mid, tiles, new Vector2(1.2f, 1.2f), false);
            Box(decor, "Bath wall tiles", Split + T, W, 0f, 1.4f, 0f, 0.01f, tiles, new Vector2(1.2f, 1.2f), false);
            Box(decor, "Bath wall tiles", Split + T, W, 0f, 1.4f, Mid - 0.01f, Mid, tiles, new Vector2(1.2f, 1.2f), false);
            // Splashback over the kitchen counter.
            Box(decor, "Splashback", 0f, 3.9f, 0.92f, 1.3f, D - 0.01f, D, tiles, new Vector2(1.2f, 1.2f), false);

            // Doors you can open.
            var doorMat = OfficeSceneBuilder.Mat("Apt_Door", Liminal + "door_wood.png", new Color(0.9f, 0.86f, 0.8f), 0.25f);
            foreach (var (z, name) in new[] { (2.2f, "Bathroom door"), (3.9f, "Bedroom door") })
            {
                var hinge = MaintenanceRoomBuilder.MakeDoor(shell, name, P(Split + T * 0.5f, 0f, z), Vector3.left, DoorW, DoorH, doorMat);
                hinge.gameObject.AddComponent<ExitDoor>().width = DoorW + 0.034f;
                FrameAlongZ(name + " frame", Split - 0.02f, Split + T + 0.02f, z);
            }

            // Skirting boards round the living room and bedroom.
            Box(decor, "Skirting", 0f, Split, 0f, 0.1f, 0f, 0.02f, trim, Vector2.one, false);
            Box(decor, "Skirting", 0f, 0.02f, 0f, 0.1f, 0f, D, trim, Vector2.one, false);
            Box(decor, "Skirting", Split + T, W, 0f, 0.1f, D - 0.02f, D, trim, Vector2.one, false);
            Box(decor, "Skirting", W - 0.02f, W, 0f, 0.1f, Mid + T, D, trim, Vector2.one, false);
        }

        // ------------------------------------------------------------------ walls, windows, doors

        /// <summary>A wall running along X, with holes (centre, width, bottom, top) for windows and doors.</summary>
        static void WallX(string name, float x0, float x1, float z0, float z1, Material m, params (float c, float w, float y0, float y1)[] holes)
        {
            float cursor = x0;
            foreach (var h in holes.OrderBy(h => h.c))
            {
                float a = h.c - h.w * 0.5f, b = h.c + h.w * 0.5f;
                if (a > cursor) Box(shell, name, cursor, a, 0f, H, z0, z1, m, new Vector2(2f, 2f));
                if (h.y0 > 0f) Box(shell, name, a, b, 0f, h.y0, z0, z1, m, new Vector2(2f, 2f));
                if (h.y1 < H) Box(shell, name, a, b, h.y1, H, z0, z1, m, new Vector2(2f, 2f));
                if (h.y0 > 0f) Window(true, h.c, h.w, h.y0, h.y1, z0, z1);
                cursor = b;
            }
            if (x1 > cursor) Box(shell, name, cursor, x1, 0f, H, z0, z1, m, new Vector2(2f, 2f));
        }

        /// <summary>A wall running along Z, with holes (centre, width, bottom, top) for windows and doors.</summary>
        static void WallZ(string name, float z0, float z1, float x0, float x1, Material m, params (float c, float w, float y0, float y1)[] holes)
        {
            float cursor = z0;
            foreach (var h in holes.OrderBy(h => h.c))
            {
                float a = h.c - h.w * 0.5f, b = h.c + h.w * 0.5f;
                if (a > cursor) Box(shell, name, x0, x1, 0f, H, cursor, a, m, new Vector2(2f, 2f));
                if (h.y0 > 0f) Box(shell, name, x0, x1, 0f, h.y0, a, b, m, new Vector2(2f, 2f));
                if (h.y1 < H) Box(shell, name, x0, x1, h.y1, H, a, b, m, new Vector2(2f, 2f));
                if (h.y0 > 0f) Window(false, h.c, h.w, h.y0, h.y1, x0, x1);
                cursor = b;
            }
            if (z1 > cursor) Box(shell, name, x0, x1, 0f, H, cursor, z1, m, new Vector2(2f, 2f));
        }

        /// <summary>The night outside (a picture of a city), a white frame with a cross bar, and a sill.</summary>
        static void Window(bool alongX, float c, float w, float y0, float y1, float t0, float t1)
        {
            float mid = (t0 + t1) * 0.5f, f = 0.05f;
            var glass = GameObject.CreatePrimitive(PrimitiveType.Quad);
            glass.name = "Window (night)";
            Object.DestroyImmediate(glass.GetComponent<Collider>());
            glass.transform.SetParent(decor, false);
            glass.transform.position = alongX ? P(c, (y0 + y1) * 0.5f, mid) : P(mid, (y0 + y1) * 0.5f, c);
            glass.transform.localScale = new Vector3(w, y1 - y0, 1f);
            // Faces into the flat (the outside walls are at the low and high ends).
            Vector3 inward = alongX ? (mid < D * 0.5f ? Vector3.forward : Vector3.back) : (mid < W * 0.5f ? Vector3.right : Vector3.left);
            glass.transform.rotation = Quaternion.LookRotation(-inward);
            var r = glass.GetComponent<MeshRenderer>();
            r.sharedMaterial = night;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            // Stop you walking through it.
            var block = new GameObject("Window (blocker)");
            block.transform.SetParent(decor, false);
            block.transform.position = glass.transform.position;
            block.transform.rotation = glass.transform.rotation;
            block.AddComponent<BoxCollider>().size = new Vector3(w, y1 - y0, 0.05f);

            if (alongX)
            {
                Box(decor, "Window frame", c - w * 0.5f, c + w * 0.5f, y0, y0 + f, t0, t1, trim, Vector2.one, false);
                Box(decor, "Window frame", c - w * 0.5f, c + w * 0.5f, y1 - f, y1, t0, t1, trim, Vector2.one, false);
                Box(decor, "Window frame", c - w * 0.5f, c - w * 0.5f + f, y0, y1, t0, t1, trim, Vector2.one, false);
                Box(decor, "Window frame", c + w * 0.5f - f, c + w * 0.5f, y0, y1, t0, t1, trim, Vector2.one, false);
                Box(decor, "Window bar", c - 0.02f, c + 0.02f, y0, y1, mid - 0.02f, mid + 0.02f, trim, Vector2.one, false);
                float sill = inward.z > 0 ? t1 : t0;
                Box(decor, "Window sill", c - w * 0.5f - 0.06f, c + w * 0.5f + 0.06f, y0 - 0.04f, y0, Mathf.Min(sill, sill + inward.z * 0.12f), Mathf.Max(sill, sill + inward.z * 0.12f), trim, Vector2.one, false);
            }
            else
            {
                Box(decor, "Window frame", t0, t1, y0, y0 + f, c - w * 0.5f, c + w * 0.5f, trim, Vector2.one, false);
                Box(decor, "Window frame", t0, t1, y1 - f, y1, c - w * 0.5f, c + w * 0.5f, trim, Vector2.one, false);
                Box(decor, "Window frame", t0, t1, y0, y1, c - w * 0.5f, c - w * 0.5f + f, trim, Vector2.one, false);
                Box(decor, "Window frame", t0, t1, y0, y1, c + w * 0.5f - f, c + w * 0.5f, trim, Vector2.one, false);
                Box(decor, "Window bar", mid - 0.02f, mid + 0.02f, y0, y1, c - 0.02f, c + 0.02f, trim, Vector2.one, false);
                float sill = inward.x > 0 ? t1 : t0;
                Box(decor, "Window sill", Mathf.Min(sill, sill + inward.x * 0.12f), Mathf.Max(sill, sill + inward.x * 0.12f), y0 - 0.04f, y0, c - w * 0.5f - 0.06f, c + w * 0.5f + 0.06f, trim, Vector2.one, false);
            }
        }

        /// <summary>A painted frame round a doorway in a wall running along Z (t0..t1 is the wall's thickness).</summary>
        static void FrameAlongZ(string name, float t0, float t1, float c)
        {
            float hw = DoorW * 0.5f, ft = 0.07f;
            Box(decor, name, t0, t1, 0f, DoorH + ft, c - hw - ft, c - hw, trim, Vector2.one, false);
            Box(decor, name, t0, t1, 0f, DoorH + ft, c + hw, c + hw + ft, trim, Vector2.one, false);
            Box(decor, name, t0, t1, DoorH, DoorH + ft, c - hw - ft, c + hw + ft, trim, Vector2.one, false);
        }

        /// <summary>Your work ID, on the table. No name on it.</summary>
        static void Badge(Vector3 local)
        {
            var white = OfficeSceneBuilder.Mat("Apt_Badge", null, new Color(0.93f, 0.93f, 0.92f), 0.6f);
            var blue = OfficeSceneBuilder.Mat("Keycard_Stripe", null, new Color(0.15f, 0.35f, 0.8f), 0.5f);
            var grey = OfficeSceneBuilder.Mat("Apt_BadgePhoto", null, new Color(0.45f, 0.45f, 0.47f), 0.3f);
            var badge = new GameObject("Work badge").transform;
            badge.SetParent(decor, false);
            badge.position = P(local.x, local.y, local.z);
            badge.rotation = Quaternion.Euler(0f, 25f, 0f);
            Piece(badge, "Card", new Vector3(0f, 0.0015f, 0f), new Vector3(0.054f, 0.003f, 0.086f), white);
            Piece(badge, "Stripe", new Vector3(0f, 0.0032f, 0.03f), new Vector3(0.054f, 0.0006f, 0.016f), blue);
            Piece(badge, "Photo", new Vector3(0f, 0.0032f, -0.005f), new Vector3(0.022f, 0.0006f, 0.028f), grey);
            Piece(badge, "Lanyard", new Vector3(0.02f, 0.002f, 0.09f), new Vector3(0.012f, 0.003f, 0.12f), blue);
            Note(badge.gameObject, "My work badge.", "No name on it. Just EMPLOYEE.");
        }

        static void Piece(Transform parent, string name, Vector3 local, Vector3 size, Material m)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localScale = size;
            go.GetComponent<Renderer>().sharedMaterial = m;
        }

        // ------------------------------------------------------------------ helpers

        static Vector3 P(float x, float y, float z) => Origin + new Vector3(x, y, z);

        static Transform Group(Transform root, string name)
        {
            var t = new GameObject(name).transform;
            t.SetParent(root, false);
            return t;
        }

        static GameObject Box(Transform parent, string name, float x0, float x1, float y0, float y1, float z0, float z1, Material m, Vector2 tile, bool collider = true)
        {
            var go = OfficeSceneBuilder.Box(name, parent, P(Mathf.Min(x0, x1), Mathf.Min(y0, y1), Mathf.Min(z0, z1)),
                                            P(Mathf.Max(x0, x1), Mathf.Max(y0, y1), Mathf.Max(z0, z1)), m, tile, 3f);
            if (!collider) foreach (var c in go.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
            return go;
        }

        /// <summary>A Kenney Furniture Kit model, sized by height (or by its longest side), its front facing <paramref name="facing"/>.</summary>
        static GameObject Kit(string folder, Transform parent, Vector3 local, float facing, float size, bool byHeight, bool collider = true)
        {
            string dir = KitDir + folder;
            if (!Directory.Exists(dir)) { Debug.LogWarning("[Find The Exit] Missing furniture: " + dir); return null; }
            string path = Directory.GetFiles(dir, "*.obj").Select(p => p.Replace('\\', '/')).FirstOrDefault();
            if (path == null) return null;
            float scale = byHeight ? OfficeSceneBuilder.FitScale(path, height: size) : OfficeSceneBuilder.FitScale(path, width: size);
            var go = OfficeSceneBuilder.Spawn(path, parent, Origin + local, facing, scale, 180f, collider, null, null);
            if (go != null) go.name = Path.GetFileNameWithoutExtension(path);
            return go;
        }

        static void Note(GameObject go, params string[] lines)
        {
            if (go == null) return;
            go.AddComponent<Note>().lines = lines;
        }

        /// <summary>Turns a model so its long side runs along X.</summary>
        static void AlongX(GameObject go)
        {
            if (go == null) return;
            var b = OfficeSceneBuilder.WorldBounds(go);
            if (b.size.z > b.size.x) go.transform.Rotate(0f, 90f, 0f, Space.World);
        }

        static void SnapX(GameObject go, float wallX, float inward)
        {
            if (go == null) return;
            var b = OfficeSceneBuilder.WorldBounds(go);
            float edge = inward < 0f ? b.max.x : b.min.x;
            go.transform.position += new Vector3(Origin.x + wallX + inward * 0.01f - edge, 0f, 0f);
        }

        static void SnapZ(GameObject go, float wallZ, float inward)
        {
            if (go == null) return;
            var b = OfficeSceneBuilder.WorldBounds(go);
            float edge = inward < 0f ? b.max.z : b.min.z;
            go.transform.position += new Vector3(0f, 0f, Origin.z + wallZ + inward * 0.01f - edge);
        }

        // ------------------------------------------------------------------ textures

        static string Tex(string name, int size, System.Func<int, int, int, Color> pixel)
        {
            string path = OutDir + "/" + name + ".png";
            if (!File.Exists(path))
            {
                var tex = new Texture2D(size, size, TextureFormat.RGB24, false);
                var px = new Color[size * size];
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++) px[y * size + x] = pixel(x, y, size);
                tex.SetPixels(px);
                tex.Apply();
                File.WriteAllBytes(path, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(path);
                var ti = AssetImporter.GetAtPath(path) as TextureImporter;
                if (ti != null)
                {
                    ti.wrapMode = name == "Night city" ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
                    ti.anisoLevel = 4;
                    ti.SaveAndReimport();
                }
            }
            return path;
        }

        static float Hash(int x, int y, int seed)
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + seed * 2147483647);
            h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 0xFFFF) / 65535f;
        }

        /// <summary>Soft, blotchy painted plaster (tiles seamlessly).</summary>
        static Color Plaster(int x, int y, int s)
        {
            float v = 0f;
            for (int o = 0; o < 3; o++)
            {
                int cell = 32 >> o;
                int cx = x / cell, cy = y / cell, n = s / cell;
                float fx = (x % cell) / (float)cell, fy = (y % cell) / (float)cell;
                fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
                float a = Hash(cx % n, cy % n, o), b = Hash((cx + 1) % n, cy % n, o);
                float c = Hash(cx % n, (cy + 1) % n, o), d = Hash((cx + 1) % n, (cy + 1) % n, o);
                v += Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy) / (1 << o);
            }
            float g = 0.94f + v * 0.035f + Hash(x, y, 9) * 0.015f;
            return new Color(g, g, g);
        }

        /// <summary>Small white square tiles with grey grout.</summary>
        static Color BathTiles(int x, int y, int s)
        {
            int tile = s / 8, gx = x % tile, gy = y % tile;
            if (gx < 3 || gy < 3) return new Color(0.62f, 0.62f, 0.6f);
            float v = 0.9f + Hash(x / tile, y / tile, 3) * 0.06f - (gx < 6 || gy < 6 ? 0.04f : 0f);
            return new Color(v * 0.97f, v, v);
        }

        /// <summary>A black and white checkerboard, slightly worn.</summary>
        static Color Checker(int x, int y, int s)
        {
            int tile = s / 4;
            bool dark = ((x / tile) + (y / tile)) % 2 == 1;
            float n = Hash(x, y, 5) * 0.03f;
            if (x % tile < 2 || y % tile < 2) return new Color(0.5f, 0.5f, 0.5f);
            return dark ? new Color(0.16f + n, 0.16f + n, 0.18f + n) : new Color(0.88f - n, 0.87f - n, 0.84f - n);
        }

        /// <summary>A city at night: dark buildings with a few lit windows, and a navy sky.</summary>
        static Color NightCity(int x, int y, int s)
        {
            float sky = y / (float)s;
            var col = Color.Lerp(new Color(0.12f, 0.08f, 0.16f), new Color(0.015f, 0.02f, 0.06f), Mathf.Sqrt(sky));
            if (Hash(x, y, 11) > 0.9985f && sky > 0.5f) col = new Color(0.8f, 0.8f, 0.9f);   // a few stars
            // Buildings: columns of random width and height.
            int bx = 0, i = 0;
            while (bx <= x)
            {
                int width = 28 + (int)(Hash(i, 0, 21) * 70f);
                if (x < bx + width)
                {
                    int height = (int)(s * (0.18f + Hash(i, 1, 21) * 0.45f));
                    if (y < height)
                    {
                        col = new Color(0.03f, 0.03f, 0.045f) * (0.8f + Hash(i, 2, 21) * 0.5f);
                        int lx = x - bx - 4, ly = y - 6;
                        if (lx >= 0 && x < bx + width - 4 && ly >= 0 && y < height - 6 && lx % 10 < 5 && ly % 14 < 7
                            && Hash(i * 97 + lx / 10, ly / 14, 33) > 0.72f)
                            col = new Color(1f, 0.78f, 0.42f) * (0.6f + Hash(lx / 10, ly / 14, i) * 0.4f);
                    }
                    break;
                }
                bx += width;
                i++;
            }
            return col;
        }
    }
}
