using System.Collections.Generic;
using UnityEngine;

namespace RealisticDriving
{
    /// <summary>
    /// Generates a wheel (tyre, rim, brake disc) around the local X axis plus a separate brake caliper.
    /// The outboard face of the rim points to +X.
    /// </summary>
    public static class WheelMeshGenerator
    {
        static Material tyreMat, discMat, hubMat;
        static readonly Dictionary<string, Mesh> cache = new Dictionary<string, Mesh>();

        public static Material TyreMaterial
        {
            get
            {
                if (tyreMat == null) tyreMat = MaterialLibrary.Lit("Tyre", new Color(0.028f, 0.028f, 0.03f), 0.28f);
                return tyreMat;
            }
        }

        static void Ensure()
        {
            if (discMat != null) return;
            discMat = MaterialLibrary.Lit("BrakeDisc", new Color(0.32f, 0.32f, 0.33f), 0.55f, 0.9f);
            hubMat = MaterialLibrary.Lit("Hub", new Color(0.7f, 0.7f, 0.72f), 0.85f, 1f);
            _ = TyreMaterial;
        }

        /// <summary>Revolves a (x = axial, y = radial) profile around the X axis.</summary>
        static void Lathe(MeshBuilder mb, int sub, Vector2[] profile, int segments)
        {
            int start = mb.VertexCount;
            int pc = profile.Length;
            for (int i = 0; i <= segments; i++)
            {
                float a = i / (float)segments * Mathf.PI * 2f;
                float ca = Mathf.Cos(a), sa = Mathf.Sin(a);
                for (int j = 0; j < pc; j++)
                {
                    Vector2 prev = profile[Mathf.Max(0, j - 1)], next = profile[Mathf.Min(pc - 1, j + 1)];
                    Vector2 t = (next - prev).normalized;
                    Vector2 n2 = new Vector2(-t.y, t.x);
                    Vector2 p = profile[j];
                    mb.AddVertex(new Vector3(p.x, p.y * ca, p.y * sa), new Vector3(n2.x, n2.y * ca, n2.y * sa), new Vector2(i / (float)segments * 8f, j / (float)(pc - 1)));
                }
            }
            for (int i = 0; i < segments; i++)
                for (int j = 0; j < pc - 1; j++)
                {
                    int a = start + i * pc + j;
                    int b = a + 1, d = a + pc, c = d + 1;
                    mb.AddTriangle(sub, a, d, c);
                    mb.AddTriangle(sub, a, c, b);
                }
        }

        /// <summary>Builds the rotating wheel object; returns the root (spins about local X).</summary>
        public static GameObject Build(Transform parent, string name, float radius, float width, float rimRadius, int rimStyle, Material rimMat, bool leftSide)
        {
            Ensure();
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);

            var visual = new GameObject("Mesh");
            visual.transform.SetParent(root.transform, false);
            if (leftSide) visual.transform.localRotation = Quaternion.Euler(0, 180f, 0);

            string key = radius.ToString("F3") + "_" + width.ToString("F3") + "_" + rimRadius.ToString("F3") + "_" + rimStyle;
            if (!cache.TryGetValue(key, out var mesh) || mesh == null)
            {
                mesh = BuildMesh(radius, width, rimRadius, rimStyle);
                cache[key] = mesh;
            }
            visual.AddComponent<MeshFilter>().sharedMesh = mesh;
            visual.AddComponent<MeshRenderer>().sharedMaterials = new[] { TyreMaterial, rimMat, discMat, hubMat };
            return root;
        }

        static Mesh BuildMesh(float R, float w, float rimR, int style)
        {
            var mb = new MeshBuilder(4);
            float hw = w * 0.5f;
            float side = R - rimR;

            // --- tyre: sidewalls, shoulders and tread with 3 circumferential grooves
            var tp = new List<Vector2>
            {
                new Vector2(-hw * 0.86f, rimR - 0.005f),
                new Vector2(-hw * 0.95f, rimR + side * 0.2f),
                new Vector2(-hw * 1.0f, rimR + side * 0.55f),
                new Vector2(-hw * 0.97f, R - side * 0.12f),
                new Vector2(-hw * 0.88f, R - 0.006f),
                new Vector2(-hw * 0.78f, R)
            };
            float groove = 0.009f, gw = 0.008f;
            foreach (float gx in new[] { -0.42f, 0f, 0.42f })
            {
                float x = gx * hw;
                tp.Add(new Vector2(x - gw, R));
                tp.Add(new Vector2(x - gw * 0.6f, R - groove));
                tp.Add(new Vector2(x + gw * 0.6f, R - groove));
                tp.Add(new Vector2(x + gw, R));
            }
            tp.Add(new Vector2(hw * 0.78f, R));
            tp.Add(new Vector2(hw * 0.88f, R - 0.006f));
            tp.Add(new Vector2(hw * 0.97f, R - side * 0.12f));
            tp.Add(new Vector2(hw * 1.0f, rimR + side * 0.55f));
            tp.Add(new Vector2(hw * 0.95f, rimR + side * 0.2f));
            tp.Add(new Vector2(hw * 0.86f, rimR - 0.005f));
            Lathe(mb, 0, tp.ToArray(), 64);

            // --- rim: outer lip, barrel (seen from inside)
            float face = hw * 0.55f;
            var rp = new[]
            {
                new Vector2(-hw * 0.88f, rimR + 0.01f),
                new Vector2(-hw * 0.88f, rimR - 0.01f),
                new Vector2(hw * 0.75f, rimR - 0.012f),
                new Vector2(hw * 0.86f, rimR - 0.004f),
                new Vector2(hw * 0.9f, rimR + 0.012f),
                new Vector2(hw * 0.93f, rimR + 0.004f),
                new Vector2(hw * 0.92f, rimR - 0.022f),
            };
            Lathe(mb, 1, rp, 48);
            // inner barrel facing inward (so the inside of the rim is visible through the spokes)
            var barrel = new[] { new Vector2(hw * 0.8f, rimR - 0.02f), new Vector2(-hw * 0.85f, rimR - 0.02f) };
            Lathe(mb, 1, barrel, 48);

            // --- spokes
            float hubR = Mathf.Max(0.06f, rimR * 0.25f);
            float spokeLen = rimR - 0.02f - hubR;
            int count = style == 1 ? 10 : style == 3 ? 10 : 5;
            for (int i = 0; i < count; i++)
            {
                float ang = i / (float)count * 360f;
                Quaternion rot = Quaternion.Euler(ang, 0, 0);
                float mid = hubR + spokeLen * 0.5f;
                if (style == 2)
                {
                    // Y-spoke: a trunk splitting into two arms
                    mb.AddBox(1, rot * new Vector3(face, hubR + spokeLen * 0.25f, 0), new Vector3(0.035f, spokeLen * 0.5f, 0.05f), rot);
                    foreach (float split in new[] { -11f, 11f })
                    {
                        Quaternion r2 = Quaternion.Euler(ang + split, 0, 0);
                        mb.AddBox(1, r2 * new Vector3(face - 0.008f, hubR + spokeLen * 0.72f, 0), new Vector3(0.03f, spokeLen * 0.55f, 0.026f), r2);
                    }
                }
                else
                {
                    float width = style == 0 ? 0.062f : 0.03f;
                    float taper = style == 0 ? 0.004f : 0f;
                    mb.AddBox(1, rot * new Vector3(face - Mathf.Lerp(0.02f, 0f, 0.5f), mid, 0), new Vector3(0.04f, spokeLen, width - taper), rot * Quaternion.Euler(0, 0, 0));
                }
            }
            // hub face
            mb.AddCylinder(1, new Vector3(face - 0.03f, 0, 0), hubR, 0.05f, 24, Quaternion.Euler(0, 0, -90f));
            if (style == 3)
                mb.AddCylinder(3, new Vector3(face + 0.02f, 0, 0), 0.045f, 0.035f, 6, Quaternion.Euler(0, 0, -90f));
            else
                for (int i = 0; i < 5; i++)
                {
                    float a = i / 5f * Mathf.PI * 2f;
                    mb.AddCylinder(3, new Vector3(face + 0.02f, Mathf.Cos(a) * hubR * 0.6f, Mathf.Sin(a) * hubR * 0.6f), 0.01f, 0.012f, 6, Quaternion.Euler(0, 0, -90f));
                }

            // --- brake disc + hat
            float discR = rimR - 0.035f;
            mb.AddCylinder(2, new Vector3(-hw * 0.2f, 0, 0), discR, 0.032f, 40, Quaternion.Euler(0, 0, -90f));
            mb.AddCylinder(3, new Vector3(-hw * 0.2f + 0.032f, 0, 0), hubR * 1.2f, face - 0.03f - (-hw * 0.2f + 0.032f), 20, Quaternion.Euler(0, 0, -90f));

            return mb.ToMesh("Wheel");
        }

        /// <summary>Caliper object that follows steering but does not spin.</summary>
        public static GameObject BuildCaliper(Transform parent, float rimR, float w, Color color, bool leftSide)
        {
            var go = new GameObject("Caliper");
            go.transform.SetParent(parent, false);
            var mb = new MeshBuilder(1);
            float hw = w * 0.5f;
            float r = rimR - 0.075f;
            float x = (-hw * 0.2f + 0.016f) * (leftSide ? -1f : 1f);
            // arc-shaped caliper behind the axle, slightly above centre
            for (int i = 0; i < 3; i++)
            {
                float a = (110f + i * 18f) * Mathf.Deg2Rad;
                var pos = new Vector3(x, Mathf.Sin(a) * r, Mathf.Cos(a) * r);
                mb.AddBox(0, pos, new Vector3(0.075f, 0.075f, 0.07f), Quaternion.Euler(-(110f + i * 18f) + 90f, 0, 0));
            }
            var mat = MaterialLibrary.Lit("Caliper", color, 0.7f);
            go.AddComponent<MeshFilter>().sharedMesh = mb.ToMesh("Caliper");
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            return go;
        }
    }
}
