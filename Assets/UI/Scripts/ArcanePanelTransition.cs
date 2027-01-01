using System.Collections;
using UnityEngine;

namespace CardGame.UI
{
    /// <summary>Smooth fade + subtle scale pop when a panel or modal opens.</summary>
    [DisallowMultipleComponent]
    public sealed class ArcanePanelTransition : MonoBehaviour
    {
        private const float Duration = 0.16f;
        private CanvasGroup group;
        private Coroutine routine;

        private void OnEnable()
        {
            if (group == null)
            {
                group = GetComponent<CanvasGroup>();
                if (group == null) group = gameObject.AddComponent<CanvasGroup>();
            }
            if (!Application.isPlaying || !ArcaneFeedbackPreferences.Motion)
            {
                group.alpha = 1f;
                transform.localScale = Vector3.one;
                return;
            }
            if (routine != null) StopCoroutine(routine);
            routine = StartCoroutine(AnimateIn());
        }

        private IEnumerator AnimateIn()
        {
            group.alpha = 0f;
            transform.localScale = new Vector3(0.97f, 0.97f, 1f);
            for (float t = 0f; t < Duration; t += Time.unscaledDeltaTime)
            {
                float p = Mathf.SmoothStep(0f, 1f, t / Duration);
                group.alpha = p;
                float s = Mathf.Lerp(0.97f, 1f, p);
                transform.localScale = new Vector3(s, s, 1f);
                yield return null;
            }
            group.alpha = 1f;
            transform.localScale = Vector3.one;
            routine = null;
        }

        private void OnDisable()
        {
            if (routine != null) { StopCoroutine(routine); routine = null; }
            if (group != null) group.alpha = 1f;
            transform.localScale = Vector3.one;
        }
    }
}
