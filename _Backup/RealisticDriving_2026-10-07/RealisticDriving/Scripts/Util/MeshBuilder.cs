using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace RealisticDriving
{
    /// <summary>
    /// Small helper for assembling procedural meshes with multiple sub-meshes.
    /// </summary>
    public class MeshBuilder
    {
        public readonly List<Vector3> Vertices = new List<Vector3>();
        public readonly List<Vector3> Normals = new List<Vector3>();
        public readonly List<Vector2> UVs = new List<Vector2>();
        public readonly List<Color> Colors = new List<Color>();
        readonly List<List<int>> subMeshes = new List<List<int>>();

        public MeshBuilder(int subMeshCount = 1)
        {
            for (int i = 0; i < subMeshCount; i++) subMeshes.Add(new List<int>());
        }

        public int VertexCount => Vertices.Count;

        public int AddVertex(Vector3 position, Vector3 normal, Vector2 uv)
        {
            Vertices.Add(position);
            Normals.Add(normal);
            UVs.Add(uv);
            return Vertices.Count - 1;
        }

        public void AddTriangle(int subMesh, int a, int b, int c)
        {
            var list = subMeshes[subMesh];
            list.Add(a); list.Add(b); list.Add(c);
        }

        /// <summary>Adds a quad; vertices a,b,c,d must be clockwise when viewed from the visible side (Unity winding).</summary>
        public void AddQuad(int subMesh, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 uvA, Vector2 uvB, Vector2 uvC, Vector2 uvD)
        {
            Vector3 n = Vector3.Cross(b - a, d - a).normalized;
            int i0 = AddVertex(a, n, uvA);
            int i1 = AddVertex(b, n, uvB);
            int i2 = AddVertex(c, n, uvC);
            int i3 = AddVertex(d, n, uvD);
            AddTriangle(subMesh, i0, i1, i2);
            AddTriangle(subMesh, i0, i2, i3);
        }

        public void AddQuad(int subMesh, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            AddQuad(subMesh, a, b, c, d, new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0));
        }

        /// <summary>
        /// Adds an axis aligned box. If uvMetersPerUnit > 0, UVs are in world units divided by that value
        /// (so textures tile at a constant real-world scale regardless of box size).
        /// </summary>
        public void AddBox(int subMesh, Vector3 center, Vector3 size, float uvMetersPerUnit = 0f, bool skipBottom = false)
        {
            AddBox(subMesh, center, size, Quaternion.identity, uvMetersPerUnit, skipBottom);
        }

        public void AddBox(int subMesh, Vector3 center, Vector3 size, Quaternion rotation, float uvMetersPerUnit = 0f, bool skipBottom = false)
        {
            Vector3 h = size * 0.5f;
            Vector3[] c =
            {
                new Vector3(-h.x, -h.y, -h.z), new Vector3(h.x, -h.y, -h.z), new Vector3(h.x, h.y, -h.z), new Vector3(-h.x, h.y, -h.z),
                new Vector3(-h.x, -h.y, h.z), new Vector3(h.x, -h.y, h.z), new Vector3(h.x, h.y, h.z), new Vector3(-h.x, h.y, h.z)
            };
            for (int i = 0; i < 8; i++) c[i] = center + rotation * c[i];

            float u = uvMetersPerUnit > 0 ? 1f / uvMetersPerUnit : 0f;
            Vector2 S(float w, float hh) => u > 0 ? new Vector2(w * u, hh * u) : Vector2.one;

            // front (-z)
            Face(subMesh, c[0], c[3], c[2], c[1], S(size.x, size.y));
            // back (+z)
            Face(subMesh, c[5], c[6], c[7], c[4], S(size.x, size.y));
            // left (-x)
            Face(subMesh, c[4], c[7], c[3], c[0], S(size.z, size.y));
            // right (+x)
            Face(subMesh, c[1], c[2], c[6], c[5], S(size.z, size.y));
            // top
            Face(subMesh, c[3], c[7], c[6], c[2], S(size.x, size.z));
            if (!skipBottom)
                Face(subMesh, c[4], c[0], c[1], c[5], S(size.x, size.z));
        }

        void Face(int subMesh, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 uvMax)
        {
            AddQuad(subMesh, a, b, c, d, new Vector2(0, 0), new Vector2(0, uvMax.y), new Vector2(uvMax.x, uvMax.y), new Vector2(uvMax.x, 0));
        }

        /// <summary>Adds a cylinder along the local Y axis.</summary>
        public void AddCylinder(int subMesh, Vector3 baseCenter, float radius, float height, int segments, Quaternion rotation, bool caps = true, float radiusTop = -1f)
        {
            if (radiusTop < 0) radiusTop = radius;
            int start = Vertices.Count;
            for (int i = 0; i <= segments; i++)
            {
                float a = i / (float)segments * Mathf.PI * 2f;
                Vector3 dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                Vector3 slope = new Vector3(0, (radius - radiusTop) / Mathf.Max(0.0001f, height), 0);
                Vector3 n = rotation * (dir + slope).normalized;
                AddVertex(baseCenter + rotation * (dir * radius), n, new Vector2(i / (float)segments, 0));
                AddVertex(baseCenter + rotation * (dir * radiusTop + Vector3.up * height), n, new Vector2(i / (float)segments, 1));
            }
            for (int i = 0; i < segments; i++)
            {
                int a = start + i * 2;
                AddTriangle(subMesh, a, a + 1, a + 3);
                AddTriangle(subMesh, a, a + 3, a + 2);
            }
            if (!caps) return;
            Vector3 up = rotation * Vector3.up;
            int topCenter = AddVertex(baseCenter + up * height, up, new Vector2(0.5f, 0.5f));
            int botCenter = AddVertex(baseCenter, -up, new Vector2(0.5f, 0.5f));
            int ringTop = Vertices.Count;
            for (int i = 0; i <= segments; i++)
            {
                float a = i / (float)segments * Mathf.PI * 2f;
                Vector3 dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                Vector2 uv = new Vector2(dir.x * 0.5f + 0.5f, dir.z * 0.5f + 0.5f);
                AddVertex(baseCenter + rotation * (dir * radiusTop + Vector3.up * height), up, uv);
                AddVertex(baseCenter + rotation * (dir * radius), -up, uv);
            }
            for (int i = 0; i < segments; i++)
            {
                int a = ringTop + i * 2;
                AddTriangle(subMesh, topCenter, a + 2, a);
                AddTriangle(subMesh, botCenter, a + 1, a + 3);
            }
        }

        /// <summary>Adds a UV sphere (optionally squashed by scale).</summary>
        public void AddSphere(int subMesh, Vector3 center, Vector3 scale, int lon = 12, int lat = 8, float noise = 0f, int seed = 0)
        {
            int start = Vertices.Count;
            for (int y = 0; y <= lat; y++)
            {
                float v = y / (float)lat;
                float phi = v * Mathf.PI;
                for (int x = 0; x <= lon; x++)
                {
                    float u = x / (float)lon;
                    float theta = u * Mathf.PI * 2f;
                    Vector3 n = new Vector3(Mathf.Sin(phi) * Mathf.Cos(theta), Mathf.Cos(phi), Mathf.Sin(phi) * Mathf.Sin(theta));
                    float r = 1f;
                    if (noise > 0f)
                    {
                        int xi = x == lon ? 0 : x;
                        r += (Hash(xi * 73856093 ^ y * 19349663 ^ seed) - 0.5f) * 2f * noise;
                    }
                    Vector3 p = Vector3.Scale(n * r, scale);
                    AddVertex(center + p, Vector3.Scale(n, new Vector3(1f / scale.x, 1f / scale.y, 1f / scale.z)).normalized, new Vector2(u, v));
                }
            }
            int row = lon + 1;
            for (int y = 0; y < lat; y++)
            {
                for (int x = 0; x < lon; x++)
                {
                    int a = start + y * row + x;
                    AddTriangle(subMesh, a, a + 1, a + row + 1);
                    AddTriangle(subMesh, a, a + row + 1, a + row);
                }
            }
        }

        static float Hash(int n)
        {
            unchecked
            {
                n = (n << 13) ^ n;
                int m = (n * (n * n * 15731 + 789221) + 1376312589) & 0x7fffffff;
                return m / 2147483647f;
            }
        }

        public Mesh ToMesh(string name = "ProceduralMesh", bool recalcNormals = false, bool tangents = true)
        {
            var mesh = new Mesh { name = name };
            if (Vertices.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(Vertices);
            mesh.SetNormals(Normals);
            mesh.SetUVs(0, UVs);
            if (Colors.Count == Vertices.Count) mesh.SetColors(Colors);

            mesh.subMeshCount = subMeshes.Count;
            for (int i = 0; i < mesh.subMeshCount; i++) mesh.SetTriangles(subMeshes[i], i, false);

            if (recalcNormals) mesh.RecalculateNormals();
            if (tangents) mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }

        public bool SubMeshHasTriangles(int index) => index < subMeshes.Count && subMeshes[index].Count > 0;

        public int SubMeshCount => subMeshes.Count;
    }
}
