using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace RealisticDriving
{
    /// <summary>Animates wheels, suspension, steering wheel, lamps and the active spoiler.</summary>
    public sealed class VehicleVisuals : MonoBehaviour
    {
        public bool HeadlightsOn;
        public bool HighQualityLights = true;

        VehicleController _car;
        CarVisual _vis;
        Light[] _beams;
        Light _tailGlow;
        Quaternion _steeringBase;
        float _spoilerT;
        float _brakeGlow;
        static readonly Color HeadDrl = new Color(1f, 1f, 1f) * 1.5f;
        static readonly Color HeadLow = new Color(1f, 0.98f, 0.93f) * 9f;
        static readonly Color TailOff = new Color(0.25f, 0.004f, 0f) * 0.4f;
        static readonly Color TailOn = new Color(1f, 0.02f, 0.005f) * 2.2f;
        static readonly Color TailBrake = new Color(1f, 0.02f, 0.005f) * 9f;

        public void Initialize(VehicleController car, CarVisual vis, bool createLights)
        {
            _car = car;
            _vis = vis;
            if (vis.SteeringWheel != null) _steeringBase = vis.SteeringWheel.localRotation;
            if (createLights)
            {
                _beams = new Light[vis.HeadlightPoints.Count];
                for (int i = 0; i < _beams.Length; i++)
                {
                    var go = new GameObject("HeadlightBeam");
                    go.transform.SetParent(vis.Root.transform, false);
                    go.transform.localPosition = vis.HeadlightPoints[i];
                    go.transform.localRotation = Quaternion.Euler(4.5f, (i % 2 == 0 ? -1f : 1f) * 2f, 0f);
                    var l = go.AddComponent<Light>();
                    l.type = LightType.Spot;
                    l.range = 75f;
                    l.spotAngle = 62f;
                    l.innerSpotAngle = 28f;
                    l.intensity = 0f;
                    l.color = new Color(1f, 0.97f, 0.9f);
                    l.shadows = HighQualityLights && i == 0 ? LightShadows.Soft : LightShadows.None;
                    l.renderMode = LightRenderMode.ForcePixel;
                    l.enabled = false;
                    var data = go.AddComponent<UniversalAdditionalLightData>();
                    data.usePipelineSettings = true;
                    _beams[i] = l;
                }
                var tg = new GameObject("TailGlow");
                tg.transform.SetParent(vis.Root.transform, false);
                var center = Vector3.zero;
                foreach (var p in vis.TaillightPoints) center += p;
                if (vis.TaillightPoints.Count > 0) center /= vis.TaillightPoints.Count;
                tg.transform.localPosition = center + new Vector3(0f, -0.1f, -1.4f);
                _tailGlow = tg.AddComponent<Light>();
                _tailGlow.type = LightType.Point;
                _tailGlow.range = 4.5f;
                _tailGlow.color = new Color(1f, 0.05f, 0.02f);
                _tailGlow.intensity = 0f;
                _tailGlow.shadows = LightShadows.None;
                _tailGlow.enabled = false;
            }
            UpdateLamps(0f);
        }

        void LateUpdate()
        {
            if (_car == null || _vis == null) return;
            var wheels = _car.Wheels;
            for (int i = 0; i < 4; i++)
            {
                var w = wheels[i];
                if (w == null) continue;
                var pivot = _vis.WheelPivots[i];
                if (pivot == null) continue;
                pivot.localPosition = w.CenterLocal;
                pivot.localRotation = Quaternion.Euler(0f, w.SteerAngleDeg, 0f);
                var spin = _vis.WheelSpinners[i];
                if (spin != null) spin.localRotation = Quaternion.Euler(w.SpinAngleDeg, 0f, 0f);
            }
            if (_vis.SteeringWheel != null && _car.Spec != null)
            {
                float wheelDeg = _car.SteerAngleDeg * _car.Spec.steeringRatio;
                _vis.SteeringWheel.localRotation = _steeringBase * Quaternion.Euler(0f, 0f, -wheelDeg);
            }
            if (_vis.ActiveSpoiler != null)
            {
                float target = _car.SpeedKmh > 90f ? 1f : _car.SpeedKmh < 60f ? 0f : _spoilerT;
                _spoilerT = Mathf.MoveTowards(_spoilerT, target, Time.deltaTime * 0.8f);
                _vis.ActiveSpoiler.localPosition = new Vector3(_vis.ActiveSpoiler.localPosition.x, _vis.ActiveSpoiler.localPosition.y, _vis.ActiveSpoiler.localPosition.z);
                _vis.ActiveSpoiler.localRotation = Quaternion.Euler(-14f * _spoilerT, 0f, 0f);
            }
            UpdateLamps(Time.deltaTime);
        }

        void UpdateLamps(float dt)
        {
            if (_vis == null) return;
            bool braking = _car != null && _car.Brake > 0.05f && _car.Powertrain != null;
            _brakeGlow = Mathf.MoveTowards(_brakeGlow, braking ? 1f : 0f, dt * 12f);
            if (_vis.HeadLamp != null) MaterialLibrary.SetEmission(_vis.HeadLamp, HeadlightsOn ? HeadLow : HeadDrl);
            if (_vis.TailLamp != null)
            {
                Color baseTail = HeadlightsOn ? TailOn : TailOff;
                MaterialLibrary.SetEmission(_vis.TailLamp, Color.Lerp(baseTail, TailBrake, _brakeGlow));
            }
            bool reversing = _car != null && _car.Powertrain != null && _car.Powertrain.Gear < 0;
            if (_vis.ReverseLamp != null) MaterialLibrary.SetEmission(_vis.ReverseLamp, reversing ? Color.white * 2.5f : Color.black);
            if (_beams != null)
                foreach (var b in _beams)
                {
                    if (b == null) continue;
                    b.enabled = HeadlightsOn;
                    b.intensity = HeadlightsOn ? 9f : 0f;
                }
            if (_tailGlow != null)
            {
                float k = (HeadlightsOn ? 0.25f : 0f) + _brakeGlow * 0.8f;
                _tailGlow.enabled = k > 0.01f;
                _tailGlow.intensity = k;
            }
        }
    }
}
