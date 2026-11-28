using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace RealisticDriving
{
    /// <summary>Global, cross-system state.</summary>
    public static class WorldState
    {
        /// <summary>0 = full daylight, 1 = night.</summary>
        public static float NightFactor;
        public static RoadNetwork Roads;
        public static bool UseMph;
    }

    public enum TimeOfDay { Morning, Noon, GoldenHour, Night }

    /// <summary>
    /// Sun / sky / fog / ambient lighting, post-processing volume and the reflection probe that
    /// follows the player so car paint reflects the actual city.
    /// </summary>
    public class EnvironmentController : MonoBehaviour
    {
        public TimeOfDay Current { get; private set; } = TimeOfDay.GoldenHour;
        public event Action<float> OnNightFactorChanged;

        Light sun;
        Material sky;
        VolumeProfile profile;
        ColorAdjustments colorAdjust;
        WhiteBalance whiteBalance;
        Bloom bloom;
        DepthOfField dof;
        MotionBlur motionBlur;
        Vignette vignette;
        ReflectionProbe probe;
        Transform probeTarget;

        struct Preset
        {
            public float elevation, azimuth, kelvin, intensity, skyExposure, atmosphere, fogDensity, postExposure, ambient, wbTemp, night;
            public Color fog, skyTint, ground;
        }

        static Preset Get(TimeOfDay t)
        {
            switch (t)
            {
                case TimeOfDay.Morning:
                    return new Preset { elevation = 17f, azimuth = 75f, kelvin = 4700f, intensity = 2.1f, skyExposure = 1.15f, atmosphere = 1.05f, fogDensity = 0.0011f, postExposure = 0.15f, ambient = 1f, wbTemp = 4f, night = 0f, fog = new Color(0.62f, 0.67f, 0.74f), skyTint = new Color(0.5f, 0.5f, 0.52f), ground = new Color(0.37f, 0.35f, 0.34f) };
                case TimeOfDay.Noon:
                    return new Preset { elevation = 58f, azimuth = 160f, kelvin = 5900f, intensity = 2.6f, skyExposure = 1.25f, atmosphere = 0.9f, fogDensity = 0.0007f, postExposure = -0.25f, ambient = 1f, wbTemp = 0f, night = 0f, fog = new Color(0.66f, 0.72f, 0.8f), skyTint = new Color(0.5f, 0.5f, 0.5f), ground = new Color(0.4f, 0.38f, 0.36f) };
                case TimeOfDay.Night:
                    return new Preset { elevation = 38f, azimuth = 210f, kelvin = 9000f, intensity = 0.07f, skyExposure = 0.035f, atmosphere = 0.7f, fogDensity = 0.0017f, postExposure = 0.9f, ambient = 0.35f, wbTemp = -8f, night = 1f, fog = new Color(0.035f, 0.045f, 0.065f), skyTint = new Color(0.32f, 0.36f, 0.5f), ground = new Color(0.05f, 0.05f, 0.06f) };
                default:
                    return new Preset { elevation = 6.5f, azimuth = 255f, kelvin = 3300f, intensity = 1.7f, skyExposure = 1.1f, atmosphere = 1.5f, fogDensity = 0.0015f, postExposure = 0.25f, ambient = 1f, wbTemp = 10f, night = 0f, fog = new Color(0.78f, 0.6f, 0.45f), skyTint = new Color(0.55f, 0.48f, 0.45f), ground = new Color(0.36f, 0.3f, 0.26f) };
            }
        }

        public static EnvironmentController Create()
        {
            var go = new GameObject("Environment");
            var env = go.AddComponent<EnvironmentController>();
            env.Build();
            return env;
        }

        void Build()
        {
            GraphicsSettings.lightsUseLinearIntensity = true;
            GraphicsSettings.lightsUseColorTemperature = true;

            var sunGo = new GameObject("Sun");
            sunGo.transform.SetParent(transform, false);
            sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 1f;
            sun.shadowBias = 0.04f;
            sun.shadowNormalBias = 0.3f;
            sun.useColorTemperature = true;
            sun.color = Color.white;
            RenderSettings.sun = sun;

            sky = MaterialLibrary.Skybox();
            RenderSettings.skybox = sky;
            RenderSettings.ambientMode = AmbientMode.Skybox;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;

            // post-processing
            var volGo = new GameObject("PostProcessing");
            volGo.transform.SetParent(transform, false);
            var vol = volGo.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.priority = 10f;
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            vol.sharedProfile = profile;

            var tone = profile.Add<Tonemapping>(true);
            tone.mode.Override(TonemappingMode.ACES);
            bloom = profile.Add<Bloom>(true);
            bloom.threshold.Override(1.0f);
            bloom.intensity.Override(0.35f);
            bloom.scatter.Override(0.68f);
            bloom.highQualityFiltering.Override(true);
            colorAdjust = profile.Add<ColorAdjustments>(true);
            colorAdjust.contrast.Override(12f);
            colorAdjust.saturation.Override(6f);
            whiteBalance = profile.Add<WhiteBalance>(true);
            vignette = profile.Add<Vignette>(true);
            vignette.intensity.Override(0.22f);
            vignette.smoothness.Override(0.45f);
            motionBlur = profile.Add<MotionBlur>(true);
            motionBlur.mode.Override(MotionBlurMode.CameraOnly);
            motionBlur.quality.Override(MotionBlurQuality.High);
            motionBlur.intensity.Override(0.18f);
            motionBlur.clamp.Override(0.04f);
            var ca = profile.Add<ChromaticAberration>(true);
            ca.intensity.Override(0.035f);
            var grain = profile.Add<FilmGrain>(true);
            grain.type.Override(FilmGrainLookup.Thin1);
            grain.intensity.Override(0.12f);
            dof = profile.Add<DepthOfField>(true);
            dof.mode.Override(DepthOfFieldMode.Off);

            // city reflection probe (follows the player)
            var probeGo = new GameObject("CityReflectionProbe");
            probeGo.transform.SetParent(transform, false);
            probe = probeGo.AddComponent<ReflectionProbe>();
            probe.mode = ReflectionProbeMode.Realtime;
            probe.refreshMode = ReflectionProbeRefreshMode.EveryFrame;
            probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.IndividualFaces;
            probe.resolution = 256;
            probe.size = new Vector3(4000f, 1000f, 4000f);
            probe.boxProjection = false;
            probe.hdr = true;
            probe.importance = 1;
            probe.nearClipPlane = 0.5f;
            probe.farClipPlane = 1200f;
            probe.shadowDistance = 60f;
            probe.cullingMask = ~(1 << CarBuilder.PlayerLayer);
            probe.clearFlags = ReflectionProbeClearFlags.Skybox;
            QualitySettings.realtimeReflectionProbes = true;

            Apply(Current);
        }

        public void SetProbeTarget(Transform t) => probeTarget = t;

        void LateUpdate()
        {
            if (probe != null && probeTarget != null)
                probe.transform.position = probeTarget.position + Vector3.up * 1.2f;
        }

        public void Cycle()
        {
            Apply((TimeOfDay)(((int)Current + 1) % 4));
        }

        public void Apply(TimeOfDay t)
        {
            Current = t;
            var p = Get(t);
            sun.transform.rotation = Quaternion.Euler(p.elevation, p.azimuth, 0f);
            sun.colorTemperature = p.kelvin;
            sun.intensity = p.intensity;
            sun.shadowStrength = t == TimeOfDay.Night ? 0.6f : 1f;

            if (sky.HasProperty("_SunSize"))
            {
                sky.SetFloat("_SunSize", t == TimeOfDay.Night ? 0.02f : 0.035f);
                sky.SetFloat("_SunSizeConvergence", 6f);
                sky.SetFloat("_AtmosphereThickness", p.atmosphere);
                sky.SetColor("_SkyTint", p.skyTint);
                sky.SetColor("_GroundColor", p.ground);
                sky.SetFloat("_Exposure", p.skyExposure);
            }
            RenderSettings.ambientIntensity = p.ambient;
            RenderSettings.reflectionIntensity = t == TimeOfDay.Night ? 0.6f : 1f;
            RenderSettings.fogColor = p.fog;
            RenderSettings.fogDensity = p.fogDensity;

            colorAdjust.postExposure.Override(p.postExposure);
            whiteBalance.temperature.Override(p.wbTemp);
            bloom.intensity.Override(t == TimeOfDay.Night ? 0.8f : 0.35f);

            DynamicGI.UpdateEnvironment();
            WorldState.NightFactor = p.night;
            OnNightFactorChanged?.Invoke(p.night);
        }

        public void SetGarageMode(bool garage, float focusDistance = 6f)
        {
            if (garage)
            {
                dof.mode.Override(DepthOfFieldMode.Bokeh);
                dof.focusDistance.Override(focusDistance);
                dof.aperture.Override(2.8f);
                dof.focalLength.Override(85f);
                motionBlur.intensity.Override(0f);
                vignette.intensity.Override(0.32f);
            }
            else
            {
                dof.mode.Override(DepthOfFieldMode.Off);
                motionBlur.intensity.Override(0.18f);
                vignette.intensity.Override(0.22f);
            }
        }

        public void SetFocusDistance(float d)
        {
            if (dof != null) dof.focusDistance.Override(d);
        }

        public void SetMotionBlur(float intensity)
        {
            if (motionBlur != null) motionBlur.intensity.Override(intensity);
        }
    }
}
