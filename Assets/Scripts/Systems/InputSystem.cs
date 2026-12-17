using UnityEngine;
using UnityEngine.InputSystem;
using Match3Engine.Core;

namespace Match3Engine.Systems
{
    public class InputSystem : MonoBehaviour
    {
        public GameController gameController;

        private Vector2 startTouchPosition;
        private Vector2 endTouchPosition;
        private bool isDragging = false;

        private float swipeThreshold = 0.5f;

        // A press and release closer together than this, in tiles, is a tap
        private float tapThreshold = 0.25f;

        // Callbacks run once per input event, not once per frame, so a quick flick whose press and
        // release land in the same frame (a slow laptop, a busy browser tab) still has its own start
        // and end point instead of turning into a tap. <Pointer> covers the mouse and the touchscreen
        private InputAction pointAction;
        private InputAction pressAction;

        private void OnEnable()
        {
            pointAction = new InputAction("Point", InputActionType.PassThrough, "<Pointer>/position");
            pressAction = new InputAction("Press", InputActionType.Button, "<Pointer>/press");
            pressAction.started += OnPress;
            pressAction.canceled += OnRelease;
            pointAction.Enable();
            pressAction.Enable();
            isDragging = false;
        }

        private void OnDisable()
        {
            if (pressAction != null)
            {
                pressAction.started -= OnPress;
                pressAction.canceled -= OnRelease;
                pressAction.Dispose();
                pressAction = null;
            }
            if (pointAction != null)
            {
                pointAction.Dispose();
                pointAction = null;
            }
            isDragging = false;
        }

        private Vector2 PointerWorld(InputAction.CallbackContext context)
        {
            // The position of the device that pressed, as it was at this event
            Vector2 screen = context.control.device is Pointer pointer ? pointer.position.ReadValue() : pointAction.ReadValue<Vector2>();
            return Camera.main.ScreenToWorldPoint(screen);
        }

        private void OnPress(InputAction.CallbackContext context)
        {
            if (Camera.main == null) return;
            startTouchPosition = PointerWorld(context);
            isDragging = true;
        }

        private void OnRelease(InputAction.CallbackContext context)
        {
            if (!isDragging || Camera.main == null) return;
            endTouchPosition = PointerWorld(context);
            isDragging = false;
            CalculateSwipe();
        }

        private void CalculateSwipe()
        {
            Vector2 swipeDelta = endTouchPosition - startTouchPosition;

            // Barely moved: that is a tap, which fires a power-up where it stands
            if (swipeDelta.magnitude <= tapThreshold)
            {
                Vector2Int tapped = new Vector2Int(Mathf.RoundToInt(startTouchPosition.x), Mathf.RoundToInt(startTouchPosition.y));
                gameController.ProcessPlayerSwap(tapped, tapped);
                return;
            }

            // Did I swipe far enough?
            if (swipeDelta.magnitude > swipeThreshold)
            {
                // I need to round the coordinates to find the exact grid slot I clicked
                int startX = Mathf.RoundToInt(startTouchPosition.x);
                int startY = Mathf.RoundToInt(startTouchPosition.y);

                Vector2Int posA = new Vector2Int(startX, startY);
                Vector2Int posB = posA;

                // Figuring out the direction of my swipe
                if (Mathf.Abs(swipeDelta.x) > Mathf.Abs(swipeDelta.y))
                {
                    if (swipeDelta.x > 0) posB.x += 1;
                    else posB.x -= 1;
                }
                else
                {
                    if (swipeDelta.y > 0) posB.y += 1;
                    else posB.y -= 1;
                }

                // Sending the command to my engine
                gameController.ProcessPlayerSwap(posA, posB);
            }
        }
    }
}