using UnityEngine;
using UnityEngine.Rendering;

namespace RealisticDriving
{
    /// <summary>Global skid-mark mesh shared by all cars (ring buffer of quads).</summary>
    public sealed class SkidmarkManager : MonoBehaviour
    {
        const int MaxSegments = 3000;
        static SkidmarkManager _instance;
        Mesh _mesh;
        Vector3[] _verts;
        Color32[] _colors;
        Vector2[] _uvs;
        Vector3[] _normals;
        int[] _tris;
        int _next;
        bool _dirty;

        public static SkidmarkManager Instance
        {
            get
            {
                if (_instance == null)
                {
                    var go = new GameObject("Skidmarks");
                    _instance = go.AddComponent<SkidmarkManager>();
                }
                return _instance;
            }
        }

        void Awake()
        {
            _instance = this;
            _verts = new Vector3[MaxSegments * 4];
            _colors = new Color32[MaxSegments * 4];
            _uvs = new Vector2[MaxSegments * 4];
            _normals = new Vector3[MaxSegments * 4];
            _tris = new int[MaxSegments * 6];
            for (int i = 0; i < MaxSegments; i++)
            {
                int v = i * 4, t = i * 6;
                _tris[t] = v; _tris[t + 1] = v + 1; _tris[t + 2] = v + 2;
                _tris[t + 3] = v; _tris[t + 4] = v + 2; _tris[t + 5] = v + 3;
                _uvs[v] = new Vector2(0, 0); _uvs[v + 1] = new Vector2(1, 0); _uvs[v + 2] = new Vector2(1, 1); _uvs[v + 3] = new Vector2(0, 1);
            }
            _mesh = new Mesh { name = "Skidmarks" };
            _mesh.MarkDynamic();
            _mesh.vertices = _verts;
            _mesh.normals = _normals;
            _mesh.uv = _uvs;
            _mesh.colors32 = _colors;
            _mesh.triangles = _tris;
            _mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 100000f);
            gameObject.AddComponent<MeshFilter>().sharedMesh = _mesh;
            var mr = gameObject.AddComponent<MeshRenderer>();
            mr.sharedMaterial = MaterialLibrary.ParticlesUnlit("Skid", ProceduralTextures.SkidTexture, Color.white);
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }

        /// <summary>Adds a segment between two contact points; returns nothing, state lives in the caller.</summary>
        public void AddSegment(Vector3 a, Vector3 b, Vector3 normal, float width, float alpha)
        {
            Vector3 dir = b - a;
            if (dir.sqrMagnitude < 0.0001f) return;
            Vector3 side = Vector3.Cross(normal, dir.normalized) * (width * 0.5f);
            Vector3 lift = normal * 0.012f;
            int v = _next * 4;
            _verts[v] = a - side + lift; _verts[v + 1] = a + side + lift;
            _verts[v + 2] = b + side + lift; _verts[v + 3] = b - side + lift;
            byte al = (byte)Mathf.Clamp(alpha * 255f, 0f, 255f);
            var c = new Color32(255, 255, 255, al);
            _colors[v] = _colors[v + 1] = _colors[v + 2] = _colors[v + 3] = c;
            _normals[v] = _normals[v + 1] = _normals[v + 2] = _normals[v + 3] = normal;
            _next = (_next + 1) % MaxSegments;
            _dirty = true;
        }

        public void Clear()
        {
            for (int i = 0; i < _verts.Length; i++) _verts[i] = Vector3.zero;
            _dirty = true;
        }

        void LateUpdate()
        {
            if (!_dirty) return;
            _dirty = false;
            _mesh.vertices = _verts;
            _mesh.colors32 = _colors;
            _mesh.normals = _normals;
        }
    }

    /// <summary>Per-car tire smoke, skid marks and exhaust backfire flashes.</summary>
    public sealed class VehicleEffects : MonoBehaviour
    {
        VehicleController _car;
        CarVisual _vis;
        ParticleSystem _smoke, _flames;
        readonly Vector3[] _lastMark = new Vector3[4];
        readonly bool[] _marking = new bool[4];
        Light _flash;
        float _flashTimer;
        int _lastBackfire;
        public Color SmokeTint = new Color(0.86f, 0.86f, 0.86f, 0.5f);

        public void Initialize(VehicleController car, CarVisual vis)
        {
            _car = car;
            _vis = vis;
            _smoke = CreateSmoke();
            _flames = CreateFlames();
            var fl = new GameObject("BackfireFlash");
            fl.transform.SetParent(transform, false);
            _flash = fl.AddComponent<Light>();
            _flash.type = LightType.Point;
            _flash.color = new Color(1f, 0.55f, 0.2f);
            _flash.range = 5f;
            _flash.intensity = 0f;
            _flash.enabled = false;
            _ = SkidmarkManager.Instance;
        }

        ParticleSystem CreateSmoke()
        {
            var go = new GameObject("TireSmoke");
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(2.2f, 3.6f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.3f, 1.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.9f, 1.6f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.gravityModifier = -0.02f;
            main.maxParticles = 600;
            var emission = ps.emission;
            emission.enabled = false;
            var shape = ps.shape;
            shape.enabled = false;
            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.6f), new Keyframe(1f, 3.2f)));
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                         new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.55f, 0.08f), new GradientAlphaKey(0.25f, 0.5f), new GradientAlphaKey(0f, 1f) });
            col.color = grad;
            var rot = ps.rotationOverLifetime;
            rot.enabled = true;
            rot.z = new ParticleSystem.MinMaxCurve(-0.5f, 0.5f);
            var vel = ps.limitVelocityOverLifetime;
            vel.enabled = true;
            vel.dampen = 0.08f;
            vel.limit = 2f;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = MaterialLibrary.ParticlesUnlit("Smoke", ProceduralTextures.SmokeTexture, Color.white);
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.sortingFudge = 10f;
            ps.Play();
            return ps;
        }

        ParticleSystem CreateFlames()
        {
            var go = new GameObject("Backfire");
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.05f, 0.1f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.12f, 0.28f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.55f, 0.15f), new Color(0.4f, 0.6f, 1f));
            main.maxParticles = 60;
            var emission = ps.emission;
            emission.enabled = false;
            var shape = ps.shape;
            shape.enabled = false;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = MaterialLibrary.ParticlesUnlit("Flame", ProceduralTextures.SoftDot, Color.white * 2f, true);
            r.shadowCastingMode = ShadowCastingMode.Off;
            ps.Play();
            return ps;
        }

        void LateUpdate()
        {
            if (_car == null || _car.Powertrain == null) return;
            float dt = Time.deltaTime;
            for (int i = 0; i < 4; i++)
            {
                var w = _car.Wheels[i];
                if (w == null) continue;
                float slide = w.Grounded ? w.SlidingSpeed : 0f;
                bool marking = w.Grounded && !w.OffRoad && (w.NormalizedSlip > 1.15f && slide > 2.2f);
                Vector3 p = w.ContactPoint;
                if (marking)
                {
                    if (_marking[i] && (p - _lastMark[i]).sqrMagnitude > 0.09f)
                    {
                        float a = Mathf.Clamp01((slide - 2f) / 8f) * 0.85f;
                        SkidmarkManager.Instance.AddSegment(_lastMark[i], p, w.ContactNormal, w.Width * 0.9f, a);
                        _lastMark[i] = p;
                    }
                    else if (!_marking[i]) _lastMark[i] = p;
                }
                _marking[i] = marking;

                if (w.Grounded && slide > 4f && w.NormalizedSlip > 1.3f && !w.OffRoad)
                {
                    float rate = Mathf.Clamp01((slide - 4f) / 12f) * 45f;
                    int n = Mathf.Max(0, Mathf.RoundToInt(rate * dt + Random.value));
                    if (n > 0)
                    {
                        var ep = new ParticleSystem.EmitParams
                        {
                            position = p + w.ContactNormal * 0.25f,
                            velocity = _car.Body.linearVelocity * 0.15f + Random.insideUnitSphere * 0.6f + Vector3.up * 0.4f,
                            startColor = SmokeTint,
                            applyShapeToPosition = false,
                        };
                        _smoke.Emit(ep, n);
                    }
                }
            }

            var pt = _car.Powertrain;
            bool backfire = pt.BackfireCount != _lastBackfire;
            _lastBackfire = pt.BackfireCount;
            if (backfire && _vis != null && _vis.ExhaustTips.Count > 0 && Random.value < 0.6f)
            {
                foreach (var tip in _vis.ExhaustTips)
                {
                    var ep = new ParticleSystem.EmitParams
                    {
                        position = tip.position + tip.forward * 0.05f,
                        velocity = tip.forward * 3f + _car.Body.linearVelocity,
                        applyShapeToPosition = false,
                    };
                    _flames.Emit(ep, 3);
                }
                _flash.transform.position = _vis.ExhaustTips[0].position;
                _flashTimer = 0.06f;
            }
            if (_flashTimer > 0f)
            {
                _flashTimer -= dt;
                _flash.enabled = true;
                _flash.intensity = 3f;
            }
            else if (_flash.enabled)
            {
                _flash.enabled = false;
            }
        }
    }
}
