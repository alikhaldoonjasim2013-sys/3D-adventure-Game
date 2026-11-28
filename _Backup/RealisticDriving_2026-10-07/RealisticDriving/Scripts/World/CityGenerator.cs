using System.Collections.Generic;
using UnityEngine;

namespace RealisticDriving
{
    /// <summary>
    /// Procedurally builds a downtown grid city: asphalt, kerbs and pavements, lane markings,
    /// crosswalks, buildings with real-scale facades, parks, trees, street lamps, working traffic
    /// signals, boundary barriers and a distant skyline.
    /// </summary>
    public class CityGenerator : MonoBehaviour
    {
        public RoadNetwork Roads { get; private set; }
        public Vector3 SpawnPosition { get; private set; }
        public Quaternion SpawnRotation { get; private set; }

        const int Blocks = 9;
        const float Spacing = 100f;
        const float LaneWidth = 3.5f;
        const float KerbHeight = 0.15f;
        const float Pavement = 4.5f;
        public const int PropsLayer = 11;

        System.Random rng;
        Transform staticRoot, dynamicRoot;

        Material asphalt, pavement, grass, roof, paintWhite, paintYellow, bark, metal, darkMetal, lampHead, barrier;
        Material[] facades;
        Material[] leaves;
        Material redOn, redOff, amberOn, amberOff, greenOn, greenOff;
        Mesh lampMesh, signalPoleMesh;
        Mesh[] treeMeshes;

        readonly List<Light> lampLights = new List<Light>();
        readonly List<SignalHead> signalHeads = new List<SignalHead>();
        float signalTimer, lampTimer;

        class SignalHead
        {
            public int i, j, dir;
            public Renderer red, amber, green;
            public Signal shown = (Signal)(-1);
        }

        float R() => (float)rng.NextDouble();
        float R(float a, float b) => a + (b - a) * (float)rng.NextDouble();

        public static CityGenerator Generate(int seed)
        {
            var go = new GameObject("City");
            var city = go.AddComponent<CityGenerator>();
            city.Build(seed);
            return city;
        }

        void Build(int seed)
        {
            rng = new System.Random(seed);
            Roads = new RoadNetwork(Blocks + 1, Blocks + 1, Spacing, LaneWidth, 2);
            WorldState.Roads = Roads;

            staticRoot = new GameObject("Static").transform;
            staticRoot.SetParent(transform, false);
            dynamicRoot = new GameObject("Dynamic").transform;
            dynamicRoot.SetParent(transform, false);

            CreateMaterials();
            BuildGround();
            BuildMarkings();
            BuildBlocks();
            BuildSignals();
            BuildBarriers();
            BuildSkyline();

            StaticBatchingUtility.Combine(staticRoot.gameObject);

            float hw = Roads.roadWidth * 0.5f;
            int mid = Blocks / 2;
            SpawnPosition = Roads.NodePos(mid, mid) + Vector3.forward * (hw + 14f) + Roads.LaneOffset(0, 1) + Vector3.up * 0.05f;
            SpawnRotation = Quaternion.LookRotation(Vector3.forward);
        }

        // ------------------------------------------------------------------ materials

        void CreateMaterials()
        {
            ProceduralTextures.Asphalt(1024, out var aAlb, out var aNrm);
            asphalt = MaterialLibrary.LitTextured("Asphalt", aAlb, aNrm, 0.32f, 0.6f);
            ProceduralTextures.Concrete(512, out var cAlb, out var cNrm);
            pavement = MaterialLibrary.LitTextured("Pavement", cAlb, cNrm, 0.22f, 0.8f);
            grass = MaterialLibrary.LitTextured("Grass", ProceduralTextures.Grass(512), null, 0.08f);
            roof = MaterialLibrary.LitTextured("Roof", ProceduralTextures.Gravel(256), null, 0.12f);
            paintWhite = MaterialLibrary.Lit("LinePaintWhite", new Color(0.82f, 0.82f, 0.8f), 0.38f);
            paintYellow = MaterialLibrary.Lit("LinePaintYellow", new Color(0.85f, 0.62f, 0.08f), 0.38f);
            bark = MaterialLibrary.Lit("Bark", new Color(0.16f, 0.12f, 0.09f), 0.1f);
            metal = MaterialLibrary.Lit("PoleMetal", new Color(0.22f, 0.23f, 0.24f), 0.45f, 0.8f);
            darkMetal = MaterialLibrary.Lit("SignalHousing", new Color(0.04f, 0.04f, 0.04f), 0.35f, 0.3f);
            barrier = MaterialLibrary.LitTextured("Barrier", cAlb, cNrm, 0.15f, 0.8f, new Color(0.85f, 0.85f, 0.83f));
            lampHead = MaterialLibrary.Emissive("StreetLampHead", new Color(0.9f, 0.9f, 0.85f), Color.black, 0.6f);

            leaves = new[]
            {
                MaterialLibrary.Lit("Leaves0", new Color(0.12f, 0.2f, 0.06f), 0.12f),
                MaterialLibrary.Lit("Leaves1", new Color(0.16f, 0.24f, 0.07f), 0.12f),
                MaterialLibrary.Lit("Leaves2", new Color(0.1f, 0.17f, 0.07f), 0.12f),
            };

            facades = new Material[5];
            for (int s = 0; s < facades.Length; s++)
            {
                ProceduralTextures.Facade(s, 100 + s * 17, 512, out var alb, out var emi);
                facades[s] = MaterialLibrary.Facade("Facade" + s, alb, emi);
            }

            redOn = MaterialLibrary.Emissive("SigRedOn", new Color(0.6f, 0.05f, 0.03f), new Color(14f, 0.6f, 0.2f), 0.9f);
            redOff = MaterialLibrary.Lit("SigRedOff", new Color(0.12f, 0.02f, 0.02f), 0.9f);
            amberOn = MaterialLibrary.Emissive("SigAmberOn", new Color(0.6f, 0.4f, 0.03f), new Color(12f, 6f, 0.2f), 0.9f);
            amberOff = MaterialLibrary.Lit("SigAmberOff", new Color(0.12f, 0.08f, 0.02f), 0.9f);
            greenOn = MaterialLibrary.Emissive("SigGreenOn", new Color(0.05f, 0.6f, 0.3f), new Color(0.3f, 12f, 5f), 0.9f);
            greenOff = MaterialLibrary.Lit("SigGreenOff", new Color(0.02f, 0.1f, 0.06f), 0.9f);

            BuildPropMeshes();
        }

        void BuildPropMeshes()
        {
            // street lamp: pole + arm toward +Z + head (submesh 1 = lamp)
            var lb = new MeshBuilder(2);
            lb.AddCylinder(0, Vector3.zero, 0.13f, 0.6f, 12, Quaternion.identity);
            lb.AddCylinder(0, Vector3.zero, 0.09f, 8.2f, 12, Quaternion.identity, true, 0.07f);
            lb.AddBox(0, new Vector3(0, 8.1f, 1.1f), new Vector3(0.09f, 0.09f, 2.3f));
            lb.AddBox(0, new Vector3(0, 8.12f, 2.35f), new Vector3(0.38f, 0.14f, 0.75f));
            lb.AddBox(1, new Vector3(0, 8.04f, 2.35f), new Vector3(0.3f, 0.03f, 0.62f));
            lampMesh = lb.ToMesh("StreetLamp");

            // traffic-signal pole with mast arm toward -X (over the road) in local space
            var sb = new MeshBuilder(1);
            sb.AddCylinder(0, Vector3.zero, 0.14f, 6.4f, 12, Quaternion.identity, true, 0.11f);
            sb.AddBox(0, new Vector3(-3.4f, 6.1f, 0), new Vector3(6.8f, 0.12f, 0.12f));
            signalPoleMesh = sb.ToMesh("SignalPole");

            treeMeshes = new Mesh[3];
            for (int t = 0; t < treeMeshes.Length; t++)
            {
                var tb = new MeshBuilder(2);
                float trunkH = 2.6f + t * 0.5f;
                tb.AddCylinder(0, Vector3.zero, 0.17f, trunkH + 1.2f, 8, Quaternion.identity, true, 0.08f);
                int blobs = 5 + t;
                for (int b = 0; b < blobs; b++)
                {
                    float a = b / (float)blobs * Mathf.PI * 2f + t;
                    float rr = b == 0 ? 0f : R(0.8f, 1.6f);
                    var c = new Vector3(Mathf.Cos(a) * rr, trunkH + 1.6f + R(-0.4f, 1.4f), Mathf.Sin(a) * rr);
                    float s = R(1.3f, 2.1f);
                    tb.AddSphere(1, c, new Vector3(s, s * R(0.75f, 0.95f), s), 10, 7, 0.16f, t * 31 + b);
                }
                treeMeshes[t] = tb.ToMesh("Tree" + t);
            }
        }

        // ------------------------------------------------------------------ ground & roads

        void BuildGround()
        {
            float ex = Roads.HalfExtentX + 16f, ez = Roads.HalfExtentZ + 16f;
            var mb = new MeshBuilder(1);
            float uvs = 1f / 6f;
            mb.AddQuad(0, new Vector3(-ex, 0, -ez), new Vector3(-ex, 0, ez), new Vector3(ex, 0, ez), new Vector3(ex, 0, -ez),
                new Vector2(-ex, -ez) * uvs, new Vector2(-ex, ez) * uvs, new Vector2(ex, ez) * uvs, new Vector2(ex, -ez) * uvs);
            var road = MakeStatic("Asphalt", mb.ToMesh("Asphalt"), new[] { asphalt });
            road.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var col = road.AddComponent<BoxCollider>();
            col.center = new Vector3(0, -0.5f, 0);
            col.size = new Vector3(ex * 2f, 1f, ez * 2f);

            var gb = new MeshBuilder(1);
            float g = 3500f, guv = 1f / 10f;
            gb.AddQuad(0, new Vector3(-g, -0.03f, -g), new Vector3(-g, -0.03f, g), new Vector3(g, -0.03f, g), new Vector3(g, -0.03f, -g),
                new Vector2(-g, -g) * guv, new Vector2(-g, g) * guv, new Vector2(g, g) * guv, new Vector2(g, -g) * guv);
            var ground = MakeStatic("Grass", gb.ToMesh("Ground"), new[] { grass });
            ground.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var gcol = ground.AddComponent<BoxCollider>();
            gcol.center = new Vector3(0, -0.53f, 0);
            gcol.size = new Vector3(g * 2f, 1f, g * 2f);
        }

        static void Stripe(MeshBuilder mb, int sub, Vector3 a, Vector3 b, float width)
        {
            Vector3 dir = (b - a).normalized;
            Vector3 side = Vector3.Cross(dir, Vector3.up) * (width * 0.5f);
            float y = 0.012f;
            a.y = y; b.y = y;
            mb.AddQuad(sub, a + side, b + side, b - side, a - side);
        }

        void BuildMarkings()
        {
            var mb = new MeshBuilder(2); // 0 white, 1 yellow
            float hw = Roads.roadWidth * 0.5f;
            for (int i = 0; i < Roads.nodesX; i++)
            {
                for (int j = 0; j < Roads.nodesZ; j++)
                {
                    for (int dir = 0; dir < 2; dir++) // north and east edges from each node
                    {
                        int ni = i + RoadNetwork.DirDx[dir], nj = j + RoadNetwork.DirDz[dir];
                        if (!Roads.InBounds(ni, nj)) continue;
                        Vector3 A = Roads.NodePos(i, j), B = Roads.NodePos(ni, nj);
                        Vector3 d = RoadNetwork.DirVectors[dir];
                        Vector3 right = RoadNetwork.Right(dir);
                        Vector3 s = A + d * (hw + 4.6f), e = B - d * (hw + 4.6f);
                        float len = Vector3.Distance(s, e);

                        // double yellow centre line
                        Stripe(mb, 1, s + right * 0.13f, e + right * 0.13f, 0.11f);
                        Stripe(mb, 1, s - right * 0.13f, e - right * 0.13f, 0.11f);
                        // edge lines
                        Stripe(mb, 0, s + right * (hw - 0.3f), e + right * (hw - 0.3f), 0.13f);
                        Stripe(mb, 0, s - right * (hw - 0.3f), e - right * (hw - 0.3f), 0.13f);
                        // dashed lane dividers (3 m dash, 9 m gap)
                        for (float t = 1f; t + 3f < len; t += 12f)
                        {
                            foreach (float side in new[] { -1f, 1f })
                            {
                                Vector3 off = right * (side * LaneWidth);
                                Stripe(mb, 0, s + d * t + off, s + d * (t + 3f) + off, 0.12f);
                            }
                        }
                        // stop lines (right half of each approach)
                        Vector3 stopB = B - d * (hw + 4.2f);
                        Stripe(mb, 0, stopB + right * 0.3f, stopB + right * (hw - 0.2f), 0.45f);
                        Vector3 stopA = A + d * (hw + 4.2f);
                        Stripe(mb, 0, stopA - right * 0.3f, stopA - right * (hw - 0.2f), 0.45f);
                        // zebra crosswalks at both ends
                        foreach (var (node, sign) in new[] { (A, 1f), (B, -1f) })
                        {
                            Vector3 c0 = node + d * sign * (hw + 0.8f), c1 = node + d * sign * (hw + 3.8f);
                            for (float lat = -hw + 0.6f; lat < hw - 0.4f; lat += 1.1f)
                                Stripe(mb, 0, c0 + right * lat, c1 + right * lat, 0.55f);
                        }
                    }
                }
            }
            var go = MakeStatic("Markings", mb.ToMesh("Markings", false, false), new[] { paintWhite, paintYellow });
            go.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        // ------------------------------------------------------------------ blocks

        void BuildBlocks()
        {
            float hw = Roads.roadWidth * 0.5f;
            float maxDist = Roads.HalfExtentX * 1.2f;
            for (int bi = 0; bi < Roads.nodesX - 1; bi++)
            {
                for (int bj = 0; bj < Roads.nodesZ - 1; bj++)
                {
                    Vector3 min = Roads.NodePos(bi, bj) + new Vector3(hw, 0, hw);
                    Vector3 max = Roads.NodePos(bi + 1, bj + 1) - new Vector3(hw, 0, hw);
                    Vector3 centre = (min + max) * 0.5f;
                    Vector3 size = max - min;
                    float downtown = 1f - Mathf.Clamp01(new Vector2(centre.x, centre.z).magnitude / maxDist);

                    // raised pavement slab with kerb
                    var slab = new MeshBuilder(1);
                    slab.AddBox(0, new Vector3(centre.x, KerbHeight * 0.5f, centre.z), new Vector3(size.x, KerbHeight, size.z), 3f, true);
                    var slabGo = MakeStatic("Block_" + bi + "_" + bj, slab.ToMesh("Slab"), new[] { pavement });
                    var bc = slabGo.AddComponent<BoxCollider>();
                    bc.center = new Vector3(centre.x, KerbHeight * 0.5f - 0.5f, centre.z);
                    bc.size = new Vector3(size.x, KerbHeight + 1f, size.z);

                    float roll = R();
                    bool park = (roll < 0.1f && downtown < 0.85f) || (bi == Blocks / 2 && bj == Blocks / 2 - 1);
                    Vector3 lotMin = min + new Vector3(Pavement, 0, Pavement), lotMax = max - new Vector3(Pavement, 0, Pavement);
                    if (park) BuildPark(lotMin, lotMax);
                    else BuildBuildings(lotMin, lotMax, downtown);

                    BuildStreetFurniture(min, max);
                }
            }
        }

        void BuildPark(Vector3 min, Vector3 max)
        {
            var mb = new MeshBuilder(1);
            float y = KerbHeight + 0.01f;
            float uv = 1f / 8f;
            mb.AddQuad(0, new Vector3(min.x, y, min.z), new Vector3(min.x, y, max.z), new Vector3(max.x, y, max.z), new Vector3(max.x, y, min.z),
                new Vector2(min.x, min.z) * uv, new Vector2(min.x, max.z) * uv, new Vector2(max.x, max.z) * uv, new Vector2(max.x, min.z) * uv);
            var g = MakeStatic("Park", mb.ToMesh("ParkGrass"), new[] { grass });
            g.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            int trees = rng.Next(14, 26);
            for (int t = 0; t < trees; t++)
            {
                var p = new Vector3(R(min.x + 3, max.x - 3), KerbHeight, R(min.z + 3, max.z - 3));
                PlaceTree(p, R(0.8f, 1.35f));
            }
        }

        void PlaceTree(Vector3 p, float scale)
        {
            int v = rng.Next(treeMeshes.Length);
            var go = MakeStatic("Tree", treeMeshes[v], new[] { bark, leaves[rng.Next(leaves.Length)] });
            go.transform.position = p;
            go.transform.rotation = Quaternion.Euler(0, R(0, 360), 0);
            go.transform.localScale = Vector3.one * scale;
            go.layer = PropsLayer;
            var cap = go.AddComponent<CapsuleCollider>();
            cap.radius = 0.25f;
            cap.height = 4f;
            cap.center = new Vector3(0, 2f, 0);
        }

        void BuildBuildings(Vector3 min, Vector3 max, float downtown)
        {
            float w = max.x - min.x, d = max.z - min.z;
            int sx = rng.Next(1, 4), sz = rng.Next(1, 4);
            if (downtown > 0.7f && R() < 0.5f) { sx = 1; sz = rng.Next(1, 3); }
            float[] xs = Splits(min.x, w, sx), zs = Splits(min.z, d, sz);
            for (int ix = 0; ix < sx; ix++)
            {
                for (int iz = 0; iz < sz; iz++)
                {
                    float x0 = xs[ix], x1 = xs[ix + 1], z0 = zs[iz], z1 = zs[iz + 1];
                    float gap = R() < 0.4f ? R(1.5f, 4f) : 0.3f;
                    if (ix > 0) x0 += gap * 0.5f;
                    if (ix < sx - 1) x1 -= gap * 0.5f;
                    if (iz > 0) z0 += gap * 0.5f;
                    if (iz < sz - 1) z1 -= gap * 0.5f;

                    float h;
                    float r = R();
                    if (downtown > 0.75f) h = r < 0.35f ? R(120f, 230f) : R(45f, 120f);
                    else if (downtown > 0.5f) h = r < 0.15f ? R(80f, 140f) : R(25f, 70f);
                    else if (downtown > 0.25f) h = R(14f, 40f);
                    else h = R(9f, 24f);
                    h = Mathf.Round(h / ProceduralTextures.FacadeFloorHeight) * ProceduralTextures.FacadeFloorHeight;
                    h = Mathf.Max(h, ProceduralTextures.FacadeFloorHeight * 2f);

                    int style;
                    if (h > 90f) style = R() < 0.6f ? 0 : 3;
                    else if (h > 40f) style = new[] { 0, 1, 3, 4 }[rng.Next(4)];
                    else style = new[] { 1, 2, 2, 4 }[rng.Next(4)];

                    var c = new Vector3((x0 + x1) * 0.5f, KerbHeight, (z0 + z1) * 0.5f);
                    var size = new Vector3(x1 - x0, h, z1 - z0);
                    if (h > 70f && R() < 0.55f)
                    {
                        float podium = Mathf.Round(R(12f, 22f) / ProceduralTextures.FacadeFloorHeight) * ProceduralTextures.FacadeFloorHeight;
                        Building(c, new Vector3(size.x, podium, size.z), style == 0 ? 1 : 4);
                        float shrink = R(0.6f, 0.8f);
                        Building(c + Vector3.up * podium, new Vector3(size.x * shrink, h - podium, size.z * shrink), style);
                    }
                    else Building(c, size, style);
                }
            }
        }

        float[] Splits(float start, float length, int parts)
        {
            var a = new float[parts + 1];
            a[0] = start;
            a[parts] = start + length;
            for (int i = 1; i < parts; i++) a[i] = start + length * (i / (float)parts) + R(-0.08f, 0.08f) * length / parts;
            return a;
        }

        /// <summary>Box building, base centred at 'baseCentre', with facades scaled to real floor heights.</summary>
        void Building(Vector3 baseCentre, Vector3 size, int style)
        {
            var mb = new MeshBuilder(2);
            float hx = size.x * 0.5f, hz = size.z * 0.5f, h = size.y;
            float tileW = ProceduralTextures.FacadeBays * ProceduralTextures.FacadeBayWidth;
            float tileH = ProceduralTextures.FacadeFloors * ProceduralTextures.FacadeFloorHeight;
            float uOff = rng.Next(0, 4) * 0.25f;
            float vOff = rng.Next(0, 4) * 0.25f;
            Vector3[] c =
            {
                new Vector3(-hx, 0, -hz), new Vector3(hx, 0, -hz), new Vector3(hx, 0, hz), new Vector3(-hx, 0, hz)
            };
            for (int s = 0; s < 4; s++)
            {
                Vector3 a = c[s], b = c[(s + 1) % 4];
                float len = Vector3.Distance(a, b);
                float u1 = uOff + len / tileW;
                float v1 = vOff + h / tileH;
                // faces wind clockwise viewed from outside: bottom-a, top-a, top-b, bottom-b
                mb.AddQuad(0, a, a + Vector3.up * h, b + Vector3.up * h, b,
                    new Vector2(uOff, vOff), new Vector2(uOff, v1), new Vector2(u1, v1), new Vector2(u1, vOff));
            }
            float ruv = 1f / 6f;
            mb.AddQuad(1, new Vector3(-hx, h, -hz), new Vector3(-hx, h, hz), new Vector3(hx, h, hz), new Vector3(hx, h, -hz),
                new Vector2(-hx, -hz) * ruv, new Vector2(-hx, hz) * ruv, new Vector2(hx, hz) * ruv, new Vector2(hx, -hz) * ruv);
            // parapet and rooftop plant
            mb.AddBox(1, new Vector3(0, h + 0.5f, -hz + 0.15f), new Vector3(size.x, 1f, 0.3f));
            mb.AddBox(1, new Vector3(0, h + 0.5f, hz - 0.15f), new Vector3(size.x, 1f, 0.3f));
            mb.AddBox(1, new Vector3(-hx + 0.15f, h + 0.5f, 0), new Vector3(0.3f, 1f, size.z));
            mb.AddBox(1, new Vector3(hx - 0.15f, h + 0.5f, 0), new Vector3(0.3f, 1f, size.z));
            int units = rng.Next(0, 4);
            for (int u = 0; u < units; u++)
            {
                var us = new Vector3(R(2f, 6f), R(1.5f, 3.5f), R(2f, 6f));
                if (us.x > size.x * 0.6f || us.z > size.z * 0.6f) continue;
                mb.AddBox(1, new Vector3(R(-hx + us.x, hx - us.x) * 0.7f, h + us.y * 0.5f, R(-hz + us.z, hz - us.z) * 0.7f), us);
            }

            var go = MakeStatic("Building", mb.ToMesh("Building"), new[] { facades[style], roof });
            go.transform.position = baseCentre;
            var col = go.AddComponent<BoxCollider>();
            col.center = new Vector3(0, h * 0.5f, 0);
            col.size = size;
        }

        void BuildStreetFurniture(Vector3 min, Vector3 max)
        {
            // walk around the block perimeter; lamps every ~33 m, street trees in between
            for (int side = 0; side < 4; side++)
            {
                Vector3 a, b, outward;
                switch (side)
                {
                    case 0: a = new Vector3(min.x, 0, min.z); b = new Vector3(max.x, 0, min.z); outward = Vector3.back; break;
                    case 1: a = new Vector3(max.x, 0, min.z); b = new Vector3(max.x, 0, max.z); outward = Vector3.right; break;
                    case 2: a = new Vector3(max.x, 0, max.z); b = new Vector3(min.x, 0, max.z); outward = Vector3.forward; break;
                    default: a = new Vector3(min.x, 0, max.z); b = new Vector3(min.x, 0, min.z); outward = Vector3.left; break;
                }
                float len = Vector3.Distance(a, b);
                Vector3 dir = (b - a).normalized;
                int lamps = 3;
                for (int k = 0; k < lamps; k++)
                {
                    float t = (k + 0.5f) / lamps * len;
                    Vector3 p = a + dir * t - outward * 0.7f + Vector3.up * KerbHeight;
                    PlaceLamp(p, outward);
                    if (k < lamps - 1)
                    {
                        Vector3 tp = a + dir * (t + len / lamps * 0.5f) - outward * 1.4f + Vector3.up * KerbHeight;
                        PlaceTree(tp, R(0.7f, 1.0f));
                    }
                }
            }
        }

        void PlaceLamp(Vector3 p, Vector3 facing)
        {
            var go = MakeStatic("StreetLamp", lampMesh, new[] { metal, lampHead });
            go.transform.position = p;
            go.transform.rotation = Quaternion.LookRotation(facing);
            go.layer = PropsLayer;
            var col = go.AddComponent<CapsuleCollider>();
            col.radius = 0.15f;
            col.height = 8f;
            col.center = new Vector3(0, 4f, 0);

            var lgo = new GameObject("LampLight");
            lgo.transform.SetParent(dynamicRoot, false);
            lgo.transform.position = p + facing * 2.35f + Vector3.up * 7.9f;
            lgo.transform.rotation = Quaternion.Euler(90f, 0, 0);
            var l = lgo.AddComponent<Light>();
            l.type = LightType.Spot;
            l.spotAngle = 125f;
            l.innerSpotAngle = 60f;
            l.range = 22f;
            l.intensity = 22f;
            l.color = new Color(1f, 0.82f, 0.62f);
            l.shadows = LightShadows.None;
            l.enabled = false;
            lampLights.Add(l);
        }

        // ------------------------------------------------------------------ signals

        void BuildSignals()
        {
            float hw = Roads.roadWidth * 0.5f;
            for (int i = 0; i < Roads.nodesX; i++)
            {
                for (int j = 0; j < Roads.nodesZ; j++)
                {
                    if (!Roads.IsSignalised(i, j)) continue;
                    Vector3 node = Roads.NodePos(i, j);
                    for (int dir = 0; dir < 4; dir++)
                    {
                        // approach heading 'dir' into the node: pole on the near-right corner
                        Vector3 d = RoadNetwork.DirVectors[dir];
                        Vector3 right = RoadNetwork.Right(dir);
                        Vector3 polePos = node - d * (hw + 2.2f) + right * (hw + 1.2f) + Vector3.up * KerbHeight;
                        var pole = MakeStatic("SignalPole", signalPoleMesh, new[] { metal });
                        pole.layer = PropsLayer;
                        pole.transform.position = polePos;
                        // local +X = right, so the mast arm (local -X) reaches over the lanes
                        pole.transform.rotation = Quaternion.LookRotation(Vector3.Cross(right, Vector3.up), Vector3.up);
                        var pc = pole.AddComponent<CapsuleCollider>();
                        pc.radius = 0.16f; pc.height = 6.4f; pc.center = new Vector3(0, 3.2f, 0);

                        Vector3 headPos = polePos - right * 5.2f + Vector3.up * 5.35f;
                        signalHeads.Add(BuildHead(headPos, -d, i, j, dir));
                    }
                }
            }
        }

        SignalHead BuildHead(Vector3 pos, Vector3 facing, int i, int j, int dir)
        {
            var root = new GameObject("SignalHead");
            root.transform.SetParent(dynamicRoot, false);
            root.transform.position = pos;
            root.transform.rotation = Quaternion.LookRotation(facing);
            root.layer = PropsLayer;
            var hb = new MeshBuilder(1);
            hb.AddBox(0, Vector3.zero, new Vector3(0.38f, 1.05f, 0.3f));
            hb.AddBox(0, new Vector3(0, 0, -0.02f), new Vector3(0.6f, 1.25f, 0.05f)); // backplate
            for (int k = 0; k < 3; k++) hb.AddBox(0, new Vector3(0, 0.33f - k * 0.33f + 0.1f, 0.22f), new Vector3(0.3f, 0.04f, 0.16f)); // visors
            root.AddComponent<MeshFilter>().sharedMesh = hb.ToMesh("SignalHousing");
            root.AddComponent<MeshRenderer>().sharedMaterial = darkMetal;

            var head = new SignalHead { i = i, j = j, dir = dir };
            head.red = Lens(root.transform, 0.33f, redOff);
            head.amber = Lens(root.transform, 0f, amberOff);
            head.green = Lens(root.transform, -0.33f, greenOff);
            return head;
        }

        static Mesh lensMesh;

        Renderer Lens(Transform parent, float y, Material m)
        {
            if (lensMesh == null)
            {
                var lb = new MeshBuilder(1);
                lb.AddSphere(0, Vector3.zero, new Vector3(0.12f, 0.12f, 0.05f), 14, 8);
                lensMesh = lb.ToMesh("Lens");
            }
            var go = new GameObject("Lens");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0, y, 0.16f);
            go.layer = PropsLayer;
            go.AddComponent<MeshFilter>().sharedMesh = lensMesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return r;
        }

        // ------------------------------------------------------------------ boundary & skyline

        void BuildBarriers()
        {
            float ex = Roads.HalfExtentX + 2.5f, ez = Roads.HalfExtentZ + 2.5f;
            var mb = new MeshBuilder(1);
            // jersey-style barrier: wide base, narrow top
            void Wall(Vector3 c, Vector3 size)
            {
                mb.AddBox(0, c + Vector3.up * 0.2f, new Vector3(size.x, 0.4f, size.z), 3f);
                Vector3 top = new Vector3(Mathf.Max(0.25f, size.x * (size.x < 1 ? 0.45f : 1f)), 0.7f, Mathf.Max(0.25f, size.z * (size.z < 1 ? 0.45f : 1f)));
                mb.AddBox(0, c + Vector3.up * 0.75f, top, 3f);
            }
            Wall(new Vector3(0, 0, ez), new Vector3(ex * 2f, 1.1f, 0.6f));
            Wall(new Vector3(0, 0, -ez), new Vector3(ex * 2f, 1.1f, 0.6f));
            Wall(new Vector3(ex, 0, 0), new Vector3(0.6f, 1.1f, ez * 2f));
            Wall(new Vector3(-ex, 0, 0), new Vector3(0.6f, 1.1f, ez * 2f));
            var go = MakeStatic("Barriers", mb.ToMesh("Barriers"), new[] { barrier });
            foreach (var (c, s) in new[] { (new Vector3(0, 1f, ez), new Vector3(ex * 2f, 2f, 0.6f)), (new Vector3(0, 1f, -ez), new Vector3(ex * 2f, 2f, 0.6f)), (new Vector3(ex, 1f, 0), new Vector3(0.6f, 2f, ez * 2f)), (new Vector3(-ex, 1f, 0), new Vector3(0.6f, 2f, ez * 2f)) })
            {
                var bc = go.AddComponent<BoxCollider>();
                bc.center = c;
                bc.size = s;
            }
        }

        void BuildSkyline()
        {
            float inner = Roads.HalfExtentX + 160f;
            for (float a = 0; a < 360f; a += R(3f, 6f))
            {
                float dist = inner + R(0f, 500f);
                var p = new Vector3(Mathf.Cos(a * Mathf.Deg2Rad) * dist, 0, Mathf.Sin(a * Mathf.Deg2Rad) * dist);
                float h = R() < 0.25f ? R(80f, 220f) : R(20f, 70f);
                h = Mathf.Round(h / ProceduralTextures.FacadeFloorHeight) * ProceduralTextures.FacadeFloorHeight;
                int style = h > 80f ? (R() < 0.6f ? 0 : 3) : rng.Next(1, 5);
                float w = R(20f, 50f);
                Building(p, new Vector3(w, h, w * R(0.6f, 1.4f)), style);
            }
        }

        GameObject MakeStatic(string name, Mesh mesh, Material[] mats)
        {
            var go = new GameObject(name);
            go.transform.SetParent(staticRoot, false);
            go.isStatic = true;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = mats;
            return go;
        }

        // ------------------------------------------------------------------ runtime

        public void SetNight(float night)
        {
            Color window = new Color(1.25f, 1.1f, 0.95f) * night * 1.4f;
            foreach (var f in facades) MaterialLibrary.SetEmission(f, window);
            MaterialLibrary.SetEmission(lampHead, new Color(1f, 0.8f, 0.55f) * 14f * night);
            lampTimer = 0f;
            if (night < 0.5f) foreach (var l in lampLights) l.enabled = false;
        }

        readonly List<(float, Light)> sortBuffer = new List<(float, Light)>();

        void Update()
        {
            signalTimer -= Time.deltaTime;
            if (signalTimer <= 0f)
            {
                signalTimer = 0.2f;
                float t = Time.time;
                foreach (var h in signalHeads)
                {
                    var s = Roads.GetSignal(h.i, h.j, h.dir, t);
                    if (s == h.shown) continue;
                    h.shown = s;
                    h.red.sharedMaterial = s == Signal.Red ? redOn : redOff;
                    h.amber.sharedMaterial = s == Signal.Yellow ? amberOn : amberOff;
                    h.green.sharedMaterial = s == Signal.Green ? greenOn : greenOff;
                }
            }

            // enable only the street lights nearest the camera (keeps the Forward+ light count sane)
            lampTimer -= Time.deltaTime;
            if (lampTimer <= 0f && WorldState.NightFactor > 0.5f)
            {
                lampTimer = 0.5f;
                var cam = Camera.main;
                if (cam == null) return;
                Vector3 cp = cam.transform.position;
                sortBuffer.Clear();
                foreach (var l in lampLights) sortBuffer.Add(((l.transform.position - cp).sqrMagnitude, l));
                sortBuffer.Sort((x, y) => x.Item1.CompareTo(y.Item1));
                for (int i = 0; i < sortBuffer.Count; i++) sortBuffer[i].Item2.enabled = i < 56 && sortBuffer[i].Item1 < 260f * 260f;
            }
        }
    }
}
