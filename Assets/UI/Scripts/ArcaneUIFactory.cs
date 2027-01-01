using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem.UI;
#endif

namespace CardGame.UI
{
    public static class ArcaneUIFactory
    {
        public static readonly Color Gold=new Color(.93f,.76f,.43f);
        public static readonly Color Ink=new Color(.025f,.022f,.025f);
        private static ArcaneUITheme Theme=>ArcaneUITheme.Current!=null?ArcaneUITheme.Current:throw new System.InvalidOperationException("Arcane UI Theme asset is missing.");
        private static GameObject Clone(GameObject prefab,Transform parent)
        {
#if UNITY_EDITOR
            if(!Application.isPlaying)return (GameObject)UnityEditor.PrefabUtility.InstantiatePrefab(prefab,parent);
#endif
            return Object.Instantiate(prefab,parent,false);
        }
        public static void Rect(RectTransform rect,float x0,float y0,float x1,float y1)
        {rect.anchorMin=new Vector2(x0,y0);rect.anchorMax=new Vector2(x1,y1);rect.offsetMin=rect.offsetMax=Vector2.zero;}
        public static Transform Canvas(string name,int order)
        {
            var go=new GameObject(name,typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));
            go.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;go.GetComponent<Canvas>().sortingOrder=order;
            var scaler=go.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution=ArcaneMobile.Enabled?new Vector2(1280,720):new Vector2(1920,1080);scaler.screenMatchMode=CanvasScaler.ScreenMatchMode.Expand;go.AddComponent<ArcaneCanvasScale>();
            if(Object.FindAnyObjectByType<EventSystem>()==null)
            {
                var events=new GameObject("UIEventSystem",typeof(EventSystem));
#if ENABLE_INPUT_SYSTEM
                events.AddComponent<InputSystemUIInputModule>();
#else
                events.AddComponent<StandaloneInputModule>();
#endif
            }
            return go.transform;
        }
        public static Transform SafeContent(Transform parent)
        {
            var go=new GameObject("AspectSafeContent",typeof(RectTransform),typeof(ArcaneResponsiveSafeArea));go.transform.SetParent(parent,false);
            Rect(go.GetComponent<RectTransform>(),0,0,1,1);
            go.GetComponent<ArcaneResponsiveSafeArea>().ApplyNow();
            return go.transform;
        }
        public static void ApplyCoverAspect(GameObject go,float ratio=16f/9f)
        {
            if(go==null)return;
            var fit=go.GetComponent<AspectRatioFitter>();
            if(fit==null)fit=go.AddComponent<AspectRatioFitter>();
            fit.aspectMode=AspectRatioFitter.AspectMode.EnvelopeParent;
            fit.aspectRatio=ratio;
        }
        public static RectTransform FullBackdrop(string name,Transform canvas,Color color,bool textured=false)
        {
            var go=new GameObject(name,typeof(RectTransform),typeof(Image));
            go.transform.SetParent(canvas,false);
            go.transform.SetAsFirstSibling();
            var rect=go.GetComponent<RectTransform>();
            Rect(rect,0,0,1,1);
            var img=go.GetComponent<Image>();
            if(textured && ArcaneUITheme.Current!=null){img.sprite=ArcaneUITheme.Current.Get("Leather");img.type=Image.Type.Simple;img.preserveAspect=false;ApplyCoverAspect(go,16f/9f);}
            img.color=color;
            img.raycastTarget=true;
            return rect;
        }
        public static RectTransform Panel(string name,Transform parent,float x0,float y0,float x1,float y1,Color tint)
        {
            var go=Clone(Theme.panelPrefab,parent);go.name=name;var rect=go.GetComponent<RectTransform>();Rect(rect,x0,y0,x1,y1);
            var image=go.GetComponent<Image>();image.raycastTarget=false;
            bool primitive=name=="Divider"||name=="GoldLine"||name=="Fill"||name=="Cost"||name=="Checkmark"||name=="Portrait"||name=="Checkbox";
            if(tint.a==0){image.sprite=null;image.color=Color.clear;}
            else if(primitive){image.sprite=null;image.color=tint;}
            else if(name.Contains("Background")){image.sprite=Theme.Get("Leather");image.type=Image.Type.Simple;image.color=new Color(.82f,.80f,.78f,tint.a);ApplyCoverAspect(go,16f/9f);}
            else{image.color=new Color(1,1,1,tint.a);if(image.sprite!=null && image.sprite.border!=Vector4.zero)image.type=Image.Type.Sliced;}
            return rect;
        }
        public static TMP_Text Label(string name,Transform parent,string value,float x0,float y0,float x1,float y1,int size,Color color,TextAnchor align=TextAnchor.MiddleCenter)
        {
            var go=Clone(Theme.textPrefab,parent);go.name=name;Rect(go.GetComponent<RectTransform>(),x0,y0,x1,y1);
            var text=go.GetComponent<TMP_Text>();text.text=value;text.font=size>=24?Theme.titleFont:Theme.bodyFont;text.fontSize=size*1.5f;text.color=color;text.alignment=Alignment(align);text.raycastTarget=false;text.enableAutoSizing=true;text.fontSizeMax=size*1.5f;text.fontSizeMin=Mathf.Max(8f,size*.55f);text.overflowMode=TextOverflowModes.Ellipsis;return text;
        }
        public static TextAlignmentOptions Alignment(TextAnchor anchor)
        {
            switch(anchor){case TextAnchor.MiddleLeft:return TextAlignmentOptions.MidlineLeft;case TextAnchor.MiddleRight:return TextAlignmentOptions.MidlineRight;case TextAnchor.UpperLeft:return TextAlignmentOptions.TopLeft;case TextAnchor.UpperCenter:return TextAlignmentOptions.Top;default:return TextAlignmentOptions.Center;}
        }
        public static Button Button(string name,Transform parent,string value,float x0,float y0,float x1,float y1,UnityEngine.Events.UnityAction action)
        {
            var go=Clone(Theme.buttonPrefab,parent);go.name=name;Rect(go.GetComponent<RectTransform>(),x0,y0,x1,y1);
            go.GetComponentInChildren<TMP_Text>(true).text=value;var button=go.GetComponent<Button>();button.onClick.RemoveAllListeners();button.onClick.AddListener(action);StyleButton(button);if(Application.isPlaying)ArcaneUIAudio.Bind(button);return button;
        }
        /// <summary>Secondary action: muted frame and text, so only the main action shines.</summary>
        public static Button Quiet(Button button)
        {
            button.GetComponent<Image>().color=new Color(.58f,.56f,.54f);
            var text=button.GetComponentInChildren<TMP_Text>(true);if(text!=null)text.color=new Color(.80f,.76f,.69f);
            return button;
        }
        public static void StyleButton(Button button)
        {
            var text=button.GetComponentInChildren<TMP_Text>(true);if(text==null)return;
            text.font=Theme.bodyFont;text.fontStyle=FontStyles.Normal;text.enableAutoSizing=true;
            text.fontSize=24;text.fontSizeMax=24;text.fontSizeMin=10;
            text.margin=new Vector4(6,2,6,2);text.alignment=TextAlignmentOptions.Center;text.overflowMode=TextOverflowModes.Ellipsis;
            var btnImg=button.GetComponent<Image>();
            if(btnImg!=null && btnImg.sprite!=null){
                if(btnImg.sprite.border!=Vector4.zero)btnImg.type=Image.Type.Sliced;
                else if(btnImg.sprite.name.StartsWith("Tactic")||btnImg.sprite.name.StartsWith("Icon"))btnImg.preserveAspect=true;
            }
            if(Application.isPlaying && button.GetComponent<ArcaneButtonJuice>()==null)button.gameObject.AddComponent<ArcaneButtonJuice>();
        }
        public static GameObject Module(GameObject prefab,string name,Transform parent,float x0,float y0,float x1,float y1)
        {var go=Clone(prefab,parent);go.name=name;Rect(go.GetComponent<RectTransform>(),x0,y0,x1,y1);return go;}
    }
}
