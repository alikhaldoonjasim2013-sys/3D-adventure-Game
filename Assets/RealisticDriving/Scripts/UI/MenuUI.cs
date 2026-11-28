using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace RealisticDriving
{
    /// <summary>Showroom overlay: car info, technical data, paint selection and drive options.</summary>
    public sealed class GarageUI : MonoBehaviour
    {
        public event Action<int> CarChanged;
        public event Action<int> PaintChanged;
        public event Action Drive;

        Canvas _canvas;
        Text _make, _model, _sub, _summary, _specs, _counter, _paintName, _note;
        RectTransform _swatchRow;
        readonly List<Image> _swatches = new List<Image>();
        readonly List<Button> _options = new List<Button>();
        int _carIndex, _paintIndex;

        public void Build()
        {
            _canvas = UIFactory.CreateCanvas("Garage", 20);
            var root = _canvas.transform;

            // Gradient vignette at the bottom for legibility.
            var shade = UIFactory.Rect(root, "Shade", new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 0f), new Vector2(0f, 310f));
            UIFactory.Panel(shade, new Color(0f, 0f, 0f, 0.45f), false);

            UIFactory.LabelAt(root, "Kicker", "S E L E C T   Y O U R   C A R", 18, TextAnchor.UpperLeft, UIFactory.Accent, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(60f, -50f), new Vector2(700f, 30f), true);
            _make = UIFactory.LabelAt(root, "Make", "", 70, TextAnchor.UpperLeft, Color.white, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(56f, -80f), new Vector2(900f, 80f), true);
            _model = UIFactory.LabelAt(root, "Model", "", 44, TextAnchor.UpperLeft, UIFactory.TextColor, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(60f, -160f), new Vector2(900f, 50f));
            _sub = UIFactory.LabelAt(root, "Sub", "", 22, TextAnchor.UpperLeft, UIFactory.DimText, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(62f, -218f), new Vector2(900f, 30f));
            _summary = UIFactory.LabelAt(root, "Summary", "", 21, TextAnchor.UpperLeft, UIFactory.TextColor, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(62f, -258f), new Vector2(620f, 90f));
            _summary.horizontalOverflow = HorizontalWrapMode.Wrap;

            // Technical data panel.
            var panel = UIFactory.Box(root, "Specs", new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-50f, -50f), new Vector2(560f, 720f));
            UIFactory.Panel(panel, UIFactory.PanelColor);
            UIFactory.LabelAt(panel, "Title", "TECHNICAL DATA", 20, TextAnchor.UpperLeft, UIFactory.Accent, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(26f, -22f), new Vector2(400f, 28f), true);
            UIFactory.Line(panel, new Vector2(0f, 1f), new Vector2(26f, -56f), new Vector2(508f, 1f), new Color(1f, 1f, 1f, 0.15f));
            _specs = UIFactory.LabelAt(panel, "Rows", "", 19, TextAnchor.UpperLeft, UIFactory.TextColor, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(26f, -70f), new Vector2(508f, 640f));
            _specs.supportRichText = true;
            _specs.lineSpacing = 1.22f;

            // Car selector.
            UIFactory.Button(root, "Prev", "<", 40, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(60f, 60f), new Vector2(80f, 80f), () => Step(-1));
            _counter = UIFactory.LabelAt(root, "Counter", "", 30, TextAnchor.MiddleCenter, Color.white, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(150f, 60f), new Vector2(130f, 80f), true);
            UIFactory.Button(root, "Next", ">", 40, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(290f, 60f), new Vector2(80f, 80f), () => Step(1));

            // Paint swatches.
            UIFactory.LabelAt(root, "PaintTitle", "FACTORY PAINT", 16, TextAnchor.LowerLeft, UIFactory.DimText, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(62f, 262f), new Vector2(400f, 24f), true);
            _paintName = UIFactory.LabelAt(root, "PaintName", "", 24, TextAnchor.LowerLeft, Color.white, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(62f, 230f), new Vector2(600f, 30f), true);
            _swatchRow = UIFactory.Box(root, "Swatches", new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(62f, 164f), new Vector2(600f, 60f));

            // Options.
            float x = -50f;
            var drive = UIFactory.Button(root, "Drive", "DRIVE  >", 34, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(x, 56f), new Vector2(300f, 84f), () => { if (Drive != null) Drive(); }, true);
            _ = drive;
            string[] keys = { "Gearbox", "Assists", "Time", "Traffic", "Units" };
            for (int i = 0; i < keys.Length; i++)
            {
                int k = i;
                var b = UIFactory.Button(root, keys[i], "", 18, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-380f - (keys.Length - 1 - i) * 196f, 56f), new Vector2(186f, 84f), () => CycleOption(k));
                _options.Add(b);
            }
            _note = UIFactory.LabelAt(root, "Note", "Power, torque, gear ratios, mass and dimensions are the manufacturers' published figures. Drag the view to rotate, scroll to zoom. Arrows/D-pad change car and paint, Enter/A drives.",
                15, TextAnchor.LowerRight, new Color(1f, 1f, 1f, 0.5f), new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-50f, 12f), new Vector2(1400f, 22f));
            RefreshOptions();
        }

        public void Show(bool show) { if (_canvas != null) _canvas.gameObject.SetActive(show); }

        public void SetCar(int index, int paint)
        {
            _carIndex = index;
            _paintIndex = paint;
            var c = CarDatabase.All[index];
            _make.text = c.make.ToUpperInvariant();
            _model.text = c.model;
            _sub.text = c.generation + "   ·   " + c.year + "   ·   " + c.bodyType;
            _summary.text = c.summary;
            _counter.text = (index + 1) + " / " + CarDatabase.All.Count;
            _specs.text = SpecSheet(c);
            BuildSwatches(c);
            SetPaint(paint);
        }

        void BuildSwatches(CarSpec c)
        {
            foreach (Transform t in _swatchRow) Destroy(t.gameObject);
            _swatches.Clear();
            for (int i = 0; i < c.paints.Length; i++)
            {
                int k = i;
                var rt = UIFactory.Box(_swatchRow, "Swatch" + i, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(i * 64f, 0f), new Vector2(52f, 52f));
                var ring = rt.gameObject.AddComponent<Image>();
                ring.sprite = UIFactory.RingSprite;
                ring.color = new Color(1f, 1f, 1f, 0.2f);
                var btn = rt.gameObject.AddComponent<Button>();
                btn.targetGraphic = ring;
                btn.onClick.AddListener(() => { SetPaint(k); if (PaintChanged != null) PaintChanged(k); });
                var dot = UIFactory.Image(rt, "Color", UIFactory.CircleSprite, c.paints[i].color, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(40f, 40f));
                _ = dot;
                _swatches.Add(ring);
            }
        }

        void SetPaint(int index)
        {
            var c = CarDatabase.All[_carIndex];
            _paintIndex = Mathf.Clamp(index, 0, c.paints.Length - 1);
            _paintName.text = c.paints[_paintIndex].name + (c.paints[_paintIndex].matte ? "  (matte)" : c.paints[_paintIndex].metallic > 0.35f ? "  (metallic)" : "");
            for (int i = 0; i < _swatches.Count; i++)
                _swatches[i].color = i == _paintIndex ? UIFactory.Accent : new Color(1f, 1f, 1f, 0.2f);
        }

        void Step(int d)
        {
            int n = CarDatabase.All.Count;
            int idx = (_carIndex + d + n) % n;
            if (CarChanged != null) CarChanged(idx);
        }

        void CycleOption(int k)
        {
            switch (k)
            {
                case 0: GameSettings.ManualTransmission = !GameSettings.ManualTransmission; break;
                case 1:
                    bool all = GameSettings.Abs && GameSettings.Tcs && GameSettings.Esc;
                    bool none = !GameSettings.Abs && !GameSettings.Tcs && !GameSettings.Esc;
                    // All on -> ABS only -> all off -> all on
                    if (all) { GameSettings.Abs = true; GameSettings.Tcs = false; GameSettings.Esc = false; }
                    else if (!none) { GameSettings.Abs = false; GameSettings.Tcs = false; GameSettings.Esc = false; }
                    else { GameSettings.Abs = true; GameSettings.Tcs = true; GameSettings.Esc = true; }
                    break;
                case 2: GameSettings.Time = (TimeOfDay)(((int)GameSettings.Time + 1) % 4); break;
                case 3: GameSettings.Traffic = (TrafficDensity)(((int)GameSettings.Traffic + 1) % 4); break;
                case 4: GameSettings.Imperial = !GameSettings.Imperial; break;
            }
            GameSettings.Save();
            RefreshOptions();
            _specs.text = SpecSheet(CarDatabase.All[_carIndex]);
        }

        void RefreshOptions()
        {
            if (_options.Count < 5) return;
            UIFactory.ButtonLabel(_options[0]).text = "GEARBOX\n" + (GameSettings.ManualTransmission ? "Manual" : "Automatic");
            string aids = GameSettings.Abs && GameSettings.Tcs && GameSettings.Esc ? "All on" : GameSettings.Abs && !GameSettings.Tcs ? "ABS only" : !GameSettings.Abs && !GameSettings.Tcs && !GameSettings.Esc ? "All off" : "Custom";
            UIFactory.ButtonLabel(_options[1]).text = "DRIVER AIDS\n" + aids;
            UIFactory.ButtonLabel(_options[2]).text = "TIME OF DAY\n" + GameSettings.Time;
            UIFactory.ButtonLabel(_options[3]).text = "TRAFFIC\n" + GameSettings.Traffic;
            UIFactory.ButtonLabel(_options[4]).text = "UNITS\n" + (GameSettings.Imperial ? "Imperial" : "Metric");
        }

        static string Row(string label, string value)
        {
            return "<color=#9BA3AE>" + label + "</color>\n" + value + "\n";
        }

        public static string SpecSheet(CarSpec c)
        {
            bool imp = GameSettings.Imperial;
            var sb = new StringBuilder();
            sb.Append(Row("Engine", c.engineDescription + (c.engineLayout == EngineLayout.Front ? ", front" : c.engineLayout == EngineLayout.Mid ? ", mid-mounted" : ", rear-mounted")));
            string power = imp ? c.MaxPowerHP.ToString("0") + " hp" : c.maxPowerKW.ToString("0") + " kW (" + c.MaxPowerPS.ToString("0") + " PS)";
            string torque = imp ? (c.maxTorqueNm * 0.737562f).ToString("0") + " lb-ft" : c.maxTorqueNm.ToString("0") + " Nm";
            sb.Append(Row("Power  ·  Torque", power + " @ " + c.PowerRpmLabel + "   ·   " + torque + " @ " + c.TorqueRpmLabel));
            sb.Append(Row("Transmission  ·  Drive", c.transmissionDescription + "   ·   " + c.DriveLabel));
            var ratios = new StringBuilder();
            for (int i = 0; i < c.gearRatios.Length; i++) { if (i > 0) ratios.Append(" / "); ratios.Append(c.gearRatios[i].ToString("0.00")); }
            if (!Mathf.Approximately(c.finalDrive, 1f)) ratios.Append("   final " + c.finalDrive.ToString("0.00"));
            else ratios.Append("   (overall)");
            sb.Append(Row("Gear ratios", ratios.ToString()));
            float mass = c.curbWeightKg;
            string weight = imp ? (mass * 2.20462f).ToString("#,0") + " lb" : mass.ToString("#,0") + " kg";
            sb.Append(Row("Kerb weight  ·  Distribution", weight + "   ·   " + (c.frontWeightFraction * 100f).ToString("0") + " / " + ((1f - c.frontWeightFraction) * 100f).ToString("0") + " F/R   ·   " + (c.MaxPowerPS / (mass / 1000f)).ToString("0") + " PS/t"));
            string acc = c.zeroTo100s.ToString("0.0") + " s 0-100 km/h";
            string top = imp ? (c.topSpeedKmh / 1.609344f).ToString("0") + " mph" : c.topSpeedKmh.ToString("0") + " km/h";
            sb.Append(Row("Performance (official)", acc + "   ·   " + top + (c.topSpeedLimited ? " (limited)" : "")));
            string dims = imp
                ? (c.lengthM * 39.37f).ToString("0.0") + " x " + (c.widthM * 39.37f).ToString("0.0") + " x " + (c.heightM * 39.37f).ToString("0.0") + " in"
                : (c.lengthM * 1000f).ToString("#,0") + " x " + (c.widthM * 1000f).ToString("#,0") + " x " + (c.heightM * 1000f).ToString("#,0") + " mm";
            sb.Append(Row("Length x Width x Height", dims + "   ·   wheelbase " + (imp ? (c.wheelbaseM * 39.37f).ToString("0.0") + " in" : (c.wheelbaseM * 1000f).ToString("#,0") + " mm")));
            sb.Append(Row("Tyres  ·  Aerodynamics", c.tireFront + (c.tireFront.ToString() != c.tireRear.ToString() ? "  /  " + c.tireRear : "") + "   ·   Cd " + c.dragCoefficient.ToString("0.00")));
            if (!string.IsNullOrEmpty(c.zeroTo100Note)) sb.Append("<color=#9BA3AE><i>" + c.zeroTo100Note + "</i></color>");
            return sb.ToString();
        }

        void Update()
        {
            if (_canvas == null || !_canvas.gameObject.activeSelf) return;
            var kb = Keyboard.current;
            var pad = Gamepad.current;
            if ((kb != null && (kb.rightArrowKey.wasPressedThisFrame || kb.dKey.wasPressedThisFrame)) || (pad != null && (pad.dpad.right.wasPressedThisFrame || pad.rightShoulder.wasPressedThisFrame))) Step(1);
            if ((kb != null && (kb.leftArrowKey.wasPressedThisFrame || kb.aKey.wasPressedThisFrame)) || (pad != null && (pad.dpad.left.wasPressedThisFrame || pad.leftShoulder.wasPressedThisFrame))) Step(-1);
            int paints = CarDatabase.All[_carIndex].paints.Length;
            if ((kb != null && (kb.upArrowKey.wasPressedThisFrame || kb.wKey.wasPressedThisFrame)) || (pad != null && pad.dpad.up.wasPressedThisFrame))
            { SetPaint((_paintIndex + 1) % paints); if (PaintChanged != null) PaintChanged(_paintIndex); }
            if ((kb != null && (kb.downArrowKey.wasPressedThisFrame || kb.sKey.wasPressedThisFrame)) || (pad != null && pad.dpad.down.wasPressedThisFrame))
            { SetPaint((_paintIndex - 1 + paints) % paints); if (PaintChanged != null) PaintChanged(_paintIndex); }
            if ((kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame)) || (pad != null && (pad.buttonSouth.wasPressedThisFrame || pad.startButton.wasPressedThisFrame)))
                if (Drive != null) Drive();
        }
    }

    /// <summary>In-game pause menu with live settings.</summary>
    public sealed class PauseMenu : MonoBehaviour
    {
        public event Action Resume, ResetCar, Garage, Quit, CameraNext, SettingsChanged;
        public Func<string> CameraName;

        Canvas _canvas;
        readonly List<KeyValuePair<Button, Func<string>>> _dynamic = new List<KeyValuePair<Button, Func<string>>>();
        public bool IsOpen { get { return _canvas != null && _canvas.gameObject.activeSelf; } }

        public void Build()
        {
            _canvas = UIFactory.CreateCanvas("Pause", 40);
            var root = _canvas.transform;
            var dim = UIFactory.Rect(root, "Dim", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            UIFactory.Panel(dim, new Color(0f, 0f, 0f, 0.55f), false);
            var panel = UIFactory.Box(root, "Panel", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(560f, 900f));
            UIFactory.Panel(panel, new Color(0.035f, 0.04f, 0.05f, 0.94f));
            UIFactory.LabelAt(panel, "Title", "PAUSED", 40, TextAnchor.UpperCenter, Color.white, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -26f), new Vector2(400f, 50f), true);

            float y = -100f;
            void Add(string name, Func<string> label, Action onClick, bool accent = false)
            {
                var b = UIFactory.Button(panel, name, label(), 22, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, y), new Vector2(460f, 50f), () => { onClick(); RefreshLabels(); }, accent);
                _dynamic.Add(new KeyValuePair<Button, Func<string>>(b, label));
                y -= 58f;
            }
            Add("Resume", () => "RESUME", () => { if (Resume != null) Resume(); }, true);
            Add("Reset", () => "Reset car on road  (R)", () => { if (ResetCar != null) ResetCar(); });
            Add("Camera", () => "Camera:  " + (CameraName != null ? CameraName() : "Chase") + "  (C)", () => { if (CameraNext != null) CameraNext(); });
            Add("Time", () => "Time of day:  " + GameSettings.Time, () => { GameSettings.Time = (TimeOfDay)(((int)GameSettings.Time + 1) % 4); Changed(); });
            Add("Gearbox", () => "Gearbox:  " + (GameSettings.ManualTransmission ? "Manual (E/Q to shift)" : "Automatic"), () => { GameSettings.ManualTransmission = !GameSettings.ManualTransmission; Changed(); });
            Add("ABS", () => "ABS:  " + OnOff(GameSettings.Abs), () => { GameSettings.Abs = !GameSettings.Abs; Changed(); });
            Add("TCS", () => "Traction control:  " + OnOff(GameSettings.Tcs), () => { GameSettings.Tcs = !GameSettings.Tcs; Changed(); });
            Add("ESC", () => "Stability control:  " + OnOff(GameSettings.Esc), () => { GameSettings.Esc = !GameSettings.Esc; Changed(); });
            Add("Steer", () => "Steering assist:  " + OnOff(GameSettings.SteeringAssist), () => { GameSettings.SteeringAssist = !GameSettings.SteeringAssist; Changed(); });
            Add("Traffic", () => "Traffic:  " + GameSettings.Traffic, () => { GameSettings.Traffic = (TrafficDensity)(((int)GameSettings.Traffic + 1) % 4); Changed(); });
            Add("Units", () => "Units:  " + (GameSettings.Imperial ? "Imperial (mph)" : "Metric (km/h)"), () => { GameSettings.Imperial = !GameSettings.Imperial; Changed(); });
            Add("Volume", () => "Volume:  " + Mathf.RoundToInt(GameSettings.Volume * 100f) + "%", () => { GameSettings.Volume = GameSettings.Volume >= 0.99f ? 0f : GameSettings.Volume + 0.2f; Changed(); });
            Add("Garage", () => "Back to showroom", () => { if (Garage != null) Garage(); });
            Add("Quit", () => "Quit game", () => { if (Quit != null) Quit(); });
            Show(false);
        }

        static string OnOff(bool b) { return b ? "On" : "Off"; }

        void Changed()
        {
            GameSettings.Save();
            if (SettingsChanged != null) SettingsChanged();
        }

        public void RefreshLabels()
        {
            foreach (var kv in _dynamic) UIFactory.ButtonLabel(kv.Key).text = kv.Value();
        }

        public void Show(bool show)
        {
            if (_canvas == null) return;
            _canvas.gameObject.SetActive(show);
            if (show) RefreshLabels();
        }
    }

    /// <summary>Full-screen loading overlay with a progress bar.</summary>
    public sealed class LoadingScreen : MonoBehaviour
    {
        Canvas _canvas;
        RectTransform _bar;
        Text _status, _title;

        public void Build()
        {
            _canvas = UIFactory.CreateCanvas("Loading", 100);
            var root = _canvas.transform;
            var bg = UIFactory.Rect(root, "Bg", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            UIFactory.Panel(bg, new Color(0.02f, 0.022f, 0.026f, 1f), false);
            _title = UIFactory.LabelAt(root, "Title", "", 54, TextAnchor.MiddleCenter, Color.white, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 80f), new Vector2(1400f, 70f), true);
            _status = UIFactory.LabelAt(root, "Status", "", 22, TextAnchor.MiddleCenter, UIFactory.DimText, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -40f), new Vector2(1000f, 30f));
            var track = UIFactory.Box(root, "Track", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 0f), new Vector2(700f, 6f));
            UIFactory.Panel(track, new Color(1f, 1f, 1f, 0.1f), false);
            _bar = UIFactory.Rect(track, "Bar", Vector2.zero, new Vector2(0f, 1f), Vector2.zero, Vector2.zero);
            UIFactory.Panel(_bar, UIFactory.Accent, false);
            UIFactory.LabelAt(root, "Tip", "Tip: switch off TCS and ESC in the pause menu to feel the raw chassis. Hold the handbrake (Space) to rotate the car.",
                18, TextAnchor.MiddleCenter, new Color(1f, 1f, 1f, 0.45f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 50f), new Vector2(1400f, 30f));
            Show(false);
        }

        public void Show(bool show) { if (_canvas != null) _canvas.gameObject.SetActive(show); }

        public void Set(string title, string status, float progress)
        {
            if (_canvas == null) return;
            _title.text = title;
            _status.text = status;
            _bar.anchorMax = new Vector2(Mathf.Clamp01(progress), 1f);
        }
    }
}
