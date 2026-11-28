using System.Collections.Generic;
using UnityEngine;

namespace RealisticDriving
{
    public struct BodyDimensions
    {
        public float length, width, height;
        public float frontAxleZ, rearAxleZ;
        public float tyreRadiusFront, tyreRadiusRear;
        public float tyreWidthFront, tyreWidthRear;
        public float trackFront, trackRear;
        public int exhaustLayout; // 0 dual split, 1 dual centre, 2 quad split, 3 triple centre
    }

    /// <summary>Everything the vehicle scripts need from the generated visual.</summary>
    public class CarVisual
    {
        public GameObject root;
        public Transform steeringWheel;
        public Material paint, headlight, taillight, reverseLight;
        public Vector3 driverEye;
        public Vector3 hoodCamera;
        public Vector3[] headlightPositions;
        public Vector3[] exhaustPositions;
        public List<Renderer> renderers = new List<Renderer>();
    }

    /// <summary>
    /// Lofts a car body from a BodyProfile: a series of cross-sections along the length, with
    /// wheel arches cut around the real tyre sizes, glass areas, pillars and an interior shell.
    /// </summary>
    public static class CarBodyGenerator
    {
        const int SubPaint = 0, SubGlass = 1, SubTrim = 2, SubInterior = 3, SubChrome = 4;
        const int RingHalf = 9; // R0..R8

        static Material trimMat, glassMat, interiorMat, chromeMat, plateMat, tyreWellMat;

        static void EnsureSharedMaterials()
        {
            if (trimMat != null) return;
            trimMat = MaterialLibrary.Lit("CarTrim", new Color(0.035f, 0.035f, 0.04f), 0.45f);
            glassMat = MaterialLibrary.Transparent("CarGlass", new Color(0.03f, 0.045f, 0.05f, 0.42f), 0.97f);
            interiorMat = MaterialLibrary.Lit("CarInterior", new Color(0.045f, 0.045f, 0.048f), 0.25f);
            chromeMat = MaterialLibrary.Lit("Chrome", new Color(0.8f, 0.8f, 0.82f), 0.92f, 1f);
            plateMat = MaterialLibrary.Lit("Plate", new Color(0.92f, 0.92f, 0.9f), 0.5f);
            tyreWellMat = MaterialLibrary.Lit("WheelWell", new Color(0.02f, 0.02f, 0.02f), 0.1f);
        }

        // ------------------------------------------------------------------ profile curves

        class Curve
        {
            readonly float[] xs, ys, m;

            public Curve(List<Vector2> pts)
            {
                // drop non-increasing points
                var clean = new List<Vector2>();
                foreach (var p in pts)
                    if (clean.Count == 0 || p.x > clean[clean.Count - 1].x + 0.004f) clean.Add(p);
                int n = clean.Count;
                xs = new float[n]; ys = new float[n]; m = new float[n];
                for (int i = 0; i < n; i++) { xs[i] = clean[i].x; ys[i] = clean[i].y; }
                // Fritsch-Carlson monotone tangents
                var d = new float[Mathf.Max(1, n - 1)];
                for (int i = 0; i < n - 1; i++) d[i] = (ys[i + 1] - ys[i]) / (xs[i + 1] - xs[i]);
                for (int i = 0; i < n; i++)
                {
                    if (i == 0) m[i] = d[0];
                    else if (i == n - 1) m[i] = d[n - 2];
                    else m[i] = d[i - 1] * d[i] <= 0 ? 0 : (d[i - 1] + d[i]) * 0.5f;
                }
                for (int i = 0; i < n - 1; i++)
                {
                    if (Mathf.Abs(d[i]) < 1e-6f) { m[i] = 0; m[i + 1] = 0; continue; }
                    float a = m[i] / d[i], b = m[i + 1] / d[i];
                    float s = a * a + b * b;
                    if (s > 9f)
                    {
                        float t = 3f / Mathf.Sqrt(s);
                        m[i] = t * a * d[i];
                        m[i + 1] = t * b * d[i];
                    }
                }
            }

            public float Eval(float x)
            {
                int n = xs.Length;
                if (x <= xs[0]) return ys[0];
                if (x >= xs[n - 1]) return ys[n - 1];
                int i = 0;
                while (i < n - 2 && x > xs[i + 1]) i++;
                float h = xs[i + 1] - xs[i];
                float t = (x - xs[i]) / h;
                float t2 = t * t, t3 = t2 * t;
                return (2 * t3 - 3 * t2 + 1) * ys[i] + (t3 - 2 * t2 + t) * h * m[i] + (-2 * t3 + 3 * t2) * ys[i + 1] + (t3 - t2) * h * m[i + 1];
            }
        }

        static float SmoothStep(float a, float b, float x)
        {
            float t = Mathf.Clamp01((x - a) / (b - a));
            return t * t * (3f - 2f * t);
        }

        // ------------------------------------------------------------------ build

        public static CarVisual Build(Transform parent, BodyProfile p, BodyDimensions d, Material paint, bool withInterior)
        {
            EnsureSharedMaterials();
            var vis = new CarVisual { paint = paint };
            var root = new GameObject("Body");
            root.transform.SetParent(parent, false);
            vis.root = root;

            float L = d.length, W = d.width, H = d.height;
            float halfW = W * 0.5f;
            float rearGlassEnd = Mathf.Min(p.deckX - 0.005f, p.roofRearX + 0.17f);

            var topPts = new List<Vector2>
            {
                new Vector2(0f, p.noseHeight), new Vector2(0.05f, p.hoodFrontHeight), new Vector2(p.cowlX, p.cowlHeight),
                new Vector2(p.roofFrontX, H), new Vector2(p.roofRearX, H * 0.985f), new Vector2(p.deckX, p.deckHeight)
            };
            float lipX = Mathf.Max(p.deckX + 0.02f, 0.965f);
            if (lipX < 0.995f) topPts.Add(new Vector2(lipX, p.tailHeight + p.ducktail));
            topPts.Add(new Vector2(1f, p.tailHeight - 0.02f));
            var top = new Curve(topPts);

            float zFront = L * 0.5f;
            float archF = d.tyreRadiusFront + 0.035f, archR = d.tyreRadiusRear + 0.035f;

            // --- stations
            const int stations = 84;
            const float endRound = 0.03f;
            var sVals = new float[stations];
            for (int i = 0; i < stations; i++)
            {
                float t = i / (float)(stations - 1);
                sVals[i] = t - Mathf.Sin(2f * Mathf.PI * t) / (2f * Mathf.PI) * 0.7f;
            }

            int ringN = RingHalf * 2 - 2; // 16 unique points
            var grid = new Vector3[stations, ringN];
            var cabinAt = new float[stations];
            float bLow = p.rockerHeight;

            for (int i = 0; i < stations; i++)
            {
                float s = sVals[i];
                float z = zFront - s * L;

                float yt = top.Eval(s);
                float yb = bLow + 0.06f * (1f - SmoothStep(0f, 0.1f, s)) + 0.08f * SmoothStep(0.9f, 1f, s);
                float dxF = Mathf.Abs(z - d.frontAxleZ), dxR = Mathf.Abs(z - d.rearAxleZ);
                if (dxF < archF) yb = Mathf.Max(yb, d.tyreRadiusFront + Mathf.Sqrt(archF * archF - dxF * dxF));
                if (dxR < archR) yb = Mathf.Max(yb, d.tyreRadiusRear + Mathf.Sqrt(archR * archR - dxR * dxR));
                yt = Mathf.Max(yt, yb + 0.1f);

                float cabinMask = SmoothStep(p.cowlX - 0.01f, p.cowlX + 0.03f, s) * (1f - SmoothStep(p.deckX - 0.03f, p.deckX + 0.005f, s));
                float cabin = SmoothStep(0.02f, 0.15f, yt - p.beltHeight) * cabinMask;
                cabinAt[i] = cabin;

                float yBelt = Mathf.Lerp(yt - 0.02f, Mathf.Min(p.beltHeight, yt - 0.02f), cabin);
                yBelt = Mathf.Max(yBelt, yb + 0.07f);
                // fender bulges over the wheels on low-bonnet cars
                float fender = 0f;
                if (dxF < archF + 0.2f) fender = Mathf.Max(fender, d.tyreRadiusFront * 2f + 0.1f - (dxF > archF ? (dxF - archF) * 0.6f : 0f));
                if (dxR < archR + 0.2f) fender = Mathf.Max(fender, d.tyreRadiusRear * 2f + 0.1f - (dxR > archR ? (dxR - archR) * 0.6f : 0f));
                if (cabin < 0.5f) yBelt = Mathf.Max(yBelt, fender);
                yt = Mathf.Max(yt, yb + 0.1f);

                float taper = Mathf.Lerp(p.noseTaper, 1f, SmoothStep(0f, 0.16f, s)) * Mathf.Lerp(1f, p.tailTaper, SmoothStep(0.85f, 1f, s));
                float w = halfW * taper;
                float wr = halfW * p.roofWidth * Mathf.Min(1f, taper + 0.05f);

                var ring = new Vector2[RingHalf];
                ring[0] = new Vector2(0f, yb);
                ring[1] = new Vector2(0.82f * w, yb);
                ring[2] = new Vector2(0.965f * w, yb + 0.12f * (yBelt - yb));
                ring[3] = new Vector2(1.0f * w, yb + 0.45f * (yBelt - yb));
                ring[4] = new Vector2(0.99f * w, yb + 0.82f * (yBelt - yb));
                ring[5] = new Vector2(0.95f * w, yBelt);
                float r6x = Mathf.Lerp(0.8f * w, wr, cabin);
                float r6y = Mathf.Lerp(Mathf.Min(yBelt, yt) - 0.005f, yBelt + 0.88f * (yt - yBelt), cabin);
                if (cabin < 0.5f && yBelt > yt) r6y = Mathf.Lerp(yBelt - 0.02f, yt, 0.5f);
                ring[6] = new Vector2(r6x, r6y);
                ring[7] = new Vector2(Mathf.Lerp(0.5f * w, wr * 0.8f, cabin), yt);
                ring[8] = new Vector2(0f, yt);

                // round the nose and tail by pulling the section toward its centroid
                float shrink = 1f;
                if (s < endRound) shrink = Mathf.Sqrt(Mathf.Max(0f, 1f - Mathf.Pow((endRound - s) / endRound, 2f)));
                else if (s > 1f - endRound) shrink = Mathf.Sqrt(Mathf.Max(0f, 1f - Mathf.Pow((s - (1f - endRound)) / endRound, 2f)));
                float cy = (yb + yt) * 0.5f;
                shrink = Mathf.Lerp(0.05f, 1f, shrink);

                for (int k = 0; k < RingHalf; k++)
                {
                    Vector2 r = ring[k];
                    r.x *= shrink;
                    r.y = cy + (r.y - cy) * Mathf.Lerp(0.5f, 1f, shrink);
                    grid[i, k] = new Vector3(r.x, r.y, z);
                    if (k > 0 && k < RingHalf - 1) grid[i, ringN - k] = new Vector3(-r.x, r.y, z);
                }
            }

            // --- normals
            var normals = new Vector3[stations, ringN];
            for (int i = 0; i < stations; i++)
            {
                int ip = Mathf.Max(0, i - 1), inx = Mathf.Min(stations - 1, i + 1);
                for (int k = 0; k < ringN; k++)
                {
                    Vector3 S = grid[inx, k] - grid[ip, k];
                    Vector3 T = grid[i, (k + 1) % ringN] - grid[i, (k - 1 + ringN) % ringN];
                    Vector3 n = Vector3.Cross(S, T);
                    if (n.sqrMagnitude < 1e-10f) n = i < stations / 2 ? Vector3.forward : Vector3.back;
                    normals[i, k] = n.normalized;
                }
            }

            var mb = new MeshBuilder(5);
            var idx = new int[stations, ringN];
            for (int i = 0; i < stations; i++)
                for (int k = 0; k < ringN; k++)
                    idx[i, k] = mb.AddVertex(grid[i, k], normals[i, k], new Vector2(sVals[i] * L, k / (float)ringN));

            float bPillar = Mathf.Lerp(p.roofFrontX, p.roofRearX, 0.55f);
            for (int i = 0; i < stations - 1; i++)
            {
                float sm = (sVals[i] + sVals[i + 1]) * 0.5f;
                float cab = (cabinAt[i] + cabinAt[i + 1]) * 0.5f;
                for (int k = 0; k < ringN; k++)
                {
                    int k2 = (k + 1) % ringN;
                    // which right-side segment this is (mirror for left)
                    int seg = k < RingHalf - 1 ? k : ringN - 1 - k;
                    int sub = SubPaint;
                    if (seg == 0) sub = SubTrim;
                    else if (seg == 1 && (sm < 0.06f || sm > 0.94f)) sub = SubTrim;
                    else if (seg == 5 && cab > 0.5f && sm > p.cowlX + 0.015f && sm < rearGlassEnd - 0.01f)
                        sub = Mathf.Abs(sm - bPillar) < 0.012f ? SubTrim : SubGlass;
                    else if (seg == 7 && ((sm > p.cowlX + 0.004f && sm < p.roofFrontX - 0.004f) || (sm > p.roofRearX + 0.01f && sm < rearGlassEnd)))
                        sub = SubGlass;

                    int a = idx[i, k], b = idx[i, k2], c = idx[i + 1, k2], dd = idx[i + 1, k];
                    mb.AddTriangle(sub, a, dd, c);
                    mb.AddTriangle(sub, a, c, b);
                }
            }

            // close the (tiny) openings left at the rounded nose and tail
            for (int end = 0; end < 2; end++)
            {
                int si = end == 0 ? 0 : stations - 1;
                Vector3 centre = Vector3.zero;
                for (int k = 0; k < ringN; k++) centre += grid[si, k];
                centre /= ringN;
                int ci = mb.AddVertex(centre, end == 0 ? Vector3.forward : Vector3.back, Vector2.zero);
                for (int k = 0; k < ringN; k++)
                {
                    int k2 = (k + 1) % ringN;
                    if (end == 0) mb.AddTriangle(SubPaint, ci, idx[si, k], idx[si, k2]);
                    else mb.AddTriangle(SubPaint, ci, idx[si, k2], idx[si, k]);
                }
            }

            // --- interior shell (door cards + headliner) visible through the glass / from the cockpit
            if (withInterior)
            {
                for (int i = 0; i < stations - 1; i++)
                {
                    float sm = (sVals[i] + sVals[i + 1]) * 0.5f;
                    if (sm < p.cowlX - 0.02f || sm > rearGlassEnd + 0.03f) continue;
                    for (int k = 0; k < ringN; k++)
                    {
                        int seg = k < RingHalf - 1 ? k : ringN - 1 - k;
                        if (seg < 2) continue;
                        int k2 = (k + 1) % ringN;
                        Vector3 a = grid[i, k] - normals[i, k] * 0.03f, b = grid[i, k2] - normals[i, k2] * 0.03f;
                        Vector3 c = grid[i + 1, k2] - normals[i + 1, k2] * 0.03f, dd = grid[i + 1, k] - normals[i + 1, k] * 0.03f;
                        if (seg == 5 || (seg == 7 && sm > p.cowlX && sm < p.roofFrontX) || (seg == 7 && sm > p.roofRearX + 0.01f && sm < rearGlassEnd)) continue;
                        // reversed winding faces inward
                        Vector3 n = -normals[i, k];
                        int ia = mb.AddVertex(a, n, Vector2.zero), ib = mb.AddVertex(b, n, Vector2.zero);
                        int ic = mb.AddVertex(c, n, Vector2.zero), id = mb.AddVertex(dd, n, Vector2.zero);
                        mb.AddTriangle(SubInterior, ia, ib, ic);
                        mb.AddTriangle(SubInterior, ia, ic, id);
                    }
                }
            }

            // --- details
            float ZatS(float s) => zFront - s * L;
            float hoodFrontY = top.Eval(0.06f);
            float tailY = top.Eval(0.97f);

            // underbody & wheel wells
            float innerF = d.trackFront * 0.5f - d.tyreWidthFront * 0.5f - 0.04f;
            float innerR = d.trackRear * 0.5f - d.tyreWidthRear * 0.5f - 0.04f;
            float underW = Mathf.Min(innerF, innerR) * 2f;
            mb.AddBox(SubTrim, new Vector3(0, bLow + 0.07f, (d.frontAxleZ + d.rearAxleZ) * 0.5f), new Vector3(underW, 0.14f, L - 0.5f));
            AddWheelWell(mb, d.frontAxleZ, d.tyreRadiusFront, archF, innerF, halfW);
            AddWheelWell(mb, d.rearAxleZ, d.tyreRadiusRear, archR, innerR, halfW);

            // grille / lower intake
            float noseZ = zFront - 0.02f;
            float grilleY = bLow + (p.noseHeight - bLow) * 0.45f;
            mb.AddBox(SubTrim, new Vector3(0, grilleY, noseZ - 0.06f), new Vector3(W * 0.46f, (p.noseHeight - bLow) * 0.42f, 0.14f));
            mb.AddBox(SubTrim, new Vector3(0, bLow + 0.05f, noseZ - 0.08f), new Vector3(W * 0.8f, 0.06f, 0.14f));

            // licence plates
            var plateMb = new MeshBuilder(1);
            plateMb.AddBox(0, new Vector3(0, grilleY, noseZ + 0.005f), new Vector3(0.52f, 0.11f, 0.02f));
            plateMb.AddBox(0, new Vector3(0, bLow + (tailY - bLow) * 0.42f, -zFront + 0.03f), new Vector3(0.52f, 0.11f, 0.02f));

            // mirrors
            float cowlZ = ZatS(p.cowlX);
            for (int side = -1; side <= 1; side += 2)
            {
                float mx = side * (halfW * 0.93f + 0.07f);
                mb.AddBox(SubPaint, new Vector3(mx, p.beltHeight + 0.09f, cowlZ - 0.12f), new Vector3(0.17f, 0.1f, 0.13f));
                mb.AddBox(SubTrim, new Vector3(side * (halfW * 0.93f), p.beltHeight + 0.05f, cowlZ - 0.12f), new Vector3(0.08f, 0.03f, 0.06f));
            }

            // rear wing
            if (p.wingHeight > 0f)
            {
                float wz = ZatS(p.wingX);
                float deckY = top.Eval(p.wingX);
                mb.AddBox(SubTrim, new Vector3(0, p.wingHeight, wz), new Vector3(W * 0.86f, 0.035f, p.wingChord), Quaternion.Euler(-6f, 0, 0));
                for (int side = -1; side <= 1; side += 2)
                {
                    mb.AddBox(SubTrim, new Vector3(side * W * 0.43f, p.wingHeight - 0.02f, wz), new Vector3(0.012f, 0.12f, p.wingChord + 0.04f));
                    float postH = p.wingHeight - deckY;
                    mb.AddBox(SubTrim, new Vector3(side * W * 0.2f, deckY + postH * 0.5f, wz), new Vector3(0.02f, postH, 0.16f));
                }
            }

            // mid-engine side intakes
            if (p.sideIntakes)
            {
                for (int side = -1; side <= 1; side += 2)
                    mb.AddBox(SubTrim, new Vector3(side * (halfW - 0.03f), p.beltHeight - 0.17f, d.rearAxleZ + archR + 0.32f), new Vector3(0.06f, 0.22f, 0.42f));
            }

            // exhausts
            var exhausts = new List<Vector3>();
            float exY = bLow + 0.1f, exZ = -zFront + 0.02f;
            switch (d.exhaustLayout)
            {
                case 1: exhausts.Add(new Vector3(-0.09f, exY + 0.03f, exZ)); exhausts.Add(new Vector3(0.09f, exY + 0.03f, exZ)); break;
                case 2:
                    foreach (float x in new[] { -0.55f, -0.4f, 0.4f, 0.55f }) exhausts.Add(new Vector3(x * W / 1.9f, exY, exZ));
                    break;
                case 3: foreach (float x in new[] { -0.12f, 0f, 0.12f }) exhausts.Add(new Vector3(x, exY + 0.02f, exZ)); break;
                default: exhausts.Add(new Vector3(-0.5f * W / 1.9f, exY, exZ)); exhausts.Add(new Vector3(0.5f * W / 1.9f, exY, exZ)); break;
            }
            foreach (var e in exhausts)
            {
                mb.AddCylinder(SubChrome, e + new Vector3(0, 0, -0.05f), 0.045f, 0.3f, 14, Quaternion.Euler(90f, 0, 0), false);
                mb.AddCylinder(SubTrim, e + new Vector3(0, 0, -0.045f), 0.038f, 0.29f, 14, Quaternion.Euler(90f, 0, 0), true);
            }
            vis.exhaustPositions = exhausts.ToArray();

            // --- interior furniture
            float driverX = -halfW * 0.4f;
            float seatBase = bLow + 0.12f;
            float eyeY = Mathf.Min(H - 0.11f, p.beltHeight + 0.24f);
            float eyeZ = cowlZ - 0.95f;
            if (withInterior)
            {
                float dashTop = p.beltHeight + 0.04f;
                mb.AddBox(SubInterior, new Vector3(0, dashTop - 0.2f, cowlZ - 0.2f), new Vector3(W * 0.82f, 0.4f, 0.5f));
                mb.AddBox(SubInterior, new Vector3(0, seatBase, (cowlZ + ZatS(rearGlassEnd)) * 0.5f), new Vector3(W * 0.82f, 0.05f, Mathf.Abs(cowlZ - ZatS(rearGlassEnd))));
                mb.AddBox(SubInterior, new Vector3(0, seatBase + 0.15f, eyeZ + 0.1f), new Vector3(0.22f, 0.25f, 0.9f)); // centre console
                for (int side = -1; side <= 1; side += 2)
                {
                    float sx = side * Mathf.Abs(driverX);
                    mb.AddBox(SubInterior, new Vector3(sx, seatBase + 0.08f, eyeZ + 0.05f), new Vector3(0.5f, 0.14f, 0.52f));
                    mb.AddBox(SubInterior, new Vector3(sx, seatBase + 0.42f, eyeZ - 0.25f), new Vector3(0.5f, 0.66f, 0.12f), Quaternion.Euler(-12f, 0, 0));
                }
                // instrument cluster hood
                mb.AddBox(SubInterior, new Vector3(driverX, dashTop + 0.03f, cowlZ - 0.38f), new Vector3(0.38f, 0.08f, 0.2f));

                // steering wheel (separate object so it can turn)
                var sw = new GameObject("SteeringWheel");
                sw.transform.SetParent(root.transform, false);
                sw.transform.localPosition = new Vector3(driverX, eyeY - 0.3f, eyeZ + 0.5f);
                sw.transform.localRotation = Quaternion.Euler(-18f, 0, 0);
                var swb = new MeshBuilder(1);
                AddTorus(swb, 0.18f, 0.02f, 28, 8);
                swb.AddBox(0, new Vector3(0, -0.06f, 0), new Vector3(0.07f, 0.12f, 0.03f));
                swb.AddBox(0, new Vector3(0, 0, 0), new Vector3(0.34f, 0.025f, 0.02f));
                swb.AddCylinder(0, new Vector3(0, 0, 0.01f), 0.03f, 0.25f, 10, Quaternion.Euler(90f, 0, 0));
                AddRenderer(vis, sw, swb.ToMesh("SteeringWheel"), new[] { interiorMat });
                vis.steeringWheel = sw.transform;
            }
            vis.driverEye = new Vector3(driverX, eyeY, eyeZ);
            vis.hoodCamera = new Vector3(0, top.Eval(p.cowlX - 0.05f) + 0.12f, ZatS(p.cowlX - 0.05f));

            var bodyMesh = mb.ToMesh("CarBody");
            AddRenderer(vis, root, bodyMesh, new[] { paint, glassMat, trimMat, interiorMat, chromeMat });

            var plates = new GameObject("Plates");
            plates.transform.SetParent(root.transform, false);
            AddRenderer(vis, plates, plateMb.ToMesh("Plates"), new[] { plateMat });

            // --- lights
            vis.headlight = MaterialLibrary.Emissive("Headlight", new Color(0.85f, 0.87f, 0.9f), new Color(1.2f, 1.2f, 1.25f), 0.95f);
            vis.taillight = MaterialLibrary.Emissive("Taillight", new Color(0.35f, 0.02f, 0.02f), new Color(0.8f, 0.02f, 0.01f), 0.9f);
            vis.reverseLight = MaterialLibrary.Emissive("ReverseLight", new Color(0.7f, 0.7f, 0.7f), Color.black, 0.9f);

            var head = new MeshBuilder(1);
            var heads = new List<Vector3>();
            float headZ = zFront - 0.14f;
            for (int side = -1; side <= 1; side += 2)
            {
                var c = new Vector3(side * halfW * 0.62f, hoodFrontY - 0.07f, headZ);
                head.AddSphere(0, c, new Vector3(halfW * 0.18f, 0.055f, 0.17f), 16, 8);
                heads.Add(c + new Vector3(0, 0, 0.12f));
            }
            vis.headlightPositions = heads.ToArray();
            var headGo = new GameObject("Headlights");
            headGo.transform.SetParent(root.transform, false);
            AddRenderer(vis, headGo, head.ToMesh("Headlights"), new[] { vis.headlight });

            var tail = new MeshBuilder(1);
            var rev = new MeshBuilder(1);
            float tailZ = -zFront + 0.07f;
            float tlY = tailY - 0.1f;
            for (int side = -1; side <= 1; side += 2)
            {
                tail.AddBox(0, new Vector3(side * halfW * 0.62f, tlY, tailZ), new Vector3(halfW * 0.5f, 0.065f, 0.16f));
                rev.AddBox(0, new Vector3(side * halfW * 0.28f, tlY - 0.01f, tailZ + 0.01f), new Vector3(0.1f, 0.04f, 0.15f));
            }
            var tailGo = new GameObject("Taillights");
            tailGo.transform.SetParent(root.transform, false);
            AddRenderer(vis, tailGo, tail.ToMesh("Taillights"), new[] { vis.taillight });
            var revGo = new GameObject("ReverseLights");
            revGo.transform.SetParent(root.transform, false);
            AddRenderer(vis, revGo, rev.ToMesh("ReverseLights"), new[] { vis.reverseLight });

            return vis;
        }

        static void AddWheelWell(MeshBuilder mb, float axleZ, float r, float arch, float inner, float halfW)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * (inner - 0.04f);
                mb.AddBox(SubTrim, new Vector3(x, r + arch * 0.35f, axleZ), new Vector3(0.06f, arch * 1.3f, arch * 2f));
                // liner roof just under the arch line
                mb.AddBox(SubTrim, new Vector3(side * (inner + halfW) * 0.5f, r + arch - 0.01f, axleZ), new Vector3(Mathf.Abs(halfW - inner), 0.02f, arch * 1.4f));
            }
        }

        static void AddTorus(MeshBuilder mb, float radius, float tube, int seg, int sides)
        {
            int start = mb.VertexCount;
            for (int i = 0; i <= seg; i++)
            {
                float a = i / (float)seg * Mathf.PI * 2f;
                Vector3 c = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0) * radius;
                for (int j = 0; j <= sides; j++)
                {
                    float b = j / (float)sides * Mathf.PI * 2f;
                    Vector3 n = new Vector3(Mathf.Cos(a) * Mathf.Cos(b), Mathf.Sin(a) * Mathf.Cos(b), Mathf.Sin(b));
                    mb.AddVertex(c + n * tube, n, new Vector2(i / (float)seg, j / (float)sides));
                }
            }
            int row = sides + 1;
            for (int i = 0; i < seg; i++)
                for (int j = 0; j < sides; j++)
                {
                    int a = start + i * row + j;
                    mb.AddTriangle(0, a, a + row, a + row + 1);
                    mb.AddTriangle(0, a, a + row + 1, a + 1);
                }
        }

        public static Renderer AddRenderer(CarVisual vis, GameObject go, Mesh mesh, Material[] mats)
        {
            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = mats;
            if (vis != null) vis.renderers.Add(mr);
            return mr;
        }
    }
}
