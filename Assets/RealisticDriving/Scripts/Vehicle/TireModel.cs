using UnityEngine;

namespace RealisticDriving
{
    /// <summary>
    /// Combined-slip tire model built on a normalized Pacejka "Magic Formula" curve.
    /// Slip ratio and slip angle are normalized by their peak values and combined into one
    /// slip magnitude, which yields a friction circle. Peak friction drops with load (load
    /// sensitivity), which is what makes weight transfer and anti-roll balance matter.
    /// </summary>
    public sealed class TireModel
    {
        public float PeakMu;
        public float PeakSlipRatio;
        public float PeakSlipAngleRad;
        public float NominalLoad;
        public float LoadSensitivity = 0.10f;
        // Performance tyres brake harder than they corner (friction ellipse): ~1.2 g braking vs ~1.0 g lateral.
        public float LongitudinalFactor = 1.08f;
        public float LateralFactor = 0.92f;
        public float SurfaceGrip = 1f;

        readonly float _C, _E, _B, _slope0;
        float _tanPeakAngle;

        /// <param name="shapeC">Magic Formula shape factor; sliding friction = sin(C*pi/2) of peak.</param>
        /// <param name="curvatureE">Magic Formula curvature; negative values round the peak.</param>
        public TireModel(float mu, float peakSlipRatio, float peakSlipAngleDeg, float nominalLoad,
                         float shapeC = 1.42f, float curvatureE = -0.3f)
        {
            PeakMu = mu;
            PeakSlipRatio = Mathf.Max(0.03f, peakSlipRatio);
            PeakSlipAngleRad = Mathf.Max(2f, peakSlipAngleDeg) * Mathf.Deg2Rad;
            _tanPeakAngle = Mathf.Tan(PeakSlipAngleRad);
            NominalLoad = Mathf.Max(500f, nominalLoad);
            _C = Mathf.Clamp(shapeC, 1.05f, 1.9f);
            _E = Mathf.Clamp(curvatureE, -2f, 0.9f);

            // Solve for B so that the curve peaks exactly at normalized slip = 1.
            float uPeak = Mathf.Tan(Mathf.PI / (2f * _C));
            float lo = 0f, hi = 50f;
            for (int i = 0; i < 60; i++)
            {
                float mid = 0.5f * (lo + hi);
                float u = mid - _E * (mid - Mathf.Atan(mid));
                if (u < uPeak) lo = mid; else hi = mid;
            }
            _B = 0.5f * (lo + hi);
            _slope0 = _C * _B;
        }

        /// <summary>Normalized friction (1 at peak) for a normalized slip magnitude s &gt;= 0.</summary>
        public float Curve(float s)
        {
            float x = _B * s;
            return Mathf.Sin(_C * Mathf.Atan(x - _E * (x - Mathf.Atan(x))));
        }

        public float SlidingRatio { get { return Mathf.Sin(_C * Mathf.PI * 0.5f); } }

        public float EffectiveMu(float load)
        {
            float k = 1f - LoadSensitivity * (load / NominalLoad - 1f);
            return PeakMu * SurfaceGrip * Mathf.Clamp(k, 0.7f, 1.15f);
        }

        /// <summary>
        /// Evaluates tire forces.
        /// </summary>
        /// <param name="slipRatio">(omega*r - vLong) / max(|vLong|, vMin)</param>
        /// <param name="tanSlipAngle">vLat / max(|vLong|, vMin)</param>
        /// <param name="load">Normal load in N.</param>
        /// <param name="fx">Longitudinal force (positive = forward along wheel heading).</param>
        /// <param name="fy">Lateral force (opposes lateral sliding).</param>
        /// <param name="longSecant">Force per unit of slip ratio, used for implicit wheel integration.</param>
        public void Evaluate(float slipRatio, float tanSlipAngle, float load,
                             out float fx, out float fy, out float longSecant)
        {
            if (load <= 0f)
            {
                fx = fy = longSecant = 0f;
                return;
            }
            float mu = EffectiveMu(load);
            float sx = slipRatio / PeakSlipRatio;
            float sy = tanSlipAngle / _tanPeakAngle;
            float s = Mathf.Sqrt(sx * sx + sy * sy);
            float fMax = mu * load;
            if (s < 1e-5f)
            {
                fx = fy = 0f;
                longSecant = fMax * _slope0 / PeakSlipRatio;
                return;
            }
            float f = fMax * Curve(s);
            float perUnit = f / s;
            fx = perUnit * sx * LongitudinalFactor;
            fy = -perUnit * sy * LateralFactor;
            longSecant = perUnit * LongitudinalFactor / PeakSlipRatio;
        }
    }
}
