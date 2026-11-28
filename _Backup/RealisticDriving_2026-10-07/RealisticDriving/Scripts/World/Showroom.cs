using UnityEngine;
using UnityEngine.Rendering;

namespace RealisticDriving
{
    /// <summary>
    /// Enclosed photo studio used for car selection: polished floor, turntable, soft-box light
    /// panels (which give the paint those long studio reflections) and a dedicated reflection probe.
    /// </summary>
    public class Showroom : MonoBehaviour
    {
        public const int DisplayLayer = 10;

        Transform turntable;
        GameObject displayCar;
        ReflectionProbe probe;
        float probeTimer = -1f;

        public Vector3 Centre => transform.position;

        public static Showroom Create(Vector3 position)
        {
            var go = new GameObject("Showroom");
            go.transform.position = position;
            var s = go.AddComponent<Showroom>();
            s.Build();
            return s;
        }

        void Build()
        {
            var floorMat = MaterialLibrary.Lit("StudioFloor", new Color(0.085f, 0.087f, 0.09f), 0.82f);
            var wallMat = MaterialLibrary.Lit("StudioWall", new Color(0.16f, 0.165f, 0.17f), 0.15f);
            var tableMat = MaterialLibrary.Lit("Turntable", new Color(0.025f, 0.025f, 0.028f), 0.93f, 0.2f);
            var ringMat = MaterialLibrary.Emissive("TurntableRing", Color.white, new Color(2.2f, 2.2f, 2.4f));
            var panelMat = MaterialLibrary.Emissive("SoftBox", Color.white, new Color(5f, 5f, 5.2f));

            // floor
            var fb = new MeshBuilder(1);
            fb.AddCylinder(0, new Vector3(0, -0.1f, 0), 26f, 0.1f, 72, Quaternion.identity);
            Spawn("Floor", fb.ToMesh("StudioFloor"), floorMat, false);

            // turntable + LED ring
            var tt = new GameObject("Turntable");
            tt.transform.SetParent(transform, false);
            turntable = tt.transform;
            var tb = new MeshBuilder(1);
            tb.AddCylinder(0, Vector3.zero, 3.9f, 0.07f, 72, Quaternion.identity);
            Spawn("Disc", tb.ToMesh("Turntable"), tableMat, false, turntable);
            var rb = new MeshBuilder(1);
            rb.AddCylinder(0, new Vector3(0, 0.005f, 0), 3.93f, 0.03f, 96, Quaternion.identity, false);
            Spawn("Ring", rb.ToMesh("Ring"), ringMat, false);

            // walls (inward facing cylinder) and ceiling
            var wb = new MeshBuilder(1);
            const int seg = 72;
            float R = 26f, H = 13f;
            for (int i = 0; i < seg; i++)
            {
                float a0 = i / (float)seg * Mathf.PI * 2f, a1 = (i + 1) / (float)seg * Mathf.PI * 2f;
                Vector3 p0 = new Vector3(Mathf.Cos(a0) * R, 0, Mathf.Sin(a0) * R), p1 = new Vector3(Mathf.Cos(a1) * R, 0, Mathf.Sin(a1) * R);
                wb.AddQuad(0, p1, p1 + Vector3.up * H, p0 + Vector3.up * H, p0);
            }
            wb.AddQuad(0, new Vector3(-R, H, -R), new Vector3(R, H, -R), new Vector3(R, H, R), new Vector3(-R, H, R));
            Spawn("Walls", wb.ToMesh("StudioWalls", true), wallMat, true);

            // soft boxes: overhead strips and two tall side panels
            var pb = new MeshBuilder(1);
            for (int i = -1; i <= 1; i++) pb.AddBox(0, new Vector3(i * 1.6f, 6.2f, 0), new Vector3(0.9f, 0.05f, 7f));
            pb.AddBox(0, new Vector3(-9f, 3f, 4f), new Vector3(0.05f, 4.5f, 2.2f), Quaternion.Euler(0, 35f, 0));
            pb.AddBox(0, new Vector3(9f, 3f, -4f), new Vector3(0.05f, 4.5f, 2.2f), Quaternion.Euler(0, 35f, 0));
            pb.AddBox(0, new Vector3(0f, 3.5f, -11f), new Vector3(8f, 3.5f, 0.05f));
            Spawn("SoftBoxes", pb.ToMesh("SoftBoxes"), panelMat, false);

            // lights
            AddSpot("KeyLight", new Vector3(4f, 7.5f, 5f), 160f, 55f, LightShadows.Soft, new Color(1f, 0.97f, 0.93f));
            AddSpot("TopLight", new Vector3(0f, 9f, 0.01f), 150f, 70f, LightShadows.Soft, Color.white);
            AddSpot("FillLight", new Vector3(-6f, 5f, -4f), 70f, 60f, LightShadows.None, new Color(0.9f, 0.94f, 1f));
            AddSpot("RimLight", new Vector3(0f, 4f, -9f), 90f, 50f, LightShadows.None, Color.white);

            var pgo = new GameObject("StudioProbe");
            pgo.transform.SetParent(transform, false);
            pgo.transform.localPosition = new Vector3(0, 1.2f, 0);
            probe = pgo.AddComponent<ReflectionProbe>();
            probe.mode = ReflectionProbeMode.Realtime;
            probe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
            probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.NoTimeSlicing;
            probe.resolution = 512;
            probe.hdr = true;
            probe.size = new Vector3(54f, 30f, 54f);
            probe.boxProjection = true;
            probe.importance = 10;
            probe.cullingMask = ~((1 << DisplayLayer) | (1 << CarBuilder.PlayerLayer) | (1 << CarBuilder.TrafficLayer));
            probe.clearFlags = ReflectionProbeClearFlags.SolidColor;
            probe.backgroundColor = Color.black;
            probeTimer = 0.2f;
        }

        void Spawn(string name, Mesh mesh, Material mat, bool castShadows, Transform parent = null)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent != null ? parent : transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
        }

        void AddSpot(string name, Vector3 localPos, float intensity, float angle, LightShadows shadows, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = localPos;
            go.transform.LookAt(transform.position + Vector3.up * 0.6f);
            var l = go.AddComponent<Light>();
            l.type = LightType.Spot;
            l.intensity = intensity;
            l.range = 30f;
            l.spotAngle = angle;
            l.innerSpotAngle = angle * 0.4f;
            l.shadows = shadows;
            l.shadowStrength = 0.9f;
            l.color = color;
        }

        public GameObject ShowCar(CarSpec spec, PaintOption paint)
        {
            if (displayCar != null) Destroy(displayCar);
            displayCar = CarBuilder.BuildDisplay(spec, paint, turntable);
            displayCar.transform.localPosition = new Vector3(0, 0.07f, 0);
            displayCar.transform.localRotation = Quaternion.identity;
            CarBuilder.SetLayerRecursive(displayCar, DisplayLayer);
            return displayCar;
        }

        public void HideCar()
        {
            if (displayCar != null) Destroy(displayCar);
            displayCar = null;
        }

        void Update()
        {
            if (turntable != null) turntable.Rotate(0f, 7f * Time.deltaTime, 0f, Space.World);
            if (probeTimer > 0f)
            {
                probeTimer -= Time.deltaTime;
                if (probeTimer <= 0f) probe.RenderProbe();
            }
        }

        public void RefreshReflections() => probeTimer = 0.1f;
    }
}
