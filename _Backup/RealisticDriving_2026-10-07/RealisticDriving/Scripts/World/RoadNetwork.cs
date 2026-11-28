using UnityEngine;

namespace RealisticDriving
{
    public enum Signal { Green, Yellow, Red }

    /// <summary>
    /// Grid road network: nodes are intersections, every edge is a two-way road with
    /// 'lanesPerDirection' lanes per direction. Right-hand traffic.
    /// Directions: 0 = North (+Z), 1 = East (+X), 2 = South (-Z), 3 = West (-X).
    /// </summary>
    public class RoadNetwork
    {
        public readonly int nodesX, nodesZ;
        public readonly float spacing, laneWidth, roadWidth;
        public readonly int lanesPerDirection;
        public readonly Vector3 origin;
        public const float SignalCycle = 30f;
        readonly float[] signalOffset;

        public static readonly Vector3[] DirVectors = { Vector3.forward, Vector3.right, Vector3.back, Vector3.left };
        public static readonly int[] DirDx = { 0, 1, 0, -1 };
        public static readonly int[] DirDz = { 1, 0, -1, 0 };

        public RoadNetwork(int nodesX, int nodesZ, float spacing, float laneWidth, int lanesPerDirection)
        {
            this.nodesX = nodesX;
            this.nodesZ = nodesZ;
            this.spacing = spacing;
            this.laneWidth = laneWidth;
            this.lanesPerDirection = lanesPerDirection;
            roadWidth = laneWidth * lanesPerDirection * 2f;
            origin = new Vector3(-(nodesX - 1) * spacing * 0.5f, 0f, -(nodesZ - 1) * spacing * 0.5f);
            signalOffset = new float[nodesX * nodesZ];
            for (int i = 0; i < signalOffset.Length; i++) signalOffset[i] = ProceduralTextures.Hash(i, 7, 3) * SignalCycle;
        }

        public float HalfExtentX => (nodesX - 1) * spacing * 0.5f + roadWidth * 0.5f;
        public float HalfExtentZ => (nodesZ - 1) * spacing * 0.5f + roadWidth * 0.5f;

        public Vector3 NodePos(int i, int j) => origin + new Vector3(i * spacing, 0f, j * spacing);

        public bool InBounds(int i, int j) => i >= 0 && j >= 0 && i < nodesX && j < nodesZ;

        public bool HasRoad(int i, int j, int dir) => InBounds(i + DirDx[dir], j + DirDz[dir]);

        public int RoadCount(int i, int j)
        {
            int c = 0;
            for (int d = 0; d < 4; d++) if (HasRoad(i, j, d)) c++;
            return c;
        }

        public bool IsSignalised(int i, int j) => RoadCount(i, j) == 4;

        public static Vector3 Right(int dir)
        {
            Vector3 d = DirVectors[dir];
            return new Vector3(d.z, 0f, -d.x);
        }

        /// <summary>Lateral offset from the road centre line for a lane (0 = inner lane next to the centre line).</summary>
        public Vector3 LaneOffset(int dir, int lane) => Right(dir) * (laneWidth * (lane + 0.5f));

        /// <summary>Point where a vehicle heading 'dir' into node (i,j) must stop.</summary>
        public Vector3 StopPoint(int i, int j, int dir, int lane)
        {
            return NodePos(i, j) - DirVectors[dir] * (roadWidth * 0.5f + 4.5f) + LaneOffset(dir, lane);
        }

        /// <summary>Point where a vehicle leaving node (i,j) in direction 'dir' starts its lane.</summary>
        public Vector3 ExitPoint(int i, int j, int dir, int lane)
        {
            return NodePos(i, j) + DirVectors[dir] * (roadWidth * 0.5f + 1.5f) + LaneOffset(dir, lane);
        }

        public Signal GetSignal(int i, int j, int approachDir, float time)
        {
            if (!IsSignalised(i, j)) return Signal.Green;
            float t = (time + signalOffset[i * nodesZ + j]) % SignalCycle;
            bool northSouth = approachDir == 0 || approachDir == 2;
            // 0-12 NS green, 12-15 NS yellow, 15-16 all red, 16-27 EW green, 27-30 EW yellow
            if (northSouth)
            {
                if (t < 12f) return Signal.Green;
                if (t < 15f) return Signal.Yellow;
                return Signal.Red;
            }
            if (t >= 16f && t < 27f) return Signal.Green;
            if (t >= 27f) return Signal.Yellow;
            return Signal.Red;
        }

        /// <summary>Closest lane-centre pose to a world position, keeping the given heading where possible.</summary>
        public void NearestLanePose(Vector3 pos, Vector3 forward, out Vector3 lanePos, out Quaternion rot)
        {
            Vector3 rel = pos - origin;
            int i = Mathf.Clamp(Mathf.RoundToInt(rel.x / spacing), 0, nodesX - 1);
            int j = Mathf.Clamp(Mathf.RoundToInt(rel.z / spacing), 0, nodesZ - 1);
            float dx = Mathf.Abs(rel.x - i * spacing);
            float dz = Mathf.Abs(rel.z - j * spacing);
            int dir;
            Vector3 p;
            if (dx < dz)
            {
                // on a north/south road
                dir = forward.z >= 0f ? 0 : 2;
                float z = Mathf.Clamp(rel.z, 0f, (nodesZ - 1) * spacing);
                float local = z - Mathf.Floor(z / spacing) * spacing;
                if (local < roadWidth || local > spacing - roadWidth) z = Mathf.Floor(z / spacing) * spacing + spacing * 0.5f;
                p = origin + new Vector3(i * spacing, 0f, Mathf.Min(z, (nodesZ - 1) * spacing - spacing * 0.5f));
            }
            else
            {
                dir = forward.x >= 0f ? 1 : 3;
                float x = Mathf.Clamp(rel.x, 0f, (nodesX - 1) * spacing);
                float local = x - Mathf.Floor(x / spacing) * spacing;
                if (local < roadWidth || local > spacing - roadWidth) x = Mathf.Floor(x / spacing) * spacing + spacing * 0.5f;
                p = origin + new Vector3(Mathf.Min(x, (nodesX - 1) * spacing - spacing * 0.5f), 0f, j * spacing);
            }
            lanePos = p + LaneOffset(dir, lanesPerDirection - 1);
            rot = Quaternion.LookRotation(DirVectors[dir]);
        }
    }
}
