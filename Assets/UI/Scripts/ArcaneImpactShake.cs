using System.Collections;
using UnityEngine;

namespace CardGame.UI
{
    /// <summary>Small target-only displacement. Always restores the original layout position.</summary>
    public sealed class ArcaneImpactShake : MonoBehaviour
    {
        private RectTransform rect;private Vector2 origin;private Coroutine motion;
        public bool Running=>motion!=null;
        public void Play()
        {
            Cancel();if(!ArcaneFeedbackPreferences.Shake||!isActiveAndEnabled)return;
            rect=transform as RectTransform;if(rect==null)return;origin=rect.anchoredPosition;motion=StartCoroutine(Animate());
        }
        private IEnumerator Animate()
        {
            for(float t=0;t<.14f;t+=Time.unscaledDeltaTime){
                if(!ArcaneFeedbackPreferences.Shake)break;
                rect.anchoredPosition=origin+new Vector2(Mathf.Sin(t*150),Mathf.Cos(t*110))*(3f*(1-t/.14f));yield return null;
            }
            if(rect!=null)rect.anchoredPosition=origin;motion=null;
        }
        public void Cancel(){if(motion!=null){StopCoroutine(motion);if(rect!=null)rect.anchoredPosition=origin;motion=null;}}
        private void OnDisable(){Cancel();}
    }
}
