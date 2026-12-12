using System;
using CardGame.Core;
using CardGame.Data;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CardGame.UI
{
    /// <summary>Isolated single-card experiment. Never selects a card or issues a gameplay command.</summary>
    public sealed class VisualRecognitionPanel : MonoBehaviour
    {
        [Serializable]private class Bank{public float cardAspect;public Entry[] cards;}
        [Serializable]private class Entry{public int id;public float[] features;}
        private VisualCardMatcher matcher;private WebCamArucoManager cameraSource;
        private RawImage preview;private RectTransform guide;private TMP_Text result,status;private float next,lastFrame,stableAt;private int candidate=-1;
        private float cardAspect=.70f;private CardData[] cards;
        private readonly byte[] rgb=new byte[96*144*3];
        private readonly Vector3[] corners=new Vector3[4];
        private readonly CardData[] cardsByID=new CardData[50];
        private bool horizontalFlip;private int previewRotation;private TMP_Text flipLabel;
        public static void Open(Transform owner)
        {var canvas=ArcaneMainMenu.CreateCanvas("VisualRecognitionCanvas",90);canvas.SetParent(owner,false);canvas.gameObject.AddComponent<VisualRecognitionPanel>().Build(ArcaneUIFactory.SafeContent(canvas));}
        private void Build(Transform root)
        {
            var background=ArcaneMainMenu.Box("VisualRecognitionPanel",root,0,0,1,1,Color.black);var image=background.GetComponent<Image>();image.sprite=null;image.color=new Color(.035f,.028f,.024f);image.raycastTarget=true;
            ArcaneMainMenu.Label("VisualTitle",background,"GÖRSELDEN TANIMA · DENEYSEL",.04f,.88f,.80f,.98f,26,ArcaneMainMenu.Gold);
            ArcaneMainMenu.Action("CloseVisualRecognition",background,"KAPAT",.82f,.89f,.96f,.98f,()=>Destroy(gameObject));
            var area=ArcaneMainMenu.Box("VisualCameraArea",background,.04f,.17f,.68f,.86f,Color.black);
            var raw=new GameObject("VisualCameraPreview",typeof(RectTransform),typeof(RawImage),typeof(AspectRatioFitter));raw.transform.SetParent(area,false);
            preview=raw.GetComponent<RawImage>();preview.enabled=false;preview.raycastTarget=false;ArcaneMainMenu.Rect(preview.rectTransform,0,0,1,1);raw.GetComponent<AspectRatioFitter>().aspectMode=AspectRatioFitter.AspectMode.FitInParent;
            var frame=new GameObject("VisualCardGuide",typeof(RectTransform));frame.transform.SetParent(area,false);guide=frame.GetComponent<RectTransform>();
            for(int side=0;side<4;side++){
                var line=new GameObject("GuideEdge",typeof(RectTransform),typeof(Image));line.transform.SetParent(guide,false);
                var rect=line.GetComponent<RectTransform>();var stroke=line.GetComponent<Image>();stroke.color=ArcaneMainMenu.Gold;stroke.raycastTarget=false;
                if(side<2){rect.anchorMin=new Vector2(0,side);rect.anchorMax=new Vector2(1,side);rect.sizeDelta=new Vector2(0,3);}
                else{rect.anchorMin=new Vector2(side-2,0);rect.anchorMax=new Vector2(side-2,1);rect.sizeDelta=new Vector2(3,0);}
                rect.anchoredPosition=Vector2.zero;
            }
            result=ArcaneMainMenu.Label("VisualRecognitionResult",background,"KART BEKLENİYOR",.71f,.53f,.96f,.83f,24,ArcaneMainMenu.Gold);
            status=ArcaneMainMenu.Label("VisualRecognitionStatus",background,"Tek kartı çerçeveye hizala. Kartın çizimi değerlendirilecek.",.71f,.25f,.96f,.51f,17,Color.white);
            var flip=ArcaneMainMenu.Action("VisualHorizontalFlip",background,"YATAY ÇEVİR: KAPALI",.71f,.17f,.96f,.24f,ToggleHorizontalFlip);
            flipLabel=flip.GetComponentInChildren<TMP_Text>();
            ArcaneMainMenu.Label("VisualExperimentScope",background,"Tek kart · Çerçeveye hizalama gerekli · ArUco alanı kullanılmaz\nBu deney maçtan bağımsızdır. Gerçek kamera başarısı henüz doğrulanmadı.",.04f,.035f,.96f,.15f,17,Color.white);
            try{
                var asset=Resources.Load<TextAsset>("Data/VisualCardTemplates");if(asset==null)throw new InvalidOperationException("Görsel şablonlar bulunamadı.");
                var bank=JsonUtility.FromJson<Bank>(asset.text);matcher=new VisualCardMatcher();cardAspect=bank.cardAspect;
                foreach(var entry in bank.cards)matcher.Add(entry.id,entry.features);
                cards=Resources.LoadAll<CardData>("Cards");if(matcher.Count!=50||cards.Length!=50)throw new InvalidOperationException("50 kartın tamamı bulunamadı.");
                foreach(var card in cards){if(card.cardID<0||card.cardID>=50||cardsByID[card.cardID]!=null)throw new InvalidOperationException("Geçersiz veya yinelenen kart ID.");cardsByID[card.cardID]=card;}
                var cameraObject=new GameObject("VisualExperimentCamera");cameraObject.transform.SetParent(transform,false);cameraSource=cameraObject.AddComponent<WebCamArucoManager>();cameraSource.VisualExperimentOnly=true;cameraSource.ConfigureDisplay(preview);cameraSource.OnColorFrameReady+=Observe;
            }catch(Exception error){status.text=error.Message;}
        }
        private void Observe(Color32[] pixels,int width,int height,bool mirrored,int rotation)
        {
            previewRotation=rotation;preview.uvRect=VisualCardSampler.PreviewUV(horizontalFlip,rotation);
            float now=Time.unscaledTime;if(now-lastFrame>.5f)candidate=-1;lastFrame=now;if(now<next)return;next=now+.2f;
            if(!VisualCardSampler.TrySample(pixels,width,height,mirrored,rotation,cardAspect,rgb,horizontalFlip)){candidate=-1;result.text="GÖRÜNTÜ OKUNAMADI";status.text="Kamera yönü ve görüntü boyutunu kontrol et.";return;}
            var match=matcher.MatchImage(rgb);
            if(!match.Accepted){candidate=-1;result.text="EŞLEŞME YOK";status.text="Kartı çerçeveyle hizala. Yazılar tersse YATAY ÇEVİR'i dene.\nYansıma ve eğimi azalt.";return;}
            if(candidate!=match.ID){candidate=match.ID;stableAt=now;}
            var card=cardsByID[match.ID];bool stable=now-stableAt>=.6f;
            result.text=(stable?"TANINDI":"DOĞRULANIYOR")+"\n"+card.cardName+"\nID "+card.cardID;
            status.text="Görsel uzaklık: "+match.Distance.ToString("F2")+"\nİkinci aday farkı: "+match.Margin.ToString("F2")+"\n"+(stable?"Deneysel sonuç; maça aktarılmadı.":"Kartı sabit tut.");
        }
        private void ToggleHorizontalFlip()
        {
            horizontalFlip=!horizontalFlip;candidate=-1;stableAt=Time.unscaledTime;next=0;
            preview.uvRect=VisualCardSampler.PreviewUV(horizontalFlip,previewRotation);
            flipLabel.text="YATAY ÇEVİR: "+(horizontalFlip?"AÇIK":"KAPALI");
            result.text="KART BEKLENİYOR";status.text="Yatay çevirme "+(horizontalFlip?"açıldı":"kapatıldı")+". Kartı yeniden sabit tut.";
        }
        private void Update()
        {
            if(guide!=null&&preview!=null){
                preview.rectTransform.GetWorldCorners(corners);var parent=guide.parent as RectTransform;
                float minX=float.PositiveInfinity,minY=minX,maxX=float.NegativeInfinity,maxY=maxX;
                for(int i=0;i<4;i++){var p=parent.InverseTransformPoint(corners[i]);minX=Mathf.Min(minX,p.x);maxX=Mathf.Max(maxX,p.x);minY=Mathf.Min(minY,p.y);maxY=Mathf.Max(maxY,p.y);}
                float w=maxX-minX,h=maxY-minY;
                float ch=h*.84f,cw=ch*cardAspect;if(cw>w*.84f){cw=w*.84f;ch=cw/cardAspect;}guide.anchorMin=guide.anchorMax=new Vector2(.5f,.5f);guide.anchoredPosition=Vector2.zero;guide.sizeDelta=new Vector2(cw,ch);
            }
            if(cameraSource==null)return;
            if(!cameraSource.IsCameraRunning||Time.unscaledTime-lastFrame>.6f){candidate=-1;result.text="KAMERA BEKLENİYOR";status.text=string.IsNullOrEmpty(cameraSource.LastError)?"Yeni kamera görüntüsü bekleniyor.":cameraSource.LastError;}
        }
        private void OnDestroy(){if(cameraSource!=null)cameraSource.OnColorFrameReady-=Observe;}
    }
}
