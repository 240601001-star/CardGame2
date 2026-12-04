using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace CardGame.UI
{
    /// <summary>Android presentation only. The editor flag is for isolated layout verification.</summary>
    public static class ArcaneMobile
    {
        public static bool PreviewInEditor { get; set; }
        public static bool Enabled=>Application.platform==RuntimePlatform.Android||(Application.isEditor&&PreviewInEditor);
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset(){
#if UNITY_EDITOR
            PreviewInEditor=UnityEditor.EditorPrefs.GetBool("ArcaneDuel.MobilePreview",false);
#else
            PreviewInEditor=false;
#endif
        }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Boot()
        {
            if(Application.platform!=RuntimePlatform.Android)return;
            Application.targetFrameRate=30;
            Screen.orientation=ScreenOrientation.AutoRotation;
            Screen.autorotateToLandscapeLeft=Screen.autorotateToLandscapeRight=true;
            Screen.autorotateToPortrait=Screen.autorotateToPortraitUpsideDown=false;
        }
        public static Transform ScrollArea(Transform frame)
        {
            var viewport=new GameObject("MobileViewport",typeof(RectTransform),typeof(Image),typeof(RectMask2D));viewport.transform.SetParent(frame,false);
            ArcaneUIFactory.Rect(viewport.GetComponent<RectTransform>(),.025f,.025f,.975f,.88f);
            var image=viewport.GetComponent<Image>();image.color=Color.clear;image.raycastTarget=true;
            var content=new GameObject("MobileScrollContent",typeof(RectTransform));content.transform.SetParent(viewport.transform,false);
            var rect=content.GetComponent<RectTransform>();rect.anchorMin=Vector2.zero;rect.anchorMax=Vector2.up;rect.pivot=new Vector2(0,.5f);rect.sizeDelta=new Vector2(760,0);
            var scroll=viewport.AddComponent<ScrollRect>();scroll.viewport=viewport.GetComponent<RectTransform>();scroll.content=rect;scroll.horizontal=true;scroll.vertical=false;scroll.movementType=ScrollRect.MovementType.Clamped;scroll.inertia=true;scroll.scrollSensitivity=30;
            return content.transform;
        }
        public static void CardPosition(Transform content,RectTransform card,int index,int count)
        {
            var parent=content as RectTransform;float available=((RectTransform)content.parent).rect.width;
            float width=Mathf.Max(150,available/Mathf.Min(4,Mathf.Max(1,count)));
            parent.sizeDelta=new Vector2(Mathf.Max(available,count*width),0);
            card.anchorMin=Vector2.zero;card.anchorMax=Vector2.up;card.pivot=new Vector2(0,.5f);card.sizeDelta=new Vector2(width-10,0);card.offsetMin=new Vector2(index*width,4);card.offsetMax=new Vector2(index*width+width-10,-4);
        }
    }
}
