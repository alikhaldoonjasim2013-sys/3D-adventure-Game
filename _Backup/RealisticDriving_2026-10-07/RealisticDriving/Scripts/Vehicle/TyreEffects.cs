using UnityEngine;

namespace RealisticDriving
{
    /// <summary>Global ring buffer of skid mark quads rendered as a single mesh.</summary>
    public class Skidmarks : MonoBehaviour
    {
        const int MaxSegments = 2500;
        static Skidmarks instance;

        Mesh mesh;
        Vector3[] verts;
        Color32[] colors;
        Vector2[] uvs;
        int[] tris;
        int next;
        bool dirty;

        public static Skidmarks Instance
        {
            get
            {
                if (instance == null)
                {
                    var go = new GameObject("Skidmarks");
                    instance = go.AddComponent<Skidmarks>();
                    instance.Init();
                }
                return instance;
            }
        }

        void Init()
        {
            verts = new Vector3[MaxSegments * 4];
            colors = new Color32[MaxSegments * 4];
            uvs = new Vector2[MaxSegments * 4];
            tris = new int[MaxSegments * 6];
            for (int i = 0; i < MaxSegments; i++)
            {
                int v = i * 4, t = i * 6;
                tris[t] = v; tris[t + 1] = v + 1; tris[t + 2] = v + 2;
                tris[t + 3] = v + 2; tris[t + 4] = v + 1; tris[t + 5] = v + 3;
                uvs[v] = new Vector2(0, 0); uvs[v + 1] = new Vector2(1, 0); uvs[v + 2] = new Vector2(0, 1); uvs[v + 3] = new Vector2(1, 1);
            }
            mesh = new Mesh { name = "Skidmarks" };
            mesh.MarkDynamic();
            mesh.vertices = verts;
            mesh.colors32 = colors;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 100000f);
            gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = gameObject.AddComponent<MeshRenderer>();
            mr.sharedMaterial = MaterialLibrary.Particles("SkidMat", Texture2D.whiteTexture, new Color(0.02f, 0.02f, 0.02f, 1f));
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }

        /// <summary>Adds a segment between two ground points; returns false if too short.</summary>
        public void AddSegment(Vector3 from, Vector3 to, Vector3 normal, float width, float intensity, float fromIntensity)
        {
            Vector3 dir = to - from;
            if (dir.sqrMagnitude < 0.0004f) return;
            Vector3 side = Vector3.Cross(dir.normalized, normal).normalized * width * 0.5f;
            Vector3 lift = normal * 0.02f;
            int v = next * 4;
            verts[v] = from - side + lift;
            verts[v + 1] = from + side + lift;
            verts[v + 2] = to - side + lift;
            verts[v + 3] = to + side + lift;
            byte a0 = (byte)(Mathf.Clamp01(fromIntensity) * 200), a1 = (byte)(Mathf.Clamp01(intensity) * 200);
            colors[v] = colors[v + 1] = new Color32(255, 255, 255, a0);
            colors[v + 2] = colors[v + 3] = new Color32(255, 255, 255, a1);
            next = (next + 1) % MaxSegments;
            dirty = true;
        }

        public void Clear()
        {
            for (int i = 0; i < verts.Length; i++) { verts[i] = Vector3.zero; colors[i] = default; }
            dirty = true;
        }

        void LateUpdate()
        {
            if (!dirty) return;
            mesh.vertices = verts;
            mesh.colors32 = colors;
            dirty = false;
        }
    }

    /// <summary>Per-car skidmarks and tyre smoke driven by wheel slip.</summary>
    public class TyreEffects : MonoBehaviour
    {
        CarController car;
        readonly Vector3[] lastPos = new Vector3[4];
        readonly float[] lastIntensity = new float[4];
        readonly bool[] marking = new bool[4];
        float[] tyreWidth = new float[4];
        ParticleSystem smoke;
        static Material smokeMat;

        public void Initialize(CarController controller, float widthFront, float widthRear)
        {
            car = controller;
            tyreWidth = new[] { widthFront, widthFront, widthRear, widthRear };

            var go = new GameObject("TyreSmoke");
            go.transform.SetParent(transform, false);
            smoke = go.AddComponent<ParticleSystem>();
            smoke.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = smoke.main;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.8f, 3.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.8f, 1.6f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.3f, 1.2f);
            main.startColor = new Color(0.82f, 0.82f, 0.82f, 0.35f);
            main.gravityModifier = -0.03f;
            main.maxParticles = 600;
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            var emission = smoke.emission;
            emission.enabled = false;
            var shape = smoke.shape;
            shape.enabled = false;
            var sol = smoke.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.6f, 1f, 3.2f));
            var col = smoke.colorOverLifetime;
            col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                         new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.1f), new GradientAlphaKey(0.5f, 0.5f), new GradientAlphaKey(0f, 1f) });
            col.color = grad;
            var vel = smoke.velocityOverLifetime;
            vel.enabled = false;
            var limit = smoke.limitVelocityOverLifetime;
            limit.enabled = true;
            limit.dampen = 0.15f;
            limit.limit = 0.5f;
            var rot = smoke.rotationOverLifetime;
            rot.enabled = true;
            rot.z = new ParticleSystem.MinMaxCurve(-0.4f, 0.4f);

            if (smokeMat == null) smokeMat = MaterialLibrary.Particles("TyreSmoke", ProceduralTextures.SoftParticle(), Color.white);
            var pr = go.GetComponent<ParticleSystemRenderer>();
            pr.sharedMaterial = smokeMat;
            pr.renderMode = ParticleSystemRenderMode.Billboard;
            pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            pr.sortingFudge = 10f;
            smoke.Play();
        }

        void FixedUpdate()
        {
            if (car == null) return;
            var skid = Skidmarks.Instance;
            for (int i = 0; i < 4; i++)
            {
                var st = car.State[i];
                float lat = Mathf.Clamp01((Mathf.Abs(st.slipAngleDeg) - 8f) / 14f);
                float lon = Mathf.Clamp01((Mathf.Abs(st.slipRatio) - 0.18f) / 0.5f);
                float intensity = Mathf.Max(lat, lon);
                if (car.SpeedKmh < 3f && Mathf.Abs(st.slipRatio) < 0.5f) intensity = 0f;
                bool slipping = st.grounded && intensity > 0.05f;

                Vector3 p = st.point + car.Body.linearVelocity * Time.fixedDeltaTime * 0.5f;
                if (slipping)
                {
                    if (marking[i]) skid.AddSegment(lastPos[i], p, st.normal, tyreWidth[i] * 0.9f, intensity, lastIntensity[i]);
                    lastPos[i] = p;
                    lastIntensity[i] = intensity;
                    marking[i] = true;

                    if (intensity > 0.35f && Random.value < intensity * 0.6f)
                    {
                        var ep = new ParticleSystem.EmitParams
                        {
                            position = st.point + Vector3.up * 0.25f,
                            velocity = car.Body.linearVelocity * 0.15f + Random.insideUnitSphere * 0.6f + Vector3.up * 0.4f,
                            applyShapeToPosition = false
                        };
                        smoke.Emit(ep, 1);
                    }
                }
                else
                {
                    marking[i] = false;
                }
            }
        }
    }
}
