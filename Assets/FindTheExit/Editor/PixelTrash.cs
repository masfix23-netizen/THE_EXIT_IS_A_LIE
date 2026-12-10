using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace FindTheExit.EditorTools
{
    /// <summary>
    /// Turns the pixel-art sprites in "Assets/trash assets" into chunky 3D pixel models (each pixel becomes a
    /// little block) you can pick up as trash, and scatters them over the office floor and desks.
    /// </summary>
    public static class PixelTrash
    {
        const string SourceDir = "Assets/trash assets/";
        const string OutDir = "Assets/trash assets/Generated";

        // Which sprites become trash: file, name shown when you look at it, height in metres.
        static readonly (string file, string name, float height)[] Kinds =
        {
            ("crumpled paper 1", "Crumpled paper", 0.12f),
            ("crumpled paper 2", "Crumpled paper", 0.12f),
            ("water bottle crumpled", "Crushed bottle", 0.2f),
            ("water bottle dirty", "Dirty bottle", 0.24f),
            ("rotting food", "Rotting food", 0.13f),
            ("rotting food 2", "Rotting food", 0.13f),
            ("garbage bag small 1", "Bin bag", 0.38f),
            ("garbage bag small 2", "Bin bag", 0.38f),
            ("alcohol 1", "Empty bottle", 0.28f),
            ("alcohol 3", "Empty bottle", 0.28f),
        };

        /// <summary>Builds (or loads) a prefab for each kind of trash.</summary>
        public static List<GameObject> Prefabs()
        {
            if (!AssetDatabase.IsValidFolder(OutDir)) AssetDatabase.CreateFolder("Assets/trash assets", "Generated");
            var list = new List<GameObject>();
            foreach (var k in Kinds)
            {
                string prefabPath = OutDir + "/Trash " + k.file + ".prefab";
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
                if (prefab == null) prefab = Build(k.file, k.name, k.height, prefabPath);
                if (prefab != null) list.Add(prefab);
            }
            return list;
        }

        static GameObject Build(string file, string displayName, float height, string prefabPath)
        {
            string png = SourceDir + file + ".png";
            if (!File.Exists(png)) { Debug.LogWarning("[Find The Exit] Missing " + png); return null; }
            var src = new Texture2D(2, 2);
            src.LoadImage(File.ReadAllBytes(png));

            // Crop to the visible pixels.
            int x0 = src.width, y0 = src.height, x1 = -1, y1 = -1;
            for (int y = 0; y < src.height; y++)
            for (int x = 0; x < src.width; x++)
                if (src.GetPixel(x, y).a > 0.5f) { x0 = Mathf.Min(x0, x); y0 = Mathf.Min(y0, y); x1 = Mathf.Max(x1, x); y1 = Mathf.Max(y1, y); }
            if (x1 < 0) return null;
            int w = x1 - x0 + 1, h = y1 - y0 + 1;

            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "Trash " + file };
            tex.SetPixels(src.GetPixels(x0, y0, w, h));
            tex.Apply();
            Object.DestroyImmediate(src);
            SaveAsset(tex, OutDir + "/Trash " + file + " texture.asset");

            var mesh = Extrude(tex, height / h, Mathf.Max(2, Mathf.RoundToInt(Mathf.Min(w, h) * 0.3f)));
            mesh.name = "Trash " + file;
            SaveAsset(mesh, OutDir + "/Trash " + file + " mesh.asset");

            var mat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Trash " + file };
            mat.SetTexture("_BaseMap", tex);
            mat.mainTexture = tex;
            mat.SetFloat("_Smoothness", 0.12f);
            SaveAsset(mat, OutDir + "/Trash " + file + ".mat");

            var go = new GameObject("Trash " + file);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            var box = go.AddComponent<BoxCollider>();
            box.center = mesh.bounds.center;
            box.size = Vector3.Max(mesh.bounds.size, Vector3.one * 0.1f);
            box.isTrigger = true;   // you don't bump into it
            var p = go.AddComponent<Pickup>();
            p.itemId = TrashTask.TrashId;
            p.displayName = displayName;
            p.previewEuler = Vector3.zero;
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, prefabPath);
            Object.DestroyImmediate(go);
            return prefab;
        }

        static void SaveAsset(Object asset, string path)
        {
            if (AssetDatabase.LoadAssetAtPath<Object>(path) != null) AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(asset, path);
        }

        /// <summary>
        /// Every visible pixel becomes a block (front and back faces, plus sides where it borders empty space),
        /// coloured by sampling the middle of that pixel. Pivot at the bottom centre.
        /// </summary>
        static Mesh Extrude(Texture2D tex, float px, int depthPixels)
        {
            int w = tex.width, h = tex.height;
            var c = tex.GetPixels();
            bool Solid(int x, int y) => x >= 0 && y >= 0 && x < w && y < h && c[y * w + x].a > 0.5f;

            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            float d = depthPixels * px * 0.5f;
            Vector3 origin = new Vector3(-w * px * 0.5f, 0f, 0f);

            void Quad(Vector3 a, Vector3 b, Vector3 cc, Vector3 dd, Vector3 normal, Vector2 t)
            {
                int i = v.Count;
                v.Add(a); v.Add(b); v.Add(cc); v.Add(dd);
                for (int k = 0; k < 4; k++) { n.Add(normal); uv.Add(t); }
                tri.Add(i); tri.Add(i + 1); tri.Add(i + 2); tri.Add(i); tri.Add(i + 2); tri.Add(i + 3);
            }

            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                if (!Solid(x, y)) continue;
                var t = new Vector2((x + 0.5f) / w, (y + 0.5f) / h);
                Vector3 p0 = origin + new Vector3(x * px, y * px, 0f), p1 = p0 + new Vector3(px, 0f, 0f);
                Vector3 p2 = p0 + new Vector3(px, px, 0f), p3 = p0 + new Vector3(0f, px, 0f);
                Vector3 f = new Vector3(0f, 0f, -d), bk = new Vector3(0f, 0f, d);
                Quad(p0 + f, p3 + f, p2 + f, p1 + f, Vector3.back, t);          // front
                Quad(p1 + bk, p2 + bk, p3 + bk, p0 + bk, Vector3.forward, t);   // back
                if (!Solid(x - 1, y)) Quad(p0 + bk, p3 + bk, p3 + f, p0 + f, Vector3.left, t);
                if (!Solid(x + 1, y)) Quad(p1 + f, p2 + f, p2 + bk, p1 + bk, Vector3.right, t);
                if (!Solid(x, y - 1)) Quad(p0 + f, p1 + f, p1 + bk, p0 + bk, Vector3.down, t);
                if (!Solid(x, y + 1)) Quad(p3 + bk, p2 + bk, p2 + f, p3 + f, Vector3.up, t);
            }

            var mesh = new Mesh();
            if (v.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, uv); mesh.SetTriangles(tri, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        // ------------------------------------------------------------------ scattering it round the office

        /// <summary>
        /// Places `count` pieces of trash on the floor and desks of the room the bin is in: visible from the bin,
        /// not inside anything, and spread out. Returns the pickups.
        /// </summary>
        public static List<Pickup> Scatter(Transform bin, Transform office, Transform parent, int count, System.Text.StringBuilder report)
        {
            var prefabs = Prefabs();
            var placed = new List<Pickup>();
            if (prefabs.Count == 0) { report.AppendLine("No trash prefabs could be made"); return placed; }
            Physics.SyncTransforms();

            // The office floor.
            Bounds floor = default; bool any = false;
            foreach (var r in office.GetComponentsInChildren<Renderer>())
            {
                if (!r.name.Contains("Floor")) continue;
                if (!any) { floor = r.bounds; any = true; } else floor.Encapsulate(r.bounds);
            }
            if (!any) { report.AppendLine("No floor found under " + office.name); return placed; }
            float floorY = floor.max.y;
            Vector3 eye = bin.position + Vector3.up * 0.9f;

            var rng = new System.Random(System.Environment.TickCount);
            var order = new List<GameObject>(prefabs);   // a different kind of trash each time, in a random order
            for (int i = order.Count - 1; i > 0; i--) { int j = rng.Next(i + 1); (order[i], order[j]) = (order[j], order[i]); }
            var spots = new List<Vector3>();
            int onDesks = 0;
            for (int attempt = 0; attempt < 2000 && placed.Count < count; attempt++)
            {
                var prefab = order[placed.Count % order.Count];
                var size = prefab.GetComponent<MeshFilter>().sharedMesh.bounds.size;
                float x = Mathf.Lerp(floor.min.x + 0.4f, floor.max.x - 0.4f, (float)rng.NextDouble());
                float z = Mathf.Lerp(floor.min.z + 0.4f, floor.max.z - 0.4f, (float)rng.NextDouble());
                if (!DownHit(new Vector3(x, floorY + 1.9f, z), out var hit)) continue;
                if (hit.normal.y < 0.95f) continue;

                float up = hit.point.y - floorY;
                bool onFloor = Mathf.Abs(up) < 0.05f;
                bool onDesk = up > 0.55f && up < 1.1f && NameAbove(hit.collider.transform).Contains("desk");
                if (!onFloor && !onDesk) continue;
                if (onDesk && onDesks >= (count + 1) / 2) continue;       // about half on desks, the rest on the floor
                if (Vector3.Distance(hit.point, bin.position) < 1f) continue;
                bool crowded = false;
                foreach (var s in spots) if (Vector3.Distance(s, hit.point) < 1.2f) crowded = true;
                if (crowded) continue;

                // Not on top of a sticky note, keyboard, paper or anything else already lying there.
                bool cluttered = false;
                float r = Mathf.Max(size.x, size.z) * 0.5f + 0.12f;   // a flat slice just above the surface
                foreach (var c in Physics.OverlapBox(hit.point + Vector3.up * 0.03f, new Vector3(r, 0.025f, r), Quaternion.identity, ~0, QueryTriggerInteraction.Collide))
                    if (c != hit.collider && !Interactable.IsWrapper(c) && !c.transform.IsChildOf(parent)) { cluttered = true; break; }
                if (cluttered) continue;

                // Room for it, and you can see it from the bin (so it's in this room, out in the open).
                var yaw = Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f);
                var half = new Vector3(size.x * 0.5f + 0.02f, size.y * 0.5f, size.z * 0.5f + 0.02f);
                bool blocked = false;
                foreach (var c in Physics.OverlapBox(hit.point + Vector3.up * (half.y + 0.02f), half, yaw, ~0, QueryTriggerInteraction.Ignore))
                    if (!Interactable.IsWrapper(c)) { blocked = true; break; }
                if (blocked) continue;
                Vector3 target = hit.point + Vector3.up * 0.15f;
                bool hidden = false;
                foreach (var h in Physics.RaycastAll(eye, (target - eye).normalized, Vector3.Distance(eye, target), ~0, QueryTriggerInteraction.Ignore))
                    if (!Interactable.IsWrapper(h.collider) && !h.collider.transform.IsChildOf(bin) && h.collider != hit.collider) { hidden = true; break; }
                if (hidden) continue;

                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
                Undo.RegisterCreatedObjectUndo(go, "Place trash");
                go.transform.SetPositionAndRotation(hit.point + Vector3.up * 0.002f, yaw);
                var p = go.GetComponent<Pickup>();
                p.uniqueId = "trash " + (placed.Count + 1);
                placed.Add(p);
                spots.Add(hit.point);
                if (onDesk) onDesks++;
                report.AppendLine("   trash " + placed.Count + ": " + prefab.name + (onDesk ? " on a desk (" + hit.collider.name + ")" : " on the floor") + " at " + hit.point.ToString("F2"));
            }
            return placed;
        }

        /// <summary>Straight down onto the first real surface (ignoring the invisible boxes round furniture).</summary>
        static bool DownHit(Vector3 from, out RaycastHit hit)
        {
            var hits = Physics.RaycastAll(from, Vector3.down, 2.5f, ~0, QueryTriggerInteraction.Ignore);
            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            foreach (var h in hits)
                if (!Interactable.IsWrapper(h.collider)) { hit = h; return true; }
            hit = default;
            return false;
        }

        static string NameAbove(Transform t)
        {
            var s = "";
            for (int i = 0; i < 4 && t != null; i++, t = t.parent) s += t.name.ToLowerInvariant() + "/";
            return s;
        }
    }
}
