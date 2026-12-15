using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FindTheExit.EditorTools
{
    /// <summary>
    /// Sets up the office in the open scene: drawers you can slide open (and Cabinet_Key), the main trash bin and the
    /// Supervisor's trash task, and swaps the old cardboard boxes for the new box prefabs. Then it rebuilds the
    /// "next loop" copy from the real level exactly as it is now and saves the scene.
    /// Runs once by itself after compiling; run it again any time from the Find The Exit menu (it's safe to repeat).
    /// </summary>
    [InitializeOnLoad]
    public static class OfficeUpdates
    {
        const string DoneKey = "FindTheExit.OfficeUpdates.v5";
        const string ReportPath = "Logs/OfficeUpdatesReport.txt";

        static readonly string[] NewBoxes = { "Assets/box.prefab", "Assets/box (1).prefab", "Assets/box (2).prefab" };
        static readonly HashSet<string> OldBoxNames = new HashSet<string> { "box", "cardboardBoxOpen", "Box_Large", "Box_Medium", "Box_Small", "box-small" };
        static readonly Dictionary<string, string> TrashNames = new Dictionary<string, string>
        {
            { "cup_empty", "Empty cup" }, { "coffee_cup", "Old coffee cup" },
            { "paper_stray", "Scrap paper" }, { "paper_stray_alt_2", "Scrap paper" },
        };
        static readonly Regex DrawerName = new Regex(@"^(Counter )?Drawer\b");
        static readonly Regex DoorName = new Regex(@"^(Locker_\d+_Door|FuseBox_Door|Cupboard.*Door|Shelf.*Door)$");
        const int TrashCount = 6;
        const string TrashContainer = "Trash (for the Supervisor's trash task)";

        static OfficeUpdates()
        {
            if (Application.isBatchMode) return;
            if (!AutoBuildSwitch.Enabled) return;
            EditorApplication.delayCall += AutoRunOnce;
        }

        static void AutoRunOnce()
        {
            if (EditorPrefs.GetBool(DoneKey)) return;
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) return;  // next reload
            if (Object.FindObjectOfType<LevelLoop>() == null) return;  // the office isn't open
            if (Run()) EditorPrefs.SetBool(DoneKey, true);
        }

        [MenuItem("Find The Exit/Apply Office Updates (drawers, trash task, boxes) + Save")]
        static void RunMenu() => Run();

        static bool Run()
        {
            var scene = SceneManager.GetActiveScene();
            var report = new StringBuilder("Office updates on " + scene.name + "\n");
            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName("Office updates");
            int group = Undo.GetCurrentGroup();
            try
            {
                var all = scene.GetRootGameObjects()
                    .SelectMany(g => g.GetComponentsInChildren<Transform>(true))
                    .Where(t => t.GetComponentInParent<LevelLoopCopy>(true) == null)
                    .ToList();

                FixNamePlateMaterial(report);
                SetUpDrawers(all, report);
                FixDrawerDirections(all, report);
                SetUpTrash(scene, all, report);
                ReportCodes(all, report);
                ReplacePaper(all, report);
                ReplaceBoxes(all, report);

                // Rebuild the loop copy from the real level exactly as it is now, then save.
                LevelLoopSetup.RefreshCopy(scene, true);
                EditorSceneManager.MarkSceneDirty(scene);
                bool saved = EditorSceneManager.SaveScene(scene);
                report.AppendLine("Loop copy rebuilt from the real level; scene saved: " + saved);
                Undo.CollapseUndoOperations(group);
                return true;
            }
            catch (System.Exception e)
            {
                report.AppendLine("FAILED: " + e);
                Debug.LogException(e);
                return false;
            }
            finally
            {
                System.IO.File.WriteAllText(ReportPath, report.ToString());
                Debug.Log("[Find The Exit] " + report);
            }
        }

        // ------------------------------------------------------------------ name plates

        static void FixNamePlateMaterial(StringBuilder report)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>("Assets/FindTheExit/Generated/Materials/NamePlateText.mat");
            var shader = Shader.Find("FindTheExit/World Text");
            if (mat == null || shader == null) { report.AppendLine("Name plate material/shader not found"); return; }
            mat.shader = shader;
            EditorUtility.SetDirty(mat);
            AssetDatabase.SaveAssets();
            report.AppendLine("Name plate text now hides behind walls");
        }

        // ------------------------------------------------------------------ drawers

        static void SetUpDrawers(List<Transform> all, StringBuilder report)
        {
            int added = 0;
            foreach (var t in all)
            {
                if (!DrawerName.IsMatch(t.name) || t.GetComponentInChildren<Renderer>(true) == null) continue;
                if (MakeOpenable(t, false)) added++;
            }
            report.AppendLine("Drawers made openable: " + added);

            // Locker and cupboard doors swing open on their hinges.
            int doors = 0;
            foreach (var t in all)
            {
                if (!DoorName.IsMatch(t.name) || t.GetComponent<Renderer>() == null) continue;
                if (MakeOpenable(t, false)) { t.GetComponent<Openable>().swing = true; doors++; }
            }
            report.AppendLine("Locker/cupboard doors made openable: " + doors);

            foreach (var t in all.Where(t => t.name.ToLower().Contains("cabinet_key")))
            {
                bool hasDrawers = t.GetComponentsInChildren<Transform>(true).Any(c => c != t && DrawerName.IsMatch(c.name));
                if (!hasDrawers) MakeOpenable(t, true);
                report.AppendLine("Cabinet_Key: '" + Path(t) + "' " + (hasDrawers ? "(its drawers open)" : "(slides as a whole)"));
                var b = WorldBounds(t);
                b.Expand(0.05f);
                foreach (var p in Object.FindObjectsOfType<Pickup>(true))
                    if (p.GetComponentInParent<LevelLoopCopy>(true) == null && b.Contains(WorldBounds(p.transform).center))
                        report.AppendLine("   inside it: " + Path(p.transform) + " (" + p.itemId + ")");
            }

            // Pickups have to be able to move.
            foreach (var p in Object.FindObjectsOfType<Pickup>(true))
                if (p.GetComponentInParent<LevelLoopCopy>(true) == null) NotStatic(p.transform);
        }

        /// <summary>For rooms built later: their drawers and cupboard doors open too.</summary>
        internal static void SetUpOpenables(Transform root)
        {
            var all = root.GetComponentsInChildren<Transform>(true).ToList();
            var report = new StringBuilder();
            SetUpDrawers(all, report);
            FixDrawerDirections(all, report);
        }

        static bool MakeOpenable(Transform t, bool whole)
        {
            if (t.GetComponent<Openable>() != null) return false;
            var o = Undo.AddComponent<Openable>(t.gameObject);
            o.wholeObject = whole;
            if (t.GetComponentInChildren<Collider>(true) == null) AddFittedBox(t);
            NotStatic(t);
            return true;
        }

        // ------------------------------------------------------------------ which way drawers slide

        /// <summary>
        /// Drawers in toppled-over furniture stay shut. Desk and counter drawers slide out of their front: the
        /// side of the drawer model with the handle (most of the model's detail), or failing that the side the
        /// chair is on. File cabinets already open the right way, so they're only checked against the same rule.
        /// </summary>
        static void FixDrawerDirections(List<Transform> all, StringBuilder report)
        {
            int toppled = 0, fixedByHandle = 0, fixedByChair = 0, cabinetsAgree = 0, cabinetsChecked = 0;
            var chairs = all.Where(t => t != null && t.name.ToLowerInvariant().Contains("chair") && t.GetComponentInChildren<Renderer>() != null).ToList();
            foreach (var t in all)
            {
                var o = t != null ? t.GetComponent<Openable>() : null;
                if (o == null || o.swing || o.wholeObject) continue;

                if (Vector3.Dot(t.up, Vector3.up) < 0.9f)
                {
                    Undo.DestroyObjectImmediate(o);
                    toppled++;
                    continue;
                }

                var mf = t.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;
                Vector3 dir = HandleSide(mf, out float confidence);
                bool cabinet = t.parent != null && t.parent.name.ToLowerInvariant().Contains("cabinet") ||
                               t.parent != null && t.parent.parent != null && t.parent.parent.name.ToLowerInvariant().Contains("cabinet");
                if (cabinet)
                {
                    cabinetsChecked++;
                    if (confidence > 0.02f && Vector3.Dot(dir, Flat(t.forward)) > 0.7f) cabinetsAgree++;
                    continue;
                }

                if (confidence < 0.02f)
                {
                    // No clear handle: open towards the nearest chair.
                    var c = chairs.OrderBy(ch => (ch.position - t.position).sqrMagnitude).FirstOrDefault();
                    if (c == null || Vector3.Distance(c.position, t.position) > 2.5f) continue;
                    Vector3 toChair = Flat(c.position - t.position);
                    dir = new[] { Flat(t.forward), -Flat(t.forward), Flat(t.right), -Flat(t.right) }
                          .OrderByDescending(d => Vector3.Dot(d, toChair)).First();
                    fixedByChair++;
                }
                else fixedByHandle++;

                var b = mf.sharedMesh.bounds;
                Vector3 worldSize = Vector3.Scale(b.size, Abs(t.lossyScale));
                Vector3 localDir = t.InverseTransformDirection(dir);
                float depth = Mathf.Abs(localDir.x) * worldSize.x + Mathf.Abs(localDir.z) * worldSize.z;
                Undo.RecordObject(o, "Drawer direction");
                o.openOffset = dir * Mathf.Clamp(depth * 0.65f, 0.2f, 0.45f);
            }
            report.AppendLine("Drawers in toppled furniture switched off: " + toppled);
            report.AppendLine("Desk/counter drawer directions set: " + fixedByHandle + " by handle, " + fixedByChair + " towards the chair");
            report.AppendLine("Check against file cabinets (already right): handle rule agrees on " + cabinetsAgree + " of " + cabinetsChecked);
        }

        /// <summary>The horizontal side of a drawer model where most of its detail (the handle) is, in world space.</summary>
        static Vector3 HandleSide(MeshFilter mf, out float confidence)
        {
            confidence = 0f;
            var mesh = mf.sharedMesh;
            Vector3[] verts;
            try { verts = mesh.vertices; } catch { return Vector3.zero; }
            if (verts == null || verts.Length == 0) return Vector3.zero;
            Vector3 mean = Vector3.zero;
            foreach (var v in verts) mean += v;
            mean /= verts.Length;
            Vector3 off = mean - mesh.bounds.center, ext = mesh.bounds.extents;

            // Look along the model's own axes that lie flat in the world, pick the most lopsided.
            Vector3 best = Vector3.zero;
            for (int i = 0; i < 3; i++)
            {
                Vector3 axis = i == 0 ? Vector3.right : i == 1 ? Vector3.up : Vector3.forward;
                Vector3 world = mf.transform.TransformDirection(axis);
                if (Mathf.Abs(Vector3.Dot(world.normalized, Vector3.up)) > 0.5f || ext[i] < 0.0001f) continue;
                float lop = off[i] / ext[i];
                if (Mathf.Abs(lop) > confidence) { confidence = Mathf.Abs(lop); best = Flat(world) * Mathf.Sign(lop); }
            }
            return best;
        }

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v.normalized; }
        static Vector3 Abs(Vector3 v) => new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));

        // ------------------------------------------------------------------ trash

        static void SetUpTrash(Scene scene, List<Transform> all, StringBuilder report)
        {
            var bin = all.FirstOrDefault(t => t.name == "MainTrashBin");
            if (bin == null) { report.AppendLine("No MainTrashBin found: trash task skipped"); return; }
            if (bin.GetComponent<TrashBin>() == null) Undo.AddComponent<TrashBin>(bin.gameObject);
            if (bin.GetComponentInChildren<Collider>(true) == null) AddFittedBox(bin);
            report.AppendLine("Trash bin: " + Path(bin));

            var task = Object.FindObjectsOfType<TrashTask>(true).FirstOrDefault(x => x.gameObject.scene == scene);
            if (task == null)
            {
                var go = new GameObject("Supervisor - trash task");
                Undo.RegisterCreatedObjectUndo(go, "Trash task");
                task = go.AddComponent<TrashTask>();
            }

            // Already done with the pixel trash?
            var office = bin.parent;
            while (office != null && office.name != "Office" && office.parent != null && office.parent.GetComponent<LevelLoop>() == null && !office.parent.name.StartsWith("Level"))
                office = office.parent;
            if (office == null) office = bin.root;
            // Trash already placed (and maybe moved by hand)? Keep it. Delete the container's children to re-place it.
            var container = office.Find(TrashContainer);
            if (container != null && container.childCount > 0) { report.AppendLine("Pixel trash kept where it is in " + Path(container)); return; }

            // Before: office cups and papers doubled as trash. Make them plain decoration again.
            if (task.trash != null)
                foreach (var old in task.trash)
                {
                    if (old == null || PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(old.gameObject).StartsWith("Assets/trash assets")) continue;
                    foreach (var col in old.GetComponentsInChildren<BoxCollider>(true))
                        if (col.isTrigger) Undo.DestroyObjectImmediate(col);
                    report.AppendLine("   no longer trash: " + Path(old.transform));
                    Undo.DestroyObjectImmediate(old);
                }

            if (container == null)
            {
                container = new GameObject(TrashContainer).transform;
                Undo.RegisterCreatedObjectUndo(container.gameObject, "Trash");
                container.SetParent(office, false);
            }
            var pickups = PixelTrash.Scatter(bin, office, container, TrashCount, report);
            Undo.RecordObject(task, "Trash");
            task.trash = pickups.ToArray();
            EditorUtility.SetDirty(task);
            report.AppendLine("Trash task set up with " + pickups.Count + " pieces of pixel trash in " + Path(office));
        }

        // ------------------------------------------------------------------ boxes

        static void ReplaceBoxes(List<Transform> all, StringBuilder report)
        {
            var prefabs = NewBoxes.Select(AssetDatabase.LoadAssetAtPath<GameObject>).Where(p => p != null).ToArray();
            if (prefabs.Length == 0) { report.AppendLine("New box prefabs not found"); return; }

            var old = all.Where(t => t != null && OldBoxNames.Contains(t.name) && !IsNewBox(t) && t.GetComponentInParent<Pickup>() == null)
                         .ToList();
            old = old.Where(t => !old.Any(o => o != t && t.IsChildOf(o)))        // top-most only
                     .OrderBy(t => WorldBounds(t).min.y)
                     .ToList();

            var rng = new System.Random(1406);
            var counts = new Dictionary<string, int>();
            foreach (var t in old)
            {
                Bounds ob = WorldBounds(t);
                bool hadCollider = t.GetComponentInChildren<Collider>(true) != null;
                var flags = GameObjectUtility.GetStaticEditorFlags(t.gameObject);

                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefabs[rng.Next(prefabs.Length)], t.parent);
                Undo.RegisterCreatedObjectUndo(go, "Replace box");
                var nt = go.transform;
                nt.SetSiblingIndex(t.GetSiblingIndex());
                nt.rotation = Quaternion.Euler(0f, Yaw(t), 0f);

                // Same height as the old box (so stacks still stack), standing where it stood.
                Bounds lb = LocalBounds(nt);
                float h = lb.size.y * nt.lossyScale.y;
                if (h > 0.001f) nt.localScale *= ob.size.y / h;
                lb = LocalBounds(nt);
                Vector3 bottom = nt.TransformPoint(new Vector3(lb.center.x, lb.min.y, lb.center.z));
                nt.position += new Vector3(ob.center.x, ob.min.y, ob.center.z) - bottom;

                if (hadCollider && go.GetComponentInChildren<Collider>(true) == null)
                {
                    var col = go.AddComponent<BoxCollider>();
                    col.center = lb.center;
                    col.size = lb.size;
                }
                GameObjectUtility.SetStaticEditorFlags(go, flags);

                counts[t.name] = counts.TryGetValue(t.name, out int n) ? n + 1 : 1;
                Undo.DestroyObjectImmediate(t.gameObject);
            }
            report.AppendLine("Boxes replaced: " + old.Count + "  (" + string.Join(", ", counts.Select(kv => kv.Key + " x" + kv.Value)) + ")");
        }

        // ------------------------------------------------------------------ paper

        static void ReplacePaper(List<Transform> all, StringBuilder report)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/paper.prefab");
            if (prefab == null) { report.AppendLine("Assets/paper.prefab not found"); return; }

            var old = all.Where(t => t != null && t.name == "Paper_Stack_Model").ToList();
            foreach (var t in old)
            {
                Bounds ob = WorldBounds(t);
                bool hadCollider = t.GetComponentInChildren<Collider>(true) != null;
                var flags = GameObjectUtility.GetStaticEditorFlags(t.gameObject);

                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, t.parent);
                Undo.RegisterCreatedObjectUndo(go, "Replace paper");
                var nt = go.transform;
                nt.SetSiblingIndex(t.GetSiblingIndex());
                nt.rotation = Quaternion.Euler(0f, Yaw(t), 0f) * prefab.transform.rotation;
                // Same size as the prefab you made, wherever it ends up in the hierarchy.
                Vector3 ps = prefab.transform.localScale, pl = nt.parent != null ? nt.parent.lossyScale : Vector3.one;
                nt.localScale = new Vector3(ps.x / pl.x, ps.y / pl.y, ps.z / pl.z);
                // Lying where the old stack lay.
                Bounds nb = WorldBounds(nt);
                nt.position += new Vector3(ob.center.x - nb.center.x, ob.min.y - nb.min.y, ob.center.z - nb.center.z);

                if (hadCollider && go.GetComponentInChildren<Collider>(true) == null) AddFittedBox(nt);
                GameObjectUtility.SetStaticEditorFlags(go, flags);
                Undo.DestroyObjectImmediate(t.gameObject);
            }
            report.AppendLine("Paper stacks replaced with paper.prefab: " + old.Count);
        }

        // ------------------------------------------------------------------ keypads / sticky notes (for checking)

        static void ReportCodes(List<Transform> all, StringBuilder report)
        {
            foreach (var k in all.Where(t => t != null).Select(t => t.GetComponent<Keypad>()).Where(k => k != null))
                report.AppendLine("Keypad: " + Path(k.transform) + "  door: " + (k.door != null ? k.door.name : "NONE") + "  random code: " + k.randomCode);
            int notes = all.Count(t => t != null && t.name.ToLowerInvariant().Replace('_', ' ').StartsWith("sticky note") && !t.name.ToLowerInvariant().Contains("model"));
            report.AppendLine("Sticky notes (each gets a code when the game starts): " + notes);
        }

        static bool IsNewBox(Transform t)
        {
            string path = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(t.gameObject);
            return NewBoxes.Contains(path);
        }

        /// <summary>Which way the old box faced, as a turn about the vertical (works for models imported lying down).</summary>
        static float Yaw(Transform t)
        {
            foreach (var axis in new[] { t.forward, t.up, t.right })
            {
                var flat = Vector3.ProjectOnPlane(axis, Vector3.up);
                if (flat.magnitude > 0.7f) return Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg;
            }
            return 0f;
        }

        // ------------------------------------------------------------------ helpers

        /// <summary>A box collider that wraps everything under t.</summary>
        static void AddFittedBox(Transform t)
        {
            var col = Undo.AddComponent<BoxCollider>(t.gameObject);
            if (t.GetComponent<MeshFilter>() != null) return;   // Unity already fitted it to the mesh
            var lb = LocalBounds(t);
            col.center = lb.center;
            col.size = lb.size;
        }

        static void NotStatic(Transform root)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                var f = GameObjectUtility.GetStaticEditorFlags(t.gameObject);
                if ((f & StaticEditorFlags.BatchingStatic) == 0) continue;
                Undo.RecordObject(t.gameObject, "Not static");
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, f & ~StaticEditorFlags.BatchingStatic);
            }
        }

        static Bounds WorldBounds(Transform root)
        {
            var rs = root.GetComponentsInChildren<Renderer>(true);
            if (rs.Length == 0) return new Bounds(root.position, Vector3.zero);
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        /// <summary>Bounds of all meshes under root, in root's own space.</summary>
        static Bounds LocalBounds(Transform root)
        {
            bool any = false;
            var b = new Bounds();
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                var mb = mf.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var corner = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    var p = root.InverseTransformPoint(mf.transform.TransformPoint(corner));
                    if (!any) { b = new Bounds(p, Vector3.zero); any = true; }
                    else b.Encapsulate(p);
                }
            }
            return b;
        }

        static string Path(Transform t) => t.parent == null ? t.name : Path(t.parent) + "/" + t.name;
    }
}
