using System.Collections.Generic;
using UnityEngine;

namespace FindTheExit
{
    /// <summary>
    /// Builds box-shaped pieces of an existing box wall whose texture continues the wall's own mapping
    /// face by face, so a new piece (a doorway cut, a filler, a secret panel) looks exactly like the wall.
    /// Used by the editor tools and at runtime.
    /// </summary>
    public static class WallMesh
    {
        /// <summary>A box mesh for [min,max] (in the source mesh's space) that continues the source box's UVs.</summary>
        public static Mesh SubBox(Mesh source, Vector3 min, Vector3 max)
        {
            var sv = source.vertices; var sn = source.normals; var su = source.uv;
            var verts = new List<Vector3>(); var norms = new List<Vector3>(); var uvs = new List<Vector2>(); var tris = new List<int>();
            Vector3 c = (min + max) * 0.5f, h = (max - min) * 0.5f;
            Vector3[] axes = { Vector3.right, Vector3.up, Vector3.forward };

            for (int a = 0; a < 3; a++)
            for (int s = -1; s <= 1; s += 2)
            {
                Vector3 n = axes[a] * s;
                int i1 = (a + 1) % 3, i2 = (a + 2) % 3;
                var map = FaceUvMap(sv, sn, su, n, i1, i2);
                int start = verts.Count;
                Vector2[] corners = { new Vector2(-1, -1), new Vector2(1, -1), new Vector2(1, 1), new Vector2(-1, 1) };
                foreach (var k in corners)
                {
                    Vector3 p = c;
                    p[a] += s * h[a];
                    p[i1] += k.x * h[i1];
                    p[i2] += k.y * h[i2];
                    verts.Add(p);
                    norms.Add(n);
                    uvs.Add(map(p[i1], p[i2]));
                }
                int[] order = { 0, 1, 2, 0, 2, 3 };
                Vector3 cross = Vector3.Cross(verts[start + 1] - verts[start], verts[start + 2] - verts[start]);
                if (Vector3.Dot(cross, n) < 0) order = new[] { 0, 2, 1, 0, 3, 2 };
                foreach (int o in order) tris.Add(start + o);
            }
            var mesh = new Mesh { name = "WallPiece" };
            mesh.SetVertices(verts); mesh.SetNormals(norms); mesh.SetUVs(0, uvs); mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds(); mesh.RecalculateTangents();
            return mesh;
        }

        /// <summary>Solves the affine UV mapping uv = o + p*du + q*dv for the source face with normal n.</summary>
        static System.Func<float, float, Vector2> FaceUvMap(Vector3[] sv, Vector3[] sn, Vector2[] su, Vector3 n, int i1, int i2)
        {
            var idx = new List<int>();
            for (int i = 0; i < sv.Length && idx.Count < 4; i++)
                if (sn != null && sn.Length == sv.Length && Vector3.Dot(sn[i], n) > 0.9f) idx.Add(i);
            if (idx.Count < 3 || su == null || su.Length != sv.Length) return (p, q) => new Vector2(p, q);

            // Pick three corners that span the face.
            int A = idx[0], B = -1, C = -1;
            for (int i = 1; i < idx.Count; i++)
            {
                if (B < 0 && Mathf.Abs(sv[idx[i]][i1] - sv[A][i1]) > 1e-5f && Mathf.Abs(sv[idx[i]][i2] - sv[A][i2]) < 1e-5f) B = idx[i];
                if (C < 0 && Mathf.Abs(sv[idx[i]][i2] - sv[A][i2]) > 1e-5f && Mathf.Abs(sv[idx[i]][i1] - sv[A][i1]) < 1e-5f) C = idx[i];
            }
            if (B < 0 || C < 0) return (p, q) => new Vector2(p, q);
            float pA = sv[A][i1], qA = sv[A][i2];
            Vector2 du = (su[B] - su[A]) / (sv[B][i1] - pA);
            Vector2 dv = (su[C] - su[A]) / (sv[C][i2] - qA);
            Vector2 uA = su[A];
            return (p, q) => uA + du * (p - pA) + dv * (q - qA);
        }

        /// <summary>
        /// A new box (world-space min/max, axis-aligned) that continues the texture of a neighbouring box wall.
        /// It's parented next to the neighbour with the same transform, and gets a matching renderer and collider.
        /// </summary>
        public static GameObject BoxFromNeighbour(MeshFilter neighbour, string name, Vector3 worldMin, Vector3 worldMax)
        {
            var t = neighbour.transform;
            var go = new GameObject(name);
            go.transform.SetParent(t.parent, false);
            go.transform.localPosition = t.localPosition;
            go.transform.localRotation = t.localRotation;
            go.transform.localScale = t.localScale;
            go.layer = neighbour.gameObject.layer;
            var a = t.InverseTransformPoint(worldMin);
            var b = t.InverseTransformPoint(worldMax);
            var mn = Vector3.Min(a, b); var mx = Vector3.Max(a, b);
            var src = neighbour.sharedMesh;
            go.AddComponent<MeshFilter>().sharedMesh = src != null && src.isReadable ? SubBox(src, mn, mx) : PlainBox(mn, mx);
            var from = neighbour.GetComponent<MeshRenderer>();
            var to = go.AddComponent<MeshRenderer>();
            if (from != null)
            {
                to.sharedMaterials = from.sharedMaterials;
                to.shadowCastingMode = from.shadowCastingMode;
                to.receiveShadows = from.receiveShadows;
            }
            var bc = go.AddComponent<BoxCollider>();
            bc.center = (mn + mx) * 0.5f;
            bc.size = mx - mn;
            return go;
        }

        static Mesh PlainBox(Vector3 min, Vector3 max)
        {
            var src = new Mesh();
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var m = cube.GetComponent<MeshFilter>().sharedMesh;
            src.vertices = m.vertices; src.normals = m.normals; src.uv = m.uv; src.triangles = m.triangles;
            if (Application.isPlaying) Object.Destroy(cube); else Object.DestroyImmediate(cube);
            return SubBox(src, min, max);
        }
    }
}
