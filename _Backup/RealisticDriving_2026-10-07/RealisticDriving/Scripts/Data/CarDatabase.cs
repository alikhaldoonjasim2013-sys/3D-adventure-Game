using System.Collections.Generic;
using UnityEngine;

namespace RealisticDriving
{
    /// <summary>
    /// The playable cars. Figures are taken from published manufacturer data (power, torque, rpm,
    /// mass, dimensions, tyre sizes, gear ratios, 0-100 km/h, top speed). Where a figure is not
    /// published (drag area, downforce, some gear ratios) a well-informed estimate is used and marked.
    /// </summary>
    public static class CarDatabase
    {
        static List<CarSpec> cars;

        public static IReadOnlyList<CarSpec> Cars
        {
            get
            {
                if (cars == null) Build();
                return cars;
            }
        }

        static void Build()
        {
            cars = new List<CarSpec> { Supra(), CivicTypeR(), MustangGT(), M3Competition(), Porsche911GT3(), HuracanEvo() };
        }

        static CarSpec Supra()
        {
            return new CarSpec
            {
                id = "toyota_gr_supra",
                make = "Toyota", model = "GR Supra 3.0", generation = "A90", year = 2021,
                description = "Front-engined, rear-drive coupé built on a shared platform with the BMW Z4. Short wheelbase, 50:50 weight balance and a torque-rich turbo straight-six.",
                engineName = "B58 3.0 L turbocharged inline-6",
                cylinders = 6, displacementL = 2.998f, forcedInduction = true,
                peakPowerKW = 285f, peakPowerRPM = 5800f,
                peakTorqueNm = 500f, peakTorqueRPMLow = 1800f, peakTorqueRPMHigh = 5000f,
                idleRPM = 700f, redlineRPM = 6800f, revLimitRPM = 7000f, engineInertia = 0.2f, soundCharacter = 0,
                transmission = TransmissionType.Automatic, transmissionName = "8-speed ZF 8HP automatic",
                gearRatios = new[] { 5.25f, 3.36f, 2.17f, 1.72f, 1.32f, 1.00f, 0.82f, 0.64f },
                reverseRatio = 3.71f, finalDrive = 3.15f, shiftTime = 0.15f,
                drivetrain = Drivetrain.RWD, limitedSlip = 0.5f,
                massKg = 1542f, frontWeight = 0.50f,
                lengthM = 4.379f, widthM = 1.854f, heightM = 1.292f, wheelbaseM = 2.470f, trackFrontM = 1.594f, trackRearM = 1.589f,
                tyreFront = "255/35 R19", tyreRear = "275/35 R19", tyreGrip = 1.05f,
                maxSteerAngle = 34f, suspensionFrequency = 1.9f, suspensionTravel = 0.13f, cgHeight = 0.46f,
                dragCoefficient = 0.31f /* est. */, frontalArea = 2.0f, downforceCoefficient = 0.1f,
                zeroTo100s = 3.9f, topSpeedKmh = 250f, speedLimiterKmh = 250f,
                body = new BodyProfile
                {
                    frontOverhang = 0.93f, noseHeight = 0.52f, hoodFrontHeight = 0.68f, cowlX = 0.42f, cowlHeight = 0.92f,
                    roofFrontX = 0.53f, roofRearX = 0.63f, deckX = 0.86f, deckHeight = 1.0f, tailHeight = 0.98f,
                    beltHeight = 0.92f, rockerHeight = 0.17f, roofWidth = 0.70f, noseTaper = 0.8f, tailTaper = 0.9f, ducktail = 0.05f
                },
                paints = new[]
                {
                    new PaintOption("Renaissance Red 2.0", "#B4121B", 0.35f, 0.9f),
                    new PaintOption("Nitro Yellow", "#E4CF1A", 0.1f, 0.9f),
                    new PaintOption("Absolute Zero White", "#F1F1EE", 0.05f, 0.9f),
                    new PaintOption("Phantom Matte Grey", "#5B5E61", 0.4f, 0.3f, true),
                    new PaintOption("Downshift Blue", "#2E62B0", 0.5f, 0.9f),
                    new PaintOption("Nocturnal Black", "#0F0F11", 0.5f, 0.9f),
                },
                brakeCaliperColor = new Color(0.7f, 0.04f, 0.04f), rimStyle = 1, rimColor = new Color(0.12f, 0.12f, 0.13f)
            };
        }

        static CarSpec CivicTypeR()
        {
            return new CarSpec
            {
                id = "honda_civic_type_r",
                make = "Honda", model = "Civic Type R", generation = "FL5", year = 2023,
                description = "The front-wheel-drive benchmark: a 2.0 VTEC Turbo, rev-matched 6-speed manual, helical limited-slip differential and functional aero.",
                engineName = "K20C1 2.0 L VTEC Turbo inline-4",
                cylinders = 4, displacementL = 1.996f, forcedInduction = true,
                peakPowerKW = 235f, peakPowerRPM = 6500f,
                peakTorqueNm = 420f, peakTorqueRPMLow = 2600f, peakTorqueRPMHigh = 4000f,
                idleRPM = 750f, redlineRPM = 7000f, revLimitRPM = 7000f, engineInertia = 0.13f, soundCharacter = 0,
                transmission = TransmissionType.Manual, transmissionName = "6-speed manual",
                gearRatios = new[] { 3.625f, 2.115f, 1.529f, 1.125f, 0.911f, 0.734f },
                reverseRatio = 3.214f, finalDrive = 4.111f, shiftTime = 0.25f,
                drivetrain = Drivetrain.FWD, limitedSlip = 0.6f,
                massKg = 1430f, frontWeight = 0.62f,
                lengthM = 4.594f, widthM = 1.890f, heightM = 1.407f, wheelbaseM = 2.735f, trackFrontM = 1.625f, trackRearM = 1.615f,
                tyreFront = "265/30 R19", tyreRear = "265/30 R19", tyreGrip = 1.07f,
                maxSteerAngle = 35f, suspensionFrequency = 2.0f, suspensionTravel = 0.13f, cgHeight = 0.5f,
                dragCoefficient = 0.33f /* est. */, frontalArea = 2.2f, downforceCoefficient = 0.2f,
                zeroTo100s = 5.4f, topSpeedKmh = 275f, speedLimiterKmh = 0f,
                body = new BodyProfile
                {
                    frontOverhang = 0.96f, noseHeight = 0.6f, hoodFrontHeight = 0.8f, cowlX = 0.3f, cowlHeight = 1.0f,
                    roofFrontX = 0.43f, roofRearX = 0.63f, deckX = 0.92f, deckHeight = 1.1f, tailHeight = 1.04f,
                    beltHeight = 1.0f, rockerHeight = 0.17f, roofWidth = 0.76f, noseTaper = 0.84f, tailTaper = 0.9f,
                    wingHeight = 1.22f, wingX = 0.96f, wingChord = 0.25f, hatchback = true, exhaustLayout = 3
                },
                paints = new[]
                {
                    new PaintOption("Championship White", "#F2F2EE", 0.05f, 0.9f),
                    new PaintOption("Rallye Red", "#C8102E", 0.1f, 0.9f),
                    new PaintOption("Boost Blue Pearl", "#2A4D8F", 0.55f, 0.9f),
                    new PaintOption("Sonic Gray Pearl", "#878C90", 0.55f, 0.88f),
                    new PaintOption("Crystal Black Pearl", "#101114", 0.55f, 0.9f),
                },
                brakeCaliperColor = new Color(0.75f, 0.05f, 0.05f), rimStyle = 1, rimColor = new Color(0.06f, 0.06f, 0.06f)
            };
        }

        static CarSpec MustangGT()
        {
            return new CarSpec
            {
                id = "ford_mustang_gt",
                make = "Ford", model = "Mustang GT", generation = "S650", year = 2024,
                description = "Seventh-generation pony car with the fourth-generation 5.0 Coyote V8, dual throttle bodies and a six-speed manual. Cross-plane V8 rumble included.",
                engineName = "5.0 L Coyote V8 (Gen 4)",
                cylinders = 8, displacementL = 5.038f, forcedInduction = false,
                peakPowerKW = 358f, peakPowerRPM = 7150f,
                peakTorqueNm = 563f, peakTorqueRPMLow = 4900f, peakTorqueRPMHigh = 4900f,
                idleRPM = 650f, redlineRPM = 7500f, revLimitRPM = 7500f, engineInertia = 0.26f, soundCharacter = 1,
                transmission = TransmissionType.Manual, transmissionName = "6-speed manual",
                gearRatios = new[] { 3.66f, 2.43f, 1.69f, 1.32f, 1.00f, 0.65f },
                reverseRatio = 3.24f, finalDrive = 3.73f, shiftTime = 0.3f,
                drivetrain = Drivetrain.RWD, limitedSlip = 0.5f,
                massKg = 1745f, frontWeight = 0.53f,
                lengthM = 4.811f, widthM = 1.916f, heightM = 1.397f, wheelbaseM = 2.720f, trackFrontM = 1.590f, trackRearM = 1.650f,
                tyreFront = "255/40 R19", tyreRear = "275/40 R19", tyreGrip = 1.02f,
                maxSteerAngle = 34f, suspensionFrequency = 1.7f, suspensionTravel = 0.15f, cgHeight = 0.52f,
                dragCoefficient = 0.37f /* est. */, frontalArea = 2.3f, downforceCoefficient = 0.08f,
                zeroTo100s = 4.3f, topSpeedKmh = 250f, speedLimiterKmh = 250f,
                body = new BodyProfile
                {
                    frontOverhang = 0.98f, noseHeight = 0.7f, hoodFrontHeight = 0.86f, cowlX = 0.4f, cowlHeight = 1.04f,
                    roofFrontX = 0.51f, roofRearX = 0.6f, deckX = 0.86f, deckHeight = 1.07f, tailHeight = 1.04f,
                    beltHeight = 1.0f, rockerHeight = 0.19f, roofWidth = 0.72f, noseTaper = 0.86f, tailTaper = 0.92f, ducktail = 0.03f, exhaustLayout = 2
                },
                paints = new[]
                {
                    new PaintOption("Grabber Blue", "#1F6EC2", 0.2f, 0.9f),
                    new PaintOption("Race Red", "#C5161D", 0.1f, 0.9f),
                    new PaintOption("Vapor Blue", "#7A8FA3", 0.6f, 0.88f),
                    new PaintOption("Oxford White", "#EEEFEA", 0.05f, 0.9f),
                    new PaintOption("Carbonized Gray", "#4C5054", 0.6f, 0.88f),
                    new PaintOption("Shadow Black", "#0C0C0E", 0.3f, 0.92f),
                },
                brakeCaliperColor = new Color(0.72f, 0.05f, 0.05f), rimStyle = 0, rimColor = new Color(0.22f, 0.22f, 0.23f)
            };
        }

        static CarSpec M3Competition()
        {
            return new CarSpec
            {
                id = "bmw_m3_competition",
                make = "BMW", model = "M3 Competition", generation = "G80", year = 2021,
                description = "Four-door super-saloon with the S58 twin-turbo straight-six, 650 Nm from 2,750 rpm and an Active M Differential.",
                engineName = "S58 3.0 L twin-turbo inline-6",
                cylinders = 6, displacementL = 2.993f, forcedInduction = true,
                peakPowerKW = 375f, peakPowerRPM = 6250f,
                peakTorqueNm = 650f, peakTorqueRPMLow = 2750f, peakTorqueRPMHigh = 5500f,
                idleRPM = 750f, redlineRPM = 7200f, revLimitRPM = 7300f, engineInertia = 0.2f, soundCharacter = 0,
                transmission = TransmissionType.Automatic, transmissionName = "8-speed M Steptronic",
                gearRatios = new[] { 5.00f, 3.20f, 2.14f, 1.72f, 1.31f, 1.00f, 0.82f, 0.64f },
                reverseRatio = 3.46f, finalDrive = 3.15f, shiftTime = 0.12f,
                drivetrain = Drivetrain.RWD, limitedSlip = 0.6f,
                massKg = 1730f, frontWeight = 0.52f,
                lengthM = 4.794f, widthM = 1.903f, heightM = 1.433f, wheelbaseM = 2.857f, trackFrontM = 1.617f, trackRearM = 1.605f,
                tyreFront = "275/35 R19", tyreRear = "285/30 R20", tyreGrip = 1.07f,
                maxSteerAngle = 33f, suspensionFrequency = 1.9f, suspensionTravel = 0.13f, cgHeight = 0.5f,
                dragCoefficient = 0.34f /* est. */, frontalArea = 2.25f, downforceCoefficient = 0.08f,
                zeroTo100s = 3.9f, topSpeedKmh = 250f, speedLimiterKmh = 250f,
                body = new BodyProfile
                {
                    frontOverhang = 0.85f, noseHeight = 0.62f, hoodFrontHeight = 0.78f, cowlX = 0.33f, cowlHeight = 1.0f,
                    roofFrontX = 0.46f, roofRearX = 0.66f, deckX = 0.81f, deckHeight = 1.06f, tailHeight = 1.02f,
                    beltHeight = 0.98f, rockerHeight = 0.19f, roofWidth = 0.74f, noseTaper = 0.84f, tailTaper = 0.9f, ducktail = 0.02f, exhaustLayout = 2
                },
                paints = new[]
                {
                    new PaintOption("Isle of Man Green", "#0E5A43", 0.7f, 0.9f),
                    new PaintOption("São Paulo Yellow", "#F0C419", 0.1f, 0.9f),
                    new PaintOption("Toronto Red", "#8E1A1D", 0.7f, 0.9f),
                    new PaintOption("Brooklyn Grey", "#8A8F91", 0.6f, 0.88f),
                    new PaintOption("Alpine White", "#ECECE8", 0.05f, 0.9f),
                    new PaintOption("Black Sapphire", "#14161B", 0.7f, 0.9f),
                },
                brakeCaliperColor = new Color(0.08f, 0.2f, 0.62f), rimStyle = 2, rimColor = new Color(0.07f, 0.07f, 0.08f)
            };
        }

        static CarSpec Porsche911GT3()
        {
            return new CarSpec
            {
                id = "porsche_911_gt3",
                make = "Porsche", model = "911 GT3", generation = "992", year = 2022,
                description = "Rear-engined, naturally aspirated and screaming to 9,000 rpm. Double-wishbone front axle, swan-neck rear wing and Cup-derived tyres.",
                engineName = "4.0 L naturally aspirated flat-6",
                cylinders = 6, displacementL = 3.996f, forcedInduction = false,
                peakPowerKW = 375f, peakPowerRPM = 8400f,
                peakTorqueNm = 470f, peakTorqueRPMLow = 6100f, peakTorqueRPMHigh = 6100f,
                idleRPM = 900f, redlineRPM = 9000f, revLimitRPM = 9000f, engineInertia = 0.12f, soundCharacter = 2,
                transmission = TransmissionType.DualClutch, transmissionName = "7-speed PDK",
                gearRatios = new[] { 3.75f, 2.38f, 1.72f, 1.34f, 1.11f, 0.96f, 0.84f },
                reverseRatio = 3.42f, finalDrive = 4.47f, shiftTime = 0.08f,
                drivetrain = Drivetrain.RWD, limitedSlip = 0.5f,
                massKg = 1435f, frontWeight = 0.39f,
                lengthM = 4.573f, widthM = 1.852f, heightM = 1.279f, wheelbaseM = 2.457f, trackFrontM = 1.584f, trackRearM = 1.557f,
                tyreFront = "255/35 R20", tyreRear = "315/30 R21", tyreGrip = 1.15f,
                maxSteerAngle = 33f, suspensionFrequency = 2.3f, suspensionTravel = 0.11f, cgHeight = 0.45f,
                dragCoefficient = 0.39f /* est. */, frontalArea = 2.05f, downforceCoefficient = 0.75f /* est. */,
                zeroTo100s = 3.4f, topSpeedKmh = 318f, speedLimiterKmh = 0f,
                body = new BodyProfile
                {
                    frontOverhang = 0.99f, noseHeight = 0.56f, hoodFrontHeight = 0.66f, cowlX = 0.33f, cowlHeight = 0.92f,
                    roofFrontX = 0.46f, roofRearX = 0.58f, deckX = 0.9f, deckHeight = 0.97f, tailHeight = 0.92f,
                    beltHeight = 0.9f, rockerHeight = 0.16f, roofWidth = 0.72f, noseTaper = 0.78f, tailTaper = 0.88f,
                    wingHeight = 1.27f, wingX = 0.92f, wingChord = 0.33f, exhaustLayout = 1
                },
                paints = new[]
                {
                    new PaintOption("Shark Blue", "#1C78D4", 0.1f, 0.9f),
                    new PaintOption("Python Green", "#4BA845", 0.1f, 0.9f),
                    new PaintOption("Guards Red", "#C01218", 0.05f, 0.9f),
                    new PaintOption("GT Silver Metallic", "#A9AAAB", 0.85f, 0.88f),
                    new PaintOption("Carrara White Metallic", "#E8E8E4", 0.4f, 0.9f),
                    new PaintOption("Jet Black Metallic", "#101114", 0.6f, 0.9f),
                },
                brakeCaliperColor = new Color(0.75f, 0.05f, 0.05f), rimStyle = 3, rimColor = new Color(0.16f, 0.16f, 0.17f)
            };
        }

        static CarSpec HuracanEvo()
        {
            return new CarSpec
            {
                id = "lamborghini_huracan_evo",
                make = "Lamborghini", model = "Huracán EVO", generation = "LB724", year = 2019,
                description = "Mid-engined V10 supercar with all-wheel drive, rear-wheel steering and predictive torque vectoring. 8,500 rpm of naturally aspirated noise.",
                engineName = "5.2 L naturally aspirated V10",
                cylinders = 10, displacementL = 5.204f, forcedInduction = false,
                peakPowerKW = 470f, peakPowerRPM = 8000f,
                peakTorqueNm = 600f, peakTorqueRPMLow = 6500f, peakTorqueRPMHigh = 6500f,
                idleRPM = 1000f, redlineRPM = 8500f, revLimitRPM = 8500f, engineInertia = 0.15f, soundCharacter = 3,
                transmission = TransmissionType.DualClutch, transmissionName = "7-speed LDF dual-clutch",
                // Gear ratios are not officially published; these approximate the LDF gearbox.
                gearRatios = new[] { 3.13f, 2.20f, 1.68f, 1.35f, 1.12f, 0.96f, 0.81f },
                reverseRatio = 2.9f, finalDrive = 4.0f, shiftTime = 0.08f,
                drivetrain = Drivetrain.AWD, frontTorqueShare = 0.3f, limitedSlip = 0.45f,
                massKg = 1572f, frontWeight = 0.43f,
                lengthM = 4.520f, widthM = 1.933f, heightM = 1.165f, wheelbaseM = 2.620f, trackFrontM = 1.668f, trackRearM = 1.620f,
                tyreFront = "245/30 R20", tyreRear = "305/30 R20", tyreGrip = 1.12f,
                maxSteerAngle = 32f, suspensionFrequency = 2.2f, suspensionTravel = 0.11f, cgHeight = 0.42f,
                dragCoefficient = 0.36f /* est. */, frontalArea = 1.95f, downforceCoefficient = 0.6f /* est. */,
                zeroTo100s = 2.9f, topSpeedKmh = 325f, speedLimiterKmh = 0f,
                body = new BodyProfile
                {
                    frontOverhang = 1.04f, noseHeight = 0.42f, hoodFrontHeight = 0.52f, cowlX = 0.31f, cowlHeight = 0.8f,
                    roofFrontX = 0.47f, roofRearX = 0.55f, deckX = 0.82f, deckHeight = 0.98f, tailHeight = 0.95f,
                    beltHeight = 0.84f, rockerHeight = 0.13f, roofWidth = 0.66f, noseTaper = 0.74f, tailTaper = 0.92f,
                    ducktail = 0.04f, sideIntakes = true, exhaustLayout = 1
                },
                paints = new[]
                {
                    new PaintOption("Verde Mantis", "#7AC142", 0.7f, 0.92f),
                    new PaintOption("Arancio Borealis", "#E2601B", 0.6f, 0.92f),
                    new PaintOption("Giallo Inti", "#F4C300", 0.4f, 0.92f),
                    new PaintOption("Blu Le Mans", "#16378A", 0.6f, 0.92f),
                    new PaintOption("Bianco Monocerus", "#EDEDEA", 0.05f, 0.9f),
                    new PaintOption("Nero Noctis", "#0B0B0C", 0.1f, 0.92f),
                },
                brakeCaliperColor = new Color(0.85f, 0.62f, 0.05f), rimStyle = 2, rimColor = new Color(0.2f, 0.2f, 0.21f)
            };
        }

        // ------------------------------------------------------------------ generic traffic vehicles

        public struct TrafficModel
        {
            public string name;
            public float length, width, height, wheelbase;
            public string tyre;
            public BodyProfile body;
        }

        public static readonly TrafficModel[] TrafficModels =
        {
            new TrafficModel
            {
                name = "Sedan", length = 4.88f, width = 1.84f, height = 1.45f, wheelbase = 2.82f, tyre = "235/45 R18",
                body = new BodyProfile { frontOverhang = 0.95f, noseHeight = 0.66f, hoodFrontHeight = 0.82f, cowlX = 0.33f, cowlHeight = 1.0f, roofFrontX = 0.45f, roofRearX = 0.67f, deckX = 0.82f, deckHeight = 1.05f, tailHeight = 1.0f, beltHeight = 1.0f, rockerHeight = 0.2f, roofWidth = 0.78f, noseTaper = 0.86f, tailTaper = 0.9f }
            },
            new TrafficModel
            {
                name = "Hatchback", length = 4.28f, width = 1.79f, height = 1.47f, wheelbase = 2.63f, tyre = "205/55 R16",
                body = new BodyProfile { frontOverhang = 0.88f, noseHeight = 0.66f, hoodFrontHeight = 0.84f, cowlX = 0.3f, cowlHeight = 1.0f, roofFrontX = 0.45f, roofRearX = 0.86f, deckX = 0.97f, deckHeight = 1.05f, tailHeight = 1.0f, beltHeight = 1.0f, rockerHeight = 0.2f, roofWidth = 0.8f, noseTaper = 0.86f, tailTaper = 0.92f, hatchback = true }
            },
            new TrafficModel
            {
                name = "SUV", length = 4.75f, width = 1.92f, height = 1.72f, wheelbase = 2.85f, tyre = "255/55 R19",
                body = new BodyProfile { frontOverhang = 0.92f, noseHeight = 0.86f, hoodFrontHeight = 1.0f, cowlX = 0.32f, cowlHeight = 1.18f, roofFrontX = 0.44f, roofRearX = 0.88f, deckX = 0.97f, deckHeight = 1.25f, tailHeight = 1.15f, beltHeight = 1.18f, rockerHeight = 0.3f, roofWidth = 0.82f, noseTaper = 0.88f, tailTaper = 0.94f, hatchback = true }
            },
            new TrafficModel
            {
                name = "Van", length = 5.15f, width = 2.0f, height = 1.95f, wheelbase = 3.2f, tyre = "235/65 R16",
                body = new BodyProfile { frontOverhang = 0.95f, noseHeight = 0.8f, hoodFrontHeight = 1.0f, cowlX = 0.16f, cowlHeight = 1.15f, roofFrontX = 0.3f, roofRearX = 0.97f, deckX = 0.99f, deckHeight = 1.4f, tailHeight = 1.3f, beltHeight = 1.15f, rockerHeight = 0.3f, roofWidth = 0.9f, noseTaper = 0.9f, tailTaper = 0.97f, hatchback = true }
            },
        };

        public static readonly Color[] TrafficColors =
        {
            new Color(0.85f, 0.85f, 0.84f), new Color(0.05f, 0.05f, 0.06f), new Color(0.45f, 0.46f, 0.48f), new Color(0.65f, 0.66f, 0.67f),
            new Color(0.12f, 0.18f, 0.35f), new Color(0.45f, 0.06f, 0.06f), new Color(0.2f, 0.22f, 0.2f), new Color(0.75f, 0.73f, 0.68f),
            new Color(0.9f, 0.72f, 0.1f) /* taxi */
        };
    }
}
