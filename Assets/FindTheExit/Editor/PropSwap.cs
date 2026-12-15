using System.Collections.Generic;
using System.IO;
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
    /// Two touch-ups over the whole scene (runs once by itself; the menu item runs it again):
    ///  • every keyboard and mouse becomes your "Keyboard and Mouse" model, split into a keyboard and a mouse,
    ///    with proper plastic materials;
    ///  • desks, chairs, tables, sofas and beds get mesh colliders (their real shape) instead of one big box,
    ///    so you stand on the seat or the desktop instead of floating above it.
    /// </summary>
    [InitializeOnLoad]
    public static class PropSwap
    {
        const int Version = 1;
        static string DoneKey => "FindTheExit.PropSwap.v" + Version + ":" + Application.dataPath;
        const string ModelPath = "Assets/Keyboard and Mouse.fbx";
        const string OutDir = "Assets/FindTheExit/Generated/Keyboard and Mouse";
        const string NewKeyboard = "Keyboard (new)", NewMouse = "Mouse (new)", Replaced = " (replaced)";
        const float KeyboardWidth = 0.44f;   // real keyboards are about this wide

        static readonly Regex OldProp = new Regex(@"^((old|new)[ _])?(keyboard|mouse)$|^computerkeyboard$", RegexOptions.IgnoreCase);
        static readonly Regex Furniture = new Regex(@"desk|chair|table|sofa|couch|stool|bench|bed", RegexOptions.IgnoreCase);
        static readonly Regex Monitor = new Regex(@"monitor|^screen$|crt|computerscreen|television|^terminal|laptop", RegexOptions.IgnoreCase);

        static PropSwap()
        {
            if (Application.isBatchMode) return;
            if (!AutoBuildSwitch.Enabled) return;
            EditorApplication.delayCall += AutoRunOnce;
        }

        static void AutoRunOnce()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) { EditorApplication.delayCall += AutoRunOnce; return; }
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorPrefs.GetBool(DoneKey, false)) return;
            var scene = SceneManager.GetActiveScene();
            if (!scene.isLoaded || Object.FindObjectOfType<LevelLoop>() == null || !File.Exists(ModelPath)) return;
            EditorPrefs.SetBool(DoneKey, true);
            string result = Run(scene);
            EditorSceneManager.SaveScene(scene);
            File.WriteAllText("Logs/PropSwapReport.txt", result);
            Debug.Log("[Find The Exit] " + result);
        }

        [MenuItem("Find The Exit/Replace Keyboards + Mice, Mesh Colliders On Furniture")]
        public static void RunMenu()
        {
            var scene = SceneManager.GetActiveScene();
            string result = Run(scene);
            EditorSceneManager.SaveScene(scene);
            File.WriteAllText("Logs/PropSwapReport.txt", result);
            EditorUtility.DisplayDialog("Find The Exit", result, "OK");
        }

        public static string Run(Scene scene)
        {
            var report = new StringBuilder();
            foreach (var root in scene.GetRootGameObjects())
                Apply(root.transform, report);
            LevelLoopSetup.RefreshCopy(scene, true);
            EditorSceneManager.MarkSceneDirty(scene);
            return report.ToString();
        }

        /// <summary>Both touch-ups for everything under <paramref name="root"/> (also used by the room builders).</summary>
        internal static void Apply(Transform root, StringBuilder report)
        {
            if (root.GetComponentInParent<LevelLoopCopy>(true) != null) return;
            if (Prefabs(report, out var keyboard, out var mouse))
            {
                int k = Swap(root, keyboard, mouse, out int m);
                if (k + m > 0) report.AppendLine("• " + root.name + ": replaced " + k + " keyboards and " + m + " mice.");
            }
            int f = MeshColliders(root);
            if (f > 0) report.AppendLine("• " + root.name + ": " + f + " desks/chairs/tables now have mesh colliders.");
        }

        // ------------------------------------------------------------------ the new keyboard and mouse

        static bool Prefabs(StringBuilder report, out GameObject keyboard, out GameObject mouse)
        {
            keyboard = AssetDatabase.LoadAssetAtPath<GameObject>(OutDir + "/Keyboard.prefab");
            mouse = AssetDatabase.LoadAssetAtPath<GameObject>(OutDir + "/Mouse.prefab");
            if (keyboard != null && mouse != null) return true;

            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            if (model == null) { report.AppendLine("• Couldn't find " + ModelPath + "."); return false; }
            if (!AssetDatabase.IsValidFolder(OutDir)) AssetDatabase.CreateFolder("Assets/FindTheExit/Generated", "Keyboard and Mouse");

            var inst = Object.Instantiate(model);
            inst.transform.position = Vector3.zero;
            var parts = inst.GetComponentsInChildren<MeshRenderer>(true)
                .Where(r => r.GetComponent<MeshFilter>() != null && r.GetComponent<MeshFilter>().sharedMesh != null).ToList();
            if (parts.Count == 0) { Object.DestroyImmediate(inst); report.AppendLine("• The keyboard model has no meshes."); return false; }
            foreach (var r in parts) r.transform.SetParent(null, true);   // flatten, so parts can be split up freely

            // The keyboard is the biggest flat piece and everything sitting on it; the rest is the mouse.
            float Area(Renderer r) => r.bounds.size.x * r.bounds.size.z;
            var baseR = parts.OrderByDescending(Area).First();
            var foot = baseR.bounds;
            foot.Expand(new Vector3(foot.size.x * 0.06f, 1000f, foot.size.z * 0.06f));
            var kbParts = parts.Where(r => foot.Contains(r.bounds.center)).ToList();
            var mouseParts = parts.Except(kbParts).ToList();
            var kb = Encapsulate(kbParts);

            // Which way does the keyboard face? The mouse sits on the user's right.
            Vector3 along = kb.size.x >= kb.size.z ? Vector3.right : Vector3.forward;
            Vector3 right = along;
            if (mouseParts.Count > 0 && Vector3.Dot(Encapsulate(mouseParts).center - kb.center, along) < 0f) right = -along;
            Vector3 userForward = Vector3.Cross(right, Vector3.up);
            float scale = KeyboardWidth / Mathf.Max(kb.size.x, kb.size.z);

            // Materials: plastic case, off-white keys, grey modifier keys; the mouse to match.
            string grain = PlasticGrain();
            var caseMat = OfficeSceneBuilder.Mat("KM_Case", grain, new Color(0.74f, 0.73f, 0.69f), 0.32f);
            var keyMat = OfficeSceneBuilder.Mat("KM_Keys", grain, new Color(0.9f, 0.89f, 0.85f), 0.4f);
            var modMat = OfficeSceneBuilder.Mat("KM_ModKeys", grain, new Color(0.56f, 0.56f, 0.54f), 0.4f);
            var wheelMat = OfficeSceneBuilder.Mat("KM_Wheel", null, new Color(0.13f, 0.13f, 0.14f), 0.2f);
            var padMat = OfficeSceneBuilder.Mat("KM_Pad", null, new Color(0.11f, 0.12f, 0.16f), 0.05f);

            var keys = kbParts.Where(r => r != baseR && Area(r) < Area(baseR) * 0.25f).ToList();
            float median = keys.Count > 0 ? keys.Select(Area).OrderBy(a => a).ElementAt(keys.Count / 2) : 0f;
            int mods = 0;
            foreach (var r in kbParts)
            {
                Material m = !keys.Contains(r) ? caseMat : Area(r) > median * 1.9f ? modMat : keyMat;
                if (m == modMat) mods++;
                SetAll(r, m);
            }
            string mouseInfo = "none";
            if (mouseParts.Count > 0)
            {
                var byVolume = mouseParts.OrderByDescending(r => r.bounds.size.x * r.bounds.size.y * r.bounds.size.z).ToList();
                var pad = mouseParts.FirstOrDefault(r => r.bounds.size.y < 0.15f * Mathf.Min(r.bounds.size.x, r.bounds.size.z) && Area(r) > 3f * mouseParts.Where(o => o != r).Select(Area).DefaultIfEmpty(0f).Max());
                var body = byVolume.First(r => r != pad);
                var wheel = byVolume.Count(r => r != pad) > 2 ? byVolume.Last(r => r != pad) : null;
                foreach (var r in mouseParts) SetAll(r, r == pad ? padMat : r == body ? caseMat : r == wheel ? wheelMat : keyMat);
                mouseInfo = mouseParts.Count + " parts" + (pad != null ? " (with a mouse mat)" : "");
            }

            keyboard = Save("Keyboard", kbParts, userForward, scale);
            mouse = mouseParts.Count > 0 ? Save("Mouse", mouseParts, userForward, scale) : null;
            if (inst != null) Object.DestroyImmediate(inst);
            foreach (var r in parts) if (r != null) Object.DestroyImmediate(r.gameObject);
            report.AppendLine("• Made the keyboard (" + kbParts.Count + " parts, " + keys.Count + " keys, " + mods + " wide keys) and mouse (" +
                              mouseInfo + ") from your Keyboard and Mouse model, " + KeyboardWidth + " m wide.");
            return keyboard != null && mouse != null;
        }

        static GameObject Save(string name, List<MeshRenderer> parts, Vector3 userForward, float scale)
        {
            var b = Encapsulate(parts);
            var root = new GameObject(name);
            root.transform.SetPositionAndRotation(new Vector3(b.center.x, b.min.y, b.center.z), Quaternion.LookRotation(userForward, Vector3.up));
            var model = new GameObject("Model").transform;
            model.SetParent(root.transform, false);
            foreach (var r in parts)
            {
                r.transform.SetParent(model, true);
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            }
            // Facing +Z (away from whoever uses it), bottom-centre at the origin, real size.
            root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            model.localScale = Vector3.one * scale;
            model.localPosition = Vector3.Scale(model.localPosition, Vector3.one * scale);
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, OutDir + "/" + name + ".prefab");
            Object.DestroyImmediate(root);
            return prefab;
        }

        static void SetAll(Renderer r, Material m)
        {
            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++) mats[i] = m;
            r.sharedMaterials = mats;
        }

        static Bounds Encapsulate(IEnumerable<Renderer> rs)
        {
            bool any = false;
            var b = new Bounds();
            foreach (var r in rs)
            {
                if (!any) { b = r.bounds; any = true; }
                else b.Encapsulate(r.bounds);
            }
            return b;
        }

        /// <summary>A faint speckle so the plastic isn't perfectly flat.</summary>
        static string PlasticGrain()
        {
            string path = OutDir + "/Plastic grain.png";
            if (File.Exists(path)) return path;
            const int S = 128;
            var tex = new Texture2D(S, S, TextureFormat.RGB24, false);
            var rnd = new System.Random(4);
            var px = new Color[S * S];
            for (int i = 0; i < px.Length; i++)
            {
                float v = 0.93f + (float)rnd.NextDouble() * 0.07f;
                px[i] = new Color(v, v, v);
            }
            tex.SetPixels(px);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path);
            return path;
        }

        // ------------------------------------------------------------------ swapping them in

        static int Swap(Transform root, GameObject keyboardPrefab, GameObject mousePrefab, out int mice)
        {
            mice = 0;
            var all = root.GetComponentsInChildren<Transform>(true).Where(t => t.GetComponentInParent<LevelLoopCopy>(true) == null).ToList();
            var olds = all.Where(t => OldProp.IsMatch(t.name) && t.gameObject.activeInHierarchy && !all.Any(o => o != t && OldProp.IsMatch(o.name) && t.IsChildOf(o))).ToList();
            var monitors = all.Where(t => Monitor.IsMatch(t.name) && t.gameObject.activeInHierarchy && t.GetComponent<Renderer>() != null || (Monitor.IsMatch(t.name) && t.Find(t.name + "_Model") != null))
                              .Select(t => OfficeSceneBuilder.WorldBounds(t.gameObject).center).ToList();
            var chairs = all.Where(t => t.name.ToLowerInvariant().Contains("chair") && t.gameObject.activeInHierarchy && t.Find(t.name + "_Model") != null)
                            .Select(t => OfficeSceneBuilder.WorldBounds(t.gameObject).center).ToList();

            var placed = new List<Transform>();
            int keyboards = 0;
            // Keyboards first, so each mouse can line up with the keyboard next to it.
            foreach (var old in olds.OrderBy(t => t.name.ToLowerInvariant().Contains("mouse") ? 1 : 0))
            {
                bool isMouse = old.name.ToLowerInvariant().Contains("mouse");
                var prefab = isMouse ? mousePrefab : keyboardPrefab;
                var b = OfficeSceneBuilder.WorldBounds(old.gameObject);
                if (b.size == Vector3.zero) continue;

                // The keyboard's depth runs across its long side; a mouse's along its long side.
                bool longX = b.size.x >= b.size.z;
                Vector3 depth = isMouse ? (longX ? Vector3.right : Vector3.forward) : (longX ? Vector3.forward : Vector3.right);
                Quaternion rot;
                float scale = 1f;
                var nearKb = isMouse ? placed.Where(p => p.name == NewKeyboard && Flat(p.position - b.center).magnitude < 0.8f)
                                             .OrderBy(p => Flat(p.position - b.center).magnitude).FirstOrDefault() : null;
                if (nearKb != null)
                {
                    rot = nearKb.rotation;
                    scale = nearKb.localScale.x;
                }
                else
                {
                    rot = Quaternion.LookRotation(depth * TowardsScreen(b.center, depth, monitors, chairs), Vector3.up);
                    if (!isMouse) scale = Mathf.Clamp(Mathf.Max(b.size.x, b.size.z) / KeyboardWidth, 0.75f, 1.15f);
                }

                // Under the furniture group, not inside another model.
                var parent = old.parent;
                if (parent != null && parent.name.EndsWith("_Model")) parent = parent.parent != null ? parent.parent.parent : null;
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, old.gameObject.scene);
                go.name = isMouse ? NewMouse : NewKeyboard;
                go.transform.SetParent(parent, true);
                go.transform.SetPositionAndRotation(new Vector3(b.center.x, b.min.y, b.center.z), rot);
                go.transform.localScale = Vector3.one * scale / (parent != null ? parent.lossyScale.x : 1f);
                Undo.RegisterCreatedObjectUndo(go, "Replace keyboard/mouse");
                placed.Add(go.transform);

                Undo.RecordObject(old.gameObject, "Replace keyboard/mouse");
                old.name += Replaced;
                old.gameObject.SetActive(false);
                if (isMouse) mice++; else keyboards++;
            }
            return keyboards;
        }

        /// <summary>+1 or -1 along <paramref name="depth"/>: the way to the nearest screen (or away from the nearest chair).</summary>
        static float TowardsScreen(Vector3 at, Vector3 depth, List<Vector3> monitors, List<Vector3> chairs)
        {
            var screen = monitors.Where(m => Flat(m - at).magnitude < 1.4f && m.y - at.y > -0.3f && m.y - at.y < 1.5f)
                                 .OrderBy(m => Flat(m - at).magnitude).Cast<Vector3?>().FirstOrDefault();
            if (screen.HasValue && Mathf.Abs(Vector3.Dot(screen.Value - at, depth)) > 0.02f)
                return Mathf.Sign(Vector3.Dot(screen.Value - at, depth));
            var chair = chairs.Where(c => Flat(c - at).magnitude < 1.6f).OrderBy(c => Flat(c - at).magnitude).Cast<Vector3?>().FirstOrDefault();
            if (chair.HasValue) return -Mathf.Sign(Vector3.Dot(chair.Value - at, depth));
            return 1f;
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        // ------------------------------------------------------------------ mesh colliders on furniture

        static int MeshColliders(Transform root)
        {
            var props = root.GetComponentsInChildren<Transform>(true)
                .Where(t => Furniture.IsMatch(t.name) && IsProp(t) && t.GetComponentInParent<LevelLoopCopy>(true) == null).ToList();
            int count = 0;
            foreach (var t in props)
            {
                if (props.Any(o => o != t && t.IsChildOf(o))) continue;               // only the outermost one
                if (t.GetComponent<Openable>() != null || t.GetComponentInChildren<Rigidbody>(true) != null) continue;
                bool changed = false;
                foreach (var bc in t.GetComponentsInChildren<BoxCollider>(true))
                {
                    if (bc.isTrigger || UnderOpenable(bc.transform, t)) continue;    // drawers keep theirs
                    var mf = bc.GetComponent<MeshFilter>();
                    if (mf != null && mf.sharedMesh != null && mf.sharedMesh.vertexCount == 24) continue;   // a real box: already exact
                    Undo.DestroyObjectImmediate(bc);
                    changed = true;
                }
                foreach (var mf in t.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (mf.sharedMesh == null || mf.GetComponent<MeshRenderer>() == null || mf.GetComponent<Collider>() != null) continue;
                    if (UnderOpenable(mf.transform, t)) continue;
                    var mc = Undo.AddComponent<MeshCollider>(mf.gameObject);
                    mc.sharedMesh = mf.sharedMesh;
                    changed = true;
                }
                if (changed) count++;
            }
            return count;
        }

        /// <summary>A placed model (not a group of them like "Desk cluster 3").</summary>
        static bool IsProp(Transform t) =>
            t.GetComponent<Collider>() != null || t.GetComponent<Renderer>() != null || t.Find(t.name + "_Model") != null ||
            t.Cast<Transform>().Any(c => c.name.EndsWith("_Model"));

        static bool UnderOpenable(Transform x, Transform top)
        {
            for (var p = x; p != null; p = p.parent)
            {
                if (p.GetComponent<Openable>() != null) return true;
                if (p == top) break;
            }
            return false;
        }
    }
}
