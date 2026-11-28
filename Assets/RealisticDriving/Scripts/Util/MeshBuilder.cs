using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace RealisticDriving
{
    /// <summary>
    /// Accumulates geometry for one mesh with several submeshes (one per material).
    /// Winding follows Unity's convention: clockwise when viewed from the front face.
    /// </summary>
    public sealed class MeshBuilder
    {
        public readonly List<Vector3> Vertices = new List<Vector3>(1024);
        public readonly List<Vector3> Normals = new List<Vector3>(1024);
        public readonly List<Vector2> UVs = new List<Vector2>(1024);
        public readonly List<Color32> Colors = new List<Color32>();
        readonly List<int>[] _tris;
        public bool UseColors;

        public MeshBuilder(int submeshCount = 1)
        {
            _tris = new List<int>[Mathf.Max(1, submeshCount)];
            for (int i = 0; i < _tris.Length; i++) _tris[i] = new List<int>(1024);
        }

        public int SubmeshCount { get { return _tris.Length; } }
        public int VertexCount { get { return Vertices.Count; } }
        public List<int> Triangles(int sub) { return _tris[sub]; }

        public int AddVertex(Vector3 p, Vector3 n, Vector2 uv)
        {
            Vertices.Add(p);
            Normals.Add(n);
            UVs.Add(uv);
            if (UseColors) Colors.Add(new Color32(255, 255, 255, 255));
            return Vertices.Count - 1;
        }

        public int AddVertex(Vector3 p, Vector3 n, Vector2 uv, Color32 c)
        {
            Vertices.Add(p);
            Normals.Add(n);
            UVs.Add(uv);
            if (UseColors) Colors.Add(c);
            return Vertices.Count - 1;
        }

        public void AddTriangle(int sub, int a, int b, int c)
        {
            var t = _tris[sub];
            t.Add(a); t.Add(b); t.Add(c);
        }

        /// <summary>Quad from four corners ordered clockwise as seen from the front.</summary>
        public void AddQuad(int sub, Vector3 a, Vector3 b, Vector3 c, Vector3 d,
                            Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud)
        {
            Vector3 n = Vector3.Cross(b - a, c - a);
            if (n.sqrMagnitude < 1e-12f) n = Vector3.Cross(c - a, d - a);
            n.Normalize();
            int i0 = AddVertex(a, n, ua), i1 = AddVertex(b, n, ub), i2 = AddVertex(c, n, uc), i3 = AddVertex(d, n, ud);
            AddTriangle(sub, i0, i1, i2);
            AddTriangle(sub, i0, i2, i3);
        }

        /// <summary>Quad with UVs derived from world-space size (meters * uvScale).</summary>
        public void AddQuad(int sub, Vector3 a, Vector3 b, Vector3 c, Vector3 d, float uvScale = 1f)
        {
            float w = Vector3.Distance(a, d) * uvScale, h = Vector3.Distance(a, b) * uvScale;
            AddQuad(sub, a, b, c, d, new Vector2(0, 0), new Vector2(0, h), new Vector2(w, h), new Vector2(w, 0));
        }

        /// <summary>Oriented box. uvScale maps meters to UV units on every face.</summary>
        public void AddBox(int sub, Vector3 center, Vector3 size, Quaternion rot, float uvScale = 1f, bool bottom = true)
        {
            Vector3 e = size * 0.5f;
            Vector3 X = rot * Vector3.right * e.x, Y = rot * Vector3.up * e.y, Z = rot * Vector3.forward * e.z;
            Vector3 c = center;
            // +Z face (front)
            AddQuad(sub, c + Z + X - Y, c + Z + X + Y, c + Z - X + Y, c + Z - X - Y, uvScale);
            // -Z face
            AddQuad(sub, c - Z - X - Y, c - Z - X + Y, c - Z + X + Y, c - Z + X - Y, uvScale);
            // +X face
            AddQuad(sub, c + X - Z - Y, c + X - Z + Y, c + X + Z + Y, c + X + Z - Y, uvScale);
            // -X face
            AddQuad(sub, c - X + Z - Y, c - X + Z + Y, c - X - Z + Y, c - X - Z - Y, uvScale);
            // +Y face
            AddQuad(sub, c + Y - X - Z, c + Y - X + Z, c + Y + X + Z, c + Y + X - Z, uvScale);
            if (bottom)
                AddQuad(sub, c - Y - X + Z, c - Y - X - Z, c - Y + X - Z, c - Y + X + Z, uvScale);
        }

        public void AddBox(int sub, Vector3 center, Vector3 size, float uvScale = 1f, bool bottom = true)
        {
            AddBox(sub, center, size, Quaternion.identity, uvScale, bottom);
        }

        /// <summary>Cylinder between points a and b with optional caps. Smooth sides.</summary>
        public void AddCylinder(int sub, Vector3 a, Vector3 b, float radiusA, float radiusB, int segments, bool capA, bool capB, float uvScale = 1f)
        {
            Vector3 axis = b - a;
            float len = axis.magnitude;
            if (len < 1e-6f) return;
            Vector3 dir = axis / len;
            Vector3 t1 = Vector3.Cross(dir, Mathf.Abs(dir.y) < 0.99f ? Vector3.up : Vector3.right).normalized;
            Vector3 t2 = Vector3.Cross(dir, t1);
            int baseIdx = Vertices.Count;
            float slope = (radiusA - radiusB) / len;
            for (int i = 0; i <= segments; i++)
            {
                float ang = i / (float)segments * Mathf.PI * 2f;
                Vector3 radial = t1 * Mathf.Cos(ang) + t2 * Mathf.Sin(ang);
                Vector3 n = (radial + dir * slope).normalized;
                float u = i / (float)segments * Mathf.PI * (radiusA + radiusB) * uvScale;
                AddVertex(a + radial * radiusA, n, new Vector2(u, 0));
                AddVertex(b + radial * radiusB, n, new Vector2(u, len * uvScale));
            }
            for (int i = 0; i < segments; i++)
            {
                int i0 = baseIdx + i * 2, i1 = i0 + 1, i2 = i0 + 3, i3 = i0 + 2;
                AddTriangle(sub, i0, i2, i1);
                AddTriangle(sub, i0, i3, i2);
            }
            if (capA) AddDisc(sub, a, -dir, t1, t2, radiusA, segments);
            if (capB) AddDisc(sub, b, dir, t1, t2, radiusB, segments);
        }

        public void AddDisc(int sub, Vector3 center, Vector3 normal, Vector3 t1, Vector3 t2, float radius, int segments)
        {
            int c = AddVertex(center, normal, new Vector2(0.5f, 0.5f));
            int first = Vertices.Count;
            for (int i = 0; i <= segments; i++)
            {
                float ang = i / (float)segments * Mathf.PI * 2f;
                Vector3 r = t1 * Mathf.Cos(ang) + t2 * Mathf.Sin(ang);
                AddVertex(center + r * radius, normal, new Vector2(0.5f + 0.5f * Mathf.Cos(ang), 0.5f + 0.5f * Mathf.Sin(ang)));
            }
            bool flip = Vector3.Dot(Vector3.Cross(t1, t2), normal) < 0f;
            for (int i = 0; i < segments; i++)
            {
                if (flip) AddTriangle(sub, c, first + i + 1, first + i);
                else AddTriangle(sub, c, first + i, first + i + 1);
            }
        }

        /// <summary>Low-poly sphere (UV sphere), useful for foliage and lamp globes.</summary>
        public void AddSphere(int sub, Vector3 center, Vector3 radii, int lon, int lat, float noise = 0f, int seed = 0)
        {
            var rnd = new FastRandom(seed);
            int baseIdx = Vertices.Count;
            for (int y = 0; y <= lat; y++)
            {
                float v = y / (float)lat;
                float phi = v * Mathf.PI;
                for (int x = 0; x <= lon; x++)
                {
                    float u = x / (float)lon;
                    float th = u * Mathf.PI * 2f;
                    Vector3 n = new Vector3(Mathf.Sin(phi) * Mathf.Cos(th), Mathf.Cos(phi), Mathf.Sin(phi) * Mathf.Sin(th));
                    float k = 1f + (noise > 0f && x < lon && y > 0 && y < lat ? rnd.NextSigned() * noise : 0f);
                    AddVertex(center + Vector3.Scale(n, radii) * k, n, new Vector2(u, 1f - v));
                }
            }
            for (int y = 0; y < lat; y++)
                for (int x = 0; x < lon; x++)
                {
                    int i0 = baseIdx + y * (lon + 1) + x, i1 = i0 + 1, i2 = i0 + lon + 1, i3 = i2 + 1;
                    AddTriangle(sub, i0, i1, i3);
                    AddTriangle(sub, i0, i3, i2);
                }
        }

        /// <summary>Appends another builder's geometry transformed by a matrix, remapping submeshes.</summary>
        public void Append(MeshBuilder other, Matrix4x4 m, int[] submeshMap = null)
        {
            int offset = Vertices.Count;
            Matrix4x4 nm = m.inverse.transpose;
            for (int i = 0; i < other.Vertices.Count; i++)
            {
                Vertices.Add(m.MultiplyPoint3x4(other.Vertices[i]));
                Normals.Add(nm.MultiplyVector(other.Normals[i]).normalized);
                UVs.Add(other.UVs[i]);
                if (UseColors) Colors.Add(other.UseColors && i < other.Colors.Count ? other.Colors[i] : new Color32(255, 255, 255, 255));
            }
            bool mirrored = m.determinant < 0f;
            for (int s = 0; s < other.SubmeshCount; s++)
            {
                int target = submeshMap != null ? submeshMap[s] : s;
                if (target < 0 || target >= _tris.Length) continue;
                var src = other._tris[s];
                for (int i = 0; i < src.Count; i += 3)
                {
                    if (mirrored) AddTriangle(target, src[i] + offset, src[i + 2] + offset, src[i + 1] + offset);
                    else AddTriangle(target, src[i] + offset, src[i + 1] + offset, src[i + 2] + offset);
                }
            }
        }

        public void Append(Mesh mesh, Matrix4x4 m, int targetSub)
        {
            var mb = FromMesh(mesh);
            var map = new int[mb.SubmeshCount];
            for (int i = 0; i < map.Length; i++) map[i] = targetSub;
            Append(mb, m, map);
        }

        public static MeshBuilder FromMesh(Mesh mesh)
        {
            var mb = new MeshBuilder(mesh.subMeshCount);
            mb.Vertices.AddRange(mesh.vertices);
            mb.Normals.AddRange(mesh.normals);
            var uv = mesh.uv;
            if (uv == null || uv.Length != mesh.vertexCount) uv = new Vector2[mesh.vertexCount];
            mb.UVs.AddRange(uv);
            for (int s = 0; s < mesh.subMeshCount; s++) mb._tris[s].AddRange(mesh.GetTriangles(s));
            return mb;
        }

        public bool IsEmpty
        {
            get
            {
                for (int i = 0; i < _tris.Length; i++) if (_tris[i].Count > 0) return false;
                return true;
            }
        }

        /// <summary>
        /// Builds the Unity mesh. When smoothingAngle is positive, normals are recomputed so that
        /// faces meeting at less than that angle are smoothed even across duplicated vertices.
        /// </summary>
        public Mesh ToMesh(string name, float smoothingAngle = -1f, bool tangents = true)
        {
            var mesh = new Mesh { name = name };
            if (Vertices.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(Vertices);
            mesh.SetUVs(0, UVs);
            if (UseColors && Colors.Count == Vertices.Count) mesh.SetColors(Colors);
            mesh.subMeshCount = _tris.Length;
            for (int i = 0; i < _tris.Length; i++) mesh.SetTriangles(_tris[i], i, false);
            if (smoothingAngle > 0f) mesh.SetNormals(ComputeSmoothNormals(smoothingAngle));
            else mesh.SetNormals(Normals);
            mesh.RecalculateBounds();
            if (tangents) mesh.RecalculateTangents();
            return mesh;
        }

        Vector3[] ComputeSmoothNormals(float angle)
        {
            int vCount = Vertices.Count;
            float cosT = Mathf.Cos(angle * Mathf.Deg2Rad);
            int triCount = 0;
            for (int s = 0; s < _tris.Length; s++) triCount += _tris[s].Count / 3;
            var faceN = new Vector3[triCount];
            var faceUnit = new Vector3[triCount];
            var corners = new int[triCount * 3];
            int t = 0;
            for (int s = 0; s < _tris.Length; s++)
            {
                var list = _tris[s];
                for (int i = 0; i < list.Count; i += 3, t++)
                {
                    int a = list[i], b = list[i + 1], c = list[i + 2];
                    corners[t * 3] = a; corners[t * 3 + 1] = b; corners[t * 3 + 2] = c;
                    Vector3 n = Vector3.Cross(Vertices[b] - Vertices[a], Vertices[c] - Vertices[a]);
                    faceN[t] = n;
                    float mag = n.magnitude;
                    faceUnit[t] = mag > 1e-12f ? n / mag : Vector3.zero;
                }
            }
            // Group triangle corners by quantized position.
            var groups = new Dictionary<long, List<int>>(vCount);
            for (int c = 0; c < corners.Length; c++)
            {
                long key = PosKey(Vertices[corners[c]]);
                List<int> g;
                if (!groups.TryGetValue(key, out g)) { g = new List<int>(6); groups[key] = g; }
                g.Add(c);
            }
            var result = new Vector3[vCount];
            foreach (var kv in groups)
            {
                var g = kv.Value;
                for (int i = 0; i < g.Count; i++)
                {
                    int ci = g[i];
                    int ti = ci / 3;
                    if (faceUnit[ti] == Vector3.zero) continue;
                    Vector3 sum = Vector3.zero;
                    for (int j = 0; j < g.Count; j++)
                    {
                        int tj = g[j] / 3;
                        if (faceUnit[tj] == Vector3.zero) continue;
                        if (Vector3.Dot(faceUnit[ti], faceUnit[tj]) >= cosT) sum += faceN[tj];
                    }
                    result[corners[ci]] += sum;
                }
            }
            for (int i = 0; i < vCount; i++)
            {
                if (result[i].sqrMagnitude > 1e-20f) result[i].Normalize();
                else result[i] = Normals[i].sqrMagnitude > 0.5f ? Normals[i] : Vector3.up;
            }
            return result;
        }

        static long PosKey(Vector3 p)
        {
            long x = (long)Mathf.Round(p.x * 2000f) & 0x1FFFFF;
            long y = (long)Mathf.Round(p.y * 2000f) & 0x1FFFFF;
            long z = (long)Mathf.Round(p.z * 2000f) & 0x1FFFFF;
            return (x << 42) | (y << 21) | z;
        }
    }

    /// <summary>Ray vs triangle-soup intersection used to place parts on procedural body surfaces.</summary>
    public static class MeshRaycaster
    {
        public static bool Raycast(List<Vector3> verts, List<int> tris, Ray ray, float maxDist, out float dist, out Vector3 normal)
        {
            dist = maxDist;
            normal = Vector3.zero;
            bool hit = false;
            for (int i = 0; i < tris.Count; i += 3)
            {
                Vector3 a = verts[tris[i]], b = verts[tris[i + 1]], c = verts[tris[i + 2]];
                Vector3 e1 = b - a, e2 = c - a;
                Vector3 p = Vector3.Cross(ray.direction, e2);
                float det = Vector3.Dot(e1, p);
                if (Mathf.Abs(det) < 1e-9f) continue;
                float inv = 1f / det;
                Vector3 s = ray.origin - a;
                float u = Vector3.Dot(s, p) * inv;
                if (u < 0f || u > 1f) continue;
                Vector3 q = Vector3.Cross(s, e1);
                float v = Vector3.Dot(ray.direction, q) * inv;
                if (v < 0f || u + v > 1f) continue;
                float t = Vector3.Dot(e2, q) * inv;
                if (t > 1e-5f && t < dist)
                {
                    dist = t;
                    normal = Vector3.Cross(e1, e2).normalized;
                    hit = true;
                }
            }
            if (hit && Vector3.Dot(normal, ray.direction) > 0f) normal = -normal;
            return hit;
        }
    }
}
