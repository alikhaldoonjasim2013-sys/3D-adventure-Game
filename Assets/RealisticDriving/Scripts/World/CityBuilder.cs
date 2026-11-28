using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace RealisticDriving
{
    /// <summary>Output of the city generator.</summary>
    public sealed class CityWorld
    {
        public GameObject Root;
        public CityLayout Layout;
        public PropFactory Props;
        public readonly List<Material> FacadeMaterials = new List<Material>();
        public readonly List<Material> NightEmissive = new List<Material>();
        public readonly List<SignalIntersection> Intersections = new List<SignalIntersection>();
        public readonly List<Pose> ParkingSpots = new List<Pose>();
        public Texture2D Minimap;
        public float MinimapHalfSize;
        public RoadNetwork Network;
    }

    /// <summary>Signal poles of one intersection grouped by axis (0 = north-south traffic, 1 = east-west).</summary>
    public sealed class SignalIntersection
    {
        public int I, J;
        public Vector3 Center;
        public readonly List<SignalHeadSet>[] Axis = { new List<SignalHeadSet>(), new List<SignalHeadSet>() };
    }

    /// <summary>Groups geometry by material and flushes it into a single multi-submesh renderer.</summary>
    sealed class MeshBatch
    {
        readonly Dictionary<Material, MeshBuilder> _parts = new Dictionary<Material, MeshBuilder>();
        readonly List<Material> _order = new List<Material>();

        public MeshBuilder Get(Material m)
        {
            MeshBuilder mb;
            if (!_parts.TryGetValue(m, out mb))
            {
                mb = new MeshBuilder(1);
                _parts[m] = mb;
                _order.Add(m);
            }
            return mb;
        }

        public GameObject Flush(string name, Transform parent, bool shadows = true)
        {
            if (_order.Count == 0) return null;
            var all = new MeshBuilder(_order.Count);
            for (int i = 0; i < _order.Count; i++)
                all.Append(_parts[_order[i]], Matrix4x4.identity, new[] { i });
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.isStatic = true;
            go.AddComponent<MeshFilter>().sharedMesh = all.ToMesh(name);
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = _order.ToArray();
            mr.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            _parts.Clear();
            _order.Clear();
            return go;
        }
    }

    /// <summary>
    /// Generates the drivable city: streets with baked lane markings and crosswalks, curbs and
    /// sidewalks, avenue medians, buildings with storefronts and setbacks, parks, parking lots,
    /// signals, street lamps, trees, the ring highway with barriers, terrain and distant hills.
    /// </summary>
    public sealed class CityBuilder
    {
        public float Progress { get; private set; }
        public string Status { get; private set; }
        public CityWorld Result { get; private set; }

        CityLayout L;
        Transform _root, _roads, _blocks, _props, _colliders, _highway;
        PropFactory _pf;
        Material _street, _avenue, _highwayMat, _crossStreet, _crossAvenue, _asphalt, _sidewalk, _curb, _grass, _dirt,
                 _storefront, _roof, _parapet, _barrier, _rail, _line, _aviation, _plaza;
        readonly Dictionary<FacadeStyle, Material> _facades = new Dictionary<FacadeStyle, Material>();
        PhysicsMaterial _pmAsphalt, _pmConcrete, _pmGrass;
        FastRandom _rnd;

        public IEnumerator Build(CityLayout layout)
        {
            L = layout;
            _rnd = new FastRandom(layout.Seed);
            Result = new CityWorld { Layout = layout };
            Status = "Synthesizing materials"; Progress = 0.02f;
            yield return null;
            CreatePhysicsMaterials();
            CreateMaterials();
            Progress = 0.2f;
            yield return null;
            Status = "Creating facade textures";
            foreach (FacadeStyle s in System.Enum.GetValues(typeof(FacadeStyle)))
            {
                var set = ProceduralTextures.Facade(s);
                var m = MaterialLibrary.Lit("Facade_" + s, Color.white, 1f, 0f, LitFeature.Normal | LitFeature.MaskMap | LitFeature.Emission);
                MaterialLibrary.WithTextures(m, set.Albedo, set.Normal, set.Mask, set.Emission, null, 0.6f);
                m.SetColor("_EmissionColor", Color.black);
                _facades[s] = m;
                Result.FacadeMaterials.Add(m);
                Progress += 0.04f;
                yield return null;
            }
            Result.FacadeMaterials.Add(_storefront);

            _root = new GameObject("City").transform;
            Result.Root = _root.gameObject;
            _roads = Child("Roads"); _blocks = Child("Blocks"); _props = Child("Props"); _colliders = Child("Colliders"); _highway = Child("Highway");
            _pf = new PropFactory();
            Result.Props = _pf;

            Status = "Laying terrain"; Progress = 0.46f;
            BuildGround();
            yield return null;
            Status = "Paving streets"; Progress = 0.5f;
            BuildRoads();
            yield return null;
            Status = "Raising buildings";
            int total = L.Blocks * L.Blocks, done = 0;
            for (int bx = 0; bx < L.Blocks; bx++)
            {
                for (int bz = 0; bz < L.Blocks; bz++)
                {
                    BuildBlock(bx, bz);
                    done++;
                }
                Progress = 0.52f + 0.3f * done / total;
                yield return null;
            }
            Status = "Installing signals"; Progress = 0.84f;
            BuildSignals();
            yield return null;
            Status = "Building the ring highway"; Progress = 0.88f;
            BuildHighway();
            yield return null;
            Status = "Mapping the road network"; Progress = 0.95f;
            Result.Network = new RoadNetwork(L);
            BuildMinimap();
            Result.NightEmissive.AddRange(_pf.NightEmissive);
            Result.NightEmissive.Add(_aviation);
            Progress = 1f;
            Status = "Ready";
        }

        Transform Child(string name)
        {
            var t = new GameObject(name).transform;
            t.SetParent(_root, false);
            return t;
        }

        void CreatePhysicsMaterials()
        {
            _pmAsphalt = new PhysicsMaterial("Asphalt") { dynamicFriction = 0.9f, staticFriction = 1f };
            _pmConcrete = new PhysicsMaterial("Concrete") { dynamicFriction = 0.8f, staticFriction = 0.9f };
            _pmGrass = new PhysicsMaterial("Grass") { dynamicFriction = 0.5f, staticFriction = 0.6f };
        }

        Material RoadMat(string name, TextureSet t)
        {
            var m = MaterialLibrary.Lit(name, Color.white, 1f, 0f, LitFeature.Normal | LitFeature.MaskMap);
            MaterialLibrary.WithTextures(m, t.Albedo, t.Normal, t.Mask, null, null, 0.7f);
            return m;
        }

        void CreateMaterials()
        {
            // Street: 2+2 lanes, double yellow centre, dashed white lane lines.
            var street = new RoadProfile { Width = CityLayout.StreetWidth, GutterLeft = 0.45f, GutterRight = 0.45f };
            street.Markings.Add(new RoadMarking { Offset = 7f - 0.11f, Width = 0.11f, Yellow = true });
            street.Markings.Add(new RoadMarking { Offset = 7f + 0.11f, Width = 0.11f, Yellow = true });
            street.Markings.Add(new RoadMarking { Offset = 3.5f, Width = 0.11f, Dashed = true });
            street.Markings.Add(new RoadMarking { Offset = 10.5f, Width = 0.11f, Dashed = true });
            foreach (float c in new[] { 1.75f, 5.25f, 8.75f, 12.25f }) { street.WheelTracks.Add(c - 0.85f); street.WheelTracks.Add(c + 0.85f); }
            _street = RoadMat("Street", ProceduralTextures.Road(street));

            var avenue = new RoadProfile { Width = CityLayout.AvenueWidth, GutterLeft = 0.45f, GutterRight = 0.45f };
            float half = CityLayout.AvenueWidth * 0.5f;
            avenue.Markings.Add(new RoadMarking { Offset = half - 1.5f - 0.15f, Width = 0.12f, Yellow = true });
            avenue.Markings.Add(new RoadMarking { Offset = half + 1.5f + 0.15f, Width = 0.12f, Yellow = true });
            foreach (float k in new[] { 3.5f, 7f }) { avenue.Markings.Add(new RoadMarking { Offset = k, Width = 0.11f, Dashed = true }); avenue.Markings.Add(new RoadMarking { Offset = CityLayout.AvenueWidth - k, Width = 0.11f, Dashed = true }); }
            foreach (float c in new[] { 1.75f, 5.25f, 8.75f }) { avenue.WheelTracks.Add(c - 0.85f); avenue.WheelTracks.Add(c + 0.85f); avenue.WheelTracks.Add(CityLayout.AvenueWidth - c - 0.85f); avenue.WheelTracks.Add(CityLayout.AvenueWidth - c + 0.85f); }
            _avenue = RoadMat("Avenue", ProceduralTextures.Road(avenue, 1024, 1024));

            var hw = new RoadProfile { Width = CityLayout.CarriagewayWidth };
            float os = CityLayout.HighwayOuterShoulder, lw = CityLayout.HighwayLaneWidth;
            hw.Markings.Add(new RoadMarking { Offset = os, Width = 0.18f });
            hw.Markings.Add(new RoadMarking { Offset = os + lw, Width = 0.15f, Dashed = true });
            hw.Markings.Add(new RoadMarking { Offset = os + lw * 2f, Width = 0.15f, Dashed = true });
            hw.Markings.Add(new RoadMarking { Offset = os + lw * 3f, Width = 0.15f, Yellow = true });
            for (int i = 0; i < 3; i++) { float c = os + lw * (i + 0.5f); hw.WheelTracks.Add(c - 0.85f); hw.WheelTracks.Add(c + 0.85f); }
            _highwayMat = RoadMat("Highway", ProceduralTextures.Road(hw));

            _crossStreet = RoadMat("CrosswalkStreet", ProceduralTextures.Crosswalk(CityLayout.StreetWidth, CityLayout.CrosswalkDepth, 7.15f, 13.6f));
            _crossAvenue = RoadMat("CrosswalkAvenue", ProceduralTextures.Crosswalk(CityLayout.AvenueWidth, CityLayout.CrosswalkDepth, half + 1.6f, CityLayout.AvenueWidth - 0.4f));

            var a = ProceduralTextures.Asphalt;
            _asphalt = RoadMat("Asphalt", a);
            var sw = ProceduralTextures.Sidewalk;
            _sidewalk = RoadMat("Sidewalk", sw);
            _plaza = MaterialLibrary.Lit("Plaza", new Color(0.92f, 0.9f, 0.86f), 1f, 0f, LitFeature.Normal | LitFeature.MaskMap);
            MaterialLibrary.WithTextures(_plaza, sw.Albedo, sw.Normal, sw.Mask, null, new Vector2(0.75f, 0.75f));
            var con = ProceduralTextures.Concrete;
            _curb = MaterialLibrary.Lit("Curb", new Color(0.86f, 0.86f, 0.84f), 0.25f, 0f, LitFeature.Normal);
            MaterialLibrary.WithTextures(_curb, con.Albedo, con.Normal);
            _parapet = MaterialLibrary.Lit("Parapet", new Color(0.7f, 0.7f, 0.68f), 0.2f, 0f, LitFeature.Normal);
            MaterialLibrary.WithTextures(_parapet, con.Albedo, con.Normal);
            _barrier = MaterialLibrary.Lit("Barrier", new Color(0.9f, 0.9f, 0.88f), 0.25f, 0f, LitFeature.Normal);
            MaterialLibrary.WithTextures(_barrier, con.Albedo, con.Normal);
            var g = ProceduralTextures.Grass;
            _grass = MaterialLibrary.Lit("Grass", Color.white, 0.12f, 0f, LitFeature.Normal);
            MaterialLibrary.WithTextures(_grass, g.Albedo, g.Normal);
            var d = ProceduralTextures.Dirt;
            _dirt = MaterialLibrary.Lit("Hills", new Color(0.75f, 0.85f, 0.7f), 0.1f, 0f, LitFeature.Normal);
            MaterialLibrary.WithTextures(_dirt, g.Albedo, d.Normal);
            var sf = ProceduralTextures.Storefront;
            _storefront = MaterialLibrary.Lit("Storefront", Color.white, 1f, 0f, LitFeature.Normal | LitFeature.MaskMap | LitFeature.Emission);
            MaterialLibrary.WithTextures(_storefront, sf.Albedo, sf.Normal, sf.Mask, sf.Emission, null, 0.6f);
            _storefront.SetColor("_EmissionColor", Color.white * 0.08f);
            var rf = ProceduralTextures.Roof;
            _roof = MaterialLibrary.Lit("Roof", Color.white, 0.15f, 0f, LitFeature.Normal);
            MaterialLibrary.WithTextures(_roof, rf.Albedo, rf.Normal);
            _rail = MaterialLibrary.Lit("Guardrail", new Color(0.7f, 0.72f, 0.74f), 0.6f, 0.9f);
            _line = MaterialLibrary.Lit("PaintLine", new Color(0.88f, 0.88f, 0.85f), 0.4f, 0f);
            _aviation = MaterialLibrary.Emissive("AviationLight", new Color(0.6f, 0.05f, 0.05f), Color.black);
        }

        // ------------------------------------------------------------------ helpers

        static void QuadUp(MeshBuilder mb, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud)
        {
            Vector3 n = Vector3.Cross(b - a, c - a);
            if (n.y >= 0f) mb.AddQuad(0, a, b, c, d, ua, ub, uc, ud);
            else mb.AddQuad(0, d, c, b, a, ud, uc, ub, ua);
        }

        static void WorldQuad(MeshBuilder mb, float x0, float z0, float x1, float z1, float y, float tile)
        {
            mb.AddQuad(0, new Vector3(x0, y, z0), new Vector3(x0, y, z1), new Vector3(x1, y, z1), new Vector3(x1, y, z0),
                new Vector2(x0 / tile, z0 / tile), new Vector2(x0 / tile, z1 / tile), new Vector2(x1 / tile, z1 / tile), new Vector2(x1 / tile, z0 / tile));
        }

        BoxCollider Box(Vector3 center, Vector3 size, PhysicsMaterial pm, Quaternion? rot = null, Transform parent = null)
        {
            var go = new GameObject("Col");
            go.transform.SetParent(parent != null ? parent : _colliders, false);
            go.transform.SetPositionAndRotation(center, rot ?? Quaternion.identity);
            go.isStatic = true;
            var bc = go.AddComponent<BoxCollider>();
            bc.size = size;
            bc.sharedMaterial = pm;
            return bc;
        }

        // ------------------------------------------------------------------ terrain

        void BuildGround()
        {
            var batch = new MeshBatch();
            var mb = batch.Get(_grass);
            float s = 3200f;
            WorldQuad(mb, -s, -s, s, s, -0.03f, 5f);
            batch.Flush("Ground", _root, false).GetComponent<MeshRenderer>().receiveShadows = true;
            Box(new Vector3(0f, -0.53f, 0f), new Vector3(s * 2f, 1f, s * 2f), _pmGrass);

            // Distant hills ring to give the horizon depth.
            var hills = batch.Get(_dirt);
            int seg = 160, rings = 7;
            float r0 = 1500f, r1 = 2900f;
            var verts = new Vector3[(seg + 1) * (rings + 1)];
            for (int i = 0; i <= seg; i++)
            {
                float a = i / (float)seg * Mathf.PI * 2f;
                float hMax = 50f + 140f * MathUtil.Fbm(Mathf.Cos(a) * 2f + 10f, Mathf.Sin(a) * 2f + 10f, 4);
                for (int k = 0; k <= rings; k++)
                {
                    float t = k / (float)rings;
                    float r = Mathf.Lerp(r0, r1, t);
                    float h = hMax * Mathf.Sin(t * Mathf.PI) * (0.7f + 0.3f * MathUtil.Fbm(Mathf.Cos(a) * 9f, t * 3f, 3)) - 2f;
                    verts[i * (rings + 1) + k] = new Vector3(Mathf.Cos(a) * r, h, Mathf.Sin(a) * r);
                }
            }
            for (int i = 0; i < seg; i++)
                for (int k = 0; k < rings; k++)
                {
                    Vector3 p00 = verts[i * (rings + 1) + k], p01 = verts[i * (rings + 1) + k + 1];
                    Vector3 p10 = verts[(i + 1) * (rings + 1) + k], p11 = verts[(i + 1) * (rings + 1) + k + 1];
                    QuadUp(hills, p00, p01, p11, p10, new Vector2(p00.x, p00.z) / 25f, new Vector2(p01.x, p01.z) / 25f, new Vector2(p11.x, p11.z) / 25f, new Vector2(p10.x, p10.z) / 25f);
                }
            var go = batch.Flush("Hills", _root, false);
            // Hills need smooth normals.
            var mf = go.GetComponent<MeshFilter>();
            mf.sharedMesh.RecalculateNormals();
            mf.sharedMesh.RecalculateTangents();

            // Scattered trees between the city and the highway.
            var treeRoot = Child("CountryTrees");
            for (int i = 0; i < 220; i++)
            {
                float x = _rnd.Range(-L.HighwayHalf - 300f, L.HighwayHalf + 300f);
                float z = _rnd.Range(-L.HighwayHalf - 300f, L.HighwayHalf + 300f);
                float ax = Mathf.Abs(x), az = Mathf.Abs(z);
                bool inCity = ax < L.Extent + 12f && az < L.Extent + 12f;
                float loopDist = Mathf.Abs(Mathf.Max(ax, az) - L.HighwayHalf);
                bool nearHighway = loopDist < CityLayout.HighwayWidth * 0.5f + 14f;
                bool onConnector = (ax < 20f || az < 20f) && Mathf.Max(ax, az) < L.HighwayHalf;
                if (inCity || nearHighway || onConnector) continue;
                _pf.Tree(new Vector3(x, 0f, z), _rnd.Range(1.1f, 1.8f), _rnd.Range(0, 3), treeRoot, Mathf.Max(ax, az) < L.HighwayHalf + 60f);
            }
        }

        // ------------------------------------------------------------------ roads

        void BuildRoads()
        {
            int lines = L.Lines;
            var batch = new MeshBatch();
            // Segments along both axes.
            for (int axis = 0; axis < 2; axis++)
                for (int i = 0; i < lines; i++)
                {
                    for (int j = 0; j < lines - 1; j++)
                    {
                        float a0 = L.RoadCenter[j] + L.RoadWidth[j] * 0.5f;
                        float a1 = L.RoadCenter[j + 1] - L.RoadWidth[j + 1] * 0.5f;
                        RoadSegment(batch, axis, i, a0, a1, true, true);
                    }
                }
            // Connectors from the avenue ends to the highway.
            float inner = L.HighwayHalf - CityLayout.HighwayWidth * 0.5f;
            int av = L.AvenueIndex;
            for (int axis = 0; axis < 2; axis++)
            {
                RoadSegment(batch, axis, av, L.Extent, inner, true, false);
                RoadSegment(batch, axis, av, -inner, -L.Extent, false, true);
            }
            // Intersections.
            var asphalt = batch.Get(_asphalt);
            for (int i = 0; i < lines; i++)
                for (int j = 0; j < lines; j++)
                {
                    float hx = L.RoadWidth[i] * 0.5f, hz = L.RoadWidth[j] * 0.5f;
                    float cx = L.RoadCenter[i], cz = L.RoadCenter[j];
                    WorldQuad(asphalt, cx - hx, cz - hz, cx + hx, cz + hz, 0f, 4f);
                    Box(new Vector3(cx, -0.25f, cz), new Vector3(hx * 2f, 0.5f, hz * 2f), _pmAsphalt);
                }
            batch.Flush("RoadSurface", _roads, false);
        }

        /// <summary>One road segment along an axis (0: runs along Z at x = centre, 1: runs along X).</summary>
        void RoadSegment(MeshBatch batch, int axis, int line, float a0, float a1, bool crossStart, bool crossEnd)
        {
            if (a1 - a0 < 1f) return;
            float c = L.RoadCenter[line], w = L.RoadWidth[line];
            bool avenue = L.IsAvenue[line];
            float cw = CityLayout.CrosswalkDepth;
            float m0 = a0 + (crossStart ? cw : 0f), m1 = a1 - (crossEnd ? cw : 0f);
            var mb = batch.Get(avenue ? _avenue : _street);
            const float tile = 12f;
            Vector3 P(float across, float along) { return axis == 0 ? new Vector3(c - w * 0.5f + across, 0f, along) : new Vector3(along, 0f, c - w * 0.5f + across); }
            if (m1 > m0)
                QuadUp(mb, P(0, m0), P(0, m1), P(w, m1), P(w, m0),
                    new Vector2(0, m0 / tile), new Vector2(0, m1 / tile), new Vector2(1, m1 / tile), new Vector2(1, m0 / tile));
            var cross = batch.Get(avenue ? _crossAvenue : _crossStreet);
            Vector3 along = axis == 0 ? Vector3.forward : Vector3.right;
            if (crossStart) Crosswalk(cross, P(w * 0.5f, a0), along, w);
            if (crossEnd) Crosswalk(cross, P(w * 0.5f, a1), -along, w);

            Vector3 center = (P(w * 0.5f, a0) + P(w * 0.5f, a1)) * 0.5f;
            Vector3 size = axis == 0 ? new Vector3(w, 0.5f, a1 - a0) : new Vector3(a1 - a0, 0.5f, w);
            Box(center + Vector3.down * 0.25f, size, _pmAsphalt);

            if (avenue) AvenueMedian(axis, c, a0 + (crossStart ? cw + 5f : 0f), a1 - (crossEnd ? cw + 5f : 0f));
        }

        static void Crosswalk(MeshBuilder mb, Vector3 edgeCenter, Vector3 into, float width)
        {
            Vector3 u = Vector3.Cross(into, Vector3.up).normalized;
            float depth = CityLayout.CrosswalkDepth;
            Vector3 p00 = edgeCenter - u * width * 0.5f, p10 = edgeCenter + u * width * 0.5f;
            Vector3 p01 = p00 + into * depth, p11 = p10 + into * depth;
            QuadUp(mb, p00, p01, p11, p10, new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0));
        }

        void AvenueMedian(int axis, float c, float a0, float a1)
        {
            if (a1 - a0 < 4f) return;
            var batch = new MeshBatch();
            float hw = CityLayout.AvenueMedian * 0.5f, h = CityLayout.CurbHeight;
            Vector3 lo = axis == 0 ? new Vector3(c - hw, 0, a0) : new Vector3(a0, 0, c - hw);
            Vector3 hi = axis == 0 ? new Vector3(c + hw, 0, a1) : new Vector3(a1, 0, c + hw);
            WorldQuad(batch.Get(_grass), lo.x, lo.z, hi.x, hi.z, h, 4f);
            var curb = batch.Get(_curb);
            curb.AddBox(0, new Vector3((lo.x + hi.x) * 0.5f, h * 0.5f - 0.002f, (lo.z + hi.z) * 0.5f), new Vector3(hi.x - lo.x + 0.01f, h, hi.z - lo.z + 0.01f), 0.5f, false);
            batch.Flush("Median", _roads, false);
            Box(new Vector3((lo.x + hi.x) * 0.5f, h * 0.5f - 0.25f, (lo.z + hi.z) * 0.5f), new Vector3(hi.x - lo.x, h + 0.5f, hi.z - lo.z), _pmConcrete);
            for (float s = a0 + 4f; s < a1 - 3f; s += 14f)
            {
                Vector3 p = axis == 0 ? new Vector3(c, h, s) : new Vector3(s, h, c);
                _pf.Tree(p, _rnd.Range(0.85f, 1.1f), _rnd.Range(0, 3), _props);
            }
        }

        // ------------------------------------------------------------------ blocks and buildings

        void BuildBlock(int bx, int bz)
        {
            var r = L.BlockRect(bx, bz);
            var type = L.Types[bx, bz];
            var batch = new MeshBatch();
            float h = CityLayout.CurbHeight, sw = CityLayout.SidewalkWidth;
            float x0 = r.xMin, x1 = r.xMax, z0 = r.yMin, z1 = r.yMax;

            // Sidewalk ring.
            var walk = batch.Get(_sidewalk);
            WorldQuad(walk, x0, z0, x1, z0 + sw, h, 3f);
            WorldQuad(walk, x0, z1 - sw, x1, z1, h, 3f);
            WorldQuad(walk, x0, z0 + sw, x0 + sw, z1 - sw, h, 3f);
            WorldQuad(walk, x1 - sw, z0 + sw, x1, z1 - sw, h, 3f);
            // Inner area.
            Material innerMat = type == BlockType.Park ? _grass : type == BlockType.Parking ? _asphalt : _plaza;
            WorldQuad(batch.Get(innerMat), x0 + sw, z0 + sw, x1 - sw, z1 - sw, h, type == BlockType.Park ? 4f : 3f);
            // Curb faces.
            var curb = batch.Get(_curb);
            curb.AddQuad(0, new Vector3(x0, 0, z0), new Vector3(x0, h, z0), new Vector3(x1, h, z0), new Vector3(x1, 0, z0), 1f);
            curb.AddQuad(0, new Vector3(x1, 0, z0), new Vector3(x1, h, z0), new Vector3(x1, h, z1), new Vector3(x1, 0, z1), 1f);
            curb.AddQuad(0, new Vector3(x1, 0, z1), new Vector3(x1, h, z1), new Vector3(x0, h, z1), new Vector3(x0, 0, z1), 1f);
            curb.AddQuad(0, new Vector3(x0, 0, z1), new Vector3(x0, h, z1), new Vector3(x0, h, z0), new Vector3(x0, 0, z0), 1f);
            Box(new Vector3((x0 + x1) * 0.5f, h - 0.4f, (z0 + z1) * 0.5f), new Vector3(x1 - x0, 0.8f, z1 - z0), _pmConcrete);

            var inner = Rect.MinMaxRect(x0 + sw + 0.5f, z0 + sw + 0.5f, x1 - sw - 0.5f, z1 - sw - 0.5f);
            switch (type)
            {
                case BlockType.Park: BuildPark(inner, batch); break;
                case BlockType.Parking: BuildParking(inner, batch); break;
                default: BuildBuildings(inner, type, batch); break;
            }
            batch.Flush("Block_" + bx + "_" + bz, _blocks);
            BuildStreetFurniture(r, type);
        }

        void BuildBuildings(Rect area, BlockType type, MeshBatch batch)
        {
            var lots = new List<Rect>();
            float maxLot = type == BlockType.Downtown ? 44f : type == BlockType.Midrise ? 34f : 26f;
            Split(area, maxLot, lots, 0);
            Vector2 c = area.center;
            float centerDist = c.magnitude / Mathf.Max(1f, L.Extent);
            foreach (var lot in lots)
            {
                // Some downtown lots become small plazas with trees.
                if (type != BlockType.Residential && _rnd.Chance(0.08f))
                {
                    for (int k = 0; k < 3; k++)
                        _pf.Tree(new Vector3(_rnd.Range(lot.xMin + 3f, lot.xMax - 3f), CityLayout.CurbHeight, _rnd.Range(lot.yMin + 3f, lot.yMax - 3f)), _rnd.Range(0.9f, 1.2f), _rnd.Range(0, 3), _props);
                    continue;
                }
                float margin = type == BlockType.Downtown ? 0.6f : type == BlockType.Midrise ? 1.2f : _rnd.Range(1.5f, 3.5f);
                var fp = Rect.MinMaxRect(lot.xMin + margin, lot.yMin + margin, lot.xMax - margin, lot.yMax - margin);
                if (fp.width < 8f || fp.height < 8f) continue;
                float height;
                FacadeStyle style;
                switch (type)
                {
                    case BlockType.Downtown:
                        height = Mathf.Lerp(190f, 55f, centerDist * 2.2f) * _rnd.Range(0.55f, 1.15f);
                        style = _rnd.Pick(new[] { FacadeStyle.GlassCurtain, FacadeStyle.DarkGlass, FacadeStyle.ConcreteRibbon, FacadeStyle.Stone, FacadeStyle.GlassCurtain });
                        break;
                    case BlockType.Midrise:
                        height = _rnd.Range(16f, 46f);
                        style = _rnd.Pick(new[] { FacadeStyle.ConcreteRibbon, FacadeStyle.Stone, FacadeStyle.Brick, FacadeStyle.GlassCurtain });
                        break;
                    default:
                        height = _rnd.Range(9f, 19f);
                        style = _rnd.Pick(new[] { FacadeStyle.Brick, FacadeStyle.Residential, FacadeStyle.Residential, FacadeStyle.Stone });
                        break;
                }
                height = Mathf.Max(8f, Mathf.Round(height / 3.5f) * 3.5f + 1f);
                bool shops = type != BlockType.Residential || _rnd.Chance(0.3f);
                Building(batch, fp, height, style, shops);
            }
        }

        void Split(Rect r, float maxSize, List<Rect> output, int depth)
        {
            if ((r.width <= maxSize && r.height <= maxSize) || depth > 6)
            {
                output.Add(r);
                return;
            }
            bool alongX = r.width >= r.height;
            float t = _rnd.Range(0.38f, 0.62f);
            if (alongX)
            {
                float x = Mathf.Lerp(r.xMin, r.xMax, t);
                Split(Rect.MinMaxRect(r.xMin, r.yMin, x, r.yMax), maxSize, output, depth + 1);
                Split(Rect.MinMaxRect(x, r.yMin, r.xMax, r.yMax), maxSize, output, depth + 1);
            }
            else
            {
                float z = Mathf.Lerp(r.yMin, r.yMax, t);
                Split(Rect.MinMaxRect(r.xMin, r.yMin, r.xMax, z), maxSize, output, depth + 1);
                Split(Rect.MinMaxRect(r.xMin, z, r.xMax, r.yMax), maxSize, output, depth + 1);
            }
        }

        const float FloorH = 3.5f, GroundH = 4.5f, BayW = 3.6f;

        void Building(MeshBatch batch, Rect fp, float height, FacadeStyle style, bool shops)
        {
            float baseY = CityLayout.CurbHeight;
            float uOff = _rnd.Range(0, ProceduralTextures.FacadeBays) / (float)ProceduralTextures.FacadeBays;
            float vOff = _rnd.Range(0, ProceduralTextures.FacadeFloors) / (float)ProceduralTextures.FacadeFloors;
            var facade = batch.Get(_facades[style]);
            float tileW = ProceduralTextures.FacadeBays * BayW, tileH = ProceduralTextures.FacadeFloors * FloorH;

            // Tiers: towers step back as they rise.
            var tiers = new List<KeyValuePair<Rect, float>>();
            if (height > 60f && _rnd.Chance(0.75f))
            {
                float h1 = Mathf.Round(height * _rnd.Range(0.35f, 0.6f) / FloorH) * FloorH + GroundH;
                float inset1 = Mathf.Min(fp.width, fp.height) * _rnd.Range(0.1f, 0.18f);
                var r2 = Rect.MinMaxRect(fp.xMin + inset1, fp.yMin + inset1, fp.xMax - inset1, fp.yMax - inset1);
                tiers.Add(new KeyValuePair<Rect, float>(fp, h1));
                if (height > 110f && _rnd.Chance(0.6f))
                {
                    float h2 = Mathf.Round(height * 0.82f / FloorH) * FloorH + GroundH;
                    float inset2 = Mathf.Min(r2.width, r2.height) * 0.14f;
                    tiers.Add(new KeyValuePair<Rect, float>(r2, h2));
                    tiers.Add(new KeyValuePair<Rect, float>(Rect.MinMaxRect(r2.xMin + inset2, r2.yMin + inset2, r2.xMax - inset2, r2.yMax - inset2), height));
                }
                else tiers.Add(new KeyValuePair<Rect, float>(r2, height));
            }
            else tiers.Add(new KeyValuePair<Rect, float>(fp, height));

            float bottom = baseY;
            for (int t = 0; t < tiers.Count; t++)
            {
                var r = tiers[t].Key;
                float top = baseY + tiers[t].Value;
                float wallStart = bottom;
                if (t == 0 && shops)
                {
                    BoxWalls(batch.Get(_storefront), r, baseY, baseY + GroundH, (x) => x / 14.4f, (y) => (y - baseY) / GroundH, 0f, 0f);
                    // Canopy over the shopfronts.
                    var canopy = batch.Get(_parapet);
                    canopy.AddBox(0, new Vector3(r.center.x, baseY + GroundH + 0.1f, r.center.y), new Vector3(r.width + 1.6f, 0.2f, r.height + 1.6f), 0.5f);
                    wallStart = baseY + GroundH;
                }
                float vBase = baseY + (shops ? GroundH : 0f);
                BoxWalls(facade, r, wallStart, top, (x) => x / tileW + uOff, (y) => (y - vBase) / tileH + vOff, 0f, 0f);
                // Roof with parapet.
                WorldQuad(batch.Get(_roof), r.xMin, r.yMin, r.xMax, r.yMax, top, 6f);
                Parapet(batch.Get(_parapet), r, top);
                Box(new Vector3(r.center.x, (bottom + top) * 0.5f, r.center.y), new Vector3(r.width, top - bottom, r.height), _pmConcrete);
                bottom = top;
            }

            // Rooftop equipment.
            var roofRect = tiers[tiers.Count - 1].Key;
            float roofY = baseY + tiers[tiers.Count - 1].Value;
            var equip = batch.Get(_parapet);
            int units = Mathf.Clamp((int)(roofRect.width * roofRect.height / 120f), 1, 6);
            for (int i = 0; i < units; i++)
            {
                Vector3 s = new Vector3(_rnd.Range(1.5f, 4f), _rnd.Range(1f, 2.5f), _rnd.Range(1.5f, 4f));
                Vector3 p = new Vector3(_rnd.Range(roofRect.xMin + s.x, roofRect.xMax - s.x), roofY + s.y * 0.5f, _rnd.Range(roofRect.yMin + s.z, roofRect.yMax - s.z));
                equip.AddBox(0, p, s, 0.5f, false);
            }
            if (height < 30f && _rnd.Chance(0.35f))
            {
                // Classic rooftop water tank.
                Vector3 p = new Vector3(roofRect.center.x + roofRect.width * 0.2f, roofY, roofRect.center.y);
                var mb = batch.Get(_pf.Wood);
                mb.AddCylinder(0, p + Vector3.up * 2.2f, p + Vector3.up * 5f, 1.4f, 1.4f, 14, false, true);
                mb.AddCylinder(0, p + Vector3.up * 5f, p + Vector3.up * 5.8f, 1.45f, 0.1f, 14, false, false);
                for (int k = 0; k < 4; k++)
                {
                    float a = k * Mathf.PI * 0.5f + 0.785f;
                    var leg = p + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * 1.1f;
                    equip.AddCylinder(0, leg, leg + Vector3.up * 2.2f, 0.08f, 0.08f, 6, false, false);
                }
            }
            if (height > 120f)
            {
                Vector3 p = new Vector3(roofRect.center.x, roofY, roofRect.center.y);
                float mast = _rnd.Range(12f, 30f);
                batch.Get(_pf.Metal).AddCylinder(0, p, p + Vector3.up * mast, 0.35f, 0.08f, 8, false, true);
                batch.Get(_aviation).AddSphere(0, p + Vector3.up * (mast + 0.3f), Vector3.one * 0.45f, 8, 6);
            }
        }

        delegate float UvFn(float v);

        /// <summary>Four outward-facing walls around a rect; u runs continuously around the perimeter.</summary>
        static void BoxWalls(MeshBuilder mb, Rect r, float y0, float y1, UvFn uFn, UvFn vFn, float uStart, float pad)
        {
            Vector3[] corners =
            {
                new Vector3(r.xMin, 0, r.yMin), new Vector3(r.xMax, 0, r.yMin), new Vector3(r.xMax, 0, r.yMax), new Vector3(r.xMin, 0, r.yMax)
            };
            float acc = uStart;
            for (int i = 0; i < 4; i++)
            {
                Vector3 a = corners[i], b = corners[(i + 1) % 4];
                float len = Vector3.Distance(a, b);
                float u0 = uFn(acc), u1 = uFn(acc + len);
                float v0 = vFn(y0), v1 = vFn(y1);
                mb.AddQuad(0, a + Vector3.up * y0, a + Vector3.up * y1, b + Vector3.up * y1, b + Vector3.up * y0,
                    new Vector2(u0, v0), new Vector2(u0, v1), new Vector2(u1, v1), new Vector2(u1, v0));
                acc += len;
            }
        }

        static void Parapet(MeshBuilder mb, Rect r, float y)
        {
            float t = 0.3f, h = 0.9f;
            mb.AddBox(0, new Vector3(r.center.x, y + h * 0.5f, r.yMin + t * 0.5f), new Vector3(r.width, h, t), 0.5f, false);
            mb.AddBox(0, new Vector3(r.center.x, y + h * 0.5f, r.yMax - t * 0.5f), new Vector3(r.width, h, t), 0.5f, false);
            mb.AddBox(0, new Vector3(r.xMin + t * 0.5f, y + h * 0.5f, r.center.y), new Vector3(t, h, r.height - t * 2f), 0.5f, false);
            mb.AddBox(0, new Vector3(r.xMax - t * 0.5f, y + h * 0.5f, r.center.y), new Vector3(t, h, r.height - t * 2f), 0.5f, false);
        }

        void BuildPark(Rect area, MeshBatch batch)
        {
            float y = CityLayout.CurbHeight + 0.012f;
            var path = batch.Get(_sidewalk);
            WorldQuad(path, area.center.x - 1.8f, area.yMin, area.center.x + 1.8f, area.yMax, y, 3f);
            WorldQuad(path, area.xMin, area.center.y - 1.8f, area.xMax, area.center.y + 1.8f, y + 0.002f, 3f);
            // Central fountain basin.
            var basin = batch.Get(_parapet);
            Vector3 c = new Vector3(area.center.x, CityLayout.CurbHeight, area.center.y);
            basin.AddCylinder(0, c, c + Vector3.up * 0.6f, 5f, 5f, 32, false, true);
            Box(c + Vector3.up * 0.3f, new Vector3(9f, 0.6f, 9f), _pmConcrete);
            int trees = 26;
            for (int i = 0; i < trees; i++)
            {
                float x = _rnd.Range(area.xMin + 3f, area.xMax - 3f), z = _rnd.Range(area.yMin + 3f, area.yMax - 3f);
                if (Mathf.Abs(x - area.center.x) < 4f || Mathf.Abs(z - area.center.y) < 4f) continue;
                _pf.Tree(new Vector3(x, CityLayout.CurbHeight, z), _rnd.Range(1.0f, 1.6f), _rnd.Range(0, 3), _props);
            }
            for (int i = 0; i < 6; i++)
            {
                float t = _rnd.Range(0.15f, 0.85f);
                bool vertical = i % 2 == 0;
                Vector3 p = vertical ? new Vector3(area.center.x + 2.8f, CityLayout.CurbHeight, Mathf.Lerp(area.yMin, area.yMax, t))
                                     : new Vector3(Mathf.Lerp(area.xMin, area.xMax, t), CityLayout.CurbHeight, area.center.y + 2.8f);
                _pf.BenchAt(p, Quaternion.Euler(0, vertical ? -90f : 180f, 0), _props);
            }
        }

        void BuildParking(Rect area, MeshBatch batch)
        {
            float y = CityLayout.CurbHeight + 0.01f;
            var lines = batch.Get(_line);
            float stallW = 2.7f, stallL = 5.4f, aisle = 7f;
            for (float z = area.yMin + 1f; z + stallL * 2f + aisle < area.yMax; z += stallL * 2f + aisle)
            {
                for (int row = 0; row < 2; row++)
                {
                    float rz0 = z + row * (stallL + aisle);
                    for (float x = area.xMin + 1f; x + stallW < area.xMax - 1f; x += stallW)
                    {
                        WorldQuad(lines, x - 0.06f, rz0, x + 0.06f, rz0 + stallL, y, 1f);
                        if (_rnd.Chance(0.62f))
                        {
                            float facing = row == 0 ? 0f : 180f;
                            Result.ParkingSpots.Add(new Pose(new Vector3(x + stallW * 0.5f, CityLayout.CurbHeight, rz0 + stallL * 0.5f), Quaternion.Euler(0, facing + _rnd.Range(-3f, 3f), 0)));
                        }
                    }
                }
            }
        }

        void BuildStreetFurniture(Rect r, BlockType type)
        {
            float y = CityLayout.CurbHeight;
            float inset = 0.7f;
            // Each edge: start corner, direction along the edge, outward normal (towards the road).
            Vector3[] starts = { new Vector3(r.xMin, y, r.yMin), new Vector3(r.xMax, y, r.yMin), new Vector3(r.xMax, y, r.yMax), new Vector3(r.xMin, y, r.yMax) };
            Vector3[] dirs = { Vector3.right, Vector3.forward, Vector3.left, Vector3.back };
            Vector3[] outs = { Vector3.back, Vector3.right, Vector3.forward, Vector3.left };
            float[] lens = { r.width, r.height, r.width, r.height };
            bool trees = type != BlockType.Parking;
            for (int e = 0; e < 4; e++)
            {
                float len = lens[e];
                int lamps = Mathf.Max(2, Mathf.RoundToInt((len - 14f) / 28f) + 1);
                for (int k = 0; k < lamps; k++)
                {
                    float s = Mathf.Lerp(8f, len - 8f, lamps == 1 ? 0.5f : k / (float)(lamps - 1));
                    Vector3 p = starts[e] + dirs[e] * s + outs[e] * (-inset);
                    _pf.StreetLamp(p, Quaternion.LookRotation(outs[e]), _props);
                }
                if (trees)
                    for (float s = 15f; s < len - 12f; s += 14f)
                    {
                        if (_rnd.Chance(0.15f)) continue;
                        Vector3 p = starts[e] + dirs[e] * s + outs[e] * (-1.6f);
                        _pf.Tree(p, _rnd.Range(0.75f, 1.0f), _rnd.Range(0, 3), _props);
                    }
                if (_rnd.Chance(0.5f)) _pf.BinAt(starts[e] + dirs[e] * _rnd.Range(10f, len - 10f) + outs[e] * (-0.9f), _props);
                if (_rnd.Chance(0.35f)) _pf.BenchAt(starts[e] + dirs[e] * _rnd.Range(12f, len - 12f) + outs[e] * (-2.6f), Quaternion.LookRotation(-outs[e]), _props);
            }
            if (_rnd.Chance(0.7f))
            {
                int e = _rnd.Range(0, 4);
                _pf.HydrantAt(starts[e] + dirs[e] * _rnd.Range(9f, lens[e] - 9f) + outs[e] * (-0.6f), _props);
            }
        }

        // ------------------------------------------------------------------ signals

        void BuildSignals()
        {
            int lines = L.Lines;
            var root = Child("Signals");
            for (int i = 0; i < lines; i++)
                for (int j = 0; j < lines; j++)
                {
                    var node = new SignalIntersection { I = i, J = j, Center = new Vector3(L.RoadCenter[i], 0f, L.RoadCenter[j]) };
                    float hx = L.RoadWidth[i] * 0.5f, hz = L.RoadWidth[j] * 0.5f;
                    // Approaches: traffic travelling +Z (from segment j-1), -Z, +X, -X.
                    TryApproach(node, root, Vector3.forward, j > 0 || L.IsAvenue[i], hx, hz, 0);
                    TryApproach(node, root, Vector3.back, j < lines - 1 || L.IsAvenue[i], hx, hz, 0);
                    TryApproach(node, root, Vector3.right, i > 0 || L.IsAvenue[j], hz, hx, 1);
                    TryApproach(node, root, Vector3.left, i < lines - 1 || L.IsAvenue[j], hz, hx, 1);
                    Result.Intersections.Add(node);
                }
        }

        void TryApproach(SignalIntersection node, Transform root, Vector3 travel, bool exists, float halfOwn, float halfCross, int axis)
        {
            if (!exists) return;
            Vector3 right = Vector3.Cross(Vector3.up, travel);
            Vector3 pos = node.Center + travel * (halfCross + 1.0f) + right * (halfOwn + 1.0f);
            pos.y = CityLayout.CurbHeight;
            Vector3 arm = -right;
            var set = _pf.TrafficSignal(pos, Quaternion.LookRotation(arm, Vector3.up), halfOwn + 1f, root);
            node.Axis[axis].Add(set);
        }

        // ------------------------------------------------------------------ highway

        void BuildHighway()
        {
            float cw = CityLayout.CarriagewayWidth;
            float off = CityLayout.HighwayMedian * 0.5f + cw * 0.5f;
            var center = L.HighwayCenterline(0f, 5f);
            var batch = new MeshBatch();
            var surface = batch.Get(_highwayMat);
            var colMb = new MeshBuilder(1);
            int n = center.Count;
            var right = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                Vector3 t = (center[(i + 1) % n] - center[(i - 1 + n) % n]).normalized;
                right[i] = Vector3.Cross(Vector3.up, t); // points to the inside of the clockwise loop
            }
            float acc = 0f;
            for (int i = 0; i < n; i++)
            {
                int k = (i + 1) % n;
                float seg = Vector3.Distance(center[i], center[k]);
                float v0 = acc / 12f, v1 = (acc + seg) / 12f;
                acc += seg;
                // Inner carriageway (city side): u = 0 at its outer shoulder (inside of the loop).
                Vector3 ic0 = center[i] + right[i] * off, ic1 = center[k] + right[k] * off;
                Vector3 a0 = ic0 + right[i] * cw * 0.5f, b0 = ic0 - right[i] * cw * 0.5f;
                Vector3 a1 = ic1 + right[k] * cw * 0.5f, b1 = ic1 - right[k] * cw * 0.5f;
                QuadUp(surface, a0, a1, b1, b0, new Vector2(0, v0), new Vector2(0, v1), new Vector2(1, v1), new Vector2(1, v0));
                // Outer carriageway: u = 0 at the outside edge.
                Vector3 oc0 = center[i] - right[i] * off, oc1 = center[k] - right[k] * off;
                Vector3 c0 = oc0 - right[i] * cw * 0.5f, d0 = oc0 + right[i] * cw * 0.5f;
                Vector3 c1 = oc1 - right[k] * cw * 0.5f, d1 = oc1 + right[k] * cw * 0.5f;
                QuadUp(surface, c0, c1, d1, d0, new Vector2(0, v0), new Vector2(0, v1), new Vector2(1, v1), new Vector2(1, v0));
                // Median strip (concrete) between carriageways.
                QuadUp(batch.Get(_curb), b0, b1, d1, d0, Vector2.zero, new Vector2(0, 1), Vector2.one, new Vector2(1, 0));
                // Collision surface for the whole width.
                QuadUp(colMb, a0, a1, c1, c0, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero);
            }
            batch.Flush("HighwaySurface", _highway, false);
            var colGo = new GameObject("HighwayCollider");
            colGo.transform.SetParent(_colliders, false);
            var mc = colGo.AddComponent<MeshCollider>();
            mc.sharedMesh = colMb.ToMesh("HighwayCol", -1f, false);
            mc.sharedMaterial = _pmAsphalt;

            // Junction gaps at the four connectors.
            var gaps = L.ConnectorEnds();
            bool NearGap(Vector3 p, float r)
            {
                foreach (var g in gaps) if (Mathf.Abs(p.x - g.x) < r && Mathf.Abs(p.z - g.z) < CityLayout.HighwayWidth + 2f && (Mathf.Abs(g.x) < 1f)) return true;
                foreach (var g in gaps) if (Mathf.Abs(p.z - g.z) < r && Mathf.Abs(p.x - g.x) < CityLayout.HighwayWidth + 2f && (Mathf.Abs(g.z) < 1f)) return true;
                return false;
            }

            // Median Jersey barrier.
            Vector2[] jersey = { new Vector2(-0.3f, 0f), new Vector2(-0.25f, 0.08f), new Vector2(-0.09f, 0.33f), new Vector2(-0.08f, 0.81f), new Vector2(0.08f, 0.81f), new Vector2(0.09f, 0.33f), new Vector2(0.25f, 0.08f), new Vector2(0.3f, 0f) };
            var barrierMb = new MeshBuilder(1);
            Extrude(barrierMb, center, right, 0f, jersey, (p) => !NearGap(p, CityLayout.AvenueWidth * 0.5f + 6f));
            // Guardrails at both outer edges (with gaps on the city side for the connectors).
            Vector2[] rail = { new Vector2(-0.04f, 0.5f), new Vector2(-0.04f, 0.8f), new Vector2(0.04f, 0.8f), new Vector2(0.04f, 0.5f) };
            var railMb = new MeshBuilder(1);
            float edge = CityLayout.HighwayWidth * 0.5f + 0.6f;
            Extrude(railMb, center, right, edge, rail, (p) => !NearGap(p, CityLayout.AvenueWidth * 0.5f + 1f));
            Extrude(railMb, center, right, -edge, rail, (p) => true);
            var go = new GameObject("Barriers");
            go.transform.SetParent(_highway, false);
            var all = new MeshBuilder(2);
            all.Append(barrierMb, Matrix4x4.identity, new[] { 0 });
            all.Append(railMb, Matrix4x4.identity, new[] { 1 });
            var mesh = all.ToMesh("Barriers", 40f);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = new[] { _barrier, _rail };
            var bc = new GameObject("BarrierCollider");
            bc.transform.SetParent(_colliders, false);
            var bmc = bc.AddComponent<MeshCollider>();
            bmc.sharedMesh = mesh;
            bmc.sharedMaterial = _pmConcrete;

            // Rail posts and highway lamps.
            var posts = new MeshBatch();
            var pm = posts.Get(_rail);
            float dist = 0f, lampDist = 0f;
            for (int i = 0; i < n; i++)
            {
                int k = (i + 1) % n;
                float seg = Vector3.Distance(center[i], center[k]);
                for (float s = 0f; s < seg; s += 2.5f)
                {
                    float t = s / seg;
                    Vector3 c = Vector3.Lerp(center[i], center[k], t);
                    Vector3 r = Vector3.Lerp(right[i], right[k], t).normalized;
                    foreach (float side in new[] { edge, -edge })
                    {
                        Vector3 p = c + r * side;
                        if (side > 0f && NearGap(p, CityLayout.AvenueWidth * 0.5f + 1f)) continue;
                        pm.AddBox(0, p + Vector3.up * 0.4f, new Vector3(0.12f, 0.8f, 0.12f), 1f, false);
                    }
                    lampDist += 2.5f;
                    if (lampDist >= 64f && !NearGap(c, 25f))
                    {
                        lampDist = 0f;
                        Vector3 t3 = (center[k] - center[i]).normalized;
                        _pf.StreetLamp(c + r * 0.25f, Quaternion.LookRotation(r), _highway, true);
                        _pf.StreetLamp(c - r * 0.25f, Quaternion.LookRotation(-r), _highway, true);
                        _ = t3;
                    }
                }
                dist += seg;
            }
            posts.Flush("RailPosts", _highway);
        }

        delegate bool PointFilter(Vector3 p);

        static void Extrude(MeshBuilder mb, List<Vector3> path, Vector3[] right, float offset, Vector2[] profile, PointFilter keep)
        {
            int n = path.Count;
            for (int i = 0; i < n; i++)
            {
                int k = (i + 1) % n;
                Vector3 p0 = path[i] + right[i] * offset, p1 = path[k] + right[k] * offset;
                if (!keep(p0) || !keep(p1)) continue;
                for (int j = 0; j < profile.Length - 1; j++)
                {
                    Vector3 a0 = p0 + right[i] * profile[j].x + Vector3.up * profile[j].y;
                    Vector3 b0 = p0 + right[i] * profile[j + 1].x + Vector3.up * profile[j + 1].y;
                    Vector3 a1 = p1 + right[k] * profile[j].x + Vector3.up * profile[j].y;
                    Vector3 b1 = p1 + right[k] * profile[j + 1].x + Vector3.up * profile[j + 1].y;
                    // Profile runs from -x (left of travel... i.e. outside) over the top to +x; faces outward.
                    mb.AddQuad(0, a1, b1, b0, a0, new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0));
                }
            }
        }

        // ------------------------------------------------------------------ minimap

        void BuildMinimap()
        {
            const int R = 1024;
            float half = L.HighwayHalf + 80f;
            Result.MinimapHalfSize = half;
            var px = new Color32[R * R];
            Color32 bg = new Color32(28, 38, 30, 235), block = new Color32(52, 55, 60, 240), park = new Color32(40, 78, 44, 240),
                    road = new Color32(150, 152, 156, 255), hw = new Color32(196, 170, 112, 255), lot = new Color32(70, 72, 78, 240);
            for (int i = 0; i < px.Length; i++) px[i] = bg;
            System.Func<float, int> toPx = (w) => Mathf.Clamp(Mathf.RoundToInt((w + half) / (2f * half) * (R - 1)), 0, R - 1);
            void FillRect(float x0, float z0, float x1, float z1, Color32 c)
            {
                int a = toPx(x0), b = toPx(x1), cz = toPx(z0), d = toPx(z1);
                for (int y = cz; y <= d; y++)
                    for (int x = a; x <= b; x++) px[y * R + x] = c;
            }
            for (int bx = 0; bx < L.Blocks; bx++)
                for (int bz = 0; bz < L.Blocks; bz++)
                {
                    var r = L.BlockRect(bx, bz);
                    var t = L.Types[bx, bz];
                    FillRect(r.xMin, r.yMin, r.xMax, r.yMax, t == BlockType.Park ? park : t == BlockType.Parking ? lot : block);
                }
            for (int i = 0; i < L.Lines; i++)
            {
                float c = L.RoadCenter[i], w = L.RoadWidth[i] * 0.5f;
                FillRect(c - w, -L.Extent, c + w, L.Extent, road);
                FillRect(-L.Extent, c - w, L.Extent, c + w, road);
            }
            float inner = L.HighwayHalf - CityLayout.HighwayWidth * 0.5f;
            float aw = CityLayout.AvenueWidth * 0.5f;
            FillRect(-aw, L.Extent, aw, inner, road); FillRect(-aw, -inner, aw, -L.Extent, road);
            FillRect(L.Extent, -aw, inner, aw, road); FillRect(-inner, -aw, -L.Extent, aw, road);
            var loop = L.HighwayCenterline(0f, 3f);
            float rad = CityLayout.HighwayWidth * 0.5f / (2f * half) * R;
            int ri = Mathf.CeilToInt(rad);
            for (int i = 0; i < loop.Count; i++)
            {
                Vector3 a = loop[i], b = loop[(i + 1) % loop.Count];
                float seg = Vector3.Distance(a, b);
                for (float s = 0f; s <= seg; s += 2f)
                {
                    Vector3 p = Vector3.Lerp(a, b, s / seg);
                    int cx = toPx(p.x), cy = toPx(p.z);
                    for (int dy = -ri; dy <= ri; dy++)
                        for (int dx = -ri; dx <= ri; dx++)
                        {
                            if (dx * dx + dy * dy > rad * rad) continue;
                            int x = cx + dx, y = cy + dy;
                            if (x < 0 || y < 0 || x >= R || y >= R) continue;
                            px[y * R + x] = hw;
                        }
                }
            }
            Result.Minimap = ProceduralTextures.Create(R, R, px, false, false, TextureWrapMode.Clamp, 1, "Minimap");
        }
    }
}
