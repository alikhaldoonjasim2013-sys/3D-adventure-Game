using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace RealisticDriving
{
    /// <summary>Street furniture that can be knocked over by the player's car.</summary>
    public sealed class Breakable : MonoBehaviour
    {
        public float Mass = 120f;
        public float BreakSpeed = 4f;     // m/s impact speed needed
        public float SpeedRetained = 0.82f;
        public bool Broken { get; private set; }

        public void Break(Vector3 impactVelocity, Vector3 point)
        {
            if (Broken) return;
            Broken = true;
            var rb = gameObject.AddComponent<Rigidbody>();
            rb.mass = Mass;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.AddForceAtPosition(impactVelocity * Mass * 0.9f + Vector3.up * Mass * 2f, point, ForceMode.Impulse);
            gameObject.isStatic = false;
            Destroy(gameObject, 25f);
        }
    }

    /// <summary>Builds shared meshes and materials for city props and instantiates them.</summary>
    public sealed class PropFactory
    {
        public readonly Material Metal, LampHead, LampEmitter, Bark, Leaves, Concrete, Wood, Red, Black, Yellow;
        public readonly Material SignalRedOn, SignalRedOff, SignalYellowOn, SignalYellowOff, SignalGreenOn, SignalGreenOff;
        public readonly Mesh LampPole, LampHeadMesh, SignalPole, SignalHead, LampBulb, Hydrant, Bench, Bin, HighwayLamp;
        readonly Mesh[] _trees = new Mesh[3];
        public readonly List<Transform> LampLightPoints = new List<Transform>();
        public readonly List<Material> NightEmissive = new List<Material>();

        public PropFactory()
        {
            Metal = MaterialLibrary.Lit("PaintedMetal", new Color(0.16f, 0.17f, 0.18f), 0.45f, 0.6f);
            LampHead = MaterialLibrary.Lit("LampHead", new Color(0.22f, 0.23f, 0.24f), 0.5f, 0.7f);
            LampEmitter = MaterialLibrary.Emissive("LampEmitter", new Color(0.9f, 0.85f, 0.7f), Color.black, 0.9f);
            NightEmissive.Add(LampEmitter);
            Bark = MaterialLibrary.Lit("Bark", Color.white, 0.15f, 0f, LitFeature.Normal);
            MaterialLibrary.WithTextures(Bark, ProceduralTextures.Bark.Albedo, ProceduralTextures.Bark.Normal, null, null, new Vector2(1f, 2f));
            Leaves = MaterialLibrary.Lit("Leaves", Color.white, 0.25f, 0f, LitFeature.AlphaClip | LitFeature.DoubleSided);
            Leaves.SetTexture("_BaseMap", ProceduralTextures.Leaves);
            Leaves.SetFloat("_Cutoff", 0.45f);
            Concrete = MaterialLibrary.Lit("PropConcrete", Color.white, 0.2f, 0f, LitFeature.Normal);
            MaterialLibrary.WithTextures(Concrete, ProceduralTextures.Concrete.Albedo, ProceduralTextures.Concrete.Normal);
            Wood = MaterialLibrary.Lit("Wood", new Color(0.42f, 0.28f, 0.16f), 0.3f, 0f);
            Red = MaterialLibrary.Lit("HydrantRed", new Color(0.72f, 0.06f, 0.04f), 0.55f, 0.1f);
            Yellow = MaterialLibrary.Lit("SignalYellowBody", new Color(0.85f, 0.65f, 0.05f), 0.5f, 0.1f);
            Black = MaterialLibrary.Lit("SignalBody", new Color(0.03f, 0.03f, 0.035f), 0.5f, 0.2f);
            SignalRedOn = MaterialLibrary.Emissive("SigRedOn", new Color(0.9f, 0.1f, 0.05f), new Color(1f, 0.05f, 0.02f) * 9f);
            SignalRedOff = MaterialLibrary.Emissive("SigRedOff", new Color(0.18f, 0.02f, 0.02f), new Color(0.05f, 0.0f, 0f));
            SignalYellowOn = MaterialLibrary.Emissive("SigYelOn", new Color(0.95f, 0.65f, 0.05f), new Color(1f, 0.55f, 0.02f) * 8f);
            SignalYellowOff = MaterialLibrary.Emissive("SigYelOff", new Color(0.18f, 0.13f, 0.02f), new Color(0.04f, 0.025f, 0f));
            SignalGreenOn = MaterialLibrary.Emissive("SigGrnOn", new Color(0.1f, 0.9f, 0.6f), new Color(0.05f, 1f, 0.55f) * 8f);
            SignalGreenOff = MaterialLibrary.Emissive("SigGrnOff", new Color(0.02f, 0.14f, 0.1f), new Color(0f, 0.04f, 0.02f));

            LampPole = BuildLampPole(8.5f, 2.3f);
            HighwayLamp = BuildLampPole(11f, 2.6f);
            LampHeadMesh = BuildBox(new Vector3(0.36f, 0.12f, 0.75f), new Vector3(0, 0, 0));
            LampBulb = BuildBox(new Vector3(0.28f, 0.02f, 0.6f), new Vector3(0, -0.065f, 0));
            SignalPole = BuildSignalPole();
            SignalHead = BuildBox(new Vector3(0.36f, 1.0f, 0.26f), Vector3.zero);
            Hydrant = BuildHydrant();
            Bench = BuildBench();
            Bin = BuildBin();
            for (int i = 0; i < _trees.Length; i++) _trees[i] = BuildTree(i);
        }

        static Mesh BuildBox(Vector3 size, Vector3 center)
        {
            var mb = new MeshBuilder(1);
            mb.AddBox(0, center, size);
            return mb.ToMesh("Box", 30f);
        }

        static Mesh BuildLampPole(float height, float arm)
        {
            var mb = new MeshBuilder(1);
            mb.AddCylinder(0, new Vector3(0, 0, 0), new Vector3(0, 0.6f, 0), 0.16f, 0.14f, 12, false, true);
            mb.AddCylinder(0, new Vector3(0, 0.6f, 0), new Vector3(0, height, 0), 0.1f, 0.065f, 12, false, true);
            // Curved arm towards +Z (the road).
            Vector3 prev = new Vector3(0, height - 0.4f, 0);
            for (int i = 1; i <= 6; i++)
            {
                float t = i / 6f;
                Vector3 p = new Vector3(0, height - 0.4f + Mathf.Sin(t * Mathf.PI * 0.5f) * 0.45f, t * arm);
                mb.AddCylinder(0, prev, p, 0.05f, 0.045f, 8, false, i == 6);
                prev = p;
            }
            return mb.ToMesh("LampPole", 35f);
        }

        static Mesh BuildSignalPole()
        {
            var mb = new MeshBuilder(1);
            mb.AddCylinder(0, Vector3.zero, new Vector3(0, 6.4f, 0), 0.14f, 0.11f, 12, false, true);
            mb.AddCylinder(0, new Vector3(0, 6.0f, 0), new Vector3(0, 6.0f, 7.0f), 0.08f, 0.05f, 8, false, true);
            mb.AddCylinder(0, new Vector3(0, 4.9f, 0), new Vector3(0, 6.0f, 2.2f), 0.04f, 0.04f, 6, false, true);
            return mb.ToMesh("SignalPole", 35f);
        }

        static Mesh BuildHydrant()
        {
            var mb = new MeshBuilder(1);
            mb.AddCylinder(0, Vector3.zero, new Vector3(0, 0.62f, 0), 0.13f, 0.12f, 12, false, false);
            mb.AddSphere(0, new Vector3(0, 0.62f, 0), new Vector3(0.12f, 0.1f, 0.12f), 12, 6);
            mb.AddCylinder(0, new Vector3(-0.2f, 0.42f, 0), new Vector3(0.2f, 0.42f, 0), 0.05f, 0.05f, 8, true, true);
            return mb.ToMesh("Hydrant", 40f);
        }

        static Mesh BuildBench()
        {
            var mb = new MeshBuilder(2);
            for (int i = 0; i < 3; i++) mb.AddBox(0, new Vector3(0, 0.45f, -0.18f + i * 0.13f), new Vector3(1.8f, 0.04f, 0.1f));
            mb.AddBox(0, new Vector3(0, 0.75f, 0.22f), new Vector3(1.8f, 0.3f, 0.04f), Quaternion.Euler(-10f, 0, 0));
            mb.AddBox(1, new Vector3(-0.8f, 0.22f, 0f), new Vector3(0.06f, 0.44f, 0.5f));
            mb.AddBox(1, new Vector3(0.8f, 0.22f, 0f), new Vector3(0.06f, 0.44f, 0.5f));
            return mb.ToMesh("Bench", 30f);
        }

        static Mesh BuildBin()
        {
            var mb = new MeshBuilder(1);
            mb.AddCylinder(0, Vector3.zero, new Vector3(0, 0.95f, 0), 0.26f, 0.28f, 14, true, true);
            return mb.ToMesh("Bin", 40f);
        }

        Mesh BuildTree(int variant)
        {
            var rnd = new FastRandom(500 + variant * 17);
            var mb = new MeshBuilder(2);
            float trunkH = 2.6f + variant * 0.5f;
            float r = 0.16f + variant * 0.03f;
            mb.AddCylinder(0, Vector3.zero, new Vector3(0, trunkH, 0), r, r * 0.7f, 10, false, false);
            Vector3 crown = new Vector3(0, trunkH + 2.2f + variant * 0.4f, 0);
            float crownR = 2.4f + variant * 0.5f;
            // A few branches.
            for (int b = 0; b < 4; b++)
            {
                float a = b * Mathf.PI * 0.5f + rnd.Range(-0.3f, 0.3f);
                Vector3 tip = crown + new Vector3(Mathf.Cos(a), rnd.Range(-0.2f, 0.4f), Mathf.Sin(a)) * crownR * 0.55f;
                mb.AddCylinder(0, new Vector3(0, trunkH * 0.85f, 0), tip, r * 0.45f, r * 0.15f, 6, false, false);
            }
            mb.AddCylinder(0, new Vector3(0, trunkH, 0), crown + Vector3.up * crownR * 0.5f, r * 0.6f, r * 0.12f, 6, false, false);
            int leafStart = mb.VertexCount;
            int clusters = 14 + variant * 4;
            for (int c = 0; c < clusters; c++)
            {
                Vector3 dir = new Vector3(rnd.NextSigned(), rnd.NextSigned() * 0.7f, rnd.NextSigned());
                if (dir.sqrMagnitude < 0.01f) dir = Vector3.up;
                dir.Normalize();
                Vector3 center = crown + Vector3.Scale(dir, new Vector3(crownR, crownR * 0.8f, crownR)) * rnd.Range(0.35f, 0.85f);
                float size = rnd.Range(1.6f, 2.4f);
                for (int q = 0; q < 3; q++)
                {
                    Quaternion rot = Quaternion.Euler(rnd.Range(-30f, 30f), q * 60f + rnd.Range(0f, 60f), rnd.Range(-20f, 20f));
                    Vector3 rx = rot * Vector3.right * size * 0.5f, ry = rot * Vector3.up * size * 0.5f;
                    mb.AddQuad(1, center - rx - ry, center - rx + ry, center + rx + ry, center + rx - ry,
                        new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0));
                }
            }
            var mesh = mb.ToMesh("Tree" + variant, 50f);
            // Spherical normals for the foliage give soft, volumetric shading.
            var normals = mesh.normals;
            var verts = mesh.vertices;
            for (int i = leafStart; i < verts.Length; i++)
                normals[i] = ((verts[i] - crown).normalized + Vector3.up * 0.3f).normalized;
            mesh.normals = normals;
            mesh.RecalculateTangents();
            return mesh;
        }

        // ------------------------------------------------------------------ instancing helpers

        static GameObject Instance(string name, Mesh mesh, Material[] mats, Vector3 pos, Quaternion rot, Transform parent, bool shadows = true)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(pos, rot);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = mats;
            mr.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            go.isStatic = true;
            return go;
        }

        /// <summary>Street lamp whose arm points along the rotation's forward axis (towards the road).</summary>
        public GameObject StreetLamp(Vector3 pos, Quaternion rot, Transform parent, bool highway = false)
        {
            float height = highway ? 11f : 8.5f, arm = highway ? 2.6f : 2.3f;
            var go = Instance("StreetLamp", highway ? HighwayLamp : LampPole, new[] { Metal }, pos, rot, parent);
            var head = new GameObject("Head").transform;
            head.SetParent(go.transform, false);
            head.localPosition = new Vector3(0, height + 0.02f, arm + 0.1f);
            var hmf = head.gameObject.AddComponent<MeshFilter>();
            hmf.sharedMesh = LampHeadMesh;
            head.gameObject.AddComponent<MeshRenderer>().sharedMaterial = LampHead;
            var bulb = new GameObject("Bulb");
            bulb.transform.SetParent(head, false);
            bulb.AddComponent<MeshFilter>().sharedMesh = LampBulb;
            var bmr = bulb.AddComponent<MeshRenderer>();
            bmr.sharedMaterial = LampEmitter;
            bmr.shadowCastingMode = ShadowCastingMode.Off;
            var lp = new GameObject("LightPoint").transform;
            lp.SetParent(head, false);
            lp.localPosition = new Vector3(0, -0.12f, 0);
            lp.localRotation = Quaternion.Euler(90f, 0, 0);
            LampLightPoints.Add(lp);
            var col = go.AddComponent<CapsuleCollider>();
            col.center = new Vector3(0, height * 0.5f, 0);
            col.height = height;
            col.radius = 0.12f;
            if (!highway)
            {
                var br = go.AddComponent<Breakable>();
                br.Mass = 180f;
                br.BreakSpeed = 6f;
            }
            return go;
        }

        public GameObject Tree(Vector3 pos, float scale, int variant, Transform parent, bool collider = true)
        {
            var rot = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
            var go = Instance("Tree", _trees[Mathf.Abs(variant) % _trees.Length], new[] { Bark, Leaves }, pos, rot, parent);
            go.transform.localScale = Vector3.one * scale;
            if (collider)
            {
                var col = go.AddComponent<CapsuleCollider>();
                col.center = new Vector3(0, 1.5f, 0);
                col.height = 3f;
                col.radius = 0.25f;
            }
            return go;
        }

        public GameObject HydrantAt(Vector3 pos, Transform parent)
        {
            var go = Instance("Hydrant", Hydrant, new[] { Red }, pos, Quaternion.Euler(0, Random.Range(0f, 360f), 0), parent);
            var col = go.AddComponent<BoxCollider>();
            col.center = new Vector3(0, 0.35f, 0);
            col.size = new Vector3(0.4f, 0.7f, 0.3f);
            var br = go.AddComponent<Breakable>();
            br.Mass = 60f; br.BreakSpeed = 3f; br.SpeedRetained = 0.92f;
            return go;
        }

        public GameObject BenchAt(Vector3 pos, Quaternion rot, Transform parent)
        {
            var go = Instance("Bench", Bench, new[] { Wood, Metal }, pos, rot, parent);
            var col = go.AddComponent<BoxCollider>();
            col.center = new Vector3(0, 0.45f, 0);
            col.size = new Vector3(1.8f, 0.9f, 0.55f);
            var br = go.AddComponent<Breakable>();
            br.Mass = 40f; br.BreakSpeed = 2.5f; br.SpeedRetained = 0.95f;
            return go;
        }

        public GameObject BinAt(Vector3 pos, Transform parent)
        {
            var go = Instance("Bin", Bin, new[] { Metal }, pos, Quaternion.identity, parent);
            var col = go.AddComponent<CapsuleCollider>();
            col.center = new Vector3(0, 0.47f, 0);
            col.height = 0.95f;
            col.radius = 0.28f;
            var br = go.AddComponent<Breakable>();
            br.Mass = 25f; br.BreakSpeed = 2f; br.SpeedRetained = 0.97f;
            return go;
        }

        /// <summary>Signal pole on a corner with its mast arm over the road along +Z of rot.</summary>
        public SignalHeadSet TrafficSignal(Vector3 pos, Quaternion rot, float armReach, Transform parent)
        {
            var go = Instance("TrafficSignal", SignalPole, new[] { Metal }, pos, rot, parent);
            var col = go.AddComponent<CapsuleCollider>();
            col.center = new Vector3(0, 3.2f, 0);
            col.height = 6.4f;
            col.radius = 0.15f;
            var set = new SignalHeadSet();
            // Two heads on the arm and one on the pole; they face the traffic coming towards the arm (-X of rot is the approach side).
            float[] along = { Mathf.Min(armReach, 6.6f), Mathf.Min(armReach * 0.5f, 3.6f) };
            foreach (float a in along) set.Add(CreateHead(go.transform, new Vector3(0f, 5.35f, a)));
            set.Add(CreateHead(go.transform, new Vector3(0.25f, 3.3f, 0.05f)));
            return set;
        }

        Transform[] CreateHead(Transform parent, Vector3 localPos)
        {
            var head = new GameObject("SignalHead").transform;
            head.SetParent(parent, false);
            head.localPosition = localPos;
            head.localRotation = Quaternion.Euler(0f, -90f, 0f); // lenses face -X (towards approaching traffic)
            head.gameObject.AddComponent<MeshFilter>().sharedMesh = SignalHead;
            head.gameObject.AddComponent<MeshRenderer>().sharedMaterial = Yellow;
            var lamps = new Transform[3];
            for (int i = 0; i < 3; i++)
            {
                var l = new GameObject("Lamp" + i).transform;
                l.SetParent(head, false);
                l.localPosition = new Vector3(0f, 0.3f - i * 0.3f, 0.135f);
                l.gameObject.AddComponent<MeshFilter>().sharedMesh = LampMesh;
                var mr = l.gameObject.AddComponent<MeshRenderer>();
                mr.sharedMaterial = SignalRedOff;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                lamps[i] = l;
            }
            return lamps;
        }

        Mesh _lampMesh;
        Mesh LampMesh
        {
            get
            {
                if (_lampMesh != null) return _lampMesh;
                var mb = new MeshBuilder(1);
                mb.AddCylinder(0, Vector3.zero, new Vector3(0, 0, 0.02f), 0.105f, 0.105f, 16, false, true);
                mb.AddCylinder(0, new Vector3(0, 0.1f, 0.02f), new Vector3(0, 0.1f, 0.14f), 0.12f, 0.12f, 12, false, false);
                _lampMesh = mb.ToMesh("SignalLamp", 40f);
                return _lampMesh;
            }
        }
    }

    /// <summary>Renderers of one signal pole's heads (each head: red, yellow, green lamps).</summary>
    public sealed class SignalHeadSet
    {
        public readonly List<MeshRenderer[]> Heads = new List<MeshRenderer[]>();

        public void Add(Transform[] lamps)
        {
            var arr = new MeshRenderer[lamps.Length];
            for (int i = 0; i < lamps.Length; i++) arr[i] = lamps[i].GetComponent<MeshRenderer>();
            Heads.Add(arr);
        }
    }
}
