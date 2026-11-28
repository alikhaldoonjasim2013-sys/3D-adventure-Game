using System.Collections.Generic;
using UnityEngine;

namespace RealisticDriving
{
    /// <summary>
    /// Real production cars. Power, torque, gear ratios, final drive, mass and dimensions are taken
    /// from manufacturer technical data. Values marked "est." are not published by the manufacturer
    /// (CG height, suspension frequencies, frontal area, some drag coefficients) and are engineering
    /// estimates typical for the car class.
    /// </summary>
    public static class CarDatabase
    {
        static List<CarSpec> _all;

        public static IReadOnlyList<CarSpec> All
        {
            get
            {
                if (_all == null) _all = Build();
                return _all;
            }
        }

        public static CarSpec Get(string id)
        {
            foreach (var c in All) if (c.id == id) return c;
            return All[0];
        }

        public static int IndexOf(string id)
        {
            for (int i = 0; i < All.Count; i++) if (All[i].id == id) return i;
            return 0;
        }

        static List<CarSpec> Build()
        {
            return new List<CarSpec>
            {
                Porsche911(), Supra(), M3(), CivicTypeR(), Mustang(), GTR(), Huracan(), G63(), GolfGTI(), MX5()
            };
        }

        static CarSpec Porsche911()
        {
            return new CarSpec
            {
                id = "porsche_911_carrera_s_992",
                make = "Porsche", model = "911 Carrera S", generation = "992", year = 2020, bodyType = "2-door coupé",
                summary = "Rear-engined twin-turbo flat-six with 8-speed PDK. The benchmark everyday sports car.",
                engineDescription = "3.0 L twin-turbo flat-six", engineLayout = EngineLayout.Rear,
                soundType = EngineSoundType.FlatSix, cylinders = 6, displacementL = 2.981f,
                maxPowerKW = 331f, powerRpmStart = 6500f, powerRpmEnd = 6500f,
                maxTorqueNm = 530f, torqueRpmStart = 2300f, torqueRpmEnd = 5000f,
                idleRpm = 800f, redlineRpm = 7400f, limiterRpm = 7500f, turbo = true, turboSpoolTime = 0.32f, engineInertia = 0.15f,
                transmission = TransmissionType.DualClutch, transmissionDescription = "8-speed PDK dual-clutch",
                gearRatios = new[] { 4.89f, 3.17f, 2.15f, 1.56f, 1.18f, 0.94f, 0.76f, 0.61f },
                reverseRatio = 4.0f, finalDrive = 3.39f * 0.92f, shiftTime = 0.08f, drivetrainEfficiency = 0.89f,
                drive = DriveType.RWD, diffLock = 0.35f,
                curbWeightKg = 1515f, frontWeightFraction = 0.38f, cgHeight = 0.46f,
                lengthM = 4.519f, widthM = 1.852f, heightM = 1.300f, wheelbaseM = 2.450f, trackFrontM = 1.589f, trackRearM = 1.557f,
                tireFront = new TireSize(245, 35, 20), tireRear = new TireSize(305, 30, 21),
                tireGrip = 1.13f, tirePeakSlipAngleDeg = 6.0f, turningCircleM = 11.2f, steeringRatio = 13.8f,
                suspensionFreqFront = 2.0f, suspensionFreqRear = 2.2f, antiRollFront = 1.1f, antiRollRear = 0.7f,
                dragCoefficient = 0.29f, frontalAreaM2 = 2.05f, liftCoefficientFront = -0.02f, liftCoefficientRear = -0.05f,
                zeroTo100s = 3.7f, topSpeedKmh = 308f, zeroTo100Note = "3.5 s with Sport Chrono",
                paints = new[]
                {
                    new PaintOption("Guards Red", 0.80f, 0.04f, 0.04f),
                    new PaintOption("GT Silver Metallic", 0.62f, 0.63f, 0.64f, 0.9f),
                    new PaintOption("Gentian Blue Metallic", 0.06f, 0.13f, 0.34f, 0.85f),
                    new PaintOption("Racing Yellow", 0.98f, 0.76f, 0.02f),
                    new PaintOption("Python Green", 0.22f, 0.62f, 0.18f),
                    new PaintOption("Carrara White Metallic", 0.88f, 0.88f, 0.86f, 0.5f),
                    new PaintOption("Jet Black Metallic", 0.03f, 0.03f, 0.035f, 0.8f),
                },
                design = new BodyDesign
                {
                    style = BodyStyle.Fastback, frontOverhang = 1.00f, groundClearance = 0.12f,
                    noseY = 0.50f, bumperBottom = 0.19f, hoodFrontY = 0.64f, cowl = 0.355f, cowlY = 0.90f,
                    roofFront = 0.47f, roofRear = 0.63f, deck = 0.86f, deckY = 0.97f, tailY = 0.94f, tailBottom = 0.33f,
                    frontFlat = 0.30f, frontRound = 0.75f, rearFlat = 0.55f, rearRound = 0.45f, planExponent = 2.3f,
                    frontFenderRise = 0.08f, rearFenderRise = 0.06f, rearHaunch = 0.035f,
                    cabinTop = 0.70f, sideTuck = 0.06f, shoulderRound = 0.16f, crown = 0.02f,
                    sideGlassStart = 0.40f, sideGlassEnd = 0.68f,
                    headlights = HeadlightStyle.Oval, taillights = TaillightStyle.FullWidthBar,
                    grille = GrilleStyle.None, spoiler = SpoilerStyle.ActiveLip, engineLouvers = true,
                    rims = RimStyle.SplitSpokes, spokeCount = 5, rimColor = new Color(0.55f, 0.56f, 0.58f),
                    caliperColor = new Color(0.78f, 0.05f, 0.05f), exhaustCount = 4,
                    headlightY = 0.66f, taillightY = 0.90f,
                },
            };
        }

        static CarSpec Supra()
        {
            return new CarSpec
            {
                id = "toyota_gr_supra_30_a90",
                make = "Toyota", model = "GR Supra 3.0", generation = "A90", year = 2019, bodyType = "2-door coupé",
                summary = "Front-mid-engined turbo straight-six with a 50:50 weight split and ZF 8-speed automatic.",
                engineDescription = "3.0 L turbo inline-six (B58)", engineLayout = EngineLayout.Front,
                soundType = EngineSoundType.Inline6, cylinders = 6, displacementL = 2.998f,
                maxPowerKW = 250f, powerRpmStart = 5000f, powerRpmEnd = 6500f,
                maxTorqueNm = 500f, torqueRpmStart = 1600f, torqueRpmEnd = 4500f,
                idleRpm = 700f, redlineRpm = 6800f, limiterRpm = 7000f, turbo = true, turboSpoolTime = 0.38f, engineInertia = 0.18f,
                transmission = TransmissionType.Automatic, transmissionDescription = "8-speed ZF automatic",
                gearRatios = new[] { 5.250f, 3.360f, 2.172f, 1.720f, 1.316f, 1.000f, 0.822f, 0.640f },
                reverseRatio = 4.2f, finalDrive = 3.15f, shiftTime = 0.13f, drivetrainEfficiency = 0.87f,
                drive = DriveType.RWD, diffLock = 0.4f,
                curbWeightKg = 1495f, frontWeightFraction = 0.50f, cgHeight = 0.47f,
                lengthM = 4.379f, widthM = 1.854f, heightM = 1.292f, wheelbaseM = 2.470f, trackFrontM = 1.594f, trackRearM = 1.589f,
                tireFront = new TireSize(255, 35, 19), tireRear = new TireSize(275, 35, 19),
                tireGrip = 1.12f, turningCircleM = 10.4f, steeringRatio = 15f,
                suspensionFreqFront = 1.8f, suspensionFreqRear = 2.0f,
                dragCoefficient = 0.31f, frontalAreaM2 = 2.03f, liftCoefficientRear = -0.03f,
                zeroTo100s = 4.3f, topSpeedKmh = 250f, topSpeedLimited = true,
                paints = new[]
                {
                    new PaintOption("Renaissance Red 2.0", 0.76f, 0.05f, 0.05f),
                    new PaintOption("Nitro Yellow", 0.96f, 0.84f, 0.06f),
                    new PaintOption("Downshift Blue", 0.10f, 0.35f, 0.76f, 0.7f),
                    new PaintOption("Absolute Zero", 0.92f, 0.92f, 0.90f),
                    new PaintOption("Phantom Matte Gray", 0.32f, 0.33f, 0.34f, 0.3f, true),
                    new PaintOption("Tungsten Silver", 0.60f, 0.60f, 0.62f, 0.9f),
                    new PaintOption("Nocturnal Black", 0.03f, 0.03f, 0.03f, 0.6f),
                },
                design = new BodyDesign
                {
                    style = BodyStyle.Fastback, frontOverhang = 0.98f, groundClearance = 0.12f,
                    noseY = 0.48f, bumperBottom = 0.16f, hoodFrontY = 0.68f, cowl = 0.47f, cowlY = 0.96f,
                    roofFront = 0.58f, roofRear = 0.70f, deck = 0.87f, deckY = 0.98f, tailY = 1.0f, tailBottom = 0.31f,
                    frontFlat = 0.22f, frontRound = 0.8f, rearFlat = 0.5f, rearRound = 0.45f, planExponent = 2.2f,
                    frontFenderRise = 0.05f, rearFenderRise = 0.08f, rearHaunch = 0.035f,
                    cabinTop = 0.66f, sideTuck = 0.07f, shoulderRound = 0.15f, crown = 0.03f,
                    sideGlassStart = 0.51f, sideGlassEnd = 0.76f,
                    headlights = HeadlightStyle.Slim, taillights = TaillightStyle.Slim,
                    grille = GrilleStyle.Wide, spoiler = SpoilerStyle.Ducktail, hoodVents = true,
                    rims = RimStyle.SplitSpokes, spokeCount = 5, rimColor = new Color(0.30f, 0.31f, 0.33f),
                    caliperColor = new Color(0.78f, 0.06f, 0.05f), exhaustCount = 2,
                },
            };
        }

        static CarSpec M3()
        {
            return new CarSpec
            {
                id = "bmw_m3_competition_g80",
                make = "BMW", model = "M3 Competition", generation = "G80", year = 2021, bodyType = "4-door sedan",
                summary = "High-revving twin-turbo S58 straight-six in a four-door sedan with Active M Differential.",
                engineDescription = "3.0 L twin-turbo inline-six (S58)", engineLayout = EngineLayout.Front,
                soundType = EngineSoundType.Inline6, cylinders = 6, displacementL = 2.993f,
                maxPowerKW = 375f, powerRpmStart = 6250f, powerRpmEnd = 6250f,
                maxTorqueNm = 650f, torqueRpmStart = 2750f, torqueRpmEnd = 5500f,
                idleRpm = 750f, redlineRpm = 7000f, limiterRpm = 7200f, turbo = true, turboSpoolTime = 0.33f, engineInertia = 0.18f,
                transmission = TransmissionType.Automatic, transmissionDescription = "8-speed M Steptronic",
                gearRatios = new[] { 5.00f, 3.20f, 2.14f, 1.72f, 1.31f, 1.00f, 0.82f, 0.64f },
                reverseRatio = 3.48f, finalDrive = 3.15f, shiftTime = 0.11f, drivetrainEfficiency = 0.87f,
                drive = DriveType.RWD, diffLock = 0.5f,
                curbWeightKg = 1730f, frontWeightFraction = 0.52f, cgHeight = 0.52f,
                lengthM = 4.794f, widthM = 1.903f, heightM = 1.433f, wheelbaseM = 2.857f, trackFrontM = 1.617f, trackRearM = 1.604f,
                tireFront = new TireSize(275, 35, 19), tireRear = new TireSize(285, 30, 20),
                tireGrip = 1.12f, turningCircleM = 12.2f, steeringRatio = 14.5f,
                suspensionFreqFront = 1.75f, suspensionFreqRear = 1.95f,
                dragCoefficient = 0.34f, frontalAreaM2 = 2.32f, liftCoefficientRear = -0.02f,
                zeroTo100s = 3.9f, topSpeedKmh = 250f, topSpeedLimited = true, zeroTo100Note = "290 km/h with M Driver's Package",
                paints = new[]
                {
                    new PaintOption("Isle of Man Green Metallic", 0.0f, 0.33f, 0.21f, 0.85f),
                    new PaintOption("São Paulo Yellow", 0.95f, 0.80f, 0.06f),
                    new PaintOption("Brooklyn Grey Metallic", 0.45f, 0.47f, 0.49f, 0.7f),
                    new PaintOption("Toronto Red Metallic", 0.55f, 0.04f, 0.06f, 0.8f),
                    new PaintOption("Portimao Blue Metallic", 0.05f, 0.25f, 0.66f, 0.85f),
                    new PaintOption("Alpine White", 0.93f, 0.93f, 0.92f),
                    new PaintOption("Black Sapphire Metallic", 0.02f, 0.02f, 0.025f, 0.8f),
                },
                design = new BodyDesign
                {
                    style = BodyStyle.Sedan, frontOverhang = 0.86f, groundClearance = 0.12f,
                    noseY = 0.60f, bumperBottom = 0.16f, hoodFrontY = 0.76f, cowl = 0.33f, cowlY = 0.99f,
                    roofFront = 0.45f, roofRear = 0.67f, deck = 0.83f, deckY = 1.06f, tailY = 1.05f, tailBottom = 0.34f,
                    frontFlat = 0.45f, frontRound = 0.55f, rearFlat = 0.62f, rearRound = 0.4f, planExponent = 2.6f,
                    frontFenderRise = 0.02f, rearFenderRise = 0.03f, frontHaunch = 0.015f, rearHaunch = 0.025f,
                    cabinTop = 0.76f, sideTuck = 0.05f, shoulderRound = 0.10f, crown = 0.03f,
                    sideGlassStart = 0.36f, sideGlassEnd = 0.76f, bPillar = 0.555f, doors = 4,
                    headlights = HeadlightStyle.Slim, taillights = TaillightStyle.Slim,
                    grille = GrilleStyle.Kidney, spoiler = SpoilerStyle.None, hoodVents = true,
                    rims = RimStyle.YSpokes, spokeCount = 5, rimColor = new Color(0.12f, 0.12f, 0.13f), rimMetallic = 0.6f,
                    caliperColor = new Color(0.05f, 0.25f, 0.70f), exhaustCount = 4,
                },
            };
        }

        static CarSpec CivicTypeR()
        {
            return new CarSpec
            {
                id = "honda_civic_type_r_fl5",
                make = "Honda", model = "Civic Type R", generation = "FL5", year = 2023, bodyType = "5-door hatchback",
                summary = "Turbo VTEC four-cylinder, six-speed manual and a helical LSD. Front-drive lap-record holder.",
                engineDescription = "2.0 L turbo inline-four (K20C1)", engineLayout = EngineLayout.Front,
                soundType = EngineSoundType.Inline4, cylinders = 4, displacementL = 1.996f,
                maxPowerKW = 242f, powerRpmStart = 6500f, powerRpmEnd = 6500f,
                maxTorqueNm = 420f, torqueRpmStart = 2600f, torqueRpmEnd = 4000f,
                idleRpm = 800f, redlineRpm = 7000f, limiterRpm = 7100f, turbo = true, turboSpoolTime = 0.45f, engineInertia = 0.12f,
                transmission = TransmissionType.Manual, transmissionDescription = "6-speed manual (rev-matching)",
                gearRatios = new[] { 3.625f, 2.115f, 1.529f, 1.125f, 0.911f, 0.734f },
                reverseRatio = 3.4f, finalDrive = 3.842f, shiftTime = 0.32f, drivetrainEfficiency = 0.90f,
                drive = DriveType.FWD, diffLock = 0.35f,
                curbWeightKg = 1429f, frontWeightFraction = 0.62f, cgHeight = 0.53f,
                lengthM = 4.594f, widthM = 1.890f, heightM = 1.407f, wheelbaseM = 2.735f, trackFrontM = 1.625f, trackRearM = 1.615f,
                tireFront = new TireSize(265, 30, 19), tireRear = new TireSize(265, 30, 19),
                tireGrip = 1.12f, turningCircleM = 12.4f, steeringRatio = 13f,
                suspensionFreqFront = 1.9f, suspensionFreqRear = 2.1f, antiRollFront = 0.8f, antiRollRear = 0.9f,
                dragCoefficient = 0.33f, frontalAreaM2 = 2.26f, liftCoefficientFront = -0.02f, liftCoefficientRear = -0.04f,
                zeroTo100s = 5.4f, topSpeedKmh = 275f,
                paints = new[]
                {
                    new PaintOption("Championship White", 0.94f, 0.94f, 0.92f),
                    new PaintOption("Rallye Red", 0.78f, 0.04f, 0.05f),
                    new PaintOption("Boost Blue Pearl", 0.10f, 0.30f, 0.66f, 0.7f),
                    new PaintOption("Sonic Gray Pearl", 0.58f, 0.60f, 0.62f, 0.6f),
                    new PaintOption("Crystal Black Pearl", 0.02f, 0.02f, 0.025f, 0.7f),
                },
                design = new BodyDesign
                {
                    style = BodyStyle.Hatchback, frontOverhang = 0.95f, groundClearance = 0.12f,
                    noseY = 0.58f, bumperBottom = 0.14f, hoodFrontY = 0.77f, cowl = 0.33f, cowlY = 0.99f,
                    roofFront = 0.47f, roofRear = 0.68f, deck = 0.90f, deckY = 1.02f, tailY = 1.02f, tailBottom = 0.33f,
                    frontFlat = 0.42f, frontRound = 0.6f, rearFlat = 0.6f, rearRound = 0.35f, planExponent = 2.5f,
                    frontFenderRise = 0.02f, rearFenderRise = 0.02f, frontHaunch = 0.02f, rearHaunch = 0.02f,
                    cabinTop = 0.74f, sideTuck = 0.05f, shoulderRound = 0.11f, crown = 0.03f,
                    sideGlassStart = 0.37f, sideGlassEnd = 0.80f, bPillar = 0.57f, doors = 4,
                    headlights = HeadlightStyle.Slim, taillights = TaillightStyle.Slim,
                    grille = GrilleStyle.Honeycomb, spoiler = SpoilerStyle.BigWing, hoodVents = true,
                    rims = RimStyle.Mesh, spokeCount = 10, rimColor = new Color(0.07f, 0.07f, 0.075f), rimMetallic = 0.3f,
                    caliperColor = new Color(0.80f, 0.06f, 0.05f), exhaustCount = 3, exhaustCentral = true,
                },
            };
        }

        static CarSpec Mustang()
        {
            return new CarSpec
            {
                id = "ford_mustang_gt_s650",
                make = "Ford", model = "Mustang GT", generation = "S650", year = 2024, bodyType = "2-door fastback",
                summary = "Naturally aspirated 5.0 Coyote V8 with a six-speed manual. American muscle, refined.",
                engineDescription = "5.0 L naturally aspirated V8 (Coyote Gen 4)", engineLayout = EngineLayout.Front,
                soundType = EngineSoundType.V8CrossPlane, cylinders = 8, displacementL = 5.038f,
                maxPowerKW = 358f, powerRpmStart = 7150f, powerRpmEnd = 7150f,
                maxTorqueNm = 563f, torqueRpmStart = 4900f, torqueRpmEnd = 4900f,
                idleRpm = 700f, redlineRpm = 7400f, limiterRpm = 7500f, turbo = false, engineInertia = 0.22f,
                transmission = TransmissionType.Manual, transmissionDescription = "6-speed manual (Getrag MT82-D4)",
                gearRatios = new[] { 3.237f, 2.104f, 1.422f, 1.000f, 0.814f, 0.622f },
                reverseRatio = 3.2f, finalDrive = 3.55f, shiftTime = 0.35f, drivetrainEfficiency = 0.88f,
                drive = DriveType.RWD, diffLock = 0.4f,
                curbWeightKg = 1697f, frontWeightFraction = 0.53f, cgHeight = 0.54f,
                lengthM = 4.823f, widthM = 1.916f, heightM = 1.413f, wheelbaseM = 2.720f, trackFrontM = 1.585f, trackRearM = 1.645f,
                tireFront = new TireSize(255, 40, 19), tireRear = new TireSize(275, 40, 19),
                tireGrip = 1.08f, turningCircleM = 11.7f, steeringRatio = 15.5f,
                suspensionFreqFront = 1.6f, suspensionFreqRear = 1.8f,
                dragCoefficient = 0.38f, frontalAreaM2 = 2.30f,
                zeroTo100s = 4.6f, topSpeedKmh = 250f, topSpeedLimited = true, zeroTo100Note = "Independent test figure; Ford does not publish one",
                paints = new[]
                {
                    new PaintOption("Grabber Blue", 0.04f, 0.45f, 0.86f, 0.3f),
                    new PaintOption("Race Red", 0.76f, 0.04f, 0.04f),
                    new PaintOption("Yellow Splash", 0.98f, 0.82f, 0.10f),
                    new PaintOption("Vapor Blue", 0.45f, 0.55f, 0.62f, 0.7f),
                    new PaintOption("Eruption Green", 0.10f, 0.38f, 0.20f, 0.8f),
                    new PaintOption("Oxford White", 0.93f, 0.93f, 0.91f),
                    new PaintOption("Shadow Black", 0.025f, 0.025f, 0.03f),
                },
                design = new BodyDesign
                {
                    style = BodyStyle.Fastback, frontOverhang = 0.93f, groundClearance = 0.13f,
                    noseY = 0.70f, bumperBottom = 0.17f, hoodFrontY = 0.84f, cowl = 0.42f, cowlY = 1.02f,
                    roofFront = 0.53f, roofRear = 0.65f, deck = 0.86f, deckY = 1.04f, tailY = 1.04f, tailBottom = 0.37f,
                    frontFlat = 0.55f, frontRound = 0.6f, rearFlat = 0.65f, rearRound = 0.4f, planExponent = 2.8f,
                    frontFenderRise = 0.03f, rearFenderRise = 0.05f, rearHaunch = 0.035f,
                    cabinTop = 0.70f, sideTuck = 0.05f, shoulderRound = 0.10f, crown = 0.025f,
                    sideGlassStart = 0.45f, sideGlassEnd = 0.73f,
                    headlights = HeadlightStyle.Slim, taillights = TaillightStyle.TriBar,
                    grille = GrilleStyle.Trapezoid, spoiler = SpoilerStyle.RoofLip, hoodVents = true,
                    rims = RimStyle.SplitSpokes, spokeCount = 5, rimColor = new Color(0.20f, 0.20f, 0.22f),
                    caliperColor = new Color(0.78f, 0.06f, 0.05f), exhaustCount = 4,
                },
            };
        }

        static CarSpec GTR()
        {
            return new CarSpec
            {
                id = "nissan_gtr_r35",
                make = "Nissan", model = "GT-R", generation = "R35 (MY17)", year = 2017, bodyType = "2-door coupé",
                summary = "Hand-built twin-turbo V6, rear transaxle dual-clutch and ATTESA E-TS all-wheel drive.",
                engineDescription = "3.8 L twin-turbo V6 (VR38DETT)", engineLayout = EngineLayout.Front,
                soundType = EngineSoundType.V6, cylinders = 6, displacementL = 3.799f,
                maxPowerKW = 419f, powerRpmStart = 6800f, powerRpmEnd = 6800f,
                maxTorqueNm = 633f, torqueRpmStart = 3300f, torqueRpmEnd = 5800f,
                idleRpm = 800f, redlineRpm = 7000f, limiterRpm = 7100f, turbo = true, turboSpoolTime = 0.45f, engineInertia = 0.18f,
                transmission = TransmissionType.DualClutch, transmissionDescription = "6-speed GR6 dual-clutch",
                gearRatios = new[] { 4.056f, 2.301f, 1.595f, 1.248f, 1.001f, 0.796f },
                reverseRatio = 3.383f, finalDrive = 3.700f, shiftTime = 0.12f, drivetrainEfficiency = 0.85f,
                drive = DriveType.AWD, awdFrontShare = 0.02f, awdMaxFrontShare = 0.5f, awdVariable = true, diffLock = 0.4f,
                curbWeightKg = 1752f, frontWeightFraction = 0.54f, cgHeight = 0.50f,
                lengthM = 4.710f, widthM = 1.895f, heightM = 1.370f, wheelbaseM = 2.780f, trackFrontM = 1.590f, trackRearM = 1.600f,
                tireFront = new TireSize(255, 40, 20), tireRear = new TireSize(285, 35, 20),
                tireGrip = 1.10f, turningCircleM = 11.0f, steeringRatio = 15f,
                suspensionFreqFront = 2.0f, suspensionFreqRear = 2.2f,
                dragCoefficient = 0.26f, frontalAreaM2 = 2.21f, liftCoefficientFront = -0.03f, liftCoefficientRear = -0.05f,
                zeroTo100s = 2.8f, topSpeedKmh = 315f,
                paints = new[]
                {
                    new PaintOption("Katsura Orange", 0.88f, 0.40f, 0.05f, 0.7f),
                    new PaintOption("Bayside Blue", 0.05f, 0.30f, 0.76f, 0.4f),
                    new PaintOption("Solid Red", 0.75f, 0.04f, 0.04f),
                    new PaintOption("Pearl White TriCoat", 0.92f, 0.92f, 0.90f, 0.4f),
                    new PaintOption("Gun Metallic", 0.28f, 0.29f, 0.31f, 0.9f),
                    new PaintOption("Meteor Flake Black Pearl", 0.02f, 0.02f, 0.03f, 0.8f),
                },
                design = new BodyDesign
                {
                    style = BodyStyle.Coupe, frontOverhang = 0.98f, groundClearance = 0.12f,
                    noseY = 0.60f, bumperBottom = 0.15f, hoodFrontY = 0.77f, cowl = 0.37f, cowlY = 0.99f,
                    roofFront = 0.49f, roofRear = 0.64f, deck = 0.84f, deckY = 1.06f, tailY = 1.07f, tailBottom = 0.37f,
                    frontFlat = 0.40f, frontRound = 0.6f, rearFlat = 0.65f, rearRound = 0.35f, planExponent = 2.8f,
                    frontFenderRise = 0.03f, rearFenderRise = 0.04f, frontHaunch = 0.01f, rearHaunch = 0.02f,
                    cabinTop = 0.73f, sideTuck = 0.05f, shoulderRound = 0.09f, crown = 0.03f,
                    sideGlassStart = 0.40f, sideGlassEnd = 0.72f,
                    headlights = HeadlightStyle.Slim, taillights = TaillightStyle.QuadRound,
                    grille = GrilleStyle.Wide, spoiler = SpoilerStyle.PedestalWing, hoodVents = true,
                    rims = RimStyle.SplitSpokes, spokeCount = 6, rimColor = new Color(0.22f, 0.22f, 0.24f),
                    caliperColor = new Color(0.20f, 0.20f, 0.22f), exhaustCount = 4,
                },
            };
        }

        static CarSpec Huracan()
        {
            return new CarSpec
            {
                id = "lamborghini_huracan_evo",
                make = "Lamborghini", model = "Huracán EVO", generation = "LB724", year = 2019, bodyType = "2-door coupé",
                summary = "Mid-mounted naturally aspirated V10 screaming to 8,500 rpm, with Haldex all-wheel drive.",
                engineDescription = "5.2 L naturally aspirated V10", engineLayout = EngineLayout.Mid,
                soundType = EngineSoundType.V10, cylinders = 10, displacementL = 5.204f,
                maxPowerKW = 470f, powerRpmStart = 8000f, powerRpmEnd = 8000f,
                maxTorqueNm = 600f, torqueRpmStart = 6500f, torqueRpmEnd = 6500f,
                idleRpm = 1000f, redlineRpm = 8400f, limiterRpm = 8500f, turbo = false, engineInertia = 0.17f,
                transmission = TransmissionType.DualClutch, transmissionDescription = "7-speed LDF dual-clutch",
                // Lamborghini publishes overall (total) ratios including the final drive.
                gearRatios = new[] { 15.332f, 10.193f, 7.713f, 6.086f, 4.789f, 3.842f, 3.312f },
                reverseRatio = 12.952f, finalDrive = 1.0f, shiftTime = 0.08f, drivetrainEfficiency = 0.85f,
                drive = DriveType.AWD, awdFrontShare = 0.15f, awdMaxFrontShare = 0.5f, awdVariable = true, diffLock = 0.35f,
                curbWeightKg = 1520f, frontWeightFraction = 0.43f, cgHeight = 0.43f,
                lengthM = 4.520f, widthM = 1.933f, heightM = 1.165f, wheelbaseM = 2.620f, trackFrontM = 1.668f, trackRearM = 1.620f,
                tireFront = new TireSize(245, 30, 20), tireRear = new TireSize(305, 30, 20),
                tireGrip = 1.16f, tirePeakSlipAngleDeg = 5.8f, turningCircleM = 11.5f, steeringRatio = 13f,
                suspensionFreqFront = 2.2f, suspensionFreqRear = 2.4f,
                dragCoefficient = 0.38f, frontalAreaM2 = 1.92f, liftCoefficientFront = -0.07f, liftCoefficientRear = -0.13f,
                zeroTo100s = 2.9f, topSpeedKmh = 325f, zeroTo100Note = "Kerb weight estimated from 1,422 kg dry weight",
                paints = new[]
                {
                    new PaintOption("Verde Mantis", 0.36f, 0.80f, 0.10f, 0.4f),
                    new PaintOption("Arancio Borealis", 0.95f, 0.42f, 0.02f, 0.4f),
                    new PaintOption("Giallo Inti", 0.98f, 0.75f, 0.0f, 0.3f),
                    new PaintOption("Blu Le Mans", 0.05f, 0.18f, 0.56f, 0.6f),
                    new PaintOption("Grigio Telesto", 0.45f, 0.46f, 0.47f, 0.2f, true),
                    new PaintOption("Bianco Monocerus", 0.93f, 0.93f, 0.92f),
                    new PaintOption("Nero Noctis", 0.02f, 0.02f, 0.02f),
                },
                design = new BodyDesign
                {
                    style = BodyStyle.MidEngine, frontOverhang = 1.00f, groundClearance = 0.11f,
                    noseY = 0.40f, bumperBottom = 0.12f, hoodFrontY = 0.52f, cowl = 0.30f, cowlY = 0.80f,
                    roofFront = 0.45f, roofRear = 0.57f, deck = 0.86f, deckY = 0.99f, tailY = 0.98f, tailBottom = 0.36f,
                    frontFlat = 0.15f, frontRound = 0.95f, rearFlat = 0.7f, rearRound = 0.3f, planExponent = 2.1f,
                    frontFenderRise = 0.06f, rearFenderRise = 0.07f, frontHaunch = 0.01f, rearHaunch = 0.04f,
                    cabinTop = 0.60f, sideTuck = 0.08f, shoulderRound = 0.14f, crown = 0.02f,
                    sideGlassStart = 0.33f, sideGlassEnd = 0.55f, rearWindowIsEngineCover = true,
                    headlights = HeadlightStyle.Slim, taillights = TaillightStyle.YShape,
                    grille = GrilleStyle.None, spoiler = SpoilerStyle.None,
                    rims = RimStyle.YSpokes, spokeCount = 5, rimColor = new Color(0.10f, 0.10f, 0.11f), rimMetallic = 0.7f,
                    caliperColor = new Color(0.08f, 0.08f, 0.09f), exhaustCount = 2, exhaustCentral = true, exhaustHigh = true,
                },
            };
        }

        static CarSpec G63()
        {
            return new CarSpec
            {
                id = "mercedes_amg_g63_w463",
                make = "Mercedes-AMG", model = "G 63", generation = "W463 (2019)", year = 2019, bodyType = "5-door SUV",
                summary = "Biturbo V8 in an off-roader with three locking differentials and a ladder frame.",
                engineDescription = "4.0 L twin-turbo V8 (M177)", engineLayout = EngineLayout.Front,
                soundType = EngineSoundType.V8CrossPlane, cylinders = 8, displacementL = 3.982f,
                maxPowerKW = 430f, powerRpmStart = 6000f, powerRpmEnd = 6000f,
                maxTorqueNm = 850f, torqueRpmStart = 2500f, torqueRpmEnd = 3500f,
                idleRpm = 650f, redlineRpm = 6300f, limiterRpm = 6500f, turbo = true, turboSpoolTime = 0.4f, engineInertia = 0.26f,
                transmission = TransmissionType.Automatic, transmissionDescription = "9-speed AMG SPEEDSHIFT TCT 9G",
                gearRatios = new[] { 5.36f, 3.25f, 2.26f, 1.64f, 1.22f, 1.00f, 0.87f, 0.72f, 0.61f },
                reverseRatio = 4.8f, finalDrive = 3.27f, shiftTime = 0.18f, drivetrainEfficiency = 0.83f,   // final drive est.
                drive = DriveType.AWD, awdFrontShare = 0.40f, awdMaxFrontShare = 0.40f, awdVariable = false, diffLock = 0.2f,
                curbWeightKg = 2560f, frontWeightFraction = 0.52f, cgHeight = 0.78f,
                lengthM = 4.873f, widthM = 1.984f, heightM = 1.966f, wheelbaseM = 2.890f, trackFrontM = 1.654f, trackRearM = 1.654f,
                tireFront = new TireSize(275, 50, 20), tireRear = new TireSize(275, 50, 20),
                tireGrip = 0.98f, tirePeakSlipAngleDeg = 7.5f, tirePeakSlipRatio = 0.12f, turningCircleM = 13.6f, steeringRatio = 15.5f,
                suspensionFreqFront = 1.35f, suspensionFreqRear = 1.45f, antiRollFront = 1.2f, antiRollRear = 0.7f,
                dragCoefficient = 0.54f, frontalAreaM2 = 3.30f,
                zeroTo100s = 4.5f, topSpeedKmh = 220f, topSpeedLimited = true, zeroTo100Note = "240 km/h with AMG Driver's Package",
                paints = new[]
                {
                    new PaintOption("Obsidian Black Metallic", 0.03f, 0.03f, 0.035f, 0.8f),
                    new PaintOption("Polar White", 0.93f, 0.93f, 0.92f),
                    new PaintOption("designo Night Black Magno", 0.045f, 0.045f, 0.05f, 0.2f, true),
                    new PaintOption("Selenite Grey Metallic", 0.38f, 0.39f, 0.40f, 0.8f),
                    new PaintOption("designo Platinum Magno", 0.55f, 0.56f, 0.57f, 0.3f, true),
                    new PaintOption("Emerald Green Metallic", 0.02f, 0.22f, 0.12f, 0.8f),
                },
                design = new BodyDesign
                {
                    style = BodyStyle.BoxySUV, frontOverhang = 0.78f, groundClearance = 0.24f,
                    noseY = 1.00f, bumperBottom = 0.40f, hoodFrontY = 1.17f, cowl = 0.28f, cowlY = 1.31f,
                    roofFront = 0.31f, roofRear = 0.985f, deck = 0.999f, deckY = 1.31f, tailY = 1.31f, tailBottom = 0.52f,
                    frontFlat = 0.86f, frontRound = 0.10f, rearFlat = 0.9f, rearRound = 0.08f, planExponent = 4.0f,
                    frontFenderRise = 0.0f, rearFenderRise = 0.0f, frontHaunch = 0.045f, rearHaunch = 0.045f,
                    cabinTop = 0.92f, sideTuck = 0.02f, shoulderRound = 0.04f, crown = 0.01f,
                    sideGlassStart = 0.33f, sideGlassEnd = 0.95f, bPillar = 0.53f, doors = 4,
                    headlights = HeadlightStyle.Round, taillights = TaillightStyle.Vertical,
                    grille = GrilleStyle.Slats, spoiler = SpoilerStyle.None,
                    rims = RimStyle.SplitSpokes, spokeCount = 7, rimColor = new Color(0.16f, 0.16f, 0.17f),
                    caliperColor = new Color(0.78f, 0.05f, 0.05f), exhaustCount = 4, sideExhaust = true, spareWheel = true,
                    headlightY = 1.04f,
                },
            };
        }

        static CarSpec GolfGTI()
        {
            return new CarSpec
            {
                id = "volkswagen_golf_gti_mk8",
                make = "Volkswagen", model = "Golf GTI", generation = "Mk8", year = 2021, bodyType = "5-door hatchback",
                summary = "The original hot hatch: EA888 turbo four, 7-speed DSG and an electronic front diff lock.",
                engineDescription = "2.0 L turbo inline-four (EA888 evo4)", engineLayout = EngineLayout.Front,
                soundType = EngineSoundType.Inline4, cylinders = 4, displacementL = 1.984f,
                maxPowerKW = 180f, powerRpmStart = 5000f, powerRpmEnd = 6500f,
                maxTorqueNm = 370f, torqueRpmStart = 1600f, torqueRpmEnd = 4300f,
                idleRpm = 750f, redlineRpm = 6700f, limiterRpm = 6800f, turbo = true, turboSpoolTime = 0.45f, engineInertia = 0.12f,
                transmission = TransmissionType.DualClutch, transmissionDescription = "7-speed DSG (DQ381)",
                // Overall ratios: DQ381 gears with its two output-shaft final drives (4.800 / 3.444) combined.
                gearRatios = new[] { 16.32f, 9.47f, 6.09f, 4.44f, 3.38f, 2.60f, 2.19f },
                reverseRatio = 13.4f, finalDrive = 1.0f, shiftTime = 0.10f, drivetrainEfficiency = 0.90f,
                drive = DriveType.FWD, diffLock = 0.3f,
                curbWeightKg = 1430f, frontWeightFraction = 0.62f, cgHeight = 0.55f,
                lengthM = 4.287f, widthM = 1.789f, heightM = 1.457f, wheelbaseM = 2.627f, trackFrontM = 1.534f, trackRearM = 1.514f,
                tireFront = new TireSize(225, 40, 18), tireRear = new TireSize(225, 40, 18),
                tireGrip = 1.02f, tirePeakSlipAngleDeg = 7f, turningCircleM = 10.9f, steeringRatio = 14f,
                suspensionFreqFront = 1.6f, suspensionFreqRear = 1.8f, antiRollFront = 0.9f, antiRollRear = 0.8f,
                dragCoefficient = 0.31f, frontalAreaM2 = 2.21f,
                zeroTo100s = 6.3f, topSpeedKmh = 250f, topSpeedLimited = true,
                paints = new[]
                {
                    new PaintOption("Kings Red Metallic", 0.62f, 0.04f, 0.06f, 0.8f),
                    new PaintOption("Pure White", 0.93f, 0.93f, 0.92f),
                    new PaintOption("Moonstone Grey", 0.45f, 0.46f, 0.47f),
                    new PaintOption("Atlantic Blue Metallic", 0.06f, 0.18f, 0.42f, 0.8f),
                    new PaintOption("Reflex Silver Metallic", 0.62f, 0.63f, 0.64f, 0.9f),
                    new PaintOption("Deep Black Pearl", 0.025f, 0.025f, 0.03f, 0.7f),
                },
                design = new BodyDesign
                {
                    style = BodyStyle.Hatchback, frontOverhang = 0.88f, groundClearance = 0.13f,
                    noseY = 0.60f, bumperBottom = 0.15f, hoodFrontY = 0.80f, cowl = 0.31f, cowlY = 1.01f,
                    roofFront = 0.45f, roofRear = 0.83f, deck = 0.945f, deckY = 1.04f, tailY = 1.03f, tailBottom = 0.36f,
                    frontFlat = 0.45f, frontRound = 0.55f, rearFlat = 0.65f, rearRound = 0.3f, planExponent = 2.6f,
                    frontFenderRise = 0.01f, rearFenderRise = 0.015f,
                    cabinTop = 0.78f, sideTuck = 0.05f, shoulderRound = 0.10f, crown = 0.03f,
                    sideGlassStart = 0.35f, sideGlassEnd = 0.86f, bPillar = 0.585f, doors = 4,
                    headlights = HeadlightStyle.Slim, taillights = TaillightStyle.Slim,
                    grille = GrilleStyle.Honeycomb, spoiler = SpoilerStyle.RoofLip, grilleStripe = true,
                    rims = RimStyle.SplitSpokes, spokeCount = 5, rimColor = new Color(0.50f, 0.51f, 0.53f),
                    caliperColor = new Color(0.78f, 0.05f, 0.05f), exhaustCount = 2,
                },
            };
        }

        static CarSpec MX5()
        {
            return new CarSpec
            {
                id = "mazda_mx5_nd2",
                make = "Mazda", model = "MX-5 2.0", generation = "ND2", year = 2019, bodyType = "2-seat roadster",
                summary = "Lightweight front-mid-engined roadster with a high-revving 2.0 and a limited-slip differential.",
                engineDescription = "2.0 L naturally aspirated inline-four (Skyactiv-G)", engineLayout = EngineLayout.Front,
                soundType = EngineSoundType.Inline4, cylinders = 4, displacementL = 1.998f,
                maxPowerKW = 135f, powerRpmStart = 7000f, powerRpmEnd = 7000f,
                maxTorqueNm = 205f, torqueRpmStart = 4000f, torqueRpmEnd = 4000f,
                idleRpm = 750f, redlineRpm = 7400f, limiterRpm = 7500f, turbo = false, engineInertia = 0.10f,
                transmission = TransmissionType.Manual, transmissionDescription = "6-speed manual",
                gearRatios = new[] { 5.087f, 2.991f, 2.035f, 1.594f, 1.286f, 1.000f },
                reverseRatio = 4.6f, finalDrive = 2.866f, shiftTime = 0.28f, drivetrainEfficiency = 0.90f,
                drive = DriveType.RWD, diffLock = 0.3f,
                curbWeightKg = 1062f, frontWeightFraction = 0.50f, cgHeight = 0.46f,
                lengthM = 3.915f, widthM = 1.735f, heightM = 1.235f, wheelbaseM = 2.310f, trackFrontM = 1.495f, trackRearM = 1.505f,
                tireFront = new TireSize(205, 45, 17), tireRear = new TireSize(205, 45, 17),
                tireGrip = 1.0f, tirePeakSlipAngleDeg = 7f, turningCircleM = 9.4f, steeringRatio = 15f,
                suspensionFreqFront = 1.5f, suspensionFreqRear = 1.6f, antiRollFront = 1.0f, antiRollRear = 0.5f,
                dragCoefficient = 0.38f, frontalAreaM2 = 1.82f,
                zeroTo100s = 6.5f, topSpeedKmh = 219f,
                paints = new[]
                {
                    new PaintOption("Soul Red Crystal Metallic", 0.62f, 0.02f, 0.04f, 0.9f),
                    new PaintOption("Machine Gray Metallic", 0.36f, 0.37f, 0.38f, 0.9f),
                    new PaintOption("Zircon Sand Metallic", 0.60f, 0.55f, 0.45f, 0.7f),
                    new PaintOption("Snowflake White Pearl", 0.92f, 0.92f, 0.90f, 0.3f),
                    new PaintOption("Deep Crystal Blue Mica", 0.05f, 0.12f, 0.30f, 0.8f),
                    new PaintOption("Ceramic Metallic", 0.75f, 0.76f, 0.76f, 0.6f),
                    new PaintOption("Jet Black Mica", 0.025f, 0.025f, 0.03f, 0.6f),
                },
                design = new BodyDesign
                {
                    style = BodyStyle.Roadster, frontOverhang = 0.83f, groundClearance = 0.13f,
                    noseY = 0.53f, bumperBottom = 0.15f, hoodFrontY = 0.66f, cowl = 0.40f, cowlY = 0.86f,
                    roofFront = 0.50f, roofRear = 0.50f, deck = 0.72f, deckY = 0.87f, tailY = 0.90f, tailBottom = 0.33f,
                    convertible = true, cockpitEnd = 0.71f,
                    frontFlat = 0.25f, frontRound = 0.7f, rearFlat = 0.55f, rearRound = 0.4f, planExponent = 2.3f,
                    frontFenderRise = 0.06f, rearFenderRise = 0.05f, rearHaunch = 0.02f,
                    cabinTop = 0.74f, sideTuck = 0.06f, shoulderRound = 0.14f, crown = 0.02f,
                    sideGlassStart = 0.45f, sideGlassEnd = 0.5f,
                    headlights = HeadlightStyle.Slim, taillights = TaillightStyle.Slim,
                    grille = GrilleStyle.Wide, spoiler = SpoilerStyle.None,
                    rims = RimStyle.Spokes, spokeCount = 10, rimColor = new Color(0.25f, 0.26f, 0.28f),
                    caliperColor = new Color(0.78f, 0.06f, 0.05f), exhaustCount = 2,
                },
            };
        }
    }
}
