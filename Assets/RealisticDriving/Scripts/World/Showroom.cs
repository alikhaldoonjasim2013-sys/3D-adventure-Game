using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace RealisticDriving
{
    /// <summary>
    /// Photo-studio showroom: polished floor, cyclorama wall, turntable, softbox panels that create
    /// long reflections in the paint, key/fill/rim spot lights and a local reflection probe.
    /// </summary>
    public sealed class Showroom : MonoBehaviour
    {
        public static readonly Vector3 Origin = new Vector3(6000f, 0f, 6000f);
        public Transform Turntable { get; private set; }
        public Vector3 Focus { get { return Origin + Vector3.up * 0.7f; } }
        ReflectionProbe _probe;
        public bool Spin = true;
        float _rerender;

        public static Showroom Create()
        {
            var go = new GameObject("Showroom");
            go.transform.position = Origin;
            var s = go.AddComponent<Showroom>();
            s.Build();
            return s;
        }

        void Build()
        {
            var floorSet = ProceduralTextures.StudioFloor;
            var floorMat = MaterialLibrary.Lit("StudioFloor", Color.white, 1f, 0f, LitFeature.Normal | LitFeature.MaskMap);
            MaterialLibrary.WithTextures(floorMat, floorSet.Albedo, floorSet.Normal, floorSet.Mask, null, new Vector2(1f, 1f), 0.3f);
            var wallMat = MaterialLibrary.Lit("Cyclorama", new Color(0.30f, 0.31f, 0.33f), 0.15f, 0f);
            var ceilMat = MaterialLibrary.Lit("StudioCeiling", new Color(0.03f, 0.03f, 0.035f), 0.1f, 0f);
            var tableMat = MaterialLibrary.Lit("Turntable", new Color(0.05f, 0.05f, 0.055f), 0.88f, 0.6f);
            var ringMat = MaterialLibrary.Emissive("TurntableRing", UIFactory.Accent, UIFactory.Accent * 2.5f);
            var softbox = MaterialLibrary.Emissive("Softbox", Color.white, Color.white * 2.6f, 0.2f);
            var strip = MaterialLibrary.Emissive("LightStrip", Color.white, new Color(0.9f, 0.95f, 1f) * 6f, 0.2f);

            // Floor (tiled 4 m), cyclorama wall curving into the floor, ceiling.
            var mb = new MeshBuilder(1);
            float R = 19f;
            const int seg = 96;
            for (int i = 0; i < seg; i++)
            {
                float a0 = i / (float)seg * Mathf.PI * 2f, a1 = (i + 1) / (float)seg * Mathf.PI * 2f;
                Vector3 d0 = new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0)), d1 = new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1));
                mb.AddQuad(0, Vector3.zero, d1 * R, d0 * R, Vector3.zero,
                    new Vector2(0, 0), new Vector2(d1.x * R / 4f, d1.z * R / 4f), new Vector2(d0.x * R / 4f, d0.z * R / 4f), Vector2.zero);
            }
            Emit("Floor", mb, floorMat);

            var wall = new MeshBuilder(1);
            const int rows = 10;
            for (int i = 0; i < seg; i++)
            {
                float a0 = i / (float)seg * Mathf.PI * 2f, a1 = (i + 1) / (float)seg * Mathf.PI * 2f;
                Vector3 d0 = new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0)), d1 = new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1));
                for (int k = 0; k < rows; k++)
                {
                    // Cove profile: quarter circle (radius 3 m) from the floor up to a vertical wall.
                    Vector2 p0 = Cove(k / (float)rows), p1 = Cove((k + 1) / (float)rows);
                    Vector3 a = d0 * (R - p0.x) + Vector3.up * p0.y, b = d0 * (R - p1.x) + Vector3.up * p1.y;
                    Vector3 c = d1 * (R - p1.x) + Vector3.up * p1.y, d = d1 * (R - p0.x) + Vector3.up * p0.y;
                    wall.AddQuad(0, d, c, b, a); // faces inwards, towards the turntable
                }
            }
            var wallGo = Emit("Cyclorama", wall, wallMat, 50f);
            wallGo.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;

            var ceil = new MeshBuilder(1);
            ceil.AddDisc(0, Vector3.up * 11f, Vector3.down, Vector3.right, Vector3.forward, R + 1f, 64);
            Emit("Ceiling", ceil, ceilMat).GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;

            // Turntable.
            Turntable = new GameObject("Turntable").transform;
            Turntable.SetParent(transform, false);
            var tt = new MeshBuilder(1);
            tt.AddCylinder(0, Vector3.zero, Vector3.up * 0.06f, 3.6f, 3.6f, 72, false, true);
            Emit("TurntableDisc", tt, tableMat, 40f).transform.SetParent(Turntable, false);
            var ring = new MeshBuilder(1);
            CarBodyBuilder.AddTorus(ring, 0, Vector3.zero, 3.62f, 0.02f, 96, 6);
            var ringGo = Emit("TurntableRing", ring, ringMat);
            ringGo.transform.localPosition = Vector3.up * 0.04f;
            ringGo.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            ringGo.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;

            // Softboxes and light strips (seen as reflections in the paint).
            var sb = new MeshBuilder(1);
            sb.AddBox(0, new Vector3(0f, 7.5f, 0f), new Vector3(2.4f, 0.05f, 7.5f));
            sb.AddBox(0, new Vector3(-7.5f, 3.6f, 0f), new Vector3(0.05f, 1.2f, 6f), Quaternion.Euler(0, 0, -20f));
            var sbGo = Emit("Softboxes", sb, softbox);
            sbGo.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            var st = new MeshBuilder(1);
            for (int i = 0; i < 6; i++)
            {
                float a = i / 6f * Mathf.PI * 2f + 0.3f;
                Vector3 p = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * (R - 0.4f);
                st.AddBox(0, p + Vector3.up * 5.5f, new Vector3(0.12f, 6f, 0.12f), Quaternion.LookRotation(-p));
            }
            Emit("Strips", st, strip).GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;

            AddSpot("Key", new Vector3(-5f, 7f, 6f), 55f, 11f, true, new Color(1f, 0.97f, 0.93f));
            AddSpot("Fill", new Vector3(6f, 4.5f, 5f), 70f, 4f, false, new Color(0.9f, 0.95f, 1f));
            AddSpot("RimL", new Vector3(-5f, 4f, -7f), 60f, 6f, false, Color.white);
            AddSpot("RimR", new Vector3(5f, 4f, -7f), 60f, 6f, false, Color.white);
            AddSpot("Top", new Vector3(0f, 7.3f, 0f), 80f, 12f, true, Color.white);

            var pgo = new GameObject("StudioProbe");
            pgo.transform.SetParent(transform, false);
            pgo.transform.localPosition = new Vector3(0f, 1.1f, 0f);
            _probe = pgo.AddComponent<ReflectionProbe>();
            _probe.mode = ReflectionProbeMode.Realtime;
            _probe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
            _probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.NoTimeSlicing;
            _probe.size = new Vector3(40f, 24f, 40f);
            _probe.resolution = 256;
            _probe.hdr = true;
            _probe.importance = 20;
            _probe.nearClipPlane = 2.6f; // skip the car itself; capture the studio
            _probe.cullingMask = ~(1 << VehicleController.PlayerLayer);
            RenderReflections();
        }

        static Vector2 Cove(float t)
        {
            // x = inset from the wall, y = height. First 40% is the cove arc, then a straight wall up to 11 m.
            const float r = 3f;
            if (t < 0.4f)
            {
                float a = t / 0.4f * Mathf.PI * 0.5f;
                return new Vector2(r - Mathf.Sin(a) * r, r - Mathf.Cos(a) * r);
            }
            return new Vector2(0f, Mathf.Lerp(r, 11f, (t - 0.4f) / 0.6f));
        }

        GameObject Emit(string name, MeshBuilder mb, Material m, float smoothing = -1f)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mb.ToMesh(name, smoothing);
            go.AddComponent<MeshRenderer>().sharedMaterial = m;
            return go;
        }

        void AddSpot(string name, Vector3 localPos, float angle, float intensity, bool shadows, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = localPos;
            go.transform.LookAt(transform.position + Vector3.up * 0.5f);
            var l = go.AddComponent<Light>();
            l.type = LightType.Spot;
            l.spotAngle = angle;
            l.innerSpotAngle = angle * 0.4f;
            l.range = 30f;
            l.intensity = intensity;
            l.color = color;
            l.shadows = shadows ? LightShadows.Soft : LightShadows.None;
            l.shadowStrength = 0.85f;
            go.AddComponent<UniversalAdditionalLightData>();
        }

        public void RenderReflections() { _rerender = 0.15f; }

        void Update()
        {
            if (_rerender > 0f)
            {
                _rerender -= Time.unscaledDeltaTime;
                if (_rerender <= 0f && _probe != null) _probe.RenderProbe();
            }
            if (Turntable != null && Spin) Turntable.Rotate(0f, 7f * Time.unscaledDeltaTime, 0f, Space.Self);
        }
    }
}
