using UnityEngine;

namespace RealisticDriving
{
    /// <summary>
    /// Engine, clutch and gearbox state. The full-throttle torque curve is reconstructed through the
    /// published peak torque band and peak power rpm with monotone cubic interpolation, so the
    /// simulated engine reproduces the manufacturer's power and torque figures exactly.
    /// Wheel coupling and integration live in VehicleController.
    /// </summary>
    public sealed class Powertrain
    {
        public readonly CarSpec Spec;
        public readonly MonotoneCurve TorqueCurve;
        public readonly float EngineInertia;
        public readonly float ClutchMaxTorque;

        // State
        public float EngineOmega;
        public int Gear = 1;                // -1 reverse, 0 neutral, 1..n forward
        public float ClutchEngagement;      // 0 open .. 1 closed
        public float Boost;                 // 0..1 turbo boost fraction
        public float AppliedThrottle;       // throttle actually fed to the engine
        public float EngineTorqueOut;       // net crank torque last substep
        public bool LimiterActive;
        public bool IsShifting { get { return _shiftTimer > 0f; } }
        public float ShiftProgress { get { return Spec.shiftTime > 0f ? 1f - _shiftTimer / Spec.shiftTime : 1f; } }
        public int ShiftCount;       // increments on every gear change (event counter)
        public int BackfireCount;    // increments on overrun pops / blow-off events

        float _shiftTimer;
        int _pendingGear;
        bool _gearApplied;
        float _timeSinceShift = 10f;
        float _limiterTimer;
        bool _downshiftBlip;
        float _prevThrottle;

        public int GearCount { get { return Spec.gearRatios.Length; } }
        public float Rpm { get { return EngineOmega * MathUtil.RadPerSecToRpm; } }
        public float IdleOmega { get { return Spec.idleRpm * MathUtil.RpmToRadPerSec; } }
        public float RedlineOmega { get { return Spec.redlineRpm * MathUtil.RpmToRadPerSec; } }
        public float LimiterOmega { get { return Spec.limiterRpm * MathUtil.RpmToRadPerSec; } }

        public Powertrain(CarSpec spec)
        {
            Spec = spec;
            TorqueCurve = BuildTorqueCurve(spec);
            EngineInertia = spec.engineInertia + 0.05f; // flywheel/clutch/gearbox input shaft
            ClutchMaxTorque = spec.maxTorqueNm * 1.6f;
            EngineOmega = IdleOmega;
        }

        public static MonotoneCurve BuildTorqueCurve(CarSpec s)
        {
            float pMax = s.maxPowerKW * 1000f;
            float w(float rpm) { return rpm * MathUtil.RpmToRadPerSec; }
            float tIdleFrac = s.turbo ? 0.48f : 0.64f;
            float tStart = Mathf.Max(s.torqueRpmStart, s.idleRpm + 300f);
            float tEnd = Mathf.Max(s.torqueRpmEnd, tStart);
            float pStart = Mathf.Max(s.powerRpmStart, tEnd + 1f);
            float pEnd = Mathf.Max(s.powerRpmEnd, pStart);
            float tAtPStart = Mathf.Min(s.maxTorqueNm, pMax / w(pStart));
            float tAtPEnd = Mathf.Min(tAtPStart, pMax / w(pEnd));
            float redline = Mathf.Max(s.redlineRpm, pEnd + 50f);
            float tRedline = Mathf.Min(tAtPEnd * 0.995f, pMax * 0.93f / w(redline));
            float cut = s.limiterRpm + 600f;

            var xs = new System.Collections.Generic.List<float>();
            var ys = new System.Collections.Generic.List<float>();
            void Add(float x, float y)
            {
                if (xs.Count > 0 && x <= xs[xs.Count - 1] + 1f) x = xs[xs.Count - 1] + 1f;
                xs.Add(x); ys.Add(y);
            }
            Add(0f, s.maxTorqueNm * tIdleFrac * 0.55f);
            Add(s.idleRpm, s.maxTorqueNm * tIdleFrac);
            if (s.turbo)
                Add(Mathf.Lerp(s.idleRpm, tStart, 0.55f), s.maxTorqueNm * Mathf.Lerp(tIdleFrac, 1f, 0.72f));
            else
                Add(Mathf.Lerp(s.idleRpm, tStart, 0.5f), s.maxTorqueNm * Mathf.Lerp(tIdleFrac, 1f, 0.75f));
            Add(tStart, s.maxTorqueNm);
            if (tEnd > tStart + 1f) Add(tEnd, s.maxTorqueNm);
            Add(pStart, tAtPStart);
            if (pEnd > pStart + 1f) Add(pEnd, tAtPEnd);
            Add(redline, tRedline);
            Add(cut, tRedline * 0.55f);
            return new MonotoneCurve(xs.ToArray(), ys.ToArray(), 512);
        }

        /// <summary>Full-throttle torque at the given engine speed (steady state).</summary>
        public float FullThrottleTorque(float omega)
        {
            return TorqueCurve.Evaluate(omega * MathUtil.RadPerSecToRpm);
        }

        /// <summary>Internal friction and pumping torque that opposes rotation when off throttle.</summary>
        public float FrictionTorque(float omega)
        {
            float rpmFrac = Mathf.Max(0f, omega) / RedlineOmega;
            return Spec.maxTorqueNm * (0.045f + 0.12f * rpmFrac);
        }

        public float TotalRatio(int gear)
        {
            if (gear == 0) return 0f;
            if (gear < 0) return -Spec.reverseRatio * Spec.finalDrive;
            return Spec.gearRatios[Mathf.Clamp(gear - 1, 0, GearCount - 1)] * Spec.finalDrive;
        }

        public float CurrentRatio { get { return _gearApplied || !IsShifting ? TotalRatio(Gear) : TotalRatio(Gear); } }

        /// <summary>
        /// Updates throttle mapping (idle control, limiter, turbo) and returns net crank torque.
        /// Called every physics substep.
        /// </summary>
        public float ComputeEngineTorque(float driverThrottle, float dt)
        {
            float omega = EngineOmega;
            float throttle = Mathf.Clamp01(driverThrottle);

            // Shift torque management: cut on upshift, blip on downshift (rev matching).
            if (IsShifting)
            {
                if (_downshiftBlip) throttle = Mathf.Max(throttle, 0.55f);
                else if (Spec.transmission == TransmissionType.DualClutch) throttle *= 0.55f;
                else throttle *= 0.15f;
            }

            // Idle controller keeps the engine running at idle speed.
            float fric = FrictionTorque(omega);
            float tFull = FullThrottleTorque(omega);
            float idleBase = fric / Mathf.Max(1f, tFull + fric);
            float idleThrottle = Mathf.Clamp01(idleBase + (IdleOmega - omega) * 0.03f);
            throttle = Mathf.Max(throttle, idleThrottle);

            // Rev limiter: fuel cut with hysteresis.
            if (omega > LimiterOmega) { LimiterActive = true; _limiterTimer = 0.06f; }
            if (_limiterTimer > 0f)
            {
                _limiterTimer -= dt;
                throttle = 0f;
                if (_limiterTimer <= 0f && omega > LimiterOmega - 150f * MathUtil.RpmToRadPerSec) _limiterTimer = 0.02f;
            }
            else LimiterActive = false;

            // Turbo boost builds with a lag that is longer at low rpm.
            float boostFactor = 1f;
            if (Spec.turbo)
            {
                float rpm = omega * MathUtil.RadPerSecToRpm;
                float spool = MathUtil.SmoothStep01(Mathf.InverseLerp(Spec.idleRpm, Spec.torqueRpmStart, rpm));
                float target = throttle;
                float tau = target > Boost ? Spec.turboSpoolTime * (1f + 1.5f * (1f - spool)) : 0.12f;
                Boost = Mathf.MoveTowards(Boost, target, dt / Mathf.Max(0.02f, tau));
                boostFactor = Mathf.Lerp(0.58f, 1f, Boost);
                if (_prevThrottle > 0.6f && driverThrottle < 0.15f && Boost > 0.5f) BackfireCount++;
            }
            else if (_prevThrottle > 0.7f && driverThrottle < 0.1f && omega > RedlineOmega * 0.6f)
            {
                BackfireCount++;
            }
            _prevThrottle = driverThrottle;

            AppliedThrottle = throttle;
            float torque = throttle * tFull * boostFactor - (1f - throttle) * fric;
            EngineTorqueOut = torque;
            return torque;
        }

        /// <summary>Automatic clutch engagement target for the current state.</summary>
        public float ClutchTarget(float gearboxInputOmega, float throttle, bool handbrake)
        {
            if (Gear == 0) return 0f;
            if (IsShifting)
            {
                float p = ShiftProgress;
                float dip = Spec.transmission == TransmissionType.DualClutch ? 0.35f :
                            Spec.transmission == TransmissionType.Automatic ? 0.25f : 0f;
                float open = Mathf.Abs(p - 0.5f) * 2f; // 1 at ends, 0 mid-shift
                return Mathf.Lerp(dip, 1f, open * open);
            }
            float idle = IdleOmega;
            if (handbrake && Mathf.Abs(gearboxInputOmega) < idle * 1.6f) return 0f;

            // Launch / low-speed slipping: engagement grows with engine speed above idle, so the
            // engine is held near a launch speed (like launch control) until road speed catches up.
            float launchRpm = Mathf.Max(Spec.torqueRpmStart, Spec.redlineRpm * 0.42f) - Spec.idleRpm;
            float launchOmega = idle + Mathf.Lerp(500f, launchRpm, throttle) * MathUtil.RpmToRadPerSec;
            float lockOmega = Mathf.Max(idle * 1.15f, Mathf.Min(EngineOmega, launchOmega) * 0.96f);
            if (Mathf.Abs(gearboxInputOmega) >= lockOmega) return 1f;
            float e = Mathf.InverseLerp(idle + 120f * MathUtil.RpmToRadPerSec, launchOmega, EngineOmega);
            e = e * e * (3f - 2f * e);
            if (Spec.transmission == TransmissionType.Automatic) e = Mathf.Max(e, 0.045f); // torque converter creep
            return e;
        }

        public void UpdateClutch(float target, float dt)
        {
            float rate = target > ClutchEngagement ? 5f : 14f;
            if (IsShifting) rate = 40f;
            ClutchEngagement = Mathf.MoveTowards(ClutchEngagement, target, rate * dt);
        }

        public bool RequestShift(int newGear)
        {
            newGear = Mathf.Clamp(newGear, -1, GearCount);
            if (newGear == Gear || IsShifting) return false;
            _pendingGear = newGear;
            _downshiftBlip = newGear > 0 && Gear > 0 && newGear < Gear;
            _shiftTimer = Mathf.Max(0.02f, Spec.shiftTime);
            _gearApplied = false;
            _timeSinceShift = 0f;
            ShiftCount++;
            return true;
        }

        /// <summary>Instant gear set (spawn, reverse selection at standstill).</summary>
        public void ForceGear(int gear)
        {
            Gear = Mathf.Clamp(gear, -1, GearCount);
            _shiftTimer = 0f;
            _gearApplied = true;
        }

        public void UpdateShift(float dt)
        {
            _timeSinceShift += dt;
            if (_shiftTimer <= 0f) return;
            _shiftTimer -= dt;
            if (!_gearApplied && ShiftProgress >= 0.5f)
            {
                Gear = _pendingGear;
                _gearApplied = true;
            }
            if (_shiftTimer <= 0f)
            {
                _shiftTimer = 0f;
                if (!_gearApplied) { Gear = _pendingGear; _gearApplied = true; }
                _downshiftBlip = false;
            }
        }

        /// <summary>Automatic gear selection based on engine speed, throttle and road speed.</summary>
        public void AutoShift(float gearboxOutputOmega, float throttle, float brake, float speed, float driveSlip)
        {
            if (IsShifting || Gear <= 0) return;
            float minInterval = Spec.transmission == TransmissionType.DualClutch ? 0.35f : 0.7f;
            if (_timeSinceShift < minInterval) return;

            float rpmNow = Mathf.Abs(gearboxOutputOmega) * TotalRatio(Gear) * MathUtil.RadPerSecToRpm;
            if (driveSlip > 0.25f) return; // wheelspin: hold gear
            float t = Mathf.Clamp01(throttle);
            float upRpm = Mathf.Lerp(Mathf.Max(Spec.idleRpm * 2.6f, Spec.redlineRpm * 0.36f), Spec.redlineRpm - 120f, t * t);
            float downRpm = Mathf.Lerp(Spec.idleRpm * 1.55f, Spec.redlineRpm * 0.5f, t);
            if (brake > 0.3f) downRpm = Mathf.Max(downRpm, Spec.idleRpm * 2.2f);

            if (Gear < GearCount && rpmNow > upRpm)
            {
                float nextRpm = Mathf.Abs(gearboxOutputOmega) * TotalRatio(Gear + 1) * MathUtil.RadPerSecToRpm;
                if (nextRpm > Spec.idleRpm * 1.2f) RequestShift(Gear + 1);
                return;
            }
            if (Gear > 1)
            {
                float lowerRpm = Mathf.Abs(gearboxOutputOmega) * TotalRatio(Gear - 1) * MathUtil.RadPerSecToRpm;
                bool kickdown = t > 0.92f && lowerRpm < Spec.redlineRpm - 700f && rpmNow < Spec.redlineRpm * 0.72f;
                if ((rpmNow < downRpm || kickdown) && lowerRpm < Spec.redlineRpm - 400f)
                    RequestShift(Gear - 1);
            }
            if (speed < 0.5f && Gear > 1) ForceGear(1);
        }

        public float EngineSpeedForGear(int gear, float gearboxOutputOmega)
        {
            return Mathf.Abs(gearboxOutputOmega * TotalRatio(gear));
        }
    }
}
