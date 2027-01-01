using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace CardGame.UI
{
    /// <summary>Subtle tactile hover &amp; press scale animation for all UI buttons.</summary>
    [DisallowMultipleComponent]
    public sealed class ArcaneButtonJuice : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
    {
        private const float HoverScale = 1.035f;
        private const float PressScale = 0.965f;
        private const float Speed = 14f;

        private Button button;
        private bool hovered;
        private bool pressed;
        private float current = 1f;

        private void Awake()
        {
            button = GetComponent<Button>();
        }

        public void OnPointerEnter(PointerEventData eventData) { hovered = true; }
        public void OnPointerExit(PointerEventData eventData) { hovered = false; pressed = false; }
        public void OnPointerDown(PointerEventData eventData) { pressed = true; }
        public void OnPointerUp(PointerEventData eventData) { pressed = false; }

        private void Update()
        {
            bool active = button != null && button.interactable && ArcaneFeedbackPreferences.Motion;
            float target = !active ? 1f : pressed ? PressScale : hovered ? HoverScale : 1f;
            if (Mathf.Approximately(current, target)) return;
            current = Mathf.Lerp(current, target, Mathf.Clamp01(Time.unscaledDeltaTime * Speed));
            if (Mathf.Abs(current - target) < 0.001f) current = target;
            transform.localScale = new Vector3(current, current, 1f);
        }

        private void OnDisable()
        {
            hovered = false;
            pressed = false;
            current = 1f;
            transform.localScale = Vector3.one;
        }
    }
}
