using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;

namespace RealisticDriving
{
    public enum CameraMode { Chase, ChaseFar, Hood, Cockpit, Bumper, Cinematic }

    /// <summary>Driving camera rig with chase, hood, cockpit, bumper and cinematic views.</summary>
    [RequireComponent(typeof(Camera))]
    public sealed class CarCamera : MonoBehaviour
    {
        public VehicleController Target;
        public CarVisual Visual;
        public CameraMode Mode = CameraMode.Chase;
        public float BaseFov = 58f;
        public float MouseSensitivity = 0.12f;

        Camera _cam;
        float _yaw, _yawVel;
        float _orbitYaw, _orbitPitch, _orbitTimer;
        Vector3 _smoothedPos;
        Vector3 _headOffset, _headVel;
        float _shake;
        Vector3 _tvSpot;
        bool _tvValid;
        int _envMask;

        public static readonly CameraMode[] Cycle = { CameraMode.Chase, CameraMode.ChaseFar, CameraMode.Hood, CameraMode.Cockpit, CameraMode.Bumper, CameraMode.Cinematic };

        void Awake()
        {
            _cam = GetComponent<Camera>();
            _envMask = ~((1 << VehicleController.PlayerLayer) | (1 << VehicleController.TrafficLayer) | (1 << 2));
        }

        public static Camera CreateMainCamera()
        {
            var go = new GameObject("Main Camera");
            go.tag = "MainCamera";
            var cam = go.AddComponent<Camera>();
            cam.nearClipPlane = 0.08f;
            cam.farClipPlane = 4000f;
            cam.allowHDR = true;
            cam.allowMSAA = false;
            var data = go.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            data.antialiasingQuality = AntialiasingQuality.High;
            data.dithering = true;
            data.stopNaN = true;
            data.renderShadows = true;
            go.AddComponent<AudioListener>();
            return cam;
        }

        public void NextMode()
        {
            int i = System.Array.IndexOf(Cycle, Mode);
            SetMode(Cycle[(i + 1) % Cycle.Length]);
        }

        public void SetMode(CameraMode m)
        {
            Mode = m;
            _tvValid = false;
            _orbitYaw = _orbitPitch = 0f;
            if (Target != null) _yaw = Target.transform.eulerAngles.y;
            _smoothedPos = transform.position;
        }

        public void AddShake(float amount) { _shake = Mathf.Min(1.5f, _shake + amount); }

        public bool InteriorView { get { return Mode == CameraMode.Cockpit; } }

        void LateUpdate()
        {
            if (Target == null || Target.Body == null) return;
            float dt = Mathf.Max(0.0001f, Time.deltaTime);
            HandleLook(dt);
            _shake = Mathf.MoveTowards(_shake, 0f, dt * 2.5f);
            switch (Mode)
            {
                case CameraMode.Hood: Mounted(Visual != null ? Visual.HoodCamera : null, 62f, false, dt); break;
                case CameraMode.Bumper: Mounted(Visual != null ? Visual.BumperCamera : null, 68f, false, dt); break;
                case CameraMode.Cockpit: Mounted(Visual != null ? Visual.CockpitCamera : null, 72f, true, dt); break;
                case CameraMode.Cinematic: Cinematic(dt); break;
                default: Chase(Mode == CameraMode.ChaseFar, dt); break;
            }
        }

        void HandleLook(float dt)
        {
            var mouse = Mouse.current;
            var pad = Gamepad.current;
            Vector2 look = Vector2.zero;
            if (mouse != null && mouse.rightButton.isPressed) look += mouse.delta.ReadValue() * MouseSensitivity;
            if (pad != null)
            {
                Vector2 rs = pad.rightStick.ReadValue();
                if (rs.sqrMagnitude > 0.04f) look += rs * 160f * dt;
            }
            if (look.sqrMagnitude > 0.0001f)
            {
                _orbitYaw += look.x;
                _orbitPitch = Mathf.Clamp(_orbitPitch - look.y, -20f, 50f);
                _orbitTimer = 1.6f;
            }
            else
            {
                _orbitTimer -= dt;
                if (_orbitTimer <= 0f)
                {
                    _orbitYaw = Mathf.LerpAngle(_orbitYaw, 0f, 1f - Mathf.Exp(-3f * dt));
                    _orbitPitch = Mathf.Lerp(_orbitPitch, 0f, 1f - Mathf.Exp(-3f * dt));
                }
            }
            var kb = Keyboard.current;
            bool lookBack = (kb != null && kb.bKey.isPressed) || (pad != null && pad.rightStickButton.isPressed);
            if (lookBack) _orbitYaw = 180f;
        }

        void Chase(bool far, float dt)
        {
            var car = Target;
            var spec = car.Spec;
            Transform t = car.transform;
            Vector3 vel = car.Body.linearVelocity;
            float speed = vel.magnitude;
            float dist = spec.lengthM * (far ? 1.75f : 1.18f) + (far ? 3.5f : 1.6f);
            float height = spec.heightM * (far ? 1.45f : 1.1f) + (far ? 0.9f : 0.35f);
            dist += Mathf.Clamp01(speed / 70f) * 0.9f;

            // Follow a blend of heading and velocity direction so drifts stay framed.
            Vector3 fwd = t.forward; fwd.y = 0f;
            Vector3 vdir = vel; vdir.y = 0f;
            Vector3 dir = fwd.normalized;
            if (speed > 4f && car.ForwardSpeed > 0f) dir = Vector3.Slerp(dir, vdir.normalized, 0.35f);
            if (car.ForwardSpeed < -2f) dir = Vector3.Slerp(dir, -vdir.normalized, 0.0f);
            float targetYaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
            _yaw = Mathf.SmoothDampAngle(_yaw, targetYaw, ref _yawVel, 0.18f, Mathf.Infinity, dt);
            Quaternion rot = Quaternion.Euler(10f + _orbitPitch, _yaw + _orbitYaw, 0f);

            Vector3 pivot = t.position + Vector3.up * (spec.heightM * 0.62f);
            Vector3 desired = pivot - rot * Vector3.forward * dist + Vector3.up * (height - spec.heightM * 0.62f);

            // Keep the camera out of buildings.
            Vector3 toCam = desired - pivot;
            RaycastHit hit;
            if (Physics.SphereCast(pivot, 0.3f, toCam.normalized, out hit, toCam.magnitude, _envMask, QueryTriggerInteraction.Ignore))
                desired = pivot + toCam.normalized * Mathf.Max(1.2f, hit.distance - 0.1f);
            if (desired.y < 0.4f) desired.y = 0.4f;

            // Position follows tightly (the yaw smoothing gives the dynamic feel) so the car never drifts away at speed.
            _smoothedPos = Vector3.Lerp(_smoothedPos, desired, 1f - Mathf.Exp(-40f * dt));
            if ((_smoothedPos - desired).sqrMagnitude > 400f) _smoothedPos = desired;
            Vector3 lookAt = pivot + dir * Mathf.Clamp(speed * 0.06f, 0f, 2.5f);
            transform.position = _smoothedPos + ShakeOffset(speed);
            transform.rotation = Quaternion.LookRotation(lookAt - transform.position, Vector3.up);
            _cam.fieldOfView = Mathf.Lerp(_cam.fieldOfView, BaseFov + Mathf.Clamp01(speed / 85f) * 14f, 1f - Mathf.Exp(-4f * dt));
            _cam.nearClipPlane = 0.1f;
        }

        void Mounted(Transform anchor, float fov, bool cockpit, float dt)
        {
            var car = Target;
            if (anchor == null) { Chase(false, dt); return; }
            Vector3 pos = anchor.position;
            Quaternion rot = car.transform.rotation;
            if (cockpit)
            {
                // Head sways with longitudinal and lateral g-forces.
                Vector3 g = car.GForce;
                Vector3 target = new Vector3(-g.x * 0.03f, -Mathf.Abs(g.z) * 0.006f, -g.z * 0.035f);
                _headOffset = Vector3.SmoothDamp(_headOffset, target, ref _headVel, 0.12f, Mathf.Infinity, dt);
                pos += car.transform.TransformVector(_headOffset);
                rot *= Quaternion.Euler(4f + _orbitPitch * 0.6f, _orbitYaw * 0.8f + car.SteerAngleDeg * 0.25f, -g.x * 1.2f);
            }
            else rot *= Quaternion.Euler(1.5f + _orbitPitch * 0.4f, _orbitYaw * 0.5f, 0f);
            transform.position = pos + ShakeOffset(car.Body.linearVelocity.magnitude) * (cockpit ? 0.6f : 1f);
            transform.rotation = rot;
            _cam.fieldOfView = Mathf.Lerp(_cam.fieldOfView, fov + Mathf.Clamp01(car.SpeedKmh / 300f) * 6f, 1f - Mathf.Exp(-6f * dt));
            _cam.nearClipPlane = cockpit ? 0.04f : 0.08f;
            _smoothedPos = transform.position;
        }

        void Cinematic(float dt)
        {
            var car = Target;
            Vector3 p = car.transform.position;
            Vector3 v = car.Body.linearVelocity;
            if (!_tvValid || Vector3.Distance(_tvSpot, p) > 85f || (Vector3.Dot(p - _tvSpot, v) > 0f && Vector3.Distance(_tvSpot, p) > 40f))
            {
                Vector3 ahead = v.sqrMagnitude > 4f ? v.normalized : car.transform.forward;
                Vector3 side = Vector3.Cross(Vector3.up, ahead) * (Random.value > 0.5f ? 1f : -1f);
                _tvSpot = p + ahead * Mathf.Clamp(v.magnitude * 2.2f, 25f, 70f) + side * Random.Range(7f, 13f) + Vector3.up * Random.Range(1.2f, 4.5f);
                _tvValid = true;
            }
            transform.position = _tvSpot;
            Vector3 lookAt = p + Vector3.up * 0.8f;
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(lookAt - _tvSpot), 1f - Mathf.Exp(-10f * dt));
            float d = Vector3.Distance(_tvSpot, lookAt);
            _cam.fieldOfView = Mathf.Clamp(2f * Mathf.Atan(5.5f / d) * Mathf.Rad2Deg, 8f, 60f);
            _cam.nearClipPlane = 0.2f;
            _smoothedPos = transform.position;
        }

        Vector3 ShakeOffset(float speed)
        {
            float k = Mathf.Clamp01(speed / 90f);
            float amp = k * k * 0.012f + _shake * 0.06f;
            if (amp < 1e-4f) return Vector3.zero;
            float t = Time.time * 23f;
            return new Vector3(Mathf.PerlinNoise(t, 0.3f) - 0.5f, Mathf.PerlinNoise(0.7f, t) - 0.5f, 0f) * amp * 2f;
        }
    }

    /// <summary>Slowly orbiting showroom camera with mouse drag and scroll zoom.</summary>
    public sealed class OrbitCamera : MonoBehaviour
    {
        public Vector3 Focus;
        public float Distance = 7f;
        public float Yaw = 35f, Pitch = 9f;
        public float AutoRotate = 6f;
        float _idle;

        void LateUpdate()
        {
            float dt = Time.unscaledDeltaTime;
            var mouse = Mouse.current;
            bool dragging = mouse != null && (mouse.leftButton.isPressed || mouse.rightButton.isPressed) && !UIFactory.PointerOverUI();
            if (dragging)
            {
                Vector2 d = mouse.delta.ReadValue();
                Yaw += d.x * 0.25f;
                Pitch = Mathf.Clamp(Pitch - d.y * 0.15f, 2f, 40f);
                _idle = 0f;
            }
            else
            {
                _idle += dt;
                if (_idle > 2f) Yaw += AutoRotate * dt;
            }
            if (mouse != null && !UIFactory.PointerOverUI())
            {
                float scroll = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scroll) > 0.01f) Distance = Mathf.Clamp(Distance - Mathf.Sign(scroll) * 0.5f, 4f, 12f);
            }
            var pad = Gamepad.current;
            if (pad != null)
            {
                Vector2 rs = pad.rightStick.ReadValue();
                if (rs.sqrMagnitude > 0.04f) { Yaw += rs.x * 90f * dt; Pitch = Mathf.Clamp(Pitch - rs.y * 50f * dt, 2f, 40f); _idle = 0f; }
            }
            Quaternion rot = Quaternion.Euler(Pitch, Yaw, 0f);
            transform.position = Focus - rot * Vector3.forward * Distance;
            transform.rotation = rot;
        }
    }
}
