using UnityEngine;

namespace RealisticDriving
{
    /// <summary>
    /// Analytic description of a car body derived from real dimensions plus BodyDesign styling
    /// parameters. Positions use s = meters measured from the front bumper; heights in meters.
    /// Car-local z = ZFront - s, with z = 0 at the middle of the wheelbase and y = 0 at the ground.
    /// </summary>
    public sealed class BodyProfile
    {
        public readonly CarSpec Spec;
        public readonly BodyDesign D;
        public readonly float L, W, H, ZFront, SFrontAxle, SRearAxle, RearOverhang;
        public readonly float FrontTireR, RearTireR, FrontTireW, RearTireW;
        public readonly float ArchRFront, ArchRRear, ArchHalfFront, ArchHalfRear;
        public readonly float GreenhouseEnd;   // fraction where the greenhouse ends
        public readonly float WindshieldTop;
        const float NoseRound = 0.20f;
        const float TailRound = 0.12f;

        public BodyProfile(CarSpec spec)
        {
            Spec = spec;
            D = spec.design;
            L = spec.BodyLength;
            W = spec.widthM;
            H = spec.heightM;
            ZFront = spec.wheelbaseM * 0.5f + D.frontOverhang;
            SFrontAxle = D.frontOverhang;
            SRearAxle = D.frontOverhang + spec.wheelbaseM;
            RearOverhang = L - SRearAxle;
            FrontTireR = spec.tireFront.Radius; RearTireR = spec.tireRear.Radius;
            FrontTireW = spec.tireFront.Width; RearTireW = spec.tireRear.Width;
            ArchRFront = FrontTireR + 0.035f;
            ArchRRear = RearTireR + 0.035f;
            ArchHalfFront = ArchHalfWidth(ArchRFront, FrontTireR);
            ArchHalfRear = ArchHalfWidth(ArchRRear, RearTireR);
            GreenhouseEnd = D.convertible ? D.roofFront : D.deck;
            WindshieldTop = D.convertible ? H - 0.13f : H - 0.015f;
        }

        float ArchHalfWidth(float archR, float axleY)
        {
            float sill = D.groundClearance + 0.035f;
            float dy = axleY - sill;
            return Mathf.Sqrt(Mathf.Max(0.0001f, archR * archR - dy * dy));
        }

        public float Z(float s) { return ZFront - s; }
        public float F(float s) { return s / L; }

        public bool InCabin(float f)
        {
            float end = D.convertible ? D.cockpitEnd : D.deck;
            return f >= D.cowl - 1e-4f && f <= end + 1e-4f;
        }

        /// <summary>Centreline height of the lower body (hood, belt, deck).</summary>
        public float TopCenter(float f)
        {
            float s = f * L;
            if (f < D.cowl)
            {
                if (s < NoseRound)
                {
                    float t = s / NoseRound;
                    return D.noseY + (D.hoodFrontY - D.noseY) * Mathf.Sin(t * Mathf.PI * 0.5f);
                }
                float th = Mathf.Clamp01((s - NoseRound) / Mathf.Max(0.05f, D.cowl * L - NoseRound));
                return D.hoodFrontY + (D.cowlY - D.hoodFrontY) * (1f - Mathf.Pow(1f - th, 1.7f));
            }
            float deck = D.deck;
            if (f <= deck)
            {
                float t = (f - D.cowl) / Mathf.Max(0.01f, deck - D.cowl);
                return Mathf.Lerp(D.cowlY, D.deckY, t);
            }
            float tailStart = (L - TailRound) / L;
            if (f < tailStart)
            {
                float t = (f - deck) / Mathf.Max(0.01f, tailStart - deck);
                return D.deckY + (D.tailY - D.deckY) * MathUtil.SmoothStep01(t);
            }
            float tt = Mathf.Clamp01((s - (L - TailRound)) / TailRound);
            return D.tailY - 0.07f * (1f - Mathf.Cos(tt * Mathf.PI * 0.5f));
        }

        public float EndFade(float s)
        {
            return MathUtil.SmoothStep01(s / 0.3f) * MathUtil.SmoothStep01((L - s) / 0.3f);
        }

        public float FenderBumps(float s)
        {
            float a = (s - SFrontAxle) / 0.55f, b = (s - SRearAxle) / 0.6f;
            return D.frontFenderRise * Mathf.Exp(-a * a) + D.rearFenderRise * Mathf.Exp(-b * b);
        }

        public float Shoulder(float f)
        {
            float s = f * L;
            return TopCenter(f) - D.crown * EndFade(s) + FenderBumps(s) * EndFade(s);
        }

        public float Floor(float f)
        {
            float s = f * L;
            float front = MathUtil.SmoothStep01(s / Mathf.Max(0.1f, D.frontOverhang * 0.7f));
            float y = Mathf.Lerp(D.bumperBottom, D.groundClearance, front);
            float rear = MathUtil.SmoothStep01((L - s) / Mathf.Max(0.1f, RearOverhang * 0.7f));
            return Mathf.Lerp(D.tailBottom, y, rear);
        }

        public float HalfWidth(float f)
        {
            float s = f * L;
            float maxH = Mathf.Max(D.frontHaunch, D.rearHaunch);
            float baseHalf = W * 0.5f - maxH;
            float plan = 1f;
            if (s < D.frontRound)
            {
                float t = (D.frontRound - s) / D.frontRound;
                plan = D.frontFlat + (1f - D.frontFlat) * MathUtil.SuperEllipse(t, D.planExponent);
            }
            float rs = L - s;
            if (rs < D.rearRound)
            {
                float t = (D.rearRound - rs) / D.rearRound;
                plan = Mathf.Min(plan, D.rearFlat + (1f - D.rearFlat) * MathUtil.SuperEllipse(t, D.planExponent + 0.6f));
            }
            float a = (s - SFrontAxle) / 0.6f, b = (s - SRearAxle) / 0.65f;
            float haunch = D.frontHaunch * Mathf.Exp(-a * a) + D.rearHaunch * Mathf.Exp(-b * b);
            return baseHalf * plan + haunch * EndFade(s);
        }

        /// <summary>Greenhouse centreline height (windshield, roof, rear window).</summary>
        public float RoofY(float f)
        {
            float top = WindshieldTop;
            if (f <= D.cowl) return TopCenter(D.cowl);
            if (f < D.roofFront || D.convertible)
            {
                float t = Mathf.Clamp01((f - D.cowl) / Mathf.Max(0.01f, D.roofFront - D.cowl));
                return D.cowlY + (top - D.cowlY) * (1f - Mathf.Pow(1f - t, 1.45f));
            }
            if (f < D.roofRear)
            {
                float t = (f - D.roofFront) / Mathf.Max(0.01f, D.roofRear - D.roofFront);
                return top + 0.015f * (1f - (2f * t - 1f) * (2f * t - 1f));
            }
            {
                float t = Mathf.Clamp01((f - D.roofRear) / Mathf.Max(0.005f, D.deck - D.roofRear));
                float end = TopCenter(D.deck);
                return top - (top - end) * Mathf.Pow(t, 1.5f);
            }
        }

        /// <summary>Returns the arch top height if s lies inside a wheel-arch opening.</summary>
        public bool ArchAt(float s, out float archY, out bool front)
        {
            float df = s - SFrontAxle, dr = s - SRearAxle;
            if (Mathf.Abs(df) < ArchHalfFront)
            {
                archY = FrontTireR + Mathf.Sqrt(Mathf.Max(0f, ArchRFront * ArchRFront - df * df));
                front = true;
                return true;
            }
            if (Mathf.Abs(dr) < ArchHalfRear)
            {
                archY = RearTireR + Mathf.Sqrt(Mathf.Max(0f, ArchRRear * ArchRRear - dr * dr));
                front = false;
                return true;
            }
            archY = 0f;
            front = false;
            return false;
        }

        public Vector3 Point(float s, float x, float y) { return new Vector3(x, y, Z(s)); }
    }
}
