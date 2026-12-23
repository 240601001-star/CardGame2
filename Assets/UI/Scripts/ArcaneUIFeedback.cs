using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CardGame.UI
{
    /// <summary>Short, non-blocking effects on a separate, non-interactive UI layer.</summary>
    public sealed class ArcaneUIFeedback : MonoBehaviour
    {
        private RectTransform layer;
        private readonly System.Collections.Generic.HashSet<ArcaneImpactShake> shaking=new System.Collections.Generic.HashSet<ArcaneImpactShake>();
        public int ActiveEffects { get {int count=0;if(layer!=null)foreach(Transform child in layer)if(child.gameObject.activeSelf)count++;return count;} }
        private static readonly Color DamageColor=new Color(1,.32f,.25f);
        public static Vector3 Center(Transform target)
        {
            var rect=target as RectTransform;
            return rect!=null?rect.TransformPoint(rect.rect.center):target.position;
        }
        private RectTransform Layer
        {
            get
            {
                if(layer==null)
                {
                    var go=new GameObject("FeedbackLayer",typeof(RectTransform),typeof(CanvasGroup));
                    go.transform.SetParent(transform,false);layer=go.GetComponent<RectTransform>();
                    ArcaneUIFactory.Rect(layer,0,0,1,1);
                    var group=go.GetComponent<CanvasGroup>();group.interactable=false;group.blocksRaycasts=false;
                }
                layer.SetAsLastSibling();return layer;
            }
        }
        public void Popup(string value,Vector3 world,Color color)
        {
            if(!Application.isPlaying||!isActiveAndEnabled)return;
            var go=Instantiate(ArcaneUITheme.Current.textPrefab,Layer,false);go.name="FeedbackPopup";
            var rect=go.GetComponent<RectTransform>();rect.anchorMin=rect.anchorMax=new Vector2(.5f,.5f);rect.sizeDelta=new Vector2(300,64);rect.position=world;
            var text=go.GetComponent<TMP_Text>();text.text=value;text.font=ArcaneUITheme.Current.bodyFont;text.fontSize=28;text.enableAutoSizing=true;text.fontSizeMin=18;text.fontSizeMax=28;text.fontStyle=FontStyles.Bold;text.color=color;text.raycastTarget=false;
            var shadow=go.AddComponent<Shadow>();shadow.effectColor=new Color(0,0,0,.9f);shadow.effectDistance=new Vector2(2,-2);
            // Keep the complete floating label inside the safe composition, including 4:3 layouts.
            Vector2 position=rect.anchoredPosition;var area=Layer.rect;
            position.x=Mathf.Clamp(position.x,area.xMin+180,area.xMax-180);
            position.y=Mathf.Clamp(position.y,area.yMin+40,area.yMax-90);rect.anchoredPosition=position;
            StartCoroutine(Float(text,rect));
        }
        public void Damage(int amount,Vector3 world,string actor=null)
        {
            if(ArcaneFeedbackPreferences.Floating&&amount>0&&Application.isPlaying&&isActiveAndEnabled)StartCoroutine(ImpactPopup(amount,world,actor));
        }
        private IEnumerator ImpactPopup(int amount,Vector3 world,string actor)
        {
            yield return new WaitForSecondsRealtime(.2f);
            if(!ArcaneFeedbackPreferences.Floating)yield break;
            Popup("-"+amount+(string.IsNullOrEmpty(actor)?"":"\n"+actor),world,DamageColor);
        }
        public void Strike(Vector3 from,Vector3 to,RectTransform target=null)
        {
            if(!Application.isPlaying||!isActiveAndEnabled)return;
            ArcaneUIAudio.Play(ArcaneUIAudio.Cue.Swing);
            if(ArcaneFeedbackPreferences.Reduced){StartCoroutine(ReducedImpact(to,target));return;}
            var go=new GameObject("AttackTrail",typeof(RectTransform),typeof(Image));go.transform.SetParent(Layer,false);
            var image=go.GetComponent<Image>();image.sprite=ArcaneUITheme.Current.Get("IconAttack");image.raycastTarget=false;image.preserveAspect=true;
            var rect=go.GetComponent<RectTransform>();rect.sizeDelta=new Vector2(58,58);rect.position=from;
            StartCoroutine(Travel(image,rect,Layer.InverseTransformPoint(to),target));
        }
        public void Played(Vector3 world){ArcaneUIAudio.Play(ArcaneUIAudio.Cue.Card);if(ArcaneFeedbackPreferences.Floating)Popup("KART OYNANDI",world,ArcaneUIFactory.Gold);}
        public void Heal(int amount, Vector3 world, string actor = null)
        {
            if (!Application.isPlaying || !isActiveAndEnabled || amount <= 0) return;
            if (ArcaneFeedbackPreferences.Floating)
                Popup("+" + amount + (string.IsNullOrEmpty(actor) ? " CAN" : "\n" + actor), world, new Color(0.32f, 0.92f, 0.52f));
            if (ArcaneFeedbackPreferences.Motion) StartCoroutine(RingBurst(world, new Color(0.30f, 0.92f, 0.52f, 0.75f), 64f, 0.32f));
        }
        public void ShieldBreak(Vector3 world)
        {
            if (!Application.isPlaying || !isActiveAndEnabled) return;
            ArcaneUIAudio.Play(ArcaneUIAudio.Cue.Impact);
            if (ArcaneFeedbackPreferences.Floating) Popup("BARİYER KIRILDI", world, new Color(0.35f, 0.88f, 1f));
            if (ArcaneFeedbackPreferences.Motion) StartCoroutine(RingBurst(world, new Color(0.35f, 0.90f, 1f, 0.85f), 92f, 0.28f));
        }
        public void Venom(int amount, Vector3 world)
        {
            if (!Application.isPlaying || !isActiveAndEnabled || amount <= 0) return;
            if (ArcaneFeedbackPreferences.Floating) Popup("+" + amount + " ZEHİR", world, new Color(0.74f, 0.42f, 0.95f));
            if (ArcaneFeedbackPreferences.Motion) StartCoroutine(RingBurst(world, new Color(0.68f, 0.32f, 0.92f, 0.8f), 74f, 0.30f));
        }
        public void DeathBurst(Vector3 world)
        {
            if (!Application.isPlaying || !isActiveAndEnabled || !ArcaneFeedbackPreferences.Motion) return;
            StartCoroutine(RingBurst(world, new Color(0.95f, 0.72f, 0.32f, 0.85f), 110f, 0.35f));
        }
        public void AbilityTrigger(string text, Vector3 world, Color color)
        {
            if (!Application.isPlaying || !isActiveAndEnabled || string.IsNullOrEmpty(text)) return;
            if (ArcaneFeedbackPreferences.Floating) Popup(text, world, color);
        }
        public void CardPop(RectTransform target)
        {
            if (!Application.isPlaying || !isActiveAndEnabled || target == null || !ArcaneFeedbackPreferences.Motion) return;
            StartCoroutine(PopRoutine(target));
        }
        private IEnumerator PopRoutine(RectTransform target)
        {
            Vector3 orig = Vector3.one;
            for (float t = 0; t < 0.20f; t += Time.unscaledDeltaTime)
            {
                if (target == null) yield break;
                float p = t / 0.20f;
                target.localScale = orig * (1f + 0.12f * Mathf.Sin(p * Mathf.PI));
                yield return null;
            }
            if (target != null) target.localScale = orig;
        }
        private IEnumerator RingBurst(Vector3 world, Color color, float maxSize, float duration)
        {
            var go = new GameObject("RingBurst", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(Layer, false);
            var rect = go.GetComponent<RectTransform>();
            rect.position = world;
            rect.sizeDelta = new Vector2(18f, 18f);
            var img = go.GetComponent<Image>();
            img.raycastTarget = false;
            img.color = color;
            for (float t = 0; t < duration; t += Time.unscaledDeltaTime)
            {
                float p = t / duration;
                float s = Mathf.Lerp(18f, maxSize, Mathf.SmoothStep(0f, 1f, p));
                rect.sizeDelta = new Vector2(s, s);
                img.color = new Color(color.r, color.g, color.b, color.a * (1f - p));
                yield return null;
            }
            Destroy(go);
        }
        public void Clear()
        {
            foreach(var shake in shaking)if(shake!=null)shake.Cancel();shaking.Clear();
            StopAllCoroutines();
            if(layer==null)return;
            for(int i=layer.childCount-1;i>=0;i--)
            {
                var go=layer.GetChild(i).gameObject;go.SetActive(false);
                if(Application.isPlaying)Destroy(go);else DestroyImmediate(go);
            }
        }
        private IEnumerator Float(TMP_Text text,RectTransform rect)
        {
            Vector2 start=rect.anchoredPosition;Color color=text.color;
            for(float t=0;t<.8f;t+=Time.unscaledDeltaTime)
            {
                float p=t/.8f;rect.anchoredPosition=start+Vector2.up*(ArcaneFeedbackPreferences.Motion?48*p:0);rect.localScale=ArcaneFeedbackPreferences.Motion?Vector3.one*(1+.14f*Mathf.Sin(p*Mathf.PI)):Vector3.one;
                text.color=new Color(color.r,color.g,color.b,1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.45f,1,p)));yield return null;
            }
            Destroy(rect.gameObject);
        }
        private IEnumerator Travel(Image image,RectTransform rect,Vector3 destination,RectTransform target)
        {
            Vector3 start=rect.localPosition;
            for(float t=0;t<.24f;t+=Time.unscaledDeltaTime)
            {
                float p=t/.24f;rect.localPosition=Vector3.Lerp(start,destination,Mathf.SmoothStep(0,1,p));
                rect.localScale=Vector3.one*(1+.25f*Mathf.Sin(p*Mathf.PI));yield return null;
            }
            rect.localPosition=destination;
            Impact(rect.position,target);
            for(float t=0;t<.16f;t+=Time.unscaledDeltaTime)
            {
                float p=t/.16f;rect.localScale=Vector3.one*(1+p*.6f);image.color=new Color(1,.65f,.3f,1-p);yield return null;
            }
            Destroy(rect.gameObject);
        }
        private IEnumerator ReducedImpact(Vector3 world,RectTransform target)
        {yield return new WaitForSecondsRealtime(.24f);Impact(world,target);}
        private void Impact(Vector3 world,RectTransform target)
        {
            ArcaneUIAudio.Play(ArcaneUIAudio.Cue.Impact);ArcaneHaptics.Impact();
            if(target!=null&&ArcaneFeedbackPreferences.Shake){
                var motion=target.GetComponent<ArcaneImpactShake>();if(motion==null)motion=target.gameObject.AddComponent<ArcaneImpactShake>();
                shaking.RemoveWhere(item=>item==null);shaking.Add(motion);motion.Play();
            }
            if(ArcaneFeedbackPreferences.Reduced)StartCoroutine(StaticImpact(world));else StartCoroutine(Sparks(world));
        }
        private IEnumerator StaticImpact(Vector3 world)
        {
            var go=new GameObject("ReducedImpact",typeof(RectTransform),typeof(Image));go.transform.SetParent(Layer,false);
            var rect=go.GetComponent<RectTransform>();rect.sizeDelta=new Vector2(24,24);rect.position=world;
            var image=go.GetComponent<Image>();image.sprite=ArcaneUITheme.Current.Get("IconAttack");image.color=new Color(1,.75f,.35f,.75f);image.raycastTarget=false;image.preserveAspect=true;
            yield return new WaitForSecondsRealtime(.12f);Destroy(go);
        }
        private IEnumerator Sparks(Vector3 world)
        {
            var root=new GameObject("ImpactSparks",typeof(RectTransform));root.transform.SetParent(Layer,false);root.transform.position=world;
            var pieces=new Image[6];
            for(int i=0;i<pieces.Length;i++){
                var go=new GameObject("Spark",typeof(RectTransform),typeof(Image));go.transform.SetParent(root.transform,false);
                pieces[i]=go.GetComponent<Image>();pieces[i].raycastTarget=false;
                var r=go.GetComponent<RectTransform>();r.sizeDelta=new Vector2(3,15);r.localEulerAngles=new Vector3(0,0,i*60-90);
            }
            for(float t=0;t<.25f;t+=Time.unscaledDeltaTime){float p=t/.25f;
                for(int i=0;i<pieces.Length;i++){float angle=i*Mathf.PI/3;pieces[i].rectTransform.anchoredPosition=new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*(8+32*p);pieces[i].color=new Color(1,.75f,.32f,1-p);}
                yield return null;
            }
            Destroy(root);
        }
        private void OnDisable(){Clear();}
    }
}
