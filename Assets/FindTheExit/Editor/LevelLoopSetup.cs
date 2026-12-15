using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FindTheExit.EditorTools
{
    /// <summary>
    /// Editor side of the endless loop:
    ///  • "Set Up Loop" cuts proper doorways where the exit door and the entrance door are, lines the doors
    ///    up, and wires the LevelLoop component. It works on whatever level you've built (with Undo).
    ///  • The "next loop" copy is rebuilt from your level automatically when you press Play or save.
    /// </summary>
    [InitializeOnLoad]
    public static class LevelLoopSetup
    {
        const string CopyName = "Level (next loop) - auto copy, edit the real level instead";
        const float DoorwayHalfWidth = 0.55f;
        const float DoorwayHeight = 2.2f;

        static LevelLoopSetup()
        {
            EditorApplication.playModeStateChanged += s =>
            {
                if (s == PlayModeStateChange.ExitingEditMode) RefreshCopy(SceneManager.GetActiveScene(), false);
            };
            EditorSceneManager.sceneSaving += (scene, path) => RefreshCopy(scene, false);

            if (!Application.isBatchMode && AutoBuildSwitch.Enabled) EditorApplication.delayCall += OfferSetupIfNeeded;
            if (!Application.isBatchMode && AutoBuildSwitch.Enabled)
            {
                repairStart = EditorApplication.timeSinceStartup;
                EditorApplication.delayCall += AutoRepairOnce;
            }
        }

        // ------------------------------------------------------------------ menu

        [MenuItem("Find The Exit/Set Up Loop (cut doorways, line up doors)")]
        public static void SetUpLoopMenu()
        {
            var result = SetUpLoop(SceneManager.GetActiveScene());
            EditorUtility.DisplayDialog("Find The Exit", result, "OK");
        }

        [MenuItem("Find The Exit/Refresh Loop Copy")]
        public static void RefreshCopyMenu() => RefreshCopy(SceneManager.GetActiveScene(), true);

        [MenuItem("Find The Exit/Repair Entrance Doorway + Sync Copy + Save")]
        public static void RepairEntranceMenu()
        {
            var scene = SceneManager.GetActiveScene();
            string result = RepairEntranceAndSave(scene);
            EditorUtility.DisplayDialog("Find The Exit", result, "OK");
        }

        // One automatic run after this update (the entrance doorway had been walled up, which also walls up the
        // copy's doorway right behind the EXIT door, so looping was blocked).
        const string RepairKey = "FindTheExit.EntranceRepair.v1";
        static double repairStart;

        static void AutoRepairOnce()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating ||
                MaintenanceRoomBuilder.AutoBuildPending || AbandonedOfficeBuilder.AutoBuildPending)
            {
                // Let the room builders run first (they rebuild the copy too); give up waiting after 3 minutes.
                if (EditorApplication.timeSinceStartup - repairStart < 180.0) { EditorApplication.delayCall += AutoRepairOnce; return; }
            }
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorPrefs.GetBool(RepairKey + ":" + Application.dataPath, false)) return;
            var scene = SceneManager.GetActiveScene();
            var loop = Find<LevelLoop>(scene);
            if (loop == null || loop.level == null || loop.exitDoor == null || loop.entrance == null) return;
            EditorPrefs.SetBool(RepairKey + ":" + Application.dataPath, true);
            string result = RepairEntranceAndSave(scene);
            Debug.Log("[Find The Exit] " + result);
        }

        /// <summary>
        /// Makes sure the entrance doorway is open (so the copy's doorway behind the EXIT door is too), that the
        /// closed entrance door is in it, and that the first-loop wall exists; then rebuilds the copy from the
        /// level as it is now and saves the scene.
        /// </summary>
        public static string RepairEntranceAndSave(Scene scene)
        {
            var log = new StringBuilder();
            var loop = Find<LevelLoop>(scene);
            if (loop == null || loop.level == null || loop.exitDoor == null || loop.entrance == null)
                return "The loop isn't set up (Find The Exit > Set Up Loop).";
            var exitPanel = PanelOf(loop.exitDoor.transform);
            if (exitPanel == null) return "The EXIT door has no door panel.";

            Undo.SetCurrentGroupName("Repair entrance doorway");
            int undoGroup = Undo.GetCurrentGroup();

            // Rebuilt below from the walls around the opened doorway.
            if (loop.firstLoopWall != null)
            {
                Undo.RecordObject(loop, "Repair entrance doorway");
                Undo.DestroyObjectImmediate(loop.firstLoopWall);
                loop.firstLoopWall = null;
            }

            var pb = WorldBounds(exitPanel.gameObject);
            float doorCenterX = pb.center.x;
            var entrance = loop.entrance;
            var opening = new Bounds(new Vector3(doorCenterX, DoorwayHeight * 0.5f, entrance.position.z),
                                     new Vector3(DoorwayHalfWidth * 2f, DoorwayHeight, 0.8f));
            var cut = CutDoorways(scene, opening, loop.level, log, "in the entrance doorway");
            if (cut.Count == 0) log.AppendLine("• The entrance doorway was already open.");

            if (entrance.GetComponentInChildren<Renderer>(true) == null)
            {
                Undo.RecordObject(entrance, "Repair entrance doorway");
                entrance.rotation = loop.exitDoor.transform.rotation;
                entrance.position = new Vector3(doorCenterX - pb.size.x * 0.5f, 0f, entrance.position.z);
                MakeEntrancePanel(entrance, exitPanel);
                log.AppendLine("• Put the closed entrance door back in the doorway (you see it from loop 2 on).");
            }
            if (!entrance.gameObject.activeSelf) { Undo.RecordObject(entrance.gameObject, "Repair"); entrance.gameObject.SetActive(true); }

            loop.wallOffEntranceOnFirstLoop = true;
            EnsureFirstLoopWall(loop);
            log.AppendLine(loop.firstLoopWall != null
                ? "• Made the wall that hides the entrance door on the first loop only."
                : "• Couldn't make the first-loop wall (no box walls beside the doorway).");

            RefreshCopy(scene, true);
            log.AppendLine("• Rebuilt the \"next loop\" copy from the level as it is now.");
            Undo.CollapseUndoOperations(undoGroup);
            EditorSceneManager.MarkSceneDirty(scene);
            bool saved = EditorSceneManager.SaveScene(scene);
            log.AppendLine(saved ? "• Saved the scene." : "• Couldn't save the scene: press Ctrl+S.");
            return "Entrance doorway repaired.\n\n" + log;
        }

        static void OfferSetupIfNeeded()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                EditorApplication.delayCall += OfferSetupIfNeeded;
                return;
            }
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            var scene = SceneManager.GetActiveScene();
            var loop = Find<LevelLoop>(scene);
            if (loop == null || (loop.level != null && loop.exitDoor != null && loop.entrance != null)) return;

            if (EditorUtility.DisplayDialog("Find The Exit",
                    "Set up the endless loop for your level now?\n\n" +
                    "• Cuts a door-sized opening in the wall behind the EXIT door\n" +
                    "• Re-opens the doorway you come in by (with a closed door in it)\n" +
                    "• Moves the Player back inside the level if needed\n" +
                    "• Adds an automatic copy of the level past the exit\n\n" +
                    "Everything can be undone with Ctrl+Z. Save the scene afterwards to keep it.",
                    "Set it up", "Not now"))
            {
                var result = SetUpLoop(scene);
                EditorUtility.DisplayDialog("Find The Exit", result, "OK");
            }
        }

        // ------------------------------------------------------------------ set up

        public static string SetUpLoop(Scene scene)
        {
            var log = new StringBuilder();
            Undo.SetCurrentGroupName("Set Up Loop");
            int undoGroup = Undo.GetCurrentGroup();

            RemoveCopies(scene);

            var loop = Find<LevelLoop>(scene);
            if (loop == null)
            {
                loop = new GameObject("LevelLoop").AddComponent<LevelLoop>();
                Undo.RegisterCreatedObjectUndo(loop.gameObject, "Create LevelLoop");
            }
            Undo.RecordObject(loop, "Set Up Loop");

            // --- find the pieces
            var exitDoor = loop.exitDoor != null ? loop.exitDoor : All<ExitDoor>(scene).FirstOrDefault();
            if (exitDoor == null) return "Couldn't find the EXIT door (an object with the ExitDoor script).";
            var level = loop.level != null ? loop.level : LevelRootOf(exitDoor.transform);
            var entrance = loop.entrance != null ? loop.entrance : FindEntrance(level, exitDoor);
            if (entrance == null)
                return "Couldn't find the entrance door. Add an empty object called \"SouthDoor (closed)\" in the " +
                       "doorway you want to come in by, then run Set Up Loop again.";
            var oldDoorScript = entrance.GetComponent<ExitDoor>();
            if (oldDoorScript != null) Undo.DestroyObjectImmediate(oldDoorScript);

            var exitPanel = PanelOf(exitDoor.transform);
            if (exitPanel == null) return "The EXIT door has no door panel (a child with a mesh).";

            // --- 1. the exit door: tidy its panel so the hinge is on the panel's left edge
            Undo.RecordObject(exitDoor.transform, "Set Up Loop");
            Undo.RecordObject(exitPanel, "Set Up Loop");
            Undo.RecordObject(exitDoor, "Set Up Loop");
            exitDoor.transform.rotation = Quaternion.Euler(0f, exitDoor.transform.eulerAngles.y, 0f);
            var pb = WorldBounds(exitPanel.gameObject);
            float doorCenterX = pb.center.x;
            float panelW = pb.size.x, panelH = pb.size.y;
            exitPanel.localRotation = Quaternion.identity;
            exitDoor.width = panelW;

            // --- 2. cut the wall behind the exit door
            var exitOpening = new Bounds(new Vector3(doorCenterX, DoorwayHeight * 0.5f, exitDoor.transform.position.z),
                                         new Vector3(DoorwayHalfWidth * 2f, DoorwayHeight, 0.8f));
            var endWalls = CutDoorways(scene, exitOpening, level, log, "behind the EXIT door");
            if (endWalls.Count == 0)
                return "Couldn't find a wall at the end of the corridor to cut the exit doorway into.";
            float endBack = endWalls.Max(b => b.max.z), endFront = endWalls.Min(b => b.min.z);

            // --- 3. cut the entrance doorway (and line it up with the exit door sideways)
            Undo.RecordObject(entrance, "Set Up Loop");
            var entranceOpening = new Bounds(new Vector3(doorCenterX, DoorwayHeight * 0.5f, entrance.position.z),
                                             new Vector3(DoorwayHalfWidth * 2f, DoorwayHeight, 0.8f));
            var southWalls = CutDoorways(scene, entranceOpening, level, log, "in the entrance doorway");
            var southStrip = WallsAround(scene, entranceOpening, level);
            southWalls.AddRange(southStrip);
            if (southWalls.Count == 0)
                return "Couldn't find the wall with the entrance doorway in it.";
            float southFront = southWalls.Min(b => b.min.z), southBack = southWalls.Max(b => b.max.z);
            // Fill the gap above the doorway if there's nothing there.
            FillAboveDoorway(level, entranceOpening, southFront, southBack, southStrip, log);

            // --- 4. place the doors. The copy's entrance wall sits right behind the exit wall,
            //        and the exit door sits inside the copy's entrance doorway.
            float entranceZ = (southFront + southBack) * 0.5f;
            entrance.position = new Vector3(doorCenterX - panelW * 0.5f, 0f, entranceZ);
            entrance.rotation = exitDoor.transform.rotation;
            float offsetZ = endBack - southFront;
            exitDoor.transform.position = new Vector3(doorCenterX - panelW * 0.5f, 0f, entranceZ + offsetZ);
            exitPanel.localPosition = new Vector3(panelW * 0.5f, panelH * 0.5f + 0.001f, 0f);
            MakeEntrancePanel(entrance, exitPanel);
            log.AppendLine("• Lined up the EXIT door and the entrance door.");

            // --- 5. door frame + EXIT sign on the corridor side of the exit wall
            TidyFrameAndSign(level, doorCenterX, endFront, log);

            // --- 6. player inside the level?
            var player = loop.player != null ? loop.player : Object.FindObjectOfType<FirstPersonController>()?.transform;
            var levelBounds = WorldBounds(level.gameObject);
            if (player != null && !levelBounds.Contains(player.position + Vector3.up))
            {
                Undo.RecordObject(player, "Set Up Loop");
                var start = new Vector3(doorCenterX - 4.6f, 0.05f, entranceZ + 1.15f);
                player.position = start;
                player.rotation = Quaternion.Euler(0f, 38f, 0f);
                log.AppendLine("• Moved the Player back into the office (it was outside the level).");
            }

            loop.player = player;
            loop.level = level;
            loop.exitDoor = exitDoor;
            loop.entrance = entrance;
            EditorUtility.SetDirty(loop);

            RefreshCopy(scene, true);
            log.AppendLine("• Made the automatic \"next loop\" copy past the exit.");
            Undo.CollapseUndoOperations(undoGroup);
            EditorSceneManager.MarkSceneDirty(scene);
            return "Loop set up!\n\n" + log + "\nPress Ctrl+S to save, then Play.";
        }

        static Transform LevelRootOf(Transform t)
        {
            // Climb to the child of the top-level "World"-style container (or the root itself).
            while (t.parent != null && t.parent.parent != null) t = t.parent;
            return t;
        }

        static Transform FindEntrance(Transform level, ExitDoor exitDoor)
        {
            foreach (var t in level.GetComponentsInChildren<Transform>(true))
            {
                string n = t.name.ToLower();
                if ((n.Contains("southdoor") || n.Contains("entrance")) && t != exitDoor.transform) return t;
            }
            return null;
        }

        static Transform PanelOf(Transform hinge)
        {
            foreach (Transform c in hinge)
                if (c.GetComponent<MeshFilter>() != null) return c;
            return null;
        }

        static void MakeEntrancePanel(Transform entrance, Transform exitPanel)
        {
            for (int i = entrance.childCount - 1; i >= 0; i--)
                Undo.DestroyObjectImmediate(entrance.GetChild(i).gameObject);
            var copy = Object.Instantiate(exitPanel.gameObject, entrance);
            copy.name = exitPanel.name;
            copy.transform.localPosition = exitPanel.localPosition;
            copy.transform.localRotation = exitPanel.localRotation;
            copy.transform.localScale = exitPanel.localScale;
            Undo.RegisterCreatedObjectUndo(copy, "Entrance door");
        }

        static void TidyFrameAndSign(Transform level, float centerX, float wallFrontZ, StringBuilder log)
        {
            foreach (var t in level.GetComponentsInChildren<Transform>(true))
            {
                var b = WorldBounds(t.gameObject);
                if (t.name == "DoorFrame_L" || t.name == "DoorFrame_R" || t.name == "DoorFrame_T")
                {
                    if (t.GetComponent<MeshFilter>() == null) continue;
                    Undo.RecordObject(t, "Set Up Loop");
                    float z = wallFrontZ - b.size.z * 0.5f;
                    if (t.name == "DoorFrame_L") t.position = new Vector3(centerX - DoorwayHalfWidth - b.size.x * 0.5f, b.size.y * 0.5f, z);
                    else if (t.name == "DoorFrame_R") t.position = new Vector3(centerX + DoorwayHalfWidth + b.size.x * 0.5f, b.size.y * 0.5f, z);
                    else t.position = new Vector3(centerX, DoorwayHeight + b.size.y * 0.5f, z);
                }
                else if (t.name == "ExitSign" && Mathf.Abs(b.center.z - wallFrontZ) < 1.0f && Mathf.Abs(b.center.x - centerX) < 1f)
                {
                    Undo.RecordObject(t, "Set Up Loop");
                    t.position = new Vector3(centerX, DoorwayHeight + 0.1f + b.size.y * 0.5f, wallFrontZ - b.size.z * 0.5f - 0.004f);
                    log.AppendLine("• Moved the EXIT sign so it sits on the wall above the door.");
                }
            }
        }

        // ------------------------------------------------------------------ doorway cutting

        /// <summary>Finds box walls overlapping the opening and replaces each with pieces around it
        /// (left, right, top). Texture mapping is kept. Returns the world bounds of the walls that were cut.</summary>
        static List<Bounds> CutDoorways(Scene scene, Bounds opening, Transform level, StringBuilder log, string where)
        {
            var cut = new List<Bounds>();
            var probe = opening;
            probe.Expand(new Vector3(-0.04f, -0.1f, 0f));
            foreach (var mf in level.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!IsBoxWall(mf)) continue;
                var wb = WorldBounds(mf.gameObject);
                if (!wb.Intersects(probe)) continue;
                if (wb.size.y < 1.5f) continue; // not a wall (floor, sill, frame...)

                cut.Add(wb);
                var pieces = CutBox(mf, opening);
                foreach (var p in pieces) Undo.RegisterCreatedObjectUndo(p, "Cut doorway");
                log.AppendLine("• Cut a doorway into \"" + mf.name + "\" " + where + ".");
                Undo.DestroyObjectImmediate(mf.gameObject);
            }
            return cut;
        }

        /// <summary>Walls just beside the opening (e.g. an existing gap's edges), used to find the wall's depth.</summary>
        static List<Bounds> WallsAround(Scene scene, Bounds opening, Transform level)
        {
            var list = new List<Bounds>();
            var probe = opening;
            probe.Expand(new Vector3(0.3f, -0.2f, 0f));
            foreach (var mf in level.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!IsBoxWall(mf)) continue;
                var wb = WorldBounds(mf.gameObject);
                if (wb.size.y >= 1.5f && wb.Intersects(probe)) list.Add(wb);
            }
            return list;
        }

        static void FillAboveDoorway(Transform level, Bounds opening, float z0, float z1, List<Bounds> walls, StringBuilder log)
        {
            float x0 = opening.min.x, x1 = opening.max.x, y0 = opening.max.y;
            float top = walls.Count > 0 ? walls.Max(b => b.max.y) : 3f;
            // Is something already covering the space above the doorway?
            var probe = new Bounds(new Vector3((x0 + x1) * 0.5f, (y0 + top) * 0.5f, (z0 + z1) * 0.5f),
                                   new Vector3(x1 - x0 - 0.1f, Mathf.Max(0.01f, top - y0 - 0.1f), 0.05f));
            foreach (var mf in level.GetComponentsInChildren<MeshFilter>(true))
                if (IsBoxWall(mf) && WorldBounds(mf.gameObject).Intersects(probe)) return;
            if (top - y0 < 0.02f) return;

            // Borrow the material and texture mapping of a neighbouring wall piece.
            MeshFilter neighbour = null;
            var near = probe; near.Expand(new Vector3(0.4f, 0f, 0.1f));
            foreach (var mf in level.GetComponentsInChildren<MeshFilter>(true))
                if (IsBoxWall(mf) && WorldBounds(mf.gameObject).Intersects(near)) { neighbour = mf; break; }
            if (neighbour == null) return;

            var go = BoxFromNeighbour(neighbour, "Wall above entrance",
                new Vector3(x0, y0, z0), new Vector3(x1, top, z1));
            Undo.RegisterCreatedObjectUndo(go, "Fill above doorway");
            log.AppendLine("• Filled the wall above the entrance doorway.");
        }

        internal static bool IsBoxWall(MeshFilter mf)
        {
            var m = mf.sharedMesh;
            return m != null && m.vertexCount == 24 && mf.GetComponent<BoxCollider>() != null && mf.GetComponent<MeshRenderer>() != null
                   && mf.GetComponentInParent<ExitDoor>() == null && mf.transform.childCount == 0;
        }

        /// <summary>Splits a box wall around a world-space opening into up to four pieces in the wall's own space.</summary>
        internal static List<GameObject> CutBox(MeshFilter mf, Bounds openingWorld)
        {
            var t = mf.transform;
            var mesh = mf.sharedMesh;
            var box = mesh.bounds;

            // Opening in the wall's local space.
            var lo = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            var hi = -lo;
            for (int i = 0; i < 8; i++)
            {
                var c = new Vector3((i & 1) == 0 ? openingWorld.min.x : openingWorld.max.x,
                                    (i & 2) == 0 ? openingWorld.min.y : openingWorld.max.y,
                                    (i & 4) == 0 ? openingWorld.min.z : openingWorld.max.z);
                var l = t.InverseTransformPoint(c);
                lo = Vector3.Min(lo, l);
                hi = Vector3.Max(hi, l);
            }

            // Which local horizontal axis runs along the wall? (The other one is its thickness.)
            Vector3 worldSize = Vector3.Scale(box.size, Abs(t.lossyScale));
            int along = worldSize.x >= worldSize.z ? 0 : 2;
            int thick = along == 0 ? 2 : 0;

            var pieces = new List<(Vector3 min, Vector3 max, string tag)>();
            Vector3 bmin = box.min, bmax = box.max;
            float oMinA = Mathf.Max(lo[along], bmin[along]), oMaxA = Mathf.Min(hi[along], bmax[along]);
            float oMinY = Mathf.Max(lo.y, bmin.y), oMaxY = Mathf.Min(hi.y, bmax.y);

            void Add(float a0, float a1, float y0, float y1, string tag)
            {
                if (a1 - a0 < 0.005f || y1 - y0 < 0.005f) return;
                var mn = bmin; var mx = bmax;
                mn[along] = a0; mx[along] = a1; mn.y = y0; mx.y = y1;
                pieces.Add((mn, mx, tag));
            }
            Add(bmin[along], oMinA, bmin.y, bmax.y, "left");
            Add(oMaxA, bmax[along], bmin.y, bmax.y, "right");
            Add(oMinA, oMaxA, oMaxY, bmax.y, "top");
            Add(oMinA, oMaxA, bmin.y, oMinY, "bottom");

            var result = new List<GameObject>();
            foreach (var p in pieces)
            {
                var go = new GameObject(mf.name + " (" + p.tag + ")");
                go.transform.SetParent(t.parent, false);
                go.transform.localPosition = t.localPosition;
                go.transform.localRotation = t.localRotation;
                go.transform.localScale = t.localScale;
                go.layer = mf.gameObject.layer;
                GameObjectUtility.SetStaticEditorFlags(go, GameObjectUtility.GetStaticEditorFlags(mf.gameObject));
                go.AddComponent<MeshFilter>().sharedMesh = SubBoxMesh(mesh, p.min, p.max);
                var mr = go.AddComponent<MeshRenderer>();
                CopyRenderer(mf.GetComponent<MeshRenderer>(), mr);
                var bc = go.AddComponent<BoxCollider>();
                bc.center = (p.min + p.max) * 0.5f;
                bc.size = p.max - p.min;
                go.transform.SetSiblingIndex(t.GetSiblingIndex());
                result.Add(go);
            }
            return result;
        }

        /// <summary>A new axis-aligned wall piece (world min/max) that continues a neighbouring wall's texture.</summary>
        internal static GameObject BoxFromNeighbour(MeshFilter neighbour, string name, Vector3 worldMin, Vector3 worldMax)
        {
            var go = WallMesh.BoxFromNeighbour(neighbour, name, worldMin, worldMax);
            GameObjectUtility.SetStaticEditorFlags(go, GameObjectUtility.GetStaticEditorFlags(neighbour.gameObject));
            return go;
        }

        static void CopyRenderer(MeshRenderer from, MeshRenderer to)
        {
            to.sharedMaterials = from.sharedMaterials;
            to.shadowCastingMode = from.shadowCastingMode;
            to.receiveShadows = from.receiveShadows;
        }

        static Vector3 Abs(Vector3 v) => new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));

        /// <summary>Builds a box mesh for [min,max] (in the source mesh's space) whose UVs continue the source box's
        /// texture mapping face by face, so the cut pieces look exactly like the original wall.</summary>
        static Mesh SubBoxMesh(Mesh source, Vector3 min, Vector3 max) => WallMesh.SubBox(source, min, max);

        // ------------------------------------------------------------------ the automatic copy

        /// <summary>Rebuilds the "next loop" copy of the level if the level changed since it was made.</summary>
        public static void RefreshCopy(Scene scene, bool force)
        {
            if (!scene.IsValid() || !scene.isLoaded) return;
            var loop = Find<LevelLoop>(scene);
            if (loop == null || loop.level == null || loop.exitDoor == null || loop.entrance == null) return;
            EnsureFirstLoopWall(loop);

            string sig = Signature(loop);
            var existing = All<LevelLoopCopy>(scene).ToList();
            if (!force && existing.Count == 1 && existing[0].sourceSignature == sig) return;

            RemoveCopies(scene);

            var level = loop.level;
            Vector3 offset = loop.exitDoor.transform.position - loop.entrance.position;
            var copyGo = Object.Instantiate(level.gameObject, level.parent);
            copyGo.name = CopyName;
            copyGo.transform.SetPositionAndRotation(level.position + offset, level.rotation);
            copyGo.transform.SetSiblingIndex(level.GetSiblingIndex() + 1);

            // The copy's entrance doorway is where the real exit door sits, so drop the copy's entrance door.
            string entrancePath = PathFrom(level, loop.entrance);
            var copyEntrance = entrancePath != null ? copyGo.transform.Find(entrancePath) : null;
            if (copyEntrance != null) Object.DestroyImmediate(copyEntrance.gameObject);
            // ...and the wall that fills it on the first loop.
            string wallPath = loop.firstLoopWall != null ? PathFrom(level, loop.firstLoopWall.transform) : null;
            var copyWall = wallPath != null ? copyGo.transform.Find(wallPath) : null;
            if (copyWall != null) Object.DestroyImmediate(copyWall.gameObject);

            // Nothing in the copy is interactive.
            foreach (var d in copyGo.GetComponentsInChildren<ExitDoor>(true)) d.enabled = false;
            foreach (var c in copyGo.GetComponentsInChildren<LevelLoop>(true)) Object.DestroyImmediate(c);
            foreach (var c in copyGo.GetComponentsInChildren<FirstPersonController>(true)) Object.DestroyImmediate(c.gameObject);
            foreach (var c in copyGo.GetComponentsInChildren<Camera>(true)) Object.DestroyImmediate(c.gameObject);
            foreach (var c in copyGo.GetComponentsInChildren<AudioListener>(true)) Object.DestroyImmediate(c);

            // Lights near the exit shine a little through the walls into the next office (point lights have
            // no shadows). Recreate that spill around your real entrance too, and past the copy's exit, so
            // the lighting on both sides of the loop jump is identical.
            var spill = new GameObject("Spill lights (auto)").transform;
            spill.SetParent(copyGo.transform, false);
            Vector3 dir = offset.normalized;
            float exitAlong = Vector3.Dot(loop.exitDoor.transform.position, dir);
            foreach (var l in level.GetComponentsInChildren<Light>(true))
            {
                if (l.type == LightType.Directional || !l.enabled || !l.gameObject.activeInHierarchy) continue;
                if (Vector3.Dot(l.transform.position, dir) + l.range < exitAlong - 0.5f) continue;
                foreach (int k in new[] { -1, 2 })
                {
                    var g = new GameObject(l.name + (k < 0 ? " (behind entrance)" : " (past copy exit)"));
                    g.transform.SetParent(spill, false);
                    g.transform.SetPositionAndRotation(l.transform.position + offset * k, l.transform.rotation);
                    EditorUtility.CopySerialized(l, g.AddComponent<Light>());
                }
            }

            var marker = copyGo.AddComponent<LevelLoopCopy>();
            marker.sourceSignature = sig;
            foreach (var tr in copyGo.GetComponentsInChildren<Transform>(true))
                tr.gameObject.hideFlags |= HideFlags.NotEditable;

            EditorSceneManager.MarkSceneDirty(scene);
        }

        /// <summary>
        /// Makes the wall piece that hides the entrance door on the first loop (if it's missing). It's built here in
        /// the editor because in Play mode the walls are already static-batched and can't be copied any more.
        /// Kept switched off in the editor so you can see and edit the doorway; LevelLoop switches it on.
        /// </summary>
        static void EnsureFirstLoopWall(LevelLoop loop)
        {
            if (!loop.wallOffEntranceOnFirstLoop || loop.firstLoopWall != null) return;
            // Nothing to hide if the entrance has no door panel (the doorway is already solid wall).
            if (loop.entrance.GetComponentInChildren<Renderer>(true) == null) return;
            var wall = LevelLoop.BuildEntranceWall(loop.entrance, loop.level);
            if (wall == null)
            {
                Debug.LogWarning("[Find The Exit] Couldn't build the first-loop wall for the entrance doorway (no box walls found around it).");
                return;
            }
            wall.SetActive(false);
            Undo.RegisterCreatedObjectUndo(wall, "First-loop entrance wall");
            Undo.RecordObject(loop, "First-loop entrance wall");
            loop.firstLoopWall = wall;
            EditorUtility.SetDirty(loop);
            EditorSceneManager.MarkSceneDirty(loop.gameObject.scene);
        }

        static void RemoveCopies(Scene scene)
        {
            foreach (var c in All<LevelLoopCopy>(scene).ToList())
                if (c != null) Object.DestroyImmediate(c.gameObject);
        }

        static string PathFrom(Transform root, Transform t)
        {
            if (!t.IsChildOf(root) || t == root) return null;
            var parts = new List<string>();
            for (var x = t; x != root; x = x.parent) parts.Add(x.name);
            parts.Reverse();
            return string.Join("/", parts);
        }

        static string Signature(LevelLoop loop)
        {
            var sb = new StringBuilder();
            sb.Append(loop.exitDoor.transform.position).Append(loop.entrance.position);
            foreach (var t in loop.level.GetComponentsInChildren<Transform>(true))
            {
                // Full precision, so even tiny nudges to an object make the copy rebuild.
                sb.Append(t.name).Append(t.gameObject.activeSelf).Append(t.localPosition.ToString("F5"))
                  .Append(t.localRotation.ToString("F5")).Append(t.localScale.ToString("F5"));
                var mf = t.GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null) sb.Append(mf.sharedMesh.GetInstanceID());
                var r = t.GetComponent<Renderer>();
                if (r != null) foreach (var m in r.sharedMaterials) sb.Append(m != null ? m.GetInstanceID() : 0);
                var l = t.GetComponent<Light>();
                if (l != null) sb.Append(l.enabled).Append(l.color).Append(l.intensity).Append(l.range);
                foreach (var c in t.GetComponents<Component>()) sb.Append(c != null ? c.GetType().Name : "null");
            }
            return Hash128.Compute(sb.ToString()).ToString();
        }

        // ------------------------------------------------------------------ batch-mode test renders

        /// <summary>Command line: opens Office.unity, runs Set Up Loop, saves it and renders test views.
        /// Unity.exe -batchmode -projectPath ... -executeMethod FindTheExit.EditorTools.LevelLoopSetup.SetUpAndCaptureForCI -captureDir DIR</summary>
        public static void SetUpAndCaptureForCI()
        {
            try
            {
                string outDir = ArgValue("-captureDir") ?? "Captures";
                var scene = EditorSceneManager.OpenScene(OfficeSceneBuilder.ScenePath);
                var loop = Find<LevelLoop>(scene);
                if (loop == null || loop.level == null || loop.exitDoor == null || loop.entrance == null)
                    Debug.Log("[Find The Exit] " + SetUpLoop(scene));
                else
                    RefreshCopy(scene, true);
                EditorSceneManager.SaveScene(scene);
                CaptureViews(outDir);
                EditorApplication.Exit(0);
            }
            catch (System.Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        static string ArgValue(string name)
        {
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++) if (args[i] == name) return args[i + 1];
            return null;
        }

        /// <summary>Renders views of the loop in the active scene, including before/after pairs for the loop jump.</summary>
        public static void CaptureViews(string outDir)
        {
            System.IO.Directory.CreateDirectory(outDir);
            ShaderUtil.allowAsyncCompilation = false;
            var scene = SceneManager.GetActiveScene();
            var loop = Find<LevelLoop>(scene);
            var exit = loop.exitDoor.transform;
            var ent = loop.entrance;
            float cx = exit.position.x + loop.exitDoor.width * 0.5f;
            float eye = 1.42f;
            Vector3 off = exit.position - ent.position;
            float ez = ent.position.z, xz = exit.position.z;
            var player = loop.player;

            var views = new List<(string name, Vector3 pos, Vector3 look, bool doorOpen)>
            {
                ("01_spawn", player.position + Vector3.up * eye, player.position + Vector3.up * eye + player.forward * 5f + Vector3.down * 0.6f, false),
                ("02_exit_wall", new Vector3(cx, eye, xz - 3.6f), new Vector3(cx, 1.3f, xz), false),
                ("03_exit_open", new Vector3(cx, eye, xz - 2.4f), new Vector3(cx, 1.1f, xz + 6f), true),
                ("04_entrance_from_office", new Vector3(cx + 1.6f, eye, ez + 3.4f), new Vector3(cx, 1.1f, ez), false),
                ("05_seam_fwd_before", new Vector3(cx + 0.2f, eye, ez + 1.2f) + off, new Vector3(cx + 0.4f, 1.2f, ez + 12f) + off, false),
                ("06_seam_fwd_after", new Vector3(cx + 0.2f, eye, ez + 1.2f), new Vector3(cx + 0.4f, 1.2f, ez + 12f), false),
                ("07_seam_back_before", new Vector3(cx + 0.6f, eye, ez + 2.5f) + off, new Vector3(cx, 1.1f, ez - 5f) + off, false),
                ("08_seam_back_after", new Vector3(cx + 0.6f, eye, ez + 2.5f), new Vector3(cx, 1.1f, ez - 5f), false),
            };
            var closed = exit.localRotation;
            foreach (var v in views)
            {
                exit.localRotation = v.doorOpen ? closed * Quaternion.Euler(0, -95f, 0) : closed;
                var go = new GameObject("CaptureCam");
                go.transform.position = v.pos;
                go.transform.LookAt(v.look);
                var cam = go.AddComponent<Camera>();
                OfficeSceneBuilder.ConfigureCamera(cam);
                var rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32);
                cam.targetTexture = rt;
                cam.Render();
                cam.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                tex.Apply();
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(outDir, v.name + ".png"), tex.EncodeToPNG());
                RenderTexture.active = null;
                cam.targetTexture = null;
                Object.DestroyImmediate(go);
                Object.DestroyImmediate(tex);
                rt.Release();
            }
            exit.localRotation = closed;
            Debug.Log("[Find The Exit] Captures written to " + outDir);
        }

        // ------------------------------------------------------------------ helpers

        static T Find<T>(Scene scene) where T : Component => All<T>(scene).FirstOrDefault();

        static IEnumerable<T> All<T>(Scene scene) where T : Component
        {
            if (!scene.IsValid() || !scene.isLoaded) yield break;
            foreach (var root in scene.GetRootGameObjects())
            foreach (var c in root.GetComponentsInChildren<T>(true))
            {
                if (typeof(T) != typeof(LevelLoopCopy) && c.GetComponentInParent<LevelLoopCopy>(true) != null) continue;
                yield return c;
            }
        }

        internal static Bounds WorldBounds(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>(true);
            if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.zero);
            var b = rs[0].bounds;
            for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
            return b;
        }
    }
}
