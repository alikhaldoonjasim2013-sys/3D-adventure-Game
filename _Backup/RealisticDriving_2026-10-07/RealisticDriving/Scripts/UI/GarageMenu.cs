using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace RealisticDriving
{
    /// <summary>Car selection screen shown over the showroom.</summary>
    public class GarageMenu : MonoBehaviour
    {
        public event Action<CarSpec, PaintOption> OnDrive;
        public event Action<CarSpec, PaintOption> OnSelectionChanged;

        Canvas canvas;
        int carIndex;
        int paintIndex;
        readonly List<Image> listAccents = new List<Image>();
        readonly List<Text> listTitles = new List<Text>();
        Text make, model, year, description, paintName;
        readonly Dictionary<string, Text> specValues = new Dictionary<string, Text>();
        Image powerBar, accelBar, speedBar, gripBar;
        RectTransform swatchRow;
        readonly List<Image> swatchRings = new List<Image>();

        public CarSpec Selected => CarDatabase.Cars[carIndex];
        public PaintOption SelectedPaint => Selected.paints[paintIndex];

        public static GarageMenu Create()
        {
            var go = new GameObject("GarageMenu");
            var g = go.AddComponent<GarageMenu>();
            g.Build();
            return g;
        }

        void Build()
        {
            canvas = UIFactory.CreateCanvas("GarageCanvas", 10);
            canvas.transform.SetParent(transform, false);
            var root = canvas.transform;

            // header
            var title = UIFactory.Label(root, "CHOOSE YOUR CAR", 18, UIFactory.TextDim, TextAnchor.UpperLeft, FontStyle.Bold);
            UIFactory.Place(title.rectTransform, new Vector2(0, 1), new Vector2(48, -36), new Vector2(600, 30));
            var brand = UIFactory.Label(root, "CITY DRIVE", 34, UIFactory.TextMain, TextAnchor.UpperLeft, FontStyle.Bold);
            UIFactory.Place(brand.rectTransform, new Vector2(0, 1), new Vector2(48, -62), new Vector2(600, 44));

            // car list
            var list = UIFactory.Panel(root, "CarList", UIFactory.PanelBg);
            int n = CarDatabase.Cars.Count;
            float itemH = 74f;
            UIFactory.Place(list.rectTransform, new Vector2(0, 0.5f), new Vector2(40, 30), new Vector2(380, n * itemH + 24f), new Vector2(0, 0.5f));
            for (int i = 0; i < n; i++)
            {
                int idx = i;
                var spec = CarDatabase.Cars[i];
                var btn = UIFactory.Button(list.transform, "", () => Select(idx, 0), new Color(1, 1, 1, 0.0f), UIFactory.TextMain);
                UIFactory.Place((RectTransform)btn.transform, new Vector2(0, 1), new Vector2(12, -12 - i * itemH), new Vector2(356, itemH - 6), new Vector2(0, 1));
                var accent = UIFactory.Panel(btn.transform, "Accent", UIFactory.Accent, false);
                UIFactory.Place(accent.rectTransform, new Vector2(0, 0.5f), new Vector2(0, 0), new Vector2(4, itemH - 22), new Vector2(0, 0.5f));
                listAccents.Add(accent);
                var mk = UIFactory.Label(btn.transform, spec.make.ToUpperInvariant(), 14, UIFactory.TextDim, TextAnchor.UpperLeft, FontStyle.Bold);
                UIFactory.Place(mk.rectTransform, new Vector2(0, 1), new Vector2(20, -12), new Vector2(320, 20), new Vector2(0, 1));
                var md = UIFactory.Label(btn.transform, spec.model + "  <color=#8a8f94><size=15>" + spec.generation + "</size></color>", 23, UIFactory.TextMain, TextAnchor.UpperLeft, FontStyle.Bold);
                md.supportRichText = true;
                UIFactory.Place(md.rectTransform, new Vector2(0, 1), new Vector2(20, -32), new Vector2(330, 30), new Vector2(0, 1));
                listTitles.Add(md);
            }

            // details panel
            var panel = UIFactory.Panel(root, "Details", UIFactory.PanelBg);
            UIFactory.Place(panel.rectTransform, new Vector2(1, 0.5f), new Vector2(-40, 10), new Vector2(560, 900), new Vector2(1, 0.5f));
            var p = panel.transform;
            float y = -34f;
            make = UIFactory.Label(p, "", 18, UIFactory.Accent, TextAnchor.UpperLeft, FontStyle.Bold);
            UIFactory.Place(make.rectTransform, new Vector2(0, 1), new Vector2(36, y), new Vector2(490, 24), new Vector2(0, 1));
            y -= 26f;
            model = UIFactory.Label(p, "", 46, UIFactory.TextMain, TextAnchor.UpperLeft, FontStyle.Bold);
            UIFactory.Place(model.rectTransform, new Vector2(0, 1), new Vector2(34, y), new Vector2(500, 56), new Vector2(0, 1));
            y -= 58f;
            year = UIFactory.Label(p, "", 17, UIFactory.TextDim, TextAnchor.UpperLeft);
            UIFactory.Place(year.rectTransform, new Vector2(0, 1), new Vector2(36, y), new Vector2(490, 24), new Vector2(0, 1));
            y -= 34f;
            description = UIFactory.Label(p, "", 16, new Color(0.8f, 0.81f, 0.82f), TextAnchor.UpperLeft);
            description.lineSpacing = 1.15f;
            UIFactory.Place(description.rectTransform, new Vector2(0, 1), new Vector2(36, y), new Vector2(488, 80), new Vector2(0, 1));
            y -= 92f;

            string[] rows = { "Engine", "Power", "Torque", "Gearbox", "Drive", "Weight", "0-100 km/h", "Top speed", "Tyres" };
            foreach (var r in rows)
            {
                var lab = UIFactory.Label(p, r.ToUpperInvariant(), 13, UIFactory.TextDim, TextAnchor.MiddleLeft, FontStyle.Bold);
                UIFactory.Place(lab.rectTransform, new Vector2(0, 1), new Vector2(36, y), new Vector2(140, 28), new Vector2(0, 1));
                var val = UIFactory.Label(p, "", 18, UIFactory.TextMain, TextAnchor.MiddleLeft);
                UIFactory.Place(val.rectTransform, new Vector2(0, 1), new Vector2(176, y), new Vector2(360, 28), new Vector2(0, 1));
                specValues[r] = val;
                y -= 31f;
            }
            y -= 10f;

            powerBar = StatBar(p, "POWER", ref y);
            accelBar = StatBar(p, "ACCELERATION", ref y);
            speedBar = StatBar(p, "TOP SPEED", ref y);
            gripBar = StatBar(p, "GRIP", ref y);
            y -= 8f;

            paintName = UIFactory.Label(p, "", 16, UIFactory.TextMain, TextAnchor.MiddleLeft, FontStyle.Bold);
            UIFactory.Place(paintName.rectTransform, new Vector2(0, 1), new Vector2(36, y), new Vector2(490, 24), new Vector2(0, 1));
            y -= 32f;
            swatchRow = UIFactory.Rect(p, "Swatches");
            UIFactory.Place(swatchRow, new Vector2(0, 1), new Vector2(36, y), new Vector2(490, 46), new Vector2(0, 1));

            var drive = UIFactory.Button(p, "DRIVE", () => OnDrive?.Invoke(Selected, SelectedPaint), UIFactory.Accent, Color.white, 28);
            UIFactory.Place((RectTransform)drive.transform, new Vector2(0.5f, 0), new Vector2(0, 30), new Vector2(488, 66), new Vector2(0.5f, 0));

            var hint = UIFactory.Label(root, "← →  change car     ↑ ↓  paint     drag  rotate     scroll  zoom     ENTER  drive", 16, UIFactory.TextDim, TextAnchor.MiddleCenter);
            UIFactory.Place(hint.rectTransform, new Vector2(0.5f, 0), new Vector2(-150, 34), new Vector2(1000, 30), new Vector2(0.5f, 0));

            Select(0, 0);
        }

        Image StatBar(Transform p, string label, ref float y)
        {
            var lab = UIFactory.Label(p, label, 12, UIFactory.TextDim, TextAnchor.MiddleLeft, FontStyle.Bold);
            UIFactory.Place(lab.rectTransform, new Vector2(0, 1), new Vector2(36, y), new Vector2(140, 22), new Vector2(0, 1));
            UIFactory.Bar(p, label, new Color(1, 1, 1, 0.08f), UIFactory.Accent, out var fill);
            UIFactory.Place((RectTransform)fill.transform.parent, new Vector2(0, 1), new Vector2(176, y - 8f), new Vector2(350, 6), new Vector2(0, 1));
            y -= 26f;
            return fill;
        }

        void Select(int car, int paint)
        {
            int n = CarDatabase.Cars.Count;
            carIndex = (car % n + n) % n;
            var s = Selected;
            paintIndex = (paint % s.paints.Length + s.paints.Length) % s.paints.Length;

            for (int i = 0; i < listAccents.Count; i++)
            {
                bool sel = i == carIndex;
                listAccents[i].enabled = sel;
                listTitles[i].color = sel ? Color.white : new Color(0.75f, 0.76f, 0.77f);
                listAccents[i].transform.parent.GetComponent<Image>().color = sel ? new Color(1, 1, 1, 0.07f) : new Color(1, 1, 1, 0f);
            }

            make.text = s.make.ToUpperInvariant();
            model.text = s.model;
            year.text = s.year + "  ·  " + s.generation + "  ·  " + s.DrivetrainLabel;
            description.text = s.description;

            specValues["Engine"].text = s.engineName;
            specValues["Power"].text = $"{s.PeakPowerHP:0} hp  ({s.peakPowerKW:0} kW) @ {s.peakPowerRPM:#,0} rpm";
            string torqueRpm = s.peakTorqueRPMHigh > s.peakTorqueRPMLow + 10f ? $"{s.peakTorqueRPMLow:#,0}-{s.peakTorqueRPMHigh:#,0}" : $"{s.peakTorqueRPMLow:#,0}";
            specValues["Torque"].text = $"{s.peakTorqueNm:0} Nm @ {torqueRpm} rpm";
            specValues["Gearbox"].text = s.transmissionName;
            specValues["Drive"].text = s.DrivetrainLabel;
            specValues["Weight"].text = $"{s.massKg:#,0} kg   ·   {s.massKg / s.PeakPowerHP:0.0} kg/hp";
            specValues["0-100 km/h"].text = $"{s.zeroTo100s:0.0} s";
            specValues["Top speed"].text = s.speedLimiterKmh > 0 ? $"{s.topSpeedKmh:0} km/h (limited)" : $"{s.topSpeedKmh:0} km/h";
            specValues["Tyres"].text = s.tyreFront == s.tyreRear ? s.tyreFront : $"{s.tyreFront}  /  {s.tyreRear}";

            float maxP = 0, maxV = 0, minT = 99f, maxT = 0f;
            foreach (var c in CarDatabase.Cars)
            {
                maxP = Mathf.Max(maxP, c.peakPowerKW);
                maxV = Mathf.Max(maxV, c.topSpeedKmh);
                minT = Mathf.Min(minT, c.zeroTo100s);
                maxT = Mathf.Max(maxT, c.zeroTo100s);
            }
            powerBar.fillAmount = s.peakPowerKW / maxP;
            speedBar.fillAmount = s.topSpeedKmh / maxV;
            accelBar.fillAmount = Mathf.Lerp(1f, 0.35f, (s.zeroTo100s - minT) / Mathf.Max(0.01f, maxT - minT));
            gripBar.fillAmount = Mathf.InverseLerp(0.9f, 1.18f, s.tyreGrip + s.downforceCoefficient * 0.05f);

            BuildSwatches();
            OnSelectionChanged?.Invoke(Selected, SelectedPaint);
        }

        void BuildSwatches()
        {
            foreach (Transform t in swatchRow) Destroy(t.gameObject);
            swatchRings.Clear();
            var s = Selected;
            for (int i = 0; i < s.paints.Length; i++)
            {
                int idx = i;
                var ring = UIFactory.Panel(swatchRow, "Ring", Color.white, false);
                ring.sprite = ProceduralTextures.Circle();
                UIFactory.Place(ring.rectTransform, new Vector2(0, 0.5f), new Vector2(i * 56f, 0), new Vector2(44, 44), new Vector2(0, 0.5f));
                ring.raycastTarget = true;
                var btn = ring.gameObject.AddComponent<Button>();
                btn.onClick.AddListener(() => Select(carIndex, idx));
                var sw = UIFactory.Panel(ring.transform, "Swatch", s.paints[i].color, false);
                sw.sprite = ProceduralTextures.Circle();
                UIFactory.Place(sw.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(36, 36));
                ring.color = i == paintIndex ? Color.white : new Color(1, 1, 1, 0.12f);
                swatchRings.Add(ring);
            }
            paintName.text = "PAINT   <color=#c9cdd1>" + SelectedPaint.name + (SelectedPaint.matte ? "  (matte)" : "") + "</color>";
            paintName.supportRichText = true;
        }

        public void SetVisible(bool v)
        {
            canvas.gameObject.SetActive(v);
            enabled = v;
        }

        void Update()
        {
            var kb = Keyboard.current;
            var gp = Gamepad.current;
            if (kb != null)
            {
                if (kb.rightArrowKey.wasPressedThisFrame || kb.dKey.wasPressedThisFrame) Select(carIndex + 1, 0);
                if (kb.leftArrowKey.wasPressedThisFrame || kb.aKey.wasPressedThisFrame) Select(carIndex - 1, 0);
                if (kb.downArrowKey.wasPressedThisFrame || kb.sKey.wasPressedThisFrame) Select(carIndex, paintIndex + 1);
                if (kb.upArrowKey.wasPressedThisFrame || kb.wKey.wasPressedThisFrame) Select(carIndex, paintIndex - 1);
                if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) OnDrive?.Invoke(Selected, SelectedPaint);
            }
            if (gp != null)
            {
                if (gp.dpad.right.wasPressedThisFrame || gp.rightShoulder.wasPressedThisFrame) Select(carIndex + 1, 0);
                if (gp.dpad.left.wasPressedThisFrame || gp.leftShoulder.wasPressedThisFrame) Select(carIndex - 1, 0);
                if (gp.dpad.down.wasPressedThisFrame) Select(carIndex, paintIndex + 1);
                if (gp.dpad.up.wasPressedThisFrame) Select(carIndex, paintIndex - 1);
                if (gp.buttonSouth.wasPressedThisFrame || gp.startButton.wasPressedThisFrame) OnDrive?.Invoke(Selected, SelectedPaint);
            }
        }
    }
}
