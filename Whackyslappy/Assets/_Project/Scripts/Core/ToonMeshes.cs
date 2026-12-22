using System.Collections.Generic;
using UnityEngine;

namespace WhackySlappy.Core
{
    /// <summary>
    /// Rounded shapes that replace Unity's plain primitives. Each one fits the
    /// primitive it replaces, so scales, joints and colliders stay the same.
    /// </summary>
    public static class ToonMeshes
    {
        private static readonly Dictionary<string, Mesh> s_cache = new Dictionary<string, Mesh>();

        /// <summary>Pear-shaped torso in capsule space (radius 0.5, y -1..1).</summary>
        public static Mesh Torso()
        {
            return Lathe("Torso", 28, new[]
            {
                new Vector2(0.00f, -1.00f), new Vector2(0.24f, -0.98f), new Vector2(0.42f, -0.86f),
                new Vector2(0.52f, -0.62f), new Vector2(0.55f, -0.34f), new Vector2(0.52f, -0.04f),
                new Vector2(0.47f, 0.28f), new Vector2(0.44f, 0.56f), new Vector2(0.38f, 0.78f),
                new Vector2(0.24f, 0.94f), new Vector2(0.00f, 1.00f)
            });
        }

        /// <summary>Arm or leg in capsule space, slimmer at the top end.</summary>
        public static Mesh Limb()
        {
            return Lathe("Limb", 18, new[]
            {
                new Vector2(0.00f, -1.00f), new Vector2(0.27f, -0.95f), new Vector2(0.45f, -0.78f),
                new Vector2(0.50f, -0.50f), new Vector2(0.46f, 0.00f), new Vector2(0.42f, 0.50f),
                new Vector2(0.36f, 0.80f), new Vector2(0.20f, 0.96f), new Vector2(0.00f, 1.00f)
            });
        }

        /// <summary>Head in sphere space (radius 0.5) with soft jowls.</summary>
        public static Mesh Head()
        {
            var p = new Vector2[17];
            for (int i = 0; i < p.Length; i++)
            {
                float a = Mathf.PI * i / (p.Length - 1);
                float y = -Mathf.Cos(a) * 0.5f;
                float jowl = 1f + 0.07f * Mathf.Exp(-(y + 0.20f) * (y + 0.20f) / 0.03f);
                p[i] = new Vector2(Mathf.Sin(a) * 0.5f * jowl, y);
            }
            return Lathe("Head", 32, p);
        }

        /// <summary>Smooth ball (radius 0.5) for noses, eyes, hair and gloves.</summary>
        public static Mesh Ball()
        {
            var p = new Vector2[13];
            for (int i = 0; i < p.Length; i++)
            {
                float a = Mathf.PI * i / (p.Length - 1);
                p[i] = new Vector2(Mathf.Sin(a) * 0.5f, -Mathf.Cos(a) * 0.5f);
            }
            return Lathe("Ball", 24, p);
        }

        /// <summary>Chunky sneaker upper: a ball with a flat bottom.</summary>
        public static Mesh Shoe()
        {
            return Lathe("Shoe", 24, new[]
            {
                new Vector2(0.00f, -0.50f), new Vector2(0.44f, -0.50f), new Vector2(0.50f, -0.42f),
                new Vector2(0.50f, -0.24f), new Vector2(0.45f, -0.18f), new Vector2(0.43f, 0.06f),
                new Vector2(0.34f, 0.32f), new Vector2(0.18f, 0.46f), new Vector2(0.00f, 0.50f)
            });
        }

        /// <summary>Tree trunk in cylinder space (y -1..1) with flared roots.</summary>
        public static Mesh Trunk()
        {
            return Lathe("Trunk", 14, new[]
            {
                new Vector2(0.95f, -1.00f), new Vector2(0.66f, -0.80f), new Vector2(0.50f, -0.50f),
                new Vector2(0.42f, 0.00f), new Vector2(0.40f, 0.60f), new Vector2(0.46f, 1.00f),
                new Vector2(0.00f, 1.02f)
            });
        }

        /// <summary>Cone with a rounded tip (radius 0.5, y 0..1), for hair and roofs.</summary>
        public static Mesh Spike()
        {
            return Lathe("Spike", 14, new[]
            {
                new Vector2(0.00f, 0.00f), new Vector2(0.46f, 0.02f), new Vector2(0.50f, 0.12f),
                new Vector2(0.36f, 0.45f), new Vector2(0.17f, 0.82f), new Vector2(0.08f, 0.96f),
                new Vector2(0.00f, 1.00f)
            });
        }

        /// <summary>Flat-shaded boulder (radius about 0.5). Three variants.</summary>
        public static Mesh Rock(int variant)
        {
            string key = "Rock" + variant;
            if (s_cache.TryGetValue(key, out Mesh cached) && cached != null)
                return cached;
            Mesh ball = Lathe("RockBase", 9, new[]
            {
                new Vector2(0f, -0.42f), new Vector2(0.40f, -0.36f), new Vector2(0.52f, -0.08f),
                new Vector2(0.44f, 0.24f), new Vector2(0.24f, 0.44f), new Vector2(0f, 0.48f)
            });
            Vector3[] src = ball.vertices;
            int[] tri = ball.triangles;
            var verts = new Vector3[tri.Length];
            var idx = new int[tri.Length];
            for (int i = 0; i < tri.Length; i++)
            {
                Vector3 p = src[tri[i]];
                // Same position in, same offset out: the faces stay closed.
                float n = Mathf.PerlinNoise(p.x * 3.1f + variant * 9.7f + 20f, p.y * 3.3f + p.z * 2.9f + 20f);
                verts[i] = p * (0.78f + n * 0.44f);
                idx[i] = i;
            }
            var mesh = new Mesh { name = key, vertices = verts, uv = new Vector2[verts.Length], triangles = idx };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            s_cache[key] = mesh;
            return mesh;
        }

        /// <summary>One coloured piece of a merged mesh.</summary>
        public struct Piece
        {
            public Mesh Mesh;
            public Matrix4x4 Place;
            public Color Color, Trim;
            public float TrimHeight;
        }

        /// <summary>
        /// Merges pieces into one mesh and stores their colours per vertex,
        /// so a many-part head or shoe costs a single draw call.
        /// </summary>
        public static Mesh Merge(string name, List<Piece> pieces)
        {
            var verts = new List<Vector3>();
            var normals = new List<Vector3>();
            var colors = new List<Color>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            foreach (Piece piece in pieces)
            {
                int start = verts.Count;
                Vector3[] v = piece.Mesh.vertices, n = piece.Mesh.normals;
                Vector2[] uv = piece.Mesh.uv;
                Matrix4x4 turn = piece.Place.inverse.transpose;
                Color main = piece.Color.linear, trim = piece.Trim.linear;
                for (int i = 0; i < v.Length; i++)
                {
                    verts.Add(piece.Place.MultiplyPoint3x4(v[i]));
                    normals.Add(turn.MultiplyVector(n[i]).normalized);
                    colors.Add(uv[i].y < piece.TrimHeight ? trim : main);
                    uvs.Add(uv[i]);
                }
                foreach (int t in piece.Mesh.triangles)
                    tris.Add(start + t);
            }
            var mesh = new Mesh { name = name };
            mesh.SetVertices(verts);
            mesh.SetNormals(normals);
            mesh.SetColors(colors);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>Melts a child part into its parent's mesh and removes the child.</summary>
        public static void Absorb(GameObject host, GameObject part)
        {
            var hostFilter = host.GetComponent<MeshFilter>();
            var hostDraw = host.GetComponent<MeshRenderer>();
            var draw = part.GetComponent<MeshRenderer>();
            if (hostFilter == null || hostDraw == null || draw == null
                || hostDraw.sharedMaterial == null || draw.sharedMaterial == null)
                return;
            Material a = hostDraw.sharedMaterial, b = draw.sharedMaterial;
            bool trim = b.HasProperty("_TrimHeight");
            var pieces = new List<Piece>
            {
                new Piece { Mesh = hostFilter.sharedMesh, Place = Matrix4x4.identity, Color = a.color },
                new Piece
                {
                    Mesh = part.GetComponent<MeshFilter>().sharedMesh,
                    Place = host.transform.worldToLocalMatrix * part.transform.localToWorldMatrix,
                    Color = b.color,
                    Trim = trim ? b.GetColor("_TrimColor") : Color.white,
                    TrimHeight = trim ? b.GetFloat("_TrimHeight") : 0f
                }
            };
            hostFilter.mesh = Merge(host.name, pieces);
            hostDraw.sharedMaterial = new Material(a) { color = Color.white };
            Object.DestroyImmediate(part);
        }

        /// <summary>Swaps the mesh of a primitive that was just created.</summary>
        public static void Swap(GameObject go, Mesh mesh)
        {
            var filter = go != null ? go.GetComponent<MeshFilter>() : null;
            if (filter != null && mesh != null)
                filter.sharedMesh = mesh;
        }

        /// <summary>Spins a profile (x = radius, y = height) around the Y axis.</summary>
        private static Mesh Lathe(string key, int sides, Vector2[] profile)
        {
            if (s_cache.TryGetValue(key, out Mesh cached) && cached != null)
                return cached;
            int rows = profile.Length, cols = sides + 1;
            var verts = new Vector3[rows * cols];
            var normals = new Vector3[rows * cols];
            var uv = new Vector2[rows * cols];
            float y0 = profile[0].y, y1 = profile[rows - 1].y;
            for (int r = 0; r < rows; r++)
            {
                Vector2 a = profile[Mathf.Max(0, r - 1)], b = profile[Mathf.Min(rows - 1, r + 1)];
                Vector2 tangent = (b - a).normalized;
                var slope = new Vector2(tangent.y, -tangent.x);
                if (profile[r].x < 0.0001f)
                    slope = new Vector2(0f, r == 0 ? -1f : 1f);
                for (int c = 0; c < cols; c++)
                {
                    float ang = c * Mathf.PI * 2f / sides;
                    float cs = Mathf.Cos(ang), sn = Mathf.Sin(ang);
                    int i = r * cols + c;
                    verts[i] = new Vector3(cs * profile[r].x, profile[r].y, sn * profile[r].x);
                    normals[i] = new Vector3(cs * slope.x, slope.y, sn * slope.x).normalized;
                    uv[i] = new Vector2(c / (float)sides, (profile[r].y - y0) / (y1 - y0));
                }
            }
            var tris = new int[(rows - 1) * sides * 6];
            int t = 0;
            for (int r = 0; r < rows - 1; r++)
            {
                for (int c = 0; c < sides; c++)
                {
                    int i = r * cols + c;
                    tris[t++] = i; tris[t++] = i + cols; tris[t++] = i + 1;
                    tris[t++] = i + 1; tris[t++] = i + cols; tris[t++] = i + cols + 1;
                }
            }
            var mesh = new Mesh { name = "Toon" + key, vertices = verts, normals = normals, uv = uv, triangles = tris };
            mesh.RecalculateBounds();
            s_cache[key] = mesh;
            return mesh;
        }
    }
}
