using System;
using System.Collections.Generic;
using UnityEngine;

namespace RealisticDriving
{
    /// <summary>Per-wheel configuration and simulation state.</summary>
    public sealed class Wheel
    {
        public string Name;
        public bool Front, Left, Steered, Driven, Handbrake;
        public Vector3 MountLocal;          // suspension top (wheel centre at full bump), body space
        public float Radius, Width, Inertia;
        public float SpringK, DamperBump, DamperRebound, Travel, AntiRollK;
        public float CornerMass;
        public float MaxBrakeTorque;
        public float RollCenterHeight;
        public TireModel Tire;

        // State
        public bool Grounded;
        public float Compression, CompressionVelocity, SuspensionForce, Load;
        public Vector3 ContactPoint, ContactNormal, ForwardDir, SideDir;
        public Collider ContactCollider;
        public Rigidbody ContactBody;
        public float SurfaceGrip = 1f, SurfaceRolling = 0.012f;
        public bool OffRoad;
        public float Omega, SpinAngleDeg, SteerAngleDeg;
        public float VLong, VLat;
        public float SlipRatio, SlipAngleRad, NormalizedSlip;
        public float Fx, Fy;
        public float BrakeTorque, AbsFactor = 1f;
        public float DriveShare;

        // Substep scratch
        internal float SubFx, SubFy, SubK, AccFx, AccFy;

        public Vector3 CenterLocal { get { return MountLocal - Vector3.up * (Travel - Compression); } }
        public float SlidingSpeed { get { return Mathf.Sqrt(VLat * VLat + Mathf.Pow(Omega * Radius - VLong, 2f)); } }
    }

    /// <summary>
    /// Physically based car simulation: raycast suspension with anti-roll bars, combined-slip tires,
    /// an engine/clutch/gearbox/differential driveline integrated at 1 kHz with an implicit clutch
    /// coupling, aerodynamic drag and downforce, and ABS/TCS/ESC driver aids.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public sealed class VehicleController : MonoBehaviour
    {
        public const int PlayerLayer = 8;
        public const int TrafficLayer = 9;
        public const int Substeps = 10;
        const float Gravity = 9.81f;
        const float AirDensity = 1.225f;
        const float LowSpeedSlipReference = 3.0f; // m/s; slip quantities use max(|v|, this) to stay defined near standstill

        public CarSpec Spec { get; private set; }
        public Rigidbody Body { get; private set; }
        public Powertrain Powertrain { get; private set; }
        public readonly Wheel[] Wheels = new Wheel[4];

        [Header("Driver inputs")]
        [Range(-1, 1)] public float SteerInput;
        [Range(0, 1)] public float AccelInput;
        [Range(0, 1)] public float BrakeInput;
        public bool HandbrakeInput;

        [Header("Settings")]
        public bool AutomaticTransmission = true;
        public bool AbsEnabled = true;
        public bool TcsEnabled = true;
        public bool EscEnabled = true;
        public bool SteeringAssist = true;
        public int RaycastMask = ~((1 << PlayerLayer) | (1 << 2));

        // Telemetry
        public float ForwardSpeed { get; private set; }
        public float SpeedKmh { get { return Mathf.Abs(ForwardSpeed) * MathUtil.MsToKmh; } }
        public float Throttle { get; private set; }
        public float Brake { get; private set; }
        public float SteerAngleDeg { get; private set; }
        public bool AbsActive { get; private set; }
        public bool TcsActive { get; private set; }
        public bool EscActive { get; private set; }
        public Vector3 GForce { get; private set; }
        public float MaxNormalizedSlip { get; private set; }
        public float BodySlipAngleDeg { get; private set; }
        public float Odometer { get; private set; }
        public bool IsGrounded { get; private set; }
        public float LastImpactSpeed { get; private set; }

        public event Action<Collision, float> OnImpact;

        float _reverseHold, _forwardHold;
        float _tcsFactor = 1f;
        Vector3 _lastVelocity;
        Vector3 _smoothedAccel;
        readonly float[] _split = new float[4];
        float _awdFront;
        Vector3 _prevVelocityForImpact;
        static readonly Dictionary<int, Vector2> _surfaceCache = new Dictionary<int, Vector2>();

        public void Initialize(CarSpec spec)
        {
            Spec = spec;
            Body = GetComponent<Rigidbody>();
            Powertrain = new Powertrain(spec);

            float mass = spec.TotalMassKg;
            float wb = spec.wheelbaseM;
            float ff = spec.frontWeightFraction;
            Body.mass = mass;
            Body.linearDamping = 0f;
            Body.angularDamping = 0.02f;
            Body.useGravity = true;
            Body.interpolation = RigidbodyInterpolation.Interpolate;
            Body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            Body.maxAngularVelocity = 40f;
            Body.solverIterations = 12;
            Body.solverVelocityIterations = 4;
            Body.centerOfMass = new Vector3(0f, spec.cgHeight, -wb * 0.5f + ff * wb);

            float a = wb * (1f - ff), b = wb * ff;
            float dynamicIndex = spec.engineLayout == EngineLayout.Mid ? 0.86f : spec.engineLayout == EngineLayout.Rear ? 0.92f : 0.96f;
            float yaw = dynamicIndex * mass * a * b;
            float roll = mass * (spec.widthM * spec.widthM + spec.heightM * spec.heightM) / 12f * 0.72f;
            Body.inertiaTensor = new Vector3(yaw * 0.94f, yaw, roll);
            Body.inertiaTensorRotation = Quaternion.identity;

            for (int i = 0; i < 4; i++) Wheels[i] = CreateWheel(spec, i);
            _awdFront = spec.awdFrontShare;
            Powertrain.ForceGear(1);
            _lastVelocity = Vector3.zero;
        }

        static Wheel CreateWheel(CarSpec spec, int index)
        {
            bool front = index < 2, left = index % 2 == 0;
            var tire = front ? spec.tireFront : spec.tireRear;
            float mass = spec.TotalMassKg;
            float axleFrac = front ? spec.frontWeightFraction : 1f - spec.frontWeightFraction;
            float cornerMass = mass * axleFrac * 0.5f;
            float freq = front ? spec.suspensionFreqFront : spec.suspensionFreqRear;
            float omegaN = 2f * Mathf.PI * freq;
            float k = cornerMass * omegaN * omegaN;
            float staticComp = cornerMass * Gravity / k;
            float travel = Mathf.Max(0.15f, staticComp + 0.10f);
            float cCrit = 2f * Mathf.Sqrt(k * cornerMass);
            float r = tire.Radius;
            float track = front ? spec.trackFrontM : spec.trackRearM;
            float z = front ? spec.wheelbaseM * 0.5f : -spec.wheelbaseM * 0.5f;

            bool driven = spec.drive == DriveType.AWD || (spec.drive == DriveType.FWD ? front : !front);
            float brakeShare = front ? 0.66f : 0.34f;
            float maxBrake = 1.35f * mass * Gravity * spec.tireGrip * brakeShare * 0.5f * r * 1.25f;
            float widthFactor = Mathf.Pow(Mathf.Max(0.15f, tire.Width) / 0.255f, 0.08f);

            var w = new Wheel
            {
                Name = (front ? "F" : "R") + (left ? "L" : "R"),
                Front = front, Left = left, Steered = front, Driven = driven, Handbrake = !front,
                Radius = r,
                Width = tire.Width,
                Inertia = (8f + 0.65f * tire.rimInch) * r * r * 0.55f,
                SpringK = k,
                DamperBump = spec.dampingBump * cCrit,
                DamperRebound = spec.dampingRebound * cCrit,
                Travel = travel,
                AntiRollK = k * (front ? spec.antiRollFront : spec.antiRollRear),
                CornerMass = cornerMass,
                MaxBrakeTorque = maxBrake,
                RollCenterHeight = front ? 0.07f : 0.11f,
                MountLocal = new Vector3((left ? -0.5f : 0.5f) * track, r + travel - staticComp, z),
                Tire = new TireModel(spec.tireGrip * widthFactor, spec.tirePeakSlipRatio, spec.tirePeakSlipAngleDeg, cornerMass * Gravity),
                Compression = staticComp,
            };
            return w;
        }

        // ------------------------------------------------------------------ public API

        public void ShiftUp()
        {
            if (Powertrain == null) return;
            if (Powertrain.Gear < Powertrain.GearCount) Powertrain.RequestShift(Powertrain.Gear + 1);
        }

        public void ShiftDown()
        {
            if (Powertrain == null) return;
            int target = Powertrain.Gear - 1;
            if (target < -1) return;
            if (target == -1 && Mathf.Abs(ForwardSpeed) > 2f) return;
            if (target > 0)
            {
                float outOmega = GearboxOutputOmega();
                float rpm = Powertrain.EngineSpeedForGear(target, outOmega) * MathUtil.RadPerSecToRpm;
                if (rpm > Spec.limiterRpm + 300f) return; // over-rev protection
            }
            Powertrain.RequestShift(target);
        }

        public void ResetUpright(Vector3 position, Quaternion rotation)
        {
            Body.position = position;
            Body.rotation = rotation;
            transform.SetPositionAndRotation(position, rotation);
            Body.linearVelocity = Vector3.zero;
            Body.angularVelocity = Vector3.zero;
            foreach (var w in Wheels) { w.Omega = 0f; w.Compression = 0f; }
            Powertrain.EngineOmega = Powertrain.IdleOmega;
            Powertrain.ForceGear(1);
            _lastVelocity = Vector3.zero;
        }

        public float GearboxOutputOmega()
        {
            float o = 0f;
            for (int i = 0; i < 4; i++) o += _split[i] * Wheels[i].Omega;
            return o;
        }

        // ------------------------------------------------------------------ simulation

        void FixedUpdate()
        {
            if (Spec == null) return;
            float dt = Time.fixedDeltaTime;
            Transform t = transform;
            Vector3 up = t.up, fwd = t.forward, right = t.right;
            Vector3 vel = Body.linearVelocity;
            ForwardSpeed = Vector3.Dot(vel, fwd);
            float speed = vel.magnitude;
            Odometer += speed * dt;
            float vLongBody = ForwardSpeed;
            float vLatBody = Vector3.Dot(vel, right);
            BodySlipAngleDeg = speed > 2f ? Mathf.Atan2(vLatBody, Mathf.Abs(vLongBody)) * Mathf.Rad2Deg : 0f;

            UpdateSplits();
            float throttle, brake;
            SelectGearAndMapPedals(dt, out throttle, out brake);
            if (Spec.topSpeedLimited)
                throttle *= Mathf.Clamp01((Spec.topSpeedKmh - SpeedKmh) / 4f);
            float driverThrottle = throttle;

            UpdateSteering(dt, vLatBody);

            // Suspension and contact patches.
            IsGrounded = false;
            for (int i = 0; i < 4; i++) UpdateSuspension(Wheels[i], dt, up);
            ApplyAntiRoll(0, 1);
            ApplyAntiRoll(2, 3);
            for (int i = 0; i < 4; i++)
            {
                var w = Wheels[i];
                if (!w.Grounded) continue;
                IsGrounded = true;
                Vector3 n = w.ContactNormal;
                Vector3 wheelFwd = Quaternion.AngleAxis(w.SteerAngleDeg, up) * fwd;
                w.ForwardDir = Vector3.ProjectOnPlane(wheelFwd, n).normalized;
                w.SideDir = Vector3.Cross(n, w.ForwardDir);
                Vector3 pv = Body.GetPointVelocity(w.ContactPoint);
                if (w.ContactBody != null && !w.ContactBody.isKinematic) pv -= w.ContactBody.GetPointVelocity(w.ContactPoint);
                w.VLong = Vector3.Dot(pv, w.ForwardDir);
                w.VLat = Vector3.Dot(pv, w.SideDir);
                w.Tire.SurfaceGrip = w.SurfaceGrip;
            }

            // Driver aids and brake distribution.
            ComputeBrakes(brake, dt);
            float escThrottle = ApplyStabilityControl(dt, speed);
            throttle *= escThrottle;
            throttle *= ComputeTractionControl(dt, throttle);
            Throttle = throttle;
            Brake = brake;

            // Clutch & automatic gearbox.
            float outOmega = GearboxOutputOmega();
            float gbIn = outOmega * Powertrain.TotalRatio(Powertrain.Gear);
            Powertrain.UpdateShift(dt);
            Powertrain.UpdateClutch(Powertrain.ClutchTarget(gbIn, driverThrottle, HandbrakeInput), dt);

            // Driveline + tire substeps.
            float h = dt / Substeps;
            for (int i = 0; i < 4; i++) { Wheels[i].AccFx = 0f; Wheels[i].AccFy = 0f; }
            for (int s = 0; s < Substeps; s++) Substep(h, throttle);

            // Apply averaged tire forces and suspension forces.
            float invN = 1f / Substeps;
            MaxNormalizedSlip = 0f;
            for (int i = 0; i < 4; i++)
            {
                var w = Wheels[i];
                w.SpinAngleDeg = Mathf.Repeat(w.SpinAngleDeg + w.Omega * dt * Mathf.Rad2Deg, 360f);
                if (!w.Grounded) { w.Fx = w.Fy = 0f; continue; }
                float fx = w.AccFx * invN, fy = w.AccFy * invN;
                // Static-friction clamps: never let friction reverse the contact velocity within a step.
                float maxLong = w.CornerMass * Mathf.Abs(w.VLong) / dt;
                if (fx * w.VLong < 0f && Mathf.Abs(fx) > maxLong) fx = -Mathf.Sign(w.VLong) * maxLong;
                float maxLat = w.CornerMass * Mathf.Abs(w.VLat) / dt;
                if (Mathf.Abs(fy) > maxLat) fy = Mathf.Sign(fy) * maxLat;
                w.Fx = fx; w.Fy = fy;
                Vector3 tirePoint = w.ContactPoint + w.ContactNormal * w.RollCenterHeight;
                Body.AddForceAtPosition(w.ForwardDir * fx + w.SideDir * fy, tirePoint);
                Body.AddForceAtPosition(up * w.Load, t.TransformPoint(w.MountLocal));
                MaxNormalizedSlip = Mathf.Max(MaxNormalizedSlip, w.NormalizedSlip);
            }

            ApplyAerodynamics(vel, fwd, up);

            Vector3 accel = (vel - _lastVelocity) / dt;
            _lastVelocity = vel;
            _smoothedAccel = Vector3.Lerp(_smoothedAccel, accel, 1f - Mathf.Exp(-12f * dt));
            GForce = t.InverseTransformDirection(_smoothedAccel) / Gravity;
            _prevVelocityForImpact = vel;
        }

        void UpdateSplits()
        {
            for (int i = 0; i < 4; i++) _split[i] = 0f;
            switch (Spec.drive)
            {
                case DriveType.FWD: _split[0] = _split[1] = 0.5f; break;
                case DriveType.RWD: _split[2] = _split[3] = 0.5f; break;
                default:
                    if (Spec.awdVariable)
                    {
                        // Electronically controlled coupling: send torque forward when the rear axle slips.
                        float rearV = (Wheels[2].Omega * Wheels[2].Radius + Wheels[3].Omega * Wheels[3].Radius) * 0.5f;
                        float frontV = (Wheels[0].Omega * Wheels[0].Radius + Wheels[1].Omega * Wheels[1].Radius) * 0.5f;
                        float excess = Mathf.Abs(rearV) - Mathf.Abs(frontV);
                        float launch = Mathf.Abs(ForwardSpeed) < 8f ? 0.15f : 0f;
                        float target = Mathf.Lerp(Spec.awdFrontShare, Spec.awdMaxFrontShare, Mathf.Clamp01(excess / 1.5f) + launch);
                        _awdFront = Mathf.MoveTowards(_awdFront, Mathf.Clamp(target, Spec.awdFrontShare, Spec.awdMaxFrontShare), Time.fixedDeltaTime * 3f);
                    }
                    else _awdFront = Spec.awdFrontShare;
                    _split[0] = _split[1] = _awdFront * 0.5f;
                    _split[2] = _split[3] = (1f - _awdFront) * 0.5f;
                    break;
            }
            for (int i = 0; i < 4; i++) Wheels[i].DriveShare = _split[i];
        }

        void SelectGearAndMapPedals(float dt, out float throttle, out float brake)
        {
            var pt = Powertrain;
            throttle = AccelInput;
            brake = BrakeInput;
            float absSpeed = Mathf.Abs(ForwardSpeed);
            if (AutomaticTransmission)
            {
                if (pt.Gear >= 0)
                {
                    if (pt.Gear == 0) pt.ForceGear(1);
                    if (absSpeed < 0.7f && BrakeInput > 0.1f && AccelInput < 0.05f)
                    {
                        _reverseHold += dt;
                        if (_reverseHold > 0.35f) { pt.ForceGear(-1); _reverseHold = 0f; }
                    }
                    else _reverseHold = 0f;
                    float driveSlip = 0f;
                    for (int i = 0; i < 4; i++) if (_split[i] > 0f) driveSlip = Mathf.Max(driveSlip, Wheels[i].SlipRatio);
                    pt.AutoShift(GearboxOutputOmega(), throttle, brake, absSpeed, driveSlip);
                }
                else
                {
                    throttle = BrakeInput;
                    brake = AccelInput;
                    if (absSpeed < 0.7f && AccelInput > 0.1f && BrakeInput < 0.05f)
                    {
                        _forwardHold += dt;
                        if (_forwardHold > 0.2f) { pt.ForceGear(1); _forwardHold = 0f; }
                    }
                    else _forwardHold = 0f;
                }
            }
            else if (pt.Gear < 0)
            {
                // Manual gearbox in reverse: accelerator still drives, brake still brakes.
                throttle = AccelInput;
                brake = BrakeInput;
            }
        }

        void UpdateSteering(float dt, float vLatBody)
        {
            float maxSteer = Spec.MaxSteerAngleDeg;
            float limitL = maxSteer, limitR = maxSteer;
            if (SteeringAssist)
            {
                float v = Mathf.Max(1f, Mathf.Abs(ForwardSpeed));
                float aMax = 1.15f * Spec.tireGrip * Gravity;
                float kinematic = Mathf.Atan(Spec.wheelbaseM * aMax / (v * v)) * Mathf.Rad2Deg;
                float limit = Mathf.Min(maxSteer, kinematic + Spec.tirePeakSlipAngleDeg * 1.25f);
                float beta = BodySlipAngleDeg;
                limitR = Mathf.Min(maxSteer, Mathf.Max(limit, beta + limit * 0.6f));
                limitL = Mathf.Min(maxSteer, Mathf.Max(limit, -beta + limit * 0.6f));
            }
            float target = SteerInput >= 0f ? SteerInput * limitR : SteerInput * limitL;
            SteerAngleDeg = Mathf.MoveTowards(SteerAngleDeg, target, 140f * dt);

            // Ackermann geometry (75%).
            float delta = SteerAngleDeg * Mathf.Deg2Rad;
            float L = Spec.wheelbaseM, tr = Spec.trackFrontM;
            float inner = SteerAngleDeg, outer = SteerAngleDeg;
            if (Mathf.Abs(delta) > 1e-4f)
            {
                float R = L / Mathf.Tan(Mathf.Abs(delta));
                float di = Mathf.Atan(L / Mathf.Max(0.5f, R - tr * 0.5f)) * Mathf.Rad2Deg;
                float d0 = Mathf.Atan(L / (R + tr * 0.5f)) * Mathf.Rad2Deg;
                float a = Mathf.Abs(SteerAngleDeg);
                inner = Mathf.Sign(delta) * Mathf.Lerp(a, di, 0.75f);
                outer = Mathf.Sign(delta) * Mathf.Lerp(a, d0, 0.75f);
            }
            bool turningRight = delta > 0f;
            Wheels[0].SteerAngleDeg = turningRight ? outer : inner; // FL
            Wheels[1].SteerAngleDeg = turningRight ? inner : outer; // FR
            Wheels[2].SteerAngleDeg = 0f;
            Wheels[3].SteerAngleDeg = 0f;
        }

        void UpdateSuspension(Wheel w, float dt, Vector3 up)
        {
            Vector3 mount = transform.TransformPoint(w.MountLocal);
            float maxDist = w.Travel + w.Radius;
            RaycastHit hit;
            if (Physics.Raycast(mount, -up, out hit, maxDist, RaycastMask, QueryTriggerInteraction.Ignore))
            {
                float raw = maxDist - hit.distance;
                float comp = Mathf.Clamp(raw, 0f, w.Travel);
                float cv = Mathf.Clamp((comp - w.Compression) / dt, -2.5f, 2.5f);
                w.Compression = comp;
                w.CompressionVelocity = cv;
                float spring = w.SpringK * comp;
                float damper = cv > 0f ? w.DamperBump * cv : w.DamperRebound * cv;
                float bumpStop = 0f;
                float stopStart = w.Travel - 0.025f;
                if (raw > stopStart) bumpStop = (raw - stopStart) * w.SpringK * 12f;
                w.SuspensionForce = Mathf.Max(0f, spring + damper + bumpStop);
                w.Grounded = true;
                w.ContactPoint = hit.point;
                w.ContactNormal = hit.normal;
                w.ContactCollider = hit.collider;
                w.ContactBody = hit.rigidbody;
                ResolveSurface(w, hit.collider);
            }
            else
            {
                w.Grounded = false;
                w.Compression = Mathf.MoveTowards(w.Compression, 0f, dt * 1.5f);
                w.CompressionVelocity = 0f;
                w.SuspensionForce = 0f;
                w.ContactCollider = null;
                w.ContactBody = null;
            }
            w.Load = w.SuspensionForce;
        }

        static void ResolveSurface(Wheel w, Collider c)
        {
            var mat = c.sharedMaterial;
            if (mat == null) { w.SurfaceGrip = 1f; w.SurfaceRolling = 0.012f; w.OffRoad = false; return; }
            Vector2 props;
            int id = mat.GetInstanceID();
            if (!_surfaceCache.TryGetValue(id, out props))
            {
                string n = mat.name;
                if (n.StartsWith("Grass")) props = new Vector2(0.62f, 0.06f);
                else if (n.StartsWith("Dirt")) props = new Vector2(0.7f, 0.04f);
                else if (n.StartsWith("Concrete")) props = new Vector2(0.98f, 0.013f);
                else props = new Vector2(1f, 0.012f);
                _surfaceCache[id] = props;
            }
            w.SurfaceGrip = props.x;
            w.SurfaceRolling = props.y;
            w.OffRoad = props.x < 0.9f;
        }

        void ApplyAntiRoll(int li, int ri)
        {
            var l = Wheels[li];
            var r = Wheels[ri];
            float diff = (l.Compression - r.Compression) * l.AntiRollK;
            if (l.Grounded) l.Load = Mathf.Max(0f, l.SuspensionForce + diff);
            if (r.Grounded) r.Load = Mathf.Max(0f, r.SuspensionForce - diff);
        }

        void ComputeBrakes(float brake, float dt)
        {
            AbsActive = false;
            float speed = Mathf.Abs(ForwardSpeed);
            for (int i = 0; i < 4; i++)
            {
                var w = Wheels[i];
                float requested = brake * w.MaxBrakeTorque;
                if (HandbrakeInput && w.Handbrake) requested = Mathf.Max(requested, w.MaxBrakeTorque * 1.6f);
                if (AbsEnabled && brake > 0.05f && speed > 2.5f && w.Grounded && !(HandbrakeInput && w.Handbrake))
                {
                    float locking = -w.SlipRatio / w.Tire.PeakSlipRatio;
                    if (locking > 1.35f) w.AbsFactor = Mathf.Max(0.15f, w.AbsFactor - 22f * dt);
                    else if (locking < 1.05f) w.AbsFactor = Mathf.Min(1f, w.AbsFactor + 6f * dt);
                    float cap = 1.06f * w.Radius * w.Tire.EffectiveMu(w.Load) * w.Tire.LongitudinalFactor * w.Load;
                    float limited = Mathf.Min(requested * w.AbsFactor, Mathf.Max(cap, 50f));
                    if (limited < requested * 0.97f) AbsActive = true;
                    requested = limited;
                }
                else w.AbsFactor = 1f;
                w.BrakeTorque = requested;
            }
        }

        float ApplyStabilityControl(float dt, float speed)
        {
            EscActive = false;
            if (!EscEnabled || speed < 5f) return 1f;
            float v = ForwardSpeed;
            if (v < 3f) return 1f;
            float yawRate = Vector3.Dot(Body.angularVelocity, transform.up);
            float delta = SteerAngleDeg * Mathf.Deg2Rad;
            float rRef = v * Mathf.Tan(delta) / (Spec.wheelbaseM * (1f + 0.0012f * v * v));
            float rMax = 0.9f * Spec.tireGrip * Gravity / Mathf.Max(v, 1f);
            rRef = Mathf.Clamp(rRef, -rMax, rMax);
            float beta = BodySlipAngleDeg * Mathf.Deg2Rad;
            float over = Mathf.Abs(yawRate) - Mathf.Abs(rRef);
            bool oversteer = (over > 0.10f && (Mathf.Sign(yawRate) == Mathf.Sign(rRef) || Mathf.Abs(rRef) < 0.02f)) || Mathf.Abs(beta) > 0.14f;
            float throttleScale = 1f;
            if (oversteer)
            {
                float severity = Mathf.Clamp01(Mathf.Max(over - 0.1f, Mathf.Abs(beta) - 0.14f) * 4f);
                // Brake the outer front wheel to create a stabilizing yaw moment.
                int outer = yawRate > 0f ? 0 : 1;
                Wheels[outer].BrakeTorque = Mathf.Max(Wheels[outer].BrakeTorque, Wheels[outer].MaxBrakeTorque * 0.55f * severity);
                throttleScale = 1f - 0.85f * severity;
                EscActive = severity > 0.05f;
            }
            else if (Mathf.Abs(rRef) - Mathf.Abs(yawRate) > 0.18f && v > 8f)
            {
                float severity = Mathf.Clamp01((Mathf.Abs(rRef) - Mathf.Abs(yawRate) - 0.18f) * 3f);
                int inner = rRef > 0f ? 3 : 2;
                Wheels[inner].BrakeTorque = Mathf.Max(Wheels[inner].BrakeTorque, Wheels[inner].MaxBrakeTorque * 0.4f * severity);
                throttleScale = 1f - 0.5f * severity;
                EscActive = severity > 0.05f;
            }
            return throttleScale;
        }

        float ComputeTractionControl(float dt, float throttle)
        {
            TcsActive = false;
            if (!TcsEnabled) { _tcsFactor = 1f; return 1f; }
            // Compare each driven wheel's slip velocity with what the tyre needs to reach peak grip,
            // allowing a little extra wheelspin at launch like production launch-control systems.
            float worst = 0f;
            for (int i = 0; i < 4; i++)
            {
                var w = Wheels[i];
                if (_split[i] <= 0f || !w.Grounded) continue;
                float slipVel = w.Omega * w.Radius - w.VLong;
                if (w.VLong < 0f) slipVel = -slipVel;
                float allowed = Mathf.Max(0.7f, Mathf.Abs(w.VLong) * w.Tire.PeakSlipRatio * 1.3f);
                worst = Mathf.Max(worst, slipVel / allowed);
            }
            float target = Mathf.Clamp(1f - (worst - 1f) * 0.4f, 0.3f, 1f);
            _tcsFactor = Mathf.Lerp(_tcsFactor, target, 1f - Mathf.Exp(-(target < _tcsFactor ? 18f : 6f) * dt));
            if (_tcsFactor < 0.95f && throttle > 0.1f) TcsActive = true;
            return _tcsFactor;
        }

        void Substep(float h, float throttle)
        {
            var pt = Powertrain;
            // 1) Tire forces from the current wheel speeds.
            for (int i = 0; i < 4; i++)
            {
                var w = Wheels[i];
                if (!w.Grounded || w.Load <= 0f)
                {
                    w.SubFx = w.SubFy = w.SubK = 0f;
                    w.SlipRatio = 0f; w.SlipAngleRad = 0f; w.NormalizedSlip = 0f;
                    continue;
                }
                float V = Mathf.Max(Mathf.Abs(w.VLong), LowSpeedSlipReference);
                float slipRatio = (w.Omega * w.Radius - w.VLong) / V;
                float tanAlpha = w.VLat / V;
                float fx, fy, secant;
                w.Tire.Evaluate(slipRatio, tanAlpha, w.Load, out fx, out fy, out secant);
                w.SubFx = fx; w.SubFy = fy;
                w.SubK = secant / V;
                w.SlipRatio = slipRatio;
                w.SlipAngleRad = Mathf.Atan(tanAlpha);
                float sx = slipRatio / w.Tire.PeakSlipRatio, sy = tanAlpha / Mathf.Tan(w.Tire.PeakSlipAngleRad);
                w.NormalizedSlip = Mathf.Sqrt(sx * sx + sy * sy);
                w.AccFx += fx;
                w.AccFy += fy;
            }

            // 2) External wheel torques (tire reaction, rolling resistance, brakes) and effective inertias.
            float A = 0f, B = 0f, wIn = 0f;
            var tauExt = _tauExt;
            var iEff = _iEff;
            for (int i = 0; i < 4; i++)
            {
                var w = Wheels[i];
                float friction = w.BrakeTorque + w.SurfaceRolling * w.Load * w.Radius;
                float tau = -w.SubFx * w.Radius;
                bool dynamicBrake = Mathf.Abs(w.Omega) > 2f;
                if (dynamicBrake) tau -= Mathf.Sign(w.Omega) * friction;
                tauExt[i] = tau;
                _staticFriction[i] = dynamicBrake ? 0f : friction;
                iEff[i] = w.Inertia + h * w.SubK * w.Radius * w.Radius;
            }

            // Limited-slip differentials on driven axles.
            ApplyDiffLock(0, 1, tauExt, h);
            ApplyDiffLock(2, 3, tauExt, h);

            for (int i = 0; i < 4; i++)
            {
                float s = _split[i];
                if (s <= 0f) continue;
                A += s * tauExt[i] / iEff[i];
                B += s * s / iEff[i];
                wIn += s * Wheels[i].Omega;
            }

            // 3) Engine and clutch coupling, solved implicitly.
            float te = pt.ComputeEngineTorque(throttle, h);
            float ie = pt.EngineInertia;
            float ratio = pt.TotalRatio(pt.Gear);
            float eta = Spec.drivetrainEfficiency;
            float tc = 0f;
            float cap = pt.ClutchEngagement * pt.ClutchMaxTorque;
            if (ratio != 0f && cap > 0f)
            {
                float required = ((pt.EngineOmega - ratio * wIn) / h + te / ie - ratio * A) / (1f / ie + ratio * ratio * eta * B);
                tc = Mathf.Clamp(required, -cap, cap);
            }
            pt.EngineOmega = Mathf.Max(0f, pt.EngineOmega + h * (te - tc) / ie);

            // 4) Wheel integration (semi-implicit through the tire stiffness).
            for (int i = 0; i < 4; i++)
            {
                var w = Wheels[i];
                float drive = _split[i] * ratio * eta * tc;
                float before = w.Omega;
                float after = before + h * (drive + tauExt[i]) / iEff[i];
                if (_staticFriction[i] > 0f)
                    after = Mathf.MoveTowards(after, 0f, _staticFriction[i] * h / iEff[i]);
                else if (before * after < 0f && w.BrakeTorque > 1f)
                    after = 0f;
                w.Omega = after;
            }
        }

        readonly float[] _tauExt = new float[4];
        readonly float[] _iEff = new float[4];
        readonly float[] _staticFriction = new float[4];

        void ApplyDiffLock(int li, int ri, float[] tauExt, float h)
        {
            if (_split[li] <= 0f || _split[ri] <= 0f || Spec.diffLock <= 0f) return;
            var l = Wheels[li];
            var r = Wheels[ri];
            float axleTorque = Mathf.Abs(Powertrain.EngineTorqueOut * Powertrain.TotalRatio(Powertrain.Gear)) * (_split[li] + _split[ri]);
            float cap = Spec.diffLock * (60f + 0.6f * axleTorque);
            float k = 0.5f * Mathf.Min(l.Inertia, r.Inertia) / h;
            float lockTorque = Mathf.Clamp(k * (l.Omega - r.Omega), -cap, cap);
            tauExt[li] -= lockTorque;
            tauExt[ri] += lockTorque;
        }

        void ApplyAerodynamics(Vector3 vel, Vector3 fwd, Vector3 up)
        {
            float speed = vel.magnitude;
            if (speed < 0.5f) return;
            Vector3 drag = -0.5f * AirDensity * Spec.dragCoefficient * Spec.frontalAreaM2 * speed * vel;
            Body.AddForceAtPosition(drag, transform.TransformPoint(new Vector3(0f, Spec.cgHeight + 0.12f, Body.centerOfMass.z)));
            float vf = Vector3.Dot(vel, fwd);
            float q = 0.5f * AirDensity * Spec.frontalAreaM2 * vf * vf;
            float hw = Spec.wheelbaseM * 0.5f;
            if (Spec.liftCoefficientFront != 0f)
                Body.AddForceAtPosition(up * (q * Spec.liftCoefficientFront), transform.TransformPoint(new Vector3(0f, 0.3f, hw)));
            if (Spec.liftCoefficientRear != 0f)
                Body.AddForceAtPosition(up * (q * Spec.liftCoefficientRear), transform.TransformPoint(new Vector3(0f, 0.3f, -hw)));
        }

        void OnCollisionEnter(Collision collision)
        {
            float impact = collision.relativeVelocity.magnitude;
            LastImpactSpeed = impact;
            if (OnImpact != null) OnImpact(collision, impact);
        }

        public Vector3 VelocityBeforeLastStep { get { return _prevVelocityForImpact; } }

        void OnDestroy()
        {
            OnImpact = null;
        }
    }
}
