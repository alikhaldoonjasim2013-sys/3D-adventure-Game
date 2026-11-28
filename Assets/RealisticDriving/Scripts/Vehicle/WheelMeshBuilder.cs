using System.Collections.Generic;
using UnityEngine;

namespace RealisticDriving
{
    /// <summary>
    /// Builds wheel assemblies (tire, rim, brake disc, caliper) from real tire sizes.
    /// Geometry is built for a right-hand wheel (outer face towards +X); left wheels are mirrored.
    /// </summary>
    public static class WheelMeshBuilder
    {
        public sealed class WheelParts
        {
            public Transform Pivot;    // steering pivot at the wheel centre
            public Transform Spinner;  // rotates with the wheel
        }

        static readonly Dictionary<string, Mesh> _meshCache = new Dictionary<string, Mesh>();

        public static WheelParts Build(Transform parent, string name, TireSize tire, BodyDesign d, bool left,
                                       Material rubber, Material rimMat, Material discMat, Material caliperMat, Material darkMat)
        {
            var pivot = new GameObject(name).transform;
            pivot.SetParent(parent, false);
            var spinner = new GameObject("Spin").transform;
            spinner.SetParent(pivot, false);

            var visual = new GameObject("Visual").transform;
            visual.SetParent(spinner, false);
            if (left) visual.localScale = new Vector3(-1f, 1f, 1f);
            var mf = visual.gameObject.AddComponent<MeshFilter>();
            var mr = visual.gameObject.AddComponent<MeshRenderer>();
            mf.sharedMesh = GetWheelMesh(tire, d);
            mr.sharedMaterials = new[] { rubber, rimMat, discMat, darkMat };

            // Caliper does not spin: attach to the pivot, at the trailing upper edge of the disc.
            var cal = new GameObject("Caliper").transform;
            cal.SetParent(pivot, false);
            if (left) cal.localScale = new Vector3(-1f, 1f, 1f);
            var cmf = cal.gameObject.AddComponent<MeshFilter>();
            var cmr = cal.gameObject.AddComponent<MeshRenderer>();
            cmf.sharedMesh = GetCaliperMesh(tire);
            cmr.sharedMaterial = caliperMat;
            cmr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return new WheelParts { Pivot = pivot, Spinner = spinner };
        }

        public static Mesh GetWheelMesh(TireSize tire, BodyDesign d)
        {
            string key = tire + "|" + d.rims + "|" + d.spokeCount;
            Mesh m;
            if (_meshCache.TryGetValue(key, out m) && m != null) return m;
            m = BuildWheelMesh(tire, d.rims, d.spokeCount);
            _meshCache[key] = m;
            return m;
        }

        // Submeshes: 0 tire rubber, 1 rim, 2 brake disc, 3 dark (hub recess, lug holes)
        static Mesh BuildWheelMesh(TireSize tire, RimStyle style, int spokes)
        {
            var mb = new MeshBuilder(4);
            float R = tire.Radius, rr = tire.RimRadius, w = tire.Width;
            float hw = w * 0.5f;
            const int Seg = 56;

            // ---- Tire: revolve a cross-section profile around the X axis.
            float sidewall = R - rr;
            var prof = new List<Vector2>(); // (x lateral, r radial)
            prof.Add(new Vector2(-hw * 0.86f, rr + 0.004f));
            prof.Add(new Vector2(-hw * 0.95f, rr + sidewall * 0.18f));
            prof.Add(new Vector2(-hw * 1.00f, rr + sidewall * 0.45f));
            prof.Add(new Vector2(-hw * 0.99f, rr + sidewall * 0.72f));
            prof.Add(new Vector2(-hw * 0.95f, rr + sidewall * 0.90f));
            prof.Add(new Vector2(-hw * 0.86f, R - 0.006f));
            prof.Add(new Vector2(-hw * 0.70f, R));
            prof.Add(new Vector2(hw * 0.70f, R));
            prof.Add(new Vector2(hw * 0.86f, R - 0.006f));
            prof.Add(new Vector2(hw * 0.95f, rr + sidewall * 0.90f));
            prof.Add(new Vector2(hw * 0.99f, rr + sidewall * 0.72f));
            prof.Add(new Vector2(hw * 1.00f, rr + sidewall * 0.45f));
            prof.Add(new Vector2(hw * 0.95f, rr + sidewall * 0.18f));
            prof.Add(new Vector2(hw * 0.86f, rr + 0.004f));
            Revolve(mb, 0, prof, Seg, true, 1f / (2f * Mathf.PI * R) * 18f);

            // ---- Rim barrel (inner surface) and outer lip.
            float lipX = hw * 0.86f;
            var barrel = new List<Vector2>
            {
                new Vector2(lipX + 0.006f, rr + 0.012f),
                new Vector2(lipX, rr - 0.002f),
                new Vector2(lipX - 0.012f, rr - 0.016f),
                new Vector2(-hw * 0.8f, rr - 0.03f),
                new Vector2(-hw * 0.86f, rr - 0.012f),
                new Vector2(-hw * 0.86f, rr + 0.004f),
            };
            Revolve(mb, 1, barrel, Seg, false, 1f, false);

            // ---- Spokes from hub to lip on the outer face (+X), with concavity.
            float faceX = lipX - 0.012f;
            float hubR = Mathf.Max(0.07f, rr * 0.27f);
            float spokeOuterR = rr - 0.022f;
            float concave = Mathf.Clamp(w * 0.18f, 0.025f, 0.06f);
            int n = Mathf.Max(3, spokes);
            switch (style)
            {
                case RimStyle.SplitSpokes:
                    for (int i = 0; i < n; i++)
                    {
                        float a = i * Mathf.PI * 2f / n;
                        AddSpoke(mb, a - 0.09f, hubR, spokeOuterR, faceX, concave, 0.022f, 0.032f);
                        AddSpoke(mb, a + 0.09f, hubR, spokeOuterR, faceX, concave, 0.022f, 0.032f);
                    }
                    break;
                case RimStyle.YSpokes:
                    for (int i = 0; i < n; i++)
                    {
                        float a = i * Mathf.PI * 2f / n;
                        float mid = Mathf.Lerp(hubR, spokeOuterR, 0.5f);
                        AddSpoke(mb, a, hubR, mid, faceX, concave * 0.5f, 0.05f, 0.036f, concave);
                        AddSpokeSegment(mb, a, mid, a - 0.16f, spokeOuterR, faceX, concave * 0.5f, 0f, 0.026f, 0.03f);
                        AddSpokeSegment(mb, a, mid, a + 0.16f, spokeOuterR, faceX, concave * 0.5f, 0f, 0.026f, 0.03f);
                    }
                    break;
                case RimStyle.Mesh:
                    for (int i = 0; i < n * 2; i++)
                    {
                        float a = i * Mathf.PI * 2f / (n * 2);
                        AddSpoke(mb, a, hubR, spokeOuterR, faceX, concave, 0.016f, 0.03f);
                    }
                    break;
                default:
                    for (int i = 0; i < n; i++)
                        AddSpoke(mb, i * Mathf.PI * 2f / n, hubR, spokeOuterR, faceX, concave, n > 7 ? 0.026f : 0.05f, 0.036f);
                    break;
            }
            // Hub face and centre cap.
            mb.AddCylinder(1, new Vector3(faceX - concave - 0.02f, 0, 0), new Vector3(faceX - concave + 0.006f, 0, 0), hubR, hubR * 0.96f, 24, false, true);
            mb.AddCylinder(3, new Vector3(faceX - concave, 0, 0), new Vector3(faceX - concave + 0.012f, 0, 0), hubR * 0.42f, hubR * 0.4f, 16, false, true);
            // Lug nuts.
            for (int i = 0; i < 5; i++)
            {
                float a = i * Mathf.PI * 2f / 5f + 0.3f;
                Vector3 c = new Vector3(faceX - concave + 0.004f, Mathf.Cos(a) * hubR * 0.68f, Mathf.Sin(a) * hubR * 0.68f);
                mb.AddCylinder(1, c, c + Vector3.right * 0.014f, 0.011f, 0.009f, 6, false, true);
            }
            // Dark backing disc behind the spokes so the rim doesn't look hollow.
            mb.AddDisc(3, new Vector3(-hw * 0.35f, 0, 0), Vector3.right, Vector3.up, Vector3.forward, rr - 0.03f, 32);

            // ---- Brake disc with hat.
            float discR = Mathf.Min(rr - 0.045f, 0.20f);
            float discX = Mathf.Lerp(-hw * 0.3f, faceX - concave - 0.05f, 0.45f);
            mb.AddCylinder(2, new Vector3(discX - 0.016f, 0, 0), new Vector3(discX + 0.016f, 0, 0), discR, discR, 40, true, true);
            mb.AddCylinder(2, new Vector3(discX + 0.016f, 0, 0), new Vector3(faceX - concave - 0.02f, 0, 0), hubR * 1.15f, hubR * 1.05f, 24, false, false);

            var mesh = mb.ToMesh("Wheel_" + tire, 50f);
            return mesh;
        }

        static Mesh GetCaliperMesh(TireSize tire)
        {
            string key = "caliper|" + tire.rimInch;
            Mesh m;
            if (_meshCache.TryGetValue(key, out m) && m != null) return m;
            var mb = new MeshBuilder(1);
            float rr = tire.RimRadius;
            float discR = Mathf.Min(rr - 0.045f, 0.20f);
            float hw = tire.Width * 0.5f;
            float discX = Mathf.Lerp(-hw * 0.3f, hw * 0.86f - 0.012f - Mathf.Clamp(tire.Width * 0.18f, 0.025f, 0.06f) - 0.05f, 0.45f);
            // Arc-shaped caliper hugging the trailing top of the disc (double-sided quads).
            const int seg = 8;
            float a0 = 100f * Mathf.Deg2Rad, a1 = 150f * Mathf.Deg2Rad;
            void Q(Vector3 p, Vector3 q, Vector3 r, Vector3 t)
            {
                mb.AddQuad(0, p, q, r, t);
                mb.AddQuad(0, t, r, q, p);
            }
            for (int i = 0; i < seg; i++)
            {
                float ta = Mathf.Lerp(a0, a1, i / (float)seg), tb = Mathf.Lerp(a0, a1, (i + 1) / (float)seg);
                float rin = discR - 0.05f, rout = discR + 0.012f;
                Vector3 da = new Vector3(0, Mathf.Sin(ta), -Mathf.Cos(ta));
                Vector3 db = new Vector3(0, Mathf.Sin(tb), -Mathf.Cos(tb));
                float x0 = discX - 0.035f, x1 = discX + 0.04f;
                Vector3 ai = da * rin, ao = da * rout, bi = db * rin, bo = db * rout;
                Q(new Vector3(x1, ai.y, ai.z), new Vector3(x1, ao.y, ao.z), new Vector3(x1, bo.y, bo.z), new Vector3(x1, bi.y, bi.z));
                Q(new Vector3(x1, ao.y, ao.z), new Vector3(x0, ao.y, ao.z), new Vector3(x0, bo.y, bo.z), new Vector3(x1, bo.y, bo.z));
                Q(new Vector3(x0, ai.y, ai.z), new Vector3(x1, ai.y, ai.z), new Vector3(x1, bi.y, bi.z), new Vector3(x0, bi.y, bi.z));
                if (i == 0)
                    Q(new Vector3(x0, ai.y, ai.z), new Vector3(x0, ao.y, ao.z), new Vector3(x1, ao.y, ao.z), new Vector3(x1, ai.y, ai.z));
                if (i == seg - 1)
                    Q(new Vector3(x1, bi.y, bi.z), new Vector3(x1, bo.y, bo.z), new Vector3(x0, bo.y, bo.z), new Vector3(x0, bi.y, bi.z));
            }
            m = mb.ToMesh("Caliper", 40f);
            _meshCache[key] = m;
            return m;
        }

        /// <summary>Revolves a (lateral, radius) profile around the X axis.</summary>
        static void Revolve(MeshBuilder mb, int sub, List<Vector2> prof, int seg, bool outward, float vScale, bool inward = false)
        {
            int baseIdx = mb.VertexCount;
            float uAcc = 0f;
            var us = new float[prof.Count];
            for (int i = 1; i < prof.Count; i++) { uAcc += Vector2.Distance(prof[i], prof[i - 1]); us[i] = uAcc; }
            for (int j = 0; j <= seg; j++)
            {
                float a = j / (float)seg * Mathf.PI * 2f;
                float ca = Mathf.Cos(a), sa = Mathf.Sin(a);
                for (int i = 0; i < prof.Count; i++)
                {
                    Vector3 p = new Vector3(prof[i].x, ca * prof[i].y, sa * prof[i].y);
                    mb.AddVertex(p, Vector3.up, new Vector2(us[i] / Mathf.Max(0.001f, uAcc), j / (float)seg * vScale));
                }
            }
            int pc = prof.Count;
            for (int j = 0; j < seg; j++)
                for (int i = 0; i < pc - 1; i++)
                {
                    int a = baseIdx + j * pc + i, b = a + 1, c = a + pc, d = c + 1;
                    if (!inward) { mb.AddTriangle(sub, a, c, d); mb.AddTriangle(sub, a, d, b); }
                    else { mb.AddTriangle(sub, a, d, c); mb.AddTriangle(sub, a, b, d); }
                }
        }

        static void AddSpoke(MeshBuilder mb, float angle, float r0, float r1, float faceX, float concave, float width, float depth, float concaveOuter = -1f)
        {
            AddSpokeSegment(mb, angle, r0, angle, r1, faceX, concave, concaveOuter < 0f ? 0f : concaveOuter, width, depth);
        }

        /// <summary>Tapered spoke from (angle a0, radius r0) to (angle a1, radius r1).</summary>
        static void AddSpokeSegment(MeshBuilder mb, float a0, float r0, float a1, float r1, float faceX, float concaveIn, float concaveOut, float width, float depth)
        {
            Vector3 dir0 = new Vector3(0, Mathf.Cos(a0), Mathf.Sin(a0));
            Vector3 dir1 = new Vector3(0, Mathf.Cos(a1), Mathf.Sin(a1));
            Vector3 p0 = dir0 * r0 + Vector3.right * (faceX - concaveIn);
            Vector3 p1 = dir1 * r1 + Vector3.right * (faceX - concaveOut);
            Vector3 along = (p1 - p0).normalized;
            Vector3 side = Vector3.Cross(Vector3.right, along).normalized;
            float w0 = width * 1.25f, w1 = width;
            Vector3 a = p0 - side * w0 * 0.5f, b = p0 + side * w0 * 0.5f;
            Vector3 c = p1 + side * w1 * 0.5f, d = p1 - side * w1 * 0.5f;
            Vector3 back = -Vector3.right * depth;
            // Front face (+X)
            mb.AddQuad(1, a, d, c, b);
            // Sides
            mb.AddQuad(1, a + back, d + back, d, a);
            mb.AddQuad(1, b, c, c + back, b + back);
            // Outer end cap
            mb.AddQuad(1, d, d + back, c + back, c);
        }
    }
}
