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
        const string DoneKey = "FindTheExit.OfficeUpdates.v1";
        const string ReportPath = "Temp/OfficeUpdatesReport.txt";

        static readonly string[] NewBoxes = { "Assets/box.prefab", "Assets/box (1).prefab", "Assets/box (2).prefab" };
        static readonly HashSet<string> OldBoxNames = new HashSet<string> { "box", "cardboardBoxOpen", "Box_Large", "Box_Medium", "Box_Small", "box-small" };
        static readonly Dictionary<string, string> TrashNames = new Dictionary<string, string>
        {
            { "cup_empty", "Empty cup" }, { "coffee_cup", "Old coffee cup" },
            { "paper_stray", "Scrap paper" }, { "paper_stray_alt_2", "Scrap paper" },
        };
        static readonly Regex DrawerName = new Regex(@"^(Counter )?Drawer\b");
        const int TrashCount = 3;

        static OfficeUpdates()
        {
            if (Application.isBatchMode) return;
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
                SetUpTrash(scene, all, report);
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

        static bool MakeOpenable(Transform t, bool whole)
        {
            if (t.GetComponent<Openable>() != null) return false;
            var o = Undo.AddComponent<Openable>(t.gameObject);
            o.wholeObject = whole;
            if (t.GetComponentInChildren<Collider>(true) == null) AddFittedBox(t);
            NotStatic(t);
            return true;
        }

        // ------------------------------------------------------------------ trash

        static void SetUpTrash(Scene scene, List<Transform> all, StringBuilder report)
        {
            var bin = all.FirstOrDefault(t => t.name == "MainTrashBin");
            if (bin == null) { report.AppendLine("No MainTrashBin found: trash task skipped"); return; }
            if (bin.GetComponent<TrashBin>() == null) Undo.AddComponent<TrashBin>(bin.gameObject);
            if (bin.GetComponentInChildren<Collider>(true) == null) AddFittedBox(bin);
            report.AppendLine("Trash bin: " + Path(bin));

            var task = Object.FindObjectsOfType<TrashTask>(true).FirstOrDefault(x => x.gameObject.scene == scene);
            if (task != null) { report.AppendLine("Trash task already set up"); return; }

            var go = new GameObject("Supervisor - trash task");
            Undo.RegisterCreatedObjectUndo(go, "Trash task");
            task = go.AddComponent<TrashTask>();

            Vector3 binPos = bin.position;
            var picks = all
                .Where(t => TrashNames.ContainsKey(t.name) && t.GetComponentInParent<Pickup>() == null)
                .Where(t => { var b = WorldBounds(t); return b.size.magnitude < 0.6f && b.center.y < 1.4f; })
                .OrderBy(t => (t.position - binPos).sqrMagnitude)
                .Take(TrashCount)
                .ToList();

            var pickups = new List<Pickup>();
            for (int i = 0; i < picks.Count; i++)
            {
                var t = picks[i];
                NotStatic(t);
                var p = Undo.AddComponent<Pickup>(t.gameObject);
                p.itemId = TrashTask.TrashId;
                p.displayName = TrashNames[t.name];
                p.uniqueId = "trash " + (i + 1) + " " + t.name;
                if (t.GetComponentInChildren<Collider>(true) == null)
                {
                    var r = t.GetComponentInChildren<Renderer>();
                    var col = Undo.AddComponent<BoxCollider>(r != null ? r.gameObject : t.gameObject);
                    col.isTrigger = true;
                    // Flat paper gets a chunkier trigger so it's easy to look at.
                    Vector3 s = col.transform.lossyScale, min = new Vector3(0.12f / Mathf.Abs(s.x), 0.12f / Mathf.Abs(s.y), 0.12f / Mathf.Abs(s.z));
                    col.size = Vector3.Max(col.size, min);
                }
                pickups.Add(p);
                report.AppendLine("   trash " + (i + 1) + ": " + Path(t) + " (" + Vector3.Distance(t.position, binPos).ToString("F1") + " m from the bin)");
            }
            task.trash = pickups.ToArray();
            report.AppendLine("Trash task set up with " + pickups.Count + " pieces of trash");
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
