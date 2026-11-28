using UnityEngine;
using UnityEngine.InputSystem;

namespace RealisticDriving
{
    /// <summary>
    /// Reads keyboard / gamepad with the Input System and produces smoothed driver inputs.
    /// Keyboard inputs are ramped like a real pedal/steering wheel would be moved.
    /// </summary>
    public class CarInput : MonoBehaviour
    {
        public float Throttle { get; private set; }
        public float Brake { get; private set; }
        public float Steer { get; private set; }
        public float Handbrake { get; private set; }
        public bool Horn { get; private set; }
        public bool UsingGamepad { get; private set; }

        public float SpeedForSteerRate { get; set; }

        CarController car;

        void Awake()
        {
            car = GetComponent<CarController>();
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            if (Time.timeScale <= 0f) return;

            var kb = Keyboard.current;
            var gp = Gamepad.current;

            float kThrottle = 0, kBrake = 0, kSteer = 0, kHand = 0;
            if (kb != null)
            {
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) kThrottle = 1;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) kBrake = 1;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) kSteer -= 1;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) kSteer += 1;
                if (kb.spaceKey.isPressed) kHand = 1;
                Horn = kb.hKey.isPressed;
            }

            float gThrottle = 0, gBrake = 0, gSteer = 0, gHand = 0;
            if (gp != null)
            {
                gThrottle = gp.rightTrigger.ReadValue();
                gBrake = gp.leftTrigger.ReadValue();
                float sx = gp.leftStick.ReadValue().x;
                sx = Mathf.Abs(sx) < 0.08f ? 0f : Mathf.Sign(sx) * (Mathf.Abs(sx) - 0.08f) / 0.92f;
                gSteer = Mathf.Sign(sx) * Mathf.Pow(Mathf.Abs(sx), 1.5f);
                gHand = gp.buttonSouth.isPressed ? 1f : 0f;
                if (gp.leftStickButton.isPressed) Horn = true;
                if (Mathf.Abs(gSteer) > 0.05f || gThrottle > 0.05f || gBrake > 0.05f) UsingGamepad = true;
            }
            if (kThrottle + kBrake + Mathf.Abs(kSteer) + kHand > 0) UsingGamepad = false;

            float speed = car != null ? Mathf.Abs(car.ForwardSpeed) : 0f;

            if (UsingGamepad)
            {
                Throttle = Mathf.MoveTowards(Throttle, gThrottle, 10f * dt);
                Brake = Mathf.MoveTowards(Brake, gBrake, 12f * dt);
                Steer = Mathf.MoveTowards(Steer, gSteer, 8f * dt);
                Handbrake = gHand;
            }
            else
            {
                Throttle = Mathf.MoveTowards(Throttle, kThrottle, (kThrottle > Throttle ? 3.5f : 7f) * dt);
                Brake = Mathf.MoveTowards(Brake, kBrake, (kBrake > Brake ? 5f : 9f) * dt);
                // steering slows down with speed, and self-centres faster than it turns in
                float turnRate = Mathf.Lerp(3.2f, 1.4f, Mathf.Clamp01(speed / 45f));
                bool centring = Mathf.Abs(kSteer) < 0.01f || Mathf.Sign(kSteer) != Mathf.Sign(Steer);
                Steer = Mathf.MoveTowards(Steer, kSteer, (centring ? turnRate * 1.8f : turnRate) * dt);
                Handbrake = kHand;
            }
        }

        public void ResetInputs()
        {
            Throttle = Brake = Steer = Handbrake = 0f;
        }

        // ------------------------------------------------------------------ edge-triggered helpers

        public static bool Pressed(Key key)
        {
            var kb = Keyboard.current;
            return kb != null && kb[key].wasPressedThisFrame;
        }

        public static bool PadPressed(System.Func<Gamepad, UnityEngine.InputSystem.Controls.ButtonControl> sel)
        {
            var gp = Gamepad.current;
            return gp != null && sel(gp).wasPressedThisFrame;
        }
    }
}
