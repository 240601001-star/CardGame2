using System;
using CardGame.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CardGame.Phone
{
    /// <summary>Host controls for the first phone slice; room lifetime is explicit and menu scoped.</summary>
    public sealed class PhoneLobbyPanel : MonoBehaviour
    {
        private GameObject overlay;
        private TMP_Text code,address,players,help;
        private Button start,stop,copy,next;
        private PhoneRoomServer server;
        private int addressIndex;
        private float refreshAt;
        public PhoneRoomServer Server=>server;
        private void Build()
        {
            var canvas=ArcaneMainMenu.CreateCanvas("PhoneLobbyCanvas",50);canvas.SetParent(transform,false);
            var safe=ArcaneUIFactory.SafeContent(canvas);
            overlay=ArcaneMainMenu.Box("PhoneLobbyPanel",safe,0,0,1,1,Color.black).gameObject;
            var image=overlay.GetComponent<Image>();image.sprite=null;image.color=new Color(.035f,.028f,.024f);image.raycastTarget=true;
            var root=ArcaneMainMenu.Box("PhoneLobbyFrame",overlay.transform,.06f,.06f,.94f,.94f,ArcaneMainMenu.Panel);
            ArcaneMainMenu.Label("PhoneTitle",root,"TELEFON ODASI",.07f,.83f,.93f,.96f,34,ArcaneMainMenu.Gold);
            ArcaneMainMenu.Label("PhoneScope",root,"PARÇA 1 · BAĞLANTI VE HAZIRLIK",.07f,.76f,.93f,.83f,18,Color.white);
            code=ArcaneMainMenu.Label("PhoneCode",root,"ODA KAPALI",.07f,.64f,.93f,.75f,30,ArcaneMainMenu.Gold);
            address=ArcaneMainMenu.Label("PhoneAddress",root,"Odayı açınca yerel katılım adresi görünecek.",.07f,.54f,.93f,.64f,21,Color.white);
            players=ArcaneMainMenu.Label("PhonePlayers",root,"Oyuncu 1 · Bekleniyor\nOyuncu 2 · Bekleniyor",.07f,.38f,.93f,.53f,24,Color.white);
            help=ArcaneMainMenu.Label("PhoneHelp",root,"İki telefon ve bilgisayar aynı Wi-Fi'da olmalı.\nTelefon tarayıcısında adresi aç, oda kodunu gir ve oyuncu yerini seç.\nBu parça yalnızca bağlantıyı test eder; kamera ve hamleler henüz bağlı değil.",.07f,.23f,.93f,.38f,18,Color.white);
            start=ArcaneMainMenu.Action("PhoneStart",root,"ODAYI AÇ",.07f,.14f,.32f,.22f,StartRoom);
            copy=ArcaneMainMenu.Action("PhoneCopy",root,"ADRESİ KOPYALA",.36f,.14f,.65f,.22f,()=>{if(server!=null){GUIUtility.systemCopyBuffer=JoinUrl;help.text="Adres kopyalandı. Telefon tarayıcısında aç ve oda kodunu gir.";}});
            next=ArcaneMainMenu.Action("PhoneNextAddress",root,"DİĞER AĞ ADRESİ",.69f,.14f,.93f,.22f,()=>{addressIndex++;UpdateRoom();});
            ArcaneMainMenu.Action("PhoneRemove1",root,"1. YERİ BOŞALT",.07f,.04f,.32f,.12f,()=>{server?.Room.Remove(0);UpdateRoom();});
            ArcaneMainMenu.Action("PhoneRemove2",root,"2. YERİ BOŞALT",.36f,.04f,.65f,.12f,()=>{server?.Room.Remove(1);UpdateRoom();});
            stop=ArcaneMainMenu.Action("PhoneStop",root,"ODAYI KAPAT",.69f,.04f,.93f,.12f,StopRoom);
            ArcaneMainMenu.Action("PhoneBack",overlay.transform,"MENÜYE DÖN",.76f,.006f,.94f,.055f,Close);
        }
        public void Open(){if(overlay==null)Build();overlay.SetActive(true);UpdateRoom();}
        public string JoinUrl=>server==null?"":server.Addresses.Length==0?"http://127.0.0.1:"+server.Port:"http://"+server.Addresses[addressIndex%server.Addresses.Length]+":"+server.Port;
        public void StartRoom()
        {
            if(server!=null)return;
            try{
                var page=Resources.Load<TextAsset>("Phone/PhoneLobby");if(page==null)throw new InvalidOperationException("Telefon sayfası bulunamadı.");
                server=new PhoneRoomServer(page.text);addressIndex=0;
                help.text=server.Addresses.Length==0?"Yerel ağ adresi bulunamadı. Wi-Fi veya Ethernet bağlantısını kontrol et.":"Telefonlarda yukarıdaki adresi aç ve oda kodunu gir.\nBirden fazla ağ varsa DİĞER AĞ ADRESİ ile doğru Wi-Fi adresini seç.\nWindows sorarsa Unity için yalnızca özel ağ erişimine izin ver.";
            }catch(Exception){server?.Dispose();server=null;help.text="Oda açılamadı. 8787 numaralı bağlantı noktası kullanımda olabilir.\nDiğer oda/pencereyi kapatıp tekrar dene.";}
            UpdateRoom();
        }
        public void StopRoom(){server?.Dispose();server=null;if(help!=null)help.text="Oda kapandı; eski telefon oturumları geçersiz. Yeniden açınca yeni kod oluşur.";UpdateRoom();}
        private void UpdateRoom()
        {
            if(code==null)return;
            bool running=server!=null&&server.Running;start.interactable=!running;stop.interactable=running;copy.interactable=running&&server.Addresses.Length>0;next.interactable=running&&server.Addresses.Length>1;
            code.text=running?"ODA KODU · "+server.Room.Code:"ODA KAPALI";
            address.text=running?JoinUrl:"Odayı açınca yerel katılım adresi görünecek.";
            if(!running){players.text="Oyuncu 1 · Bekleniyor\nOyuncu 2 · Bekleniyor";return;}
            var snapshot=server.Room.GetSnapshot();players.text="";
            for(int i=0;i<2;i++){var seat=snapshot.Seats[i];players.text+=(i==0?"":"\n")+"Oyuncu "+(i+1)+" · "+(!seat.Joined?"Bekleniyor":!seat.Connected?"Bağlantı kesildi · yer korunuyor":seat.Ready?"HAZIR":"Bağlandı");}
            if(snapshot.AllReady)players.text+="\nİKİ OYUNCU HAZIR · BAĞLANTI TESTİ TAMAM";
        }
        private void Update(){if(Time.unscaledTime>=refreshAt){refreshAt=Time.unscaledTime+.5f;UpdateRoom();}}
        public void Close(){StopRoom();if(overlay!=null)overlay.SetActive(false);}
        private void OnDisable(){StopRoom();}
        private void OnDestroy(){server?.Dispose();}
        private void OnApplicationQuit(){server?.Dispose();}
    }
}
