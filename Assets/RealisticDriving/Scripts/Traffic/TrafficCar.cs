using UnityEngine;

namespace RealisticDriving
{
    /// <summary>
    /// AI-driven traffic car. Speed follows the Intelligent Driver Model (IDM) for car following,
    /// treating red lights, intersection conflicts and the player car as leaders to stop behind.
    /// The body is a dynamic rigidbody whose velocity is driven along the lane, so a collision with
    /// the player is a real two-body impact, after which the car becomes a free-sliding wreck.
    /// </summary>
    public sealed class TrafficCar : MonoBehaviour
    {
        // IDM parameters (typical urban driver)
        const float MaxAccel = 1.6f;
        const float ComfortDecel = 2.6f;
        const float TimeHeadway = 1.4f;
        const float MinGap = 2.5f;

        public TrafficManager Manager;
        public LanePath Path, PrevPath;
        public LanePath NextChoice;
        public float S;
        public float Speed;
        public float Cruise = 1f;
        public float Length = 4.6f;
        public float Wheelbase = 2.7f;
        public float WheelRadius = 0.33f;
        public bool Wrecked { get; private set; }
        public bool Braking { get; private set; }
        public int PrototypeIndex;
        public float WreckTime;

        Rigidbody _rb;
        BoxCollider _box;
        Transform[] _pivots, _spins;
        float _spin;
        float _steer;
        Quaternion _lastRot;
        MeshRenderer _tail;
        float _waitTime;

        public Rigidbody Body { get { return _rb; } }
        public Vector3 Velocity { get { return _rb != null ? _rb.linearVelocity : Vector3.zero; } }

        public void Setup(TrafficManager mgr, Transform[] pivots, Transform[] spins, float length, float wheelbase, float wheelRadius, float mass, MeshRenderer tail)
        {
            Manager = mgr;
            _pivots = pivots;
            _spins = spins;
            Length = length;
            Wheelbase = wheelbase;
            WheelRadius = wheelRadius;
            _tail = tail;
            _rb = GetComponent<Rigidbody>();
            if (_rb == null) _rb = gameObject.AddComponent<Rigidbody>();
            _rb.mass = mass;
            _rb.interpolation = RigidbodyInterpolation.Interpolate;
            _rb.collisionDetectionMode = CollisionDetectionMode.Discrete;
            _box = GetComponent<BoxCollider>();
        }

        public void Place(LanePath path, float s, float speed)
        {
            Wrecked = false;
            WreckTime = 0f;
            Path = path;
            PrevPath = null;
            S = s;
            Speed = speed;
            Cruise = Random.Range(0.85f, 1.08f);
            NextChoice = ChooseNext(path);
            path.Cars.Add(this);
            Vector3 pos; Quaternion rot;
            Pose(out pos, out rot);
            transform.SetPositionAndRotation(pos, rot);
            _rb.isKinematic = false;
            _rb.position = pos;
            _rb.rotation = rot;
            _rb.linearVelocity = rot * Vector3.forward * speed;
            _rb.angularVelocity = Vector3.zero;
            _rb.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
            if (_box != null) _box.sharedMaterial = Manager.SlideMaterial;
            _lastRot = rot;
        }

        public void Remove()
        {
            if (Path != null) Path.Cars.Remove(this);
            Path = null;
        }

        static LanePath ChooseNext(LanePath p)
        {
            if (p == null || p.Next.Count == 0) return null;
            if (p.Next.Count == 1) return p.Next[0];
            float total = 0f;
            foreach (var n in p.Next) total += Weight(n);
            float r = Random.value * total;
            foreach (var n in p.Next)
            {
                r -= Weight(n);
                if (r <= 0f) return n;
            }
            return p.Next[p.Next.Count - 1];
        }

        static float Weight(LanePath c)
        {
            if (c.Kind != PathKind.Connector) return 1f;
            return c.Turn == TurnType.Straight ? 0.6f : c.Turn == TurnType.Right ? 0.25f : 0.18f;
        }

        // ------------------------------------------------------------------ simulation

        public void Simulate(float dt, VehicleController player)
        {
            if (Wrecked || Path == null)
            {
                if (Wrecked) WreckTime += dt;
                return;
            }

            float v0 = Path.SpeedLimit * Cruise;
            float gap = float.MaxValue, leaderSpeed = 0f;

            // Slow down ahead of lower-speed paths (turns) and curvature.
            float toEnd = Path.Closed ? float.MaxValue : Path.Length - S;
            if (NextChoice != null && !Path.Closed)
            {
                float vNext = NextChoice.SpeedLimit * Cruise;
                if (vNext < v0) v0 = Mathf.Min(v0, Mathf.Sqrt(vNext * vNext + 2f * ComfortDecel * Mathf.Max(0f, toEnd - 2f)));
            }
            if (Path.Kind != PathKind.Lane)
            {
                float k = Path.CurvatureAt(S + Mathf.Max(5f, Speed));
                if (k > 0.002f) v0 = Mathf.Min(v0, Mathf.Sqrt(3f / k));
            }

            // Leader on the same path and beyond.
            FindLeader(ref gap, ref leaderSpeed);

            // Signals and intersection rules at the end of a lane.
            if (Path.Kind == PathKind.Lane && NextChoice != null && Manager.Signals != null)
            {
                float stopGap = toEnd - Length * 0.5f;
                bool mustStop = false;
                var state = Manager.Signals.GetState(Path.Node, Path.Axis);
                if (state == SignalState.Red) mustStop = stopGap > -0.5f;
                else if (state == SignalState.Yellow) mustStop = stopGap > Speed * Speed / (2f * 3.2f) + 1f;
                if (!mustStop && stopGap < 12f)
                {
                    // Don't enter the box if the exit lane is backed up.
                    var target = NextChoice.Target;
                    if (target != null && !target.Closed && FirstCarS(target) < Length + 4f) mustStop = true;
                    // Unprotected left turn: yield to oncoming traffic.
                    if (NextChoice.Turn == TurnType.Left && OncomingTraffic()) mustStop = true;
                }
                if (mustStop && stopGap < gap) { gap = Mathf.Max(0.01f, stopGap); leaderSpeed = 0f; }
            }

            // The player's car.
            if (player != null && player.Body != null)
            {
                Vector3 rel = player.Body.position - _rb.position;
                Vector3 fwd = transform.forward;
                float ahead = Vector3.Dot(rel, fwd);
                float lateral = Vector3.Dot(rel, transform.right);
                float laneHalf = Path.Kind == PathKind.Connector ? 2.6f : 2.0f;
                if (ahead > 0f && ahead < 55f && Mathf.Abs(lateral) < laneHalf)
                {
                    float pg = ahead - Length * 0.5f - player.Spec.lengthM * 0.5f;
                    if (pg < gap) { gap = Mathf.Max(0.01f, pg); leaderSpeed = Mathf.Max(0f, Vector3.Dot(player.Body.linearVelocity, fwd)); }
                }
            }

            // IDM acceleration.
            float v = Speed;
            float accel;
            float freeTerm = 1f - Mathf.Pow(v / Mathf.Max(0.5f, v0), 4f);
            if (gap < float.MaxValue * 0.5f)
            {
                float dv = v - leaderSpeed;
                float sStar = MinGap + Mathf.Max(0f, v * TimeHeadway + v * dv / (2f * Mathf.Sqrt(MaxAccel * ComfortDecel)));
                accel = MaxAccel * (freeTerm - (sStar / Mathf.Max(0.1f, gap)) * (sStar / Mathf.Max(0.1f, gap)));
            }
            else accel = MaxAccel * freeTerm;
            accel = Mathf.Clamp(accel, -9f, MaxAccel);
            Braking = accel < -0.8f || (v < 0.3f && gap < 6f);
            Speed = Mathf.Max(0f, v + accel * dt);
            if (Speed < 0.05f && accel <= 0f) Speed = 0f;
            _waitTime = Speed < 0.1f ? _waitTime + dt : 0f;

            Advance(Speed * dt);

            // Drive the rigidbody onto the lane.
            Vector3 pos; Quaternion rot;
            Pose(out pos, out rot);
            Vector3 cur = _rb.position;
            Vector3 vel = (pos - cur) / dt;
            vel.y = _rb.linearVelocity.y;
            if ((pos - cur).sqrMagnitude > 25f) { _rb.position = pos; vel = rot * Vector3.forward * Speed; }
            _rb.linearVelocity = vel;
            _rb.MoveRotation(rot);

            float yawRate = Mathf.DeltaAngle(_lastRot.eulerAngles.y, rot.eulerAngles.y) / dt;
            _lastRot = rot;
            float targetSteer = Speed > 0.5f ? Mathf.Atan(Wheelbase * yawRate * Mathf.Deg2Rad / Speed) * Mathf.Rad2Deg : _steer;
            _steer = Mathf.Lerp(_steer, Mathf.Clamp(targetSteer, -35f, 35f), dt * 6f);
            _spin = Mathf.Repeat(_spin + Speed / Mathf.Max(0.2f, WheelRadius) * dt * Mathf.Rad2Deg, 360f);
        }

        void Advance(float ds)
        {
            S += ds;
            int guard = 0;
            while (!Path.Closed && S > Path.Length && guard++ < 4)
            {
                var next = NextChoice ?? (Path.Next.Count > 0 ? Path.Next[0] : null);
                if (next == null) { S = Path.Length; Speed = 0f; return; }
                S -= Path.Length;
                Path.Cars.Remove(this);
                PrevPath = Path;
                Path = next;
                Path.Cars.Add(this);
                NextChoice = ChooseNext(Path);
            }
            if (Path.Closed) S = Path.Wrap(S);
        }

        Vector3 Sample(float s)
        {
            if (Path.Closed) return Path.PointAt(s);
            if (s > Path.Length)
            {
                var n = NextChoice ?? (Path.Next.Count > 0 ? Path.Next[0] : null);
                if (n != null) return n.PointAt(Mathf.Min(s - Path.Length, n.Length));
                return Path.PointAt(Path.Length) + Path.TangentAt(Path.Length) * (s - Path.Length);
            }
            if (s < 0f)
            {
                if (PrevPath != null) return PrevPath.PointAt(Mathf.Max(0f, PrevPath.Length + s));
                return Path.PointAt(0f) + Path.TangentAt(0f) * s;
            }
            return Path.PointAt(s);
        }

        void Pose(out Vector3 pos, out Quaternion rot)
        {
            Vector3 rear = Sample(S - Wheelbase * 0.5f), front = Sample(S + Wheelbase * 0.5f);
            Vector3 dir = front - rear;
            dir.y = 0f;
            if (dir.sqrMagnitude < 1e-4f) dir = Path.TangentAt(S);
            rot = Quaternion.LookRotation(dir.normalized, Vector3.up);
            pos = (rear + front) * 0.5f;
            pos.y = 0f;
        }

        void FindLeader(ref float gap, ref float leaderSpeed)
        {
            float best = float.MaxValue;
            TrafficCar bestCar = null;
            foreach (var c in Path.Cars)
            {
                if (c == this || c.Wrecked) continue;
                float d = c.S - S;
                if (Path.Closed && d < 0f) d += Path.Length;
                if (d > 0f && d < best) { best = d; bestCar = c; }
            }
            if (bestCar == null && !Path.Closed)
            {
                float offset = Path.Length - S;
                var p = NextChoice;
                int depth = 0;
                while (p != null && bestCar == null && offset < 70f && depth++ < 3)
                {
                    foreach (var c in p.Cars)
                    {
                        if (c == this || c.Wrecked) continue;
                        float d = offset + c.S;
                        if (d < best) { best = d; bestCar = c; }
                    }
                    offset += p.Length;
                    p = p.Kind == PathKind.Connector ? p.Target : (p.Next.Count > 0 ? p.Next[0] : null);
                }
            }
            if (bestCar != null)
            {
                float g = best - (Length + bestCar.Length) * 0.5f;
                if (g < gap) { gap = g; leaderSpeed = bestCar.Speed; }
            }
            // Wrecks block the lane too.
            foreach (var w in Manager.Wrecks)
            {
                Vector3 rel = w.Body.position - _rb.position;
                float ahead = Vector3.Dot(rel, transform.forward);
                if (ahead > 0f && ahead < 40f && Mathf.Abs(Vector3.Dot(rel, transform.right)) < 2.4f)
                {
                    float g = ahead - Length;
                    if (g < gap) { gap = Mathf.Max(0.01f, g); leaderSpeed = 0f; }
                }
            }
        }

        static float FirstCarS(LanePath p)
        {
            float min = float.MaxValue;
            foreach (var c in p.Cars) if (!c.Wrecked && c.S < min) min = c.S;
            return min;
        }

        bool OncomingTraffic()
        {
            if (_waitTime > 12f) return false; // eventually creep through, like real drivers
            foreach (var lane in Manager.Network.OpposingLanes(Path.Node, Path.Travel))
            {
                foreach (var c in lane.Cars)
                    if (!c.Wrecked && lane.Length - c.S < 45f && c.Speed > 1f) return true;
                foreach (var con in lane.Next)
                    if (con.Turn == TurnType.Straight)
                        foreach (var c in con.Cars) if (!c.Wrecked) return true;
            }
            return false;
        }

        // ------------------------------------------------------------------ visuals & collisions

        void LateUpdate()
        {
            if (_pivots == null) return;
            for (int i = 0; i < _pivots.Length; i++)
            {
                if (_pivots[i] == null) continue;
                if (i < 2) _pivots[i].localRotation = Quaternion.Euler(0f, Wrecked ? 0f : _steer, 0f);
                if (_spins[i] != null) _spins[i].localRotation = Quaternion.Euler(_spin, 0f, 0f);
            }
            if (_tail != null && Manager != null)
            {
                var mat = Braking && !Wrecked ? Manager.TailBrake : Manager.TailNormal;
                if (_tail.sharedMaterial != mat) _tail.sharedMaterial = mat;
            }
        }

        void OnCollisionEnter(Collision c)
        {
            if (Wrecked) return;
            var other = c.rigidbody;
            if (other == null) return;
            bool player = other.GetComponent<VehicleController>() != null;
            var otherTraffic = other.GetComponent<TrafficCar>();
            bool otherWreck = otherTraffic != null && otherTraffic.Wrecked;
            if (!player && !otherWreck) return;
            if (c.relativeVelocity.magnitude > 2.5f) BecomeWreck();
            else Speed = 0f;
        }

        public void BecomeWreck()
        {
            if (Wrecked) return;
            Wrecked = true;
            WreckTime = 0f;
            Braking = false;
            if (Path != null) Path.Cars.Remove(this);
            _rb.constraints = RigidbodyConstraints.None;
            if (_box != null) _box.sharedMaterial = Manager.WreckMaterial;
            Manager.RegisterWreck(this);
        }
    }
}
