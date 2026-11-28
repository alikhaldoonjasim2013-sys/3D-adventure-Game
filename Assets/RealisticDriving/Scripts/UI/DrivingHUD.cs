using UnityEngine;
using UnityEngine.UI;

namespace RealisticDriving
{
    /// <summary>Measures acceleration, quarter-mile and braking runs like a road-test data logger.</summary>
    public sealed class PerformanceTimer
    {
        public float? ZeroToTarget, QuarterTime, QuarterSpeed, BrakingDistance;
        public float TopSpeed;
        bool _armed = true, _running, _braking, _gotTarget;
        float _t, _dist, _brakeDist;

        public void Reset()
        {
            ZeroToTarget = QuarterTime = QuarterSpeed = BrakingDistance = null;
            TopSpeed = 0f;
            _armed = true; _running = false; _braking = false;
        }

        /// <param name="targetMs">100 km/h or 60 mph in m/s.</param>
        public void Update(VehicleController car, float dt, float targetMs)
        {
            float v = Mathf.Abs(car.ForwardSpeed);
            TopSpeed = Mathf.Max(TopSpeed, v);
            if (v < 0.3f)
            {
                _armed = true;
                _running = false;
                if (_braking) { BrakingDistance = _brakeDist; _braking = false; }
                return;
            }
            if (_armed && car.ForwardSpeed > 0.3f && car.Throttle > 0.2f)
            {
                _armed = false; _running = true; _t = 0f; _dist = 0f; _gotTarget = false;
            }
            if (_running)
            {
                _t += dt;
                _dist += v * dt;
                if (!_gotTarget && v >= targetMs)
                {
                    ZeroToTarget = _t;
                    _gotTarget = true;
                }
                if (_dist >= 402.34f)
                {
                    QuarterTime = _t;
                    QuarterSpeed = v;
                    _running = false;
                }
                if (car.Brake > 0.5f) _running = false;
            }
            // 100-0 braking distance.
            if (!_braking && car.Brake > 0.6f && car.Throttle < 0.05f && v > targetMs * 0.98f && v < targetMs * 1.08f)
            {
                _braking = true;
                _brakeDist = 0f;
            }
            if (_braking)
            {
                _brakeDist += v * dt;
                if (car.Brake < 0.3f || car.Throttle > 0.1f) _braking = false;
            }
        }
    }

    /// <summary>Driving HUD: tachometer, speed, gear, aids, minimap, g-meter and test-data panel.</summary>
    public sealed class DrivingHUD : MonoBehaviour
    {
        Canvas _canvas;
        VehicleController _car;
        CityWorld _world;
        RectTransform _needle, _mapImage, _gDot;
        RawImage _map;
        Text _speed, _unit, _gear, _rpmLabel, _abs, _tcs, _esc, _handbrake, _lights, _carName, _perf, _toast, _hint, _mode;
        Image _shiftLight;
        float _maxRpm;
        float _needleRpm;
        float _toastTimer, _hintTimer = 12f;
        readonly PerformanceTimer _timer = new PerformanceTimer();
        public bool Visible = true;
        public bool HeadlightsOn;

        public PerformanceTimer Timer { get { return _timer; } }

        public void Build(VehicleController car, CityWorld world)
        {
            _car = car;
            _world = world;
            if (_canvas != null) Destroy(_canvas.gameObject);
            _canvas = UIFactory.CreateCanvas("HUD", 10);
            var root = _canvas.transform;
            var spec = car.Spec;
            _maxRpm = Mathf.Ceil((spec.limiterRpm + 400f) / 1000f) * 1000f;

            // ---------------- Tachometer
            var tach = UIFactory.Box(root, "Tach", new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-40f, 36f), new Vector2(360f, 360f));
            var back = tach.gameObject.AddComponent<Image>();
            back.sprite = UIFactory.CircleSprite;
            back.color = new Color(0.02f, 0.025f, 0.03f, 0.72f);
            var dial = new GameObject("Dial", typeof(RectTransform)).GetComponent<RectTransform>();
            dial.SetParent(tach, false);
            dial.anchorMin = Vector2.zero; dial.anchorMax = Vector2.one; dial.offsetMin = dial.offsetMax = Vector2.zero;
            var dialImg = dial.gameObject.AddComponent<RawImage>();
            dialImg.texture = BuildDialTexture(spec);
            dialImg.raycastTarget = false;
            int labels = Mathf.RoundToInt(_maxRpm / 1000f);
            for (int i = 0; i <= labels; i++)
            {
                float a = RpmAngle(i * 1000f) * Mathf.Deg2Rad;
                Vector2 p = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 128f;
                bool red = i * 1000f >= spec.redlineRpm;
                UIFactory.LabelAt(tach, "N" + i, i.ToString(), 26, TextAnchor.MiddleCenter, red ? new Color(1f, 0.3f, 0.25f) : UIFactory.TextColor,
                    new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), p, new Vector2(40f, 30f), true);
            }
            _needle = UIFactory.Box(tach, "Needle", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.06f), Vector2.zero, new Vector2(7f, 160f));
            var nImg = _needle.gameObject.AddComponent<Image>();
            nImg.sprite = UIFactory.WhiteSprite;
            nImg.color = new Color(1f, 0.25f, 0.12f);
            nImg.raycastTarget = false;
            UIFactory.Image(tach, "Hub", UIFactory.CircleSprite, new Color(0.08f, 0.08f, 0.09f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(150f, 150f));
            _speed = UIFactory.LabelAt(tach, "Speed", "0", 64, TextAnchor.MiddleCenter, Color.white, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 14f), new Vector2(200f, 70f), true);
            _unit = UIFactory.LabelAt(tach, "Unit", GameSettings.SpeedUnit, 18, TextAnchor.MiddleCenter, UIFactory.DimText, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -26f), new Vector2(120f, 24f));
            _gear = UIFactory.LabelAt(tach, "Gear", "N", 46, TextAnchor.MiddleCenter, UIFactory.Accent, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -100f), new Vector2(90f, 56f), true);
            _rpmLabel = UIFactory.LabelAt(tach, "RpmLabel", "RPM x1000", 14, TextAnchor.MiddleCenter, UIFactory.DimText, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 62f), new Vector2(140f, 20f));
            _mode = UIFactory.LabelAt(tach, "TransMode", car.AutomaticTransmission ? "AUTO" : "MANUAL", 14, TextAnchor.MiddleCenter, UIFactory.DimText, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -140f), new Vector2(120f, 20f));
            _shiftLight = UIFactory.Image(tach, "ShiftLight", UIFactory.CircleSprite, new Color(0.2f, 0.05f, 0.03f), new Vector2(0.5f, 0.5f), new Vector2(0f, 100f), new Vector2(18f, 18f));

            // Aids row above the tach.
            var aids = UIFactory.Box(root, "Aids", new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-40f, 404f), new Vector2(360f, 34f));
            UIFactory.Panel(aids, UIFactory.PanelColor);
            _abs = UIFactory.LabelAt(aids, "ABS", "ABS", 18, TextAnchor.MiddleCenter, UIFactory.DimText, new Vector2(0f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(40f, 0f), new Vector2(70f, 30f), true);
            _tcs = UIFactory.LabelAt(aids, "TCS", "TCS", 18, TextAnchor.MiddleCenter, UIFactory.DimText, new Vector2(0f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(110f, 0f), new Vector2(70f, 30f), true);
            _esc = UIFactory.LabelAt(aids, "ESC", "ESC", 18, TextAnchor.MiddleCenter, UIFactory.DimText, new Vector2(0f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(180f, 0f), new Vector2(70f, 30f), true);
            _handbrake = UIFactory.LabelAt(aids, "HB", "(P)", 18, TextAnchor.MiddleCenter, UIFactory.DimText, new Vector2(0f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(250f, 0f), new Vector2(60f, 30f), true);
            _lights = UIFactory.LabelAt(aids, "Lights", "LIGHTS", 16, TextAnchor.MiddleCenter, UIFactory.DimText, new Vector2(0f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(318f, 0f), new Vector2(70f, 30f), true);

            // ---------------- G-meter
            var g = UIFactory.Box(root, "GMeter", new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-414f, 40f), new Vector2(120f, 120f));
            var gImg = g.gameObject.AddComponent<Image>();
            gImg.sprite = UIFactory.CircleSprite;
            gImg.color = new Color(0.02f, 0.025f, 0.03f, 0.65f);
            UIFactory.Image(g, "Ring", UIFactory.RingSprite, new Color(1f, 1f, 1f, 0.15f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(80f, 80f));
            UIFactory.Image(g, "H", UIFactory.WhiteSprite, new Color(1f, 1f, 1f, 0.12f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(110f, 1f));
            UIFactory.Image(g, "V", UIFactory.WhiteSprite, new Color(1f, 1f, 1f, 0.12f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1f, 110f));
            _gDot = UIFactory.Image(g, "Dot", UIFactory.CircleSprite, UIFactory.Accent, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(12f, 12f)).rectTransform;
            UIFactory.LabelAt(g, "GLabel", "G", 14, TextAnchor.UpperLeft, UIFactory.DimText, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(8f, -4f), new Vector2(30f, 20f));

            // ---------------- Minimap
            var mapFrame = UIFactory.Box(root, "Minimap", new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(40f, 40f), new Vector2(290f, 290f));
            var frameImg = mapFrame.gameObject.AddComponent<Image>();
            frameImg.sprite = UIFactory.CircleSprite;
            frameImg.color = new Color(0f, 0f, 0f, 0.6f);
            var mask = UIFactory.Box(mapFrame, "Mask", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(276f, 276f));
            var maskImg = mask.gameObject.AddComponent<Image>();
            maskImg.sprite = UIFactory.CircleSprite;
            mask.gameObject.AddComponent<Mask>().showMaskGraphic = false;
            _mapImage = UIFactory.Box(mask, "Map", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(276f, 276f));
            _map = _mapImage.gameObject.AddComponent<RawImage>();
            _map.texture = world != null ? world.Minimap : null;
            _map.raycastTarget = false;
            var arrow = UIFactory.Image(mapFrame, "Player", ArrowSprite(), UIFactory.Accent, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(22f, 26f));
            arrow.raycastTarget = false;
            UIFactory.Image(mapFrame, "Ring", UIFactory.RingSprite, new Color(1f, 1f, 1f, 0.25f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(290f, 290f));

            // ---------------- Top-left info & data logger
            var info = UIFactory.Box(root, "Info", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(36f, -30f), new Vector2(470f, 210f));
            UIFactory.Panel(info, UIFactory.PanelColor);
            _carName = UIFactory.LabelAt(info, "Car", spec.make.ToUpperInvariant() + "  " + spec.model, 26, TextAnchor.UpperLeft, Color.white, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(20f, -14f), new Vector2(430f, 34f), true);
            UIFactory.Line(info, new Vector2(0f, 1f), new Vector2(20f, -54f), new Vector2(60f, 3f), UIFactory.Accent);
            _perf = UIFactory.LabelAt(info, "Perf", "", 19, TextAnchor.UpperLeft, UIFactory.TextColor, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(20f, -66f), new Vector2(430f, 140f));
            _perf.lineSpacing = 1.15f;

            _toast = UIFactory.LabelAt(root, "Toast", "", 30, TextAnchor.MiddleCenter, Color.white, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -60f), new Vector2(900f, 50f), true);
            _hint = UIFactory.LabelAt(root, "Hint", "W/S throttle & brake · A/D steer · Space handbrake · E/Q shift · C camera · L lights · R reset · H horn · Esc menu",
                18, TextAnchor.MiddleCenter, new Color(1f, 1f, 1f, 0.75f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 18f), new Vector2(1300f, 30f));
            _timer.Reset();
        }

        public void Show(bool show)
        {
            Visible = show;
            if (_canvas != null) _canvas.enabled = show;
        }

        public void Toast(string message, float seconds = 2.5f)
        {
            if (_toast == null) return;
            _toast.text = message;
            _toastTimer = seconds;
        }

        float RpmAngle(float rpm) { return 225f - 270f * Mathf.Clamp01(rpm / _maxRpm); }

        Texture2D BuildDialTexture(CarSpec spec)
        {
            const int R = 512;
            var px = new Color32[R * R];
            float c = R * 0.5f;
            for (int y = 0; y < R; y++)
                for (int x = 0; x < R; x++)
                {
                    float dx = x + 0.5f - c, dy = y + 0.5f - c;
                    float r = Mathf.Sqrt(dx * dx + dy * dy) / c;
                    float ang = Mathf.Atan2(dy, dx) * Mathf.Rad2Deg;
                    // Map angle to rpm along the 270 degree sweep.
                    float sweep = 225f - ang;
                    if (sweep < 0f) sweep += 360f;
                    Color col = new Color(0, 0, 0, 0);
                    if (sweep <= 270.5f)
                    {
                        float rpm = sweep / 270f * _maxRpm;
                        float pxPerDeg = r * c * Mathf.Deg2Rad;
                        // Outer arc.
                        if (r > 0.93f && r < 0.95f) col = new Color(1f, 1f, 1f, 0.55f);
                        // Red zone band.
                        if (rpm >= spec.redlineRpm && r > 0.86f && r < 0.93f) col = new Color(0.95f, 0.12f, 0.08f, 0.95f);
                        // Ticks.
                        float major = Mathf.Abs(Mathf.Repeat(rpm + 500f, 1000f) - 500f) / _maxRpm * 270f * pxPerDeg;
                        float minor = Mathf.Abs(Mathf.Repeat(rpm + 250f, 500f) - 250f) / _maxRpm * 270f * pxPerDeg;
                        if (major < 2.2f && r > 0.78f && r < 0.93f) col = rpm >= spec.redlineRpm ? new Color(1f, 0.35f, 0.3f, 1f) : Color.white;
                        else if (minor < 1.4f && r > 0.85f && r < 0.93f) col = new Color(1f, 1f, 1f, 0.7f);
                    }
                    float edgeFade = Mathf.Clamp01((0.955f - r) * 60f);
                    col.a *= edgeFade;
                    px[y * R + x] = col;
                }
            return ProceduralTextures.Create(R, R, px, false, false, TextureWrapMode.Clamp, 1, "Dial");
        }

        static Sprite _arrow;
        static Sprite ArrowSprite()
        {
            if (_arrow != null) return _arrow;
            const int W = 64, H = 64;
            var t = new Texture2D(W, H, TextureFormat.RGBA32, false);
            var px = new Color32[W * H];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float u = (x + 0.5f) / W - 0.5f, v = (y + 0.5f) / H;
                    float halfW = (1f - v) * 0.5f;
                    bool inside = Mathf.Abs(u) < halfW && v > 0.05f && !(v < 0.3f && Mathf.Abs(u) < (0.3f - v) * 1.2f);
                    px[y * W + x] = inside ? new Color32(255, 255, 255, 255) : new Color32(255, 255, 255, 0);
                }
            t.SetPixels32(px);
            t.Apply();
            _arrow = Sprite.Create(t, new Rect(0, 0, W, H), new Vector2(0.5f, 0.5f));
            return _arrow;
        }

        static string Fmt(float? v, string unit, string format = "0.00")
        {
            return v.HasValue ? v.Value.ToString(format) + unit : "--";
        }

        void Update()
        {
            if (_car == null || _car.Powertrain == null || _canvas == null) return;
            float dt = Time.deltaTime;
            var pt = _car.Powertrain;
            var spec = _car.Spec;

            _needleRpm = Mathf.Lerp(_needleRpm, pt.Rpm, 1f - Mathf.Exp(-18f * dt));
            _needle.localRotation = Quaternion.Euler(0f, 0f, RpmAngle(_needleRpm) - 90f);
            _speed.text = Mathf.RoundToInt(GameSettings.SpeedFromMs(_car.ForwardSpeed)).ToString();
            _unit.text = GameSettings.SpeedUnit;
            _gear.text = pt.Gear < 0 ? "R" : pt.Gear == 0 ? "N" : pt.Gear.ToString();
            _mode.text = _car.AutomaticTransmission ? "AUTO" : "MANUAL";
            bool shift = !_car.AutomaticTransmission && pt.Rpm > spec.redlineRpm - 350f;
            _shiftLight.color = shift ? (Time.time % 0.2f < 0.1f ? new Color(1f, 0.2f, 0.1f) : new Color(0.4f, 0.05f, 0.03f)) : new Color(0.2f, 0.05f, 0.03f);

            bool blink = Time.time % 0.25f < 0.14f;
            SetAid(_abs, _car.AbsEnabled, _car.AbsActive && blink);
            SetAid(_tcs, _car.TcsEnabled, _car.TcsActive && blink);
            SetAid(_esc, _car.EscEnabled, _car.EscActive && blink);
            _handbrake.color = _car.HandbrakeInput ? new Color(1f, 0.3f, 0.2f) : new Color(1f, 1f, 1f, 0.25f);
            _lights.color = HeadlightsOn ? new Color(0.4f, 0.85f, 1f) : new Color(1f, 1f, 1f, 0.25f);

            Vector3 gf = _car.GForce;
            _gDot.anchoredPosition = Vector2.Lerp(_gDot.anchoredPosition, new Vector2(Mathf.Clamp(gf.x, -1.5f, 1.5f), Mathf.Clamp(gf.z, -1.5f, 1.5f)) * 36f, 1f - Mathf.Exp(-10f * dt));

            if (_world != null && _world.Minimap != null)
            {
                float half = _world.MinimapHalfSize;
                Vector3 p = _car.transform.position;
                float w = 380f / (2f * half);
                float u = (p.x + half) / (2f * half), v = (p.z + half) / (2f * half);
                _map.uvRect = new Rect(u - w * 0.5f, v - w * 0.5f, w, w);
                _mapImage.localRotation = Quaternion.Euler(0f, 0f, _car.transform.eulerAngles.y);
            }

            float target = GameSettings.Imperial ? 60f / MathUtil.MsToMph : 100f / MathUtil.MsToKmh;
            _timer.Update(_car, dt, target);
            string tgt = GameSettings.Imperial ? "0-60 mph" : "0-100 km/h";
            string unit = GameSettings.SpeedUnit.ToLowerInvariant();
            string official = spec.zeroTo100s > 0f ? "   (official 0-100: " + spec.zeroTo100s.ToString("0.0") + " s)" : "";
            float top = GameSettings.SpeedFromMs(_timer.TopSpeed);
            float officialTop = GameSettings.Imperial ? spec.topSpeedKmh / 1.609344f : spec.topSpeedKmh;
            _perf.text =
                tgt + ":  " + Fmt(_timer.ZeroToTarget, " s") + official + "\n" +
                "1/4 mile:  " + Fmt(_timer.QuarterTime, " s") + (_timer.QuarterSpeed.HasValue ? " @ " + GameSettings.SpeedFromMs(_timer.QuarterSpeed.Value).ToString("0") + " " + unit : "") + "\n" +
                (GameSettings.Imperial ? "60-0 mph" : "100-0 km/h") + ":  " + Fmt(_timer.BrakingDistance, " m", "0.0") + "\n" +
                "Top speed:  " + top.ToString("0") + " " + unit + "   (official " + officialTop.ToString("0") + (spec.topSpeedLimited ? ", limited)" : ")");

            if (_toastTimer > 0f)
            {
                _toastTimer -= dt;
                _toast.color = new Color(1f, 1f, 1f, Mathf.Clamp01(_toastTimer * 2f));
            }
            else _toast.text = "";
            if (_hintTimer > 0f)
            {
                _hintTimer -= dt;
                _hint.color = new Color(1f, 1f, 1f, 0.75f * Mathf.Clamp01(_hintTimer));
            }
        }

        static void SetAid(Text t, bool enabled, bool active)
        {
            if (!enabled) { t.color = new Color(0.9f, 0.35f, 0.2f, 0.55f); return; }
            t.color = active ? UIFactory.Accent : new Color(1f, 1f, 1f, 0.3f);
        }

        void OnDestroy()
        {
            if (_canvas != null) Destroy(_canvas.gameObject);
        }
    }
}
