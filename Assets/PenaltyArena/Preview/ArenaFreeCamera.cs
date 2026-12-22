using UnityEngine;
using UnityEngine.InputSystem;

namespace PenaltyKickRL.Preview
{
    // Preview camera only: attach explicitly, never to a training agent.
    public sealed class ArenaFreeCamera : MonoBehaviour
    {
        public float moveSpeed = 8f;
        public float lookSensitivity = 0.15f;
        public float scrollSpeed = 3f;
        Vector3 homePosition;
        Quaternion homeRotation;
        float yaw, pitch;
        bool looking;

        void Awake()
        {
            homePosition = transform.position;
            homeRotation = transform.rotation;
            ReadAngles();
        }

        void ReadAngles()
        {
            yaw = transform.eulerAngles.y;
            pitch = Mathf.DeltaAngle(0, transform.eulerAngles.x);
        }

        void Update()
        {
            var keyboard = Keyboard.current;
            var mouse = Mouse.current;
            if (keyboard == null || mouse == null) return;
            if (keyboard.escapeKey.wasPressedThisFrame) ReleaseMouse();
            if (mouse.rightButton.wasPressedThisFrame)
            {
                looking = true;
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
            if (mouse.rightButton.wasReleasedThisFrame) ReleaseMouse();
            if (keyboard.rKey.wasPressedThisFrame)
            {
                transform.SetPositionAndRotation(homePosition, homeRotation);
                ReadAngles();
            }
            if (looking)
            {
                var delta = mouse.delta.ReadValue() * lookSensitivity;
                yaw += delta.x;
                pitch = Mathf.Clamp(pitch - delta.y, -85f, 85f);
                transform.rotation = Quaternion.Euler(pitch, yaw, 0);
            }
            Vector3 movement = Vector3.zero;
            if (keyboard.wKey.isPressed) movement += transform.forward;
            if (keyboard.sKey.isPressed) movement -= transform.forward;
            if (keyboard.aKey.isPressed) movement -= transform.right;
            if (keyboard.dKey.isPressed) movement += transform.right;
            if (keyboard.qKey.isPressed) movement -= Vector3.up;
            if (keyboard.eKey.isPressed) movement += Vector3.up;
            float boost = keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed ? 3f : 1f;
            transform.position += Vector3.ClampMagnitude(movement, 1) * moveSpeed * boost * Time.unscaledDeltaTime;
            transform.position += transform.forward * (mouse.scroll.ReadValue().y / 120f) * scrollSpeed;
        }

        void ReleaseMouse()
        {
            if (!looking) return;
            looking = false;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
        void OnDisable() => ReleaseMouse();
        void OnApplicationFocus(bool focused) { if (!focused) ReleaseMouse(); }
        void OnGUI()
        {
            GUI.Box(new Rect(12, 12, 650, 50),
                "RMB + mouse: look | WASD: move | Q/E: down/up | Wheel: forward/back\nShift: faster | R: reset view | Esc: release mouse | Preview only");
        }
    }
}
