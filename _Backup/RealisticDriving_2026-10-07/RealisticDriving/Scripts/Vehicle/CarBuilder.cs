using System.Collections.Generic;
using UnityEngine;

namespace RealisticDriving
{
    /// <summary>
    /// Assembles a complete car (visuals, wheels, physics, audio, lights, effects) from a CarSpec.
    /// If a prefab exists at Resources/CarModels/&lt;spec.id&gt; it is used as the body instead of the
    /// procedural one (see README for naming conventions).
    /// </summary>
    public static class CarBuilder
    {
        public const int PlayerLayer = 8;
        public const int TrafficLayer = 9;

        struct Layout
        {
            public float rF, wF, rR, wR, rimF, rimR, frontAxleZ, rearAxleZ;
            public Vector3[] wheelPos;
        }

        static Layout ComputeLayout(CarSpec spec)
        {
            var l = new Layout();
            CarSpec.ParseTyre(spec.tyreFront, out l.rF, out l.wF);
            CarSpec.ParseTyre(spec.tyreRear, out l.rR, out l.wR);
            l.rimF = CarSpec.RimRadius(spec.tyreFront);
            l.rimR = CarSpec.RimRadius(spec.tyreRear);
            l.frontAxleZ = spec.lengthM * 0.5f - spec.body.frontOverhang;
            l.rearAxleZ = l.frontAxleZ - spec.wheelbaseM;
            l.wheelPos = new Vector3[4];
            for (int i = 0; i < 4; i++)
            {
                bool front = i < 2, left = i % 2 == 0;
                float track = front ? spec.trackFrontM : spec.trackRearM;
                float w = front ? l.wF : l.wR;
                float x = Mathf.Min(track * 0.5f, spec.widthM * 0.5f - w * 0.5f - 0.005f);
                l.wheelPos[i] = new Vector3(left ? -x : x, front ? l.rF : l.rR, front ? l.frontAxleZ : l.rearAxleZ);
            }
            return l;
        }

        static BodyDimensions Dimensions(CarSpec spec, Layout l)
        {
            return new BodyDimensions
            {
                length = spec.lengthM, width = spec.widthM, height = spec.heightM,
                frontAxleZ = l.frontAxleZ, rearAxleZ = l.rearAxleZ,
                tyreRadiusFront = l.rF, tyreRadiusRear = l.rR, tyreWidthFront = l.wF, tyreWidthRear = l.wR,
                trackFront = Mathf.Abs(l.wheelPos[0].x) * 2f, trackRear = Mathf.Abs(l.wheelPos[2].x) * 2f,
                exhaustLayout = spec.body.exhaustLayout
            };
        }

        /// <summary>Builds visuals + wheels. Returns wheel and caliper transforms (FL, FR, RL, RR).</summary>
        static CarVisual BuildVisual(GameObject root, CarSpec spec, PaintOption paint, ref Layout l, out Transform[] wheels, out Transform[] calipers)
        {
            var paintMat = MaterialLibrary.CarPaint("Paint_" + spec.id, paint.color, paint.metallic, paint.smoothness, paint.matte);
            var rimMat = MaterialLibrary.Lit("Rim_" + spec.id, spec.rimColor, 0.78f, 1f);
            wheels = new Transform[4];
            calipers = new Transform[4];

            CarVisual vis;
            Transform[] customWheels = null;
            var custom = Resources.Load<GameObject>("CarModels/" + spec.id);
            if (custom != null)
            {
                vis = CustomCarModel.Attach(root, custom, spec, paintMat, out customWheels, out float[] customRadii);
                if (customWheels != null)
                {
                    for (int i = 0; i < 4; i++)
                    {
                        l.wheelPos[i] = customWheels[i].localPosition;
                        if (i < 2) l.rF = customRadii[i]; else l.rR = customRadii[i];
                    }
                }
            }
            else
            {
                vis = CarBodyGenerator.Build(root.transform, spec.body, Dimensions(spec, l), paintMat, true);
            }

            string[] names = { "Wheel_FL", "Wheel_FR", "Wheel_RL", "Wheel_RR" };
            for (int i = 0; i < 4; i++)
            {
                bool front = i < 2, left = i % 2 == 0;
                if (customWheels != null)
                {
                    wheels[i] = customWheels[i];
                    continue;
                }
                float r = front ? l.rF : l.rR, w = front ? l.wF : l.wR, rim = front ? l.rimF : l.rimR;
                var wheel = WheelMeshGenerator.Build(root.transform, names[i], r, w, rim, spec.rimStyle, rimMat, left);
                wheel.transform.localPosition = l.wheelPos[i];
                wheels[i] = wheel.transform;
                var cal = WheelMeshGenerator.BuildCaliper(root.transform, rim, w, spec.brakeCaliperColor, left);
                cal.transform.localPosition = l.wheelPos[i];
                calipers[i] = cal.transform;
            }
            return vis;
        }

        /// <summary>Static, non-physical car for the showroom turntable.</summary>
        public static GameObject BuildDisplay(CarSpec spec, PaintOption paint, Transform parent)
        {
            var root = new GameObject(spec.DisplayName + " (display)");
            root.transform.SetParent(parent, false);
            var l = ComputeLayout(spec);
            var vis = BuildVisual(root, spec, paint, ref l, out _, out _);
            MaterialLibrary.SetEmission(vis.headlight, new Color(1.6f, 1.6f, 1.7f));
            MaterialLibrary.SetEmission(vis.taillight, new Color(1.2f, 0.02f, 0.01f));
            return root;
        }

        /// <summary>Fully drivable player car.</summary>
        public static CarController BuildDrivable(CarSpec spec, PaintOption paint, Vector3 position, Quaternion rotation)
        {
            var root = new GameObject(spec.DisplayName);
            root.transform.SetPositionAndRotation(position, rotation);
            var l = ComputeLayout(spec);
            var vis = BuildVisual(root, spec, paint, ref l, out var wheelVis, out var calipers);

            var rb = root.AddComponent<Rigidbody>();
            rb.mass = spec.massKg;

            AddBodyColliders(root, spec);

            var wcRoot = new GameObject("WheelColliders");
            wcRoot.transform.SetParent(root.transform, false);
            var wcs = new WheelCollider[4];
            string[] names = { "FL", "FR", "RL", "RR" };
            for (int i = 0; i < 4; i++)
            {
                float r = i < 2 ? l.rF : l.rR;
                var go = new GameObject("WC_" + names[i]);
                go.transform.SetParent(wcRoot.transform, false);
                // anchor so that the wheel centre sits at height r when the suspension is at its rest (target) position
                go.transform.localPosition = new Vector3(l.wheelPos[i].x, r + spec.suspensionTravel * 0.5f, l.wheelPos[i].z);
                var wc = go.AddComponent<WheelCollider>();
                wc.radius = r;
                wcs[i] = wc;
            }

            var controller = root.AddComponent<CarController>();
            root.AddComponent<CarInput>();
            controller.Initialize(spec, vis, wcs, wheelVis, calipers, l.frontAxleZ, l.rearAxleZ);

            root.AddComponent<CarLights>().Initialize(controller);
            root.AddComponent<AudioSource>();
            root.AddComponent<VehicleAudio>().Initialize(controller);
            root.AddComponent<TyreEffects>().Initialize(controller, l.wF, l.wR);

            SetLayerRecursive(root, PlayerLayer);
            return controller;
        }

        static PhysicsMaterial bodyMaterial;

        static void AddBodyColliders(GameObject root, CarSpec spec)
        {
            if (bodyMaterial == null)
                bodyMaterial = new PhysicsMaterial("CarBody") { dynamicFriction = 0.2f, staticFriction = 0.25f, bounciness = 0.05f, frictionCombine = PhysicsMaterialCombine.Minimum, bounceCombine = PhysicsMaterialCombine.Minimum };

            var p = spec.body;
            var go = new GameObject("Colliders");
            go.transform.SetParent(root.transform, false);
            float bottom = p.rockerHeight + 0.06f;
            float belt = Mathf.Max(p.beltHeight, bottom + 0.3f);
            var lower = go.AddComponent<BoxCollider>();
            lower.center = new Vector3(0, (bottom + belt) * 0.5f, 0);
            lower.size = new Vector3(spec.widthM * 0.96f, belt - bottom, spec.lengthM * 0.97f);
            lower.sharedMaterial = bodyMaterial;

            float zFront = spec.lengthM * 0.5f;
            float cabFront = zFront - p.cowlX * spec.lengthM;
            float cabRear = zFront - Mathf.Min(p.deckX, p.roofRearX + 0.17f) * spec.lengthM;
            var cabin = go.AddComponent<BoxCollider>();
            cabin.center = new Vector3(0, (belt + spec.heightM) * 0.5f, (cabFront + cabRear) * 0.5f);
            cabin.size = new Vector3(spec.widthM * p.roofWidth * 0.98f, Mathf.Max(0.1f, spec.heightM - belt), Mathf.Abs(cabFront - cabRear));
            cabin.sharedMaterial = bodyMaterial;
        }

        public static void SetLayerRecursive(GameObject go, int layer)
        {
            go.layer = layer;
            foreach (Transform t in go.transform) SetLayerRecursive(t.gameObject, layer);
        }
    }

    /// <summary>Support for dropping a real 3D model into Resources/CarModels/&lt;id&gt;.</summary>
    public static class CustomCarModel
    {
        static readonly string[][] WheelTokens =
        {
            new[] { "fl", "lf", "frontleft", "leftfront" },
            new[] { "fr", "rf", "frontright", "rightfront" },
            new[] { "rl", "lr", "bl", "rearleft", "leftrear", "backleft" },
            new[] { "rr", "br", "rearright", "rightrear", "backright" },
        };

        public static CarVisual Attach(GameObject root, GameObject prefab, CarSpec spec, Material paint, out Transform[] wheels, out float[] radii)
        {
            var inst = Object.Instantiate(prefab, root.transform, false);
            inst.name = "CustomModel";
            var renderers = inst.GetComponentsInChildren<Renderer>();

            Bounds b = LocalBounds(root.transform, renderers);
            if (b.size.z > 0.5f)
            {
                float scale = spec.lengthM / b.size.z;
                if (Mathf.Abs(scale - 1f) > 0.03f) inst.transform.localScale *= scale;
                b = LocalBounds(root.transform, renderers);
                inst.transform.localPosition += new Vector3(-b.center.x, -b.min.y, -b.center.z);
            }

            foreach (var r in renderers)
            {
                var mats = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null) continue;
                    string n = mats[i].name.ToLowerInvariant();
                    if (n.Contains("paint") || n.Contains("body") || n.Contains("carpaint")) { mats[i] = paint; changed = true; }
                }
                if (changed) r.sharedMaterials = mats;
            }

            wheels = null;
            radii = null;
            var found = new Transform[4];
            foreach (var t in inst.GetComponentsInChildren<Transform>())
            {
                string lower = t.name.ToLowerInvariant();
                if (!(lower.Contains("wheel") || lower.Contains("tire") || lower.Contains("tyre"))) continue;
                string flat = lower.Replace("_", " ").Replace("-", " ").Replace(".", " ");
                var tokens = new List<string>(flat.Split(' '));
                string joined = string.Join("", tokens);
                for (int c = 0; c < 4; c++)
                {
                    if (found[c] != null) continue;
                    foreach (var tok in WheelTokens[c])
                    {
                        if (tokens.Contains(tok) || (tok.Length > 3 && joined.Contains(tok))) { found[c] = t; break; }
                    }
                }
            }
            if (found[0] && found[1] && found[2] && found[3])
            {
                wheels = new Transform[4];
                radii = new float[4];
                for (int i = 0; i < 4; i++)
                {
                    var rs = found[i].GetComponentsInChildren<Renderer>();
                    Bounds wb = LocalBounds(root.transform, rs);
                    var pivot = new GameObject("WheelPivot_" + i).transform;
                    pivot.SetParent(root.transform, false);
                    pivot.localPosition = wb.center;
                    found[i].SetParent(pivot, true);
                    wheels[i] = pivot;
                    radii[i] = Mathf.Max(0.2f, wb.extents.y);
                }
            }

            var vis = new CarVisual
            {
                root = inst,
                paint = paint,
                headlight = MaterialLibrary.Emissive("Headlight", Color.white, Color.white),
                taillight = MaterialLibrary.Emissive("Taillight", Color.red, Color.red),
                reverseLight = MaterialLibrary.Emissive("Reverse", Color.white, Color.black),
                driverEye = new Vector3(-spec.widthM * 0.2f, spec.heightM - 0.18f, 0.1f),
                hoodCamera = new Vector3(0, spec.heightM * 0.82f, spec.lengthM * 0.18f),
                headlightPositions = new[] { new Vector3(-spec.widthM * 0.33f, 0.68f, spec.lengthM * 0.5f - 0.1f), new Vector3(spec.widthM * 0.33f, 0.68f, spec.lengthM * 0.5f - 0.1f) },
                exhaustPositions = new Vector3[0]
            };
            vis.renderers.AddRange(renderers);
            return vis;
        }

        static Bounds LocalBounds(Transform space, Renderer[] renderers)
        {
            bool init = false;
            var b = new Bounds();
            foreach (var r in renderers)
            {
                var wb = r.bounds;
                Vector3 c = wb.center, e = wb.extents;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 corner = c + Vector3.Scale(e, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    Vector3 lp = space.InverseTransformPoint(corner);
                    if (!init) { b = new Bounds(lp, Vector3.zero); init = true; }
                    else b.Encapsulate(lp);
                }
            }
            return b;
        }
    }
}
