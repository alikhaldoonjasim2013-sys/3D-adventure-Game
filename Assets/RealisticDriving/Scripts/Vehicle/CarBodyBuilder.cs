using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace RealisticDriving
{
    /// <summary>Everything the game needs to animate and light a built car.</summary>
    public sealed class CarVisual
    {
        public GameObject Root;
        public BodyProfile Profile;
        public readonly Transform[] WheelPivots = new Transform[4];
        public readonly Transform[] WheelSpinners = new Transform[4];
        public Material Paint, HeadLamp, TailLamp, ReverseLamp;
        public Transform SteeringWheel;
        public Transform CockpitCamera, HoodCamera, BumperCamera;
        public readonly List<Vector3> HeadlightPoints = new List<Vector3>();
        public readonly List<Vector3> TaillightPoints = new List<Vector3>();
        public readonly List<Transform> ExhaustTips = new List<Transform>();
        public Transform ActiveSpoiler;
        public readonly List<Collider> Colliders = new List<Collider>();
        public readonly List<Renderer> PaintRenderers = new List<Renderer>();
        public bool CustomModel;
    }

    /// <summary>
    /// Procedurally builds a car from its real dimensions: a lofted lower body with cut wheel arches,
    /// a greenhouse (glass, pillars, roof), wheels, lights, grille, mirrors, exhausts, spoiler,
    /// licence plates and a simple interior. If a prefab exists at Resources/CarModels/&lt;car id&gt;,
    /// it is used for the body instead (see README notes in GameManager).
    /// </summary>
    public static class CarBodyBuilder
    {
        // Body submeshes
        const int SubPaint = 0, SubGlass = 1, SubTrim = 2, SubUnder = 3, SubInterior = 4, SubCover = 5;
        const int RingCount = 32;

        static Material _glass, _trim, _under, _interior, _chrome, _rubber, _disc, _grille, _louver, _lens, _headliner, _darkGlossy, _gauge;
        static readonly Dictionary<string, Material> _rimMats = new Dictionary<string, Material>();
        static readonly Dictionary<string, Material> _caliperMats = new Dictionary<string, Material>();
        static PhysicsMaterial _bodyPhysics;

        static void EnsureSharedMaterials()
        {
            if (_glass != null) return;
            _glass = MaterialLibrary.Glass(new Color(0.03f, 0.04f, 0.045f), 0.3f, "CarGlass");
            _trim = MaterialLibrary.Lit("Trim", new Color(0.035f, 0.035f, 0.038f), 0.45f, 0f);
            _darkGlossy = MaterialLibrary.Lit("PianoBlack", new Color(0.02f, 0.02f, 0.022f), 0.9f, 0f);
            _under = MaterialLibrary.Lit("Underbody", new Color(0.05f, 0.05f, 0.05f), 0.15f, 0f);
            _interior = MaterialLibrary.Lit("Interior", new Color(0.075f, 0.072f, 0.07f), 0.3f, 0f);
            _headliner = MaterialLibrary.Lit("Headliner", new Color(0.16f, 0.155f, 0.15f), 0.1f, 0f);
            _chrome = MaterialLibrary.Lit("Chrome", new Color(0.85f, 0.86f, 0.88f), 0.94f, 1f);
            _rubber = MaterialLibrary.Lit("Rubber", new Color(0.055f, 0.055f, 0.06f), 0.32f, 0f, LitFeature.Normal);
            _rubber.SetTexture("_BumpMap", ProceduralTextures.TireTreadNormal);
            _rubber.SetFloat("_BumpScale", 0.8f);
            _disc = MaterialLibrary.Lit("BrakeDisc", new Color(0.42f, 0.42f, 0.43f), 0.55f, 0.9f);
            _grille = MaterialLibrary.Lit("Grille", Color.white, 0.35f, 0.2f);
            _grille.SetTexture("_BaseMap", ProceduralTextures.Honeycomb);
            _grille.SetTextureScale("_BaseMap", new Vector2(6f, 2f));
            _louver = MaterialLibrary.Lit("Louvers", Color.white, 0.35f, 0.2f);
            _louver.SetTexture("_BaseMap", ProceduralTextures.Louvers);
            _louver.SetTextureScale("_BaseMap", new Vector2(8f, 1f));
            _lens = MaterialLibrary.Glass(new Color(0.9f, 0.92f, 0.95f), 0.12f, "LampLens");
            _gauge = MaterialLibrary.Emissive("Gauge", new Color(0.02f, 0.02f, 0.025f), new Color(0.25f, 0.45f, 0.9f) * 0.12f);
            _bodyPhysics = new PhysicsMaterial("CarBody")
            {
                dynamicFriction = 0.25f, staticFriction = 0.3f, bounciness = 0.05f,
                frictionCombine = PhysicsMaterialCombine.Minimum, bounceCombine = PhysicsMaterialCombine.Average
            };
        }

        static Material RimMaterial(BodyDesign d)
        {
            string key = d.rimColor.ToString() + d.rimMetallic;
            Material m;
            if (!_rimMats.TryGetValue(key, out m))
            {
                m = MaterialLibrary.Lit("Rim", d.rimColor, Mathf.Lerp(0.45f, 0.78f, d.rimMetallic), d.rimMetallic);
                _rimMats[key] = m;
            }
            return m;
        }

        static Material CaliperMaterial(Color c)
        {
            string key = c.ToString();
            Material m;
            if (!_caliperMats.TryGetValue(key, out m))
            {
                m = MaterialLibrary.Lit("Caliper", c, 0.75f, 0.1f);
                _caliperMats[key] = m;
            }
            return m;
        }

        public static void ApplyPaint(CarVisual v, PaintOption p)
        {
            if (v == null || v.Paint == null) return;
            var fresh = MaterialLibrary.CarPaint(p);
            if (v.Paint.shader != fresh.shader) v.Paint.shader = fresh.shader;
            v.Paint.CopyPropertiesFromMaterial(fresh);
            v.Paint.shaderKeywords = fresh.shaderKeywords;
            v.Paint.renderQueue = fresh.renderQueue;
            v.Paint.name = fresh.name;
            Object.Destroy(fresh);
        }

        // ------------------------------------------------------------------ entry point

        public static CarVisual Build(CarSpec spec, PaintOption paint, bool colliders, bool interior, bool uniqueLights = true)
        {
            EnsureSharedMaterials();
            var p = new BodyProfile(spec);
            var v = new CarVisual { Profile = p };
            v.Root = new GameObject(spec.make + " " + spec.model);
            v.Paint = MaterialLibrary.CarPaint(paint);
            v.HeadLamp = MaterialLibrary.Emissive("HeadLamp", new Color(0.9f, 0.9f, 0.92f), Color.white * 0.4f, 0.95f);
            v.TailLamp = MaterialLibrary.Emissive("TailLamp", new Color(0.35f, 0.02f, 0.02f), new Color(1f, 0.02f, 0.01f) * 0.3f, 0.92f);
            v.ReverseLamp = MaterialLibrary.Emissive("ReverseLamp", new Color(0.7f, 0.7f, 0.72f), Color.black, 0.92f);

            var custom = Resources.Load<GameObject>("CarModels/" + spec.id);
            Transform bodyRoot = new GameObject("Body").transform;
            bodyRoot.SetParent(v.Root.transform, false);

            if (custom != null)
            {
                var inst = Object.Instantiate(custom, bodyRoot);
                inst.name = "CustomModel";
                v.CustomModel = true;
                foreach (var r in inst.GetComponentsInChildren<Renderer>()) v.PaintRenderers.Add(r);
                foreach (var c in inst.GetComponentsInChildren<Collider>()) Object.Destroy(c);
            }
            else
            {
                BuildBodyMesh(p, v, bodyRoot, interior);
            }

            BuildWheels(spec, v, custom != null ? FindCustomWheels(custom, bodyRoot) : null);
            BuildCameraAnchors(p, v);
            if (colliders) BuildColliders(p, v);
            return v;
        }

        static Transform[] FindCustomWheels(GameObject prefab, Transform bodyRoot)
        {
            // Custom models may name their wheels e.g. "Wheel_FL" / "wheel_front_left".
            var result = new Transform[4];
            string[][] keys =
            {
                new[] { "fl", "frontleft", "front_left", "lf" }, new[] { "fr", "frontright", "front_right", "rf" },
                new[] { "rl", "rearleft", "rear_left", "lr" }, new[] { "rr", "rearright", "rear_right" }
            };
            foreach (var t in bodyRoot.GetComponentsInChildren<Transform>())
            {
                string n = t.name.ToLowerInvariant().Replace(" ", "");
                if (!n.Contains("wheel")) continue;
                for (int i = 0; i < 4; i++)
                    foreach (var k in keys[i])
                        if (n.EndsWith(k) || n.Contains("_" + k) || n.Contains(k + "_")) result[i] = t;
            }
            return result;
        }

        // ------------------------------------------------------------------ body loft

        static List<float> Stations(BodyProfile p)
        {
            var list = new List<float>();
            var D = p.D;
            float L = p.L;
            for (float s = 0f; s < L; )
            {
                list.Add(s);
                float edge = Mathf.Min(s, L - s);
                s += edge < 0.25f ? 0.03f : 0.07f;
            }
            list.Add(L);
            float[] keys = { D.cowl, D.roofFront, D.roofRear, D.deck, D.sideGlassStart, D.sideGlassEnd, D.cockpitEnd };
            foreach (var k in keys) if (k > 0f && k < 1f) list.Add(k * L);
            if (D.bPillar > 0f) { list.Add(D.bPillar * L - 0.05f); list.Add(D.bPillar * L + 0.05f); }
            // Dense stations around wheel arches plus a split at the arch edges.
            AddArchStations(list, p.SFrontAxle, p.ArchHalfFront);
            AddArchStations(list, p.SRearAxle, p.ArchHalfRear);
            list.Sort();
            var clean = new List<float>();
            foreach (var s in list)
                if (s >= 0f && s <= L && (clean.Count == 0 || s - clean[clean.Count - 1] > 0.0008f)) clean.Add(s);
            return clean;
        }

        static void AddArchStations(List<float> list, float axle, float half)
        {
            list.Add(axle - half - 0.0015f);
            list.Add(axle - half + 0.0015f);
            list.Add(axle + half - 0.0015f);
            list.Add(axle + half + 0.0015f);
            for (float s = axle - half + 0.035f; s < axle + half - 0.02f; s += 0.035f) list.Add(s);
        }

        static Vector3[] LowerRing(BodyProfile p, float s)
        {
            var D = p.D;
            float f = s / p.L;
            float hw = p.HalfWidth(f), floor = p.Floor(f), sh = p.Shoulder(f), top = p.TopCenter(f);
            float sill = floor + 0.035f;
            float archY;
            bool frontArch;
            bool arch = p.ArchAt(s, out archY, out frontArch);
            if (arch) archY = Mathf.Min(archY, sh - 0.04f);
            float tireW = frontArch ? p.FrontTireW : p.RearTireW;
            float wellX = Mathf.Max(0.12f, hw - tireW - 0.09f);
            float tuck = D.sideTuck, sr = D.shoulderRound;
            var right = new Vector2[15];
            float floorEdge = arch ? wellX : hw * (1f - tuck) - 0.02f;
            right[0] = new Vector2(floorEdge, floor);
            right[1] = new Vector2(floorEdge, arch ? archY : floor);
            Vector2[] side =
            {
                new Vector2(1f - tuck, 0f), new Vector2(1f - tuck * 0.35f, 0.08f), new Vector2(1f, 0.25f),
                new Vector2(1f, 0.45f), new Vector2(0.995f, 0.65f), new Vector2(1f - sr * 0.25f, 0.82f),
                new Vector2(1f - sr * 0.55f, 0.93f), new Vector2(1f - sr * 0.8f, 0.985f), new Vector2(1f - sr, 1f)
            };
            for (int j = 0; j < side.Length; j++)
            {
                float y = sill + side[j].y * (sh - sill);
                if (arch && y < archY) y = archY;
                right[2 + j] = new Vector2(side[j].x * hw, y);
            }
            for (int k = 1; k <= 4; k++)
            {
                float t = k / 5f;
                right[10 + k] = new Vector2((1f - sr) * hw * (1f - t), sh + (top - sh) * (1f - (1f - t) * (1f - t)));
            }
            var ring = new Vector3[RingCount];
            float z = p.Z(s);
            ring[0] = new Vector3(0f, floor, z);
            for (int i = 0; i < 15; i++) ring[1 + i] = new Vector3(right[i].x, right[i].y, z);
            ring[16] = new Vector3(0f, top, z);
            for (int i = 0; i < 15; i++) ring[17 + i] = new Vector3(-right[14 - i].x, right[14 - i].y, z);
            return ring;
        }

        static int LowerSegmentMaterial(int e)
        {
            if (e <= 2 || e >= 29) return SubUnder;
            return SubPaint;
        }

        static bool IsTopSegment(int e) { return e >= 11 && e <= 20; }
        static bool IsUpperSide(int e) { return (e >= 5 && e <= 10) || (e >= 21 && e <= 26); }

        static float[] RingU(Vector3[] ring)
        {
            var u = new float[ring.Length + 1];
            for (int i = 1; i <= ring.Length; i++) u[i] = u[i - 1] + Vector3.Distance(ring[i - 1], ring[i % ring.Length]);
            return u;
        }

        static void LoftQuad(MeshBuilder mb, int sub, Vector3 a0, Vector3 a1, Vector3 b1, Vector3 b0,
                             Vector2 ua0, Vector2 ua1, Vector2 ub1, Vector2 ub0, bool reversed = false)
        {
            // Skip collapsed quads.
            Vector3 c1 = Vector3.Cross(b0 - a0, b1 - a0), c2 = Vector3.Cross(b1 - a0, a1 - a0);
            if (c1.sqrMagnitude < 1e-12f && c2.sqrMagnitude < 1e-12f) return;
            int i0 = mb.AddVertex(a0, Vector3.up, ua0), i1 = mb.AddVertex(a1, Vector3.up, ua1);
            int i2 = mb.AddVertex(b1, Vector3.up, ub1), i3 = mb.AddVertex(b0, Vector3.up, ub0);
            if (!reversed)
            {
                if (c1.sqrMagnitude >= 1e-12f) mb.AddTriangle(sub, i0, i3, i2);
                if (c2.sqrMagnitude >= 1e-12f) mb.AddTriangle(sub, i0, i2, i1);
            }
            else
            {
                if (c1.sqrMagnitude >= 1e-12f) mb.AddTriangle(sub, i0, i2, i3);
                if (c2.sqrMagnitude >= 1e-12f) mb.AddTriangle(sub, i0, i1, i2);
            }
        }

        static Vector3 Inset(Vector3 p, float amount, float down)
        {
            float x = p.x;
            float nx = Mathf.Sign(x) * Mathf.Max(0f, Mathf.Abs(x) - amount);
            return new Vector3(nx, p.y - down, p.z);
        }

        static void BuildBodyMesh(BodyProfile p, CarVisual v, Transform parent, bool withInterior)
        {
            var D = p.D;
            var mb = new MeshBuilder(6);
            var stations = Stations(p);

            // ---- Lower body
            Vector3[] prev = null;
            float[] prevU = null;
            float prevS = 0f;
            foreach (float s in stations)
            {
                var ring = LowerRing(p, s);
                var u = RingU(ring);
                if (prev != null)
                {
                    float fa = prevS / p.L, fb = s / p.L;
                    bool cabin = p.InCabin(fa) && p.InCabin(fb);
                    bool interiorZone = cabin && withInterior;
                    for (int e = 0; e < RingCount; e++)
                    {
                        if (cabin && IsTopSegment(e)) continue;
                        int n = (e + 1) % RingCount;
                        int sub = LowerSegmentMaterial(e);
                        LoftQuad(mb, sub, prev[e], prev[n], ring[n], ring[e],
                            new Vector2(prevU[e], prevS), new Vector2(prevU[e + 1], prevS),
                            new Vector2(u[e + 1], s), new Vector2(u[e], s));
                        if (interiorZone && IsUpperSide(e))
                        {
                            LoftQuad(mb, SubInterior, Inset(prev[e], 0.035f, 0f), Inset(prev[n], 0.035f, 0f), Inset(ring[n], 0.035f, 0f), Inset(ring[e], 0.035f, 0f),
                                Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero, true);
                        }
                    }
                    if (interiorZone)
                    {
                        // Shoulder lip that closes the gap between outer skin and door panel.
                        LoftQuad(mb, SubInterior, prev[11], Inset(prev[11], 0.035f, 0f), Inset(ring[11], 0.035f, 0f), ring[11], Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero, true);
                        LoftQuad(mb, SubInterior, prev[21], Inset(prev[21], 0.035f, 0f), Inset(ring[21], 0.035f, 0f), ring[21], Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero);
                    }
                }
                prev = ring; prevU = u; prevS = s;
            }
            // End caps
            AddCap(mb, LowerRing(p, stations[0]), true);
            AddCap(mb, LowerRing(p, stations[stations.Count - 1]), false);

            // ---- Greenhouse
            BuildGreenhouse(p, mb, stations, withInterior);

            // ---- Interior tub floor and firewall (visible through the glass)
            if (withInterior) BuildInterior(p, v, parent);

            var mesh = mb.ToMesh(p.Spec.id + "_Body", 52f);
            var go = new GameObject("Shell");
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = new[] { v.Paint, _glass, _trim, _under, _interior, _louver };
            v.PaintRenderers.Add(mr);

            // Gather exterior triangles for attaching parts onto the surface.
            var tris = new List<int>();
            tris.AddRange(mb.Triangles(SubPaint));
            tris.AddRange(mb.Triangles(SubTrim));
            tris.AddRange(mb.Triangles(SubUnder));
            var glassTris = new List<int>(mb.Triangles(SubGlass));
            var attach = new Attacher(mb.Vertices, tris, glassTris, parent);
            BuildAttachments(p, v, attach);
        }

        static void AddCap(MeshBuilder mb, Vector3[] ring, bool front)
        {
            Vector3 c = Vector3.zero;
            foreach (var q in ring) c += q;
            c /= ring.Length;
            int ci = mb.AddVertex(c, front ? Vector3.forward : Vector3.back, new Vector2(0.5f, 0.5f));
            int first = mb.VertexCount;
            for (int i = 0; i < ring.Length; i++) mb.AddVertex(ring[i], front ? Vector3.forward : Vector3.back, new Vector2(ring[i].x, ring[i].y));
            for (int i = 0; i < ring.Length; i++)
            {
                int a = first + i, b = first + (i + 1) % ring.Length;
                int sub = (i <= 2 || i >= 29) ? SubUnder : SubPaint;
                if (front) mb.AddTriangle(sub, ci, a, b);
                else mb.AddTriangle(sub, ci, b, a);
            }
        }

        // Greenhouse ring: right g0..g6, centre, left g6..g0 (15 points)
        static readonly float[] GhBaseT = { 0f, 0.02f, 0.3f, 0.55f, 0.62f, 0.78f, 0.9f };

        static Vector3[] GreenhouseRing(BodyProfile p, float s)
        {
            var D = p.D;
            float f = s / p.L;
            float hw = p.HalfWidth(f), sh = p.Shoulder(f), top = p.TopCenter(f), roof = p.RoofY(f);
            float xb = (1f - D.shoulderRound) * hw, xt = D.cabinTop * hw;
            float hr = MathUtil.SmoothStep01((roof - top) / 0.28f);
            float roofEdge = roof - 0.05f;
            var full = new Vector2[7];
            full[0] = new Vector2(xb, sh);
            full[1] = new Vector2(xb - 0.004f, sh + 0.025f);
            full[2] = new Vector2(Mathf.Lerp(xb, xt, 0.45f) + 0.012f, Mathf.Lerp(sh, roofEdge, 0.45f));
            full[3] = new Vector2(xt + 0.004f, roofEdge - 0.01f);
            full[4] = new Vector2(xt - 0.03f, roofEdge + 0.028f);
            full[5] = new Vector2(xt * 0.62f, roof - 0.012f);
            full[6] = new Vector2(xt * 0.3f, roof - 0.003f);
            var ring = new Vector3[15];
            float z = p.Z(s);
            for (int i = 0; i < 7; i++)
            {
                float t = GhBaseT[i];
                var b = new Vector2(xb * (1f - t), sh + (top - sh) * (1f - (1f - t) * (1f - t)));
                var q = Vector2.Lerp(b, full[i], hr);
                ring[i] = new Vector3(q.x, q.y, z);
                ring[14 - i] = new Vector3(-q.x, q.y, z);
            }
            ring[7] = new Vector3(0f, Mathf.Lerp(top, roof, hr), z);
            return ring;
        }

        static void BuildGreenhouse(BodyProfile p, MeshBuilder mb, List<float> stations, bool withInterior)
        {
            var D = p.D;
            float start = D.cowl * p.L, end = p.GreenhouseEnd * p.L;
            var list = new List<float>();
            foreach (var s in stations) if (s >= start - 1e-4f && s <= end + 1e-4f) list.Add(s);
            if (list.Count < 2) return;
            Vector3[] prev = null;
            float prevS = 0f;
            foreach (var s in list)
            {
                var ring = GreenhouseRing(p, s);
                if (prev != null)
                {
                    float sm = (prevS + s) * 0.5f, fm = sm / p.L;
                    bool sideGlass = fm > D.sideGlassStart && fm < D.sideGlassEnd && !(D.bPillar > 0f && Mathf.Abs(sm - D.bPillar * p.L) < 0.05f);
                    bool windshield = fm < D.roofFront || D.convertible;
                    bool rearWindow = !D.convertible && fm > D.roofRear;
                    int roofSub = windshield ? SubGlass : rearWindow ? (D.rearWindowIsEngineCover ? SubCover : SubGlass) : (D.blackRoof ? SubTrim : SubPaint);
                    int sideSub = sideGlass ? SubGlass : SubPaint;
                    int railSub = D.blackRoof ? SubTrim : SubPaint;
                    for (int e = 0; e < 14; e++)
                    {
                        int k = e < 7 ? e : 13 - e; // mirror index for the left side
                        int sub;
                        if (k == 0) sub = SubTrim;
                        else if (k <= 2) sub = sideSub;
                        else if (k == 3) sub = railSub;
                        else sub = roofSub;
                        float u0 = e / 14f, u1 = (e + 1) / 14f;
                        LoftQuad(mb, sub, prev[e], prev[e + 1], ring[e + 1], ring[e],
                            new Vector2(u0, prevS), new Vector2(u1, prevS), new Vector2(u1, s), new Vector2(u0, s));
                        if (withInterior && sub != SubGlass)
                        {
                            LoftQuad(mb, SubInterior, Inset(prev[e], 0.02f, 0.02f), Inset(prev[e + 1], 0.02f, 0.02f), Inset(ring[e + 1], 0.02f, 0.02f), Inset(ring[e], 0.02f, 0.02f),
                                Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero, true);
                        }
                    }
                }
                prev = ring;
                prevS = s;
            }
        }

        // ------------------------------------------------------------------ interior

        static void BuildInterior(BodyProfile p, CarVisual v, Transform parent)
        {
            var D = p.D;
            float L = p.L;
            var mb = new MeshBuilder(3); // 0 interior, 1 headliner-ish trim, 2 gauges
            float cowlS = D.cowl * L;
            float cabinEnd = (D.convertible ? D.cockpitEnd : D.deck) * L;
            float beltMid = p.Shoulder((D.cowl + D.roofRear) * 0.5f);
            float floorY = p.D.groundClearance + 0.12f;
            float xb = (1f - D.shoulderRound) * p.HalfWidth((D.cowl + D.deck) * 0.5f);
            // The steering wheel sits roughly under the top edge of the windshield; the hip point behind it.
            float swS = Mathf.Max(cowlS + 0.5f, D.roofFront * L - 0.05f);
            float driverX = (D.rightHandDrive ? 1f : -1f) * xb * 0.46f;
            float seatS = swS + 0.46f;
            float dashTop = Mathf.Min(beltMid + 0.02f, p.RoofY(Mathf.Min((cowlS + 0.45f) / L, p.GreenhouseEnd)) - 0.08f);

            // Floor & firewall
            mb.AddBox(0, new Vector3(0f, floorY, p.Z((cowlS + cabinEnd) * 0.5f)), new Vector3(xb * 2f - 0.05f, 0.03f, cabinEnd - cowlS));
            // Dashboard
            float dashS0 = cowlS + 0.02f, dashS1 = swS - 0.12f;
            mb.AddBox(0, new Vector3(0f, dashTop - 0.16f, p.Z((dashS0 + dashS1) * 0.5f)), new Vector3(xb * 2f - 0.06f, 0.32f, dashS1 - dashS0));
            // Instrument binnacle
            mb.AddBox(1, new Vector3(driverX, dashTop + 0.02f, p.Z(dashS1 - 0.08f)), new Vector3(0.36f, 0.07f, 0.16f));
            // Gauges
            mb.AddCylinder(2, new Vector3(driverX - 0.08f, dashTop - 0.02f, p.Z(dashS1 + 0.005f)), new Vector3(driverX - 0.08f, dashTop - 0.02f, p.Z(dashS1 + 0.01f)), 0.055f, 0.055f, 20, false, true);
            mb.AddCylinder(2, new Vector3(driverX + 0.08f, dashTop - 0.02f, p.Z(dashS1 + 0.005f)), new Vector3(driverX + 0.08f, dashTop - 0.02f, p.Z(dashS1 + 0.01f)), 0.055f, 0.055f, 20, false, true);
            // Centre console
            mb.AddBox(0, new Vector3(0f, floorY + 0.17f, p.Z((dashS1 + seatS + 0.2f) * 0.5f)), new Vector3(0.2f, 0.3f, seatS + 0.2f - dashS1));
            // Seats
            // Seats are scaled to the real headroom so they never poke through low rooflines.
            float SeatScale(float s, float baseY)
            {
                if (D.convertible) return 0.92f;
                float f = Mathf.Clamp(s / L, D.cowl, p.GreenhouseEnd);
                float room = p.RoofY(f) - 0.07f - baseY;
                return Mathf.Clamp(room / 1.02f, 0.5f, 1f);
            }
            for (int side = -1; side <= 1; side += 2)
            {
                float sx = side * xb * 0.46f;
                AddSeat(mb, new Vector3(sx, floorY, p.Z(seatS)), 0.5f, SeatScale(seatS + 0.38f, floorY));
            }
            float rearS = seatS + 0.85f;
            bool rearSeats = cabinEnd - seatS > 1.0f && !D.convertible && SeatScale(rearS + 0.3f, floorY + 0.03f) > 0.62f;
            if (rearSeats)
                for (int side = -1; side <= 1; side += 2)
                    AddSeat(mb, new Vector3(side * xb * 0.42f, floorY + 0.03f, p.Z(rearS)), 0.46f, SeatScale(rearS + 0.3f, floorY + 0.03f));

            if (D.convertible)
            {
                // Roll hoops behind the seats and windshield header.
                for (int side = -1; side <= 1; side += 2)
                {
                    float cx = side * xb * 0.46f;
                    float hz = p.Z(seatS + 0.33f);
                    float hy = beltMid + 0.3f;
                    mb.AddCylinder(1, new Vector3(cx - 0.17f, beltMid - 0.05f, hz), new Vector3(cx - 0.15f, hy, hz), 0.022f, 0.022f, 10, false, true);
                    mb.AddCylinder(1, new Vector3(cx + 0.17f, beltMid - 0.05f, hz), new Vector3(cx + 0.15f, hy, hz), 0.022f, 0.022f, 10, false, true);
                    mb.AddCylinder(1, new Vector3(cx - 0.15f, hy, hz), new Vector3(cx + 0.15f, hy, hz), 0.022f, 0.022f, 10, true, true);
                }
            }

            var go = new GameObject("Interior");
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mb.ToMesh("Interior", 40f, false);
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = new[] { _interior, _darkGlossy, _gauge };
            mr.shadowCastingMode = ShadowCastingMode.Off;

            // Steering wheel on its own transform so it can turn.
            var swPivot = new GameObject("SteeringWheel").transform;
            swPivot.SetParent(parent, false);
            swPivot.localPosition = new Vector3(driverX, dashTop - 0.05f, p.Z(swS));
            swPivot.localRotation = Quaternion.Euler(-22f, 0f, 0f);
            var swMb = new MeshBuilder(2);
            AddTorus(swMb, 0, Vector3.zero, 0.185f, 0.017f, 36, 8);
            swMb.AddCylinder(1, new Vector3(0, 0, -0.01f), new Vector3(0, 0, 0.03f), 0.055f, 0.06f, 18, true, true);
            for (int i = 0; i < 3; i++)
            {
                float a = (i == 0 ? 270f : i == 1 ? 20f : 160f) * Mathf.Deg2Rad;
                Vector3 dir = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
                swMb.AddBox(1, dir * 0.12f + new Vector3(0, 0, 0.01f), new Vector3(0.13f, 0.03f, 0.018f), Quaternion.FromToRotation(Vector3.right, dir));
            }
            swMb.AddCylinder(1, new Vector3(0, 0, 0.03f), new Vector3(0, 0, 0.35f), 0.03f, 0.04f, 10, false, false);
            var swGo = new GameObject("Wheel");
            swGo.transform.SetParent(swPivot, false);
            // Rim faces the driver (-Z); the column runs forward (+Z) into the dashboard.
            swGo.AddComponent<MeshFilter>().sharedMesh = swMb.ToMesh("SteeringWheel", 45f, false);
            swGo.AddComponent<MeshRenderer>().sharedMaterials = new[] { _interior, _darkGlossy };
            v.SteeringWheel = swPivot;

            // Cockpit camera anchor (driver's eye).
            var cam = new GameObject("CockpitCam").transform;
            cam.SetParent(v.Root.transform, false);
            float eyeY = D.convertible ? beltMid + 0.36f : Mathf.Min(p.RoofY(Mathf.Clamp((seatS - 0.05f) / L, D.cowl, p.GreenhouseEnd)) - 0.16f, beltMid + 0.42f);
            cam.localPosition = new Vector3(driverX, eyeY, p.Z(seatS + 0.05f));
            v.CockpitCamera = cam;
        }

        static void AddSeat(MeshBuilder mb, Vector3 basePos, float width, float heightScale)
        {
            // Built at nominal size, then squashed vertically (and reclined more) to fit the headroom.
            var seat = new MeshBuilder(1);
            float recline = Mathf.Lerp(-30f, -14f, Mathf.InverseLerp(0.5f, 1f, heightScale));
            seat.AddBox(0, new Vector3(0f, 0.17f, 0f), new Vector3(width, 0.12f, 0.5f));
            var rot = Quaternion.Euler(recline, 0f, 0f);
            seat.AddBox(0, new Vector3(0f, 0.52f, -0.27f), new Vector3(width, 0.66f, 0.13f), rot);
            seat.AddBox(0, new Vector3(0f, 0.92f, -0.37f), new Vector3(width * 0.5f, 0.17f, 0.1f), rot);
            seat.AddBox(0, new Vector3(-width * 0.5f + 0.04f, 0.27f, 0.02f), new Vector3(0.07f, 0.09f, 0.46f));
            seat.AddBox(0, new Vector3(width * 0.5f - 0.04f, 0.27f, 0.02f), new Vector3(0.07f, 0.09f, 0.46f));
            mb.Append(seat, Matrix4x4.TRS(basePos, Quaternion.identity, new Vector3(1f, heightScale, 1f)));
        }

        public static void AddTorus(MeshBuilder mb, int sub, Vector3 center, float major, float minor, int segMajor, int segMinor)
        {
            int baseIdx = mb.VertexCount;
            for (int i = 0; i <= segMajor; i++)
            {
                float a = i / (float)segMajor * Mathf.PI * 2f;
                Vector3 dir = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
                for (int j = 0; j <= segMinor; j++)
                {
                    float b = j / (float)segMinor * Mathf.PI * 2f;
                    Vector3 n = dir * Mathf.Cos(b) + Vector3.forward * Mathf.Sin(b);
                    mb.AddVertex(center + dir * major + n * minor, n, new Vector2(i / (float)segMajor, j / (float)segMinor));
                }
            }
            int stride = segMinor + 1;
            for (int i = 0; i < segMajor; i++)
                for (int j = 0; j < segMinor; j++)
                {
                    int a0 = baseIdx + i * stride + j, a1 = a0 + 1, b0 = a0 + stride, b1 = b0 + 1;
                    mb.AddTriangle(sub, a0, b1, b0);
                    mb.AddTriangle(sub, a0, a1, b1);
                }
        }

        // ------------------------------------------------------------------ attachments

        sealed class Attacher
        {
            readonly List<Vector3> _verts;
            readonly List<int> _tris, _glass;
            public readonly Transform Parent;
            public readonly MeshBuilder Paint = new MeshBuilder(1);
            public readonly MeshBuilder Dark = new MeshBuilder(1);
            public readonly MeshBuilder Glossy = new MeshBuilder(1);
            public readonly MeshBuilder Chrome = new MeshBuilder(1);
            public readonly MeshBuilder Head = new MeshBuilder(1);
            public readonly MeshBuilder Tail = new MeshBuilder(1);
            public readonly MeshBuilder Reverse = new MeshBuilder(1);
            public readonly MeshBuilder Lens = new MeshBuilder(1);
            public readonly MeshBuilder Grille = new MeshBuilder(1);
            public readonly MeshBuilder Louver = new MeshBuilder(1);

            public Attacher(List<Vector3> verts, List<int> tris, List<int> glass, Transform parent)
            {
                _verts = verts; _tris = tris; _glass = glass; Parent = parent;
            }

            public bool Hit(Vector3 origin, Vector3 dir, out Vector3 point, out Vector3 normal, bool includeGlass = false)
            {
                float d;
                var ray = new Ray(origin, dir.normalized);
                bool ok = MeshRaycaster.Raycast(_verts, _tris, ray, 20f, out d, out normal);
                if (includeGlass)
                {
                    float d2; Vector3 n2;
                    if (MeshRaycaster.Raycast(_verts, _glass, ray, ok ? d : 20f, out d2, out n2)) { d = d2; normal = n2; ok = true; }
                }
                point = ok ? ray.origin + ray.direction * d : origin;
                return ok;
            }
        }

        static void BuildAttachments(BodyProfile p, CarVisual v, Attacher at)
        {
            var D = p.D;
            var spec = p.Spec;
            float L = p.L;
            float zF = p.Z(0f), zR = p.Z(L);

            // ---------- Headlights
            float hy = D.headlightY > 0f ? D.headlightY : Mathf.Lerp(D.noseY, D.hoodFrontY, 0.5f);
            float hwFront = p.HalfWidth(0.16f / L);
            for (int side = -1; side <= 1; side += 2)
            {
                switch (D.headlights)
                {
                    case HeadlightStyle.Round:
                    case HeadlightStyle.Oval:
                    {
                        float x = D.headlights == HeadlightStyle.Round ? side * hwFront * 0.74f : side * p.W * 0.5f * 0.66f;
                        Vector3 pt, n;
                        if (at.Hit(new Vector3(x, hy, zF + 2f), Vector3.back, out pt, out n))
                        {
                            float r = D.headlights == HeadlightStyle.Round ? 0.088f : 0.092f;
                            var rot = Quaternion.LookRotation(n, Vector3.up);
                            Vector3 scale = D.headlights == HeadlightStyle.Oval ? new Vector3(1.0f, 1.25f, 1f) : Vector3.one;
                            AddOrientedDisc(at.Chrome, pt + n * 0.005f, rot, r + 0.012f, 0.025f, scale);
                            AddOrientedDisc(at.Head, pt + n * 0.016f, rot, r * 0.78f, 0.012f, scale);
                            AddOrientedDisc(at.Dark, pt + n * 0.019f, rot, r * 0.42f, 0.006f, scale);
                            AddOrientedDisc(at.Lens, pt + n * 0.03f, rot, r + 0.004f, 0.006f, scale);
                            v.HeadlightPoints.Add(pt + n * 0.06f);
                        }
                        break;
                    }
                    default:
                    {
                        float xi = side * hwFront * 0.30f, xo = side * hwFront * 0.86f;
                        if (D.headlights == HeadlightStyle.Rect) { xi = side * hwFront * 0.45f; }
                        var pts = SampleStrip(at, xi, xo, hy, zF + 2f, Vector3.back, 5);
                        if (pts != null)
                        {
                            AddStrip(at.Dark, pts, 0.085f, 0.03f, 0f);
                            AddStrip(at.Head, pts, 0.016f, 0.012f, 0.026f);           // DRL strip (top)
                            AddStrip(at.Glossy, pts, 0.045f, 0.012f, -0.01f);
                            AddStrip(at.Lens, pts, 0.095f, 0.004f, 0f, 0.022f);
                            Vector3 mid = pts[pts.Length / 2].point;
                            AddOrientedDisc(at.Head, mid + pts[pts.Length / 2].normal * 0.016f, Quaternion.LookRotation(pts[pts.Length / 2].normal), 0.022f, 0.01f, Vector3.one);
                            v.HeadlightPoints.Add(mid + pts[pts.Length / 2].normal * 0.06f);
                        }
                        break;
                    }
                }
            }

            // ---------- Grille and intakes
            BuildGrille(p, at, zF);

            // ---------- Taillights
            float ty = D.taillightY > 0f ? D.taillightY : Mathf.Lerp(D.tailBottom, D.tailY, 0.72f);
            float hwRear = p.HalfWidth((L - 0.12f) / L);
            switch (D.taillights)
            {
                case TaillightStyle.FullWidthBar:
                {
                    var pts = SampleStrip(at, -hwRear * 0.93f, hwRear * 0.93f, ty, zR - 2f, Vector3.forward, 13);
                    if (pts != null) { AddStrip(at.Tail, pts, 0.028f, 0.015f, 0f); AddStrip(at.Dark, pts, 0.05f, 0.008f, 0f); }
                    for (int side = -1; side <= 1; side += 2)
                    {
                        var corner = SampleStrip(at, side * hwRear * 0.62f, side * hwRear * 0.93f, ty - 0.035f, zR - 2f, Vector3.forward, 4);
                        if (corner != null) AddStrip(at.Tail, corner, 0.03f, 0.014f, 0f);
                    }
                    break;
                }
                case TaillightStyle.QuadRound:
                    for (int side = -1; side <= 1; side += 2)
                        foreach (float fx in new[] { 0.52f, 0.8f })
                        {
                            Vector3 pt, n;
                            if (at.Hit(new Vector3(side * hwRear * fx, ty, zR - 2f), Vector3.forward, out pt, out n))
                            {
                                var rot = Quaternion.LookRotation(n);
                                AddOrientedDisc(at.Chrome, pt + n * 0.004f, rot, 0.072f, 0.02f, Vector3.one);
                                AddOrientedDisc(at.Tail, pt + n * 0.014f, rot, 0.058f, 0.012f, Vector3.one);
                                AddOrientedDisc(at.Dark, pt + n * 0.02f, rot, 0.026f, 0.004f, Vector3.one);
                            }
                        }
                    break;
                case TaillightStyle.TriBar:
                    for (int side = -1; side <= 1; side += 2)
                    {
                        var housing = SampleStrip(at, side * hwRear * 0.5f, side * hwRear * 0.9f, ty, zR - 2f, Vector3.forward, 4);
                        if (housing != null) AddStrip(at.Dark, housing, 0.17f, 0.012f, 0f);
                        foreach (float fx in new[] { 0.58f, 0.70f, 0.82f })
                        {
                            Vector3 pt, n;
                            if (at.Hit(new Vector3(side * hwRear * fx, ty, zR - 2f), Vector3.forward, out pt, out n))
                                at.Tail.AddBox(0, pt + n * 0.014f, new Vector3(0.032f, 0.14f, 0.02f), Quaternion.LookRotation(n));
                        }
                    }
                    break;
                case TaillightStyle.YShape:
                    for (int side = -1; side <= 1; side += 2)
                    {
                        var a = SampleStrip(at, side * hwRear * 0.42f, side * hwRear * 0.95f, ty + 0.02f, zR - 2f, Vector3.forward, 5);
                        var b = SampleStrip(at, side * hwRear * 0.65f, side * hwRear * 0.95f, ty - 0.045f, zR - 2f, Vector3.forward, 4);
                        if (a != null) AddStrip(at.Tail, a, 0.022f, 0.014f, 0f);
                        if (b != null) AddStrip(at.Tail, b, 0.02f, 0.014f, 0f);
                        if (a != null) AddStrip(at.Dark, a, 0.11f, 0.008f, -0.02f);
                    }
                    break;
                case TaillightStyle.Vertical:
                    for (int side = -1; side <= 1; side += 2)
                    {
                        Vector3 pt, n;
                        if (at.Hit(new Vector3(side * hwRear * 0.86f, ty, zR - 2f), Vector3.forward, out pt, out n))
                        {
                            var rot = Quaternion.LookRotation(n);
                            at.Chrome.AddBox(0, pt + n * 0.006f, new Vector3(0.14f, 0.27f, 0.02f), rot);
                            at.Tail.AddBox(0, pt + n * 0.016f, new Vector3(0.12f, 0.16f, 0.02f), rot);
                            at.Reverse.AddBox(0, pt + n * 0.016f + Vector3.down * 0.105f, new Vector3(0.12f, 0.045f, 0.02f), rot);
                        }
                    }
                    break;
                default:
                    for (int side = -1; side <= 1; side += 2)
                    {
                        var pts = SampleStrip(at, side * hwRear * 0.42f, side * hwRear * 0.95f, ty, zR - 2f, Vector3.forward, 6);
                        if (pts != null)
                        {
                            AddStrip(at.Dark, pts, 0.075f, 0.012f, 0f);
                            AddStrip(at.Tail, pts, 0.03f, 0.018f, 0.012f);
                            AddStrip(at.Tail, pts, 0.012f, 0.018f, -0.022f);
                        }
                    }
                    break;
            }
            // Reverse lights in the rear bumper.
            if (D.taillights != TaillightStyle.Vertical)
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector3 pt, n;
                    if (at.Hit(new Vector3(side * hwRear * 0.55f, Mathf.Lerp(D.tailBottom, ty, 0.35f), zR - 2f), Vector3.forward, out pt, out n))
                        at.Reverse.AddBox(0, pt + n * 0.008f, new Vector3(0.09f, 0.025f, 0.02f), Quaternion.LookRotation(n));
                }
            v.TaillightPoints.Add(new Vector3(-hwRear * 0.7f, ty, zR - 0.05f));
            v.TaillightPoints.Add(new Vector3(hwRear * 0.7f, ty, zR - 0.05f));

            // ---------- Mirrors
            {
                float sm = D.cowl * L + 0.12f, fm = sm / L;
                float belt = p.Shoulder(fm);
                float hw = p.HalfWidth(fm);
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector3 c = new Vector3(side * (hw + 0.075f), belt + 0.11f, p.Z(sm) - 0.03f);
                    at.Paint.AddSphere(0, c, new Vector3(0.105f, 0.062f, 0.055f), 14, 8);
                    at.Dark.AddBox(0, new Vector3(side * (hw - 0.01f), belt + 0.07f, p.Z(sm) - 0.02f), new Vector3(0.12f, 0.03f, 0.07f), Quaternion.Euler(0, 0, side * 25f));
                    at.Chrome.AddBox(0, c + new Vector3(0, 0, -0.052f), new Vector3(0.17f, 0.095f, 0.008f), Quaternion.identity);
                }
            }

            // ---------- Exhausts
            BuildExhausts(p, v, at, zR);

            // ---------- Licence plates
            BuildPlates(p, v, at, zF, zR, ty);

            // ---------- Hood vents and louvers
            if (D.hoodVents)
                for (int side = -1; side <= 1; side += 2)
                {
                    float sv = D.cowl * L * 0.58f;
                    Vector3 pt, n;
                    if (at.Hit(new Vector3(side * 0.24f, 4f, p.Z(sv)), Vector3.down, out pt, out n))
                        at.Dark.AddBox(0, pt + n * 0.002f, new Vector3(0.24f, 0.012f, 0.1f), Quaternion.FromToRotation(Vector3.up, n));
                }
            if (D.engineLouvers)
            {
                float s0 = D.deck * L + 0.08f, s1 = L - 0.22f;
                Vector3 pt, n;
                if (s1 > s0 && at.Hit(new Vector3(0f, 4f, p.Z((s0 + s1) * 0.5f)), Vector3.down, out pt, out n))
                    at.Louver.AddBox(0, pt + n * 0.004f, new Vector3(p.W * 0.3f, 0.01f, (s1 - s0) * 0.7f), Quaternion.FromToRotation(Vector3.up, n));
            }

            // ---------- Spoilers
            BuildSpoiler(p, v, at, zR);

            // ---------- Spare wheel (G-Class)
            if (D.spareWheel)
            {
                var tire = spec.tireRear;
                var holder = new GameObject("SpareWheel").transform;
                holder.SetParent(at.Parent, false);
                holder.localPosition = new Vector3(0f, Mathf.Lerp(D.tailBottom, D.tailY, 0.55f), zR - tire.Width * 0.5f - 0.03f);
                holder.localRotation = Quaternion.Euler(0f, 90f, 0f);
                var mf = holder.gameObject.AddComponent<MeshFilter>();
                mf.sharedMesh = WheelMeshBuilder.GetWheelMesh(tire, D);
                holder.gameObject.AddComponent<MeshRenderer>().sharedMaterials = new[] { _rubber, RimMaterial(D), _disc, _under };
            }

            // Emit attachment meshes.
            Emit(at.Paint, "Paint", v.Paint, at.Parent, v);
            Emit(at.Dark, "Trim", _trim, at.Parent, null);
            Emit(at.Glossy, "Gloss", _darkGlossy, at.Parent, null);
            Emit(at.Chrome, "Chrome", _chrome, at.Parent, null);
            Emit(at.Head, "HeadLamps", v.HeadLamp, at.Parent, null, false);
            Emit(at.Tail, "TailLamps", v.TailLamp, at.Parent, null, false);
            Emit(at.Reverse, "ReverseLamps", v.ReverseLamp, at.Parent, null, false);
            Emit(at.Lens, "Lenses", _lens, at.Parent, null, false);
            Emit(at.Grille, "Grille", _grille, at.Parent, null);
            Emit(at.Louver, "Louvers", _louver, at.Parent, null);
        }

        static void Emit(MeshBuilder mb, string name, Material mat, Transform parent, CarVisual paintOwner, bool shadows = true)
        {
            if (mb.IsEmpty) return;
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mb.ToMesh(name, 40f);
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            if (paintOwner != null) paintOwner.PaintRenderers.Add(mr);
        }

        struct SurfacePoint { public Vector3 point, normal; }

        static SurfacePoint[] SampleStrip(Attacher at, float x0, float x1, float y, float zOrigin, Vector3 dir, int count)
        {
            var pts = new List<SurfacePoint>();
            for (int i = 0; i < count; i++)
            {
                float x = Mathf.Lerp(x0, x1, i / (float)(count - 1));
                Vector3 pt, n;
                if (at.Hit(new Vector3(x, y, zOrigin), dir, out pt, out n)) pts.Add(new SurfacePoint { point = pt, normal = n });
            }
            return pts.Count >= 2 ? pts.ToArray() : null;
        }

        /// <summary>Band of given height following surface points, extruded along the normals.</summary>
        static void AddStrip(MeshBuilder mb, SurfacePoint[] pts, float height, float depth, float yOffset, float extraOut = 0f)
        {
            for (int i = 0; i < pts.Length - 1; i++)
            {
                var a = pts[i]; var b = pts[i + 1];
                Vector3 upA = Vector3.ProjectOnPlane(Vector3.up, a.normal).normalized;
                Vector3 upB = Vector3.ProjectOnPlane(Vector3.up, b.normal).normalized;
                Vector3 pa = a.point + upA * yOffset + a.normal * (depth + extraOut);
                Vector3 pb = b.point + upB * yOffset + b.normal * (depth + extraOut);
                Vector3 ba = a.point + upA * yOffset - a.normal * 0.01f;
                Vector3 bb = b.point + upB * yOffset - b.normal * 0.01f;
                float h = height * 0.5f;
                Vector3 a0 = pa - upA * h, a1 = pa + upA * h, b0 = pb - upB * h, b1 = pb + upB * h;
                // Front face: orientation chosen so it faces along the surface normal.
                Vector3 n = Vector3.Cross(a1 - a0, b0 - a0);
                bool flip = Vector3.Dot(n, a.normal) < 0f;
                if (!flip) mb.AddQuad(0, a0, a1, b1, b0); else mb.AddQuad(0, b0, b1, a1, a0);
                // Top and bottom faces back into the body.
                Vector3 ta0 = ba + upA * h, tb0 = bb + upB * h, la0 = ba - upA * h, lb0 = bb - upB * h;
                if (!flip) { mb.AddQuad(0, a1, ta0, tb0, b1); mb.AddQuad(0, la0, a0, b0, lb0); }
                else { mb.AddQuad(0, b1, tb0, ta0, a1); mb.AddQuad(0, lb0, b0, a0, la0); }
                if (i == 0) { if (!flip) mb.AddQuad(0, la0, ta0, a1, a0); else mb.AddQuad(0, a0, a1, ta0, la0); }
                if (i == pts.Length - 2) { if (!flip) mb.AddQuad(0, b0, b1, tb0, lb0); else mb.AddQuad(0, lb0, tb0, b1, b0); }
            }
        }

        static void AddOrientedDisc(MeshBuilder mb, Vector3 center, Quaternion rot, float radius, float depth, Vector3 scale)
        {
            var local = new MeshBuilder(1);
            local.AddCylinder(0, new Vector3(0, 0, -depth), Vector3.zero, radius, radius, 24, false, true);
            mb.Append(local, Matrix4x4.TRS(center, rot, scale));
        }

        static void BuildGrille(BodyProfile p, Attacher at, float zF)
        {
            var D = p.D;
            float hwF = p.HalfWidth(0.1f / p.L);
            float gy = Mathf.Lerp(D.bumperBottom, D.noseY, 0.48f);
            Vector3 pt, n;
            switch (D.grille)
            {
                case GrilleStyle.Kidney:
                    for (int side = -1; side <= 1; side += 2)
                    {
                        float ky = Mathf.Lerp(D.bumperBottom, D.noseY, 0.62f);
                        if (at.Hit(new Vector3(side * 0.14f, ky, zF + 2f), Vector3.back, out pt, out n))
                        {
                            var rot = Quaternion.LookRotation(n, Vector3.up);
                            at.Glossy.AddBox(0, pt + n * 0.01f, new Vector3(0.25f, 0.36f, 0.04f), rot);
                            at.Grille.AddBox(0, pt + n * 0.028f, new Vector3(0.21f, 0.32f, 0.01f), rot);
                        }
                    }
                    if (at.Hit(new Vector3(0f, D.bumperBottom + 0.09f, zF + 2f), Vector3.back, out pt, out n))
                        at.Grille.AddBox(0, pt + n * 0.006f, new Vector3(hwF * 0.9f, 0.09f, 0.02f), Quaternion.LookRotation(n));
                    break;
                case GrilleStyle.Slats:
                    if (at.Hit(new Vector3(0f, Mathf.Lerp(D.noseY, D.hoodFrontY, 0.35f), zF + 2f), Vector3.back, out pt, out n))
                    {
                        var rot = Quaternion.LookRotation(n);
                        at.Chrome.AddBox(0, pt + n * 0.005f, new Vector3(hwF * 0.95f, 0.30f, 0.03f), rot);
                        at.Dark.AddBox(0, pt + n * 0.016f, new Vector3(hwF * 0.88f, 0.26f, 0.02f), rot);
                        for (int i = 0; i < 15; i++)
                        {
                            float x = Mathf.Lerp(-hwF * 0.42f, hwF * 0.42f, i / 14f);
                            at.Chrome.AddBox(0, pt + n * 0.03f + rot * new Vector3(x, 0, 0), new Vector3(0.012f, 0.25f, 0.02f), rot);
                        }
                    }
                    break;
                case GrilleStyle.None:
                    break;
                default:
                {
                    float w = D.grille == GrilleStyle.Trapezoid ? hwF * 1.25f : D.grille == GrilleStyle.Honeycomb ? hwF * 1.15f : hwF * 1.05f;
                    float h = D.grille == GrilleStyle.Trapezoid ? 0.24f : 0.15f;
                    if (at.Hit(new Vector3(0f, gy, zF + 2f), Vector3.back, out pt, out n))
                    {
                        var rot = Quaternion.LookRotation(n, Vector3.up);
                        at.Glossy.AddBox(0, pt + n * 0.004f, new Vector3(w + 0.03f, h + 0.03f, 0.03f), rot);
                        at.Grille.AddBox(0, pt + n * 0.012f, new Vector3(w, h, 0.02f), rot);
                        if (p.D.grilleStripe)
                        {
                            var stripe = MaterialLibrary.Emissive("GTIStripe", new Color(0.7f, 0.02f, 0.03f), Color.black, 0.6f);
                            var mb = new MeshBuilder(1);
                            Vector3 sp, sn;
                            if (at.Hit(new Vector3(0f, D.noseY + 0.02f, zF + 2f), Vector3.back, out sp, out sn))
                                mb.AddBox(0, sp + sn * 0.006f, new Vector3(hwF * 1.7f, 0.012f, 0.01f), Quaternion.LookRotation(sn));
                            Emit(mb, "Stripe", stripe, at.Parent, null);
                        }
                    }
                    break;
                }
            }
            // Lower side intakes.
            if (D.style != BodyStyle.BoxySUV)
                for (int side = -1; side <= 1; side += 2)
                    if (at.Hit(new Vector3(side * hwF * 0.72f, D.bumperBottom + 0.1f, zF + 2f), Vector3.back, out pt, out n))
                        at.Grille.AddBox(0, pt + n * 0.006f, new Vector3(0.24f, 0.09f, 0.02f), Quaternion.LookRotation(n));
        }

        static void BuildExhausts(BodyProfile p, CarVisual v, Attacher at, float zR)
        {
            var D = p.D;
            float hwR = p.HalfWidth((p.L - 0.1f) / p.L);
            var positions = new List<Vector3>();
            float y = D.exhaustHigh ? Mathf.Lerp(D.tailBottom, D.tailY, 0.55f) : D.tailBottom + 0.06f;
            if (D.sideExhaust)
            {
                float sx = p.SRearAxle - p.ArchHalfRear - 0.12f;
                for (int side = -1; side <= 1; side += 2)
                    for (int k = 0; k < 2; k++)
                    {
                        var tip = new GameObject("Exhaust").transform;
                        tip.SetParent(at.Parent, false);
                        float x = side * (p.HalfWidth(sx / p.L) + 0.01f);
                        tip.localPosition = new Vector3(x, D.groundClearance + 0.12f, p.Z(sx + k * 0.1f));
                        tip.localRotation = Quaternion.LookRotation(new Vector3(side, 0, 0));
                        at.Chrome.AddCylinder(0, tip.localPosition - new Vector3(side * 0.12f, 0, 0), tip.localPosition, 0.04f, 0.042f, 16, false, false);
                        at.Dark.AddDisc(0, tip.localPosition - new Vector3(side * 0.02f, 0, 0), new Vector3(side, 0, 0), Vector3.up, Vector3.forward, 0.034f, 16);
                        v.ExhaustTips.Add(tip);
                    }
                return;
            }
            int count = Mathf.Max(1, D.exhaustCount);
            if (D.exhaustCentral)
            {
                for (int i = 0; i < count; i++) positions.Add(new Vector3((i - (count - 1) * 0.5f) * 0.13f, y, 0f));
            }
            else
            {
                int perSide = Mathf.Max(1, count / 2);
                for (int side = -1; side <= 1; side += 2)
                    for (int k = 0; k < perSide; k++)
                        positions.Add(new Vector3(side * (hwR * 0.62f + k * 0.11f), y, 0f));
            }
            foreach (var pos in positions)
            {
                Vector3 pt, n;
                Vector3 origin = new Vector3(pos.x, pos.y, zR - 2f);
                float z = at.Hit(origin, Vector3.forward, out pt, out n) ? pt.z - 0.03f : zR - 0.02f;
                var tip = new GameObject("Exhaust").transform;
                tip.SetParent(at.Parent, false);
                tip.localPosition = new Vector3(pos.x, pos.y, z);
                tip.localRotation = Quaternion.LookRotation(Vector3.back);
                float r = D.exhaustCentral ? 0.045f : 0.042f;
                at.Chrome.AddCylinder(0, new Vector3(pos.x, pos.y, z + 0.25f), new Vector3(pos.x, pos.y, z), r * 0.92f, r, 18, false, false);
                at.Dark.AddDisc(0, new Vector3(pos.x, pos.y, z + 0.02f), Vector3.back, Vector3.up, Vector3.right, r * 0.85f, 18);
                v.ExhaustTips.Add(tip);
            }
            // Diffuser
            Vector3 dpt, dn;
            if (at.Hit(new Vector3(0f, D.tailBottom + 0.03f, zR - 2f), Vector3.forward, out dpt, out dn))
                at.Dark.AddBox(0, dpt + new Vector3(0, -0.01f, 0.1f), new Vector3(hwR * 1.3f, 0.06f, 0.3f), Quaternion.Euler(-8f, 0f, 0f));
        }

        static void BuildPlates(BodyProfile p, CarVisual v, Attacher at, float zF, float zR, float ty)
        {
            var spec = p.Spec;
            bool us = spec.make == "Ford";
            bool jp = spec.make == "Toyota" || spec.make == "Nissan" || spec.make == "Honda" || spec.make == "Mazda";
            Vector2 size = us ? new Vector2(0.305f, 0.152f) : jp ? new Vector2(0.33f, 0.165f) : new Vector2(0.52f, 0.11f);
            int seed = Mathf.Abs(spec.id.GetHashCode());
            string text = us ? ("RD " + (seed % 9000 + 1000)) : jp ? ("RD-" + (seed % 90 + 10) + " " + (seed % 89 + 10)) : ("RD " + (seed % 900 + 100) + " " + (char)('A' + seed % 20));
            var tex = ProceduralTextures.PlateTexture(text, !us && !jp);
            var mat = MaterialLibrary.Lit("Plate", Color.white, 0.55f, 0.1f);
            mat.SetTexture("_BaseMap", tex);
            var mb = new MeshBuilder(1);
            Vector3 pt, n;
            if (at.Hit(new Vector3(0f, p.D.bumperBottom + 0.13f, zF + 2f), Vector3.back, out pt, out n))
                AddPlate(mb, pt + n * 0.012f, Quaternion.LookRotation(n), size);
            float ry = Mathf.Lerp(p.D.tailBottom, ty, 0.42f);
            if (p.D.spareWheel) ry = p.D.tailBottom + 0.12f;
            if (at.Hit(new Vector3(0f, ry, zR - 2f), Vector3.forward, out pt, out n))
                AddPlate(mb, pt + n * 0.012f, Quaternion.LookRotation(n), size);
            Emit(mb, "Plates", mat, at.Parent, null);
        }

        static void AddPlate(MeshBuilder mb, Vector3 c, Quaternion rot, Vector2 size)
        {
            Vector3 r = rot * Vector3.right * size.x * 0.5f, u = rot * Vector3.up * size.y * 0.5f;
            // Face points along +forward of rot (outwards).
            Vector3 a = c - r - u, b = c - r + u, cc = c + r + u, d = c + r - u;
            // Mirror UVs because we look at the face from the outside (texture reads left-to-right).
            mb.AddQuad(0, d, cc, b, a, new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0));
        }

        static void BuildSpoiler(BodyProfile p, CarVisual v, Attacher at, float zR)
        {
            var D = p.D;
            float L = p.L;
            Vector3 pt, n;
            switch (D.spoiler)
            {
                case SpoilerStyle.Ducktail:
                    if (at.Hit(new Vector3(0f, 4f, zR + 0.12f), Vector3.down, out pt, out n))
                        at.Paint.AddBox(0, pt + new Vector3(0, 0.02f, -0.02f), new Vector3(p.W * 0.62f, 0.03f, 0.14f), Quaternion.Euler(-12f, 0, 0));
                    break;
                case SpoilerStyle.ActiveLip:
                {
                    float sz = L - 0.2f;
                    if (at.Hit(new Vector3(0f, 4f, p.Z(sz)), Vector3.down, out pt, out n))
                    {
                        var go = new GameObject("ActiveSpoiler");
                        go.transform.SetParent(at.Parent, false);
                        go.transform.localPosition = pt + n * 0.006f;
                        var mb = new MeshBuilder(1);
                        mb.AddBox(0, new Vector3(0, 0.008f, -0.07f), new Vector3(p.W * 0.62f, 0.016f, 0.15f), Quaternion.Euler(-4f, 0, 0));
                        go.AddComponent<MeshFilter>().sharedMesh = mb.ToMesh("Spoiler", 40f);
                        var mr = go.AddComponent<MeshRenderer>();
                        mr.sharedMaterial = v.Paint;
                        v.PaintRenderers.Add(mr);
                        v.ActiveSpoiler = go.transform;
                    }
                    break;
                }
                case SpoilerStyle.BigWing:
                case SpoilerStyle.PedestalWing:
                {
                    bool big = D.spoiler == SpoilerStyle.BigWing;
                    float sz = L - (big ? 0.16f : 0.2f);
                    float span = p.W * (big ? 0.84f : 0.78f);
                    float height = big ? 0.25f : 0.13f;
                    float chord = big ? 0.26f : 0.2f;
                    if (at.Hit(new Vector3(0f, 4f, p.Z(sz)), Vector3.down, out pt, out n))
                    {
                        Vector3 top = pt + Vector3.up * height;
                        var wingMb = big ? at.Glossy : at.Paint;
                        wingMb.AddBox(0, top, new Vector3(span, 0.03f, chord), Quaternion.Euler(-7f, 0, 0));
                        for (int side = -1; side <= 1; side += 2)
                        {
                            Vector3 basePt = pt + new Vector3(side * span * 0.32f, 0, 0);
                            Vector3 sp, sn;
                            if (at.Hit(basePt + Vector3.up * 3f, Vector3.down, out sp, out sn)) basePt = sp;
                            at.Dark.AddBox(0, (basePt + top + new Vector3(side * span * 0.32f, 0, 0)) * 0.5f, new Vector3(0.025f, (top.y - basePt.y) + 0.02f, chord * 0.6f), Quaternion.identity);
                            if (big) at.Glossy.AddBox(0, top + new Vector3(side * span * 0.5f, 0.02f, 0), new Vector3(0.012f, 0.12f, chord * 1.15f), Quaternion.identity);
                        }
                    }
                    break;
                }
                case SpoilerStyle.RoofLip:
                {
                    if (D.style == BodyStyle.Hatchback)
                    {
                        float sz = D.roofRear * L + 0.02f;
                        if (at.Hit(new Vector3(0f, 4f, p.Z(sz)), Vector3.down, out pt, out n, true))
                            at.Paint.AddBox(0, pt + new Vector3(0, 0.0f, -0.12f), new Vector3(p.W * 0.66f, 0.025f, 0.22f), Quaternion.Euler(-6f, 0, 0));
                    }
                    else if (at.Hit(new Vector3(0f, 4f, zR + 0.1f), Vector3.down, out pt, out n))
                        at.Glossy.AddBox(0, pt + new Vector3(0, 0.012f, -0.01f), new Vector3(p.W * 0.6f, 0.02f, 0.08f), Quaternion.Euler(-10f, 0, 0));
                    break;
                }
            }
        }

        // ------------------------------------------------------------------ wheels, cameras, colliders

        static void BuildWheels(CarSpec spec, CarVisual v, Transform[] custom)
        {
            var d = spec.design;
            var rim = RimMaterial(d);
            var cal = CaliperMaterial(d.caliperColor);
            var wheelsRoot = new GameObject("Wheels").transform;
            wheelsRoot.SetParent(v.Root.transform, false);
            for (int i = 0; i < 4; i++)
            {
                bool front = i < 2, left = i % 2 == 0;
                var tire = front ? spec.tireFront : spec.tireRear;
                float track = front ? spec.trackFrontM : spec.trackRearM;
                Vector3 pos = new Vector3((left ? -0.5f : 0.5f) * track, tire.Radius, (front ? 0.5f : -0.5f) * spec.wheelbaseM);
                if (custom != null && custom[i] != null)
                {
                    // Re-parent the custom model's wheel under a pivot so physics can drive it.
                    var pivot = new GameObject("Wheel" + i).transform;
                    pivot.SetParent(wheelsRoot, false);
                    pivot.localPosition = v.Root.transform.InverseTransformPoint(custom[i].position);
                    var spin = new GameObject("Spin").transform;
                    spin.SetParent(pivot, false);
                    custom[i].SetParent(spin, true);
                    v.WheelPivots[i] = pivot;
                    v.WheelSpinners[i] = spin;
                    continue;
                }
                var parts = WheelMeshBuilder.Build(wheelsRoot, "Wheel" + (front ? "F" : "R") + (left ? "L" : "R"), tire, d, left,
                    _rubber, rim, _disc, cal, _under);
                parts.Pivot.localPosition = pos;
                v.WheelPivots[i] = parts.Pivot;
                v.WheelSpinners[i] = parts.Spinner;
            }
        }

        static void BuildCameraAnchors(BodyProfile p, CarVisual v)
        {
            var D = p.D;
            var hood = new GameObject("HoodCam").transform;
            hood.SetParent(v.Root.transform, false);
            hood.localPosition = new Vector3(0f, p.TopCenter(D.cowl) + 0.14f, p.Z(D.cowl * p.L + 0.05f));
            v.HoodCamera = hood;
            var bumper = new GameObject("BumperCam").transform;
            bumper.SetParent(v.Root.transform, false);
            bumper.localPosition = new Vector3(0f, Mathf.Max(0.35f, D.noseY - 0.05f), p.Z(0f) + 0.05f);
            v.BumperCamera = bumper;
            if (v.CockpitCamera == null)
            {
                var cam = new GameObject("CockpitCam").transform;
                cam.SetParent(v.Root.transform, false);
                cam.localPosition = new Vector3(-0.36f, p.Spec.heightM - 0.17f, p.Z((D.cowl + D.roofFront) * 0.5f * p.L + 0.9f));
                v.CockpitCamera = cam;
            }
        }

        static void BuildColliders(BodyProfile p, CarVisual v)
        {
            var D = p.D;
            var go = new GameObject("Colliders");
            go.transform.SetParent(v.Root.transform, false);
            float belt = p.Shoulder((D.cowl + D.deck) * 0.5f);
            float bottom = D.groundClearance + 0.06f;
            var lower = go.AddComponent<BoxCollider>();
            lower.center = new Vector3(0f, (bottom + belt) * 0.5f, p.Z(p.L * 0.5f));
            lower.size = new Vector3(p.W * 0.95f, Mathf.Max(0.2f, belt - bottom), p.L * 0.97f);
            lower.sharedMaterial = _bodyPhysics;
            v.Colliders.Add(lower);
            if (!D.convertible)
            {
                var cabin = go.AddComponent<BoxCollider>();
                float s0 = D.roofFront * p.L - 0.25f, s1 = D.roofRear * p.L + 0.25f;
                cabin.center = new Vector3(0f, (belt + p.H) * 0.5f - 0.02f, p.Z((s0 + s1) * 0.5f));
                cabin.size = new Vector3(p.W * D.cabinTop * 0.95f, Mathf.Max(0.1f, p.H - belt - 0.04f), s1 - s0);
                cabin.sharedMaterial = _bodyPhysics;
                v.Colliders.Add(cabin);
            }
        }
    }
}
