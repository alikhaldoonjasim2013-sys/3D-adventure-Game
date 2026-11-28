using UnityEngine;

namespace RealisticDriving
{
    /// <summary>Headlights (real spot lights), daytime running lights, brake and reverse lights.</summary>
    public class CarLights : MonoBehaviour
    {
        public bool HeadlightsOn { get; private set; }
        bool manualOverride;
        bool manualState;

        CarController car;
        Light[] beams;
        Light brakeGlow;

        static readonly Color DRL = new Color(1.4f, 1.4f, 1.5f);
        static readonly Color HeadOn = new Color(9f, 9f, 9.5f);
        static readonly Color TailOn = new Color(1.6f, 0.03f, 0.02f);
        static readonly Color TailOff = new Color(0.15f, 0.005f, 0.002f);
        static readonly Color BrakeOn = new Color(9f, 0.15f, 0.08f);
        static readonly Color ReverseOn = new Color(5f, 5f, 5f);

        public void Initialize(CarController controller)
        {
            car = controller;
            var vis = car.Visual;
            Vector3[] pos = vis != null && vis.headlightPositions != null && vis.headlightPositions.Length > 0
                ? vis.headlightPositions
                : new[] { new Vector3(-car.Spec.widthM * 0.33f, 0.65f, car.Spec.lengthM * 0.5f), new Vector3(car.Spec.widthM * 0.33f, 0.65f, car.Spec.lengthM * 0.5f) };

            beams = new Light[pos.Length];
            for (int i = 0; i < pos.Length; i++)
            {
                var go = new GameObject("HeadlightBeam");
                go.transform.SetParent(transform, false);
                go.transform.localPosition = pos[i] + new Vector3(0, 0, 0.05f);
                go.transform.localRotation = Quaternion.Euler(4f, pos[i].x > 0 ? 3f : -3f, 0);
                var l = go.AddComponent<Light>();
                l.type = LightType.Spot;
                l.range = 85f;
                l.spotAngle = 75f;
                l.innerSpotAngle = 28f;
                l.intensity = 38f;
                l.color = new Color(1f, 0.97f, 0.92f);
                l.shadows = i == 0 ? LightShadows.Soft : LightShadows.None;
                l.shadowStrength = 0.8f;
                l.renderMode = LightRenderMode.ForcePixel;
                l.enabled = false;
                beams[i] = l;
            }

            var bg = new GameObject("BrakeGlow");
            bg.transform.SetParent(transform, false);
            bg.transform.localPosition = new Vector3(0, 0.7f, -car.Spec.lengthM * 0.5f - 0.3f);
            brakeGlow = bg.AddComponent<Light>();
            brakeGlow.type = LightType.Point;
            brakeGlow.range = 6f;
            brakeGlow.intensity = 0f;
            brakeGlow.color = new Color(1f, 0.05f, 0.02f);
            brakeGlow.shadows = LightShadows.None;
        }

        public void Toggle()
        {
            manualOverride = true;
            manualState = !HeadlightsOn;
        }

        void Update()
        {
            if (car == null) return;
            bool night = WorldState.NightFactor > 0.5f;
            HeadlightsOn = manualOverride ? manualState : night;
            foreach (var b in beams) if (b != null) b.enabled = HeadlightsOn;

            var vis = car.Visual;
            if (vis == null) return;
            bool braking = car.BrakeInput > 0.05f && car.ControlsEnabled;
            bool reversing = car.Powertrain != null && car.Powertrain.CurrentOrPendingGear < 0;

            MaterialLibrary.SetEmission(vis.headlight, HeadlightsOn ? HeadOn : DRL);
            MaterialLibrary.SetEmission(vis.taillight, braking ? BrakeOn : (HeadlightsOn ? TailOn : TailOff));
            MaterialLibrary.SetEmission(vis.reverseLight, reversing ? ReverseOn : Color.black);
            if (brakeGlow != null) brakeGlow.intensity = braking ? 2.5f * WorldState.NightFactor : 0f;
        }
    }
}
