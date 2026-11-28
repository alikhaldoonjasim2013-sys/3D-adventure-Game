using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace RealisticDriving
{
    /// <summary>Speedometer, rev bar, gear, driver aids, minimap, notifications and help overlay.</summary>
    public class DrivingHUD : MonoBehaviour
    {
        Canvas canvas;
        CarController car;
        CarLights lights;

        Text speed, unit, gear, gearMode, rpmText, carName, toast, help, fps, gForce;
        Image rpmFill, shiftLight;
        Image tcs, abs, esc, headlights;
        Text tcsT, absT, escT, lightT;
        RectTransform mapRotator, northMarker;
        Camera mapCam;
        RenderTexture mapRT;
        float toastTimer, fpsTimer, fpsSmooth = 60f;
        Image hintPanel;

        public static DrivingHUD Create()
        {
            var go = new GameObject("DrivingHUD");
            var h = go.AddComponent<DrivingHUD>();
            h.Build();
            return h;
        }

        void Build()
        {
            canvas = UIFactory.CreateCanvas("HUDCanvas", 5);
            canvas.transform.SetParent(transform, false);
            var root = canvas.transform;

            // --- speed cluster (bottom right)
            var cluster = UIFactory.Panel(root, "Cluster", new Color(0.02f, 0.025f, 0.03f, 0.55f));
            UIFactory.Place(cluster.rectTransform, new Vector2(1, 0), new Vector2(-36, 36), new Vector2(430, 236), new Vector2(1, 0));
            var c = cluster.transform;

            speed = UIFactory.Label(c, "0", 104, Color.white, TextAnchor.LowerRight, FontStyle.Bold);
            UIFactory.Place(speed.rectTransform, new Vector2(0, 1), new Vector2(22, -6), new Vector2(250, 120), new Vector2(0, 1));
            UIFactory.AddShadow(speed, 0.4f);
            unit = UIFactory.Label(c, "KM/H", 18, UIFactory.TextDim, TextAnchor.UpperLeft, FontStyle.Bold);
            UIFactory.Place(unit.rectTransform, new Vector2(0, 1), new Vector2(278, -100), new Vector2(90, 24), new Vector2(0, 1));

            var gearRing = UIFactory.Panel(c, "GearRing", new Color(1, 1, 1, 0.08f), false);
            gearRing.sprite = ProceduralTextures.Circle();
            UIFactory.Place(gearRing.rectTransform, new Vector2(1, 1), new Vector2(-22, -18), new Vector2(96, 96), new Vector2(1, 1));
            gear = UIFactory.Label(gearRing.transform, "1", 58, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            UIFactory.Stretch(gear.rectTransform);
            gearMode = UIFactory.Label(c, "AUTO", 14, UIFactory.TextDim, TextAnchor.MiddleCenter, FontStyle.Bold);
            UIFactory.Place(gearMode.rectTransform, new Vector2(1, 1), new Vector2(-22, -118), new Vector2(96, 20), new Vector2(1, 1));

            UIFactory.Bar(c, "RpmBar", new Color(1, 1, 1, 0.1f), Color.white, out rpmFill);
            UIFactory.Place((RectTransform)rpmFill.transform.parent, new Vector2(0, 0), new Vector2(26, 66), new Vector2(378, 10), new Vector2(0, 0));
            shiftLight = UIFactory.Panel(c, "ShiftLight", UIFactory.Accent, false);
            UIFactory.Place(shiftLight.rectTransform, new Vector2(0, 0), new Vector2(26, 80), new Vector2(378, 3), new Vector2(0, 0));
            rpmText = UIFactory.Label(c, "", 15, UIFactory.TextDim, TextAnchor.MiddleLeft, FontStyle.Bold);
            UIFactory.Place(rpmText.rectTransform, new Vector2(0, 0), new Vector2(26, 40), new Vector2(180, 22), new Vector2(0, 0));
            gForce = UIFactory.Label(c, "", 15, UIFactory.TextDim, TextAnchor.MiddleRight, FontStyle.Bold);
            UIFactory.Place(gForce.rectTransform, new Vector2(1, 0), new Vector2(-26, 40), new Vector2(180, 22), new Vector2(1, 0));

            // driver aid chips
            tcs = Chip(c, "TCS", 0, out tcsT);
            abs = Chip(c, "ABS", 1, out absT);
            esc = Chip(c, "ESC", 2, out escT);
            headlights = Chip(c, "LIGHTS", 3, out lightT);

            // --- top left: car name, fps
            carName = UIFactory.Label(root, "", 22, Color.white, TextAnchor.UpperLeft, FontStyle.Bold);
            UIFactory.Place(carName.rectTransform, new Vector2(0, 1), new Vector2(36, -30), new Vector2(800, 30), new Vector2(0, 1));
            UIFactory.AddShadow(carName);
            fps = UIFactory.Label(root, "", 14, UIFactory.TextDim, TextAnchor.UpperRight);
            UIFactory.Place(fps.rectTransform, new Vector2(1, 1), new Vector2(-30, -26), new Vector2(300, 24), new Vector2(1, 1));
            UIFactory.AddShadow(fps);

            // --- toast
            toast = UIFactory.Label(root, "", 24, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            UIFactory.Place(toast.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -90), new Vector2(900, 40), new Vector2(0.5f, 1));
            UIFactory.AddShadow(toast, 0.8f);

            // --- help
            hintPanel = UIFactory.Panel(root, "Help", new Color(0.02f, 0.025f, 0.03f, 0.82f));
            UIFactory.Place(hintPanel.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(900, 560));
            help = UIFactory.Label(hintPanel.transform, HelpText, 19, UIFactory.TextMain, TextAnchor.UpperLeft);
            help.supportRichText = true;
            help.lineSpacing = 1.2f;
            UIFactory.Stretch(help.rectTransform, 44, 44, 36, 30);
            hintPanel.gameObject.SetActive(false);

            BuildMinimap(root);
        }

        const string HelpText =
            "<b><size=26>CONTROLS</size></b>\n\n" +
            "<b>W / ↑</b>  throttle        <b>S / ↓</b>  brake  (hold at a stop to reverse)\n" +
            "<b>A D / ← →</b>  steer        <b>SPACE</b>  handbrake\n" +
            "<b>E / L-Shift</b>  gear up        <b>Q / L-Ctrl</b>  gear down        <b>M</b>  automatic / manual\n" +
            "<b>C</b>  camera view        <b>Right mouse</b>  look around        <b>B</b>  look back\n" +
            "<b>L</b>  headlights        <b>H</b>  horn        <b>R</b>  reset car to the road\n" +
            "<b>T</b>  traction control        <b>Y</b>  ABS        <b>K</b>  stability control\n" +
            "<b>N</b>  time of day        <b>U</b>  km/h ↔ mph        <b>F1</b>  this help        <b>ESC</b>  pause / change car\n\n" +
            "<b>GAMEPAD</b>   RT / LT throttle & brake · left stick steer · A handbrake · LB / RB shift\n" +
            "Y camera · X reset · D-pad ↑ lights · right stick look · Start pause";

        Image Chip(Transform parent, string label, int index, out Text text)
        {
            var bg = UIFactory.Panel(parent, label, new Color(1, 1, 1, 0.08f));
            UIFactory.Place(bg.rectTransform, new Vector2(0, 0), new Vector2(26 + index * 96, 12), new Vector2(86, 24), new Vector2(0, 0));
            text = UIFactory.Label(bg.transform, label, 13, UIFactory.TextDim, TextAnchor.MiddleCenter, FontStyle.Bold);
            UIFactory.Stretch(text.rectTransform);
            return bg;
        }

        void BuildMinimap(Transform root)
        {
            var frame = UIFactory.Panel(root, "MinimapFrame", new Color(0.02f, 0.025f, 0.03f, 0.6f), false);
            frame.sprite = ProceduralTextures.Circle();
            UIFactory.Place(frame.rectTransform, new Vector2(0, 0), new Vector2(36, 36), new Vector2(250, 250), new Vector2(0, 0));

            var maskImg = UIFactory.Panel(frame.transform, "Mask", Color.white, false);
            maskImg.sprite = ProceduralTextures.Circle();
            UIFactory.Place(maskImg.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(236, 236));
            var mask = maskImg.gameObject.AddComponent<Mask>();
            mask.showMaskGraphic = false;

            mapRotator = UIFactory.Rect(maskImg.transform, "Rotator");
            UIFactory.Place(mapRotator, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(236, 236));
            mapRT = new RenderTexture(320, 320, 24, RenderTextureFormat.ARGB32) { name = "MinimapRT" };
            var raw = mapRotator.gameObject.AddComponent<RawImage>();
            raw.texture = mapRT;
            raw.raycastTarget = false;

            var arrow = UIFactory.Panel(maskImg.transform, "Player", UIFactory.Accent, false);
            arrow.sprite = ProceduralTextures.Triangle();
            UIFactory.Place(arrow.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(18, 22));

            var north = UIFactory.Label(frame.transform, "N", 16, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            UIFactory.AddShadow(north, 0.9f);
            northMarker = north.rectTransform;
            UIFactory.Place(northMarker, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(24, 24));

            var camGo = new GameObject("MinimapCamera");
            camGo.transform.SetParent(transform, false);
            mapCam = camGo.AddComponent<Camera>();
            mapCam.orthographic = true;
            mapCam.orthographicSize = 120f;
            mapCam.nearClipPlane = 1f;
            mapCam.farClipPlane = 600f;
            mapCam.clearFlags = CameraClearFlags.SolidColor;
            mapCam.backgroundColor = new Color(0.12f, 0.14f, 0.12f);
            mapCam.cullingMask = ~((1 << CityGenerator.PropsLayer) | (1 << Showroom.DisplayLayer));
            mapCam.targetTexture = mapRT;
            mapCam.depth = -10;
            mapCam.allowHDR = false;
            var data = mapCam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = false;
            data.renderShadows = false;
            data.antialiasing = AntialiasingMode.None;
            data.requiresDepthTexture = false;
            data.requiresColorTexture = false;
        }

        public void Bind(CarController c)
        {
            car = c;
            lights = c != null ? c.GetComponent<CarLights>() : null;
            if (c != null) carName.text = c.Spec.make.ToUpperInvariant() + "  " + c.Spec.model + "  <color=#8a8f94><size=16>" + c.Spec.generation + "</size></color>";
            carName.supportRichText = true;
        }

        public void SetVisible(bool v)
        {
            canvas.gameObject.SetActive(v);
            if (mapCam != null) mapCam.enabled = v;
            enabled = v;
        }

        public void Toast(string message)
        {
            toast.text = message;
            toastTimer = 2.2f;
        }

        public void ToggleHelp() => hintPanel.gameObject.SetActive(!hintPanel.gameObject.activeSelf);

        public void ShowHelp(bool v) => hintPanel.gameObject.SetActive(v);

        void SetChip(Image bg, Text t, bool enabledAid, bool active)
        {
            if (active)
            {
                bg.color = UIFactory.Accent;
                t.color = Color.white;
            }
            else if (enabledAid)
            {
                bg.color = new Color(1, 1, 1, 0.1f);
                t.color = new Color(0.85f, 0.87f, 0.88f);
            }
            else
            {
                bg.color = new Color(1, 1, 1, 0.03f);
                t.color = new Color(0.4f, 0.4f, 0.42f);
            }
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            fpsSmooth = Mathf.Lerp(fpsSmooth, 1f / Mathf.Max(dt, 0.0001f), 0.05f);
            fpsTimer -= dt;
            if (fpsTimer <= 0f)
            {
                fpsTimer = 0.5f;
                fps.text = $"{fpsSmooth:0} FPS   ·   F1 help";
            }

            if (toastTimer > 0f)
            {
                toastTimer -= dt;
                var col = toast.color;
                col.a = Mathf.Clamp01(toastTimer / 0.4f);
                toast.color = col;
            }

            if (car == null) return;
            var pt = car.Powertrain;
            float kmh = car.SpeedKmh;
            bool mph = WorldState.UseMph;
            speed.text = Mathf.RoundToInt(mph ? kmh * 0.621371f : kmh).ToString();
            unit.text = mph ? "MPH" : "KM/H";
            gear.text = pt.GearLabel;
            gearMode.text = pt.Automatic ? "AUTO" : "MANUAL";

            float rpmN = Mathf.Clamp01(pt.Rpm / pt.spec.revLimitRPM);
            rpmFill.fillAmount = rpmN;
            float redStart = pt.spec.redlineRPM / pt.spec.revLimitRPM * 0.92f;
            rpmFill.color = rpmN > redStart ? Color.Lerp(Color.white, UIFactory.Accent, (rpmN - redStart) / (1f - redStart) * 2f) : Color.white;
            bool shift = pt.Rpm > pt.spec.redlineRPM * 0.94f && pt.Gear > 0;
            shiftLight.enabled = shift && (pt.RevLimiter ? Mathf.Repeat(Time.time * 12f, 1f) > 0.5f : true);
            rpmText.text = $"{pt.Rpm:#,0} RPM";
            gForce.text = $"{Mathf.Abs(car.LateralG):0.00} G LAT";

            SetChip(tcs, tcsT, car.TcsEnabled, car.TcsActive);
            SetChip(abs, absT, car.AbsEnabled, car.AbsActive);
            SetChip(esc, escT, car.EscEnabled, car.EscActive);
            SetChip(headlights, lightT, lights != null && lights.HeadlightsOn, false);

            // minimap follows the car, north-up rotation applied to the UI
            float yaw = car.transform.eulerAngles.y;
            mapCam.transform.position = car.transform.position + Vector3.up * 300f;
            mapCam.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            float zoom = Mathf.Lerp(90f, 170f, Mathf.Clamp01(kmh / 200f));
            mapCam.orthographicSize = Mathf.Lerp(mapCam.orthographicSize, zoom, 1f - Mathf.Exp(-2f * dt));
            mapRotator.localRotation = Quaternion.Euler(0, 0, yaw);
            float a = (yaw) * Mathf.Deg2Rad;
            northMarker.anchoredPosition = new Vector2(-Mathf.Sin(a), Mathf.Cos(a)) * 108f;
        }
    }
}
