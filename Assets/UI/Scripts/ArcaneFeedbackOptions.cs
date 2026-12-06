using UnityEngine;
using UnityEngine.UI;

namespace CardGame.UI
{
    public sealed class ArcaneFeedbackOptions : MonoBehaviour
    {
        private static ArcaneFeedbackOptions current;
        public static bool IsOpen=>current!=null&&current.gameObject.activeInHierarchy;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset(){current=null;}
        public static void Show(Transform owner)
        {
            if(IsOpen)return;
            var canvas=ArcaneMainMenu.CreateCanvas("FeedbackOptionsCanvas",100);canvas.SetParent(owner,false);
            current=canvas.gameObject.AddComponent<ArcaneFeedbackOptions>();current.Build(ArcaneUIFactory.SafeContent(canvas));
        }
        private void Build(Transform root)
        {
            var bg=ArcaneMainMenu.Box("FeedbackOptionsBackdrop",root,0,0,1,1,Color.black);var image=bg.GetComponent<Image>();image.sprite=null;image.color=new Color(.035f,.028f,.024f);image.raycastTarget=true;
            ArcaneMainMenu.Label("FeedbackOptionsTitle",bg,"GERİ BİLDİRİM",.07f,.83f,.93f,.95f,32,ArcaneMainMenu.Gold);
            string[] names={"Arayüz ve tarama sesleri","Savaş ve sonuç sesleri","Telefon titreşimi","Vuruş sarsıntısı","Hasar ve kart bildirimleri","Yanıp sönen çerçeveler","Azaltılmış görsel efektler"};
            for(int i=0;i<names.Length;i++){
                var option=(FeedbackOption)i;int column=i%2,row=i/2;float x=.07f+column*.46f,y=.65f-row*.15f;
                Button button=null;button=ArcaneMainMenu.Action("FeedbackOption_"+option,bg,"",x,y,x+.40f,y+.12f,()=>{ArcaneFeedbackPreferences.Set(option,!ArcaneFeedbackPreferences.Get(option));Refresh();});
                button.GetComponentInChildren<TMPro.TMP_Text>().text=names[i];button.gameObject.AddComponent<ArcaneFeedbackOptionLabel>().Configure(option,names[i]);
            }
            ArcaneMainMenu.Label("FeedbackOptionsHint",bg,"Azaltılmış efektler hareketi ve geçici hasar yazılarını bastırır.\nKritik uyarılar korunur. Ses ve titreşim ayrı ayarlanır.",.54f,.19f,.94f,.32f,16,Color.white);
            ArcaneMainMenu.Action("CloseFeedbackOptions",bg,"TAMAM",.36f,.05f,.64f,.14f,()=>Destroy(gameObject));Refresh();
        }
        private void Refresh(){foreach(var label in GetComponentsInChildren<ArcaneFeedbackOptionLabel>(true))label.Refresh();}
        private void OnDestroy(){if(current==this)current=null;}
    }
}
