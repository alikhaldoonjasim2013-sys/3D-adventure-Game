using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;

namespace RealisticDriving
{
    public enum CameraMode { Chase, ChaseFar, Cockpit, Hood, Bumper }

    /// <summary>
    /// Driving cameras (chase / far chase / cockpit / hood / bumper) and the showroom orbit.
    /// </summary>
    public class CarCamera : MonoBehaviour
    {
        public Camera Cam { get; private set; }
        public CameraMode Mode { get; private set; } = CameraMode.Chase;

        CarController car;
        bool orbiting;
        Vector3 orbitCentre;
        float orbitRadius = 7f, orbitHeight = 1.4f, orbitYaw = 35f, orbitPitch = 8f;
        float orbitAutoSpin = 6f;
        float orbitIdle;

        Vector3 chaseDir = Vector3.forward;
        Vector3 smoothPos;
        float lookYaw, lookPitch;
        float fov = 60f;
        float shakeTime;
        Vector3 headOffset;

        public static CarCamera Create()
        {
            var go = new GameObject("Main Camera");
            go.tag = "MainCamera";
            var cam = go.AddComponent<Camera>();
            cam.nearClipPlane = 0.08f;
            cam.farClipPlane = 3000f;
            cam.fieldOfView = 60f;
            cam.allowHDR = true;
            cam.allowMSAA = false;
            var data = cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            data.antialiasingQuality = AntialiasingQuality.High;
            data.dithering = true;
            data.stopNaN = true;
            data.renderShadows = true;
            var dist = new float[32];
            dist[CityGenerator.PropsLayer] = 420f;
            cam.layerCullDistances = dist;
            go.AddComponent<AudioListener>();
            var cc = go.AddComponent<CarCamera>();
            cc.Cam = cam;
            return cc;
        }

        public void Follow(CarController target)
        {
            car = target;
            orbiting = false;
            lookYaw = lookPitch = 0f;
            if (car != null)
            {
                chaseDir = car.transform.forward;
                smoothPos = DesiredChasePos(0f);
                transform.position = smoothPos;
            }
        }

        public void Orbit(Vector3 centre, float radius, float height)
        {
            car = null;
            orbiting = true;
            orbitCentre = centre;
            orbitRadius = radius;
            orbitHeight = height;
            Cam.fieldOfView = 34f;
        }

        public float OrbitDistance => orbitRadius;

        public void CycleMode()
        {
            Mode = (CameraMode)(((int)Mode + 1) % 5);
            lookYaw = lookPitch = 0f;
        }

        float CarLength => car != null ? car.Spec.lengthM : 4.5f;

        Vector3 DesiredChasePos(float speed)
        {
            bool far = Mode == CameraMode.ChaseFar;
            float dist = CarLength * 0.5f + (far ? 6.5f : 3.9f) + Mathf.Min(speed * 0.012f, 1.2f);
            float height = (far ? 2.6f : 1.55f) + car.Spec.heightM * 0.25f;
            Vector3 dir = Quaternion.AngleAxis(lookYaw, Vector3.up) * chaseDir;
            return car.transform.position - dir * dist + Vector3.up * (height + lookPitch * 0.04f);
        }

        void LateUpdate()
        {
            float dt = Mathf.Max(Time.unscaledDeltaTime, 0.0001f);
            var mouse = Mouse.current;
            var gp = Gamepad.current;

            if (orbiting)
            {
                UpdateOrbit(dt, mouse, gp);
                return;
            }
            if (car == null) return;

            // free-look: right mouse drag or right stick
            Vector2 look = Vector2.zero;
            bool looking = false;
            if (mouse != null && mouse.rightButton.isPressed)
            {
                look += mouse.delta.ReadValue() * 0.15f;
                looking = true;
            }
            if (gp != null)
            {
                Vector2 rs = gp.rightStick.ReadValue();
                if (rs.sqrMagnitude > 0.02f) { look += rs * 160f * dt; looking = true; }
            }
            if (looking)
            {
                lookYaw = Mathf.Repeat(lookYaw + look.x + 180f, 360f) - 180f;
                lookPitch = Mathf.Clamp(lookPitch - look.y, -30f, 50f);
            }
            else
            {
                lookYaw = Mathf.Lerp(lookYaw, 0f, 1f - Mathf.Exp(-3f * dt));
                lookPitch = Mathf.Lerp(lookPitch, 0f, 1f - Mathf.Exp(-3f * dt));
            }
            if ((Keyboard.current != null && Keyboard.current.bKey.isPressed) || (gp != null && gp.rightStickButton.isPressed)) lookYaw = 180f; // look back

            float speed = car.Body != null ? car.Body.linearVelocity.magnitude : 0f;
            Transform t = car.transform;

            switch (Mode)
            {
                case CameraMode.Chase:
                case CameraMode.ChaseFar:
                    {
                        Vector3 vel = car.Body.linearVelocity;
                        vel.y = 0f;
                        Vector3 fwd = t.forward;
                        fwd.y = 0f;
                        fwd.Normalize();
                        Vector3 heading = fwd;
                        if (vel.magnitude > 4f)
                        {
                            Vector3 vdir = vel.normalized;
                            if (Vector3.Dot(vdir, fwd) < -0.3f) vdir = fwd; // reversing: stay behind the car
                            heading = Vector3.Slerp(fwd, vdir, 0.35f).normalized;
                        }
                        chaseDir = Vector3.Slerp(chaseDir, heading, 1f - Mathf.Exp(-5f * dt)).normalized;

                        Vector3 desired = DesiredChasePos(speed);
                        smoothPos = Vector3.Lerp(smoothPos, desired, 1f - Mathf.Exp(-14f * dt));
                        // keep the camera out of buildings
                        Vector3 pivot = t.position + Vector3.up * 1.2f;
                        Vector3 toCam = smoothPos - pivot;
                        Vector3 final = smoothPos;
                        if (Physics.SphereCast(pivot, 0.3f, toCam.normalized, out RaycastHit hit, toCam.magnitude, 1 << 0, QueryTriggerInteraction.Ignore))
                            final = pivot + toCam.normalized * Mathf.Max(0.5f, hit.distance - 0.1f);
                        transform.position = final + Shake(speed, dt);
                        Vector3 lookAt = t.position + Vector3.up * (0.75f + car.Spec.heightM * 0.25f) + chaseDir * 2.5f;
                        transform.rotation = Quaternion.LookRotation(lookAt - transform.position, Vector3.up);
                        fov = Mathf.Lerp(fov, Mathf.Lerp(58f, 74f, Mathf.Clamp01(speed / 75f)), 1f - Mathf.Exp(-3f * dt));
                        Cam.nearClipPlane = 0.1f;
                        break;
                    }
                case CameraMode.Cockpit:
                    {
                        Vector3 eye = car.Visual != null ? car.Visual.driverEye : new Vector3(-0.35f, 1.1f, 0f);
                        // head sways with G-forces
                        Vector3 targetHead = new Vector3(-car.LateralG * 0.035f, -Mathf.Abs(car.LongitudinalG) * 0.01f, -car.LongitudinalG * 0.03f);
                        headOffset = Vector3.Lerp(headOffset, targetHead, 1f - Mathf.Exp(-6f * dt));
                        transform.position = t.TransformPoint(eye + headOffset);
                        float steerLook = car.SteerAngle * 0.35f;
                        transform.rotation = t.rotation * Quaternion.Euler(4f + lookPitch, lookYaw + steerLook, -car.LateralG * 1.5f);
                        fov = Mathf.Lerp(fov, 68f, 1f - Mathf.Exp(-3f * dt));
                        Cam.nearClipPlane = 0.03f;
                        break;
                    }
                case CameraMode.Hood:
                    {
                        Vector3 hood = car.Visual != null ? car.Visual.hoodCamera : new Vector3(0, 1.1f, 1f);
                        transform.position = t.TransformPoint(hood);
                        transform.rotation = t.rotation * Quaternion.Euler(2f + lookPitch, lookYaw, 0f);
                        fov = Mathf.Lerp(fov, 64f, 1f - Mathf.Exp(-3f * dt));
                        Cam.nearClipPlane = 0.05f;
                        break;
                    }
                default:
                    {
                        transform.position = t.TransformPoint(new Vector3(0f, 0.42f, car.Spec.lengthM * 0.5f + 0.05f));
                        transform.rotation = t.rotation * Quaternion.Euler(lookPitch, lookYaw, 0f);
                        fov = Mathf.Lerp(fov, 70f, 1f - Mathf.Exp(-3f * dt));
                        Cam.nearClipPlane = 0.05f;
                        break;
                    }
            }
            Cam.fieldOfView = fov;
        }

        Vector3 Shake(float speed, float dt)
        {
            shakeTime += dt;
            float amp = Mathf.Clamp01((speed - 25f) / 60f) * 0.022f;
            float bump = car != null ? Mathf.Clamp01(Mathf.Abs(car.LongitudinalG) - 0.6f) * 0.02f : 0f;
            amp += bump;
            if (amp <= 0f) return Vector3.zero;
            return new Vector3(Mathf.PerlinNoise(shakeTime * 9f, 0.3f) - 0.5f, Mathf.PerlinNoise(0.7f, shakeTime * 11f) - 0.5f, 0f) * amp * 2f;
        }

        void UpdateOrbit(float dt, Mouse mouse, Gamepad gp)
        {
            bool input = false;
            if (mouse != null && (mouse.leftButton.isPressed || mouse.rightButton.isPressed) && !UIFactory.PointerOverUI())
            {
                Vector2 d = mouse.delta.ReadValue();
                orbitYaw += d.x * 0.25f;
                orbitPitch = Mathf.Clamp(orbitPitch - d.y * 0.15f, -2f, 45f);
                input = d.sqrMagnitude > 0.01f;
            }
            if (mouse != null)
            {
                float scroll = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scroll) > 0.01f && !UIFactory.PointerOverUI())
                {
                    orbitRadius = Mathf.Clamp(orbitRadius - Mathf.Sign(scroll) * 0.5f, 4.5f, 14f);
                    input = true;
                }
            }
            if (gp != null)
            {
                Vector2 rs = gp.rightStick.ReadValue();
                if (rs.sqrMagnitude > 0.02f)
                {
                    orbitYaw += rs.x * 90f * dt;
                    orbitPitch = Mathf.Clamp(orbitPitch - rs.y * 60f * dt, -2f, 45f);
                    input = true;
                }
            }
            orbitIdle = input ? 0f : orbitIdle + dt;
            if (orbitIdle > 2.5f) orbitYaw += orbitAutoSpin * dt;

            Quaternion rot = Quaternion.Euler(orbitPitch, orbitYaw, 0f);
            Vector3 target = orbitCentre + Vector3.up * 0.6f;
            transform.position = target + Vector3.up * (orbitHeight - 0.6f) * 0.3f - rot * Vector3.forward * orbitRadius;
            transform.LookAt(target);
            Cam.nearClipPlane = 0.1f;
        }
    }
}
