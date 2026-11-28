using UnityEngine;

namespace RealisticDriving
{
    /// <summary>
    /// Vehicle dynamics on top of Unity WheelColliders: engine/gearbox (Powertrain), limited-slip
    /// differentials, speed-sensitive Ackermann steering, ABS / traction control / stability control,
    /// aerodynamic drag + downforce, rolling resistance and anti-roll bars.
    /// Wheel order everywhere: 0 = FL, 1 = FR, 2 = RL, 3 = RR.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class CarController : MonoBehaviour
    {
        public struct WheelState
        {
            public bool grounded;
            public float slipRatio;     // (wheel surface speed - ground speed) / ground speed
            public float slipAngleDeg;  // lateral slip
            public float load;          // N
            public Vector3 point;
            public Vector3 normal;
            public Collider collider;
        }

        public CarSpec Spec { get; private set; }
        public Powertrain Powertrain { get; private set; }
        public CarInput Input { get; private set; }
        public CarVisual Visual { get; private set; }
        public Rigidbody Body { get; private set; }

        public readonly WheelCollider[] Wheels = new WheelCollider[4];
        public readonly WheelState[] State = new WheelState[4];
        readonly Transform[] wheelVisuals = new Transform[4];
        readonly Transform[] caliperVisuals = new Transform[4];
        readonly float[] wheelRadius = new float[4];

        public bool TcsEnabled = true;
        public bool AbsEnabled = true;
        public bool EscEnabled = true;
        public bool ControlsEnabled = true;

        public bool TcsActive { get; private set; }
        public bool AbsActive { get; private set; }
        public bool EscActive { get; private set; }
        public float ForwardSpeed { get; private set; }
        public float SpeedKmh { get; private set; }
        public float SteerAngle { get; private set; }
        public float BrakeInput { get; private set; }
        public float ThrottleInput { get; private set; }
        public float LateralG { get; private set; }
        public float LongitudinalG { get; private set; }
        public float SideSlipDeg { get; private set; }
        public bool Grounded { get; private set; }

        public float FrontAxleZ { get; private set; }
        public float RearAxleZ { get; private set; }

        float tcsFactor = 1f;
        float reverseTimer;
        float rearGrip = 1f;
        float springRate;
        Vector3 lastLocalVelocity;
        Quaternion steeringWheelRest;
        WheelFrictionCurve fwdBase, sideBase;
        float maxBrakeFront, maxBrakeRear;
        readonly float[] escBrake = new float[4];

        const float AirDensity = 1.225f;
        const float RollingResistance = 0.013f;

        public void Initialize(CarSpec spec, CarVisual visual, WheelCollider[] wheels, Transform[] wheelVis, Transform[] calipers, float frontAxleZ, float rearAxleZ)
        {
            Spec = spec;
            Visual = visual;
            Body = GetComponent<Rigidbody>();
            Input = GetComponent<CarInput>();
            Powertrain = new Powertrain(spec);
            FrontAxleZ = frontAxleZ;
            RearAxleZ = rearAxleZ;

            for (int i = 0; i < 4; i++)
            {
                Wheels[i] = wheels[i];
                wheelVisuals[i] = wheelVis[i];
                caliperVisuals[i] = calipers != null ? calipers[i] : null;
                wheelRadius[i] = wheels[i].radius;
            }
            if (visual != null && visual.steeringWheel != null) steeringWheelRest = visual.steeringWheel.localRotation;

            ConfigureBody();
            ConfigureWheels();
        }

        void ConfigureBody()
        {
            float m = Spec.massKg;
            Body.mass = m;
            Body.linearDamping = 0f;
            Body.angularDamping = 0.05f;
            Body.interpolation = RigidbodyInterpolation.Interpolate;
            Body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            Body.solverIterations = 12;
            Body.solverVelocityIterations = 4;
            Body.maxAngularVelocity = 20f;

            float comZ = RearAxleZ + Spec.wheelbaseM * Spec.frontWeight;
            Body.centerOfMass = new Vector3(0f, Spec.cgHeight, comZ);
            float L = Spec.lengthM, W = Spec.widthM, H = Spec.heightM;
            // realistic moments of inertia (a solid box overestimates them for a car)
            Body.inertiaTensor = new Vector3(m * (H * H + L * L) / 12f * 0.75f, m * (L * L + W * W) / 12f * 0.8f, m * (W * W + H * H) / 12f * 0.7f);
            Body.inertiaTensorRotation = Quaternion.identity;
        }

        void ConfigureWheels()
        {
            float g = Physics.gravity.magnitude;
            float grip = Spec.tyreGrip;
            fwdBase = new WheelFrictionCurve { extremumSlip = 0.35f, extremumValue = 1f, asymptoteSlip = 0.8f, asymptoteValue = 0.75f, stiffness = grip };
            sideBase = new WheelFrictionCurve { extremumSlip = 0.22f, extremumValue = 1f, asymptoteSlip = 0.55f, asymptoteValue = 0.78f, stiffness = grip };

            for (int i = 0; i < 4; i++)
            {
                bool front = i < 2;
                var wc = Wheels[i];
                float axleShare = front ? Spec.frontWeight : 1f - Spec.frontWeight;
                float cornerMass = Spec.massKg * axleShare * 0.5f;
                float omega = 2f * Mathf.PI * Spec.suspensionFrequency;
                float k = cornerMass * omega * omega;
                float c = 2f * 0.38f * Mathf.Sqrt(k * cornerMass);
                springRate = k;

                wc.mass = front ? 22f : 24f;
                wc.wheelDampingRate = 0.4f;
                wc.suspensionDistance = Spec.suspensionTravel;
                wc.forceAppPointDistance = 0.1f;
                wc.suspensionSpring = new JointSpring { spring = k, damper = c, targetPosition = 0.5f };
                wc.forwardFriction = fwdBase;
                wc.sidewaysFriction = sideBase;
            }
            Wheels[0].ConfigureVehicleSubsteps(6f, 15, 18);

            float rF = wheelRadius[0], rR = wheelRadius[2];
            // brakes able to exceed ~1.25 g of deceleration (tyre-limited), 62/38 bias
            maxBrakeFront = Spec.massKg * g * 1.25f * 0.62f * 0.5f * rF;
            maxBrakeRear = Spec.massKg * g * 1.25f * 0.38f * 0.5f * rR;
        }

        // ------------------------------------------------------------------ physics

        void FixedUpdate()
        {
            if (Spec == null || Body == null || Body.isKinematic) return;
            float dt = Time.fixedDeltaTime;

            Vector3 v = Body.linearVelocity;
            Vector3 localV = transform.InverseTransformDirection(v);
            ForwardSpeed = localV.z;
            SpeedKmh = v.magnitude * 3.6f;
            SideSlipDeg = Mathf.Abs(localV.z) > 2f ? Mathf.Atan2(localV.x, Mathf.Abs(localV.z)) * Mathf.Rad2Deg : 0f;

            Vector3 accel = (localV - lastLocalVelocity) / dt;
            lastLocalVelocity = localV;
            LateralG = Mathf.Lerp(LateralG, accel.x / 9.81f, 0.15f);
            LongitudinalG = Mathf.Lerp(LongitudinalG, accel.z / 9.81f, 0.15f);

            ReadWheelStates();

            float thrIn = ControlsEnabled && Input != null ? Input.Throttle : 0f;
            float brkIn = ControlsEnabled && Input != null ? Input.Brake : 0f;
            float steerIn = ControlsEnabled && Input != null ? Input.Steer : 0f;
            float handIn = ControlsEnabled && Input != null ? Input.Handbrake : 0f;

            // --- automatic forward / reverse selection
            if (Powertrain.Automatic)
            {
                int g = Powertrain.CurrentOrPendingGear;
                if (g >= 0)
                {
                    if (g == 0) Powertrain.ShiftTo(1);
                    if (ForwardSpeed < 0.7f && brkIn > 0.3f && thrIn < 0.05f) reverseTimer += dt; else reverseTimer = 0f;
                    if (reverseTimer > 0.35f) { Powertrain.ShiftTo(-1); reverseTimer = 0f; }
                }
                else
                {
                    if (ForwardSpeed > -0.7f && thrIn > 0.2f && brkIn < 0.05f) reverseTimer += dt; else reverseTimer = 0f;
                    if (reverseTimer > 0.12f) { Powertrain.ShiftTo(1); reverseTimer = 0f; }
                }
            }

            float throttle = thrIn, brake = brkIn;
            if (Powertrain.Automatic && Powertrain.CurrentOrPendingGear < 0)
            {
                throttle = brkIn;
                brake = thrIn;
            }
            ThrottleInput = throttle;
            BrakeInput = brake;

            // --- stability control
            float escCut = 1f;
            System.Array.Clear(escBrake, 0, 4);
            EscActive = false;
            float speed = v.magnitude;
            if (EscEnabled && speed > 7f && Grounded)
            {
                float yaw = Body.angularVelocity.y;
                float delta = SteerAngle * Mathf.Deg2Rad;
                float refYaw = ForwardSpeed * Mathf.Tan(delta) / Spec.wheelbaseM;
                float maxYaw = 9.81f * Spec.tyreGrip * 1.1f / Mathf.Max(5f, speed);
                refYaw = Mathf.Clamp(refYaw, -maxYaw, maxYaw);
                float err = yaw - refYaw;
                bool oversteer = (Mathf.Abs(yaw) > Mathf.Abs(refYaw) + 0.1f && Mathf.Sign(err) == Mathf.Sign(yaw)) || Mathf.Abs(SideSlipDeg) > 10f;
                if (oversteer && Mathf.Abs(err) > 0.06f)
                {
                    EscActive = true;
                    int outerFront = yaw > 0f ? 0 : 1;
                    escBrake[outerFront] = Mathf.Clamp(Mathf.Abs(err) * 3500f, 0f, maxBrakeFront * 0.6f);
                    escCut = Mathf.Clamp(1f - Mathf.Abs(err) * 1.2f, 0.25f, 1f);
                }
            }

            // --- traction control (driven wheels)
            float driveSign = Mathf.Sign(Powertrain.WheelTorque == 0 ? 1f : Powertrain.WheelTorque);
            float maxSpin = 0f;
            for (int i = 0; i < 4; i++)
            {
                if (!IsDriven(i) || !State[i].grounded) continue;
                maxSpin = Mathf.Max(maxSpin, State[i].slipRatio * driveSign);
            }
            if (TcsEnabled)
            {
                if (maxSpin > 0.18f && Mathf.Abs(ForwardSpeed) > 0.5f) tcsFactor = Mathf.MoveTowards(tcsFactor, 0.2f, 6f * dt);
                else tcsFactor = Mathf.MoveTowards(tcsFactor, 1f, 2.5f * dt);
            }
            else tcsFactor = 1f;
            TcsActive = tcsFactor < 0.95f && throttle > 0.1f;

            // --- engine
            float wheelRpm = DrivenWheelRpm();
            bool limiter = Spec.speedLimiterKmh > 0f && ForwardSpeed * 3.6f > Spec.speedLimiterKmh;
            float driveTorque = Powertrain.Step(dt, throttle * tcsFactor * escCut, wheelRpm, limiter);
            if (Powertrain.Automatic && Powertrain.Gear > 0) Powertrain.AutoShift(throttle, wheelRpm);
            ApplyDriveTorque(driveTorque);

            // --- brakes, ABS, handbrake, hill-hold
            AbsActive = false;
            bool hold = throttle < 0.02f && Mathf.Abs(ForwardSpeed) < 0.35f;
            for (int i = 0; i < 4; i++)
            {
                bool front = i < 2;
                float bt = brake * (front ? maxBrakeFront : maxBrakeRear);
                if (AbsEnabled && bt > 0f && State[i].grounded && Mathf.Abs(ForwardSpeed) > 2f)
                {
                    float lockSlip = State[i].slipRatio * Mathf.Sign(ForwardSpeed);
                    if (lockSlip < -0.16f)
                    {
                        bt *= 0.2f;
                        AbsActive = true;
                    }
                }
                bt += escBrake[i];
                if (!front && handIn > 0.1f) bt = Mathf.Max(bt, handIn * 5000f);
                if (hold) bt = Mathf.Max(bt, 900f);
                Wheels[i].brakeTorque = bt;
            }

            // rear grip drops with the handbrake to allow drifts
            float targetRearGrip = handIn > 0.5f && speed > 4f ? 0.62f : 1f;
            rearGrip = Mathf.MoveTowards(rearGrip, targetRearGrip, (targetRearGrip < rearGrip ? 4f : 1.2f) * dt);
            for (int i = 2; i < 4; i++)
            {
                var sf = sideBase;
                sf.stiffness = Spec.tyreGrip * rearGrip;
                Wheels[i].sidewaysFriction = sf;
            }

            ApplySteering(steerIn, dt, localV);
            ApplyAerodynamics(v);
            ApplyAntiRoll(0, 1);
            ApplyAntiRoll(2, 3);
        }

        bool IsDriven(int i)
        {
            switch (Spec.drivetrain)
            {
                case Drivetrain.FWD: return i < 2;
                case Drivetrain.RWD: return i >= 2;
                default: return true;
            }
        }

        float DrivenWheelRpm()
        {
            float sum = 0f;
            int n = 0;
            for (int i = 0; i < 4; i++)
            {
                if (!IsDriven(i)) continue;
                sum += Wheels[i].rpm;
                n++;
            }
            return n > 0 ? sum / n : 0f;
        }

        void ReadWheelStates()
        {
            Grounded = false;
            Vector3 fwd = transform.forward;
            for (int i = 0; i < 4; i++)
            {
                var wc = Wheels[i];
                var st = new WheelState();
                if (wc.GetGroundHit(out WheelHit hit))
                {
                    Grounded = true;
                    st.grounded = true;
                    st.load = hit.force;
                    st.point = hit.point;
                    st.normal = hit.normal;
                    st.collider = hit.collider;
                    Vector3 pv = Body.GetPointVelocity(hit.point);
                    Vector3 wheelFwd = Quaternion.AngleAxis(wc.steerAngle, transform.up) * fwd;
                    float groundSpeed = Vector3.Dot(pv, wheelFwd);
                    float lateral = Vector3.Dot(pv, Vector3.Cross(transform.up, wheelFwd));
                    float wheelSpeed = wc.rpm * 2f * Mathf.PI / 60f * wheelRadius[i];
                    st.slipRatio = (wheelSpeed - groundSpeed) / Mathf.Max(Mathf.Abs(groundSpeed), 2f);
                    st.slipAngleDeg = Mathf.Abs(groundSpeed) > 0.5f ? Mathf.Atan2(lateral, Mathf.Abs(groundSpeed)) * Mathf.Rad2Deg : 0f;
                }
                State[i] = st;
            }
        }

        void ApplyDriveTorque(float total)
        {
            float front = 0f, rear = 0f;
            switch (Spec.drivetrain)
            {
                case Drivetrain.FWD: front = total; break;
                case Drivetrain.RWD: rear = total; break;
                default:
                    // on-demand AWD: shift torque forward when the rear axle slips
                    float rearSpin = Mathf.Max(State[2].slipRatio, State[3].slipRatio) * Mathf.Sign(total == 0 ? 1 : total);
                    float share = Mathf.Clamp(Spec.frontTorqueShare + Mathf.Clamp01((rearSpin - 0.08f) * 3f) * 0.3f, 0f, 0.6f);
                    front = total * share;
                    rear = total * (1f - share);
                    break;
            }
            SplitAxle(0, 1, front);
            SplitAxle(2, 3, rear);
        }

        void SplitAxle(int l, int r, float torque)
        {
            float rl = Wheels[l].rpm, rr = Wheels[r].rpm;
            float diff = (rl - rr) / (Mathf.Abs(rl) + Mathf.Abs(rr) + 30f);
            float bias = Mathf.Clamp(diff * 4f, -1f, 1f) * 0.5f * Spec.limitedSlip;
            Wheels[l].motorTorque = torque * (0.5f - bias);
            Wheels[r].motorTorque = torque * (0.5f + bias);
        }

        void ApplySteering(float steerIn, float dt, Vector3 localV)
        {
            float vAbs = Mathf.Max(Mathf.Abs(ForwardSpeed), 0.1f);
            float limit = Spec.maxSteerAngle;
            if (vAbs > 3f)
            {
                // limit the commanded angle to roughly what the front tyres can use at this speed
                float gripAngle = Mathf.Rad2Deg * Mathf.Atan(Spec.wheelbaseM * 10.5f * Spec.tyreGrip / (vAbs * vAbs)) + 6.5f;
                limit = Mathf.Min(limit, gripAngle);
            }
            // allow full counter-steer when the car is sliding
            if (Mathf.Abs(SideSlipDeg) > 3f && Mathf.Sign(steerIn) == Mathf.Sign(localV.x))
                limit = Mathf.Min(Spec.maxSteerAngle, Mathf.Max(limit, Mathf.Abs(SideSlipDeg) + limit));

            float target = steerIn * limit;
            SteerAngle = Mathf.MoveTowards(SteerAngle, target, 220f * dt);

            // Ackermann geometry
            float a = SteerAngle;
            float inner = a, outer = a;
            if (Mathf.Abs(a) > 0.1f)
            {
                float R = Spec.wheelbaseM / Mathf.Tan(Mathf.Abs(a) * Mathf.Deg2Rad);
                float half = Spec.trackFrontM * 0.5f;
                inner = Mathf.Atan(Spec.wheelbaseM / (R - half)) * Mathf.Rad2Deg * Mathf.Sign(a);
                outer = Mathf.Atan(Spec.wheelbaseM / (R + half)) * Mathf.Rad2Deg * Mathf.Sign(a);
            }
            // turning right (a > 0): right wheel (FR) is inner
            Wheels[0].steerAngle = a > 0 ? outer : inner;
            Wheels[1].steerAngle = a > 0 ? inner : outer;
        }

        void ApplyAerodynamics(Vector3 v)
        {
            float speed = v.magnitude;
            if (speed < 0.1f) return;
            Body.AddForce(-v * speed * 0.5f * AirDensity * Spec.dragCoefficient * Spec.frontalArea);
            float down = 0.5f * AirDensity * Spec.downforceCoefficient * ForwardSpeed * ForwardSpeed;
            Vector3 up = transform.up;
            Body.AddForceAtPosition(-up * down * 0.42f, transform.TransformPoint(new Vector3(0, 0, FrontAxleZ)));
            Body.AddForceAtPosition(-up * down * 0.58f, transform.TransformPoint(new Vector3(0, 0, RearAxleZ)));
            if (Grounded && speed > 0.5f)
                Body.AddForce(-v / speed * RollingResistance * Body.mass * 9.81f);
        }

        void ApplyAntiRoll(int l, int r)
        {
            var wl = Wheels[l];
            var wr = Wheels[r];
            float travelL = 1f, travelR = 1f;
            bool gl = wl.GetGroundHit(out WheelHit hl);
            bool gr = wr.GetGroundHit(out WheelHit hr);
            if (gl) travelL = (-wl.transform.InverseTransformPoint(hl.point).y - wl.radius) / wl.suspensionDistance;
            if (gr) travelR = (-wr.transform.InverseTransformPoint(hr.point).y - wr.radius) / wr.suspensionDistance;
            float stiffness = springRate * Spec.suspensionTravel * (l == 0 ? 0.9f : 0.7f);
            float force = (travelL - travelR) * stiffness;
            if (gl) Body.AddForceAtPosition(wl.transform.up * -force, wl.transform.position);
            if (gr) Body.AddForceAtPosition(wr.transform.up * force, wr.transform.position);
        }

        // ------------------------------------------------------------------ visuals & misc

        void Update()
        {
            if (Spec == null) return;

            if (ControlsEnabled)
            {
                if (CarInput.Pressed(UnityEngine.InputSystem.Key.E) || CarInput.Pressed(UnityEngine.InputSystem.Key.LeftShift) || CarInput.PadPressed(p => p.rightShoulder))
                    ManualShift(+1);
                if (CarInput.Pressed(UnityEngine.InputSystem.Key.Q) || CarInput.Pressed(UnityEngine.InputSystem.Key.LeftCtrl) || CarInput.PadPressed(p => p.leftShoulder))
                    ManualShift(-1);
            }

            UpdateWheelVisuals();
            if (Visual != null && Visual.steeringWheel != null)
            {
                float ratio = 14f;
                Visual.steeringWheel.localRotation = steeringWheelRest * Quaternion.Euler(0, 0, -Mathf.Clamp(SteerAngle * ratio, -540f, 540f));
            }
        }

        void ManualShift(int dir)
        {
            if (Powertrain.Automatic)
            {
                // tapping a paddle switches to manual mode, like a real automatic
                Powertrain.Automatic = false;
            }
            if (dir > 0) Powertrain.ShiftUp(); else Powertrain.ShiftDown();
        }

        void UpdateWheelVisuals()
        {
            if (Body == null) return;
            Quaternion inv = Quaternion.Inverse(Body.rotation);
            for (int i = 0; i < 4; i++)
            {
                if (Wheels[i] == null || wheelVisuals[i] == null) continue;
                Wheels[i].GetWorldPose(out Vector3 pos, out Quaternion rot);
                Vector3 lp = inv * (pos - Body.position);
                wheelVisuals[i].localPosition = lp;
                wheelVisuals[i].localRotation = inv * rot;
                if (caliperVisuals[i] != null)
                {
                    caliperVisuals[i].localPosition = lp;
                    caliperVisuals[i].localRotation = Quaternion.Euler(0, Wheels[i].steerAngle, 0);
                }
            }
        }

        /// <summary>Puts the car back on its wheels at the given pose (used by the reset key).</summary>
        public void Teleport(Vector3 position, Quaternion rotation)
        {
            Body.linearVelocity = Vector3.zero;
            Body.angularVelocity = Vector3.zero;
            Body.position = position;
            Body.rotation = rotation;
            transform.SetPositionAndRotation(position, rotation);
            for (int i = 0; i < 4; i++)
            {
                Wheels[i].motorTorque = 0f;
                Wheels[i].brakeTorque = 0f;
            }
            Powertrain.ShiftTo(1);
            tcsFactor = 1f;
            if (Input != null) Input.ResetInputs();
        }
    }
}
