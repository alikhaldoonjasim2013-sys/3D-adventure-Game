using System.Collections.Generic;
using UnityEngine;

namespace RealisticDriving
{
    public enum PathKind { Lane, Connector, Loop }
    public enum TurnType { Straight, Right, Left }

    /// <summary>A drivable centreline: a lane between intersections, a turn path inside one, or a highway loop lane.</summary>
    public sealed class LanePath
    {
        public int Id;
        public PathKind Kind;
        public Vector3[] Points;
        public float[] Cum;
        public float Length;
        public bool Closed;
        public int Node = -1;            // lane: intersection at its end; connector: intersection it crosses
        public int Axis;                 // 0 = travelling along Z, 1 = along X
        public Vector3 Travel;           // lanes: travel direction
        public int LaneIndex, LanesInDir;
        public TurnType Turn;
        public float SpeedLimit = 13.9f;
        public LanePath Target;          // connector -> lane it feeds
        public LanePath Source;          // connector <- lane it comes from
        public readonly List<LanePath> Next = new List<LanePath>();
        public readonly List<TrafficCar> Cars = new List<TrafficCar>();

        public void Finish()
        {
            Cum = new float[Points.Length];
            for (int i = 1; i < Points.Length; i++) Cum[i] = Cum[i - 1] + Vector3.Distance(Points[i - 1], Points[i]);
            Length = Cum[Points.Length - 1] + (Closed ? Vector3.Distance(Points[Points.Length - 1], Points[0]) : 0f);
        }

        int Segment(float s)
        {
            int lo = 0, hi = Points.Length - 1;
            while (hi - lo > 1)
            {
                int mid = (lo + hi) >> 1;
                if (Cum[mid] <= s) lo = mid; else hi = mid;
            }
            return lo;
        }

        public float Wrap(float s)
        {
            if (!Closed) return Mathf.Clamp(s, 0f, Length);
            s %= Length;
            return s < 0f ? s + Length : s;
        }

        public Vector3 PointAt(float s)
        {
            s = Wrap(s);
            int n = Points.Length;
            if (Closed && s >= Cum[n - 1])
            {
                float segLen = Length - Cum[n - 1];
                return Vector3.Lerp(Points[n - 1], Points[0], segLen > 0f ? (s - Cum[n - 1]) / segLen : 0f);
            }
            int i = Segment(s);
            float len = Cum[i + 1] - Cum[i];
            return Vector3.Lerp(Points[i], Points[i + 1], len > 1e-5f ? (s - Cum[i]) / len : 0f);
        }

        public Vector3 TangentAt(float s)
        {
            Vector3 a = PointAt(s - 0.5f), b = PointAt(s + 0.5f);
            Vector3 d = b - a;
            return d.sqrMagnitude > 1e-6f ? d.normalized : (Points.Length > 1 ? (Points[1] - Points[0]).normalized : Vector3.forward);
        }

        /// <summary>Approximate curvature (1/m) around s, used to slow down for turns.</summary>
        public float CurvatureAt(float s)
        {
            Vector3 t0 = TangentAt(s - 3f), t1 = TangentAt(s + 3f);
            return Vector3.Angle(t0, t1) * Mathf.Deg2Rad / 6f;
        }
    }

    /// <summary>Lane graph of the city grid and the ring highway, used by the AI traffic.</summary>
    public sealed class RoadNetwork
    {
        public readonly List<LanePath> All = new List<LanePath>();
        public readonly List<LanePath> SpawnLanes = new List<LanePath>();
        readonly Dictionary<long, LanePath> _laneStarts = new Dictionary<long, LanePath>();
        readonly Dictionary<int, List<LanePath>> _incoming = new Dictionary<int, List<LanePath>>();
        readonly CityLayout _layout;

        public const float CitySpeed = 13.9f;     // 50 km/h
        public const float AvenueSpeed = 16.7f;   // 60 km/h
        public const float HighwaySpeed = 29f;    // ~105 km/h

        public RoadNetwork(CityLayout layout)
        {
            _layout = layout;
            BuildGridLanes();
            BuildConnectors();
            BuildHighwayLanes();
        }

        public int NodeIndex(int xi, int zi) { return xi * _layout.Lines + zi; }

        static int DirIndex(Vector3 t)
        {
            if (t.z > 0.5f) return 0;
            if (t.z < -0.5f) return 1;
            if (t.x > 0.5f) return 2;
            return 3;
        }

        static long Key(int node, int dir, int lane) { return ((long)node << 16) | ((long)dir << 8) | (long)lane; }

        LanePath NewPath(PathKind kind, params Vector3[] pts)
        {
            var p = new LanePath { Id = All.Count, Kind = kind, Points = pts };
            p.Finish();
            All.Add(p);
            return p;
        }

        void BuildGridLanes()
        {
            var L = _layout;
            int lines = L.Lines;
            float cw = CityLayout.CrosswalkDepth;
            for (int axis = 0; axis < 2; axis++)
                for (int i = 0; i < lines; i++)
                {
                    int lanes = L.LanesPerDir[i];
                    float speed = L.IsAvenue[i] ? AvenueSpeed : CitySpeed;
                    for (int j = 0; j < lines - 1; j++)
                    {
                        float a0 = L.RoadCenter[j] + L.RoadWidth[j] * 0.5f;
                        float a1 = L.RoadCenter[j + 1] - L.RoadWidth[j + 1] * 0.5f;
                        for (int dir = 0; dir < 2; dir++)
                        {
                            Vector3 travel = axis == 0 ? (dir == 0 ? Vector3.forward : Vector3.back) : (dir == 0 ? Vector3.right : Vector3.left);
                            Vector3 right = Vector3.Cross(Vector3.up, travel);
                            float startAlong = dir == 0 ? a0 : a1;
                            float endAlong = dir == 0 ? a1 - cw - 0.4f : a0 + cw + 0.4f;
                            // Node at the end and at the start of this lane.
                            int endCross = dir == 0 ? j + 1 : j, startCross = dir == 0 ? j : j + 1;
                            int endNode = axis == 0 ? NodeIndex(i, endCross) : NodeIndex(endCross, i);
                            int startNode = axis == 0 ? NodeIndex(i, startCross) : NodeIndex(startCross, i);
                            for (int k = 0; k < lanes; k++)
                            {
                                float off = L.LaneOffset(i, k);
                                Vector3 baseStart = axis == 0 ? new Vector3(L.RoadCenter[i], 0f, startAlong) : new Vector3(startAlong, 0f, L.RoadCenter[i]);
                                Vector3 baseEnd = axis == 0 ? new Vector3(L.RoadCenter[i], 0f, endAlong) : new Vector3(endAlong, 0f, L.RoadCenter[i]);
                                var p = NewPath(PathKind.Lane, baseStart + right * off, baseEnd + right * off);
                                p.Node = endNode;
                                p.Axis = axis;
                                p.Travel = travel;
                                p.LaneIndex = k;
                                p.LanesInDir = lanes;
                                p.SpeedLimit = speed;
                                _laneStarts[Key(startNode, DirIndex(travel), k)] = p;
                                List<LanePath> inc;
                                if (!_incoming.TryGetValue(endNode, out inc)) { inc = new List<LanePath>(); _incoming[endNode] = inc; }
                                inc.Add(p);
                                if (p.Length > 20f) SpawnLanes.Add(p);
                            }
                        }
                    }
                }
        }

        void BuildConnectors()
        {
            foreach (var kv in _incoming)
            {
                int node = kv.Key;
                foreach (var lane in kv.Value)
                {
                    Vector3 t = lane.Travel;
                    Vector3 r = Vector3.Cross(Vector3.up, t);
                    // Straight on, same lane.
                    LanePath target;
                    if (_laneStarts.TryGetValue(Key(node, DirIndex(t), lane.LaneIndex), out target))
                        AddConnector(lane, target, TurnType.Straight, node);
                    // Right turn from the kerb lane into the kerb lane.
                    if (lane.LaneIndex == lane.LanesInDir - 1)
                        for (int k = 3; k >= 0; k--)
                            if (_laneStarts.TryGetValue(Key(node, DirIndex(r), k), out target)) { AddConnector(lane, target, TurnType.Right, node); break; }
                    // Left turn from the inner lane into the inner lane.
                    if (lane.LaneIndex == 0 && _laneStarts.TryGetValue(Key(node, DirIndex(-r), 0), out target))
                        AddConnector(lane, target, TurnType.Left, node);
                    // Dead ends at the city edge: let any lane turn so no car gets stranded.
                    if (lane.Next.Count == 0)
                    {
                        if (_laneStarts.TryGetValue(Key(node, DirIndex(r), lane.LaneIndex), out target) ||
                            _laneStarts.TryGetValue(Key(node, DirIndex(r), 1), out target) ||
                            _laneStarts.TryGetValue(Key(node, DirIndex(r), 0), out target))
                            AddConnector(lane, target, TurnType.Right, node);
                        if (_laneStarts.TryGetValue(Key(node, DirIndex(-r), 0), out target))
                            AddConnector(lane, target, TurnType.Left, node);
                    }
                }
            }
        }

        void AddConnector(LanePath from, LanePath to, TurnType turn, int node)
        {
            Vector3 p0 = from.Points[from.Points.Length - 1];
            Vector3 p3 = to.Points[0];
            Vector3 t0 = from.Travel, t1 = to.Travel;
            Vector3[] pts;
            if (turn == TurnType.Straight) pts = new[] { p0, p3 };
            else
            {
                float d = Vector3.Distance(p0, p3) * 0.5f;
                Vector3 p1 = p0 + t0 * d, p2 = p3 - t1 * d;
                const int n = 14;
                pts = new Vector3[n + 1];
                for (int i = 0; i <= n; i++)
                {
                    float u = i / (float)n, iu = 1f - u;
                    pts[i] = iu * iu * iu * p0 + 3f * iu * iu * u * p1 + 3f * iu * u * u * p2 + u * u * u * p3;
                }
            }
            var c = NewPath(PathKind.Connector, pts);
            c.Node = node;
            c.Axis = from.Axis;
            c.Turn = turn;
            c.Target = to;
            c.Source = from;
            c.SpeedLimit = turn == TurnType.Straight ? from.SpeedLimit : 6.5f;
            c.Next.Add(to);
            from.Next.Add(c);
        }

        void BuildHighwayLanes()
        {
            var L = _layout;
            var center = L.HighwayCenterline(0f, 5f);
            int n = center.Count;
            var right = new Vector3[n];
            for (int i = 0; i < n; i++)
                right[i] = Vector3.Cross(Vector3.up, (center[(i + 1) % n] - center[(i - 1 + n) % n]).normalized);
            float cw = CityLayout.CarriagewayWidth;
            float off = CityLayout.HighwayMedian * 0.5f + cw * 0.5f;
            for (int carriage = 0; carriage < 2; carriage++)
                for (int k = 0; k < CityLayout.HighwayLanes; k++)
                {
                    float fromEdge = CityLayout.HighwayOuterShoulder + CityLayout.HighwayLaneWidth * (k + 0.5f);
                    float d = off + cw * 0.5f - fromEdge;
                    var pts = new Vector3[n];
                    for (int i = 0; i < n; i++)
                    {
                        // Inner carriageway runs clockwise on the inside; outer runs anticlockwise on the outside.
                        int src = carriage == 0 ? i : (n - 1 - i);
                        pts[i] = center[src] + right[src] * (carriage == 0 ? d : -d);
                    }
                    var p = NewPath(PathKind.Loop, pts);
                    p.Closed = true;
                    p.Finish();
                    p.SpeedLimit = HighwaySpeed;
                    p.LaneIndex = k;
                    p.LanesInDir = CityLayout.HighwayLanes;
                    p.Next.Add(p);
                    SpawnLanes.Add(p);
                }
        }

        /// <summary>Lanes approaching a node from the direction opposite to the given travel vector.</summary>
        public IEnumerable<LanePath> OpposingLanes(int node, Vector3 travel)
        {
            List<LanePath> inc;
            if (!_incoming.TryGetValue(node, out inc)) yield break;
            foreach (var l in inc)
                if (Vector3.Dot(l.Travel, travel) < -0.9f) yield return l;
        }
    }
}
