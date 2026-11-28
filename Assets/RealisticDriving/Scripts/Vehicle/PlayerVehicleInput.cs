using UnityEngine;
using UnityEngine.InputSystem;

namespace RealisticDriving
{
    /// <summary>
    /// Reads keyboard and gamepad (Input System) and feeds the vehicle controller.
    /// Keyboard inputs are ramped like a real driver's hands and feet; analog inputs pass through.
    /// </summary>
    [RequireComponent(typeof(VehicleController))]
    public sealed class PlayerVehicleInput : MonoBehaviour
    {
        public bool InputEnabled = true;

        VehicleController _car;
        float _steer, _accel, _brake;
        public bool LastInputWasGamepad { get; private set; }

        // Edge-triggered actions consumed by other systems.
        public bool CameraPressed { get; private set; }
        public bool ResetPressed { get; private set; }
        public bool LightsPressed { get; private set; }
        public bool HornHeld { get; private set; }
        public bool LookBackHeld { get; private set; }
        public Vector2 LookInput { get; private set; }

        void Awake()
        {
            _car = GetComponent<VehicleController>();
        }

        void Update()
        {
            CameraPressed = ResetPressed = LightsPressed = false;
            HornHeld = LookBackHeld = false;
            LookInput = Vector2.zero;
            if (_car == null) return;
            if (!InputEnabled)
            {
                _car.AccelInput = 0f;
                _car.BrakeInput = 0f;
                _car.SteerInput = 0f;
                _car.HandbrakeInput = false;
                return;
            }

            float dt = Time.unscaledDeltaTime;
            var kb = Keyboard.current;
            var pad = Gamepad.current;

            float kSteer = 0f, kAccel = 0f, kBrake = 0f;
            bool kHand = false, shiftUp = false, shiftDown = false;
            if (kb != null)
            {
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) kSteer -= 1f;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) kSteer += 1f;
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) kAccel = 1f;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) kBrake = 1f;
                kHand = kb.spaceKey.isPressed;
                shiftUp = kb.eKey.wasPressedThisFrame || kb.leftShiftKey.wasPressedThisFrame;
                shiftDown = kb.qKey.wasPressedThisFrame || kb.leftCtrlKey.wasPressedThisFrame;
                CameraPressed |= kb.cKey.wasPressedThisFrame;
                ResetPressed |= kb.rKey.wasPressedThisFrame;
                LightsPressed |= kb.lKey.wasPressedThisFrame;
                HornHeld |= kb.hKey.isPressed;
                LookBackHeld |= kb.bKey.isPressed;
                if (kSteer != 0f || kAccel > 0f || kBrake > 0f || kHand) LastInputWasGamepad = false;
            }

            float pSteer = 0f, pAccel = 0f, pBrake = 0f;
            bool pHand = false;
            if (pad != null)
            {
                float sx = pad.leftStick.ReadValue().x;
                sx = Mathf.Abs(sx) < 0.08f ? 0f : Mathf.Sign(sx) * Mathf.InverseLerp(0.08f, 1f, Mathf.Abs(sx));
                pSteer = MathUtil.SignedPow(sx, 1.6f);
                pAccel = pad.rightTrigger.ReadValue();
                pBrake = pad.leftTrigger.ReadValue();
                pHand = pad.buttonSouth.isPressed;
                shiftUp |= pad.rightShoulder.wasPressedThisFrame || pad.buttonEast.wasPressedThisFrame;
                shiftDown |= pad.leftShoulder.wasPressedThisFrame || pad.buttonWest.wasPressedThisFrame;
                CameraPressed |= pad.buttonNorth.wasPressedThisFrame;
                ResetPressed |= pad.selectButton.wasPressedThisFrame;
                LightsPressed |= pad.dpad.up.wasPressedThisFrame;
                HornHeld |= pad.leftStickButton.isPressed;
                LookBackHeld |= pad.rightStickButton.isPressed;
                LookInput = pad.rightStick.ReadValue();
                if (Mathf.Abs(sx) > 0.1f || pAccel > 0.05f || pBrake > 0.05f) LastInputWasGamepad = true;
            }

            // Keyboard steering: faster at low speed, quick return to centre.
            float speed = Mathf.Abs(_car.ForwardSpeed);
            float steerRate = Mathf.Lerp(3.2f, 1.6f, Mathf.Clamp01(speed / 40f));
            if (kSteer != 0f)
            {
                float rate = (Mathf.Sign(kSteer) != Mathf.Sign(_steer) && Mathf.Abs(_steer) > 0.01f) ? steerRate * 2.2f : steerRate;
                _steer = Mathf.MoveTowards(_steer, kSteer, rate * dt);
            }
            else _steer = Mathf.MoveTowards(_steer, 0f, steerRate * 1.8f * dt);

            _accel = Mathf.MoveTowards(_accel, kAccel, (kAccel > _accel ? 4.5f : 7f) * dt);
            _brake = Mathf.MoveTowards(_brake, kBrake, (kBrake > _brake ? 6f : 9f) * dt);

            bool padActive = pad != null && LastInputWasGamepad;
            _car.SteerInput = padActive ? pSteer : _steer;
            _car.AccelInput = Mathf.Max(_accel, pAccel);
            _car.BrakeInput = Mathf.Max(_brake, pBrake);
            _car.HandbrakeInput = kHand || pHand;
            if (shiftUp) _car.ShiftUp();
            if (shiftDown) _car.ShiftDown();
        }

        public void ClearInputs()
        {
            _steer = _accel = _brake = 0f;
            if (_car == null) return;
            _car.SteerInput = 0f;
            _car.AccelInput = 0f;
            _car.BrakeInput = 0f;
            _car.HandbrakeInput = false;
        }
    }
}
