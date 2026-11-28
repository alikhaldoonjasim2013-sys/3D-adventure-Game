using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace RealisticDriving
{
    public enum TimeOfDay { Morning, Noon, Sunset, Night }

    /// <summary>
    /// Lighting, sky, fog, reflections and post-processing for both the garage and the city,
    /// including time-of-day presets. Also configures URP quality at runtime and restores the
    /// pipeline asset when play mode ends in the editor.
    /// </summary>
    public sealed class EnvironmentController : MonoBehaviour
    {
        public Light Sun { get; private set; }
        public Volume PostVolume { get; private set; }
        public TimeOfDay Current { get; private set; }
        public bool IsNight { get { return Current == TimeOfDay.Night; } }
        public event Action<bool> NightChanged;
        public float MotionBlurAmount = 0.18f;

        Material _sky;
        VolumeProfile _profile;
        Tonemapping _tonemap;
        Bloom _bloom;
        ColorAdjustments _color;
        WhiteBalance _white;
        Vignette _vignette;
        MotionBlur _motion;
        DepthOfField _dof;
        FilmGrain _grain;
        ChromaticAberration _chroma;
        ReflectionProbe _cityProbe, _carProbe;
        Transform _carProbeTarget;
        float _probeTimer;
        readonly List<Material> _nightMaterials = new List<Material>();
        readonly List<Color> _nightColors = new List<Color>();
        StreetLightPool _streetLights;

        // Saved pipeline settings (restored in the editor so play mode doesn't dirty the asset).
        UniversalRenderPipelineAsset _urp;
        float _savedShadowDistance;
        int _savedShadowRes, _savedCascades, _savedMsaa;
        Vector3 _savedSplit;

        public void Initialize()
        {
            ConfigureQuality();
            var sunGo = new GameObject("Sun");
            sunGo.transform.SetParent(transform, false);
            Sun = sunGo.AddComponent<Light>();
            Sun.type = LightType.Directional;
            Sun.shadows = LightShadows.Soft;
            Sun.shadowStrength = 0.92f;
            Sun.shadowBias = 0.04f;
            Sun.shadowNormalBias = 0.35f;
            var sunData = sunGo.AddComponent<UniversalAdditionalLightData>();
            sunData.usePipelineSettings = true;
            RenderSettings.sun = Sun;

            var skyShader = Shader.Find("Skybox/Procedural");
            if (RenderSettings.skybox != null) _sky = new Material(RenderSettings.skybox);
            else if (skyShader != null) _sky = new Material(skyShader);
            if (_sky != null)
            {
                if (_sky.HasProperty("_SunDisk")) _sky.SetFloat("_SunDisk", 2f);
                RenderSettings.skybox = _sky;
            }
            RenderSettings.ambientMode = AmbientMode.Skybox;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;

            CreateVolume();
        }

        void ConfigureQuality()
        {
            QualitySettings.SetQualityLevel(QualitySettings.names.Length - 1, true);
            QualitySettings.anisotropicFiltering = AnisotropicFiltering.ForceEnable;
            QualitySettings.lodBias = 2f;
            QualitySettings.vSyncCount = 1;
            Application.targetFrameRate = -1;
            _urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (_urp == null) return;
            _savedShadowDistance = _urp.shadowDistance;
            _savedShadowRes = _urp.mainLightShadowmapResolution;
            _savedCascades = _urp.shadowCascadeCount;
            _savedSplit = _urp.cascade4Split;
            _savedMsaa = _urp.msaaSampleCount;
            _urp.mainLightShadowmapResolution = 4096;
            _urp.shadowCascadeCount = 4;
            _urp.msaaSampleCount = 1; // SMAA/TAA on the camera instead
        }

        public void SetShadowDistance(float d)
        {
            if (_urp == null) return;
            _urp.shadowDistance = d;
            _urp.cascade4Split = d > 60f ? new Vector3(0.06f, 0.16f, 0.4f) : new Vector3(0.12f, 0.29f, 0.54f);
        }

        void OnDestroy()
        {
#if UNITY_EDITOR
            if (_urp != null)
            {
                _urp.shadowDistance = _savedShadowDistance;
                _urp.mainLightShadowmapResolution = _savedShadowRes;
                _urp.shadowCascadeCount = _savedCascades;
                _urp.cascade4Split = _savedSplit;
                _urp.msaaSampleCount = _savedMsaa;
            }
#endif
        }

        void CreateVolume()
        {
            var go = new GameObject("PostProcessing");
            go.transform.SetParent(transform, false);
            PostVolume = go.AddComponent<Volume>();
            PostVolume.isGlobal = true;
            PostVolume.priority = 10f;
            _profile = ScriptableObject.CreateInstance<VolumeProfile>();
            PostVolume.sharedProfile = _profile;

            _tonemap = _profile.Add<Tonemapping>(true);
            _tonemap.mode.Override(TonemappingMode.ACES);
            _bloom = _profile.Add<Bloom>(true);
            _bloom.threshold.Override(1.1f);
            _bloom.intensity.Override(0.55f);
            _bloom.scatter.Override(0.68f);
            _bloom.highQualityFiltering.Override(true);
            _color = _profile.Add<ColorAdjustments>(true);
            _color.postExposure.Override(0f);
            _color.contrast.Override(8f);
            _color.saturation.Override(4f);
            _white = _profile.Add<WhiteBalance>(true);
            _vignette = _profile.Add<Vignette>(true);
            _vignette.intensity.Override(0.2f);
            _vignette.smoothness.Override(0.45f);
            _motion = _profile.Add<MotionBlur>(true);
            _motion.mode.Override(MotionBlurMode.CameraOnly);
            _motion.quality.Override(MotionBlurQuality.Medium);
            _motion.intensity.Override(MotionBlurAmount);
            _motion.clamp.Override(0.04f);
            _dof = _profile.Add<DepthOfField>(true);
            _dof.mode.Override(DepthOfFieldMode.Off);
            _grain = _profile.Add<FilmGrain>(true);
            _grain.type.Override(FilmGrainLookup.Thin1);
            _grain.intensity.Override(0.12f);
            _grain.response.Override(0.85f);
            _chroma = _profile.Add<ChromaticAberration>(true);
            _chroma.intensity.Override(0.04f);
        }

        // ------------------------------------------------------------------ garage / city modes

        public void SetupGarage(Transform focus)
        {
            if (_sky != null) RenderSettings.skybox = _sky;
            RenderSettings.fog = false;
            Sun.enabled = false;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.06f, 0.065f, 0.075f);
            SetShadowDistance(25f);
            _dof.mode.Override(DepthOfFieldMode.Gaussian);
            _dof.gaussianStart.Override(9f);
            _dof.gaussianEnd.Override(28f);
            _dof.gaussianMaxRadius.Override(1f);
            _motion.intensity.Override(0f);
            _color.postExposure.Override(0.35f);
            _white.temperature.Override(0f);
            _bloom.intensity.Override(0.5f);
            if (_streetLights != null) _streetLights.enabled = false;
        }

        public void SetupCity(CityWorld world, TimeOfDay tod)
        {
            Sun.enabled = true;
            RenderSettings.fog = true;
            _dof.mode.Override(DepthOfFieldMode.Off);
            _motion.intensity.Override(MotionBlurAmount);
            SetShadowDistance(160f);

            _nightMaterials.Clear();
            _nightColors.Clear();
            foreach (var m in world.FacadeMaterials) { _nightMaterials.Add(m); _nightColors.Add(m.name.StartsWith("Storefront") ? Color.white * 0.6f : Color.white * 1.3f); }
            foreach (var m in world.NightEmissive)
            {
                _nightMaterials.Add(m);
                _nightColors.Add(m.name.StartsWith("Aviation") ? new Color(1f, 0.05f, 0.02f) * 12f : new Color(1f, 0.82f, 0.55f) * 14f);
            }

            if (_cityProbe == null)
            {
                var pgo = new GameObject("CityReflections");
                pgo.transform.SetParent(transform, false);
                pgo.transform.position = new Vector3(0f, 30f, 0f);
                _cityProbe = pgo.AddComponent<ReflectionProbe>();
                _cityProbe.mode = ReflectionProbeMode.Realtime;
                _cityProbe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
                _cityProbe.timeSlicingMode = ReflectionProbeTimeSlicingMode.NoTimeSlicing;
                _cityProbe.size = new Vector3(5000f, 1200f, 5000f);
                _cityProbe.resolution = 256;
                _cityProbe.farClipPlane = 2500f;
                _cityProbe.importance = 0;
                _cityProbe.hdr = true;

                var cgo = new GameObject("CarReflections");
                cgo.transform.SetParent(transform, false);
                _carProbe = cgo.AddComponent<ReflectionProbe>();
                _carProbe.mode = ReflectionProbeMode.Realtime;
                _carProbe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
                _carProbe.timeSlicingMode = ReflectionProbeTimeSlicingMode.IndividualFaces;
                _carProbe.size = new Vector3(60f, 40f, 60f);
                _carProbe.resolution = 128;
                _carProbe.nearClipPlane = 1.5f;
                _carProbe.farClipPlane = 450f;
                _carProbe.importance = 10;
                _carProbe.hdr = true;
                _carProbe.boxProjection = false;
                _carProbe.cullingMask = ~((1 << VehicleController.PlayerLayer) | (1 << VehicleController.TrafficLayer));
            }

            if (_streetLights == null)
            {
                _streetLights = gameObject.AddComponent<StreetLightPool>();
                _streetLights.Initialize(world.Props.LampLightPoints);
            }
            _streetLights.enabled = true;
            ApplyTimeOfDay(tod);
        }

        public void FollowWithReflections(Transform target)
        {
            _carProbeTarget = target;
            if (_streetLights != null) _streetLights.Focus = target;
        }

        public void ApplyTimeOfDay(TimeOfDay tod)
        {
            bool wasNight = IsNight;
            Current = tod;
            float elev, azim, intensity, exposure, atmosphere, fogDensity, post, temp, bloom;
            Color sunColor, fogColor, skyTint, ground;
            switch (tod)
            {
                case TimeOfDay.Morning:
                    elev = 16f; azim = 105f; intensity = 1.9f; sunColor = new Color(1f, 0.84f, 0.66f);
                    exposure = 1.15f; atmosphere = 1.15f; skyTint = new Color(0.55f, 0.6f, 0.68f); ground = new Color(0.38f, 0.36f, 0.33f);
                    fogColor = new Color(0.74f, 0.73f, 0.72f); fogDensity = 0.0011f; post = 0.15f; temp = 8f; bloom = 0.6f;
                    break;
                case TimeOfDay.Sunset:
                    elev = 5f; azim = 255f; intensity = 1.55f; sunColor = new Color(1f, 0.56f, 0.3f);
                    exposure = 1.25f; atmosphere = 1.7f; skyTint = new Color(0.6f, 0.52f, 0.5f); ground = new Color(0.36f, 0.3f, 0.27f);
                    fogColor = new Color(0.78f, 0.6f, 0.48f); fogDensity = 0.0013f; post = 0.35f; temp = 18f; bloom = 0.75f;
                    break;
                case TimeOfDay.Night:
                    elev = 38f; azim = 210f; intensity = 0.07f; sunColor = new Color(0.55f, 0.65f, 1f);
                    exposure = 0.035f; atmosphere = 0.6f; skyTint = new Color(0.3f, 0.35f, 0.5f); ground = new Color(0.05f, 0.05f, 0.06f);
                    fogColor = new Color(0.035f, 0.04f, 0.055f); fogDensity = 0.0016f; post = 0.9f; temp = -12f; bloom = 1.1f;
                    break;
                default: // Noon
                    elev = 58f; azim = 160f; intensity = 2.2f; sunColor = new Color(1f, 0.96f, 0.91f);
                    exposure = 1.25f; atmosphere = 1.0f; skyTint = new Color(0.5f, 0.55f, 0.62f); ground = new Color(0.4f, 0.39f, 0.37f);
                    fogColor = new Color(0.72f, 0.77f, 0.84f); fogDensity = 0.0009f; post = 0f; temp = 0f; bloom = 0.5f;
                    break;
            }
            Sun.transform.rotation = Quaternion.Euler(elev, azim, 0f);
            Sun.color = sunColor;
            Sun.intensity = intensity;
            Sun.shadows = tod == TimeOfDay.Night ? LightShadows.Soft : LightShadows.Soft;
            Sun.shadowStrength = tod == TimeOfDay.Night ? 0.6f : 0.92f;
            if (_sky != null)
            {
                if (_sky.HasProperty("_Exposure")) _sky.SetFloat("_Exposure", exposure);
                if (_sky.HasProperty("_AtmosphereThickness")) _sky.SetFloat("_AtmosphereThickness", atmosphere);
                if (_sky.HasProperty("_SkyTint")) _sky.SetColor("_SkyTint", skyTint);
                if (_sky.HasProperty("_GroundColor")) _sky.SetColor("_GroundColor", ground);
                if (_sky.HasProperty("_SunSize")) _sky.SetFloat("_SunSize", tod == TimeOfDay.Night ? 0.03f : 0.045f);
                RenderSettings.skybox = _sky;
            }
            RenderSettings.ambientMode = AmbientMode.Skybox;
            RenderSettings.ambientIntensity = tod == TimeOfDay.Night ? 1.6f : 1f;
            RenderSettings.fogColor = fogColor;
            RenderSettings.fogDensity = fogDensity;
            RenderSettings.reflectionIntensity = tod == TimeOfDay.Night ? 0.7f : 1f;
            DynamicGI.UpdateEnvironment();

            _color.postExposure.Override(post);
            _white.temperature.Override(temp);
            _bloom.intensity.Override(bloom);
            _bloom.threshold.Override(tod == TimeOfDay.Night ? 0.9f : 1.1f);

            bool night = tod == TimeOfDay.Night;
            for (int i = 0; i < _nightMaterials.Count; i++)
            {
                var m = _nightMaterials[i];
                if (m == null) continue;
                bool storefront = m.name.StartsWith("Storefront");
                Color c = night ? _nightColors[i] : (storefront ? Color.white * 0.08f : Color.black);
                if (!night && tod == TimeOfDay.Sunset && !storefront && m.name.StartsWith("Facade")) c = Color.white * 0.25f;
                if (!night && m.name.StartsWith("Aviation")) c = new Color(1f, 0.05f, 0.02f) * 3f;
                m.SetColor("_EmissionColor", c);
            }
            if (_streetLights != null) _streetLights.LightsOn = night || tod == TimeOfDay.Sunset;
            if (_cityProbe != null) _cityProbe.RenderProbe();
            if (wasNight != night && NightChanged != null) NightChanged(night);
            else if (NightChanged != null) NightChanged(night);
        }

        void LateUpdate()
        {
            if (_carProbe != null && _carProbeTarget != null && _carProbe.isActiveAndEnabled)
            {
                _carProbe.transform.position = _carProbeTarget.position + Vector3.up * 1.2f;
                _probeTimer -= Time.unscaledDeltaTime;
                if (_probeTimer <= 0f)
                {
                    _probeTimer = 0.05f;
                    _carProbe.RenderProbe();
                }
            }
        }

        /// <summary>Disables temporal effects (motion blur, depth of field) for clean still captures.</summary>
        public void SetCaptureMode(bool capture)
        {
            if (_motion == null) return;
            _motion.active = !capture;
            _dof.active = !capture;
            _grain.active = !capture;
        }

        public void SetSpeedEffects(float speedKmh)
        {
            if (_chroma == null) return;
            float k = Mathf.Clamp01((speedKmh - 120f) / 180f);
            _chroma.intensity.Override(0.04f + 0.1f * k);
        }
    }

    /// <summary>
    /// A small pool of real spot lights that is continuously reassigned to the street lamps closest
    /// to the camera, so hundreds of lamps can appear lit with a bounded lighting cost.
    /// </summary>
    public sealed class StreetLightPool : MonoBehaviour
    {
        public int PoolSize = 36;
        public bool LightsOn;
        public Transform Focus;
        readonly List<Light> _lights = new List<Light>();
        List<Transform> _points;
        float _timer;
        readonly List<KeyValuePair<float, Transform>> _sorted = new List<KeyValuePair<float, Transform>>();

        public void Initialize(List<Transform> points)
        {
            _points = points;
            for (int i = 0; i < PoolSize; i++)
            {
                var go = new GameObject("StreetLight" + i);
                go.transform.SetParent(transform, false);
                var l = go.AddComponent<Light>();
                l.type = LightType.Spot;
                l.spotAngle = 120f;
                l.innerSpotAngle = 60f;
                l.range = 32f;
                l.intensity = 28f;
                l.color = new Color(1f, 0.8f, 0.55f);
                l.shadows = LightShadows.None;
                l.enabled = false;
                _lights.Add(l);
            }
        }

        void OnDisable()
        {
            foreach (var l in _lights) if (l != null) l.enabled = false;
        }

        void Update()
        {
            if (_points == null) return;
            if (!LightsOn)
            {
                foreach (var l in _lights) if (l.enabled) l.enabled = false;
                return;
            }
            _timer -= Time.deltaTime;
            if (_timer > 0f) return;
            _timer = 0.3f;
            Vector3 focus = Focus != null ? Focus.position : (Camera.main != null ? Camera.main.transform.position : Vector3.zero);
            _sorted.Clear();
            foreach (var p in _points)
            {
                if (p == null) continue;
                float d = (p.position - focus).sqrMagnitude;
                if (d < 160f * 160f) _sorted.Add(new KeyValuePair<float, Transform>(d, p));
            }
            _sorted.Sort((a, b) => a.Key.CompareTo(b.Key));
            for (int i = 0; i < _lights.Count; i++)
            {
                var l = _lights[i];
                if (i < _sorted.Count)
                {
                    l.transform.SetPositionAndRotation(_sorted[i].Value.position, _sorted[i].Value.rotation);
                    l.enabled = true;
                }
                else l.enabled = false;
            }
        }
    }
}
