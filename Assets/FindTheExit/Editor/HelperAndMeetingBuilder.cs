using System.Collections.Generic;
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
    /// Adds (and never moves anything already in the scene):
    ///  • Mart's computer on the little blue desk ("office tiny desk empty") in the starting office: an old monitor
    ///    whose screen flashes green, a keyboard and a mouse (see HelperComputer),
    ///  • the conference room job (see ConferencePrepTask): the mess to clean up and the projector's picture,
    ///    both hidden until the Supervisor asks,
    ///  • and makes the private offices keypad always use its own sticky note.
    /// Runs once by itself; the menu item rebuilds it.
    /// </summary>
    [InitializeOnLoad]
    public static class HelperAndMeetingBuilder
    {
        const int Version = 1;
        static string DoneKey => "FindTheExit.HelperAndMeetingBuilt.v" + Version + ":" + Application.dataPath;
        const string MartTag = "[Mart] ";
        const string MeetingTag = "[Meeting] ";
        const string Vnb = "Assets/Art Packs/VNB Office Set/Prefabs/";
        const string GenDir = "Assets/FindTheExit/Generated/Meeting";
        const string ReportPath = "Logs/HelperAndMeetingReport.txt";

        static HelperAndMeetingBuilder()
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
            if (!scene.isLoaded || FindLevel() == null) return;
            EditorPrefs.SetBool(DoneKey, true);
            string result = Build(scene);
            EditorSceneManager.SaveScene(scene);
            File.WriteAllText(ReportPath, result);
            Debug.Log("[Find The Exit] " + result);
        }

        [MenuItem("Find The Exit/Build Mart's Computer + Conference Room Job (rebuilds it)")]
        public static void BuildMenu()
        {
            var scene = SceneManager.GetActiveScene();
            string result = Build(scene);
            EditorSceneManager.SaveScene(scene);
            File.WriteAllText(ReportPath, result);
            EditorUtility.DisplayDialog("Find The Exit", result, "OK");
        }

        static Transform FindLevel()
        {
            var loop = Object.FindObjectsOfType<LevelLoop>(true).FirstOrDefault(l => l.GetComponentInParent<LevelLoopCopy>(true) == null);
            return loop != null ? loop.level : null;
        }

        static bool InCopy(Component c) => c.GetComponentInParent<LevelLoopCopy>(true) != null;

        public static string Build(Scene scene)
        {
            var level = FindLevel();
            if (level == null) return "Couldn't find the level.";
            var report = new StringBuilder("Mart's computer + the conference room job (nothing already in the scene was moved):\n");

            // Take away only what this builder made before.
            foreach (var root in scene.GetRootGameObjects())
            {
                if (root.name.StartsWith(MeetingTag) || root.name.StartsWith(MartTag)) { Undo.DestroyObjectImmediate(root); continue; }
                foreach (var t in root.GetComponentsInChildren<Transform>(true).ToList())
                    if (t != null && t.name.StartsWith(MartTag) && !InCopy(t)) Undo.DestroyObjectImmediate(t.gameObject);
            }
            Physics.SyncTransforms();

            PinPrivateOfficesCode(level, report);
            BuildComputer(level, report);
            BuildMeeting(level, report);

            LevelLoopSetup.RefreshCopy(scene, true);
            EditorSceneManager.MarkSceneDirty(scene);
            report.AppendLine("\nThe scene has been saved. Find The Exit > Build Mart's Computer + Conference Room Job rebuilds this.");
            return report.ToString();
        }

        // ------------------------------------------------------------------ the keypad's note

        static void PinPrivateOfficesCode(Transform level, StringBuilder report)
        {
            var keypad = Object.FindObjectsOfType<Keypad>(true)
                .FirstOrDefault(k => !InCopy(k) && k.door != null && !InCopy(k.door) && k.door.name.StartsWith("Private offices door"));
            var note = level.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Sticky note (door code 1406)");
            if (keypad == null || note == null) { report.AppendLine("• COULDN'T FIND the private offices keypad or its sticky note."); return; }
            Undo.RecordObject(keypad, "Pin keypad code");
            keypad.codeNote = note;
            PrefabUtility.RecordPrefabInstancePropertyModifications(keypad);
            report.AppendLine("• The private offices code is now always written on its own sticky note, on a desk at the far end of the abandoned department.");
        }

        // ------------------------------------------------------------------ Mart's computer

        static void BuildComputer(Transform level, StringBuilder report)
        {
            var deskModel = level.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "office tiny desk empty_Model");
            var desk = deskModel != null ? (deskModel.parent != null && deskModel.parent.name == "office tiny desk empty" ? deskModel.parent : deskModel)
                                         : level.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "office tiny desk empty");
            if (desk == null) { report.AppendLine("• COULDN'T FIND the blue desk (\"office tiny desk empty\")."); return; }
            var db = FinalRoomsBuilder.MeshBounds(desk.gameObject);

            // How high the top is: look straight down onto the desk.
            float top = db.max.y;
            foreach (var h in Physics.RaycastAll(new Vector3(db.center.x, db.max.y + 1f, db.center.z), Vector3.down, 3f, ~0, QueryTriggerInteraction.Ignore))
                if (h.collider.transform.IsChildOf(desk)) { top = h.point.y; break; }

            // Which way it faces: its back is against the nearest wall, so the screen faces the other way.
            Vector3 back = Vector3.forward;
            float nearest = float.MaxValue;
            foreach (var dir in new[] { Vector3.forward, Vector3.back, Vector3.left, Vector3.right })
            {
                var from = new Vector3(db.center.x, top + 0.6f, db.center.z);
                foreach (var h in Physics.RaycastAll(from, dir, 4f, ~0, QueryTriggerInteraction.Ignore).OrderBy(h => h.distance))
                {
                    if (h.collider.transform.IsChildOf(desk)) continue;
                    if (h.distance < nearest) { nearest = h.distance; back = dir; }
                    break;
                }
            }
            Vector3 front = -back;
            Vector3 right = Vector3.Cross(Vector3.up, back);    // your right, sitting at the desk facing the screen
            float halfDepth = Mathf.Abs(Vector3.Dot(db.extents, Abs(back)));
            float halfWidth = Mathf.Abs(Vector3.Dot(db.extents, Abs(right)));

            // Things already on the desk (like a key): keep clear of them.
            var onDesk = Object.FindObjectsOfType<MeshFilter>(true)
                .Where(mf => mf.sharedMesh != null && !mf.transform.IsChildOf(desk) && !InCopy(mf))
                .Select(mf => FinalRoomsBuilder.MeshBounds(mf.gameObject, false))
                .Where(b => b.center.x > db.min.x && b.center.x < db.max.x && b.center.z > db.min.z && b.center.z < db.max.z
                            && b.min.y > top - 0.05f && b.min.y < top + 0.5f)
                .Select(b => b.center).ToList();

            var root = new GameObject(MartTag + "Computer (Mart)").transform;
            Undo.RegisterCreatedObjectUndo(root.gameObject, "Mart's computer");
            root.SetParent(desk.parent, true);

            // The monitor, at the back of the desk, sideways where it's furthest from anything already there.
            float facing = Quaternion.LookRotation(front).eulerAngles.y;
            var monitor = OfficeSceneBuilder.Spawn(Vnb + "Office/old_monitor.prefab", root, Vector3.zero, facing, 0.85f, 0f, true, null, null);
            if (monitor == null) { report.AppendLine("• COULDN'T make the monitor."); return; }
            var mb = FinalRoomsBuilder.MeshBounds(monitor);
            float monHalfDepth = Mathf.Abs(Vector3.Dot(mb.extents, Abs(back)));
            float monHalfWidth = Mathf.Abs(Vector3.Dot(mb.extents, Abs(right)));
            Vector3 deskTopCenter = new Vector3(db.center.x, top, db.center.z);
            Vector3 backRow = deskTopCenter + back * Mathf.Max(0f, halfDepth - monHalfDepth - 0.04f);
            float room = Mathf.Max(0f, halfWidth - monHalfWidth - 0.03f);
            Vector3 best = backRow;
            float bestScore = -1f;
            for (float a = -room; a <= room + 0.001f; a += Mathf.Max(0.01f, room / 6f))
            {
                var p = backRow + right * a;
                float score = onDesk.Count == 0 ? 1f - Mathf.Abs(a) : onDesk.Min(o => new Vector2(o.x - p.x, o.z - p.z).magnitude);
                if (score > bestScore + 0.001f) { bestScore = score; best = p; }
            }
            Vector3 mc = new Vector3(mb.center.x, mb.min.y, mb.center.z);
            monitor.transform.position += best - mc;
            monitor.name = "Monitor";
            mb = FinalRoomsBuilder.MeshBounds(monitor);

            // Keyboard in front of it, mouse to your right.
            Vector3 kbSpot = new Vector3(best.x, top, best.z) + front * (monHalfDepth + 0.16f);
            float frontEdge = Vector3.Dot(deskTopCenter + front * (halfDepth - 0.05f), front);
            float over = Vector3.Dot(kbSpot, front) - frontEdge;
            if (over > 0f) kbSpot -= front * over;
            var kb = Place("Assets/FindTheExit/Generated/Keyboard and Mouse/Keyboard.prefab", root, kbSpot, Quaternion.LookRotation(back));
            if (kb != null)
            {
                var kbb = FinalRoomsBuilder.MeshBounds(kb);
                float kbHalf = Mathf.Abs(Vector3.Dot(kbb.extents, Abs(right)));
                Place("Assets/FindTheExit/Generated/Keyboard and Mouse/Mouse.prefab", root, kbSpot + right * (kbHalf + 0.1f), Quaternion.LookRotation(back));
            }

            // The screen: find the glass by looking at the monitor from the front.
            var temp = monitor.GetComponentsInChildren<MeshFilter>().Where(mf => mf.sharedMesh != null).Select(mf => mf.gameObject.AddComponent<MeshCollider>()).ToList();
            Physics.SyncTransforms();
            Vector3 aim = mb.center + Vector3.up * mb.size.y * 0.06f;
            Vector3 glass = aim + front * Mathf.Abs(Vector3.Dot(mb.extents, Abs(front)));
            foreach (var h in Physics.RaycastAll(aim + front * 1.5f, back, 3f, ~0, QueryTriggerInteraction.Collide).OrderBy(h => h.distance))
                if (h.collider.transform.IsChildOf(monitor.transform)) { glass = h.point; break; }
            foreach (var c in temp) Object.DestroyImmediate(c);

            var screenMat = OfficeSceneBuilder.Mat("Mart_Screen", null, new Color(0.1f, 0.6f, 0.2f), 0.9f, new Color(0.2f, 1f, 0.3f));
            var screen = GameObject.CreatePrimitive(PrimitiveType.Quad);
            screen.name = "Screen (flashes green)";
            Object.DestroyImmediate(screen.GetComponent<Collider>());
            screen.transform.SetParent(root, false);
            screen.transform.position = glass + front * 0.004f;
            screen.transform.rotation = Quaternion.LookRotation(back);   // a quad shows its face against its forward
            screen.transform.localScale = new Vector3(monHalfWidth * 2f * 0.66f, mb.size.y * 0.5f, 1f);
            var sr = screen.GetComponent<MeshRenderer>();
            sr.sharedMaterial = screenMat;
            sr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            var glow = OfficeSceneBuilder.AddLight("Screen glow", root, glass + front * 0.25f, LightType.Point, new Color(0.3f, 1f, 0.4f), 0.6f, 2.2f, false);

            var helper = monitor.AddComponent<HelperComputer>();
            helper.screen = sr;
            helper.glow = glow;
            report.AppendLine("• Mart's computer is on the blue desk in the starting office: an old monitor with a flashing green screen, a keyboard and a mouse." +
                              (onDesk.Count > 0 ? " It's set to one side so it doesn't cover what's already on the desk." : ""));
        }

        static GameObject Place(string path, Transform parent, Vector3 bottomCenter, Quaternion rot)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null) return null;
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            go.transform.SetParent(parent, true);
            go.transform.rotation = rot;
            go.transform.position = bottomCenter;
            var b = FinalRoomsBuilder.MeshBounds(go, false);
            go.transform.position += new Vector3(bottomCenter.x - b.center.x, bottomCenter.y + 0.002f - b.min.y, bottomCenter.z - b.center.z);
            return go;
        }

        // ------------------------------------------------------------------ the conference room job

        static void BuildMeeting(Transform level, StringBuilder report)
        {
            var room = level.Find("Conference Room") ?? level.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Conference Room");
            if (room == null) { report.AppendLine("• COULDN'T FIND the conference room."); return; }
            var table = room.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Conference table");
            var projector = room.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "projector");
            var board = room.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "whiteboard_wall");
            var floors = room.GetComponentsInChildren<MeshFilter>(true).Where(mf => mf.name.Contains("Floor")).ToList();

            var job = new GameObject(MeetingTag + "Conference room job").transform;
            Undo.RegisterCreatedObjectUndo(job.gameObject, "Conference room job");
            var task = job.gameObject.AddComponent<ConferencePrepTask>();
            task.room = room;
            task.projector = projector;

            // ---- the mess
            if (table != null && floors.Count > 0)
            {
                var mess = new GameObject("Mess (shown when he asks)").transform;
                mess.SetParent(job, false);
                var tb = FinalRoomsBuilder.MeshBounds(table.gameObject);
                var fb = FinalRoomsBuilder.MeshBounds(floors[0].gameObject);
                foreach (var f in floors) fb.Encapsulate(FinalRoomsBuilder.MeshBounds(f.gameObject));
                float tableTop = tb.max.y;
                foreach (var h in Physics.RaycastAll(new Vector3(tb.center.x, tb.max.y + 1f, tb.center.z), Vector3.down, 3f, ~0, QueryTriggerInteraction.Ignore))
                    if (h.collider.transform.IsChildOf(table)) { tableTop = h.point.y; break; }

                var things = room.GetComponentsInChildren<MeshFilter>(true).Where(mf => mf.sharedMesh != null && !mf.transform.IsChildOf(table) && !mf.name.Contains("Floor"))
                    .Select(mf => FinalRoomsBuilder.MeshBounds(mf.gameObject, false)).Where(b => b.size.y < 2f).ToList();
                var taken = new List<Vector3>();

                var onTable = things.Where(b => b.min.y > tableTop - 0.05f && b.min.y < tableTop + 0.4f).Select(b => b.center).ToList();
                var tableArea = new Bounds(tb.center, tb.size - new Vector3(0.3f, 0f, 0.3f));
                var stain = OfficeSceneBuilder.Mat("Meeting_CoffeeStain", null, new Color(0.24f, 0.14f, 0.07f), 0.85f);
                var paper = OfficeSceneBuilder.Mat("Meeting_CrumpledPaper", null, new Color(0.9f, 0.89f, 0.85f), 0.1f);
                var wrapper = OfficeSceneBuilder.Mat("Meeting_Wrapper", null, new Color(0.75f, 0.15f, 0.12f), 0.5f);

                for (int i = 0; i < 3; i++)
                {
                    var p = FreeSpot(tableArea, tableTop, onTable, taken, 0.18f);
                    if (p.HasValue) Stain(mess, p.Value, stain, i);
                }
                var p2 = FreeSpot(tableArea, tableTop, onTable, taken, 0.18f);
                if (p2.HasValue) Ball(mess, p2.Value, paper, "Crumpled paper", 0.07f);

                // On the floor around the table, clear of the chairs.
                var floorArea = new Bounds(fb.center, fb.size - new Vector3(1.2f, 0f, 1.2f));
                var tableOut = new Bounds(tb.center, tb.size + new Vector3(0.25f, 10f, 0.25f));
                var onFloor = things.Where(b => b.min.y < 0.3f).Select(b => b.center).ToList();
                int made = 0;
                for (int tries = 0; tries < 400 && made < 3; tries++)
                {
                    var q = FreeSpot(floorArea, fb.max.y, onFloor, taken, 0.45f, tries);
                    if (!q.HasValue || tableOut.Contains(q.Value)) continue;
                    if (made == 2) Ball(mess, q.Value, wrapper, "Sweet wrapper", 0.05f);
                    else Ball(mess, q.Value, paper, "Crumpled paper", 0.08f);
                    made++;
                }
                mess.gameObject.SetActive(false);
                task.mess = mess.gameObject;
                report.AppendLine("• The conference room mess (" + mess.childCount + " things: coffee stains on the table, crumpled paper) appears when the Supervisor asks.");
            }
            else report.AppendLine("• COULDN'T FIND the conference table or floor for the mess.");

            // ---- the projector's picture on the whiteboard
            if (projector != null && board != null)
            {
                var bb = FinalRoomsBuilder.MeshBounds(board.gameObject);
                var pb = FinalRoomsBuilder.MeshBounds(projector.gameObject);
                bool alongX = bb.size.x < bb.size.z;
                Vector3 normal = alongX ? new Vector3(Mathf.Sign(pb.center.x - bb.center.x), 0f, 0f) : new Vector3(0f, 0f, Mathf.Sign(pb.center.z - bb.center.z));
                float width = (alongX ? bb.size.z : bb.size.x) * 0.8f;
                float height = Mathf.Min(bb.size.y * 0.75f, width * 0.62f);
                Vector3 at = bb.center + normal * ((alongX ? bb.extents.x : bb.extents.z) + 0.006f);

                var projection = new GameObject("Projection (shown when switched on)").transform;
                projection.SetParent(job, false);
                var slide = GameObject.CreatePrimitive(PrimitiveType.Quad);
                slide.name = "Slide";
                Object.DestroyImmediate(slide.GetComponent<Collider>());
                slide.transform.SetParent(projection, false);
                slide.transform.position = at;
                slide.transform.rotation = Quaternion.LookRotation(-normal);
                slide.transform.localScale = new Vector3(width, height, 1f);
                var slideMat = OfficeSceneBuilder.Mat("Meeting_Slide", SlideTexture(), Color.white, 0f, new Color(0.85f, 0.85f, 0.85f), true);
                var r = slide.GetComponent<MeshRenderer>();
                r.sharedMaterial = slideMat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

                Vector3 lens = new Vector3(pb.center.x, pb.max.y - pb.size.y * 0.3f, pb.center.z);
                var spot = OfficeSceneBuilder.AddLight("Projector light", projection, lens, LightType.Spot, new Color(1f, 0.97f, 0.9f), 3f, Vector3.Distance(lens, at) + 1.5f, false);
                spot.transform.rotation = Quaternion.LookRotation(at - lens);
                spot.spotAngle = Mathf.Clamp(2f * Mathf.Atan(width * 0.6f / Vector3.Distance(lens, at)) * Mathf.Rad2Deg, 15f, 80f);
                projection.gameObject.SetActive(false);
                task.projection = projection.gameObject;
                report.AppendLine("• Switching the projector on lights up a slide on the whiteboard.");
            }
            else report.AppendLine("• COULDN'T FIND the projector or whiteboard in the conference room.");

            int chairs = room.GetComponentsInChildren<Transform>(true).Count(t => t.name == "office_chair" || t.name == "standard_office_chair_1");
            report.AppendLine("• When he asks, the " + chairs + " conference chairs get pushed about while you play; tucking them in puts each one back exactly where it is now.");
        }

        /// <summary>A random spot in an area, clear of the things there and of the spots already used.</summary>
        static Vector3? FreeSpot(Bounds area, float y, List<Vector3> things, List<Vector3> taken, float clearance, int seed = 0)
        {
            var rnd = new System.Random(7 + taken.Count * 31 + seed * 131);
            for (int i = 0; i < 200; i++)
            {
                var p = new Vector3(Mathf.Lerp(area.min.x, area.max.x, (float)rnd.NextDouble()), y, Mathf.Lerp(area.min.z, area.max.z, (float)rnd.NextDouble()));
                if (things.Any(t => new Vector2(t.x - p.x, t.z - p.z).magnitude < clearance)) continue;
                if (taken.Any(t => new Vector2(t.x - p.x, t.z - p.z).magnitude < 0.35f)) continue;
                taken.Add(p);
                return p;
            }
            return null;
        }

        static void Stain(Transform parent, Vector3 at, Material m, int i)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = "Coffee stain";
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.position = at + Vector3.up * 0.0015f;
            go.transform.rotation = Quaternion.Euler(0f, i * 57f, 0f);
            go.transform.localScale = new Vector3(0.13f + i * 0.02f, 0.0012f, 0.1f + i * 0.015f);
            go.GetComponent<Renderer>().sharedMaterial = m;
            go.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var box = go.AddComponent<BoxCollider>();
            box.size = new Vector3(1.1f, 20f, 1.1f);   // a thin slab to look at
            box.center = new Vector3(0f, 10f, 0f);
            go.AddComponent<ConferenceMess>().cleanedLine = "Wiped the coffee stain off the table.";
        }

        static void Ball(Transform parent, Vector3 at, Material m, string name, float size)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = at;
            var rnd = new System.Random(name.Length * 13 + (int)(at.x * 100));
            // A few squashed blobs make it look crumpled.
            for (int i = 0; i < 4; i++)
            {
                var blob = GameObject.CreatePrimitive(i % 2 == 0 ? PrimitiveType.Sphere : PrimitiveType.Cube);
                Object.DestroyImmediate(blob.GetComponent<Collider>());
                blob.transform.SetParent(go.transform, false);
                blob.transform.localPosition = new Vector3(((float)rnd.NextDouble() - 0.5f) * size * 0.3f, size * 0.45f, ((float)rnd.NextDouble() - 0.5f) * size * 0.3f);
                blob.transform.localRotation = Quaternion.Euler(rnd.Next(360), rnd.Next(360), rnd.Next(360));
                blob.transform.localScale = Vector3.one * size * (0.7f + (float)rnd.NextDouble() * 0.3f);
                blob.GetComponent<Renderer>().sharedMaterial = m;
            }
            var box = go.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, size * 0.45f, 0f);
            box.size = Vector3.one * size * 1.3f;
            go.AddComponent<ConferenceMess>().cleanedLine = name == "Sweet wrapper" ? "Someone's sweet wrapper. Gross. Binned." : "Binned the crumpled paper.";
        }

        /// <summary>The slide on the whiteboard: a title bar and a bar chart that only goes up. He'd like that.</summary>
        static string SlideTexture()
        {
            const string path = GenDir + "/Meeting slide.png";
            if (File.Exists(path)) return path;
            Directory.CreateDirectory(GenDir);
            int w = 512, h = 320;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            var px = new Color[w * h];
            for (int i = 0; i < px.Length; i++) px[i] = new Color(0.97f, 0.97f, 0.95f);
            void Rect(int x0, int y0, int x1, int y1, Color c)
            {
                for (int y = Mathf.Max(0, y0); y < Mathf.Min(h, y1); y++)
                    for (int x = Mathf.Max(0, x0); x < Mathf.Min(w, x1); x++) px[y * w + x] = c;
            }
            Rect(0, h - 56, w, h, new Color(0.16f, 0.22f, 0.36f));                 // title bar
            Rect(24, h - 38, 300, h - 22, new Color(0.85f, 0.88f, 0.95f));          // "title" text
            Rect(60, 40, 64, 220, new Color(0.3f, 0.3f, 0.32f));                    // axes
            Rect(60, 40, 470, 44, new Color(0.3f, 0.3f, 0.32f));
            int[] bars = { 40, 70, 95, 130, 170 };
            for (int i = 0; i < bars.Length; i++)
                Rect(90 + i * 74, 44, 140 + i * 74, 44 + bars[i], i == bars.Length - 1 ? new Color(0.85f, 0.35f, 0.25f) : new Color(0.3f, 0.5f, 0.78f));
            Rect(24, 12, 220, 22, new Color(0.7f, 0.7f, 0.72f));                    // footnote
            tex.SetPixels(px);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path);
            return path;
        }

        static Vector3 Abs(Vector3 v) => new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));
    }
}
