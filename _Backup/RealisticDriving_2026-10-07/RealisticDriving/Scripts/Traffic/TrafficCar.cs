using UnityEngine;

namespace RealisticDriving
{
    /// <summary>
    /// AI vehicle following lanes on the RoadNetwork. Obeys traffic signals, keeps distance to
    /// whatever is ahead (other traffic or the player), turns at intersections, and becomes a
    /// physical rigidbody when the player crashes into it.
    /// </summary>
    public class TrafficCar : MonoBehaviour
    {
        enum Phase { Segment, Turn }

        TrafficManager manager;
        RoadNetwork roads;
        Rigidbody body;
        Transform[] wheels;
        float wheelRadius, halfLength;
        Material tailMat, headMat;

        int nodeI, nodeJ, dir, lane;   // current segment leaves node (nodeI,nodeJ) heading 'dir'
        int nextDir, nextLane;
        Phase phase;
        Vector3 a, b, c;               // line a->b, or quadratic bezier a,c,b
        float pathLength, s;
        float speed, cruise;
        float stuckTimer, crashTimer;
        bool crashed;
        bool braking;

        public bool Crashed => crashed;
        public float Speed => speed;

        public void Initialize(TrafficManager mgr, RoadNetwork network, Transform[] wheelTransforms, float radius, float length, Material taillight, Material headlight)
        {
            manager = mgr;
            roads = network;
            wheels = wheelTransforms;
            wheelRadius = radius;
            halfLength = length * 0.5f;
            tailMat = taillight;
            headMat = headlight;
            body = GetComponent<Rigidbody>();
        }

        public void Place(int i, int j, int d, int ln, float startS)
        {
            crashed = false;
            crashTimer = 0f;
            stuckTimer = 0f;
            body.isKinematic = true;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            nodeI = i; nodeJ = j; dir = d; lane = ln;
            cruise = Random.Range(10.5f, 15.5f);
            speed = cruise * 0.7f;
            BeginSegment();
            s = Mathf.Min(startS, pathLength - 1f);
            Pose(out Vector3 p, out Quaternion r);
            transform.SetPositionAndRotation(p, r);
            body.position = p;
            body.rotation = r;
        }

        void BeginSegment()
        {
            phase = Phase.Segment;
            int ni = nodeI + RoadNetwork.DirDx[dir], nj = nodeJ + RoadNetwork.DirDz[dir];
            a = roads.ExitPoint(nodeI, nodeJ, dir, lane);
            b = roads.StopPoint(ni, nj, dir, lane);
            pathLength = Vector3.Distance(a, b);
            s = 0f;
            ChooseNext(ni, nj);
        }

        void ChooseNext(int ni, int nj)
        {
            int straight = dir, right = (dir + 1) % 4, left = (dir + 3) % 4;
            int preferredTurn = lane == roads.lanesPerDirection - 1 ? right : left;
            float r = Random.value;
            int choice = r < 0.6f ? straight : preferredTurn;
            if (!roads.HasRoad(ni, nj, choice)) choice = roads.HasRoad(ni, nj, straight) ? straight : (roads.HasRoad(ni, nj, preferredTurn) ? preferredTurn : (roads.HasRoad(ni, nj, right) ? right : left));
            nextDir = choice;
            if (choice == right) nextLane = roads.lanesPerDirection - 1;
            else if (choice == left) nextLane = 0;
            else nextLane = lane;
        }

        void BeginTurn()
        {
            int ni = nodeI + RoadNetwork.DirDx[dir], nj = nodeJ + RoadNetwork.DirDz[dir];
            phase = Phase.Turn;
            a = roads.StopPoint(ni, nj, dir, lane);
            b = roads.ExitPoint(ni, nj, nextDir, nextLane);
            if (nextDir == dir) c = (a + b) * 0.5f;
            else if (dir == 0 || dir == 2) c = new Vector3(a.x, 0f, b.z);
            else c = new Vector3(b.x, 0f, a.z);
            pathLength = 0f;
            Vector3 prev = a;
            for (int k = 1; k <= 12; k++)
            {
                Vector3 p = Bezier(k / 12f);
                pathLength += Vector3.Distance(prev, p);
                prev = p;
            }
            s = 0f;
        }

        Vector3 Bezier(float t)
        {
            float u = 1f - t;
            return u * u * a + 2f * u * t * c + t * t * b;
        }

        void Pose(out Vector3 pos, out Quaternion rot)
        {
            float t = Mathf.Clamp01(s / Mathf.Max(0.01f, pathLength));
            Vector3 fwd;
            if (phase == Phase.Segment)
            {
                pos = Vector3.Lerp(a, b, t);
                fwd = b - a;
            }
            else
            {
                pos = Bezier(t);
                fwd = 2f * (1f - t) * (c - a) + 2f * t * (b - c);
            }
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 1e-4f) fwd = RoadNetwork.DirVectors[dir];
            rot = Quaternion.LookRotation(fwd.normalized);
        }

        void FixedUpdate()
        {
            if (roads == null) return;
            float dt = Time.fixedDeltaTime;

            if (crashed)
            {
                crashTimer += dt;
                if (crashTimer > 12f) manager.RequestRespawn(this);
                return;
            }

            float desired = phase == Phase.Turn ? (nextDir == dir ? cruise : (nextDir == (dir + 1) % 4 ? 6f : 7.5f)) : cruise;

            // slow down ahead of turns
            if (phase == Phase.Segment && nextDir != dir)
            {
                float toTurn = pathLength - s;
                desired = Mathf.Min(desired, Mathf.Sqrt(7f * 7f + 2f * 2.5f * Mathf.Max(0f, toTurn)));
            }

            // traffic signals
            if (phase == Phase.Segment)
            {
                int ni = nodeI + RoadNetwork.DirDx[dir], nj = nodeJ + RoadNetwork.DirDz[dir];
                var sig = roads.GetSignal(ni, nj, dir, Time.time);
                float toStop = pathLength - s;
                float stopDist = speed * speed / (2f * 3.5f);
                if (sig == Signal.Red || (sig == Signal.Yellow && toStop > stopDist * 0.6f))
                {
                    if (toStop < 60f) desired = Mathf.Min(desired, Mathf.Sqrt(2f * 3.2f * Mathf.Max(0f, toStop - 0.6f)));
                }
            }

            // obstacle ahead (other cars or the player)
            float look = 5f + speed * 2.2f;
            Vector3 origin = transform.position + transform.forward * (halfLength - 0.2f) + Vector3.up * 0.8f;
            if (Physics.SphereCast(origin, 1.05f, transform.forward, out RaycastHit hit, look, manager.VehicleMask, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider.attachedRigidbody != body)
                {
                    float gap = hit.distance - 2.2f;
                    desired = Mathf.Min(desired, gap <= 0f ? 0f : Mathf.Sqrt(2f * 4f * gap));
                }
            }

            float accel = desired > speed ? 2.3f : 6.5f;
            braking = desired < speed - 0.3f || (speed < 0.2f && desired < 0.2f);
            speed = Mathf.MoveTowards(speed, desired, accel * dt);

            s += speed * dt;
            while (s >= pathLength)
            {
                float over = s - pathLength;
                if (phase == Phase.Segment) BeginTurn();
                else
                {
                    nodeI += RoadNetwork.DirDx[dir];
                    nodeJ += RoadNetwork.DirDz[dir];
                    dir = nextDir;
                    lane = nextLane;
                    BeginSegment();
                }
                s = over;
            }

            Pose(out Vector3 pos, out Quaternion rot);
            body.MovePosition(pos);
            body.MoveRotation(rot);

            stuckTimer = speed < 0.1f ? stuckTimer + dt : 0f;
            if (stuckTimer > 40f) manager.RequestRespawn(this);
        }

        void Update()
        {
            if (wheels != null && !crashed)
            {
                float deg = speed / wheelRadius * Mathf.Rad2Deg * Time.deltaTime;
                foreach (var w in wheels) if (w != null) w.Rotate(deg, 0f, 0f, Space.Self);
            }
            if (tailMat != null)
            {
                float night = WorldState.NightFactor;
                MaterialLibrary.SetEmission(tailMat, braking ? new Color(6f, 0.1f, 0.05f) : new Color(0.15f + 1.2f * night, 0.005f, 0.002f));
                MaterialLibrary.SetEmission(headMat, night > 0.5f ? new Color(7f, 7f, 7f) : new Color(0.8f, 0.8f, 0.85f));
            }
        }

        void OnCollisionEnter(Collision collision)
        {
            if (crashed) return;
            if (collision.rigidbody == null || collision.rigidbody.isKinematic) return;
            if (collision.relativeVelocity.magnitude < 2.5f) return;
            crashed = true;
            braking = true;
            body.isKinematic = false;
            body.linearVelocity = transform.forward * speed;
            speed = 0f;
        }
    }
}
