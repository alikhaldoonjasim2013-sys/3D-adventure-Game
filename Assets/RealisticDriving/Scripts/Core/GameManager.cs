using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RealisticDriving
{
    /// <summary>
    /// Entry point placed in the CityDrive scene. Flow: showroom (pick a real car and paint) ->
    /// city generation -> drive. Everything is generated at runtime, so the scene only needs this
    /// component.
    ///
    /// Using real 3D models: put a prefab at Assets/RealisticDriving/Resources/CarModels/&lt;car id&gt;
    /// (ids are listed in CarDatabase, e.g. "porsche_911_carrera_s_992"). The prefab must face +Z,
    /// sit on the ground at y = 0 with the origin midway between the axles, use metres, and contain
    /// wheel objects named e.g. "Wheel_FL", "Wheel_FR", "Wheel_RL", "Wheel_RR". The physics keeps
    /// using the real specification; only the visuals change.
    /// </summary>
    public sealed class GameManager : MonoBehaviour
    {
        enum State { Garage, Loading, Driving }

        State _state;
        EnvironmentController _env;
        Camera _camera;
        CarCamera _carCam;
        OrbitCamera _orbit;
        Showroom _showroom;
        GarageUI _garageUI;
        PauseMenu _pause;
        LoadingScreen _loading;
        DrivingHUD _hud;
        CityWorld _city;
        CityLayout _layout;
        TrafficSignalSystem _signals;
        TrafficManager _traffic;

        CarVisual _preview;
        int _carIndex, _paintIndex;

        VehicleController _player;
        CarVisual _playerVisual;
        VehicleVisuals _playerVisuals;
        VehicleAudio _playerAudio;
        PlayerVehicleInput _playerInput;
        bool _headlights;
        bool _userLightsOverride;

        // Automation hooks (used by test harnesses; handy for debugging from other scripts).
        public bool IsInGarage { get { return _state == State.Garage; } }
        public bool IsDriving { get { return _state == State.Driving; } }
        public VehicleController Player { get { return _player; } }
        public PlayerVehicleInput PlayerInput { get { return _playerInput; } }
        public Camera MainCamera { get { return _camera; } }
        public CarCamera DrivingCamera { get { return _carCam; } }
        public EnvironmentController Environment { get { return _env; } }
        public CityWorld City { get { return _city; } }
        public void SelectCarByIndex(int index) { if (_state == State.Garage) SelectCar(Mathf.Clamp(index, 0, CarDatabase.All.Count - 1)); }
        public void StartDriving() { if (_state == State.Garage) StartCoroutine(DriveRoutine()); }
        public void BackToGarage() { if (_state == State.Driving) ReturnToGarage(); }
        public void ApplyCurrentSettings() { ApplySettings(); }

        void Awake()
        {
            Time.fixedDeltaTime = 0.01f;
            Time.maximumDeltaTime = 0.1f;
            Physics.defaultSolverIterations = 8;
            Physics.defaultSolverVelocityIterations = 2;
            Application.runInBackground = true;
            AudioListener.volume = GameSettings.Volume;

            _env = new GameObject("Environment").AddComponent<EnvironmentController>();
            _env.Initialize();
            _env.NightChanged += OnNightChanged;

            _camera = CarCamera.CreateMainCamera();
            _carCam = _camera.gameObject.AddComponent<CarCamera>();
            _carCam.enabled = false;
            _orbit = _camera.gameObject.AddComponent<OrbitCamera>();

            var ui = new GameObject("UI");
            _garageUI = ui.AddComponent<GarageUI>();
            _garageUI.Build();
            _garageUI.CarChanged += SelectCar;
            _garageUI.PaintChanged += SelectPaint;
            _garageUI.Drive += () => { if (_state == State.Garage) StartCoroutine(DriveRoutine()); };
            _pause = ui.AddComponent<PauseMenu>();
            _pause.Build();
            _pause.Resume += () => SetPaused(false);
            _pause.ResetCar += () => { SetPaused(false); ResetToRoad(); };
            _pause.Garage += () => { SetPaused(false); ReturnToGarage(); };
            _pause.Quit += QuitGame;
            _pause.CameraNext += () => { _carCam.NextMode(); GameSettings.Camera = _carCam.Mode; };
            _pause.CameraName = () => _carCam.Mode.ToString();
            _pause.SettingsChanged += ApplySettings;
            _loading = ui.AddComponent<LoadingScreen>();
            _loading.Build();
            _hud = ui.AddComponent<DrivingHUD>();
        }

        void Start()
        {
            _carIndex = CarDatabase.IndexOf(GameSettings.SelectedCar);
            EnterGarage();
        }

        // ------------------------------------------------------------------ garage

        void EnterGarage()
        {
            _state = State.Garage;
            if (_showroom == null) _showroom = Showroom.Create();
            _showroom.gameObject.SetActive(true);
            if (_city != null) _city.Root.SetActive(false);
            if (_traffic != null) _traffic.gameObject.SetActive(false);
            if (_signals != null) _signals.gameObject.SetActive(false);
            _env.SetupGarage(_showroom.Turntable);
            _carCam.enabled = false;
            _orbit.enabled = true;
            _orbit.Focus = _showroom.Focus;
            _camera.fieldOfView = 34f;
            _camera.nearClipPlane = 0.1f;
            _hud.Show(false);
            _garageUI.Show(true);
            SelectCar(_carIndex);
        }

        void SelectCar(int index)
        {
            _carIndex = index;
            var spec = CarDatabase.All[index];
            GameSettings.SelectedCar = spec.id;
            _paintIndex = Mathf.Clamp(GameSettings.PaintIndex(spec.id), 0, spec.paints.Length - 1);
            if (_preview != null) Destroy(_preview.Root);
            _preview = CarBodyBuilder.Build(spec, spec.paints[_paintIndex], false, true);
            _preview.Root.transform.SetParent(_showroom.Turntable, false);
            _preview.Root.transform.localPosition = new Vector3(0f, 0.06f, 0f);
            SetLayerRecursive(_preview.Root, VehicleController.PlayerLayer);
            // Rest the wheels at their natural positions.
            for (int i = 0; i < 4; i++)
            {
                var pivot = _preview.WheelPivots[i];
                if (pivot != null) pivot.localRotation = Quaternion.Euler(0f, i < 2 ? 12f : 0f, 0f);
            }
            _orbit.Distance = Mathf.Clamp(spec.lengthM * 1.65f, 6.5f, 10f);
            _garageUI.SetCar(index, _paintIndex);
            _showroom.RenderReflections();
            GameSettings.Save();
        }

        void SelectPaint(int index)
        {
            var spec = CarDatabase.All[_carIndex];
            _paintIndex = Mathf.Clamp(index, 0, spec.paints.Length - 1);
            GameSettings.SetPaintIndex(spec.id, _paintIndex);
            CarBodyBuilder.ApplyPaint(_preview, spec.paints[_paintIndex]);
            GameSettings.Save();
        }

        // ------------------------------------------------------------------ city & driving

        IEnumerator DriveRoutine()
        {
            _state = State.Loading;
            _garageUI.Show(false);
            var spec = CarDatabase.All[_carIndex];
            string title = spec.make.ToUpperInvariant() + "  " + spec.model;
            _loading.Show(true);
            _loading.Set(title, "Preparing the city...", 0f);
            yield return null;

            if (_city == null)
            {
                _layout = new CityLayout();
                var builder = new CityBuilder();
                var routine = builder.Build(_layout);
                while (routine.MoveNext())
                {
                    _loading.Set(title, builder.Status + "...", builder.Progress * 0.9f);
                    yield return routine.Current;
                }
                _city = builder.Result;
                _signals = new GameObject("TrafficSignals").AddComponent<TrafficSignalSystem>();
                _signals.Initialize(_layout, _city.Props, _city.Intersections);
                _loading.Set(title, "Populating traffic...", 0.93f);
                yield return null;
                _traffic = new GameObject("Traffic").AddComponent<TrafficManager>();
                _traffic.Initialize(_city.Network, _signals, _city);
            }
            _city.Root.SetActive(true);
            _signals.gameObject.SetActive(true);
            _traffic.gameObject.SetActive(true);

            _loading.Set(title, "Preparing your car...", 0.97f);
            yield return null;
            if (_preview != null) { Destroy(_preview.Root); _preview = null; }
            _showroom.gameObject.SetActive(false);
            SpawnPlayer(spec);
            _env.SetupCity(_city, GameSettings.Time);
            _env.FollowWithReflections(_player.transform);
            _orbit.enabled = false;
            _carCam.enabled = true;
            _carCam.Target = _player;
            _carCam.Visual = _playerVisual;
            _carCam.SetMode(GameSettings.Camera);
            _hud.Build(_player, _city);
            _hud.Show(true);
            _traffic.Player = _player;
            ApplySettings();
            yield return new WaitForSeconds(0.2f);
            _loading.Show(false);
            _state = State.Driving;
            _hud.Toast(spec.make + " " + spec.model + "  ·  " + spec.engineDescription, 4f);
        }

        void SpawnPlayer(CarSpec spec)
        {
            var paint = spec.paints[_paintIndex];
            _playerVisual = CarBodyBuilder.Build(spec, paint, true, true);
            var go = _playerVisual.Root;
            go.name = "Player " + spec.DisplayName;
            SetLayerRecursive(go, VehicleController.PlayerLayer);
            Quaternion rot;
            Vector3 pos = _layout.SpawnPoint(out rot);
            go.transform.SetPositionAndRotation(pos, rot);
            go.AddComponent<Rigidbody>();
            _player = go.AddComponent<VehicleController>();
            _player.Initialize(spec);
            _playerInput = go.AddComponent<PlayerVehicleInput>();
            _playerVisuals = go.AddComponent<VehicleVisuals>();
            _playerVisuals.Initialize(_player, _playerVisual, true);
            var audioGo = new GameObject("Audio");
            audioGo.transform.SetParent(go.transform, false);
            audioGo.AddComponent<AudioSource>();
            _playerAudio = audioGo.AddComponent<VehicleAudio>();
            _playerAudio.Initialize(_player);
            var fx = go.AddComponent<VehicleEffects>();
            fx.Initialize(_player, _playerVisual);
            _player.OnImpact += HandleImpact;
            SkidmarkManager.Instance.Clear();
            _userLightsOverride = false;
        }

        void ApplySettings()
        {
            AudioListener.volume = GameSettings.Volume;
            if (_player != null)
            {
                _player.AutomaticTransmission = !GameSettings.ManualTransmission;
                _player.AbsEnabled = GameSettings.Abs;
                _player.TcsEnabled = GameSettings.Tcs;
                _player.EscEnabled = GameSettings.Esc;
                _player.SteeringAssist = GameSettings.SteeringAssist;
            }
            if (_traffic != null)
            {
                int count = GameSettings.TrafficCount(GameSettings.Traffic);
                _traffic.TargetCount = count;
                if (count == 0) _traffic.ClearAll();
            }
            if (_state == State.Driving || _state == State.Loading)
                if (_env.Current != GameSettings.Time) _env.ApplyTimeOfDay(GameSettings.Time);
        }

        void OnNightChanged(bool night)
        {
            bool dark = night || _env.Current == TimeOfDay.Sunset;
            if (!_userLightsOverride) SetHeadlights(dark);
            if (_traffic != null) _traffic.SetNight(dark);
        }

        void SetHeadlights(bool on)
        {
            _headlights = on;
            if (_playerVisuals != null) _playerVisuals.HeadlightsOn = on;
            if (_hud != null) _hud.HeadlightsOn = on;
        }

        void HandleImpact(Collision c, float speed)
        {
            if (_carCam != null) _carCam.AddShake(Mathf.Clamp01(speed / 18f));
            var br = c.collider != null ? c.collider.GetComponentInParent<Breakable>() : null;
            if (br != null && !br.Broken && speed > br.BreakSpeed)
            {
                Vector3 before = _player.VelocityBeforeLastStep;
                Vector3 point = c.contactCount > 0 ? c.GetContact(0).point : br.transform.position;
                br.Break(before * 0.8f, point);
                // A lamp post or bin bends away instead of stopping the car dead.
                _player.Body.linearVelocity = before * br.SpeedRetained;
            }
        }

        void Update()
        {
            if (_state != State.Driving || _player == null) return;
            var kb = Keyboard.current;
            var pad = Gamepad.current;
            bool pausePressed = (kb != null && (kb.escapeKey.wasPressedThisFrame || kb.pKey.wasPressedThisFrame)) || (pad != null && pad.startButton.wasPressedThisFrame);
            if (pausePressed) { SetPaused(!_pause.IsOpen); return; }
            if (_pause.IsOpen) return;

            if (_playerInput.CameraPressed) { _carCam.NextMode(); GameSettings.Camera = _carCam.Mode; _hud.Toast("Camera: " + _carCam.Mode, 1.2f); }
            if (_playerInput.ResetPressed) ResetToRoad();
            if (_playerInput.LightsPressed) { _userLightsOverride = true; SetHeadlights(!_headlights); }
            if (kb != null && kb.tKey.wasPressedThisFrame)
            {
                GameSettings.ManualTransmission = !GameSettings.ManualTransmission;
                ApplySettings();
                _hud.Toast(GameSettings.ManualTransmission ? "Manual gearbox  (E / Q to shift)" : "Automatic gearbox", 2f);
            }
            if (kb != null && kb.f2Key.wasPressedThisFrame) _hud.Show(!_hud.Visible);
            if (kb != null && kb.nKey.wasPressedThisFrame)
            {
                GameSettings.Time = (TimeOfDay)(((int)GameSettings.Time + 1) % 4);
                ApplySettings();
                _hud.Toast("Time of day: " + GameSettings.Time, 1.5f);
            }
            _playerAudio.SetHorn(_playerInput.HornHeld);
            _playerAudio.InteriorView = _carCam.InteriorView;
            _env.SetSpeedEffects(_player.SpeedKmh);

            // Fell off the world or flipped and stuck: offer an automatic reset.
            if (_player.transform.position.y < -10f) ResetToRoad();
        }

        void SetPaused(bool paused)
        {
            if (_state != State.Driving) paused = false;
            _pause.Show(paused);
            Time.timeScale = paused ? 0f : 1f;
            AudioListener.pause = paused;
            if (_playerInput != null)
            {
                _playerInput.InputEnabled = !paused;
                if (paused) _playerInput.ClearInputs();
            }
        }

        /// <summary>Puts the car back on the nearest lane, upright and facing the traffic direction.</summary>
        void ResetToRoad()
        {
            if (_player == null || _city == null) return;
            Vector3 p = _player.transform.position;
            float best = float.MaxValue;
            Vector3 bestPos = p, bestDir = _player.transform.forward;
            foreach (var lane in _city.Network.All)
            {
                if (lane.Kind == PathKind.Connector) continue;
                var pts = lane.Points;
                int n = pts.Length;
                int segs = lane.Closed ? n : n - 1;
                for (int i = 0; i < segs; i++)
                {
                    Vector3 a = pts[i], b = pts[(i + 1) % n];
                    Vector3 ab = b - a;
                    float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / Mathf.Max(1e-4f, ab.sqrMagnitude));
                    Vector3 q = a + ab * t;
                    float d = (q - p).sqrMagnitude;
                    if (d < best) { best = d; bestPos = q; bestDir = ab.normalized; }
                }
            }
            _player.ResetUpright(bestPos + Vector3.up * 0.4f, Quaternion.LookRotation(bestDir, Vector3.up));
            _hud.Toast("Car reset", 1f);
        }

        void ReturnToGarage()
        {
            if (_player != null)
            {
                _player.OnImpact -= HandleImpact;
                Destroy(_player.gameObject);
                _player = null;
                _playerVisual = null;
            }
            if (_traffic != null) { _traffic.ClearAll(); _traffic.Player = null; }
            _carCam.Target = null;
            EnterGarage();
        }

        void QuitGame()
        {
            GameSettings.Save();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        static void SetLayerRecursive(GameObject go, int layer)
        {
            go.layer = layer;
            foreach (Transform t in go.transform) SetLayerRecursive(t.gameObject, layer);
        }

        void OnApplicationQuit()
        {
            Time.timeScale = 1f;
            AudioListener.pause = false;
            GameSettings.Save();
        }
    }
}
