using System;
using UnityEngine;

namespace RealisticDriving
{
    public enum DriveType { FWD, RWD, AWD }
    public enum TransmissionType { Manual, DualClutch, Automatic }
    public enum EngineLayout { Front, Mid, Rear }
    public enum EngineSoundType { Inline4, Inline6, FlatSix, V6, V8CrossPlane, V10 }
    public enum BodyStyle { Coupe, Fastback, Sedan, Hatchback, Roadster, MidEngine, BoxySUV }
    public enum HeadlightStyle { Slim, Round, Oval, Rect }
    public enum TaillightStyle { Slim, FullWidthBar, QuadRound, TriBar, YShape, Vertical }
    public enum GrilleStyle { None, Kidney, Wide, Honeycomb, Slats, Trapezoid }
    public enum SpoilerStyle { None, Ducktail, ActiveLip, BigWing, PedestalWing, RoofLip }
    public enum RimStyle { Spokes, SplitSpokes, YSpokes, Mesh }

    [Serializable]
    public struct TireSize
    {
        public int widthMm;
        public int aspect;
        public int rimInch;

        public TireSize(int width, int aspectRatio, int rim)
        {
            widthMm = width; aspect = aspectRatio; rimInch = rim;
        }

        /// <summary>Unloaded radius in meters (rim radius + sidewall).</summary>
        public float Radius { get { return rimInch * 0.0254f * 0.5f + widthMm * 0.001f * aspect * 0.01f; } }
        public float RimRadius { get { return rimInch * 0.0254f * 0.5f; } }
        public float Width { get { return widthMm * 0.001f; } }
        public override string ToString() { return widthMm + "/" + aspect + " R" + rimInch; }
    }

    [Serializable]
    public struct PaintOption
    {
        public string name;
        public Color color;
        public float metallic;   // 0 = solid, 1 = strong metallic flake
        public bool matte;

        public PaintOption(string n, float r, float g, float b, float metal = 0f, bool isMatte = false)
        {
            name = n; color = new Color(r, g, b); metallic = metal; matte = isMatte;
        }
    }

    /// <summary>
    /// Shape description for the procedural body. Longitudinal positions are fractions of overall
    /// length measured from the front bumper (0) to the rear bumper (1); heights are in meters.
    /// </summary>
    [Serializable]
    public sealed class BodyDesign
    {
        public BodyStyle style = BodyStyle.Coupe;
        public float frontOverhang = 0.9f;
        public float groundClearance = 0.13f;
        public float noseY = 0.55f;
        public float bumperBottom = 0.17f;
        public float hoodFrontY = 0.72f;
        public float cowl = 0.36f;
        public float cowlY = 0.95f;
        public float roofFront = 0.48f;
        public float roofRear = 0.66f;
        public float deck = 0.84f;
        public float deckY = 1.0f;
        public float tailY = 1.0f;
        public float tailBottom = 0.32f;
        public float frontFlat = 0.35f;     // fraction of half width kept flat at the nose
        public float frontRound = 0.7f;     // meters over which the nose rounds in plan view
        public float rearFlat = 0.5f;
        public float rearRound = 0.5f;
        public float planExponent = 2.4f;
        public float frontFenderRise = 0.02f;
        public float rearFenderRise = 0.03f;
        public float frontHaunch = 0.0f;
        public float rearHaunch = 0.02f;
        public float cabinTop = 0.72f;      // roof half width relative to body half width
        public float sideTuck = 0.05f;
        public float shoulderRound = 0.12f;
        public float crown = 0.03f;
        public float sideGlassStart = 0.38f;
        public float sideGlassEnd = 0.74f;
        public float bPillar = -1f;
        public bool rearWindowIsEngineCover;
        public bool convertible;
        public float cockpitEnd = 0.7f;     // roadster: rear edge of the open cockpit
        public bool blackRoof;
        public int doors = 2;
        public bool rightHandDrive;

        public HeadlightStyle headlights = HeadlightStyle.Slim;
        public TaillightStyle taillights = TaillightStyle.Slim;
        public GrilleStyle grille = GrilleStyle.Wide;
        public SpoilerStyle spoiler = SpoilerStyle.None;
        public RimStyle rims = RimStyle.Spokes;
        public int spokeCount = 5;
        public Color rimColor = new Color(0.62f, 0.63f, 0.65f);
        public float rimMetallic = 0.9f;
        public Color caliperColor = new Color(0.75f, 0.05f, 0.05f);
        public int exhaustCount = 2;
        public bool exhaustCentral;
        public bool exhaustHigh;
        public bool sideExhaust;
        public bool spareWheel;
        public float headlightY = -1f;      // optional override, meters
        public float taillightY = -1f;
        public bool grilleStripe;           // GTI-style red accent line
        public bool hoodVents;
        public bool engineLouvers;          // rear deck louvers (911)
    }

    /// <summary>
    /// Real-world specification of one car. Values come from manufacturer data where published;
    /// fields documented as estimates are marked in CarDatabase.
    /// </summary>
    [Serializable]
    public sealed class CarSpec
    {
        // Identity
        public string id;
        public string make;
        public string model;
        public string generation;
        public int year;
        public string bodyType;
        public string summary;

        // Engine
        public string engineDescription;
        public EngineLayout engineLayout = EngineLayout.Front;
        public EngineSoundType soundType = EngineSoundType.Inline6;
        public int cylinders = 6;
        public float displacementL = 3f;
        public float maxPowerKW;
        public float powerRpmStart;
        public float powerRpmEnd;
        public float maxTorqueNm;
        public float torqueRpmStart;
        public float torqueRpmEnd;
        public float idleRpm = 800f;
        public float redlineRpm = 7000f;
        public float limiterRpm = 7200f;
        public bool turbo;
        public float turboSpoolTime = 0.4f;
        public float engineInertia = 0.18f;

        // Transmission
        public TransmissionType transmission = TransmissionType.Automatic;
        public string transmissionDescription;
        public float[] gearRatios;
        public float reverseRatio = 3.5f;
        public float finalDrive = 3.15f;
        public float shiftTime = 0.15f;
        public float drivetrainEfficiency = 0.88f;

        // Driveline
        public DriveType drive = DriveType.RWD;
        public float awdFrontShare = 0.4f;     // base torque share sent to the front axle
        public float awdMaxFrontShare = 0.5f;  // variable systems can transfer up to this share
        public bool awdVariable;
        public float diffLock = 0.3f;          // 0 = open differential, 1 = locked

        // Chassis
        public float curbWeightKg;
        public float frontWeightFraction = 0.5f;
        public float cgHeight = 0.5f;
        public float lengthM, widthM, heightM, wheelbaseM, trackFrontM, trackRearM;
        public TireSize tireFront, tireRear;
        public float tireGrip = 1.1f;
        public float tirePeakSlipAngleDeg = 6.5f;
        public float tirePeakSlipRatio = 0.11f;
        public float turningCircleM = 11f;
        public float steeringRatio = 14f;

        // Suspension (natural frequency Hz, damping ratios)
        public float suspensionFreqFront = 1.8f;
        public float suspensionFreqRear = 2.0f;
        public float dampingBump = 0.32f;
        public float dampingRebound = 0.5f;
        public float antiRollFront = 1.0f;     // multiple of the wheel spring rate
        public float antiRollRear = 0.6f;

        // Aerodynamics
        public float dragCoefficient = 0.3f;
        public float frontalAreaM2 = 2.0f;
        public float liftCoefficientFront = 0f; // negative = downforce
        public float liftCoefficientRear = 0f;

        // Published performance (for the spec sheet and the in-game comparison)
        public float zeroTo100s;
        public float topSpeedKmh;
        public bool topSpeedLimited;
        public string zeroTo100Note = "";

        // Presentation
        public PaintOption[] paints;
        public BodyDesign design = new BodyDesign();

        public string DisplayName { get { return make + " " + model; } }
        public float TotalMassKg { get { return curbWeightKg + 75f; } }   // + driver
        public float MaxPowerPS { get { return maxPowerKW * 1.35962f; } }
        public float MaxPowerHP { get { return maxPowerKW * 1.34102f; } }
        public float FrontOverhang { get { return design.frontOverhang; } }
        public float RearOverhang { get { return lengthM - wheelbaseM - design.frontOverhang - (design.spareWheel ? SpareWheelDepth : 0f); } }
        public const float SpareWheelDepth = 0.24f;
        public float BodyLength { get { return lengthM - (design.spareWheel ? SpareWheelDepth : 0f); } }

        public float MaxSteerAngleDeg
        {
            get
            {
                float r = Mathf.Max(wheelbaseM + 0.5f, turningCircleM * 0.5f - 0.1f);
                return Mathf.Clamp(Mathf.Asin(Mathf.Clamp01(wheelbaseM / r)) * Mathf.Rad2Deg, 22f, 42f);
            }
        }

        public string DriveLabel
        {
            get
            {
                switch (drive)
                {
                    case DriveType.FWD: return "Front-wheel drive";
                    case DriveType.AWD: return "All-wheel drive";
                    default: return "Rear-wheel drive";
                }
            }
        }

        public string PowerRpmLabel
        {
            get
            {
                return Mathf.Approximately(powerRpmStart, powerRpmEnd)
                    ? powerRpmStart.ToString("0") + " rpm"
                    : powerRpmStart.ToString("0") + "-" + powerRpmEnd.ToString("0") + " rpm";
            }
        }

        public string TorqueRpmLabel
        {
            get
            {
                return Mathf.Approximately(torqueRpmStart, torqueRpmEnd)
                    ? torqueRpmStart.ToString("0") + " rpm"
                    : torqueRpmStart.ToString("0") + "-" + torqueRpmEnd.ToString("0") + " rpm";
            }
        }
    }
}
