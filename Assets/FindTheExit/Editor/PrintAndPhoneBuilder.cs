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
    /// Sets up the Supervisor's printing + phone job (see PrintAndPhoneTask):
    ///  • a printer on a small cabinet against a wall of the starting office,
    ///  • a ream of printer paper on a desk in the office (where the paper stack was),
    ///  • a telephone on the table in Mart's office ("Nan's room"),
    ///  • the Master Key on the Supervisor's desk,
    ///  • and puts the silver key, gold key and keycard back inside their drawers.
    /// Runs once by itself; the menu item rebuilds it.
    /// </summary>
    [InitializeOnLoad]
    public static class PrintAndPhoneBuilder
    {
        const int Version = 2;   // 2: pages rest in the printer; private offices code on its own note
        static string DoneKey => "FindTheExit.PrintAndPhoneBuilt.v" + Version + ":" + Application.dataPath;
        const string Tag = "[Task] ";
        const string VnbDir = "Assets/Art Packs/VNB Office Set/Prefabs/";
        const string Hidden = " (moved for the printing job)";

        static PrintAndPhoneBuilder()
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
            File.WriteAllText("Logs/PrintAndPhoneReport.txt", result);
            Debug.Log("[Find The Exit] " + result);
        }

        [MenuItem("Find The Exit/Build Printer + Phone Job (rebuilds it)")]
        public static void BuildMenu()
        {
            var scene = SceneManager.GetActiveScene();
            string result = Build(scene);
            EditorSceneManager.SaveScene(scene);
            File.WriteAllText("Logs/PrintAndPhoneReport.txt", result);
            EditorUtility.DisplayDialog("Find The Exit", result, "OK");
        }

        static Transform FindLevel()
        {
            var loop = Object.FindObjectsOfType<LevelLoop>(true).FirstOrDefault(l => l.GetComponentInParent<LevelLoopCopy>(true) == null);
            return loop != null ? loop.level : null;
        }

        public static string Build(Scene scene)
        {
            var level = FindLevel();
            if (level == null) return "Couldn't find the level.";
            var report = new StringBuilder("The Supervisor's printing + phone job (it starts on the loop after the trash job is over):\n");
            Remove(scene, level);

            var office = level.Find("Office");
            var printer = PlacePrinter(scene, level, office, report);
            PlacePaper(office, printer, report);
            var phone = PlacePhone(level, report);
            PlaceMasterKey(level, report);
            // (The keys used to be put back in their drawers here too. You've placed them yourself since, so they're left alone.)

            var go = new GameObject(Tag + "Supervisor's printing + phone job");
            var task = go.AddComponent<PrintAndPhoneTask>();
            task.printer = printer;
            task.phone = phone;
            Undo.RegisterCreatedObjectUndo(go, "Printing + phone job");

            LevelLoopSetup.RefreshCopy(scene, true);
            EditorSceneManager.MarkSceneDirty(scene);
            report.AppendLine("\nThe scene has been saved. Find The Exit > Build Printer + Phone Job rebuilds this.");
            return report.ToString();
        }

        static void Remove(Scene scene, Transform level)
        {
            foreach (var root in scene.GetRootGameObjects())
                if (root.name.StartsWith(Tag)) Undo.DestroyObjectImmediate(root);
            foreach (var t in level.GetComponentsInChildren<Transform>(true).ToList())
            {
                if (t == null) continue;
                if (t.name.StartsWith(Tag)) Undo.DestroyObjectImmediate(t.gameObject);
                else if (t.name.EndsWith(Hidden))
                {
                    Undo.RecordObject(t.gameObject, "Restore");
                    t.name = t.name.Substring(0, t.name.Length - Hidden.Length);
                    t.gameObject.SetActive(true);
                }
            }
        }

        // ------------------------------------------------------------------ the printer

        static Printer PlacePrinter(Scene scene, Transform level, Transform office, StringBuilder report)
        {
            if (office == null) { report.AppendLine("• COULDN'T FIND the starting office for the printer."); return null; }

            // The office floor, and everything already standing in the office.
            var floors = office.GetComponentsInChildren<MeshFilter>(true).Where(mf => mf.name.Contains("Floor")).ToList();
            if (floors.Count == 0) { report.AppendLine("• COULDN'T FIND the office floor."); return null; }
            var fb = FinalRoomsBuilder.MeshBounds(floors[0].gameObject);
            foreach (var f in floors) fb.Encapsulate(FinalRoomsBuilder.MeshBounds(f.gameObject));
            var blockers = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<MeshFilter>(true))
                .Where(mf => mf.sharedMesh != null && mf.GetComponentInParent<LevelLoopCopy>(true) == null && !mf.name.Contains("Floor"))
                .Where(mf => mf.gameObject.activeInHierarchy || mf.GetComponentInParent<Pickup>(true) != null)   // hidden trash counts too
                .Select(mf => FinalRoomsBuilder.MeshBounds(mf.gameObject, false)).ToList();
            var doors = Object.FindObjectsOfType<ExitDoor>(true).Where(d => d.GetComponentInParent<LevelLoopCopy>(true) == null).Select(d => d.transform.position).ToList();
            var fpc = Object.FindObjectOfType<FirstPersonController>();
            if (fpc != null) doors.Add(fpc.transform.position);   // keep clear of where you wake up, too

            // Walk along the west, south and north walls; the first clear spot right against a wall wins.
            var sides = new (Vector3 along, Vector3 inward, Vector3 start, float length, float facing)[]
            {
                (Vector3.forward, Vector3.right, new Vector3(fb.min.x, 0f, fb.min.z), fb.size.z, 90f),
                (Vector3.right, Vector3.forward, new Vector3(fb.min.x, 0f, fb.min.z), fb.size.x, 0f),
                (Vector3.right, Vector3.back, new Vector3(fb.min.x, 0f, fb.max.z), fb.size.x, 180f),
            };
            foreach (var side in sides)
                for (float a = 0.7f; a < side.length - 0.7f; a += 0.25f)
                    for (float inset = 0.3f; inset < 1.1f; inset += 0.05f)
                    {
                        Vector3 c = side.start + side.along * a + side.inward * inset;
                        if (doors.Any(d => Vector3.Distance(new Vector3(d.x, 0f, d.z), c) < 1.7f)) break;
                        Vector3 size = Abs(side.along * 0.75f + side.inward * 0.6f) + Vector3.up * 1.3f;
                        var spot = new Bounds(c + Vector3.up * 0.7f, size);
                        var front = new Bounds(c + side.inward * 0.6f + Vector3.up * 0.7f, Abs(side.along * 0.75f + side.inward * 0.6f) + Vector3.up * 1.3f);
                        if (blockers.Any(b => b.Intersects(spot) || b.Intersects(front))) continue;
                        return MakePrinter(office, c, side.facing, report);
                    }
            report.AppendLine("• COULDN'T FIND a clear spot against an office wall for the printer.");
            return null;
        }

        static Printer MakePrinter(Transform office, Vector3 at, float facing, StringBuilder report)
        {
            var parent = office.Find("Furniture") ?? office;
            var stand = Vnb("Furniture/file_cabinet_small", parent, at, facing, true);
            if (stand == null) return null;
            stand.name = Tag + "Printer stand";
            OfficeUpdates.SetUpOpenables(stand.transform);
            float top = FinalRoomsBuilder.MeshBounds(stand).max.y;
            var printerGo = Vnb("Office/printer", parent, new Vector3(at.x, top, at.z), facing, true);
            if (printerGo == null) return null;
            printerGo.name = Tag + "Printer";
            var pb = FinalRoomsBuilder.MeshBounds(printerGo);

            // A sheet inside the printer: copies of it slide out of the front when you print.
            var white = OfficeSceneBuilder.Mat("Printed page", null, new Color(0.96f, 0.96f, 0.94f), 0.2f);
            var page = GameObject.CreatePrimitive(PrimitiveType.Cube);
            page.name = "Printed page";
            Object.DestroyImmediate(page.GetComponent<Collider>());
            page.GetComponent<Renderer>().sharedMaterial = white;
            page.transform.SetParent(printerGo.transform, false);
            page.transform.localScale = new Vector3(0.21f, 0.002f, 0.28f);
            // The printer's size in its own space (+Z is its front). The sheet starts inside, a third of the way up,
            // and slides out of the front until half of it sticks out: the other half stays inside, so it never floats.
            var lb = LocalBounds(printerGo.transform);
            page.transform.localPosition = new Vector3(lb.center.x, lb.min.y + lb.size.y * 0.35f, lb.center.z);
            page.SetActive(false);

            var printer = printerGo.AddComponent<Printer>();
            printer.pageTemplate = page.transform;
            printer.pageTravel = new Vector3(0f, 0f, lb.max.z - lb.center.z);
            report.AppendLine("• The printer is on a small cabinet against a wall of the starting office, at " + Round(at) + ".");
            return printer;
        }

        // ------------------------------------------------------------------ the paper

        static void PlacePaper(Transform office, Printer printer, StringBuilder report)
        {
            var stack = office != null ? office.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Paper_Stack" && t.gameObject.activeInHierarchy) : null;
            Vector3 at;
            float yaw;
            Transform parent;
            if (stack != null)
            {
                var b = FinalRoomsBuilder.MeshBounds(stack.gameObject);
                at = new Vector3(b.center.x, b.min.y, b.center.z);
                yaw = stack.eulerAngles.y;
                parent = stack.parent;
                Undo.RecordObject(stack.gameObject, "Swap paper stack");
                stack.name += Hidden;
                stack.gameObject.SetActive(false);
            }
            else if (printer != null)
            {
                var b = FinalRoomsBuilder.MeshBounds(printer.gameObject);
                at = new Vector3(b.center.x, 0f, b.center.z) + printer.transform.right * 1.2f;
                yaw = printer.transform.eulerAngles.y;
                parent = printer.transform.parent;
            }
            else { report.AppendLine("• COULDN'T place the printer paper."); return; }

            var ream = new GameObject(Tag + "Printer paper").transform;
            ream.SetParent(parent, true);
            ream.position = at;
            ream.rotation = Quaternion.Euler(0f, yaw, 0f);
            var paperMat = OfficeSceneBuilder.Mat("Printer paper", null, new Color(0.97f, 0.97f, 0.95f), 0.15f);
            var wrapMat = OfficeSceneBuilder.Mat("Printer paper wrapper", null, new Color(0.35f, 0.55f, 0.8f), 0.35f);
            Piece(ream, "Paper", new Vector3(0f, 0.025f, 0f), new Vector3(0.21f, 0.05f, 0.297f), paperMat);
            Piece(ream, "Wrapper", new Vector3(0f, 0.0255f, -0.03f), new Vector3(0.213f, 0.052f, 0.18f), wrapMat);
            var col = ream.gameObject.AddComponent<BoxCollider>();
            col.isTrigger = true;
            col.center = new Vector3(0f, 0.03f, 0f);
            col.size = new Vector3(0.25f, 0.08f, 0.33f);
            var p = ream.gameObject.AddComponent<Pickup>();
            p.itemId = Printer.PaperId;
            p.displayName = "Printer paper";
            p.uniqueId = "printer_paper";
            report.AppendLine("• The printer paper (a blue-wrapped ream) is on a desk in the starting office" + (stack != null ? ", where the paper stack was." : ", next to the printer."));
        }

        // ------------------------------------------------------------------ the phone

        static Telephone PlacePhone(Transform level, StringBuilder report)
        {
            var room = level.Find("Abandoned Department/Private Offices/Nan's room");
            var table = room != null ? room.Find("table") : null;
            if (table == null) { report.AppendLine("• COULDN'T FIND the table in Mart's office (\"Nan's room\") for the phone."); return null; }
            var tb = FinalRoomsBuilder.MeshBounds(table.gameObject);
            var spot = FreeSpotOn(tb, room, table);
            var phoneGo = Vnb("Office/phone", room, spot, 90f, true);
            if (phoneGo == null) return null;
            phoneGo.name = Tag + "Telephone (Mart's office)";
            report.AppendLine("• The telephone is on the table in Mart's office (\"Nan's room\"), behind the private offices keypad.");
            return phoneGo.AddComponent<Telephone>();
        }

        // ------------------------------------------------------------------ the Master Key

        static void PlaceMasterKey(Transform level, StringBuilder report)
        {
            var desk = level.Find("Supervisor's Office/Furniture/Supervisor's desk");
            var top = desk != null ? desk.Find("Top") : null;
            if (top == null) { report.AppendLine("• COULDN'T FIND the Supervisor's desk for the Master Key."); return; }
            var tb = FinalRoomsBuilder.MeshBounds(top.gameObject);

            var source = level.GetComponentsInChildren<Pickup>(true).FirstOrDefault(p => p.itemId == "lewy_key");
            GameObject key;
            if (source != null)
            {
                key = Object.Instantiate(source.gameObject);
                foreach (var c in key.GetComponents<Component>()) if (c is Pickup || c is Collider) Object.DestroyImmediate(c);
                key.transform.localScale *= 1.35f;
            }
            else
            {
                const string path = "Assets/Art Packs/Devils Workshop/3D/Prefabs/key.prefab";
                key = OfficeSceneBuilder.Spawn(path, null, Vector3.zero, 0f, OfficeSceneBuilder.FitScale(path, width: 0.13f), 0f, false, null, null);
                if (key == null) { report.AppendLine("• COULDN'T make the Master Key."); return; }
                key.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            }
            key.name = Tag + "Master Key";
            var iron = OfficeSceneBuilder.Mat("Key_Master", null, new Color(0.2f, 0.17f, 0.15f), 0.8f);
            foreach (var r in key.GetComponentsInChildren<Renderer>()) r.sharedMaterial = iron;
            key.transform.SetParent(desk, true);
            var spot = FreeSpotOn(tb, desk.parent.parent, desk);
            var kb = FinalRoomsBuilder.MeshBounds(key, false);
            key.transform.position += new Vector3(spot.x - kb.center.x, spot.y + 0.002f - kb.min.y, spot.z - kb.center.z);

            kb = FinalRoomsBuilder.MeshBounds(key, false);
            var col = key.AddComponent<BoxCollider>();
            col.isTrigger = true;
            col.center = key.transform.InverseTransformPoint(kb.center);
            var size = key.transform.InverseTransformVector(kb.size + Vector3.one * 0.03f);
            col.size = new Vector3(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z));
            var pickup = key.AddComponent<Pickup>();
            pickup.itemId = "master_key";
            pickup.displayName = "Master Key";
            pickup.uniqueId = "master_key";
            report.AppendLine("• The Master Key (dark iron) is on the Supervisor's desk. It doesn't open anything yet: it's ready for your escape.");
        }

        /// <summary>The spot on top of a table or desk furthest from the things already standing on it.</summary>
        static Vector3 FreeSpotOn(Bounds top, Transform searchUnder, Transform table)
        {
            var others = searchUnder.GetComponentsInChildren<MeshFilter>(true)
                .Where(mf => mf.sharedMesh != null && !mf.transform.IsChildOf(table))
                .Select(mf => FinalRoomsBuilder.MeshBounds(mf.gameObject, false))
                .Where(b => b.center.x > top.min.x && b.center.x < top.max.x && b.center.z > top.min.z && b.center.z < top.max.z
                            && b.min.y > top.max.y - 0.05f && b.min.y < top.max.y + 0.6f)
                .Select(b => b.center).ToList();
            Vector3 best = new Vector3(top.center.x, top.max.y, top.center.z);
            float bestDist = -1f;
            for (float fx = 0.2f; fx <= 0.8f; fx += 0.1f)
                for (float fz = 0.2f; fz <= 0.8f; fz += 0.1f)
                {
                    var p = new Vector3(Mathf.Lerp(top.min.x, top.max.x, fx), top.max.y, Mathf.Lerp(top.min.z, top.max.z, fz));
                    float d = others.Count == 0 ? 1f : others.Min(o => new Vector2(o.x - p.x, o.z - p.z).magnitude);
                    if (d > bestDist + 0.001f) { bestDist = d; best = p; }
                }
            return best;
        }

        // ------------------------------------------------------------------ the keys, back in their drawers

        static void FixKeys(Transform level, StringBuilder report)
        {
            var pickups = level.GetComponentsInChildren<Pickup>(true).Where(p => p.GetComponentInParent<LevelLoopCopy>(true) == null).ToList();
            var lewy = level.Find("Abandoned Department/Private Offices/David's office");
            var obsFurniture = level.Find("Observation Room/Furniture");
            Transform obsCab = obsFurniture != null ? obsFurniture.Cast<Transform>().FirstOrDefault(t => t.name == "file_cabinet_medium") : null;
            Transform lewyDesk = lewy != null ? lewy.Find("desk_3") : null;
            Transform lewyCab = lewy != null ? lewy.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "file_cabinet_small" && t.GetComponentsInChildren<Openable>(true).Any(o => o.enabled)) : null;

            foreach (var (id, furniture, which, where) in new[]
                     {
                         ("silver_key", obsCab, 1, "the observation room's filing cabinet"),
                         ("gold_key", lewyDesk, 0, "Lewy's desk"),
                         ("keycard", lewyCab, 1, "Lewy's filing cabinet")
                     })
            {
                var item = pickups.FirstOrDefault(p => p.itemId == id);
                if (item == null) { report.AppendLine("• (No " + id + " in the scene.)"); continue; }
                Undo.RecordObject(item.transform, "Put key in drawer");
                bool ok = FinalRoomsBuilder.PlaceInDrawer(item.gameObject, furniture, which);
                var at = FinalRoomsBuilder.MeshBounds(item.gameObject, false).center;
                report.AppendLine(ok ? "• Put the " + item.displayName + " back in a drawer of " + where + " (now at " + Round(at) + ")."
                                     : "• COULDN'T put the " + item.displayName + " in " + where + " (it's at " + Round(at) + ").");
            }
        }

        // ------------------------------------------------------------------ the private offices code

        /// <summary>
        /// The private offices keypad used to have its code written on a random sticky note, which could be one
        /// you can't reach yet. Now it's always on the note that was made for it (on a desk in the abandoned
        /// department); the other numbered notes are decoys.
        /// </summary>
        static void PinPrivateOfficesCode(Transform level, StringBuilder report)
        {
            var keypad = level.GetComponentsInChildren<Keypad>(true)
                .FirstOrDefault(k => k.door != null && k.door.name.StartsWith("Private offices door"));
            var note = level.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Sticky note (door code 1406)");
            if (keypad == null || note == null) { report.AppendLine("• COULDN'T FIND the private offices keypad or its sticky note."); return; }
            Undo.RecordObject(keypad, "Pin keypad code");
            keypad.codeNote = note;
            PrefabUtility.RecordPrefabInstancePropertyModifications(keypad);
            report.AppendLine("• The private offices code is now always written on its own sticky note, on a desk in the abandoned department.");
        }

        // ------------------------------------------------------------------ helpers

        static GameObject Vnb(string name, Transform parent, Vector3 pos, float facing, bool collider)
        {
            var go = OfficeSceneBuilder.Spawn(VnbDir + name + ".prefab", parent, pos, facing, 0.85f, 0f, collider, null, null);
            if (go != null) Undo.RegisterCreatedObjectUndo(go, "Printing + phone job");
            return go;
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

        /// <summary>The bounds of everything under root, in root's own space.</summary>
        static Bounds LocalBounds(Transform root)
        {
            bool any = false;
            var b = new Bounds();
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null || mf.name == "Printed page") continue;
                var mb = mf.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var c = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    var p = root.InverseTransformPoint(mf.transform.TransformPoint(c));
                    if (!any) { b = new Bounds(p, Vector3.zero); any = true; }
                    else b.Encapsulate(p);
                }
            }
            return b;
        }

        static Vector3 Abs(Vector3 v) => new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));
        static string Round(Vector3 v) => "(" + v.x.ToString("0.0") + ", " + v.y.ToString("0.00") + ", " + v.z.ToString("0.0") + ")";
    }
}
