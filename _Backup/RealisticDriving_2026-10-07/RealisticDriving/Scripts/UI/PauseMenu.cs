using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace RealisticDriving
{
    /// <summary>Pause overlay with settings and a way back to the garage.</summary>
    public class PauseMenu : MonoBehaviour
    {
        public event Action OnResume;
        public event Action OnGarage;

        Canvas canvas;
        readonly List<(Text label, Func<string> text, Action action)> toggles = new List<(Text, Func<string>, Action)>();
        RectTransform list;
        float y;

        public bool Visible => canvas.gameObject.activeSelf;

        public static PauseMenu Create()
        {
            var go = new GameObject("PauseMenu");
            var p = go.AddComponent<PauseMenu>();
            p.Build();
            return p;
        }

        void Build()
        {
            canvas = UIFactory.CreateCanvas("PauseCanvas", 20);
            canvas.transform.SetParent(transform, false);
            var dim = UIFactory.Panel(canvas.transform, "Dim", new Color(0, 0, 0, 0.55f), false);
            UIFactory.Stretch(dim.rectTransform);
            dim.raycastTarget = true;

            var panel = UIFactory.Panel(canvas.transform, "Panel", new Color(0.03f, 0.035f, 0.04f, 0.92f));
            UIFactory.Place(panel.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(560, 760));
            var title = UIFactory.Label(panel.transform, "PAUSED", 40, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            UIFactory.Place(title.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -36), new Vector2(480, 54), new Vector2(0.5f, 1));
            list = panel.rectTransform;
            y = -110f;

            AddButton("RESUME", () => OnResume?.Invoke(), UIFactory.Accent);
            AddButton("CHANGE CAR", () => OnGarage?.Invoke(), new Color(1, 1, 1, 0.1f));
            y -= 14f;
            canvas.gameObject.SetActive(false);
        }

        void AddButton(string text, Action action, Color color)
        {
            var b = UIFactory.Button(list, text, action, color, Color.white, 22);
            UIFactory.Place((RectTransform)b.transform, new Vector2(0.5f, 1), new Vector2(0, y), new Vector2(440, 54), new Vector2(0.5f, 1));
            y -= 64f;
        }

        /// <summary>Adds a settings row whose label is refreshed from 'text' after each click.</summary>
        public void AddToggle(Func<string> text, Action action)
        {
            Button b = null;
            b = UIFactory.Button(list, text(), () => { action(); Refresh(); }, new Color(1, 1, 1, 0.06f), UIFactory.TextMain, 19, FontStyle.Normal);
            UIFactory.Place((RectTransform)b.transform, new Vector2(0.5f, 1), new Vector2(0, y), new Vector2(440, 46), new Vector2(0.5f, 1));
            y -= 52f;
            toggles.Add((b.GetComponentInChildren<Text>(), text, action));
        }

        public void AddQuit()
        {
            y -= 10f;
            AddButton("QUIT", () =>
            {
#if UNITY_EDITOR
                UnityEditor.EditorApplication.isPlaying = false;
#else
                Application.Quit();
#endif
            }, new Color(1, 1, 1, 0.06f));
        }

        public void Refresh()
        {
            foreach (var t in toggles) t.label.text = t.text();
        }

        public void Show(bool v)
        {
            canvas.gameObject.SetActive(v);
            if (v) Refresh();
        }
    }
}
