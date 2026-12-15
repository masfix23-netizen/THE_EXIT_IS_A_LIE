using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace FindTheExit.EditorTools
{
    /// <summary>
    /// Builds the secret: on loops 1-2 the corridor's left-hand wall is plain wall. From the 3rd loop a panel in
    /// it hangs a few degrees ajar and can be pushed open (see <see cref="SecretDoor"/>). Behind it a short passage
    /// leads into a big maintenance room laid out like this (the sketch it was made from):
    ///
    ///                 [toilet]          [storage: old key on the shelf]
    ///       ┌─────────┤door├─────(fuse)─┤door├────────────┐
    ///       │ generator                        machine    │
    ///  entr ═   ──────────►                               │ pipes + valves
    ///       │ machine 3  furnace  pipes  lockers machine 2│
    ///       └─────────────────────────────────────────────┘
    ///
    /// The left side of the corridor has no windows looking at it, so the room can be as big as it likes there.
    /// Menu: Find The Exit > Build Secret Maintenance Room. It also runs by itself once per layout version.
    /// Everything goes inside the real level, so the loop copy gets it too.
    /// </summary>
    [InitializeOnLoad]
    public static class MaintenanceRoomBuilder
    {
        public const string RootName = "Secret Maintenance Room";
        /// <summary>Your own room. Lives next to RootName (not inside it), so rebuilding never touches it.</summary>
        public const string MyRoomName = "My Maintenance Room";
        const string ClaudeRoomName = "Claude's Room (hidden - tick it on to compare)";
        const string HiddenTag = " (hidden - cut by secret door)";
        const string MatDir = "Assets/FindTheExit/Generated/Materials";
        const string Liminal = "Assets/Art Packs/Kenney/Retro Textures Liminal/PNG/";
        const string Factory = "Assets/Art Packs/Kenney/Factory Kit/Models/FBX format/";
        const string Proto = "Assets/Art Packs/Kenney/Prototype Kit/Models/FBX format/";
        const string Warehouse = "Assets/Art Packs/Cartoon Warehouse Pack/Cartoon_Warehouse_Pack_Free/Individual/";
        const string KayKit = "Assets/Art Packs/KayKit Mixed Bag/KayKit_Mixed_Bag_1_FREE/Assets/fbx(unity)/";
        const string PipesPack = "Assets/Art Packs/Pipes Pack/PipesPack/prefab/PipeSet/";
        const string FurnitureKit = "Assets/Art Packs/Kenney/Furniture Kit/";

        // Which side of the corridor (-1 = left-hand wall walking to the exit, +1 = right). The room is big, so it
        // has to be on the left: on the right it would show through the office windows.
        const int Side = -1;
        // Where along the corridor the secret door goes (0 = office end, 1 = exit end). The nearest clear spot is used.
        const float PreferredAlong = 0.38f;
        const float DoorWidth = 0.9f, DoorHeight = 2.05f, PanelThickness = 0.08f;
        // Passage behind the secret door (metres).
        const float PassageLength = 1.0f, PassageHalfWidth = 0.7f, PassageHeight = 2.4f;
        // Main room, in "room space": u runs from the entrance (0) to the exit (RoomLength); v runs from the wall
        // with the toilet and storage doors (0) to the wall with the furnace and lockers (RoomWidth).
        const float RoomLength = 11.2f, RoomWidth = 5.2f, RoomHeight = 3f, Wall = 0.15f;
        const float SideRoomDepth = 1.6f, SideRoomHeight = 2.5f;
        const float InnerDoorWidth = 0.9f, InnerDoorHeight = 2.1f;
        const float ToiletU0 = 2.55f, ToiletU1 = 4.25f, StorageU0 = 6.5f, StorageU1 = 8.3f;
        // Kenney models face +Z; the cartoon packs face -X.
        const float KenneyFront = 0f, CartoonFront = -90f;
        // Bump this to make the room rebuild itself once after the next compile.
        const int LayoutVersion = 4;

        static string AutoKey => "FindTheExit.MaintenanceRoomBuilt.v" + LayoutVersion + ":" + Application.dataPath;
        /// <summary>True until this layout version has built itself once (other builders wait for it).</summary>
        internal static bool AutoBuildPending => !EditorPrefs.GetBool(AutoKey, false);

        static MaintenanceRoomBuilder()
        {
            if (Application.isBatchMode) return;
            if (!AutoBuildSwitch.Enabled) return;
            EditorApplication.delayCall += AutoBuildOnce;
            EditorApplication.playModeStateChanged += s => { if (s == PlayModeStateChange.EnteredEditMode) EditorApplication.delayCall += AutoBuildOnce; };
        }

        [MenuItem("Find The Exit/Build Secret Maintenance Room (rebuilds it)")]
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
            if (loop == null || loop.level == null)
                return "Couldn't find the level. Run Find The Exit > Set Up Loop first.";
            var level = loop.level;

            Undo.SetCurrentGroupName("Build Secret Maintenance Room");
            int undoGroup = Undo.GetCurrentGroup();
            Remove(level);

            // --- 1. the corridor wall the secret door goes in
            var corridor = level.Find("Corridor");
            if (corridor == null) return "Couldn't find \"Corridor\" in the level.";
            var walls = corridor.GetComponentsInChildren<MeshFilter>(true)
                .Where(mf => mf.gameObject.activeInHierarchy && LevelLoopSetup.IsBoxWall(mf))
                .Select(mf => (mf, b: LevelLoopSetup.WorldBounds(mf.gameObject)))
                .Where(w => w.b.size.y >= 2f && w.b.size.x < 0.4f && w.b.size.z > 1f)
                .ToList();
            if (walls.Count == 0) return "Couldn't find the corridor walls.";
            float midX = walls.Average(w => w.b.center.x);
            var sideWalls = walls.Where(w => (w.b.center.x - midX) * Side > 0f).ToList();
            if (sideWalls.Count == 0) return "Couldn't find the corridor's side wall.";
            float zMin = sideWalls.Min(w => w.b.min.z), zMax = sideWalls.Max(w => w.b.max.z);

            var corridorProps = corridor.Find("Props");
            var propBounds = corridorProps != null
                ? corridorProps.Cast<Transform>().Select(p => LevelLoopSetup.WorldBounds(p.gameObject)).ToList()
                : new List<Bounds>();

            // How far the whole thing reaches along the corridor either side of the secret door
            // (it must stay between the office and the exit end, or it would poke into them).
            float reachSideRooms = RoomWidth * 0.5f + 2f * Wall + SideRoomDepth;
            float reachOther = RoomWidth * 0.5f + Wall;

            // Find a spot: inside one wall piece, nothing in front of it, room fits alongside the corridor.
            float preferred = Mathf.Lerp(zMin, zMax, PreferredAlong);
            MeshFilter wallMf = null;
            Bounds wb = default;
            float c = 0f;
            for (int i = 0; i <= 24 && wallMf == null; i++)
            {
                float z = preferred + (i % 2 == 0 ? 1 : -1) * ((i + 1) / 2) * 0.3f;
                float za = z + Side * reachSideRooms, zb = z - Side * reachOther;
                if (Mathf.Min(za, zb) < zMin + 0.3f || Mathf.Max(za, zb) > zMax - 0.3f) continue;
                foreach (var sw in sideWalls)
                {
                    if (z - DoorWidth * 0.5f - 0.15f < sw.b.min.z || z + DoorWidth * 0.5f + 0.15f > sw.b.max.z) continue;
                    float front = Side > 0 ? sw.b.min.x : sw.b.max.x;
                    var clear = new Bounds(new Vector3(front - Side * 0.45f, 0.5f, z), new Vector3(0.9f, 1f, DoorWidth + 0.8f));
                    if (propBounds.Any(p => p.Intersects(clear))) continue;
                    wallMf = sw.mf; wb = sw.b; c = z;
                    break;
                }
            }
            if (wallMf == null) return "Couldn't find a clear stretch of corridor wall for the secret door.";

            float frontX = Side > 0 ? wb.min.x : wb.max.x;   // corridor-side face
            float backX = Side > 0 ? wb.max.x : wb.min.x;    // outside face

            var root = new GameObject(RootName).transform;
            root.SetParent(level, false);

            // --- 2. cut the doorway and make the secret panel from the same wall
            var opening = new Bounds(new Vector3(wb.center.x, DoorHeight * 0.5f, c), new Vector3(wb.size.x + 0.1f, DoorHeight, DoorWidth));
            var cutPieces = LevelLoopSetup.CutBox(wallMf, opening).ToList();
            foreach (var piece in cutPieces) Undo.RegisterCreatedObjectUndo(piece, "Cut secret doorway");

            float px0 = Mathf.Min(frontX, frontX + Side * PanelThickness), px1 = Mathf.Max(frontX, frontX + Side * PanelThickness);
            var panel = WallMesh.BoxFromNeighbour(wallMf, "SecretPanel",
                new Vector3(px0, 0.003f, c - DoorWidth * 0.5f + 0.002f), new Vector3(px1, DoorHeight - 0.002f, c + DoorWidth * 0.5f - 0.002f));

            var hingeGo = new GameObject("SecretDoor (opens from loop 3)");
            var hinge = hingeGo.transform;
            hinge.SetParent(root, false);
            hinge.position = new Vector3(frontX + Side * PanelThickness, 0f, c + DoorWidth * 0.5f);
            panel.transform.SetParent(hinge, true);
            var secret = hingeGo.AddComponent<SecretDoor>();
            secret.firstLoop = 3;
            secret.swingSign = -Side;
            secret.intoPassage = new Vector3(Side, 0f, 0f);

            Undo.RecordObject(wallMf.gameObject, "Hide cut wall");
            wallMf.gameObject.name += HiddenTag;
            wallMf.gameObject.SetActive(false);

            // Loops 1-2: the plain, uncut wall (no seams to give it away). Loop 3 on: the cut wall and the panel.
            var reveal = root.gameObject.AddComponent<LoopReveal>();
            reveal.firstLoop = 3;
            reveal.before = new[] { wallMf.gameObject };
            reveal.from = cutPieces.Concat(new[] { panel }).ToArray();

            // --- 3. room space
            float L = RoomLength, RW = RoomWidth, H = RoomHeight, w = Wall, mid = RW * 0.5f, pw = PassageHalfWidth;
            float uStart = PassageLength + Wall;   // from the corridor wall's outer face to the room's inside
            Vector3 Wp(float u, float y, float v) => new Vector3(backX + Side * (uStart + u), y, c + Side * (mid - v));
            var U = new Vector3(Side, 0f, 0f);    // world direction of +u (entrance -> exit)
            var V = new Vector3(0f, 0f, -Side);   // world direction of +v (door wall -> furnace wall)
            float Face(float du, float dv) { var d = U * du + V * dv; return Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg; }

            Transform Group(string name)
            {
                var t = new GameObject(name).transform;
                t.SetParent(root, false);
                return t;
            }
            var shell = Group("Shell");
            var doors = Group("Doors");
            var lights = Group("Lights");
            var pipes = Group("Pipes");
            var props = Group("Props");

            GameObject B(Transform parent, string name, float u0, float u1, float y0, float y1, float v0, float v1, Material m, Vector2 tile)
            {
                var a = Wp(u0, y0, v0); var b = Wp(u1, y1, v1);
                return OfficeSceneBuilder.Box(name, parent, Vector3.Min(a, b), Vector3.Max(a, b), m, tile, 3f);
            }
            GameObject S(Transform parent, string name, float u0, float u1, float y0, float y1, float v0, float v1, Material m) =>
                B(parent, name, u0, u1, y0, y1, v0, v1, m, Vector2.one);

            // --- 4. materials
            PrepareTextures("wall_concrete", "wall_concrete_dirt", "ceiling_medium", "pool_tiles_small", "pool_tiles_medium_uneven",
                            "door_wood", "door_wood_light", "door_emergency_exit_sign");
            var wallMat = OfficeSceneBuilder.Mat("Maint_Wall", Liminal + "wall_concrete_dirt.png", new Color(0.9f, 0.91f, 0.93f), 0.1f);
            var passMat = OfficeSceneBuilder.Mat("Maint_Passage", Liminal + "wall_concrete.png", new Color(0.62f, 0.64f, 0.68f), 0.08f);
            var floorMat = OfficeSceneBuilder.Mat("Maint_Floor", Liminal + "wall_concrete.png", new Color(0.7f, 0.72f, 0.74f), 0.2f);
            var ceilMat = OfficeSceneBuilder.Mat("Maint_Ceiling", Liminal + "ceiling_medium.png", new Color(0.72f, 0.73f, 0.75f), 0.05f);
            var tileWallMat = OfficeSceneBuilder.Mat("Maint_ToiletWall", Liminal + "pool_tiles_small.png", new Color(0.88f, 0.9f, 0.86f), 0.5f);
            var tileFloorMat = OfficeSceneBuilder.Mat("Maint_ToiletFloor", Liminal + "pool_tiles_medium_uneven.png", new Color(0.78f, 0.8f, 0.78f), 0.4f);
            // (Brighter than the colour you see: the pipe texture laid over them is light grey.)
            var greyMetal = OfficeSceneBuilder.Mat("Maint_Pipe_Grey", null, new Color(0.62f, 0.66f, 0.7f), 0.5f);
            var redPipe = OfficeSceneBuilder.Mat("Maint_Pipe_Red", null, new Color(0.7f, 0.2f, 0.15f), 0.45f);
            var rustPipe = OfficeSceneBuilder.Mat("Maint_Pipe_Rust", null, new Color(0.66f, 0.38f, 0.2f), 0.35f);
            var blackIron = OfficeSceneBuilder.Mat("Maint_BlackIron", null, new Color(0.11f, 0.11f, 0.12f), 0.4f);
            // The pipes pack's grimy metal texture (and its normal map) on the hand-placed pipes too.
            foreach (var pm in new[] { greyMetal, redPipe, rustPipe, blackIron }) PipeTexture(pm);
            var chrome = OfficeSceneBuilder.Mat("Maint_Chrome", null, new Color(0.8f, 0.82f, 0.85f), 0.85f);
            var hazardMat = OfficeSceneBuilder.Mat("Maint_Hazard", null, new Color(0.95f, 0.72f, 0.1f), 0.3f);
            var frameMat = OfficeSceneBuilder.Mat("DoorFrame", null, new Color(0.12f, 0.12f, 0.13f), 0.5f);
            Vector2 wallTile = new Vector2(1.4f, 2.6f), floorTile = new Vector2(1.2f, 1.2f), smallTile = new Vector2(0.8f, 0.8f);

            // --- 5. passage
            float pu0 = -w - PassageLength, pu1 = -w;
            B(shell, "Passage_Floor", pu0, pu1, -0.1f, 0f, mid - pw - w, mid + pw + w, floorMat, floorTile);
            B(shell, "Passage_Ceiling", pu0, pu1, PassageHeight, PassageHeight + 0.1f, mid - pw - w, mid + pw + w, passMat, floorTile);
            B(shell, "Passage_Wall_A", pu0, pu1, 0f, PassageHeight, mid - pw - w, mid - pw, passMat, wallTile);
            B(shell, "Passage_Wall_B", pu0, pu1, 0f, PassageHeight, mid + pw, mid + pw + w, passMat, wallTile);

            // --- 6. main room shell
            float tD = (ToiletU0 + ToiletU1) * 0.5f, sD = (StorageU0 + StorageU1) * 0.5f, hd = InnerDoorWidth * 0.5f;
            B(shell, "Room_Floor", -w, L + w, -0.1f, 0f, -w, RW + w, floorMat, floorTile);
            B(shell, "Room_Ceiling", -w, L + w, H, H + 0.1f, -w, RW + w, ceilMat, Vector2.one);
            B(shell, "Room_Wall_Front_A", -w, 0f, 0f, H, -w, mid - pw, wallMat, wallTile);
            B(shell, "Room_Wall_Front_B", -w, 0f, 0f, H, mid + pw, RW + w, wallMat, wallTile);
            B(shell, "Room_Wall_Front_Top", -w, 0f, PassageHeight, H, mid - pw, mid + pw, wallMat, wallTile);
            B(shell, "Room_Wall_Far", L, L + w, 0f, H, -w, RW + w, wallMat, wallTile);
            B(shell, "Room_Wall_Furnace", 0f, L, 0f, H, RW, RW + w, wallMat, wallTile);
            B(shell, "Room_Wall_Doors_1", 0f, tD - hd, 0f, H, -w, 0f, wallMat, wallTile);
            B(shell, "Room_Wall_Doors_2", tD + hd, sD - hd, 0f, H, -w, 0f, wallMat, wallTile);
            B(shell, "Room_Wall_Doors_3", sD + hd, L, 0f, H, -w, 0f, wallMat, wallTile);
            B(shell, "Room_Wall_Doors_Top_1", tD - hd, tD + hd, InnerDoorHeight, H, -w, 0f, wallMat, wallTile);
            B(shell, "Room_Wall_Doors_Top_2", sD - hd, sD + hd, InnerDoorHeight, H, -w, 0f, wallMat, wallTile);

            // Side rooms off the door wall (interior v from sv0 to sv1).
            float sv0 = -w - SideRoomDepth, sv1 = -w;
            void SideRoom(string name, float u0, float u1, Material wallM, Material floorM, Vector2 tile)
            {
                B(shell, "Room_" + name + "_Floor", u0 - w, u1 + w, -0.1f, 0f, sv0 - w, sv1, floorM, tile);
                B(shell, "Room_" + name + "_Ceiling", u0 - w, u1 + w, SideRoomHeight, SideRoomHeight + 0.1f, sv0 - w, sv1, ceilMat, Vector2.one);
                B(shell, "Room_" + name + "_Wall_Back", u0 - w, u1 + w, 0f, SideRoomHeight, sv0 - w, sv0, wallM, tile);
                B(shell, "Room_" + name + "_Wall_A", u0 - w, u0, 0f, SideRoomHeight, sv0, sv1, wallM, tile);
                B(shell, "Room_" + name + "_Wall_B", u1, u1 + w, 0f, SideRoomHeight, sv0, sv1, wallM, tile);
            }
            SideRoom("Toilet", ToiletU0, ToiletU1, tileWallMat, tileFloorMat, smallTile);
            SideRoom("Storage", StorageU0, StorageU1, wallMat, floorMat, wallTile);
            // Tile the toilet side of the door wall too.
            B(shell, "Room_Toilet_Tiles_A", ToiletU0, tD - hd, 0f, SideRoomHeight, sv1 - 0.01f, sv1, tileWallMat, smallTile);
            B(shell, "Room_Toilet_Tiles_B", tD + hd, ToiletU1, 0f, SideRoomHeight, sv1 - 0.01f, sv1, tileWallMat, smallTile);
            B(shell, "Room_Toilet_Tiles_Top", tD - hd, tD + hd, InnerDoorHeight, SideRoomHeight, sv1 - 0.01f, sv1, tileWallMat, smallTile);

            // --- 7. doors: toilet and storage open with E (like the exit door). The painted side of each door
            // (hinges on the left, handle on the right) faces the main room, so it swings on its hinge side.
            var toiletDoorMat = OfficeSceneBuilder.Mat("Maint_Door_Toilet", Liminal + "door_wood_light.png", Color.white, 0.2f);
            var storageDoorMat = OfficeSceneBuilder.Mat("Maint_Door_Storage", Liminal + "door_wood.png", Color.white, 0.2f);

            void Frame(string name, float u, float halfW, float height)
            {
                S(doors, name + "_Frame_A", u - halfW - 0.07f, u - halfW, 0f, height + 0.07f, 0f, 0.03f, frameMat);
                S(doors, name + "_Frame_B", u + halfW, u + halfW + 0.07f, 0f, height + 0.07f, 0f, 0.03f, frameMat);
                S(doors, name + "_Frame_Top", u - halfW - 0.07f, u + halfW + 0.07f, height, height + 0.07f, 0f, 0.03f, frameMat);
            }
            var toiletDoor = MakeDoor(doors, "ToiletDoor", Wp(tD, 0f, -w * 0.5f), V, InnerDoorWidth, InnerDoorHeight, toiletDoorMat);
            toiletDoor.gameObject.AddComponent<ExitDoor>().width = InnerDoorWidth + 0.034f;
            Frame("ToiletDoor", tD, hd, InnerDoorHeight);
            var storageDoor = MakeDoor(doors, "StorageDoor", Wp(sD, 0f, -w * 0.5f), V, InnerDoorWidth, InnerDoorHeight, storageDoorMat);
            storageDoor.gameObject.AddComponent<ExitDoor>().width = InnerDoorWidth + 0.034f;
            Frame("StorageDoor", sD, hd, InnerDoorHeight);

            // --- 8. lights. Point lights here shine through walls, so none may reach the corridor.
            var tubeMat = OfficeSceneBuilder.Mat("Maint_Tube", null, new Color(0.9f, 0.95f, 1f), 0.5f, new Color(0.8f, 0.95f, 1f) * 1.6f);
            var bulbMat = OfficeSceneBuilder.Mat("Maint_Bulb", null, new Color(1f, 0.9f, 0.7f), 0.5f, new Color(1f, 0.8f, 0.5f) * 2f);
            float firstLightU = 2.0f;
            float range = Mathf.Min(3.2f, Mathf.Abs(Wp(firstLightU, 0f, 0f).x - frontX) - 0.15f);
            foreach (float lu in new[] { firstLightU, 4.8f, 7.6f, 10.2f })
            {
                var housing = Prim(PrimitiveType.Cube, "TubeHousing", lights, Wp(lu, H - 0.03f, mid), new Vector3(1.3f, 0.06f, 0.22f), greyMetal);
                var tube = Prim(PrimitiveType.Cube, "Tube", lights, Wp(lu, H - 0.075f, mid), new Vector3(1.2f, 0.04f, 0.08f), tubeMat);
                housing.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
                tube.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
                var l = OfficeSceneBuilder.AddLight("MaintenanceLight", lights, Wp(lu, H - 0.5f, mid), LightType.Point,
                                                    new Color(0.82f, 0.92f, 1f), 1.3f, range, false);
                if (Mathf.Approximately(lu, 7.6f)) l.gameObject.AddComponent<FlickerLight>().tube = tube.GetComponent<Renderer>();
            }
            Light Bulb(string name, float u, float v, float ceiling, float r, float intensity, bool flicker)
            {
                Prim(PrimitiveType.Cylinder, name + "_Cord", lights, Wp(u, ceiling - 0.12f, v), new Vector3(0.012f, 0.12f, 0.012f), blackIron);
                var bulb = Prim(PrimitiveType.Sphere, name + "_Bulb", lights, Wp(u, ceiling - 0.28f, v), Vector3.one * 0.1f, bulbMat);
                bulb.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
                var l = OfficeSceneBuilder.AddLight(name, lights, Wp(u, ceiling - 0.4f, v), LightType.Point, new Color(1f, 0.82f, 0.6f), intensity, r, false);
                if (flicker)
                {
                    var f = l.gameObject.AddComponent<FlickerLight>();
                    f.tube = bulb.GetComponent<Renderer>();
                    f.tubeEmission = new Color(1f, 0.8f, 0.5f) * 2f;
                }
                return l;
            }
            Bulb("ToiletLight", tD, (sv0 + sv1) * 0.5f, SideRoomHeight, 1.8f, 0.9f, true);
            Bulb("StorageLight", sD, (sv0 + sv1) * 0.5f, SideRoomHeight, 1.8f, 0.7f, false);

            // --- 9. pipes (Pipes Pack: each set is modelled against a wall at z = 0, sticking out along +z)
            GameObject PipeSet(int n, float u, float y, float v, Vector3 inward, Vector3 wallPoint)
            {
                string path = PipesPack + "PipeSet_" + n + ".prefab";
                var go = OfficeSceneBuilder.Spawn(path, pipes, Wp(u, y, v), Mathf.Atan2(inward.x, inward.z) * Mathf.Rad2Deg, 1f, 0f, false, null, null);
                if (go != null) { go.name = "PipeSet_" + n; Snap(go, inward, wallPoint, 0.005f); }
                return go;
            }
            var furnaceIn = -V; var furnaceAt = Wp(0f, 0f, RW);
            // Twin runs along the top of the furnace wall, end to end.
            PipeSet(31, 2.09f, H - 0.42f, RW - 0.1f, furnaceIn, furnaceAt);
            PipeSet(31, 6.27f, H - 0.42f, RW - 0.1f, furnaceIn, furnaceAt);
            PipeSet(28, 8.98f, H - 0.38f, RW - 0.1f, furnaceIn, furnaceAt);
            PipeSet(28, 10.2f, H - 0.38f, RW - 0.1f, furnaceIn, furnaceAt);
            // A rack of pipes high on the door wall above the right-hand machines.
            PipeSet(26, 9.75f, 2.35f, 0.1f, V, Wp(0f, 0f, 0f));
            // Valves and risers on the far wall.
            PipeSet(37, L - 0.1f, 0f, 2.0f, -U, Wp(L, 0f, 0f));
            PipeSet(33, L - 0.1f, 0.85f, 3.25f, -U, Wp(L, 0f, 0f));
            PipeSet(16, L - 0.1f, 0f, 1.45f, -U, Wp(L, 0f, 0f));
            // A riser with a valve wheel by the generator, and a bundle up the passage-end wall.
            PipeSet(32, 0.25f, 0.4f, 1.85f, U, Wp(0f, 0f, 0f));
            PipeSet(22, 0.2f, 0f, RW - 0.7f, U, Wp(0f, 0f, 0f));
            // The three big upright pipes from the sketch.
            var upright = new[] { (u: 4.65f, r: 0.19f), (u: 5.15f, r: 0.225f), (u: 5.78f, r: 0.21f) };
            foreach (var (pu, pr) in upright)
            {
                var p = Wp(pu, 0f, RW - 0.42f);
                PipeY(pipes, "Pipe_Upright", p.x, p.z, 0f, H, pr, rustPipe);
                PipeY(pipes, "Pipe_Flange", p.x, p.z, 0.05f, 0.13f, pr + 0.04f, blackIron);
                PipeY(pipes, "Pipe_Flange", p.x, p.z, 2.1f, 2.18f, pr + 0.04f, blackIron);
            }
            var valveAt = Wp(5.15f, 1.25f, RW - 0.42f - 0.225f - 0.08f);
            var stem = Prim(PrimitiveType.Cylinder, "Valve_Stem", pipes, Wp(5.15f, 1.25f, RW - 0.42f - 0.225f - 0.04f), new Vector3(0.04f, 0.05f, 0.04f), blackIron);
            stem.transform.rotation = Quaternion.LookRotation(Vector3.up, V);
            var wheel = Prim(PrimitiveType.Cylinder, "Valve_Wheel", pipes, valveAt, new Vector3(0.32f, 0.015f, 0.32f), redPipe);
            wheel.transform.rotation = Quaternion.LookRotation(Vector3.up, V);

            // --- 10. machinery and props
            var factoryMat = KenneyMat("Kenney_Factory", Factory);
            var protoMat = KenneyMat("Kenney_Prototype", Proto);
            var warehouseAtlas = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/WarehouseAtlas.mat");
            var kayKitMat = OfficeSceneBuilder.Mat("KayKit_A", KayKit + "kaykit_texture_A.png", Color.white, 0.25f);
            float cartoonScale = OfficeSceneBuilder.ComputeCartoonScale();

            GameObject K(string dir, Material m, string name, Vector3 pos, float facing, float height = 0f, float width = 0f, bool collider = true)
            {
                string path = dir + name + ".fbx";
                float scale = OfficeSceneBuilder.FitScale(path, width, height);
                return OfficeSceneBuilder.Spawn(path, props, pos, facing, scale, KenneyFront, collider, m, null);
            }
            GameObject Cartoon(string name, Vector3 pos, float facing, bool collider = true) =>
                OfficeSceneBuilder.Spawn(Warehouse + name + "/" + name + ".fbx", props, pos, facing, cartoonScale, CartoonFront, collider, warehouseAtlas, null);

            // Walls, as (inward normal, a point on the wall) for snapping things against them.
            var doorWall = (n: V, p: Wp(0f, 0f, 0f));
            var furnaceWall = (n: -V, p: Wp(0f, 0f, RW));

            // Generator, top left: long side along the wall, front towards the entrance.
            var gen = K(Factory, factoryMat, "machine-fortified", Wp(1.5f, 0f, 0.7f), Face(-1f, 0f), height: 1.2f);
            Snap(gen, doorWall.n, doorWall.p);
            if (gen != null)
            {
                var gb = LevelLoopSetup.WorldBounds(gen);
                PipeY(pipes, "Generator_Exhaust", gb.center.x, gb.center.z, gb.max.y - 0.05f, H, 0.1f, blackIron);
            }
            K(Factory, factoryMat, "indicator-special-lines", Wp(1.5f, 0.004f, 1.75f), Face(0f, 1f), width: 1.0f, collider: false);

            // Machine, top right.
            var m1 = K(Factory, factoryMat, "machine", Wp(9.25f, 0f, 0.7f), Face(0f, 1f), height: 1.1f);
            Snap(m1, doorWall.n, doorWall.p);
            var m1b = K(Factory, factoryMat, "machine-window", Wp(10.3f, 0f, 0.7f), Face(0f, 1f), height: 1.1f);
            Snap(m1b, doorWall.n, doorWall.p);
            Cartoon("Drum_Steel_Blue", Wp(8.35f, 0f, 0.45f), Face(0f, 1f));

            // Machine 3, bottom left.
            var m3 = K(Factory, factoryMat, "scanner-low", Wp(1.58f, 0f, 4.4f), Face(-1f, 0f), height: 1.07f);
            Snap(m3, furnaceWall.n, furnaceWall.p, 0.3f);

            // Furnace: built from boxes, with a glowing firebox and a flue up into the ceiling.
            var ironMat = OfficeSceneBuilder.Mat("Maint_FurnaceBody", null, new Color(0.36f, 0.11f, 0.08f), 0.3f);
            var glowMat = OfficeSceneBuilder.Mat("Maint_FurnaceGlow", null, new Color(1f, 0.45f, 0.1f), 0.5f, new Color(1f, 0.42f, 0.08f) * 3f);
            float f0 = 2.68f, f1 = 3.95f, fv0 = RW - 0.03f - 0.9f, fv1 = RW - 0.03f, fc = (f0 + f1) * 0.5f;
            var furnace = new GameObject("Furnace").transform;
            furnace.SetParent(props, false);
            S(furnace, "Furnace_Plinth", f0 - 0.03f, f1 + 0.03f, 0f, 0.08f, fv0 - 0.03f, fv1, blackIron);
            S(furnace, "Furnace_Body", f0, f1, 0.08f, 1.45f, fv0, fv1, ironMat);
            S(furnace, "Furnace_Top", f0 + 0.05f, f1 - 0.05f, 1.45f, 1.53f, fv0 + 0.05f, fv1 - 0.05f, blackIron);
            S(furnace, "Furnace_FireboxFrame", fc - 0.34f, fc + 0.34f, 0.3f, 0.85f, fv0 - 0.02f, fv0, blackIron);
            var glow = S(furnace, "Furnace_Fire", fc - 0.27f, fc + 0.27f, 0.37f, 0.78f, fv0 - 0.025f, fv0 - 0.02f, glowMat);
            for (int k = 0; k < 5; k++)
            {
                float bu = fc - 0.22f + k * 0.11f;
                S(furnace, "Furnace_Bar", bu, bu + 0.025f, 0.37f, 0.78f, fv0 - 0.04f, fv0 - 0.025f, blackIron);
            }
            S(furnace, "Furnace_Handle", fc + 0.38f, fc + 0.46f, 0.55f, 0.6f, fv0 - 0.06f, fv0 - 0.02f, blackIron);
            var flue = Wp(fc, 0f, (fv0 + fv1) * 0.5f);
            PipeY(pipes, "Furnace_Flue", flue.x, flue.z, 1.53f, H, 0.14f, blackIron);
            var fireLight = OfficeSceneBuilder.AddLight("FurnaceGlow", lights, Wp(fc, 0.6f, fv0 - 0.6f), LightType.Point,
                                                        new Color(1f, 0.55f, 0.2f), 1.4f, 2.4f, false);
            var fire = fireLight.gameObject.AddComponent<FlickerLight>();
            fire.fire = true;
            fire.tube = glow != null ? glow.GetComponent<Renderer>() : null;
            fire.tubeEmission = new Color(1f, 0.42f, 0.08f) * 3f;
            K(Factory, factoryMat, "indicator-special-lines", Wp(fc, 0.004f, fv0 - 0.75f), Face(0f, -1f), width: 0.9f, collider: false);

            // Lockers, bottom middle.
            var lockerMat = OfficeSceneBuilder.Mat("Maint_Locker", null, new Color(0.36f, 0.46f, 0.56f), 0.45f);
            var lockerDoorMat = OfficeSceneBuilder.Mat("Maint_LockerDoor", null, new Color(0.42f, 0.52f, 0.62f), 0.5f);
            var lockers = new GameObject("Lockers").transform;
            lockers.SetParent(props, false);
            for (int i = 0; i < 3; i++)
            {
                float u0 = 6.85f + i * 0.46f, back = RW - 0.02f, front = RW - 0.47f;
                S(lockers, "Locker_" + (i + 1), u0 + 0.005f, u0 + 0.455f, 0f, 1.85f, front, back, lockerMat);
                S(lockers, "Locker_" + (i + 1) + "_Door", u0 + 0.03f, u0 + 0.43f, 0.05f, 1.8f, front - 0.01f, front, lockerDoorMat);
                for (int k = 0; k < 3; k++)
                    S(lockers, "Locker_Vent", u0 + 0.1f, u0 + 0.36f, 1.52f + k * 0.05f, 1.538f + k * 0.05f, front - 0.015f, front - 0.01f, blackIron);
                S(lockers, "Locker_Handle", u0 + 0.36f, u0 + 0.39f, 0.92f, 1.08f, front - 0.03f, front - 0.01f, chrome);
            }
            var hat = K(Proto, protoMat, "hat-hard", Wp(7.31f, 1.85f, RW - 0.25f), Face(1f, -1f), width: 0.3f, collider: false);
            AbandonedOfficeBuilder.MakePickup(hat, "hard_hat", "Hard hat", "hard_hat#maintenance", new Vector3(-15f, 30f, 0f));

            // Machine 2, bottom right.
            var m2 = K(Factory, factoryMat, "machine-connection-pipe", Wp(10.08f, 0f, 4.6f), Face(-1f, 0f), height: 1.5f);
            Snap(m2, furnaceWall.n, furnaceWall.p, 0.05f);

            // Fuse box on the door wall, between the toilet and the storage room.
            var fuse = new GameObject("FuseBox").transform;
            fuse.SetParent(props, false);
            var fuseMat = OfficeSceneBuilder.Mat("Maint_FuseBox", null, new Color(0.55f, 0.57f, 0.55f), 0.35f);
            var fuseDoorMat = OfficeSceneBuilder.Mat("Maint_FuseBoxDoor", null, new Color(0.64f, 0.66f, 0.62f), 0.4f);
            var ledMat = OfficeSceneBuilder.Mat("Maint_LedRed", null, new Color(1f, 0.1f, 0.05f), 0.6f, new Color(1f, 0.08f, 0.03f) * 2.5f);
            S(fuse, "FuseBox_Body", 5.2f, 5.8f, 1.1f, 1.9f, 0f, 0.16f, fuseMat);
            S(fuse, "FuseBox_Door", 5.23f, 5.77f, 1.13f, 1.87f, 0.16f, 0.17f, fuseDoorMat);
            S(fuse, "FuseBox_Stripe", 5.25f, 5.75f, 1.76f, 1.82f, 0.17f, 0.175f, hazardMat);
            S(fuse, "FuseBox_Led", 5.68f, 5.72f, 1.2f, 1.24f, 0.17f, 0.18f, ledMat);
            S(fuse, "FuseBox_Handle", 5.27f, 5.3f, 1.42f, 1.58f, 0.17f, 0.19f, chrome);
            var conduit = Wp(5.5f, 0f, 0.08f);
            PipeY(pipes, "FuseBox_Conduit", conduit.x, conduit.z, 1.9f, H, 0.03f, greyMetal);

            // Toilet room (Furniture Kit, whose models face -Z): toilet against the back wall, a sink with a mirror
            // on the side wall, a roll of paper and a bin.
            GameObject Kit(string folder, string file, Vector3 pos, float facing, float height, bool collider = true)
            {
                string path = FurnitureKit + folder + "/" + file + ".obj";
                var go = OfficeSceneBuilder.Spawn(path, props, pos, facing, OfficeSceneBuilder.FitScale(path, height: height), 180f, collider, null, null);
                if (go != null) go.name = file;
                return go;
            }
            var seatMat = OfficeSceneBuilder.Mat("Maint_ToiletSeat", null, new Color(0.88f, 0.88f, 0.85f), 0.6f);
            // The door swings in from its hinge (low-u side of the doorway), so keep its arc clear.
            float tu = ToiletU1 - 0.33f;
            var toiletGo = Kit("Toilet", "toilet", Wp(tu, 0f, sv0 + 0.4f), Face(0f, 1f), 0.8f);
            Snap(toiletGo, V, Wp(0f, 0f, sv0), 0.02f);
            var sink = Kit("Bathroom Sink", "bathroomSink", Wp(ToiletU0 + 0.3f, 0f, sv0 + 0.38f), Face(1f, 0f), 0.88f);
            Snap(sink, U, Wp(ToiletU0, 0f, 0f), 0.01f);
            var mirror = Kit("Bathroom Mirror", "bathroomMirror", Wp(ToiletU0 + 0.1f, 1.15f, sv0 + 0.38f), Face(1f, 0f), 0.6f, false);
            Snap(mirror, U, Wp(ToiletU0, 0f, 0f), 0.005f);
            Kit("Trashcan", "trashcan", Wp(tu - 0.48f, 0f, sv0 + 0.22f), Face(1f, 0.5f), 0.42f);
            var roll = Prim(PrimitiveType.Cylinder, "ToiletRoll", props, Wp(tu - 0.45f, 0.72f, sv0 + 0.08f), new Vector3(0.11f, 0.05f, 0.11f), seatMat);
            roll.transform.rotation = Quaternion.LookRotation(V) * Quaternion.Euler(0f, 0f, 90f);

            // Storage room: two cones, and a metal shelf of odds and ends.
            Cartoon("Traffic_Cone", Wp(6.85f, 0f, sv0 + 0.3f), Face(1f, 0.3f));
            Cartoon("Traffic_Cone", Wp(7.25f, 0f, sv0 + 0.42f), Face(-0.4f, 1f));
            var shelf = new GameObject("StorageShelf").transform;
            shelf.SetParent(props, false);
            float s0 = StorageU1 - 0.44f, s1 = StorageU1 - 0.04f, sh0 = sv0 + 0.1f, sh1 = sv1 - 0.3f;
            foreach (var (pu, pv) in new[] { (s0, sh0), (s1 - 0.04f, sh0), (s0, sh1 - 0.04f), (s1 - 0.04f, sh1 - 0.04f) })
                S(shelf, "Shelf_Post", pu, pu + 0.04f, 0f, 1.8f, pv, pv + 0.04f, greyMetal);
            foreach (float y in new[] { 0.15f, 0.6f, 1.05f, 1.5f })
                S(shelf, "Shelf_Board", s0, s1, y, y + 0.03f, sh0, sh1, greyMetal);
            float sc = (s0 + s1) * 0.5f;
            K(Factory, factoryMat, "box-small", Wp(sc, 0.18f, sh0 + 0.35f), Face(1f, 0f), height: 0.3f, collider: false);
            K(Factory, factoryMat, "box-small", Wp(sc, 0.63f, sh0 + 0.3f), Face(1f, 0.2f), height: 0.22f, collider: false);
            K(Factory, factoryMat, "box-small", Wp(sc, 0.63f, sh1 - 0.3f), Face(1f, -0.1f), height: 0.22f, collider: false);
            OfficeSceneBuilder.Spawn(KayKit + "mining_helmet.fbx", props, Wp(sc, 1.08f, sh0 + 0.35f), Face(-1f, 0.3f),
                                     OfficeSceneBuilder.FitScale(KayKit + "mining_helmet.fbx", width: 0.3f), 0f, false, kayKitMat, null);
            OfficeSceneBuilder.Spawn(KayKit + "waterbottle_A.fbx", props, Wp(sc, 1.08f, sh1 - 0.25f), Face(-1f, 0f),
                                     OfficeSceneBuilder.FitScale(KayKit + "waterbottle_A.fbx", height: 0.25f), 0f, false, kayKitMat, null);
            K(Factory, factoryMat, "cog-a", Wp(sc, 1.53f, (sh0 + sh1) * 0.5f), Face(1f, 0f), width: 0.3f, collider: false);

            // The old key that opens the door that appears in the office on loop 5, lying on the shelf at chest height.
            var key = AbandonedOfficeBuilder.DoorPackPart(props, "Old key", AbandonedOfficeBuilder.KeyPart);
            if (key != null)
            {
                key.transform.rotation = Quaternion.Euler(0f, Face(1f, 0f) + 35f, 0f);
                var kb = OfficeSceneBuilder.WorldBounds(key);
                var target = Wp(s0 + 0.13f, 1.08f, (sh0 + sh1) * 0.5f + 0.05f);
                key.transform.position += new Vector3(target.x - kb.center.x, target.y + 0.002f - kb.min.y, target.z - kb.center.z);
                AbandonedOfficeBuilder.MakePickup(key, AbandonedOfficeBuilder.KeyItem, "Old key", "old_key#maintenance", new Vector3(-70f, 0f, 25f), 1.15f);
            }

            Undo.RegisterCreatedObjectUndo(root.gameObject, "Build Secret Maintenance Room");
            // If you've made your own room, keep showing yours: this one goes back to being a hidden reference.
            var myRoom = level.Find(MyRoomName);
            if (myRoom != null) HideClaudeRoom(root, myRoom.gameObject.activeSelf);
            Undo.CollapseUndoOperations(undoGroup);
            LevelLoopSetup.RefreshCopy(scene, true);
            EditorSceneManager.MarkSceneDirty(scene);

            if (myRoom != null)
                return "Rebuilt the secret door and passage, and Claude's room (hidden, for reference).\n\n" +
                       "\"" + MyRoomName + "\" wasn't touched.\n\nPress Ctrl+S to save the scene.";
            return "Built the secret maintenance room!\n\n" +
                   "• A panel in the corridor's " + (Side > 0 ? "right" : "left") + "-hand wall (\"" + wallMf.name.Replace(HiddenTag, "") +
                   "\") is plain wall on loops 1-2. From the 3rd loop a panel in it hangs slightly ajar and E pushes it open.\n" +
                   "• Behind it: the maintenance room from your sketch, with a toilet and a storage room off it " +
                   "(under \"" + RootName + "\" in the level). The old key for the loop-5 door is on the storage shelf.\n\n" +
                   "Press Ctrl+S to save the scene. Run Find The Exit > Build Secret Maintenance Room again any time to rebuild it.";
        }

        /// <summary>
        /// A hinged door: returns the hinge (on one edge); the panel hangs off it along the hinge's +X.
        /// The door texture (hinges painted on its left, handle on its right) reads correctly on the side facing
        /// <paramref name="viewSide"/>, and the hinge is put on that painted-hinge edge.
        /// </summary>
        internal static Transform MakeDoor(Transform parent, string name, Vector3 bottomCenter, Vector3 viewSide, float width, float height, Material mat)
        {
            // DoorMesh shows the texture the right way round on its -Z face, so -Z (local) must face viewSide.
            var forward = -viewSide.normalized;
            var right = Vector3.Cross(Vector3.up, forward);
            var hinge = new GameObject(name).transform;
            hinge.SetParent(parent, false);
            hinge.position = bottomCenter - right * (width * 0.5f);
            hinge.rotation = Quaternion.LookRotation(forward, Vector3.up);

            // Slightly bigger than the doorway so its edges tuck into the wall.
            var size = new Vector3(width + 0.034f, height + 0.034f, 0.05f);
            var panel = new GameObject("DoorPanel");
            panel.transform.SetParent(hinge, false);
            panel.transform.localPosition = new Vector3(size.x * 0.5f, size.y * 0.5f + 0.001f, 0f);
            panel.AddComponent<MeshFilter>().sharedMesh = OfficeSceneBuilder.DoorMesh(size);
            panel.AddComponent<MeshRenderer>().sharedMaterial = mat;
            panel.AddComponent<BoxCollider>().size = size;
            return hinge;
        }

        // ------------------------------------------------------------------ your own room

        [MenuItem("Find The Exit/Start My Own Maintenance Room")]
        public static void StartMyOwnMenu()
        {
            string result = StartMyOwn(SceneManager.GetActiveScene());
            EditorUtility.DisplayDialog("Find The Exit", result, "OK");
        }

        [MenuItem("Find The Exit/Switch Maintenance Room (mine / Claude's)")]
        public static void SwitchRoomsMenu()
        {
            var scene = SceneManager.GetActiveScene();
            var loop = FindLoop(scene);
            var level = loop != null ? loop.level : null;
            var mine = level != null ? level.Find(MyRoomName) : null;
            var claude = level != null ? level.Find(RootName + "/" + ClaudeRoomName) : null;
            if (mine == null || claude == null)
            {
                EditorUtility.DisplayDialog("Find The Exit", "Nothing to switch yet. Use Find The Exit > Start My Own Maintenance Room first.", "OK");
                return;
            }
            bool showMine = !mine.gameObject.activeSelf;
            Undo.RecordObjects(new Object[] { mine.gameObject, claude.gameObject }, "Switch maintenance room");
            mine.gameObject.SetActive(showMine);
            claude.gameObject.SetActive(!showMine);
            Selection.activeGameObject = showMine ? mine.gameObject : claude.gameObject;
            LevelLoopSetup.RefreshCopy(scene, true);
            EditorSceneManager.MarkSceneDirty(scene);
            Debug.Log("[Find The Exit] Showing " + (showMine ? "your" : "Claude's") + " maintenance room.");
        }

        /// <summary>
        /// Hides Claude's room (kept as a reference you can switch back on) and gives you "My Maintenance Room":
        /// an empty copy of the room's walls, floor, ceiling and doors plus one light, at the end of the secret passage.
        /// The secret door and the passage stay as they are.
        /// </summary>
        public static string StartMyOwn(Scene scene)
        {
            var loop = FindLoop(scene);
            if (loop == null || loop.level == null) return "Couldn't find the level. Run Find The Exit > Set Up Loop first.";
            var level = loop.level;
            if (level.Find(MyRoomName) != null)
                return "You already have \"" + MyRoomName + "\" in the level.\n\n" +
                       "Use Find The Exit > Switch Maintenance Room to flip between yours and Claude's.";

            var root = level.Find(RootName);
            if (root == null)
            {
                Build(scene);
                root = level.Find(RootName);
                if (root == null) return "Couldn't build the secret door and passage.";
            }

            Undo.SetCurrentGroupName("Start My Own Maintenance Room");
            int undoGroup = Undo.GetCurrentGroup();

            var claude = HideClaudeRoom(root, true);

            var my = new GameObject(MyRoomName).transform;
            my.SetParent(level, false);
            my.SetSiblingIndex(root.GetSiblingIndex() + 1);
            void CopyChildren(Transform from, string intoName)
            {
                var into = new GameObject(intoName).transform;
                into.SetParent(my, false);
                if (from == null) return;
                foreach (Transform t in from)
                {
                    var copy = Object.Instantiate(t.gameObject, into);
                    copy.name = t.name;
                    copy.transform.SetPositionAndRotation(t.position, t.rotation);
                }
            }
            CopyChildren(claude.Find("Room Shell"), "Walls Floor Ceiling (resize, retexture or delete)");
            CopyChildren(claude.Find("Doors"), "Doors");
            var props = new GameObject("Props (put your stuff in here)").transform;
            props.SetParent(my, false);
            var lights = new GameObject("Lights (keep them 3m+ from the corridor wall)").transform;
            lights.SetParent(my, false);
            var claudeLights = claude.Find("Lights");
            var firstLight = claudeLights != null ? claudeLights.GetComponentsInChildren<Light>(true).FirstOrDefault(l => l.name == "MaintenanceLight") : null;
            if (firstLight != null)
            {
                var l = Object.Instantiate(firstLight.gameObject, lights);
                l.name = "Light";
                l.transform.position = firstLight.transform.position;
                foreach (var f in l.GetComponents<FlickerLight>()) Object.DestroyImmediate(f);
            }

            Undo.RegisterCreatedObjectUndo(my.gameObject, "Start My Own Maintenance Room");
            Undo.CollapseUndoOperations(undoGroup);
            Selection.activeGameObject = my.gameObject;
            LevelLoopSetup.RefreshCopy(scene, true);
            EditorSceneManager.MarkSceneDirty(scene);

            return "Made \"" + MyRoomName + "\" (selected): an empty room at the end of the secret passage, " +
                   "with its doors and one light. Put your stuff under its Props folder.\n\n" +
                   "Claude's room is still there, hidden, under \"" + RootName + "\". " +
                   "Find The Exit > Switch Maintenance Room flips between the two.\n\n" +
                   "Tips:\n" +
                   "• Edit the real level, not the grey \"next loop\" copy (that one is rebuilt from yours).\n" +
                   "• Lights shine through walls here, so keep them about 3 m from the corridor wall or the corridor will glow and give the secret away.\n" +
                   "• Rebuilding Claude's room never touches yours.\n\n" +
                   "Press Ctrl+S to save the scene.";
        }

        /// <summary>
        /// Moves the room part of Claude's build (room walls, doors, lights, pipes, props) into one container and
        /// hides it, leaving the secret door and passage working. Returns the container.
        /// </summary>
        static Transform HideClaudeRoom(Transform root, bool hide)
        {
            var existing = root.Find(ClaudeRoomName);
            if (existing != null)
            {
                Undo.RecordObject(existing.gameObject, "Hide Claude's room");
                existing.gameObject.SetActive(!hide);
                return existing;
            }

            var container = new GameObject(ClaudeRoomName).transform;
            container.SetParent(root, false);
            Undo.RegisterCreatedObjectUndo(container.gameObject, "Hide Claude's room");
            var roomShell = new GameObject("Room Shell").transform;
            roomShell.SetParent(container, false);
            Undo.RegisterCreatedObjectUndo(roomShell.gameObject, "Hide Claude's room");

            var shell = root.Find("Shell");
            if (shell != null)
                foreach (var t in shell.Cast<Transform>().Where(t => t.name.StartsWith("Room_")).ToList())
                    Undo.SetTransformParent(t, roomShell, "Hide Claude's room");
            foreach (var n in new[] { "Doors", "Lights", "Pipes", "Props" })
            {
                var t = root.Find(n);
                if (t != null) Undo.SetTransformParent(t, container, "Hide Claude's room");
            }
            if (shell != null) shell.name = "Passage";
            container.gameObject.SetActive(!hide);
            return container;
        }

        /// <summary>Takes out a previously built room and puts the corridor wall back.</summary>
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

        static LevelLoop FindLoop(Scene scene)
        {
            if (!scene.IsValid() || !scene.isLoaded) return null;
            foreach (var r in scene.GetRootGameObjects())
            foreach (var l in r.GetComponentsInChildren<LevelLoop>(true))
                if (l.GetComponentInParent<LevelLoopCopy>(true) == null) return l;
            return null;
        }

        /// <summary>Slides an object (along the wall's normal) until its back touches the wall, leaving a small gap.</summary>
        static void Snap(GameObject go, Vector3 inwardNormal, Vector3 pointOnWall, float gap = 0.03f)
        {
            if (go == null) return;
            var b = LevelLoopSetup.WorldBounds(go);
            if (Mathf.Abs(inwardNormal.x) > 0.5f)
            {
                float edge = inwardNormal.x > 0f ? b.min.x : b.max.x;
                go.transform.position += new Vector3(pointOnWall.x + Mathf.Sign(inwardNormal.x) * gap - edge, 0f, 0f);
            }
            else
            {
                float edge = inwardNormal.z > 0f ? b.min.z : b.max.z;
                go.transform.position += new Vector3(0f, 0f, pointOnWall.z + Mathf.Sign(inwardNormal.z) * gap - edge);
            }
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

        static void PipeX(Transform parent, string name, float x0, float x1, float y, float z, float radius, Material mat)
        {
            var p = Prim(PrimitiveType.Cylinder, name, parent, new Vector3((x0 + x1) * 0.5f, y, z), new Vector3(radius * 2f, (x1 - x0) * 0.5f, radius * 2f), mat);
            p.transform.rotation = Quaternion.Euler(0f, 0f, 90f);
        }

        static void PipeY(Transform parent, string name, float x, float z, float y0, float y1, float radius, Material mat)
        {
            Prim(PrimitiveType.Cylinder, name, parent, new Vector3(x, (y0 + y1) * 0.5f, z), new Vector3(radius * 2f, (y1 - y0) * 0.5f, radius * 2f), mat);
        }

        /// <summary>
        /// Puts the pipes pack's metal texture on a plain colour material: the plain, grimy strip at the top of
        /// Pipe3_albedo, wrapped round the pipe and stretched along it (reads as streaks of grime and rust).
        /// </summary>
        static void PipeTexture(Material m)
        {
            const string dir = "Assets/Art Packs/Pipes Pack/PipesPack/Textures/Pipe3/";
            var albedo = AssetDatabase.LoadAssetAtPath<Texture2D>(dir + "Pipe3_albedo.png");
            var normal = AssetDatabase.LoadAssetAtPath<Texture2D>(dir + "Pipe3_normal.png");
            if (albedo == null) return;
            var scale = new Vector2(1f, 0.14f);
            var offset = new Vector2(0f, 0.855f);
            m.SetTexture("_BaseMap", albedo);
            m.mainTexture = albedo;
            m.SetTextureScale("_BaseMap", scale);
            m.SetTextureOffset("_BaseMap", offset);
            m.mainTextureScale = scale;
            m.mainTextureOffset = offset;
            if (normal != null)
            {
                m.SetTexture("_BumpMap", normal);
                m.SetTextureScale("_BumpMap", scale);
                m.SetTextureOffset("_BumpMap", offset);
                m.EnableKeyword("_NORMALMAP");
            }
            m.SetFloat("_Metallic", 0.55f);
            EditorUtility.SetDirty(m);
        }

        /// <summary>Kenney kits use one shared colour-palette texture per kit.</summary>
        static Material KenneyMat(string name, string fbxDir)
        {
            string texDir = fbxDir + "Textures";
            string tex = Directory.Exists(texDir) ? Directory.GetFiles(texDir, "*.png").Select(p => p.Replace('\\', '/')).FirstOrDefault() : null;
            if (tex == null) Debug.LogWarning("[Find The Exit] No colour map found in " + texDir);
            return OfficeSceneBuilder.Mat(name, tex, Color.white, 0.25f);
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
    }
}
