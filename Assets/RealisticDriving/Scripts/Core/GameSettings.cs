using UnityEngine;

namespace RealisticDriving
{
    public enum TrafficDensity { Off, Light, Normal, Heavy }

    /// <summary>Player preferences persisted between sessions.</summary>
    public static class GameSettings
    {
        const string P = "RD_";

        public static string SelectedCar
        {
            get { return PlayerPrefs.GetString(P + "Car", CarDatabase.All[0].id); }
            set { PlayerPrefs.SetString(P + "Car", value); }
        }

        public static int PaintIndex(string carId) { return PlayerPrefs.GetInt(P + "Paint_" + carId, 0); }
        public static void SetPaintIndex(string carId, int i) { PlayerPrefs.SetInt(P + "Paint_" + carId, i); }

        public static bool ManualTransmission
        {
            get { return PlayerPrefs.GetInt(P + "Manual", 0) == 1; }
            set { PlayerPrefs.SetInt(P + "Manual", value ? 1 : 0); }
        }

        public static bool Abs { get { return PlayerPrefs.GetInt(P + "ABS", 1) == 1; } set { PlayerPrefs.SetInt(P + "ABS", value ? 1 : 0); } }
        public static bool Tcs { get { return PlayerPrefs.GetInt(P + "TCS", 1) == 1; } set { PlayerPrefs.SetInt(P + "TCS", value ? 1 : 0); } }
        public static bool Esc { get { return PlayerPrefs.GetInt(P + "ESC", 1) == 1; } set { PlayerPrefs.SetInt(P + "ESC", value ? 1 : 0); } }
        public static bool SteeringAssist { get { return PlayerPrefs.GetInt(P + "SteerAssist", 1) == 1; } set { PlayerPrefs.SetInt(P + "SteerAssist", value ? 1 : 0); } }

        public static TimeOfDay Time
        {
            get { return (TimeOfDay)PlayerPrefs.GetInt(P + "TOD", (int)TimeOfDay.Sunset); }
            set { PlayerPrefs.SetInt(P + "TOD", (int)value); }
        }

        public static TrafficDensity Traffic
        {
            get { return (TrafficDensity)PlayerPrefs.GetInt(P + "Traffic", (int)TrafficDensity.Normal); }
            set { PlayerPrefs.SetInt(P + "Traffic", (int)value); }
        }

        public static bool Imperial
        {
            get { return PlayerPrefs.GetInt(P + "Imperial", 0) == 1; }
            set { PlayerPrefs.SetInt(P + "Imperial", value ? 1 : 0); }
        }

        public static CameraMode Camera
        {
            get { return (CameraMode)PlayerPrefs.GetInt(P + "Cam", (int)CameraMode.Chase); }
            set { PlayerPrefs.SetInt(P + "Cam", (int)value); }
        }

        public static float Volume
        {
            get { return PlayerPrefs.GetFloat(P + "Volume", 0.8f); }
            set { PlayerPrefs.SetFloat(P + "Volume", Mathf.Clamp01(value)); }
        }

        public static int TrafficCount(TrafficDensity d)
        {
            switch (d)
            {
                case TrafficDensity.Off: return 0;
                case TrafficDensity.Light: return 14;
                case TrafficDensity.Heavy: return 48;
                default: return 30;
            }
        }

        public static string SpeedUnit { get { return Imperial ? "MPH" : "KM/H"; } }
        public static float SpeedFromMs(float ms) { return Mathf.Abs(ms) * (Imperial ? MathUtil.MsToMph : MathUtil.MsToKmh); }

        public static void Save() { PlayerPrefs.Save(); }
    }
}
