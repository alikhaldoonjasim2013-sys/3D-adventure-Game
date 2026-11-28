using UnityEngine;

namespace RealisticDriving
{
    /// <summary>
    /// Full-load torque curve built from the published peak torque band and peak power rpm.
    /// Monotone cubic interpolation guarantees the curve passes through the real figures without overshoot.
    /// </summary>
    public class TorqueCurve
    {
        readonly float[] rpm, nm, m;

        public TorqueCurve(CarSpec s)
        {
            float tp = s.peakTorqueNm;
            float powerTorque = s.peakPowerKW * 1000f / (s.peakPowerRPM * Mathf.PI / 30f);
            powerTorque = Mathf.Min(powerTorque, tp);
            float tLow = Mathf.Min(s.peakTorqueRPMLow, s.peakPowerRPM - 300f);
            float tHigh = Mathf.Clamp(s.peakTorqueRPMHigh, tLow, s.peakPowerRPM - 200f);

            if (s.forcedInduction)
            {
                // turbo: modest torque off-boost, sharp spool to a flat plateau
                rpm = new[] { 0f, s.idleRPM, tLow * 0.7f, tLow, tHigh, s.peakPowerRPM, s.revLimitRPM + 500f };
                nm = new[] { tp * 0.35f, tp * 0.42f, tp * 0.78f, tp, tp, powerTorque, powerTorque * 0.82f };
            }
            else
            {
                float mid = (s.idleRPM + tLow) * 0.5f;
                rpm = new[] { 0f, s.idleRPM, mid, tLow, tHigh + 1f, s.peakPowerRPM, s.revLimitRPM + 500f };
                nm = new[] { tp * 0.5f, tp * 0.62f, tp * 0.82f, tp, tp * 0.999f, powerTorque, powerTorque * 0.86f };
            }
            // enforce strictly increasing rpm
            for (int i = 1; i < rpm.Length; i++) if (rpm[i] <= rpm[i - 1]) rpm[i] = rpm[i - 1] + 50f;

            int n = rpm.Length;
            m = new float[n];
            var d = new float[n - 1];
            for (int i = 0; i < n - 1; i++) d[i] = (nm[i + 1] - nm[i]) / (rpm[i + 1] - rpm[i]);
            for (int i = 0; i < n; i++)
            {
                if (i == 0) m[i] = d[0];
                else if (i == n - 1) m[i] = d[n - 2];
                else m[i] = d[i - 1] * d[i] <= 0f ? 0f : (d[i - 1] + d[i]) * 0.5f;
            }
            for (int i = 0; i < n - 1; i++)
            {
                if (Mathf.Abs(d[i]) < 1e-7f) { m[i] = 0f; m[i + 1] = 0f; continue; }
                float a = m[i] / d[i], b = m[i + 1] / d[i];
                float sq = a * a + b * b;
                if (sq > 9f)
                {
                    float t = 3f / Mathf.Sqrt(sq);
                    m[i] = t * a * d[i];
                    m[i + 1] = t * b * d[i];
                }
            }
        }

        public float Evaluate(float r)
        {
            int n = rpm.Length;
            if (r <= rpm[0]) return nm[0];
            if (r >= rpm[n - 1]) return nm[n - 1];
            int i = 0;
            while (i < n - 2 && r > rpm[i + 1]) i++;
            float h = rpm[i + 1] - rpm[i];
            float t = (r - rpm[i]) / h;
            float t2 = t * t, t3 = t2 * t;
            return (2 * t3 - 3 * t2 + 1) * nm[i] + (t3 - 2 * t2 + t) * h * m[i] + (-2 * t3 + 3 * t2) * nm[i + 1] + (t3 - t2) * h * m[i + 1];
        }
    }

    /// <summary>
    /// Engine + clutch/torque converter + gearbox + final drive.
    /// </summary>
    public class Powertrain
    {
        public readonly CarSpec spec;
        public readonly TorqueCurve curve;

        public float Rpm { get; private set; }
        public int Gear { get; private set; } = 1;   // -1 = R, 0 = N, 1..n
        public bool Automatic = true;
        public bool Shifting => shiftTimer > 0f;
        public bool RevLimiter => limiterTimer > 0f;
        public float Load { get; private set; }      // 0..1, used by audio
        public float Boost { get; private set; }     // 0..1 turbo boost estimate
        public float EngineTorque { get; private set; }
        public float WheelTorque { get; private set; }
        public int GearCount => spec.gearRatios.Length;
        public event System.Action<int, int> OnShift;

        readonly float launchRpm;
        readonly float efficiency;
        float shiftTimer, shiftCooldown, limiterTimer, spool;
        int pendingGear;

        public Powertrain(CarSpec s)
        {
            spec = s;
            curve = new TorqueCurve(s);
            Rpm = s.idleRPM;
            launchRpm = s.transmission == TransmissionType.Automatic
                ? 2800f
                : Mathf.Clamp(s.peakTorqueRPMLow * 0.9f, 3500f, s.redlineRPM * 0.6f);
            efficiency = s.transmission == TransmissionType.Manual ? 0.9f : 0.88f;
        }

        public float GearRatio(int g)
        {
            if (g > 0) return spec.gearRatios[Mathf.Min(g, GearCount) - 1];
            if (g < 0) return -spec.reverseRatio;
            return 0f;
        }

        public float TotalRatio(int g) => GearRatio(g) * spec.finalDrive;

        public string GearLabel
        {
            get
            {
                int g = Shifting ? pendingGear : Gear;
                if (g < 0) return "R";
                if (g == 0) return "N";
                return g.ToString();
            }
        }

        public void ShiftTo(int g)
        {
            g = Mathf.Clamp(g, -1, GearCount);
            if (g == Gear && !Shifting) return;
            int from = Gear;
            pendingGear = g;
            shiftTimer = spec.shiftTime;
            shiftCooldown = spec.shiftTime + 0.55f;
            Gear = 0; // torque interrupted during the shift
            OnShift?.Invoke(from, g);
        }

        public void ShiftUp()
        {
            int cur = Shifting ? pendingGear : Gear;
            if (cur < GearCount) ShiftTo(cur + 1);
        }

        public void ShiftDown()
        {
            int cur = Shifting ? pendingGear : Gear;
            if (cur > -1) ShiftTo(cur - 1);
        }

        public int CurrentOrPendingGear => Shifting ? pendingGear : Gear;

        /// <summary>
        /// Advances the engine. wheelRpm = average signed rpm of the driven wheels.
        /// Returns total drive torque at the driven wheels (N·m, signed).
        /// </summary>
        public float Step(float dt, float throttle, float wheelRpm, bool limiterCut)
        {
            if (shiftTimer > 0f)
            {
                shiftTimer -= dt;
                if (shiftTimer <= 0f) Gear = pendingGear;
            }
            if (shiftCooldown > 0f) shiftCooldown -= dt;
            if (limiterTimer > 0f) limiterTimer -= dt;

            float ratio = TotalRatio(Gear);
            float drivenRpm = Mathf.Abs(wheelRpm * ratio);
            bool inGear = Gear != 0 && !Shifting;

            if (Rpm >= spec.revLimitRPM) limiterTimer = 0.07f;
            float thr = Mathf.Clamp01(throttle);
            if (limiterTimer > 0f || limiterCut) thr = 0f;

            float target;
            bool locked = false;
            if (inGear)
            {
                float slipTarget = spec.idleRPM + thr * (launchRpm - spec.idleRPM);
                if (drivenRpm >= slipTarget) { target = drivenRpm; locked = true; }
                else target = slipTarget;
            }
            else if (Shifting && pendingGear != 0)
            {
                // rev-match to the gear being selected
                target = Mathf.Max(spec.idleRPM, Mathf.Abs(wheelRpm * TotalRatio(pendingGear)));
            }
            else
            {
                target = spec.idleRPM + thr * (spec.revLimitRPM + 200f - spec.idleRPM);
            }

            float peak = spec.peakTorqueNm;
            float rate;
            if (locked) rate = 40000f;
            else if (Shifting) rate = 25000f;
            else if (target > Rpm) rate = Mathf.Max(2500f, curve.Evaluate(Rpm) * Mathf.Max(thr, 0.15f) / spec.engineInertia * 9.55f * 0.35f);
            else rate = Mathf.Max(2000f, peak * 0.3f / spec.engineInertia * 9.55f * 0.25f);
            Rpm = Mathf.MoveTowards(Rpm, target, rate * dt);
            Rpm = Mathf.Clamp(Rpm, spec.idleRPM * 0.9f, spec.revLimitRPM + 250f);

            // turbo spool lags the throttle; boost (for audio) also depends on rpm
            if (spec.forcedInduction)
            {
                spool = Mathf.MoveTowards(spool, thr, (thr > spool ? 2.2f : 5f) * dt);
                Boost = spool * Mathf.Clamp01((Rpm - spec.idleRPM) / Mathf.Max(1f, spec.peakTorqueRPMLow - spec.idleRPM));
            }

            float torque = curve.Evaluate(Rpm);
            if (spec.forcedInduction && thr > 0.01f) torque *= Mathf.Lerp(0.75f, 1f, Mathf.Clamp01(spool / thr));
            float engineBrake = peak * 0.13f * Mathf.Clamp01(Rpm / spec.redlineRPM);
            float eng = torque * thr - (locked ? engineBrake * (1f - thr) : 0f);
            if (!locked && thr <= 0.01f) eng = 0f;
            EngineTorque = eng;
            Load = Mathf.Clamp01(thr * (inGear ? 1f : 0.35f));

            if (!inGear)
            {
                WheelTorque = 0f;
                return 0f;
            }
            float converter = 1f;
            if (spec.transmission == TransmissionType.Automatic && !locked)
                converter = Mathf.Lerp(1.8f, 1f, Mathf.Clamp01(drivenRpm / launchRpm));
            WheelTorque = eng * ratio * efficiency * converter;
            return WheelTorque;
        }

        /// <summary>Automatic gear selection. Call once per physics step when in automatic mode and moving forwards.</summary>
        public void AutoShift(float throttle, float wheelRpm)
        {
            if (Shifting || shiftCooldown > 0f || Gear < 1) return;
            float drivenRpm = Mathf.Abs(wheelRpm * TotalRatio(Gear));
            float shiftPoint = Mathf.Min(spec.revLimitRPM - 150f, spec.peakPowerRPM + (spec.revLimitRPM - spec.peakPowerRPM) * 0.75f);
            float lightUp = Mathf.Max(spec.idleRPM * 2.6f, 2100f);
            float t = Mathf.Clamp01(throttle);
            float upRpm = Mathf.Lerp(lightUp, shiftPoint, t * t * 0.7f + t * 0.3f);
            if (Gear < GearCount && drivenRpm > upRpm)
            {
                ShiftTo(Gear + 1);
                return;
            }
            if (Gear > 1)
            {
                float downRpm = Mathf.Lerp(spec.idleRPM * 1.45f, Mathf.Min(spec.peakPowerRPM * 0.62f, shiftPoint * 0.6f), t);
                float lowerGearRpm = drivenRpm * TotalRatio(Gear - 1) / TotalRatio(Gear);
                if (drivenRpm < downRpm && lowerGearRpm < shiftPoint * 0.92f) ShiftTo(Gear - 1);
            }
        }
    }
}
