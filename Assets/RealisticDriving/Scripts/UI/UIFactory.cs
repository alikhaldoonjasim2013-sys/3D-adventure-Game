using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace RealisticDriving
{
    /// <summary>Builds uGUI elements from code with a consistent automotive style.</summary>
    public static class UIFactory
    {
        public static readonly Color Accent = new Color(1f, 0.56f, 0.12f);
        public static readonly Color PanelColor = new Color(0.035f, 0.04f, 0.05f, 0.82f);
        public static readonly Color TextColor = new Color(0.93f, 0.94f, 0.95f);
        public static readonly Color DimText = new Color(0.62f, 0.65f, 0.7f);

        static Font _font, _bold;
        static Sprite _white, _rounded, _circle, _ring;

        public static Font Font { get { EnsureFonts(); return _font; } }
        public static Font Bold { get { EnsureFonts(); return _bold; } }

        static void EnsureFonts()
        {
            if (_font != null) return;
            var installed = Font.GetOSInstalledFontNames();
            bool Has(string n) { return Array.IndexOf(installed, n) >= 0; }
            try
            {
                if (Has("Bahnschrift")) _font = Font.CreateDynamicFontFromOSFont("Bahnschrift", 32);
                else if (Has("Segoe UI")) _font = Font.CreateDynamicFontFromOSFont("Segoe UI", 32);
                if (Has("Bahnschrift SemiBold")) _bold = Font.CreateDynamicFontFromOSFont("Bahnschrift SemiBold", 32);
                else if (Has("Segoe UI Semibold")) _bold = Font.CreateDynamicFontFromOSFont("Segoe UI Semibold", 32);
            }
            catch (Exception) { _font = null; }
            if (_font == null) _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (_bold == null) _bold = _font;
        }

        public static Sprite WhiteSprite
        {
            get
            {
                if (_white == null)
                {
                    var t = new Texture2D(4, 4, TextureFormat.RGBA32, false);
                    var px = new Color32[16];
                    for (int i = 0; i < 16; i++) px[i] = new Color32(255, 255, 255, 255);
                    t.SetPixels32(px);
                    t.Apply();
                    _white = Sprite.Create(t, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 100f);
                }
                return _white;
            }
        }

        public static Sprite RoundedSprite
        {
            get
            {
                if (_rounded == null) _rounded = MakeRounded(64, 14);
                return _rounded;
            }
        }

        public static Sprite CircleSprite
        {
            get
            {
                if (_circle == null) _circle = MakeRing(256, 0f);
                return _circle;
            }
        }

        public static Sprite RingSprite
        {
            get
            {
                if (_ring == null) _ring = MakeRing(256, 0.86f);
                return _ring;
            }
        }

        static Sprite MakeRounded(int size, int radius)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = Mathf.Max(0f, Mathf.Max(radius - x - 0.5f, x + 0.5f - (size - radius)));
                    float dy = Mathf.Max(0f, Mathf.Max(radius - y - 0.5f, y + 0.5f - (size - radius)));
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(radius - d + 0.5f);
                    px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255));
                }
            t.SetPixels32(px);
            t.Apply();
            t.wrapMode = TextureWrapMode.Clamp;
            return Sprite.Create(t, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(radius, radius, radius, radius));
        }

        static Sprite MakeRing(int size, float inner)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, true);
            var px = new Color32[size * size];
            float r = size * 0.5f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(r, r));
                    float a = Mathf.Clamp01(r - d) * (inner > 0f ? Mathf.Clamp01(d - r * inner) : 1f);
                    px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255));
                }
            t.SetPixels32(px);
            t.Apply();
            t.wrapMode = TextureWrapMode.Clamp;
            return Sprite.Create(t, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
        }

        public static bool PointerOverUI()
        {
            return EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
        }

        public static void EnsureEventSystem()
        {
            if (EventSystem.current != null) return;
            var go = new GameObject("EventSystem");
            go.AddComponent<EventSystem>();
            go.AddComponent<InputSystemUIInputModule>();
        }

        public static Canvas CreateCanvas(string name, int order)
        {
            EnsureEventSystem();
            var go = new GameObject(name);
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = order;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            go.AddComponent<GraphicRaycaster>();
            return canvas;
        }

        public static RectTransform Rect(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = offsetMin;
            rt.offsetMax = offsetMax;
            return rt;
        }

        /// <summary>Rect anchored at a point with a fixed size.</summary>
        public static RectTransform Box(Transform parent, string name, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size)
        {
            var rt = Rect(parent, name, anchor, anchor, Vector2.zero, Vector2.zero);
            rt.pivot = pivot;
            rt.sizeDelta = size;
            rt.anchoredPosition = position;
            return rt;
        }

        public static UnityEngine.UI.Image Panel(RectTransform rt, Color color, bool rounded = true)
        {
            var img = rt.gameObject.AddComponent<UnityEngine.UI.Image>();
            img.sprite = rounded ? RoundedSprite : WhiteSprite;
            img.type = rounded ? UnityEngine.UI.Image.Type.Sliced : UnityEngine.UI.Image.Type.Simple;
            img.color = color;
            return img;
        }

        public static UnityEngine.UI.Image Image(Transform parent, string name, Sprite sprite, Color color, Vector2 anchor, Vector2 position, Vector2 size)
        {
            var rt = Box(parent, name, anchor, new Vector2(0.5f, 0.5f), position, size);
            var img = rt.gameObject.AddComponent<UnityEngine.UI.Image>();
            img.sprite = sprite;
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        public static Text Label(Transform parent, string name, string text, int size, TextAnchor align, Color color, bool bold = false)
        {
            var rt = Rect(parent, name, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var t = rt.gameObject.AddComponent<Text>();
            t.font = bold ? Bold : Font;
            t.fontSize = size;
            t.alignment = align;
            t.color = color;
            t.text = text;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            return t;
        }

        public static Text LabelAt(Transform parent, string name, string text, int size, TextAnchor align, Color color, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 boxSize, bool bold = false)
        {
            var rt = Box(parent, name, anchor, pivot, pos, boxSize);
            var t = rt.gameObject.AddComponent<Text>();
            t.font = bold ? Bold : Font;
            t.fontSize = size;
            t.alignment = align;
            t.color = color;
            t.text = text;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            return t;
        }

        public static Button Button(Transform parent, string name, string text, int fontSize, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size, Action onClick, bool accent = false)
        {
            var rt = Box(parent, name, anchor, pivot, pos, size);
            var img = Panel(rt, accent ? Accent : new Color(0.16f, 0.17f, 0.19f, 0.88f));
            var btn = rt.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;
            var colors = btn.colors;
            colors.normalColor = new Color(0.86f, 0.86f, 0.86f, 1f);
            colors.highlightedColor = Color.white;
            colors.pressedColor = new Color(0.7f, 0.7f, 0.7f, 1f);
            colors.selectedColor = colors.highlightedColor;
            colors.colorMultiplier = 1f;
            btn.colors = colors;
            var label = Label(rt, "Label", text, fontSize, TextAnchor.MiddleCenter, accent ? new Color(0.06f, 0.06f, 0.07f) : TextColor, true);
            label.raycastTarget = false;
            if (onClick != null) btn.onClick.AddListener(() => onClick());
            return btn;
        }

        public static Text ButtonLabel(Button b) { return b.GetComponentInChildren<Text>(); }

        public static void Line(Transform parent, Vector2 anchor, Vector2 pos, Vector2 size, Color color)
        {
            var rt = Box(parent, "Line", anchor, new Vector2(0f, 0.5f), pos, size);
            var img = rt.gameObject.AddComponent<UnityEngine.UI.Image>();
            img.sprite = WhiteSprite;
            img.color = color;
            img.raycastTarget = false;
        }
    }
}
