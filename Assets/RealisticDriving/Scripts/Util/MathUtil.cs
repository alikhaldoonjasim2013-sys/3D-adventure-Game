using System;
using UnityEngine;

namespace RealisticDriving
{
    /// <summary>Small numeric helpers shared by physics, audio and generation code.</summary>
    public static class MathUtil
    {
        public const float MsToKmh = 3.6f;
        public const float MsToMph = 2.23693629f;
        public const float RadPerSecToRpm = 60f / (2f * Mathf.PI);
        public const float RpmToRadPerSec = (2f * Mathf.PI) / 60f;

        public static float Remap(float v, float a0, float a1, float b0, float b1)
        {
            float t = Mathf.InverseLerp(a0, a1, v);
            return Mathf.Lerp(b0, b1, t);
        }

        /// <summary>Frame-rate independent exponential smoothing towards a target.</summary>
        public static float Damp(float current, float target, float sharpness, float dt)
        {
            return Mathf.Lerp(current, target, 1f - Mathf.Exp(-sharpness * dt));
        }

        public static Vector3 Damp(Vector3 current, Vector3 target, float sharpness, float dt)
        {
            return Vector3.Lerp(current, target, 1f - Mathf.Exp(-sharpness * dt));
        }

        public static Quaternion Damp(Quaternion current, Quaternion target, float sharpness, float dt)
        {
            return Quaternion.Slerp(current, target, 1f - Mathf.Exp(-sharpness * dt));
        }

        public static float SmoothStep01(float x)
        {
            x = Mathf.Clamp01(x);
            return x * x * (3f - 2f * x);
        }

        public static float SignedPow(float v, float p)
        {
            return Mathf.Sign(v) * Mathf.Pow(Mathf.Abs(v), p);
        }

        /// <summary>Superellipse quarter-curve: 1 at t=0 falling to 0 at t=1 with exponent p.</summary>
        public static float SuperEllipse(float t, float p)
        {
            t = Mathf.Clamp01(t);
            return Mathf.Pow(Mathf.Max(0f, 1f - Mathf.Pow(t, p)), 1f / p);
        }

        public static float Fbm(float x, float y, int octaves, float lacunarity = 2f, float gain = 0.5f)
        {
            float sum = 0f, amp = 0.5f, freq = 1f, norm = 0f;
            for (int i = 0; i < octaves; i++)
            {
                sum += amp * Mathf.PerlinNoise(x * freq + i * 17.13f, y * freq + i * 31.71f);
                norm += amp;
                amp *= gain;
                freq *= lacunarity;
            }
            return sum / Mathf.Max(norm, 1e-5f);
        }

        /// <summary>Tileable fbm over a unit square (period = 1 in both axes).</summary>
        public static float TileableFbm(float u, float v, float scale, int octaves, int seed)
        {
            // Blend four offset samples so the result tiles seamlessly.
            float s = scale;
            float a = Fbm(u * s + seed, v * s + seed, octaves);
            float b = Fbm((u - 1f) * s + seed, v * s + seed, octaves);
            float c = Fbm(u * s + seed, (v - 1f) * s + seed, octaves);
            float d = Fbm((u - 1f) * s + seed, (v - 1f) * s + seed, octaves);
            float ab = Mathf.Lerp(a, b, u);
            float cd = Mathf.Lerp(c, d, u);
            return Mathf.Lerp(ab, cd, v);
        }
    }

    /// <summary>Deterministic xorshift random generator, safe to use from any thread.</summary>
    public struct FastRandom
    {
        uint _state;

        public FastRandom(int seed)
        {
            _state = (uint)seed * 747796405u + 2891336453u;
            if (_state == 0) _state = 0x9E3779B9u;
        }

        public uint NextUInt()
        {
            uint x = _state;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            _state = x;
            return x;
        }

        /// <summary>Uniform float in [0,1).</summary>
        public float Next01() { return (NextUInt() >> 8) * (1f / 16777216f); }
        /// <summary>Uniform float in [-1,1).</summary>
        public float NextSigned() { return Next01() * 2f - 1f; }
        public float Range(float a, float b) { return a + (b - a) * Next01(); }
        public int Range(int a, int bExclusive) { return a + (int)(Next01() * (bExclusive - a)); }
        public bool Chance(float p) { return Next01() < p; }
        public T Pick<T>(T[] items) { return items[Range(0, items.Length)]; }
    }

    /// <summary>
    /// Monotone cubic (Fritsch-Carlson) interpolation through key points, baked into a lookup table.
    /// Used for engine torque curves so the curve passes through published figures without overshoot.
    /// </summary>
    public sealed class MonotoneCurve
    {
        readonly float[] _table;
        readonly float _xMin, _xMax, _invStep;

        public float XMin { get { return _xMin; } }
        public float XMax { get { return _xMax; } }

        public MonotoneCurve(float[] xs, float[] ys, int resolution = 256)
        {
            if (xs == null || ys == null || xs.Length != ys.Length || xs.Length < 2)
                throw new ArgumentException("MonotoneCurve requires at least two matching key points.");
            int n = xs.Length;
            var m = new float[n];
            var d = new float[n - 1];
            for (int i = 0; i < n - 1; i++)
                d[i] = (ys[i + 1] - ys[i]) / Mathf.Max(1e-6f, xs[i + 1] - xs[i]);
            m[0] = d[0];
            m[n - 1] = d[n - 2];
            for (int i = 1; i < n - 1; i++)
                m[i] = (d[i - 1] * d[i] <= 0f) ? 0f : (d[i - 1] + d[i]) * 0.5f;
            for (int i = 0; i < n - 1; i++)
            {
                if (Mathf.Abs(d[i]) < 1e-9f) { m[i] = 0f; m[i + 1] = 0f; continue; }
                float a = m[i] / d[i], b = m[i + 1] / d[i];
                float s = a * a + b * b;
                if (s > 9f)
                {
                    float t = 3f / Mathf.Sqrt(s);
                    m[i] = t * a * d[i];
                    m[i + 1] = t * b * d[i];
                }
            }

            _xMin = xs[0];
            _xMax = xs[n - 1];
            _table = new float[resolution];
            _invStep = (resolution - 1) / Mathf.Max(1e-6f, _xMax - _xMin);
            int seg = 0;
            for (int k = 0; k < resolution; k++)
            {
                float x = _xMin + k / _invStep;
                while (seg < n - 2 && x > xs[seg + 1]) seg++;
                float h = xs[seg + 1] - xs[seg];
                float t = Mathf.Clamp01((x - xs[seg]) / Mathf.Max(1e-6f, h));
                float t2 = t * t, t3 = t2 * t;
                float h00 = 2 * t3 - 3 * t2 + 1, h10 = t3 - 2 * t2 + t, h01 = -2 * t3 + 3 * t2, h11 = t3 - t2;
                _table[k] = h00 * ys[seg] + h10 * h * m[seg] + h01 * ys[seg + 1] + h11 * h * m[seg + 1];
            }
        }

        public float Evaluate(float x)
        {
            float f = (x - _xMin) * _invStep;
            if (f <= 0f) return _table[0];
            int last = _table.Length - 1;
            if (f >= last) return _table[last];
            int i = (int)f;
            return Mathf.Lerp(_table[i], _table[i + 1], f - i);
        }
    }
}
