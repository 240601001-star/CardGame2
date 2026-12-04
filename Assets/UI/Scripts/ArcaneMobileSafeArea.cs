using UnityEngine;
using UnityEngine.UI;

namespace CardGame.UI
{
    public sealed class ArcaneMobileSafeArea : MonoBehaviour
    {
        private Rect last;private Vector2 size;
        public static Rect Normalize(Rect safe,int width,int height)
        {
            if(width<=0||height<=0||safe.width<=0||safe.height<=0)return new Rect(0,0,1,1);
            float left=Mathf.Clamp01(safe.xMin/width),bottom=Mathf.Clamp01(safe.yMin/height);
            float right=Mathf.Clamp01(safe.xMax/width),top=Mathf.Clamp01(safe.yMax/height);
            return Rect.MinMaxRect(left,bottom,right,top);
        }
        private void LateUpdate(){Apply();}
        private void OnEnable(){Apply();}
        private void Apply()
        {
            if(!ArcaneMobile.Enabled)return;
            var safe=Screen.safeArea;var screen=new Vector2(Screen.width,Screen.height);if(last==safe&&size==screen)return;last=safe;size=screen;
            var fit=GetComponent<AspectRatioFitter>();if(fit!=null)fit.enabled=false;
            var r=Normalize(safe,Screen.width,Screen.height);var rect=(RectTransform)transform;rect.anchorMin=r.min;rect.anchorMax=r.max;rect.offsetMin=rect.offsetMax=Vector2.zero;
        }
    }
}
