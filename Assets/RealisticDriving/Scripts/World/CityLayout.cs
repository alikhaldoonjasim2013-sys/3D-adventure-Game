using System.Collections.Generic;
using UnityEngine;

namespace RealisticDriving
{
    public enum BlockType { Downtown, Midrise, Residential, Park, Parking }

    /// <summary>
    /// Geometry of the procedural city: a grid of blocks crossed by two-lane-each-way streets and
    /// two central three-lane avenues, surrounded by a divided ring highway reached through four
    /// connector boulevards. Right-hand traffic (US-style markings).
    /// </summary>
    public sealed class CityLayout
    {
        public const float LaneWidth = 3.5f;
        public const float StreetWidth = 14f;
        public const float AvenueMedian = 3f;
        public const float AvenueWidth = LaneWidth * 6f + AvenueMedian;
        public const float SidewalkWidth = 4.5f;
        public const float CurbHeight = 0.15f;
        public const float CrosswalkDepth = 4f;
        public const float HighwayLaneWidth = 3.75f;
        public const int HighwayLanes = 3;
        public const float HighwayOuterShoulder = 2.5f;
        public const float HighwayInnerShoulder = 1.0f;
        public const float HighwayMedian = 3f;
        public const float CarriagewayWidth = HighwayOuterShoulder + HighwayLanes * HighwayLaneWidth + HighwayInnerShoulder;
        public const float HighwayWidth = CarriagewayWidth * 2f + HighwayMedian;

        public readonly int Blocks;
        public readonly float BlockSize;
        public readonly float[] RoadCenter;   // same values on both axes
        public readonly float[] RoadWidth;
        public readonly int[] LanesPerDir;
        public readonly bool[] IsAvenue;
        public readonly float Extent;         // half size of the grid including outer roads
        public readonly BlockType[,] Types;
        public readonly float HighwayHalf;    // centreline half size of the highway loop
        public readonly float HighwayCorner;  // corner radius of the loop centreline
        public readonly int AvenueIndex;
        public readonly int Seed;

        public CityLayout(int blocks = 8, float blockSize = 90f, int seed = 1234)
        {
            Blocks = blocks;
            BlockSize = blockSize;
            Seed = seed;
            int lines = blocks + 1;
            RoadCenter = new float[lines];
            RoadWidth = new float[lines];
            LanesPerDir = new int[lines];
            IsAvenue = new bool[lines];
            AvenueIndex = blocks / 2;
            float total = 0f;
            for (int i = 0; i < lines; i++)
            {
                IsAvenue[i] = i == AvenueIndex;
                RoadWidth[i] = IsAvenue[i] ? AvenueWidth : StreetWidth;
                LanesPerDir[i] = IsAvenue[i] ? 3 : 2;
                total += RoadWidth[i];
            }
            total += blocks * blockSize;
            float pos = -total * 0.5f;
            for (int i = 0; i < lines; i++)
            {
                RoadCenter[i] = pos + RoadWidth[i] * 0.5f;
                pos += RoadWidth[i] + blockSize;
            }
            // Re-centre so the avenue sits exactly at 0.
            float shift = RoadCenter[AvenueIndex];
            for (int i = 0; i < lines; i++) RoadCenter[i] -= shift;
            Extent = Mathf.Max(Mathf.Abs(RoadCenter[0] - RoadWidth[0] * 0.5f), RoadCenter[lines - 1] + RoadWidth[lines - 1] * 0.5f);
            HighwayHalf = Extent + 175f;
            HighwayCorner = 170f;

            Types = new BlockType[blocks, blocks];
            var rnd = new FastRandom(seed);
            for (int x = 0; x < blocks; x++)
                for (int z = 0; z < blocks; z++)
                {
                    Vector2 c = BlockCenter(x, z);
                    float d = Mathf.Max(Mathf.Abs(c.x), Mathf.Abs(c.y)) / Extent;
                    BlockType t = d < 0.38f ? BlockType.Downtown : d < 0.72f ? BlockType.Midrise : BlockType.Residential;
                    Types[x, z] = t;
                }
            // A central-ish park and a few scattered parks / parking lots.
            Types[Mathf.Clamp(AvenueIndex - 2, 0, blocks - 1), Mathf.Clamp(AvenueIndex + 1, 0, blocks - 1)] = BlockType.Park;
            Types[Mathf.Clamp(AvenueIndex + 2, 0, blocks - 1), Mathf.Clamp(AvenueIndex - 3, 0, blocks - 1)] = BlockType.Park;
            Types[Mathf.Clamp(AvenueIndex + 1, 0, blocks - 1), Mathf.Clamp(AvenueIndex + 2, 0, blocks - 1)] = BlockType.Parking;
            Types[Mathf.Clamp(AvenueIndex - 3, 0, blocks - 1), Mathf.Clamp(AvenueIndex - 2, 0, blocks - 1)] = BlockType.Parking;
            for (int k = 0; k < 2; k++)
            {
                int x = rnd.Range(0, blocks), z = rnd.Range(0, blocks);
                if (Types[x, z] == BlockType.Residential) Types[x, z] = BlockType.Park;
            }
        }

        public int Lines { get { return Blocks + 1; } }

        /// <summary>Block (x,z) footprint centre in world XZ.</summary>
        public Vector2 BlockCenter(int bx, int bz)
        {
            float x0 = RoadCenter[bx] + RoadWidth[bx] * 0.5f, x1 = RoadCenter[bx + 1] - RoadWidth[bx + 1] * 0.5f;
            float z0 = RoadCenter[bz] + RoadWidth[bz] * 0.5f, z1 = RoadCenter[bz + 1] - RoadWidth[bz + 1] * 0.5f;
            return new Vector2((x0 + x1) * 0.5f, (z0 + z1) * 0.5f);
        }

        public Rect BlockRect(int bx, int bz)
        {
            float x0 = RoadCenter[bx] + RoadWidth[bx] * 0.5f, x1 = RoadCenter[bx + 1] - RoadWidth[bx + 1] * 0.5f;
            float z0 = RoadCenter[bz] + RoadWidth[bz] * 0.5f, z1 = RoadCenter[bz + 1] - RoadWidth[bz + 1] * 0.5f;
            return Rect.MinMaxRect(x0, z0, x1, z1);
        }

        /// <summary>Lane centre offset from the road centreline for lane k (0 = innermost) on the right-hand side.</summary>
        public float LaneOffset(int line, int lane)
        {
            float median = IsAvenue[line] ? AvenueMedian * 0.5f : 0f;
            return median + LaneWidth * (lane + 0.5f);
        }

        // ------------------------------------------------------------------ highway loop

        /// <summary>Closed centreline polyline of the ring highway (clockwise seen from above).</summary>
        public List<Vector3> HighwayCenterline(float offset = 0f, float step = 6f)
        {
            float h = HighwayHalf + offset;
            float r = HighwayCorner + offset;
            float straight = h - HighwayCorner;
            var pts = new List<Vector3>();
            // Start at north-west corner end going east along the north edge (clockwise).
            Vector2[] centers = { new Vector2(straight, straight), new Vector2(straight, -straight), new Vector2(-straight, -straight), new Vector2(-straight, straight) };
            float[] startAngles = { 90f, 0f, -90f, -180f };
            for (int c = 0; c < 4; c++)
            {
                // Straight leading into corner c
                Vector2 cornerStart = centers[c] + new Vector2(Mathf.Cos(startAngles[c] * Mathf.Deg2Rad), Mathf.Sin(startAngles[c] * Mathf.Deg2Rad)) * r;
                Vector2 prevEnd;
                int pc = (c + 3) % 4;
                float pa = startAngles[pc] - 90f;
                prevEnd = centers[pc] + new Vector2(Mathf.Cos(pa * Mathf.Deg2Rad), Mathf.Sin(pa * Mathf.Deg2Rad)) * r;
                float len = Vector2.Distance(prevEnd, cornerStart);
                int n = Mathf.Max(1, Mathf.CeilToInt(len / 24f));
                for (int i = 0; i < n; i++)
                {
                    Vector2 q = Vector2.Lerp(prevEnd, cornerStart, i / (float)n);
                    pts.Add(new Vector3(q.x, 0f, q.y));
                }
                int arcN = Mathf.Max(6, Mathf.CeilToInt(r * Mathf.PI * 0.5f / step));
                for (int i = 0; i < arcN; i++)
                {
                    float a = (startAngles[c] - 90f * i / arcN) * Mathf.Deg2Rad;
                    Vector2 q = centers[c] + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
                    pts.Add(new Vector3(q.x, 0f, q.y));
                }
            }
            return pts;
        }

        /// <summary>World position where the avenue connectors meet the highway (N, E, S, W).</summary>
        public Vector3[] ConnectorEnds()
        {
            float inner = HighwayHalf - HighwayWidth * 0.5f;
            return new[] { new Vector3(0, 0, inner), new Vector3(inner, 0, 0), new Vector3(0, 0, -inner), new Vector3(-inner, 0, 0) };
        }

        public Vector3 SpawnPoint(out Quaternion rotation)
        {
            // Northbound on the central avenue, right lane, one block south of the centre.
            float z = (RoadCenter[AvenueIndex - 1] + RoadCenter[AvenueIndex]) * 0.5f;
            float x = LaneOffset(AvenueIndex, 2);
            rotation = Quaternion.identity;
            return new Vector3(x, 0.05f, z);
        }

        public bool IsOnRoad(Vector3 p)
        {
            for (int i = 0; i < Lines; i++)
            {
                if (Mathf.Abs(p.x - RoadCenter[i]) < RoadWidth[i] * 0.5f && Mathf.Abs(p.z) < Extent) return true;
                if (Mathf.Abs(p.z - RoadCenter[i]) < RoadWidth[i] * 0.5f && Mathf.Abs(p.x) < Extent) return true;
            }
            return false;
        }
    }
}
