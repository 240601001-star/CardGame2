using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CardGame.Core;
using CardGame.Data;
using CardGame.Online;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace CardGame.UI
{
    /// <summary>Screen of the 3v3 mode: start, team choice, orders and playback. All rules live in TrioMatch.</summary>
    public sealed class TrioTable : MonoBehaviour
    {
        public const string SceneName="TrioScene";
        public enum PlayMode { Local, AI, Online }
        private const int Size=TrioMatch.TeamSize;
        private static readonly CardAbility[] Tabs={CardAbility.Taunt,CardAbility.Charge,CardAbility.Lifesteal,CardAbility.Shield,CardAbility.Venom};
        private static readonly Color Red=new Color(1,.45f,.38f),Green=new Color(.60f,.90f,.66f),Blue=new Color(.45f,.78f,1f),Dim=new Color(.62f,.60f,.57f);

        public TrioMatch Match { get; private set; }
        public PlayMode Mode { get; private set; }
        public TrioOnline Online { get; private set; }
        public bool Busy => playing||aiThinking;
        private CardData[] cards;
        private Transform canvas;
        private GameObject startPanel,pickPanel,matchPanel,sidebar,menuPanel,rulesPanel,joinPanel;
        private TMP_Text title,prompt,startStatus,pickInfo,pickPrompt;
        private RectTransform detail,cameraBox,sidebarBox;
        private Button confirm,quitButton,surrender;
        private ArcaneUIFeedback feedback;

        // Team choice
        private readonly List<CardData> team=new List<CardData>();
        private List<CardData> firstTeam;
        private RectTransform gallery,chosenRow;
        private readonly List<Button> tabButtons=new List<Button>();
        private Button ready,randomTeam;
        private int tab,picker;

        // Match
        private readonly View[,] views=new View[2,Size];
        private readonly TrioOrder?[] orders=new TrioOrder?[Size];
        private readonly Queue<IReadOnlyList<TrioEvent>> playback=new Queue<IReadOnlyList<TrioEvent>>();
        private int aiming=-1,selected=-1;
        private bool playing,aiThinking,leaving,resultShown;
        private int session;
        private string notice="";
        private float noticeUntil;

        // Room
        private TrioRelayLink room;
        private bool connecting;
        private TMP_InputField codeInput;
        private Button hostButton,joinButton,copyButton,cancelRoom;

        private WebCamArucoManager scanner;
        private readonly CardTurnGate scanGate=new CardTurnGate();
        private TMP_Text cameraText;
        private Button cameraRetry,listToggle;
        private bool listMode;
        private float cameraWaitingSince=-1;
        // The other player's camera, online only
        private RectTransform rivalBox;
        private GameObject rivalLarge;
        private RawImage rivalView,rivalLargeView;
        private TMP_Text rivalText;
        private Button share;
        private Texture2D rivalTexture;
        private float rivalPictureAt=-100;
        private readonly Dictionary<int,Sprite> portraits=new Dictionary<int,Sprite>();
        private readonly System.Random random=new System.Random();

        /// <summary>What is currently drawn for one card; playback changes it step by step while the match is already ahead.</summary>
        private sealed class View
        {
            public RectTransform Root,Fill;
            public Image Frame;
            public Button Button;
            public CanvasGroup Group;
            public TMP_Text Health,State,Order;
            public GameObject Actions;
            public Button[] Choices;
            public int Hp,MaxHp;
            public bool Shield,Defending,Focused,Poisoned,Charge;
        }

        private int Viewer => Mode==PlayMode.Online&&Online!=null?Online.Side:0;
        private bool MyTurn => Match!=null&&!Match.IsOver&&!Busy&&playback.Count==0&&(Mode==PlayMode.Local||Match.CurrentPlayer==Viewer);
        private bool Blocked => menuPanel.activeSelf||rulesPanel.activeSelf||joinPanel.activeSelf||ArcaneFeedbackOptions.IsOpen;
        private bool Picking => pickPanel.activeSelf&&(Mode!=PlayMode.Online||(Online!=null&&Online.State==TrioOnline.Phase.Picking));
        private static bool Mobile => ArcaneMobile.Enabled;

        private void Awake()
        {
            cards=Resources.LoadAll<CardData>("Cards").OrderBy(c=>c.cardID).ToArray();
            var root=ArcaneMainMenu.CreateCanvas("TrioCanvas",10);root.SetParent(transform,false);
            ArcaneUIFactory.FullBackdrop("Background",root,new Color(0.68f,0.66f,0.64f,1f),true);canvas=ArcaneUIFactory.SafeContent(root);
            title=ArcaneMainMenu.Label("TurnInfo",canvas,"",.02f,.93f,.70f,.99f,20,ArcaneMainMenu.Gold,TextAnchor.MiddleLeft);
            ArcaneUIFactory.Quiet(ArcaneMainMenu.Action("TableMenuButton",canvas,"MENÜ",Mobile?.82f:.86f,Mobile?.925f:.93f,.98f,Mobile?.998f:.99f,OpenMenu));
            BuildSidebar();BuildStart();BuildPicker();BuildMatch();BuildJoin();BuildMenu();BuildRules();
            feedback=canvas.gameObject.AddComponent<ArcaneUIFeedback>();
            ShowStart("");
        }

        // ───────────────────────── Building ─────────────────────────
        private const float FieldWidth=.962f; // leaves room for a sidebar wide enough for the cameras
        private RectTransform Layer(string name,float width=1){return ArcaneMainMenu.Box(name,canvas,0,0,width,1,Color.clear);}
        private void BuildSidebar()
        {
            var box=ArcaneMainMenu.Box("Controls",canvas,.77f,.02f,.985f,.92f,ArcaneMainMenu.Panel);sidebar=box.gameObject;sidebarBox=box;
            cameraBox=ArcaneMainMenu.Box("CameraPreviewBox",box,.07f,.76f,.93f,.98f,Color.black);
            var view=ArcaneMainMenu.Box("CameraViewport",cameraBox,.03f,.04f,.97f,.96f,Color.clear);
            var go=new GameObject("TrioCameraPreview",typeof(RectTransform),typeof(RawImage));go.transform.SetParent(view,false);
            var preview=go.GetComponent<RawImage>();preview.raycastTarget=false;preview.enabled=false;ArcaneMainMenu.Rect(preview.rectTransform,0,0,1,1);
            var aspect=go.AddComponent<AspectRatioFitter>();aspect.aspectMode=AspectRatioFitter.AspectMode.FitInParent;aspect.aspectRatio=16f/9f;
            var strip=ArcaneMainMenu.Box("CameraTextStrip",cameraBox,.03f,.04f,.97f,.22f,new Color(0,0,0,.72f));var stripImage=strip.GetComponent<Image>();stripImage.sprite=null;stripImage.color=new Color(0,0,0,.72f);
            cameraText=ArcaneMainMenu.Label("CameraText",strip,"",.02f,0,.98f,1,19,Color.white);
            cameraRetry=ArcaneMainMenu.Action("CameraRetryButton",cameraBox,"YENİDEN DENE",.25f,.40f,.75f,.62f,()=>{cameraWaitingSince=-1;scanner.RetryCamera();});
            rivalBox=ArcaneMainMenu.Box("RivalCameraBox",box,.05f,.765f,.95f,.98f,Color.black);rivalView=RivalImage(rivalBox);
            rivalText=ArcaneMainMenu.Label("RivalCameraText",rivalBox,"",.06f,.1f,.94f,.9f,16,Dim);
            rivalBox.GetComponent<Image>().raycastTarget=true;rivalBox.gameObject.AddComponent<Button>().onClick.AddListener(()=>{if(rivalView.enabled){rivalLarge.transform.SetAsLastSibling();rivalLarge.SetActive(true);}});
            share=ArcaneMainMenu.Action("ShareCameraButton",box,"",.05f,.49f,.95f,.545f,()=>SetSharing(!scanner.SharePictures));
            listToggle=ArcaneMainMenu.Action("ListToggleButton",box,"",.07f,.02f,.93f,.135f,()=>{listMode=!listMode;Arrange();RefreshPicker();});ArcaneUIFactory.Quiet(listToggle);
            var large=ArcaneMainMenu.Box("RivalCameraLarge",canvas,.02f,.03f,.755f,.92f,Color.black);rivalLarge=large.gameObject;rivalLargeView=RivalImage(large);
            large.GetComponent<Image>().raycastTarget=true;large.gameObject.AddComponent<Button>().onClick.AddListener(()=>rivalLarge.SetActive(false));rivalLarge.SetActive(false);
            detail=ArcaneMainMenu.Box("CardDetail",box,.07f,.16f,.93f,.75f,Color.clear);
            confirm=ArcaneMainMenu.Action("ConfirmPlanButton",box,"EMİRLERİ UYGULA",.07f,.02f,.93f,.135f,ConfirmPlan);
            confirm.GetComponentInChildren<TMP_Text>().fontSizeMax=30;
            var cameraObject=new GameObject("TrioWebcam");cameraObject.transform.SetParent(transform,false);
            scanner=cameraObject.AddComponent<WebCamArucoManager>();scanner.ConfigureDisplay(preview);
            scanner.OnMarkerDetected+=CameraDetected;scanner.OnScanFrameCompleted+=CameraFrame;scanner.OnPicture+=SendPicture;SetSharing(false);
        }
        private static RawImage RivalImage(RectTransform parent)
        {
            var view=ArcaneMainMenu.Box("RivalViewport",parent,.03f,.04f,.97f,.96f,Color.clear);
            var go=new GameObject("RivalPicture",typeof(RectTransform),typeof(RawImage));go.transform.SetParent(view,false);var image=go.GetComponent<RawImage>();image.raycastTarget=false;image.enabled=false;
            ArcaneMainMenu.Rect(image.rectTransform,0,0,1,1);var fit=go.AddComponent<AspectRatioFitter>();fit.aspectMode=AspectRatioFitter.AspectMode.FitInParent;fit.aspectRatio=16f/9f;return image;
        }
        /// <summary>While choosing a team the camera is the main thing on screen; in a match it moves to the side.</summary>
        private void Arrange()
        {
            bool picking=pickPanel.activeSelf,front=picking&&!listMode,rival=!picking&&Mode==PlayMode.Online;
            cameraBox.SetParent(front?pickPanel.transform:sidebarBox,false);
            if(front)ArcaneMainMenu.Rect(cameraBox,.12f,.30f,.685f,.92f);else if(rival)ArcaneMainMenu.Rect(cameraBox,.05f,.55f,.95f,.76f);else ArcaneMainMenu.Rect(cameraBox,.05f,.765f,.95f,.98f);
            ArcaneMainMenu.Rect(detail,.07f,.16f,.93f,front?.96f:rival?.48f:.75f);
            rivalBox.gameObject.SetActive(rival);share.gameObject.SetActive(rival);if(!rival)rivalLarge.SetActive(false);
            listToggle.gameObject.SetActive(picking);listToggle.GetComponentInChildren<TMP_Text>().text=listMode?"KAMERAYLA SEÇ":"LİSTEDEN SEÇ";
            foreach(var button in tabButtons)button.gameObject.SetActive(!front);pickInfo.gameObject.SetActive(!front);gallery.gameObject.SetActive(!front);
        }
        /// <summary>Off until the player asks for it, and off again when the room closes.</summary>
        private void SetSharing(bool on)
        {
            scanner.SharePictures=on;share.GetComponentInChildren<TMP_Text>().text=on?"GÖRÜNTÜN GİDİYOR · KAPAT":"GÖRÜNTÜMÜ PAYLAŞ";
            share.GetComponentInChildren<TMP_Text>().color=on?Green:ArcaneMainMenu.Gold;
        }
        private void SendPicture(byte[] jpeg){if(Mode==PlayMode.Online)Online?.SendPicture(jpeg);}
        private void UpdateRivalCamera()
        {
            if(Online!=null&&Online.TryReceivePicture(out var jpeg))
            {
                if(rivalTexture==null)rivalTexture=new Texture2D(2,2,TextureFormat.RGB24,false);
                if(rivalTexture.LoadImage(jpeg))
                {
                    rivalPictureAt=Time.unscaledTime;
                    foreach(var view in new[]{rivalView,rivalLargeView}){view.texture=rivalTexture;view.GetComponent<AspectRatioFitter>().aspectRatio=(float)rivalTexture.width/rivalTexture.height;}
                }
            }
            bool live=Online!=null&&Match!=null&&Time.unscaledTime-rivalPictureAt<3;
            rivalView.enabled=rivalLargeView.enabled=live;if(!live)rivalLarge.SetActive(false);
            rivalText.text=live?"":"Rakibin kamerasını paylaşmıyor";
        }
        private void UpdateCameraText()
        {
            bool failed=scanner.LastError.Length>0,silent=false;string text;
            if(scanner.IsCameraRunning&&scanner.LastAnalysisTime<0){if(cameraWaitingSince<0)cameraWaitingSince=Time.unscaledTime;silent=Time.unscaledTime-cameraWaitingSince>4;}else cameraWaitingSince=-1;
            int id=scanner.DetectedMarkerID;var card=id>=0?cards.FirstOrDefault(c=>c.cardID==id):null;
            if(ArcaneTestMode.Enabled)text="Test modu açık · kamera kapalı";
            else if(failed)text=scanner.LastError;
            else if(silent)text="Kameradan görüntü gelmiyor. Başka bir uygulama kullanıyor olabilir.";
            else if(!scanner.IsCameraRunning||scanner.LastAnalysisTime<0)text="Kamera açılıyor…";
            else if(card!=null)text=CardAbilities.FormatCardName(card.cardName);
            else text=Match!=null?"DİK saldır · YAN savun · TERS odaklan":"Kartını göster";
            cameraText.text=text;cameraText.color=card!=null?Green:failed||silent?Red:Color.white;
            cameraRetry.gameObject.SetActive(failed||silent);ArcaneUIHighlight.Show(cameraBox.gameObject,card!=null?ArcaneUIHighlight.Kind.Selected:ArcaneUIHighlight.Kind.None);
        }
        private void BuildStart()
        {
            var root=Layer("StartPanel");startPanel=root.gameObject;
            ArcaneMainMenu.Label("Heading",root,"ÜÇE ÜÇ",.10f,.80f,.90f,.92f,40,ArcaneMainMenu.Gold);
            ArcaneMainMenu.Label("Summary",root,"Üç kart seç. Her tur kartlarına emir ver: saldır, savun ya da odaklan.\nRakibin üç kartını da düşüren kazanır.",.10f,.68f,.90f,.80f,19,Color.white);
            RectTransform Box(string name,string heading,float x0,float x1)
            {
                var box=ArcaneMainMenu.Box(name,root,x0,.20f,x1,.65f,ArcaneMainMenu.Panel);
                ArcaneMainMenu.Label("Title",box,heading,.06f,.78f,.94f,.94f,25,ArcaneMainMenu.Gold);return box;
            }
            var here=Box("LocalBox","BU CİHAZDA",.10f,.49f);
            ArcaneMainMenu.Action("LocalButton",here,"İKİ KİŞİ",.10f,.50f,.90f,.70f,()=>Begin(PlayMode.Local));
            ArcaneMainMenu.Action("AIButton",here,"BİLGİSAYARA KARŞI",.10f,.24f,.90f,.44f,()=>Begin(PlayMode.AI));
            var far=Box("OnlineBox","UZAKTAN",.51f,.90f);
            hostButton=ArcaneMainMenu.Action("HostButton",far,"ODA AÇ",.10f,.50f,.90f,.70f,HostRoom);
            joinButton=ArcaneMainMenu.Action("JoinButton",far,"KODLA KATIL",.10f,.24f,.90f,.44f,()=>{codeInput.text="";joinPanel.transform.SetAsLastSibling();joinPanel.SetActive(true);});
            copyButton=ArcaneMainMenu.Action("CopyCodeButton",far,"KODU KOPYALA",.10f,.50f,.90f,.70f,()=>{if(room!=null)GUIUtility.systemCopyBuffer=room.RoomCode;copyButton.GetComponentInChildren<TMP_Text>().text="KOPYALANDI";});
            cancelRoom=ArcaneMainMenu.Action("CancelRoomButton",far,"VAZGEÇ",.10f,.24f,.90f,.44f,()=>{CloseRoom();ShowStart("");});ArcaneUIFactory.Quiet(cancelRoom);
            startStatus=ArcaneMainMenu.Label("StartStatus",root,"",.10f,.06f,.90f,.18f,22,Color.white);
        }
        private void BuildJoin()
        {
            var root=Overlay("JoinPanel","ODA KODU");joinPanel=root.gameObject;
            var box=ArcaneMainMenu.Box("CodeBox",root,.33f,.54f,.67f,.66f,ArcaneMainMenu.Panel);box.GetComponent<Image>().raycastTarget=true;
            var area=ArcaneMainMenu.Box("TextArea",box,.06f,.1f,.94f,.9f,Color.clear);area.gameObject.AddComponent<RectMask2D>();
            var hint=ArcaneMainMenu.Label("Placeholder",area,"Arkadaşının verdiği kod",0,0,1,1,18,Dim);
            var text=ArcaneMainMenu.Label("Text",area,"",0,0,1,1,23,Color.white);text.enableAutoSizing=false;text.fontSize=36;
            codeInput=box.gameObject.AddComponent<TMP_InputField>();codeInput.textViewport=area;codeInput.textComponent=text;codeInput.placeholder=hint;codeInput.fontAsset=text.font;codeInput.pointSize=36;
            codeInput.characterLimit=12;codeInput.characterValidation=TMP_InputField.CharacterValidation.Alphanumeric;codeInput.onSubmit.AddListener(_=>JoinRoom());
            ArcaneUIFactory.Quiet(ArcaneMainMenu.Action("CancelJoinButton",root,"VAZGEÇ",.33f,.38f,.49f,.48f,()=>joinPanel.SetActive(false)));
            ArcaneMainMenu.Action("ConfirmJoinButton",root,"KATIL",.51f,.38f,.67f,.48f,JoinRoom);joinPanel.SetActive(false);
        }
        private void BuildPicker()
        {
            var root=Layer("PickPanel",FieldWidth);pickPanel=root.gameObject;
            for(int i=0;i<Tabs.Length;i++)
            {
                int index=i;float x=.02f+i*.154f;
                tabButtons.Add(ArcaneMainMenu.Action("Tab_"+Tabs[i],root,CardAbilities.Label(Tabs[i]),x,.85f,x+.149f,.92f,()=>{tab=index;RefreshPicker();}));
            }
            pickInfo=ArcaneMainMenu.Label("AbilityInfo",root,"",.02f,.79f,.785f,.845f,17,Color.white);
            gallery=ArcaneMainMenu.Box("Gallery",root,.02f,.30f,.785f,.785f,Color.clear);
            pickPrompt=ArcaneMainMenu.Label("PickPrompt",root,"",.02f,.235f,.785f,.295f,20,Color.white);
            chosenRow=ArcaneMainMenu.Box("ChosenTeam",root,.02f,.02f,.545f,.23f,Color.clear);
            randomTeam=ArcaneMainMenu.Action("RandomTeamButton",root,"RASTGELE",.56f,.14f,.785f,.225f,()=>{team.Clear();team.AddRange(TrioAI.PickTeam(cards,random));RefreshPicker();});ArcaneUIFactory.Quiet(randomTeam);
            ready=ArcaneMainMenu.Action("TeamReadyButton",root,"HAZIRIM",.56f,.02f,.785f,.13f,ConfirmTeam);
        }
        private void BuildMatch()
        {
            var root=Layer("MatchPanel",FieldWidth);matchPanel=root.gameObject;
            prompt=ArcaneMainMenu.Label("PromptText",root,"",.02f,.462f,.785f,.538f,22,Color.white);
        }
        private RectTransform Overlay(string name,string heading)
        {
            var root=ArcaneMainMenu.Box(name,canvas,0,0,1,1,new Color(.025f,.03f,.065f,.99f));root.GetComponent<Image>().raycastTarget=true;
            ArcaneMainMenu.Label("Title",root,heading,.15f,.80f,.85f,.93f,34,ArcaneMainMenu.Gold);return root;
        }
        private void BuildMenu()
        {
            var root=Overlay("TrioMenu","MENÜ");menuPanel=root.gameObject;
            Button Entry(string name,string label,int column,int row,UnityEngine.Events.UnityAction action)
            {
                float x=column==0?.17f:.51f,y=.52f-row*.15f;
                return ArcaneUIFactory.Quiet(ArcaneMainMenu.Action(name,root,label,x,y,x+.32f,y+.12f,action));
            }
            ArcaneMainMenu.Action("ResumeButton",root,"DEVAM ET",.17f,.67f,.83f,.79f,()=>menuPanel.SetActive(false));
            Entry("RulesButton","KURALLAR",0,0,()=>{menuPanel.SetActive(false);ShowRules();});
            Entry("SoundButton","SES VE EFEKTLER",1,0,()=>{menuPanel.SetActive(false);ArcaneFeedbackOptions.Show(transform);});
            Entry("RetryCameraButton","KAMERAYI YENİDEN DENE",0,1,()=>{menuPanel.SetActive(false);scanner.RetryCamera();});
            surrender=Entry("SurrenderButton","",1,1,Surrender);
            quitButton=Entry("LeaveButton","",0,2,Leave);
            menuPanel.SetActive(false);
        }
        private void BuildRules()
        {
            var root=Overlay("TrioRules","ÜÇE ÜÇ KURALLARI");rulesPanel=root.gameObject;
            string orders="EMİRLER\n\nSALDIRI\nSeçtiğin rakip karta ATK kadar vurur.\n\nSAVUNMA\nRakibin sonraki turunda hasarın yarısını alır, vurana ATK'sının yarısıyla karşılık verir. Üst üste iki tur savunamaz.\n\nODAK\nBu tur vurmaz. Sonraki saldırısı 2,5 kat vurur ve savunmayı deler. O zamana kadar hasar alırsa odağı bozulur.";
            string flow="AKIŞ\n\nEmri kartınla ver: kameraya DİK tutarsan saldırır, YAN çevirirsen savunur, TERS çevirirsen odaklanır. Düğmeler de çalışır.\n\nSırası gelen üç kartına emir verir, sonra uygular. Saldırılar soldan sağa yapılır.\n\nHedef düştüyse vuruş sıradaki rakibe gider.\n\nİlk turda saldırılar yarım güçtedir. İkinci oyuncunun en az canlı kartı bariyerle başlar.\n\n"+TrioMatch.ExhaustionTurn+". turdan sonra bütün kartlar her tur yorulur ve can kaybeder.\n\nTakımın toplam gücü en fazla "+TrioMatch.PowerBudget+" olabilir.";
            string abilities="YETENEKLER\n\n"+string.Join("\n\n",Tabs.Select(a=>CardAbilities.Label(a)+"\n"+CardAbilities.TrioHint(a)));
            var texts=new[]{orders,flow,abilities};
            for(int i=0;i<3;i++)ArcaneMainMenu.Label("Column"+i,root,texts[i],.06f+i*.30f,.18f,.34f+i*.30f,.78f,17,Color.white,TextAnchor.UpperLeft);
            ArcaneMainMenu.Action("CloseRulesButton",root,"GERİ",.40f,.06f,.60f,.15f,()=>rulesPanel.SetActive(false));rulesPanel.SetActive(false);
        }
        public void ShowRules(){rulesPanel.transform.SetAsLastSibling();rulesPanel.SetActive(true);}
        public void OpenMenu()
        {
            if(Blocked)return;
            leaving=false;quitButton.GetComponentInChildren<TMP_Text>().text="ANA MENÜ";
            surrender.interactable=Match!=null||pickPanel.activeSelf;
            surrender.GetComponentInChildren<TMP_Text>().text=Mode==PlayMode.Online&&Online!=null?(Match!=null&&!Match.IsOver?"TESLİM OL":"ODADAN ÇIK"):"YENİ MAÇ";
            menuPanel.transform.SetAsLastSibling();menuPanel.SetActive(true);
        }
        private void Surrender()
        {
            menuPanel.SetActive(false);
            if(Mode!=PlayMode.Online||Online==null){ShowStart("");return;}
            if(Match!=null&&!Match.IsOver)Online.Concede();else{CloseRoom();ShowStart("");}
        }
        private void Leave()
        {
            bool running=Match!=null&&!Match.IsOver;
            if(running&&!leaving){leaving=true;quitButton.GetComponentInChildren<TMP_Text>().text="MAÇ BİTECEK · EMİN MİSİN?";return;}
            CloseRoom();SceneManager.LoadSceneAsync(ArcaneMainMenu.SceneName);
        }

        // ───────────────────────── Start and rooms ─────────────────────────
        private void ShowStart(string message)
        {
            session++;StopAllCoroutines();playing=aiThinking=false;Match=null;playback.Clear();feedback.Clear();
            startPanel.SetActive(true);pickPanel.SetActive(false);matchPanel.SetActive(false);sidebar.SetActive(false);menuPanel.SetActive(false);
            title.text="";startStatus.text=message;startStatus.color=message.Length>0?Red:Color.white;RefreshRoomButtons();
        }
        private void RefreshRoomButtons()
        {
            bool waiting=room!=null||connecting;
            hostButton.gameObject.SetActive(!waiting);joinButton.gameObject.SetActive(!waiting);
            copyButton.gameObject.SetActive(waiting&&room!=null&&room.IsHost);cancelRoom.gameObject.SetActive(waiting);
            copyButton.GetComponentInChildren<TMP_Text>().text="KODU KOPYALA";
        }
        public void Begin(PlayMode mode)
        {
            if(room!=null||connecting)CloseRoom();
            Mode=mode;picker=0;firstTeam=null;ShowPicker();
        }
        private async void HostRoom(){await Connect(()=>TrioRelayLink.HostAsync(),"Oda açılıyor…");}
        private async void JoinRoom()
        {
            string code=codeInput.text.Trim().ToUpperInvariant();if(code.Length<4)return;
            joinPanel.SetActive(false);await Connect(()=>TrioRelayLink.JoinAsync(code),"Odaya bağlanılıyor…");
        }
        private async Task Connect(Func<Task<TrioRelayLink>> open,string message)
        {
            if(connecting||room!=null)return;
            int id=++session;connecting=true;startStatus.color=Color.white;startStatus.text=message;RefreshRoomButtons();
            try
            {
                var link=await open();
                if(this==null||id!=session){link.Dispose();return;}
                connecting=false;OpenSession(link);room=link;
                startStatus.text=link.IsHost?"ODA KODU:  <size=150%>"+link.RoomCode+"</size>\nBu kodu arkadaşına gönder. Katılınca oyun kendiliğinden başlar."+(Mobile?"\nKodu gönderip hemen oyuna dön; uzun kalırsan oda kapanır.":""):"Bağlanılıyor…";RefreshRoomButtons();
            }
            catch(Exception error){if(this==null||id!=session)return;connecting=false;ShowStart(TrioRelayLink.Explain(error));}
        }
        /// <summary>Starts online play over any link; Relay in the game, a local one in tests.</summary>
        public void OpenSession(TrioLink link)
        {
            // Switching to a chat window to send the code must not freeze the room.
            Application.runInBackground=true;
            Mode=PlayMode.Online;Online=new TrioOnline(link,cards);
            Online.PickingStarted+=ShowPicker;Online.MatchStarted+=()=>StartMatch(Online.Match);
            Online.RivalPlayed+=events=>playback.Enqueue(events);
        }
        private void CloseRoom(){session++;connecting=false;room=null;if(Online!=null){Online.Dispose();Application.runInBackground=false;}Online=null;rivalPictureAt=-100;SetSharing(false);}

        // ───────────────────────── Team choice ─────────────────────────
        private void ShowPicker()
        {
            StopAllCoroutines();playing=aiThinking=false;Match=null;playback.Clear();team.Clear();scanGate.Lock();notice="";noticeUntil=0;feedback.Clear();
            startPanel.SetActive(false);matchPanel.SetActive(false);pickPanel.SetActive(true);sidebar.SetActive(true);confirm.gameObject.SetActive(false);
            Arrange();ShowDetail(null,0);RefreshPicker();
        }
        private string NameOf(int side)
        {
            return Mode==PlayMode.Local?"OYUNCU "+(side+1):side==Viewer?"SEN":"RAKİP";
        }
        public bool TogglePick(CardData card)
        {
            if(!Picking||card==null)return false;
            ShowDetail(card,card.health);
            if(team.Remove(card)){RefreshPicker();return true;}
            if(team.Count>=Size){Notice("Takımın dolu. Çıkarmak için seçtiğin karta dokun.");return false;}
            int power=team.Sum(TrioMatch.PowerOf)+TrioMatch.PowerOf(card);
            if(power>TrioMatch.PowerBudget){Notice("Güç sınırı aşılıyor: "+power+" / "+TrioMatch.PowerBudget);return false;}
            team.Add(card);ArcaneUIAudio.Play(ArcaneUIAudio.Cue.Card);RefreshPicker();return true;
        }
        private void RefreshPicker()
        {
            title.text=Mode==PlayMode.Local?"OYUNCU "+(picker+1)+"  •  TAKIMINI SEÇ":"TAKIMINI SEÇ";
            var ability=Tabs[tab];pickInfo.text=CardAbilities.Label(ability)+" · "+CardAbilities.TrioHint(ability);
            for(int i=0;i<tabButtons.Count;i++)
            {
                tabButtons[i].GetComponent<Image>().color=i==tab?Color.white:new Color(.50f,.48f,.46f);
                tabButtons[i].GetComponentInChildren<TMP_Text>().color=i==tab?ArcaneMainMenu.Gold:Dim;
            }
            Clear(gallery);Clear(chosenRow);
            var shown=cards.Where(c=>CardAbilities.Of(c)==ability).ToArray();
            for(int i=0;i<shown.Length;i++)
            {
                var card=shown[i];float w=1f/6,x=i%6*w,y=i<6?.51f:0;
                var button=CardTile("Pick_"+card.cardID,gallery,card,x,y,x+w-.008f,y+.49f,()=>TogglePick(card));
                if(team.Contains(card))ArcaneUIHighlight.Show(button.gameObject,ArcaneUIHighlight.Kind.Selected);
            }
            for(int i=0;i<Size;i++)
            {
                float x=i/3f;
                if(i<team.Count){var card=team[i];CardTile("Chosen_"+i,chosenRow,card,x,0,x+.32f,1,()=>TogglePick(card));}
                else ArcaneMainMenu.Label("Empty",ArcaneMainMenu.Box("EmptySlot",chosenRow,x,0,x+.32f,1,new Color(1,1,1,.45f)),(i+1)+". KART",0,0,1,1,17,Dim);
            }
            ready.interactable=TrioMatch.IsValidTeam(team);
        }
        private Button CardTile(string name,Transform parent,CardData card,float x0,float y0,float x1,float y1,UnityEngine.Events.UnityAction action)
        {
            var button=ArcaneMainMenu.Action(name,parent,"",x0,y0,x1,y1,action);var root=button.transform;
            Picture(root,card,.07f,.38f,.93f,.94f);
            ArcaneMainMenu.Label("Name",root,CardAbilities.FormatCardName(card.cardName),.05f,.22f,.95f,.37f,14,Color.white);
            ArcaneMainMenu.Label("Stats",root,"<color=#E9C46A>"+card.attackPower+" ATK</color>  <color=#99E6A8>"+card.health+" CAN</color>",.05f,.06f,.95f,.22f,14,Color.white);
            var power=ArcaneMainMenu.Box("Cost",root,0,.80f,.20f,1,new Color(.18f,.40f,.66f));ArcaneMainMenu.Label("Value",power,TrioMatch.PowerOf(card).ToString(),0,0,1,1,16,Color.white);
            TrioHover.Bind(button.gameObject,()=>ShowDetail(card,card.health));return button;
        }
        private void ConfirmTeam()
        {
            if(!Picking||!TrioMatch.IsValidTeam(team))return;
            if(Mode==PlayMode.Online){Online.SubmitTeam(team.ToArray());return;}
            if(Mode==PlayMode.Local&&firstTeam==null)
            {
                firstTeam=team.ToList();picker=1;team.Clear();scanGate.Lock();ShowDetail(null,0);RefreshPicker();Notice("Oyuncu 1 hazır. Sıra Oyuncu 2'de; takımlar birlikte açılacak.",5);return;
            }
            var first=firstTeam??team.ToList();var second=Mode==PlayMode.AI?TrioAI.PickTeam(cards,random):team.ToList();
            StartMatch(new TrioMatch(first,second,random.Next(2)));
        }

        // ───────────────────────── Match ─────────────────────────
        public void StartMatch(TrioMatch match)
        {
            Match=match;playback.Clear();resultShown=false;aiming=selected=-1;notice="";noticeUntil=0;
            startPanel.SetActive(false);pickPanel.SetActive(false);matchPanel.SetActive(true);sidebar.SetActive(true);confirm.gameObject.SetActive(true);Arrange();
            for(int side=0;side<2;side++)for(int slot=0;slot<Size;slot++)
            {
                if(views[side,slot]!=null)Destroy(views[side,slot].Root.gameObject);
                views[side,slot]=BuildView(side,slot);
            }
            Sync();ClearOrders();ShowDetail(null,0);ArcaneUIAudio.Play(ArcaneUIAudio.Cue.Turn);
            Notice(NameOf(match.FirstPlayer)+(NameOf(match.FirstPlayer)=="SEN"?" başlıyorsun.":" başlıyor.")+" İlk turda saldırılar yarım güçte.",4);
        }
        private View BuildView(int side,int slot)
        {
            var card=Match.Team(side)[slot].Card;bool bottom=side==Viewer;
            float x=.02f+slot*.257f,y0=bottom?.03f:.545f,y1=bottom?.455f:.92f;
            var view=new View{MaxHp=card.health};
            view.Button=ArcaneMainMenu.Action((bottom?"Own_":"Enemy_")+slot,matchPanel.transform,"",x,y0,x+.25f,y1,()=>ClickCard(side,slot));
            var root=view.Root=view.Button.GetComponent<RectTransform>();view.Frame=view.Button.GetComponent<Image>();view.Group=view.Button.gameObject.AddComponent<CanvasGroup>();
            Picture(root,card,.05f,.34f,.46f,.94f);
            ArcaneMainMenu.Label("Name",root,CardAbilities.FormatCardName(card.cardName),.48f,.80f,.95f,.93f,16,Color.white,TextAnchor.MiddleLeft);
            var ability=CardAbilities.Of(card);
            ArcaneMainMenu.Label("Ability",root,CardAbilities.Label(ability),.48f,.69f,.95f,.80f,14,Color.Lerp(CardAbilities.BadgeColor(ability),Color.white,.25f),TextAnchor.MiddleLeft);
            ArcaneMainMenu.Label("Attack",root,card.attackPower+" <size=60%>ATK</size>",.48f,.56f,.95f,.69f,20,ArcaneMainMenu.Gold,TextAnchor.MiddleLeft);
            var track=ArcaneMainMenu.Box("Portrait",root,.48f,.44f,.94f,.55f,new Color(.13f,.10f,.10f));
            view.Fill=ArcaneMainMenu.Box("Fill",track,0,0,1,1,Color.white);view.Health=ArcaneMainMenu.Label("Health",track,"",0,0,1,1,17,Color.white);
            view.State=ArcaneMainMenu.Label("State",root,"",.48f,.33f,.95f,.43f,13,Blue,TextAnchor.MiddleLeft);
            view.Order=ArcaneMainMenu.Label("Order",root,"",.05f,.23f,.95f,.33f,15,Color.white);
            var actions=ArcaneMainMenu.Box("Actions",root,.04f,.05f,.96f,.23f,Color.clear);view.Actions=actions.gameObject;
            string[] labels={"SALDIR","SAVUN","ODAKLAN"};view.Choices=new Button[3];
            for(int i=0;i<3;i++){var kind=(TrioOrderKind)i;view.Choices[i]=ArcaneMainMenu.Action(kind+"Button",actions,labels[i],i/3f,0,i/3f+.325f,1,()=>Choose(side,slot,kind));}
            TrioHover.Bind(view.Button.gameObject,()=>{if(aiming<0||side!=Match.CurrentPlayer)ShowDetail(card,views[side,slot].Hp);});
            return view;
        }
        /// <summary>Draws the true match state; playback has caught up when this is called.</summary>
        private void Sync()
        {
            for(int side=0;side<2;side++)for(int slot=0;slot<Size;slot++)
            {
                var unit=Match.Team(side)[slot];var view=views[side,slot];
                view.Hp=unit.Health;view.Shield=unit.HasShield;view.Defending=unit.Defending;view.Focused=unit.Focused;view.Poisoned=unit.Poisoned;view.Charge=unit.ChargeReady;Draw(view);
            }
        }
        private static void Draw(View view)
        {
            float ratio=Mathf.Clamp01((float)view.Hp/view.MaxHp);view.Health.text=view.Hp.ToString();view.Fill.anchorMax=new Vector2(ratio,1);
            view.Fill.GetComponent<Image>().color=ratio>.5f?new Color(.20f,.50f,.32f):ratio>.25f?new Color(.70f,.48f,.14f):new Color(.72f,.20f,.17f);
            var states=new List<string>();
            if(view.Hp<=0)states.Add("<color=#FF7361>DÜŞTÜ</color>");
            else
            {
                if(view.Defending)states.Add("SAVUNUYOR");if(view.Focused)states.Add("<color=#D7A6FF>ODAKLI</color>");
                if(view.Shield)states.Add("BARİYERLİ");if(view.Charge)states.Add("<color=#FF9C73>İLK VURUŞ</color>");if(view.Poisoned)states.Add("<color=#A5E063>ZEHİRLİ</color>");
            }
            view.State.text=string.Join(" · ",states);view.Group.alpha=view.Hp>0?1:.35f;
        }
        private void ClearOrders(){Array.Clear(orders,0,Size);aiming=selected=-1;RefreshOrders();}
        private void RefreshOrders()
        {
            if(Match==null)return;
            bool mine=MyTurn;var plan=CurrentPlan();
            // During playback the match is already one turn ahead, so the old heading stays.
            if(!playing)title.text=Match.IsOver?"MAÇ BİTTİ":NameOf(Match.CurrentPlayer)+"  •  TUR "+Match.Turn;
            for(int side=0;side<2;side++)for(int slot=0;slot<Size;slot++)
            {
                var view=views[side,slot];bool active=mine&&side==Match.CurrentPlayer&&Match.Team(side)[slot].Alive;
                view.Actions.SetActive(active);view.Order.text="";
                bool target=mine&&aiming>=0&&side!=Match.CurrentPlayer&&Match.CanTarget(slot);
                view.Frame.color=active||target?Color.white:new Color(.70f,.68f,.66f);
                ArcaneUIHighlight.Show(view.Root.gameObject,target?ArcaneUIHighlight.Kind.Target:active&&(aiming==slot||selected==slot)?ArcaneUIHighlight.Kind.Selected:ArcaneUIHighlight.Kind.None);
                if(!active)continue;
                for(int i=0;i<3;i++)
                {
                    var kind=(TrioOrderKind)i;var button=view.Choices[i];
                    button.interactable=kind==TrioOrderKind.Attack||Match.IsLegal(slot,new TrioOrder(kind));
                    bool on=orders[slot].HasValue?orders[slot].Value.Kind==kind:aiming==slot&&kind==TrioOrderKind.Attack;
                    button.GetComponent<Image>().color=on?Color.white:new Color(.58f,.56f,.54f);button.GetComponentInChildren<TMP_Text>().color=on?ArcaneMainMenu.Gold:new Color(.80f,.76f,.69f);
                }
                if(aiming==slot)view.Order.text="Hedef seç";
                else if(orders[slot].HasValue)view.Order.text=Describe(slot,orders[slot].Value,plan);
            }
            bool rematch=Match.IsOver&&!Busy&&playback.Count==0;
            confirm.interactable=rematch?!(Mode==PlayMode.Online&&(Online==null||Online.WaitingForRematch)):mine&&aiming<0&&plan!=null&&Match.IsLegalPlan(plan);
            confirm.GetComponentInChildren<TMP_Text>().text=rematch?(Mode==PlayMode.Online&&Online!=null&&Online.WaitingForRematch?"RAKİP BEKLENİYOR":"YENİDEN OYNA"):"EMİRLERİ UYGULA";
        }
        private string Describe(int slot,TrioOrder order,TrioOrder[] plan)
        {
            if(order.Kind==TrioOrderKind.Defend)return "Hasarı yarıya indirir, karşılık verir";
            if(order.Kind==TrioOrderKind.Focus)return "Sonraki saldırısı 2,5 kat";
            var target=Match.Team(1-Match.CurrentPlayer)[order.Target];
            return CardAbilities.FormatCardName(target.Card.cardName)+" · "+(target.HasShield?"bariyeri kırar":Match.DamageOf(slot,order.Target)+" hasar");
        }
        /// <summary>Null while a living card still has no order.</summary>
        private TrioOrder[] CurrentPlan()
        {
            if(Match==null||Match.IsOver)return null;
            var plan=new TrioOrder[Size];
            for(int i=0;i<Size;i++)
            {
                if(!Match.Team(Match.CurrentPlayer)[i].Alive){plan[i]=TrioOrder.Focus;continue;}
                if(!orders[i].HasValue)return null;plan[i]=orders[i].Value;
            }
            return plan;
        }
        public void Choose(int side,int slot,TrioOrderKind kind)
        {
            if(!MyTurn||Blocked||side!=Match.CurrentPlayer||!Match.Team(side)[slot].Alive)return;
            selected=slot;noticeUntil=0;var unit=Match.Team(side)[slot];ShowDetail(unit.Card,unit.Health);
            if(kind==TrioOrderKind.Attack)
            {
                orders[slot]=null;var legal=Enumerable.Range(0,Size).Where(Match.CanTarget).ToArray();
                if(legal.Length==1){orders[slot]=TrioOrder.Attack(legal[0]);aiming=-1;}else aiming=slot;
            }
            else{var order=new TrioOrder(kind);if(!Match.IsLegal(slot,order))return;orders[slot]=order;aiming=-1;}
            RefreshOrders();
        }
        public void ClickCard(int side,int slot)
        {
            if(Match==null||Blocked)return;
            var unit=Match.Team(side)[slot];
            if(MyTurn&&side!=Match.CurrentPlayer&&aiming>=0)
            {
                if(!Match.CanTarget(slot)){Notice(unit.Alive?"Önce savunan KALKAN kartına saldırmalısın.":"Bu kart zaten düştü.");return;}
                orders[aiming]=TrioOrder.Attack(slot);selected=aiming;aiming=-1;ArcaneUIAudio.Play(ArcaneUIAudio.Cue.Click);RefreshOrders();return;
            }
            ShowDetail(unit.Card,views[side,slot].Hp);
            if(MyTurn&&side==Match.CurrentPlayer&&unit.Alive){aiming=-1;selected=slot;RefreshOrders();}
        }
        public void ConfirmPlan()
        {
            if(Match==null||Blocked)return;
            if(Match.IsOver&&!Busy&&playback.Count==0)
            {
                if(Mode==PlayMode.Online){Online?.RequestRematch();if(Match!=null)RefreshOrders();}else Begin(Mode);
                return;
            }
            var plan=CurrentPlan();if(!MyTurn||plan==null)return;
            var events=Mode==PlayMode.Online?Online?.SubmitPlan(plan):Match.Play(plan);
            if(events!=null)playback.Enqueue(events);
        }
        private async void ThinkAI()
        {
            aiThinking=true;RefreshOrders();int id=session;var match=Match;var copy=match.Copy();int seed=random.Next();
            var plan=await Task.Run(()=>TrioAI.Decide(copy,new System.Random(seed),20));
            await Task.Delay(700);
            if(this==null||id!=session||match!=Match)return;
            aiThinking=false;playback.Enqueue(match.Play(plan));
        }
        private IEnumerator Playback()
        {
            playing=true;noticeUntil=0;ClearOrders();
            while(playback.Count>0)
            {
                foreach(var e in playback.Dequeue())
                {
                    var view=views[e.Side,e.Slot];var at=ArcaneUIFeedback.Center(view.Root);float wait=.45f;
                    if(e.FromSide>=0)
                    {
                        feedback.Strike(ArcaneUIFeedback.Center(views[e.FromSide,e.FromSlot].Root),at,view.Root);yield return new WaitForSeconds(.28f);
                        if(e.Kind!=TrioEventKind.Counter){views[e.FromSide,e.FromSlot].Focused=views[e.FromSide,e.FromSlot].Charge=false;Draw(views[e.FromSide,e.FromSlot]);}
                    }
                    switch(e.Kind)
                    {
                        case TrioEventKind.Defend:view.Defending=true;feedback.Popup("SAVUNMA",at,Blue);wait=.3f;break;
                        case TrioEventKind.Focus:view.Focused=true;feedback.Popup("ODAK",at,new Color(.84f,.65f,1f));wait=.3f;break;
                        case TrioEventKind.Hit:view.Hp=e.Health;feedback.Popup("-"+e.Amount+(e.Focused?"\nODAKLI VURUŞ":e.Guarded?"\nSAVUNDU":""),at,Red);wait=.7f;break;
                        case TrioEventKind.Counter:view.Hp=e.Health;feedback.Popup("-"+e.Amount+"\nKARŞILIK",at,Red);wait=.7f;break;
                        case TrioEventKind.ShieldBroken:view.Shield=false;feedback.ShieldBreak(at);wait=.7f;break;
                        case TrioEventKind.FocusBroken:view.Focused=false;feedback.Popup("ODAK BOZULDU",at,new Color(.84f,.65f,1f));wait=.6f;break;
                        case TrioEventKind.Heal:view.Hp=e.Health;feedback.Heal(e.Amount,at);break;
                        case TrioEventKind.Poisoned:view.Poisoned=true;feedback.Popup("ZEHİRLENDİ",at,Green);break;
                        case TrioEventKind.PoisonDamage:view.Poisoned=false;view.Hp=e.Health;feedback.Venom(e.Amount,at);wait=.6f;break;
                        case TrioEventKind.Exhaustion:view.Hp=e.Health;feedback.Popup("-"+e.Amount+"\nYORGUNLUK",at,Red);wait=.3f;break;
                        case TrioEventKind.Death:view.Defending=view.Focused=view.Poisoned=false;feedback.DeathBurst(at);break;
                    }
                    Draw(view);yield return new WaitForSeconds(wait);
                }
            }
            playing=false;Sync();scanGate.Lock();ClearOrders();
            if(Match.IsOver){if(!resultShown){resultShown=true;ArcaneUIAudio.Play(ArcaneUIAudio.Cue.Win);}}
            else ArcaneUIAudio.Play(ArcaneUIAudio.Cue.Turn);
        }
        private string PromptText()
        {
            if(Match==null)return "";
            if(playing||playback.Count>0)return "";
            if(Match.IsOver)return Mode==PlayMode.Local?"OYUNCU "+(Match.Winner+1)+" KAZANDI!":Match.Winner==Viewer?"KAZANDIN!":Online!=null&&Online.RivalWantsRematch?"Kaybettin. Rakibin yeniden oynamak istiyor.":"Kaybettin. Yeniden dene!";
            if(Time.unscaledTime<noticeUntil)return notice;
            if(!MyTurn)return Mode==PlayMode.Online?"Rakibin emir veriyor…":"Rakip düşünüyor…";
            if(aiming>=0)return Match.MustTargetTaunt(1-Match.CurrentPlayer)?"Önce savunan KALKAN kartına saldırmalısın":"Kime saldırsın? Rakip karta dokun";
            int missing=Enumerable.Range(0,Size).Count(i=>Match.Team(Match.CurrentPlayer)[i].Alive&&!orders[i].HasValue);
            string who=Mode==PlayMode.Local?NameOf(Match.CurrentPlayer)+" · ":"";
            return who+(missing>0?"Kartlarına emir ver · "+missing+" kaldı":"Hazır · EMİRLERİ UYGULA");
        }
        private void Notice(string message,float seconds=2.5f){notice=message;noticeUntil=Time.unscaledTime+seconds;}
        private void Update()
        {
            if(Online!=null)
            {
                Online.Update();
                if(Online!=null&&Online.State==TrioOnline.Phase.Failed)
                {
                    // Let the final blow play out; a finished match stays on screen until the player leaves it.
                    bool finished=Match!=null&&Match.IsOver;
                    if(!finished){string reason=Online.Error;CloseRoom();ShowStart(reason);return;}
                    if(!playing&&playback.Count==0){string reason=Online.Error;CloseRoom();Mode=PlayMode.Online;Notice(reason,3600);}
                }
            }
            if(Match!=null)
            {
                if(!playing&&playback.Count>0)StartCoroutine(Playback());
                else if(Mode==PlayMode.AI&&!Match.IsOver&&!Busy&&Match.CurrentPlayer==1)ThinkAI();
                prompt.text=PromptText();prompt.color=Time.unscaledTime<noticeUntil&&!Match.IsOver?new Color(1,.80f,.60f):Color.white;
            }
            else if(pickPanel.activeSelf)
            {
                bool sealedTeam=Mode==PlayMode.Online&&Online!=null&&Online.State==TrioOnline.Phase.Sealed;
                ready.interactable=!sealedTeam&&TrioMatch.IsValidTeam(team);randomTeam.interactable=!sealedTeam;
                string power="GÜÇ "+team.Sum(TrioMatch.PowerOf)+" / "+TrioMatch.PowerBudget;
                pickPrompt.text=sealedTeam?"Hazırsın. Rakibin takımını seçiyor…":Time.unscaledTime<noticeUntil?notice:team.Count==Size?power+"  •  HAZIRIM'a bas":power+"  •  "+(Size-team.Count)+(listMode?" kart daha seç":" kart daha göster")+(Mode==PlayMode.Online&&Online!=null&&Online.RivalReady?"  •  Rakibin hazır":"");
            }
            UpdateCameraText();UpdateRivalCamera();
        }

        // ───────────────────────── Camera ─────────────────────────
        private void CameraFrame(int count){scanGate.Frame(count,Time.unscaledTime);}
                private void CameraDetected(int id,Vector2 position)
        {
            bool allowed=!Blocked&&(Picking||MyTurn);
            if(!scanGate.Observe(id,Picking?0:scanner.DetectedDegrees,Time.unscaledTime,allowed,out var turn))return;
            ArcaneUIAudio.Play(ArcaneUIAudio.Cue.Scan);ShowCard(id,turn);
        }
        /// <summary>A card shown to the camera joins the team. In a match the way it is held is its order; while aiming, a rival card becomes the target.</summary>
        public void ShowCard(int id,CardTurnGate.Turn turn=CardTurnGate.Turn.Upright)
        {
            if(Picking)
            {
                var card=cards.FirstOrDefault(c=>c.cardID==id);if(card==null)return;
                tab=Mathf.Max(0,Array.IndexOf(Tabs,CardAbilities.Of(card)));
                if(team.Contains(card)){ShowDetail(card,card.health);RefreshPicker();Notice("Bu kart takımında.");}
                else if(!TogglePick(card))RefreshPicker();
                return;
            }
            if(!MyTurn)return;
            int own=Match.CurrentPlayer;
            int Find(int side)=>Enumerable.Range(0,Size).Where(i=>Match.Team(side)[i].Card.cardID==id&&Match.Team(side)[i].Alive).DefaultIfEmpty(-1).First();
            int slot=aiming>=0?Find(1-own):Find(own);int side=aiming>=0?1-own:own;
            if(slot<0){side=1-side;slot=Find(side);}
            if(slot<0){Notice("Bu kart masada değil.");return;}
            if(side!=own){ClickCard(side,slot);return;}
            var kind=turn==CardTurnGate.Turn.Sideways?TrioOrderKind.Defend:turn==CardTurnGate.Turn.UpsideDown?TrioOrderKind.Focus:TrioOrderKind.Attack;
            Choose(own,slot,kind);if(kind==TrioOrderKind.Defend&&!Match.IsLegal(slot,TrioOrder.Defend))Notice("Bu kart üst üste iki tur savunamaz.");
        }

        // ───────────────────────── Shared drawing ─────────────────────────
        private void ShowDetail(CardData card,int health)
        {
            Clear(detail);if(card==null)return;
            var ability=CardAbilities.Of(card);
            Picture(detail,card,0,.56f,1,1);
            ArcaneMainMenu.Label("Name",detail,CardAbilities.FormatCardName(card.cardName),0,.47f,1,.55f,19,Color.white);
            ArcaneMainMenu.Label("Stats",detail,card.attackPower+" ATK  •  "+health+" CAN  •  GÜÇ "+TrioMatch.PowerOf(card),0,.39f,1,.47f,15,ArcaneMainMenu.Gold);
            ArcaneMainMenu.Label("Ability",detail,CardAbilities.Label(ability),0,.31f,1,.39f,18,Color.Lerp(CardAbilities.BadgeColor(ability),Color.white,.2f));
            ArcaneMainMenu.Label("AbilityHint",detail,CardAbilities.TrioHint(ability),0,.04f,1,.31f,16,Color.white,TextAnchor.UpperCenter);
        }
        private void Picture(Transform parent,CardData card,float x0,float y0,float x1,float y1)
        {
            var image=ArcaneMainMenu.Box("Portrait",parent,x0,y0,x1,y1,Color.white).GetComponent<Image>();
            image.sprite=Portrait(card);image.type=Image.Type.Simple;image.preserveAspect=true;image.enabled=image.sprite!=null;
        }
        private Sprite Portrait(CardData card)
        {
            if(card.cardIcon==null)return null;
            if(portraits.TryGetValue(card.cardID,out var result))return result;
            var r=card.cardIcon.rect;result=Sprite.Create(card.cardIcon.texture,new Rect(r.x+r.width*.08f,r.y+r.height*.42f,r.width*.84f,r.height*.46f),new Vector2(.5f,.5f));
            portraits.Add(card.cardID,result);return result;
        }
        private static void Clear(Transform root)
        {
            for(int i=root.childCount-1;i>=0;i--){var go=root.GetChild(i).gameObject;go.SetActive(false);Destroy(go);}
        }
        private void OnDestroy()
        {
            CloseRoom();foreach(var sprite in portraits.Values)Destroy(sprite);
            if(scanner!=null){scanner.OnMarkerDetected-=CameraDetected;scanner.OnScanFrameCompleted-=CameraFrame;scanner.OnPicture-=SendPicture;}
            if(rivalTexture!=null)Destroy(rivalTexture);
        }
    }
}
