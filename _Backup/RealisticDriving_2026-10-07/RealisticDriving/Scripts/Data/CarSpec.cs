using System;
using UnityEngine;

namespace RealisticDriving
{
    public enum Drivetrain { FWD, RWD, AWD }

    public enum TransmissionType { Manual, Automatic, DualClutch }

    [Serializable]
    public class PaintOption
    {
        public string name;
        public Color color;
        public float metallic;
        public float smoothness;
        public bool matte;

        public PaintOption(string name, string hex, float metallic = 0.6f, float smoothness = 0.85f, bool matte = false)
        {
            this.name = name;
            ColorUtility.TryParseHtmlString(hex, out color);
            this.metallic = metallic;
            this.smoothness = smoothness;
            this.matte = matte;
        }
    }

    /// <summary>
    /// Side/plan silhouette used to loft the procedural body. X positions are fractions of overall
    /// length measured from the front bumper (0) to the rear bumper (1). Heights are metres above ground.
    /// </summary>
    [Serializable]
    public class BodyProfile
    {
        public float frontOverhang = 0.95f;  // m, front bumper to front axle
        public float noseHeight = 0.55f;     // top of front bumper
        public float hoodFrontHeight = 0.72f;
        public float cowlX = 0.35f;          // base of windscreen
        public float cowlHeight = 0.95f;
        public float roofFrontX = 0.47f;     // top of windscreen
        public float roofRearX = 0.64f;      // start of rear glass
        public float deckX = 0.84f;          // end of rear glass / start of boot lid
        public float deckHeight = 1.0f;
        public float tailHeight = 0.95f;
        public float beltHeight = 0.95f;     // bottom edge of the side windows
        public float rockerHeight = 0.17f;   // bottom of sills
        public float roofWidth = 0.76f;      // greenhouse width relative to body width (tumblehome)
        public float noseTaper = 0.82f;      // plan-view width at the nose relative to max width
        public float tailTaper = 0.9f;
        public float wingHeight = 0f;        // 0 = no rear wing
        public float wingX = 0.95f;
        public float wingChord = 0.3f;
        public float ducktail = 0f;          // small integrated spoiler lip height
        public bool sideIntakes;             // mid-engine side intakes
        public bool hatchback;
        public int exhaustLayout;            // 0 dual split, 1 dual centre, 2 quad split, 3 triple centre
    }

    [Serializable]
    public class CarSpec
    {
        public string id;
        public string make;
        public string model;
        public string generation;
        public int year;
        public string description;

        // --- engine
        public string engineName;
        public int cylinders = 6;
        public float displacementL = 3f;
        public bool forcedInduction;
        public float peakPowerKW;
        public float peakPowerRPM;
        public float peakTorqueNm;
        public float peakTorqueRPMLow;
        public float peakTorqueRPMHigh;
        public float idleRPM = 850f;
        public float redlineRPM = 7000f;
        public float revLimitRPM = 7200f;
        public float engineInertia = 0.2f;   // kg m^2 (flywheel + crank), drives rev rise/fall
        /// <summary>Firing order character for the audio synth: 0 = even fire, 1 = cross-plane V8 burble, 2 = flat-six, 3 = V10.</summary>
        public int soundCharacter;

        // --- transmission
        public TransmissionType transmission;
        public string transmissionName;
        public float[] gearRatios;
        public float reverseRatio = 3.5f;
        public float finalDrive;
        public float shiftTime = 0.15f;
        public Drivetrain drivetrain;
        public float frontTorqueShare = 0.3f; // AWD only
        public float limitedSlip = 0.4f;      // 0 = open diff, 1 = locked

        // --- chassis
        public float massKg;
        public float frontWeight = 0.5f;
        public float lengthM, widthM, heightM, wheelbaseM, trackFrontM, trackRearM;
        public string tyreFront, tyreRear;
        public float tyreGrip = 1f;
        public float maxSteerAngle = 34f;
        public float suspensionFrequency = 1.8f; // Hz, ride frequency
        public float suspensionTravel = 0.14f;
        public float cgHeight = 0.48f;

        // --- aero
        public float dragCoefficient = 0.33f;
        public float frontalArea = 2.1f;
        public float downforceCoefficient = 0.1f; // Cl*A (m^2)

        // --- published performance figures
        public float zeroTo100s;
        public float topSpeedKmh;
        public float speedLimiterKmh; // 0 = none

        public BodyProfile body = new BodyProfile();
        public PaintOption[] paints;
        public Color brakeCaliperColor = new Color(0.6f, 0.05f, 0.05f);
        public int rimStyle;        // 0 = 5 spoke, 1 = 10 spoke, 2 = Y-spoke, 3 = centre-lock
        public Color rimColor = new Color(0.55f, 0.56f, 0.58f);

        public string DisplayName => make + " " + model;

        public float PeakPowerHP => peakPowerKW * 1.341f;
        public float PeakPowerPS => peakPowerKW * 1.3596f;

        public string DrivetrainLabel
        {
            get
            {
                switch (drivetrain)
                {
                    case Drivetrain.FWD: return "Front-wheel drive";
                    case Drivetrain.AWD: return "All-wheel drive";
                    default: return "Rear-wheel drive";
                }
            }
        }

        /// <summary>Parses a tyre size like "255/35 R20" into radius and width (metres).</summary>
        public static void ParseTyre(string size, out float radius, out float width)
        {
            radius = 0.33f; width = 0.245f;
            try
            {
                string s = size.Replace("ZR", "R").Replace(" ", "");
                int slash = s.IndexOf('/');
                int r = s.IndexOf('R');
                float w = float.Parse(s.Substring(0, slash), System.Globalization.CultureInfo.InvariantCulture);
                float aspect = float.Parse(s.Substring(slash + 1, r - slash - 1), System.Globalization.CultureInfo.InvariantCulture);
                float rim = float.Parse(s.Substring(r + 1), System.Globalization.CultureInfo.InvariantCulture);
                width = w / 1000f;
                radius = rim * 0.0254f * 0.5f + width * aspect / 100f;
            }
            catch (Exception)
            {
                Debug.LogWarning("Could not parse tyre size " + size);
            }
        }

        public static float RimRadius(string size)
        {
            string s = size.Replace("ZR", "R").Replace(" ", "");
            int r = s.IndexOf('R');
            if (r < 0) return 0.24f;
            float.TryParse(s.Substring(r + 1), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float rim);
            return rim * 0.0254f * 0.5f;
        }
    }
}
