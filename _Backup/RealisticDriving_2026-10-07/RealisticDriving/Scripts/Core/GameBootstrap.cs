using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RealisticDriving
{
    /// <summary>
    /// Entry point. Builds the world (city, environment, showroom, traffic, UI) at runtime and runs the
    /// Garage -> Driving -> Pause flow. Put this on an empty GameObject in an otherwise empty scene.
    /// </summary>
    public class GameBootstrap : MonoBehaviour
    {
        enum State { Loading, Garage, Driving }

        [Tooltip("Seed for the procedural city layout.")]
        public int citySeed = 1977;
        [Tooltip("Number of AI cars in traffic.")]
        public int trafficCount = 34;

        State state = State.Loading;
        EnvironmentController env;
        CityGenerator city;
        Showroom showroom;
        CarCamera cam;
        TrafficManager traffic;
        GarageMenu garage;
        DrivingHUD hud;
        PauseMenu pause;
        CarController player;
        bool paused;
        float flippedTimer;

        void Start()
        {
            QualitySettings.vSyncCount = 1;
            Application.targetFrameRate = -1;
            Time.fixedDeltaTime = 1f / 100f;
            Time.maximumDeltaTime = 1f / 15f;
            Physics.defaultSolverIterations = 10;
            Physics.defaultSolverVelocityIterations = 4;
            Physics.IgnoreLayerCollision(Showroom.DisplayLayer, CarBuilder.PlayerLayer);
            Physics.IgnoreLayerCollision(Showroom.DisplayLayer, CarBuilder.TrafficLayer);

            DisableSceneCamerasAndLights();
            StartCoroutine(Load());
        }

        void DisableSceneCamerasAndLights()
        {
            foreach (var c in FindObjectsByType<Camera>(FindObjectsSortMode.None)) c.gameObject.SetActive(false);
            foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (l.type == LightType.Directional) l.gameObject.SetActive(false);
        }

        IEnumerator Load()
        {
            var loading = UIFactory.CreateCanvas("Loading", 100);
            var bg = UIFactory.Panel(loading.transform, "Bg", new Color(0.02f, 0.02f, 0.025f, 1f), false);
            UIFactory.Stretch(bg.rectTransform);
            var txt = UIFactory.Label(loading.transform, "BUILDING CITY…", 26, UIFactory.TextDim, TextAnchor.MiddleCenter, FontStyle.Bold);
            UIFactory.Place(txt.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(800, 60));
            cam = CarCamera.Create();
            yield return null;
            yield return null;

            env = EnvironmentController.Create();
            city = CityGenerator.Generate(citySeed);
            env.OnNightFactorChanged += city.SetNight;
            city.SetNight(WorldState.NightFactor);
            showroom = Showroom.Create(new Vector3(0f, 0f, -3000f));
            traffic = TrafficManager.Create(city.Roads, trafficCount);

            garage = GarageMenu.Create();
            garage.OnSelectionChanged += (spec, paint) => ShowInShowroom(spec, paint);
            garage.OnDrive += StartDriving;
            hud = DrivingHUD.Create();
            pause = PauseMenu.Create();
            pause.OnResume += () => SetPaused(false);
            pause.OnGarage += () => { SetPaused(false); EnterGarage(); };
            pause.AddToggle(() => "Time of day:  " + Pretty(env.Current), () => env.Cycle());
            pause.AddToggle(() => "Units:  " + (WorldState.UseMph ? "mph" : "km/h"), () => WorldState.UseMph = !WorldState.UseMph);
            pause.AddToggle(() => "Transmission:  " + (player != null && !player.Powertrain.Automatic ? "Manual" : "Automatic"), ToggleTransmission);
            pause.AddToggle(() => "Traction control:  " + OnOff(player == null || player.TcsEnabled), () => { if (player) player.TcsEnabled = !player.TcsEnabled; });
            pause.AddToggle(() => "ABS:  " + OnOff(player == null || player.AbsEnabled), () => { if (player) player.AbsEnabled = !player.AbsEnabled; });
            pause.AddToggle(() => "Stability control:  " + OnOff(player == null || player.EscEnabled), () => { if (player) player.EscEnabled = !player.EscEnabled; });
            pause.AddToggle(() => "Traffic:  " + OnOff(traffic.gameObject.activeSelf), () => traffic.gameObject.SetActive(!traffic.gameObject.activeSelf));
            pause.AddQuit();

            Destroy(loading.gameObject);
            EnterGarage();
        }

        static string OnOff(bool b) => b ? "On" : "Off";

        static string Pretty(TimeOfDay t)
        {
            switch (t)
            {
                case TimeOfDay.Morning: return "Morning";
                case TimeOfDay.Noon: return "Midday";
                case TimeOfDay.GoldenHour: return "Golden hour";
                default: return "Night";
            }
        }

        // ------------------------------------------------------------------ states

        void ShowInShowroom(CarSpec spec, PaintOption paint)
        {
            if (state != State.Garage) return;
            showroom.ShowCar(spec, paint);
        }

        void EnterGarage()
        {
            state = State.Garage;
            if (player != null) Destroy(player.gameObject);
            player = null;
            traffic.SetPlayer(null);
            hud.SetVisible(false);
            pause.Show(false);
            garage.SetVisible(true);
            showroom.ShowCar(garage.Selected, garage.SelectedPaint);
            cam.Orbit(showroom.Centre, 8.2f, 1.5f);
            env.SetGarageMode(true, 8.2f);
            env.SetProbeTarget(null);
        }

        void StartDriving(CarSpec spec, PaintOption paint)
        {
            showroom.HideCar();
            garage.SetVisible(false);
            env.SetGarageMode(false);

            player = CarBuilder.BuildDrivable(spec, paint, city.SpawnPosition, city.SpawnRotation);
            traffic.ClearArea(city.SpawnPosition, 35f);
            traffic.SetPlayer(player.transform);
            cam.Follow(player);
            env.SetProbeTarget(player.transform);
            hud.Bind(player);
            hud.SetVisible(true);
            hud.Toast(spec.make + " " + spec.model + "  —  press F1 for controls");
            flippedTimer = 0f;
            state = State.Driving;
        }

        void SetPaused(bool p)
        {
            paused = p;
            Time.timeScale = p ? 0f : 1f;
            AudioListener.pause = p;
            pause.Show(p);
        }

        void ToggleTransmission()
        {
            if (player == null) return;
            player.Powertrain.Automatic = !player.Powertrain.Automatic;
            hud.Toast(player.Powertrain.Automatic ? "Automatic transmission" : "Manual transmission  (E / Q to shift)");
        }

        void ResetCar()
        {
            if (player == null || WorldState.Roads == null) return;
            WorldState.Roads.NearestLanePose(player.transform.position, player.transform.forward, out Vector3 pos, out Quaternion rot);
            player.Teleport(pos + Vector3.up * 0.35f, rot);
            hud.Toast("Car reset");
        }

        // ------------------------------------------------------------------ input

        static bool Key(Key k) => Keyboard.current != null && Keyboard.current[k].wasPressedThisFrame;

        static bool Pad(System.Func<Gamepad, UnityEngine.InputSystem.Controls.ButtonControl> sel) => Gamepad.current != null && sel(Gamepad.current).wasPressedThisFrame;

        void Update()
        {
            if (state == State.Garage)
            {
                env.SetFocusDistance(Vector3.Distance(cam.transform.position, showroom.Centre + Vector3.up * 0.6f));
                return;
            }
            if (state != State.Driving) return;

            if (Key(UnityEngine.InputSystem.Key.Escape) || Key(UnityEngine.InputSystem.Key.P) || Pad(g => g.startButton))
            {
                SetPaused(!paused);
                return;
            }
            if (paused) return;

            if (Key(UnityEngine.InputSystem.Key.C) || Pad(g => g.buttonNorth))
            {
                cam.CycleMode();
                hud.Toast("Camera: " + cam.Mode);
            }
            if (Key(UnityEngine.InputSystem.Key.M)) ToggleTransmission();
            if (Key(UnityEngine.InputSystem.Key.L) || Pad(g => g.dpad.up))
            {
                var l = player.GetComponent<CarLights>();
                l.Toggle();
                hud.Toast(l.HeadlightsOn ? "Headlights off" : "Headlights on");
            }
            if (Key(UnityEngine.InputSystem.Key.T))
            {
                player.TcsEnabled = !player.TcsEnabled;
                hud.Toast("Traction control " + (player.TcsEnabled ? "ON" : "OFF"));
            }
            if (Key(UnityEngine.InputSystem.Key.Y))
            {
                player.AbsEnabled = !player.AbsEnabled;
                hud.Toast("ABS " + (player.AbsEnabled ? "ON" : "OFF"));
            }
            if (Key(UnityEngine.InputSystem.Key.K))
            {
                player.EscEnabled = !player.EscEnabled;
                hud.Toast("Stability control " + (player.EscEnabled ? "ON" : "OFF"));
            }
            if (Key(UnityEngine.InputSystem.Key.R) || Pad(g => g.buttonWest)) ResetCar();
            if (Key(UnityEngine.InputSystem.Key.N))
            {
                env.Cycle();
                hud.Toast(Pretty(env.Current));
            }
            if (Key(UnityEngine.InputSystem.Key.U))
            {
                WorldState.UseMph = !WorldState.UseMph;
                hud.Toast(WorldState.UseMph ? "Units: mph" : "Units: km/h");
            }
            if (Key(UnityEngine.InputSystem.Key.F1)) hud.ToggleHelp();

            // automatic recovery when the car ends up on its roof or side
            if (player != null)
            {
                bool flipped = player.transform.up.y < 0.3f && player.SpeedKmh < 5f;
                flippedTimer = flipped ? flippedTimer + Time.deltaTime : 0f;
                if (flippedTimer > 3f)
                {
                    flippedTimer = 0f;
                    ResetCar();
                }
                if (player.transform.position.y < -20f) ResetCar();
            }
        }
    }
}
