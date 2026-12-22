using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Match3Engine.View
{
    // A button that gives a little under the finger and springs back
    [RequireComponent(typeof(Button))]
    public class PressScale : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        private const float pressedScale = 0.93f;
        private const float releaseDuration = 0.18f;

        private bool pressed;
        private Coroutine release;

        public void OnPointerDown(PointerEventData eventData)
        {
            if (!GetComponent<Button>().IsInteractable()) return;

            StopRelease();
            pressed = true;
            transform.localScale = Vector3.one * pressedScale;
        }

        public void OnPointerUp(PointerEventData eventData) { Release(); }
        public void OnPointerExit(PointerEventData eventData) { Release(); }

        private void Release()
        {
            if (!pressed) return;

            pressed = false;
            StopRelease();
            if (isActiveAndEnabled) release = StartCoroutine(SpringBack());
        }

        // On unscaled time, because the watch buttons change how fast the game runs
        private IEnumerator SpringBack()
        {
            for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / releaseDuration)
            {
                transform.localScale = Vector3.one * Mathf.LerpUnclamped(pressedScale, 1f, Ease.OutBack(t));
                yield return null;
            }

            transform.localScale = Vector3.one;
            release = null;
        }

        private void StopRelease()
        {
            if (release != null) StopCoroutine(release);
            release = null;
        }

        // Most buttons close the panel they are on, which stops the spring half way
        private void OnDisable()
        {
            pressed = false;
            release = null;
            transform.localScale = Vector3.one;
        }
    }
}
