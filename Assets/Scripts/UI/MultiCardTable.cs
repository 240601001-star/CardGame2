using System;
using System.Collections.Generic;
using System.Linq;
using CardGame.Core;
using CardGame.Data;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;

namespace CardGame.UI
{
    public sealed class MultiCardTable : MonoBehaviour
    {
        public const string SceneName="MultiCardScene";
        public MultiCardMatch Match { get; private set; }
        private Transform canvas,hand,ownBoard,enemyBoard;
        private TMP_Text ownInfo,enemyInfo,turnInfo,status,selection,passText,scanStatus;
        private WebCamArucoManager scanner;
        private readonly MultiCardScanGate scanGate=new MultiCardScanGate(0.14f,0.20f);
        private bool scannerBound;
        private Button guidanceButton,cameraToggle;
        private GameObject cameraPreviewPanel;
        private bool previewOpen;
        private TMP_Text[] ambientHints;
        private GameObject testToolbar, combatLogPanel;
        private Button loadSavedDecksButton, testAiButton, testSkipHandoffButton, testToolsToggle, handToggleButton, combatLogToggle;
        private TMP_Text combatLogText;
        private bool aiRunning, handCollapsed, testToolsOpen, combatLogOpen;
        private RectTransform dividerRect;
        private readonly List<string> combatLog = new List<string>(10);
        private readonly MultiCardBulkScanGate bulkGate=new MultiCardBulkScanGate(0.14f,0.20f);
        private string bulkMessage="Önce kamera alanını boşalt.";
        private string scanMessage="Önce kamera alanını boşalt.";
        private Button play,draw,endTurn,enemyHero;
        private GameObject passPanel,leavePanel;
        private int selectedHand=-1,selectedAttacker=-1;
        private bool handoff;
        private bool resultSoundPlayed;
        private PhysicalDeckRegistry deckRegistry;
        private GameObject setupPanel,discardPanel,deckResetPanel,rulesPanel;
        private TMP_Text setupHeading,setupCount,setupLeft,setupRight,setupMessage,discardLeft,discardRight,setupHelp;
        private Button confirmDeck,undoDeck,discardButton;
        public PhysicalDeckRegistry DeckRegistration => deckRegistry;
        private bool ModalOpen => ArcaneFeedbackOptions.IsOpen|| (leavePanel!=null&&leavePanel.activeSelf)||(discardPanel!=null&&discardPanel.activeSelf)||(deckResetPanel!=null&&deckResetPanel.activeSelf)||(rulesPanel!=null&&rulesPanel.activeSelf);
        private bool CanInteract => Match!=null&&!handoff&&!ModalOpen;
        private ArcaneUIFeedback feedback;
        private readonly Dictionary<int,RectTransform> ownViews=new Dictionary<int,RectTransform>(),enemyViews=new Dictionary<int,RectTransform>();
        private bool CanAttackTarget => CanInteract&&Match.CanAct&&selectedAttacker>=0&&selectedAttacker<Match.GetPlayer(Match.CurrentPlayer).Board.Count&&Match.GetPlayer(Match.CurrentPlayer).Board[selectedAttacker].Ready;
        private readonly Dictionary<int,Sprite> portraits=new Dictionary<int,Sprite>();
        private readonly Color blue=new Color(.18f,.40f,.66f),green=new Color(.17f,.42f,.32f);
        private void Awake(){Initialize();}
        public void Initialize()
        {
            if(canvas!=null)return;
            var rootCanvas=ArcaneMainMenu.CreateCanvas("MultiCardCanvas",10);rootCanvas.SetParent(transform,false);
            ArcaneUIFactory.FullBackdrop("Background",rootCanvas,ArcaneMainMenu.Ink);
            canvas=ArcaneUIFactory.SafeContent(rootCanvas);
            ArcaneMainMenu.Label("Title",canvas,"ARCANE DUEL  /  FİZİKSEL DESTE",.02f,.92f,.33f,.98f,22,ArcaneMainMenu.Gold,TextAnchor.MiddleLeft);
            ArcaneMainMenu.Action("TableMenuButton",canvas,"MENÜ",.85f,.92f,.98f,.98f,()=>{feedback.Clear();scanGate.Lock();leavePanel.SetActive(true);});
            ArcaneMainMenu.Action("DeckSetupButton",canvas,"DESTE",.73f,.92f,.84f,.98f,RequestDeckReset);
            ArcaneMainMenu.Action("RulesButton",canvas,"KURALLAR",.61f,.92f,.72f,.98f,ShowRules);
            enemyInfo=ArcaneMainMenu.Label("EnemyInfo",canvas,"",.02f,.845f,.42f,.91f,18,Color.white,TextAnchor.MiddleLeft);
            enemyHero=ArcaneMainMenu.Action("EnemyHeroButton",canvas,"RAKİP KAHRAMAN",.43f,.845f,.60f,.91f,()=>AttackTarget(-1));
            discardButton=ArcaneMainMenu.Action("DiscardButton",canvas,"KULLANILMIŞ",.61f,.845f,.70f,.91f,ShowDiscard);
            combatLogToggle=ArcaneMainMenu.Action("CombatLogButton",canvas,"GÜNLÜK",.71f,.845f,.80f,.91f,()=>{combatLogOpen=!combatLogOpen;RefreshDrawers();});
            enemyBoard=ArcaneMainMenu.Box("EnemyBoard",canvas,.02f,.59f,.80f,.835f,new Color(.14f,.09f,.14f));
            ArcaneMainMenu.Label("EnemyBoardHeading",canvas,"RAKİP MASASI",.04f,.784f,.3f,.814f,12,new Color(.73f,.57f,.62f),TextAnchor.MiddleLeft);
            dividerRect=ArcaneMainMenu.Box("Divider",canvas,.02f,.57f,.80f,.575f,new Color(.45f,.35f,.18f));
            ownBoard=ArcaneMainMenu.Box("OwnBoard",canvas,.02f,.325f,.80f,.565f,new Color(.075f,.14f,.15f));
            ArcaneMainMenu.Label("OwnBoardHeading",canvas,"SENİN MASAN",.04f,.504f,.3f,.534f,12,new Color(.52f,.74f,.70f),TextAnchor.MiddleLeft);
            ownInfo=ArcaneMainMenu.Label("OwnInfo",canvas,"",.02f,.26f,.66f,.315f,18,ArcaneMainMenu.Gold,TextAnchor.MiddleLeft);
            handToggleButton=ArcaneMainMenu.Action("HandToggleButton",canvas,"ELİM ▼",.67f,.26f,.80f,.315f,()=>{handCollapsed=!handCollapsed;ApplyHandCollapseLayout();});
            hand=ArcaneMainMenu.Box("Hand",canvas,.02f,.02f,.80f,.25f,ArcaneMainMenu.Panel);
            var sidebar=ArcaneMainMenu.Box("Controls",canvas,.815f,.02f,.98f,.91f,ArcaneMainMenu.Panel);
            turnInfo=ArcaneMainMenu.Label("TurnInfo",sidebar,"",.06f,.90f,.94f,.99f,20,ArcaneMainMenu.Gold);
            status=ArcaneMainMenu.Label("Status",sidebar,"",.07f,.44f,.93f,.56f,13,Color.white);
            selection=ArcaneMainMenu.Label("Selection",sidebar,"Bir el kartı seç.",.07f,.30f,.93f,.44f,13,Color.white);
            play=ArcaneMainMenu.Action("PlayCardButton",sidebar,"KARTI OYNA",.07f,.235f,.93f,.30f,PlaySelected);
            draw=ArcaneMainMenu.Action("DrawCardButton",sidebar,"KART ÇEK • 1 MANA",.07f,.16f,.93f,.225f,RequestExtraDraw);
            endTurn=ArcaneMainMenu.Action("EndTurnButton",sidebar,"TURU BİTİR",.07f,.085f,.93f,.15f,EndTurn);
            ArcaneMainMenu.Action("RestartTableButton",sidebar,"YENİ MAÇ",.07f,.015f,.93f,.075f,Restart);
            foreach(var button in new[]{play,draw,endTurn})button.GetComponentInChildren<TMP_Text>().fontSize=22;
            var cameraBox=ArcaneMainMenu.Box("CameraPreviewBox",sidebar,.07f,.69f,.93f,.89f,Color.black);
            var previewObject=new GameObject("MultiCardCameraPreview",typeof(RectTransform),typeof(RawImage));
            var cameraViewport=ArcaneMainMenu.Box("CameraViewport",cameraBox,.09f,.12f,.91f,.88f,Color.clear);
            previewObject.transform.SetParent(cameraViewport,false);
            var preview=previewObject.GetComponent<RawImage>();preview.raycastTarget=false;preview.enabled=false;
            ArcaneMainMenu.Rect(preview.rectTransform,0,0,1,1);
            var aspect=previewObject.AddComponent<AspectRatioFitter>();aspect.aspectMode=AspectRatioFitter.AspectMode.FitInParent;aspect.aspectRatio=16f/9f;
            scanStatus=ArcaneMainMenu.Label("CameraScanStatus",sidebar,"Kamera başlatılıyor…",.07f,.56f,.93f,.69f,12,ArcaneMainMenu.Gold);
            var cameraObject=new GameObject("MultiCardWebcam");cameraObject.transform.SetParent(transform,false);
            scanner=cameraObject.AddComponent<WebCamArucoManager>();scanner.ConfigureDisplay(preview);BindScanner();BuildPhysicalPanels();
            passPanel=Overlay("PassPanel","SIRA DİĞER OYUNCUDA",out passText);
            ArcaneMainMenu.Action("ReadyButton",passPanel.transform,"HAZIRIM • ELİMİ GÖSTER",.31f,.31f,.69f,.40f,ConfirmHandoff);
            leavePanel=Overlay("TableLeavePanel","ANA MENÜYE DÖN?",out var leaveText);
            leaveText.text="Devam eden maç sona erecek.";
            ArcaneMainMenu.Action("CancelTableLeaveButton",leavePanel.transform,"VAZGEÇ",.28f,.31f,.48f,.40f,()=>leavePanel.SetActive(false));
            ArcaneMainMenu.Action("ConfirmTableLeaveButton",leavePanel.transform,"ANA MENÜ",.52f,.31f,.72f,.40f,()=>SceneManager.LoadSceneAsync(ArcaneMainMenu.SceneName));
            feedback=canvas.gameObject.AddComponent<ArcaneUIFeedback>();if(ArcaneMobile.Enabled)ConfigureMobile();BuildGuidance();BuildTestToolbar();leavePanel.SetActive(false);
            if (ArcaneTestMode.Enabled || ArcaneTestMode.MultiCardDigital) StartDigitalMatch();
            else ResetDecks();
        }
        private void BuildGuidance()
        {
            var nodes=canvas.GetComponentsInChildren<RectTransform>(true);
            var title=nodes.First(t=>t.name=="Title");
            if(ArcaneMobile.Enabled)ArcaneUIFactory.Rect(title,.02f,.90f,.32f,.99f);
            else ArcaneUIFactory.Rect(title,.02f,.92f,.33f,.98f);
            guidanceButton=ArcaneMainMenu.Action("GuidanceButton",canvas,ArcaneGuidance.ButtonLabel,ArcaneMobile.Enabled?.33f:.34f,ArcaneMobile.Enabled?.90f:.92f,ArcaneMobile.Enabled?.48f:.46f,ArcaneMobile.Enabled?.99f:.98f,ToggleGuidance);
            cameraPreviewPanel=nodes.First(t=>t.name=="CameraPreviewBox").gameObject;
            ArcaneUIFactory.Rect((RectTransform)cameraPreviewPanel.transform,.07f,ArcaneMobile.Enabled?.73f:.76f,.93f,ArcaneMobile.Enabled?.91f:.89f);
            cameraToggle=ArcaneMainMenu.Action("CameraViewButton",cameraPreviewPanel.transform.parent,"KAMERA",.07f,ArcaneMobile.Enabled?.65f:.69f,.93f,ArcaneMobile.Enabled?.72f:.75f,()=>{previewOpen=!previewOpen;ApplyGuidance();});
            ambientHints=canvas.GetComponentsInChildren<TMP_Text>(true).Where(t=>t.name=="EnemyBoardHeading"||t.name=="OwnBoardHeading").ToArray();
            ApplyGuidance();
        }
        public void ToggleGuidance(){ArcaneGuidance.SetVisible(!ArcaneGuidance.Visible);Refresh();ApplyGuidance();}
        private void LateUpdate(){ApplyGuidance();}
        private void ApplyGuidance()
        {
            if (testToolsToggle != null) testToolsToggle.gameObject.SetActive(Match != null && !Match.PhysicalMode);
            if (testToolbar != null) testToolbar.SetActive(Match != null && !Match.PhysicalMode && testToolsOpen);
            if (ArcaneTestMode.Enabled || ArcaneTestMode.MultiCardDigital)
            {
                cameraPreviewPanel.SetActive(false);
                cameraToggle.gameObject.SetActive(false);
                if (scanStatus != null) scanStatus.gameObject.SetActive(false);
            }
            if(guidanceButton==null)return;
            bool help=ArcaneGuidance.Visible;
            guidanceButton.GetComponentInChildren<TMP_Text>().text=ArcaneGuidance.ButtonLabel;
            setupHelp.gameObject.SetActive(help);setupMessage.gameObject.SetActive(help);
            selection.gameObject.SetActive(help||(Match!=null&&!handoff&&(selectedHand>=0||selectedAttacker>=0)));
            status.gameObject.SetActive(help||(Match!=null&&Match.IsOver));
            cameraPreviewPanel.SetActive(!handoff&&!ModalOpen&&(help||previewOpen));
            cameraToggle.interactable=!handoff&&!ModalOpen;
            bool unavailable=scanner==null||!scanner.IsCameraRunning;
            cameraToggle.GetComponentInChildren<TMP_Text>().text=unavailable?"KAMERA · !":(help||previewOpen)?"KAMERAYI GİZLE":"KAMERA";
            if(!help)scanStatus.text=unavailable?"Kamera kullanılamıyor":Match!=null&&Match.PendingDrawCount>0?"BEKLEYEN KART · "+Match.PendingDrawCount:"";
            scanStatus.gameObject.SetActive(help||unavailable||(Match!=null&&Match.PendingDrawCount>0));
            foreach(var text in ambientHints)text.gameObject.SetActive(help);
            foreach(var root in new[]{hand,ownBoard,enemyBoard})foreach(Transform child in root)
                if(child.name=="Empty"||child.name=="EmptyHand")child.gameObject.SetActive(help);
        }
        private void MobileRect(string name,float x0,float y0,float x1,float y1)
        {var node=canvas.GetComponentsInChildren<RectTransform>(true).First(t=>t.name==name);ArcaneUIFactory.Rect(node,x0,y0,x1,y1);}
        private void ConfigureMobile()
        {
            MobileRect("Title",.02f,.90f,.48f,.99f);
            MobileRect("RulesButton",.49f,.90f,.66f,.99f);MobileRect("DeckSetupButton",.67f,.90f,.82f,.99f);MobileRect("TableMenuButton",.83f,.90f,.98f,.99f);
            MobileRect("EnemyInfo",.02f,.80f,.35f,.89f);MobileRect("EnemyHeroButton",.36f,.80f,.56f,.89f);MobileRect("DiscardButton",.57f,.80f,.70f,.89f);
            MobileRect("EnemyBoard",.02f,.56f,.70f,.79f);MobileRect("EnemyBoardHeading",.04f,.75f,.40f,.79f);
            MobileRect("OwnBoard",.02f,.30f,.70f,.54f);MobileRect("OwnBoardHeading",.04f,.50f,.40f,.54f);MobileRect("Divider",.02f,.548f,.70f,.551f);
            MobileRect("OwnInfo",.02f,.245f,.70f,.30f);MobileRect("Hand",.02f,.02f,.70f,.245f);MobileRect("Controls",.72f,.02f,.98f,.89f);
            MobileRect("TurnInfo",.04f,.91f,.96f,.99f);MobileRect("CameraPreviewBox",.04f,.65f,.96f,.91f);
            MobileRect("CameraScanStatus",.04f,.52f,.96f,.65f);MobileRect("Status",.04f,.43f,.96f,.52f);MobileRect("Selection",.04f,.34f,.96f,.43f);
            MobileRect("PlayCardButton",.04f,.23f,.96f,.33f);MobileRect("DrawCardButton",.04f,.12f,.96f,.22f);MobileRect("EndTurnButton",.04f,.01f,.96f,.11f);
            var restart=canvas.GetComponentsInChildren<RectTransform>(true).First(t=>t.name=="RestartTableButton");restart.gameObject.SetActive(false);
            ArcaneMainMenu.Action("MobileRestart",rulesPanel.transform,"YENİ MAÇ",.08f,.055f,.31f,.15f,()=>{rulesPanel.SetActive(false);Restart();});
            ArcaneMainMenu.Action("MobileRetryCamera",leavePanel.transform,"KAMERAYI DENE",.30f,.15f,.70f,.25f,()=>{leavePanel.SetActive(false);scanner.RetryCamera();});
            MobileRect("PhysicalDeckSetup",.02f,.02f,.70f,.89f);
            setupHeading.text="FİZİKSEL DESTE";
            ownBoard=ArcaneMobile.ScrollArea(ownBoard);enemyBoard=ArcaneMobile.ScrollArea(enemyBoard);hand=ArcaneMobile.ScrollArea(hand);
            // Runtime labels remain driven by the same physical match. Horizontal dragging reveals all cards.
            var mode=canvas.GetComponentsInChildren<TMP_Text>(true).First(t=>t.name=="Title");mode.text="FİZİKSEL KART · YEREL TEST";
        }
        private GameObject Overlay(string name,string title,out TMP_Text description)
        {
            var overlay=ArcaneMainMenu.Box(name,canvas,0,0,1,1,new Color(.025f,.03f,.065f,.99f));overlay.GetComponent<Image>().raycastTarget=true;
            ArcaneMainMenu.Label("Title",overlay,title,.15f,.60f,.85f,.73f,35,ArcaneMainMenu.Gold);
            description=ArcaneMainMenu.Label("Description",overlay,"",.18f,.45f,.82f,.59f,22,Color.white);return overlay.gameObject;
        }
        private void BuildPhysicalPanels()
        {
            setupPanel=ArcaneMainMenu.Box("PhysicalDeckSetup",canvas,.025f,.11f,.79f,.915f,ArcaneMainMenu.Panel).gameObject;
            var root=setupPanel.transform;
            setupHeading=ArcaneMainMenu.Label("SetupHeading",root,"DESTE KAYDI",.055f,.82f,.75f,.96f,30,ArcaneMainMenu.Gold);
            setupCount=ArcaneMainMenu.Label("SetupCount",root,"0 / 20",.76f,.82f,.945f,.96f,28,ArcaneMainMenu.Gold);
            setupHelp=ArcaneMainMenu.Label("SetupHelp",root,"Her oyuncu 20 farklı kart kaydeder. Kartları birlikte göster.\nAynı kart iki desteye eklenemez. Kayıttan sonra fiziksel olarak karıştırın.",.055f,.69f,.945f,.81f,17,Color.white);
            setupLeft=ArcaneMainMenu.Label("SetupCardsLeft",root,"",.055f,.24f,.48f,.68f,20,Color.white,TextAnchor.UpperLeft);
            setupRight=ArcaneMainMenu.Label("SetupCardsRight",root,"",.52f,.24f,.945f,.68f,20,Color.white,TextAnchor.UpperLeft);
            setupMessage=ArcaneMainMenu.Label("SetupMessage",root,"",.055f,.15f,.945f,.23f,18,ArcaneMainMenu.Gold);
            undoDeck=ArcaneMainMenu.Action("UndoDeckCardButton",root,"SON KAYDI GERİ AL",.055f,.035f,.30f,.13f,UndoRegisteredCard);
            loadSavedDecksButton=ArcaneMainMenu.Action("LoadSavedDecksButton",root,"KAYITLI DESTE",.32f,.035f,.52f,.13f,LoadSavedPhysicalDecks);
            ArcaneMainMenu.Action("DigitalQuickStartButton",root,"KAMERASIZ BAŞLAT",.54f,.035f,.73f,.13f,StartDigitalMatch);
            confirmDeck=ArcaneMainMenu.Action("ConfirmDeckButton",root,"DESTENİ KAYDET",.75f,.035f,.945f,.13f,ConfirmRegisteredDeck);
            discardPanel=ArcaneMainMenu.Box("DiscardPanel",canvas,0,0,1,1,new Color(.025f,.03f,.065f,.99f)).gameObject;discardPanel.GetComponent<Image>().raycastTarget=true;
            ArcaneMainMenu.Label("Title",discardPanel.transform,"KULLANILMIŞ KARTLAR",.10f,.82f,.90f,.95f,34,ArcaneMainMenu.Gold);
            discardLeft=ArcaneMainMenu.Label("Player1Discard",discardPanel.transform,"",.10f,.24f,.47f,.80f,17,Color.white,TextAnchor.UpperLeft);
            discardRight=ArcaneMainMenu.Label("Player2Discard",discardPanel.transform,"",.53f,.24f,.90f,.80f,17,Color.white,TextAnchor.UpperLeft);
            ArcaneMainMenu.Label("Help",discardPanel.transform,"Ölen ve el doluyken yakılan fiziksel kartları\nkendi kullanılmış kart yığınınıza ayırın.",.10f,.15f,.90f,.23f,17,Color.white);
            ArcaneMainMenu.Action("CloseDiscardButton",discardPanel.transform,"MASAYA DÖN",.38f,.045f,.62f,.135f,()=>{discardPanel.SetActive(false);scanGate.Lock();});discardPanel.SetActive(false);
            deckResetPanel=Overlay("DeckResetConfirmation","DESTELERİ YENİDEN KAYDET?",out var warning);
            warning.text="Mevcut maç ve deste kayıtları sıfırlanacak.\nAynı destelerle tekrar oynamak için masadaki YENİ MAÇ düğmesini kullan.";
            ArcaneMainMenu.Action("CancelDeckResetButton",deckResetPanel.transform,"VAZGEÇ",.25f,.25f,.48f,.35f,()=>deckResetPanel.SetActive(false));
            ArcaneMainMenu.Action("ConfirmDeckResetButton",deckResetPanel.transform,"YENİ DESTE",.52f,.25f,.75f,.35f,ResetDecks);deckResetPanel.SetActive(false);BuildRulesPanel();
            ArcaneMainMenu.Action("MatchFeedbackSettings",rulesPanel.transform,"GERİ BİLDİRİM",.69f,.055f,.93f,.15f,()=>ArcaneFeedbackOptions.Show(transform));
        }
        private static string CardNames(IReadOnlyList<CardData> cards,int offset,int count)
        {return string.Join("\n",cards.Skip(offset).Take(count).Select((c,i)=>(offset+i+1)+". "+c.cardName));}
        private void RefreshRegistration()
        {
            setupPanel.SetActive(!handoff);if(ArcaneMobile.Enabled){ownInfo.gameObject.SetActive(false);enemyInfo.gameObject.SetActive(false);}
            setupHeading.text="OYUNCU "+(deckRegistry.CurrentPlayer+1)+(ArcaneMobile.Enabled?" · DESTE":" · DESTE KAYDI");
            setupCount.text=deckRegistry.Count+" / "+PhysicalDeckRegistry.DeckSize;
            var cards=deckRegistry.GetDeck(deckRegistry.CurrentPlayer);
            setupLeft.text=cards.Count==0?"Henüz kart kaydedilmedi.":DeckNames(cards,0,10);setupRight.text=DeckNames(cards,10,10);setupMessage.text=bulkMessage;
            double average=cards.Count==0?0:cards.Average(c=>MultiCardMatch.CostOf(c));int cheap=cards.Count(c=>MultiCardMatch.CostOf(c)<=MultiCardRules.StartingMana);
            setupHelp.text="Kartları birlikte göster veya kamerayı masada gezdir. Aynı kart iki desteye eklenemez.\nKayıttan sonra fiziksel olarak karıştır.\nMana ortalaması: "+average.ToString("F1")+" · "+MultiCardRules.StartingMana+" ve altı: "+cheap+" kart. Ucuz ve pahalı kartları karıştır.";
            confirmDeck.interactable=deckRegistry.CanConfirm&&!handoff;undoDeck.interactable=cards.Count>0&&!handoff;
            if(loadSavedDecksButton!=null)loadSavedDecksButton.interactable=ArcaneDeckStorage.HasSavedDecks&&!handoff;
            ownInfo.text="TOPLU TARAMA · Kartlar birbirini kapatmasın.";enemyInfo.text="DESTE KAYDI · 20 FARKLI KART";
            turnInfo.text="OYUNCU "+(deckRegistry.CurrentPlayer+1);status.text="Fiziksel desteni kaydet.";selection.text="20 kart tamamlanınca DESTENİ KAYDET.\nArdından fiziksel desteni karıştır.";
            play.interactable=draw.interactable=endTurn.interactable=enemyHero.interactable=discardButton.interactable=false;
            ArcaneUIHighlight.Show(enemyHero.gameObject,ArcaneUIHighlight.Kind.None);
            Clear(hand);Clear(ownBoard);Clear(enemyBoard);ownViews.Clear();enemyViews.Clear();
        }
        private static string DeckNames(IReadOnlyList<CardData> cards,int offset,int count)
        {return string.Join("\n",cards.Skip(offset).Take(count).Select((c,i)=>(offset+i+1)+". "+c.cardName+" · "+MultiCardMatch.CostOf(c)+" MANA"));}
        private void BuildRulesPanel()
        {
            rulesPanel=ArcaneMainMenu.Box("MultiCardRules",canvas,0,0,1,1,new Color(.025f,.03f,.065f,.99f)).gameObject;rulesPanel.GetComponent<Image>().raycastTarget=true;rulesPanel.GetComponent<Image>().sprite=null;rulesPanel.GetComponent<Image>().color=new Color(.025f,.02f,.018f,1);
            ArcaneMainMenu.Box("RulesFrame",rulesPanel.transform,.04f,.035f,.96f,.965f,ArcaneMainMenu.Panel);
            ArcaneMainMenu.Label("Title",rulesPanel.transform,"FİZİKSEL MASA KURALLARI",.10f,.83f,.90f,.95f,32,ArcaneMainMenu.Gold);
            string first="BASILI DEĞERLER\nKart üzerindeki HP ve ATK aynen kullanılır.\nMavi köşedeki sayı bu modun mana bedelidir.\n\nKAHRAMAN\nHer oyuncu "+MultiCardRules.HeroHealth+" canla başlar.\nRakip kartı veya kahramanı hedef seçebilirsin.\n\nSAVAŞ\nYeni oynanan kart o tur saldıramaz.\nHer birlik kendi turunda bir kez saldırır.\nKartlar karşılıklı ve aynı anda hasar verir.\nÖlen kartı kullanılmış yığınına ayır.";
            string second="MANA\nİlk oyuncu "+MultiCardRules.StartingMana+", ikinci oyuncu "+MultiCardRules.SecondStartingMana+" mana ile başlar.\nHer kendi turunda +1; en fazla "+MultiCardRules.MaximumMana+" mana.\nEk çekim 1 mana ve turda bir kezdir.\n\nEL VE DESTE\nİki oyuncu da "+MultiCardRules.FirstOpeningCards+" başlangıç kartı okutur.\nİkinci oyuncu ilk turunda ayrıca 1 kart çeker.\nHer tur çektiğin kartı oynamadan önce okut.\n20 kartlık deste · 10 kartlık el · 7 masa kartı.\n\nDESTE BİTİNCE\nYorgunluk hasarı "+MultiCardRules.FatigueStep+", "+(MultiCardRules.FatigueStep*2)+", "+(MultiCardRules.FatigueStep*3)+" diye artar.";
            ArcaneMainMenu.Label("PrintedStatsRules",rulesPanel.transform,first,.08f,.22f,.48f,.80f,19,Color.white,TextAnchor.UpperLeft);
            ArcaneMainMenu.Label("ManaDrawRules",rulesPanel.transform,second,.53f,.22f,.93f,.80f,19,Color.white,TextAnchor.UpperLeft);
            ArcaneMainMenu.Action("CloseRulesButton",rulesPanel.transform,"MASAYA DÖN",.38f,.055f,.62f,.15f,()=>{rulesPanel.SetActive(false);scanGate.Lock();});rulesPanel.SetActive(false);
        }
        public void ShowRules()
        {if(handoff||ModalOpen)return;if(feedback!=null)feedback.Clear();scanGate.Lock();rulesPanel.SetActive(true);}
        public void RequestDeckReset()
        {if(handoff||ModalOpen)return;if(feedback!=null)feedback.Clear();scanGate.Lock();deckResetPanel.SetActive(true);}
        public void ShowDiscard()
        {
            if(!CanInteract)return;if(feedback!=null)feedback.Clear();scanGate.Lock();
            discardLeft.text="OYUNCU 1 · "+Match.GetPlayer(0).Discard.Count+" KART\n\n"+CardNames(Match.GetPlayer(0).Discard,0,20);
            discardRight.text="OYUNCU 2 · "+Match.GetPlayer(1).Discard.Count+" KART\n\n"+CardNames(Match.GetPlayer(1).Discard,0,20);
            discardPanel.SetActive(true);
        }
        public void ResetDecks()
        {
            if(feedback!=null)feedback.Clear();
            bulkGate.Reset();bulkMessage="Önce kamera alanını boşalt; ardından kartları birlikte göster.";
            deckRegistry=new PhysicalDeckRegistry(Resources.LoadAll<CardData>("Cards"));Match=null;
            selectedHand=selectedAttacker=-1;handoff=false;scanGate.Lock();scanMessage="Önce kamerayı boşalt; sonra destendeki ilk kartı okut.";
            passPanel.SetActive(false);discardPanel.SetActive(false);deckResetPanel.SetActive(false);rulesPanel.SetActive(false);Refresh();
        }
        public void Restart()
        {
            if(deckRegistry==null||!deckRegistry.IsComplete){ResetDecks();return;}
            if(feedback!=null)feedback.Clear();
            resultSoundPlayed=false;Match=MultiCardMatch.CreatePhysical(deckRegistry.GetDeck(0),deckRegistry.GetDeck(1));
            selectedHand=selectedAttacker=-1;scanGate.Lock();handoff=true;setupPanel.SetActive(false);discardPanel.SetActive(false);
            passText.text="Tüm kartları kendi destelerinize geri alın ve fiziksel olarak karıştırın.\nOyuncu 1, destenden "+MultiCardRules.FirstOpeningCards+" kart çek; hazır olduğunda tek tek okut.";
            passPanel.SetActive(true);Refresh();
        }
        public void ConfirmRegisteredDeck()
        {
            if(Match!=null||handoff||ModalOpen||!deckRegistry.Confirm()){Refresh();return;}
            scanGate.Lock();
            if(deckRegistry.IsComplete){ArcaneDeckStorage.SaveDecks(deckRegistry.GetDeck(0),deckRegistry.GetDeck(1));Restart();return;}
            handoff=true;passText.text="Oyuncu 1: desteni kenara ayır.\nEkranı Oyuncu 2'ye devret; kendi 20 kartını kaydetsin.";passPanel.SetActive(true);Refresh();
        }
        public void UndoRegisteredCard()
        {
            if(Match!=null||handoff||ModalOpen)return;
            deckRegistry.UndoLast();bulkMessage="Son kart kaldırıldı. Yeniden eklemek için görüntüden çıkarıp tekrar göster.";scanGate.Lock();Refresh();
        }
        public void RequestExtraDraw()
        {
            if(!CanInteract||!Match.CanExtraDraw)return;
            if(Match.ExtraDraw()){selectedHand=selectedAttacker=-1;scanGate.Lock();}Refresh();
        }
        public void SelectHand(int index)
        {
            if(!CanInteract||!Match.CanAct)return;
            selectedHand=index;selectedAttacker=-1;Refresh();
        }
        public void PlaySelected()
        {
            if(!CanInteract)return;
            bool played=Match.Play(selectedHand);
            if(played){selectedHand=-1;scanGate.Lock();}Refresh();
            if(played&&ownViews.TryGetValue(Match.GetPlayer(Match.CurrentPlayer).Board.Count-1,out var view)){feedback.Played(ArcaneUIFeedback.Center(view));feedback.CardPop(view);}
        }
        public void SelectAttacker(int index)
        {
            if(!CanInteract||!Match.CanAct)return;
            selectedAttacker=index;selectedHand=-1;Refresh();
        }
        public void AttackTarget(int index)
        {
            if(!CanInteract)return;
            var own=Match.GetPlayer(Match.CurrentPlayer);var enemy=Match.GetPlayer(1-Match.CurrentPlayer);
            // Snapshot the visible actors before the rules remove lethal units / rebuild the UI.
            var attacker=selectedAttacker>=0&&selectedAttacker<own.Board.Count?own.Board[selectedAttacker]:null;
            var target=index>=0&&index<enemy.Board.Count?enemy.Board[index]:null;
            Vector3 from=ownViews.TryGetValue(selectedAttacker,out var sourceView)?ArcaneUIFeedback.Center(sourceView):ArcaneUIFeedback.Center(ownBoard);
            Vector3 to=index<0?ArcaneUIFeedback.Center(enemyHero.transform):enemyViews.TryGetValue(index,out var targetView)?ArcaneUIFeedback.Center(targetView):ArcaneUIFeedback.Center(enemyBoard);
            int attackerSlot=selectedAttacker;
            int oldAttackerHP=attacker!=null?attacker.Health:0,oldTargetHP=target!=null?target.Health:enemy.Health;
            bool accepted=Match.Attack(selectedAttacker,index);
            if(accepted){selectedAttacker=-1;scanGate.Lock();}Refresh();
            if(!accepted)return;
            var outcome = Match.LastAttack;
            RectTransform defenderMotion=index<0?enemyHero.GetComponent<RectTransform>():target!=null&&target.Health>0&&enemyViews.TryGetValue(index,out var defender)?defender:null;
            feedback.Strike(from,to,defenderMotion);
            if (outcome != null && outcome.TargetShieldBroken) feedback.ShieldBreak(to);
            else feedback.Damage(oldTargetHP-Mathf.Max(0,target!=null?target.Health:enemy.Health),to,target!=null?CardAbilities.FormatCardName(target.Card.cardName):"RAKİP KAHRAMAN");
            if (outcome != null && outcome.VenomToTarget > 0) feedback.Venom(outcome.VenomToTarget, to);
            if (outcome != null && outcome.TargetDied) feedback.DeathBurst(to);
            if (outcome != null && outcome.AttackerHealed > 0) feedback.Heal(outcome.AttackerHealed, ArcaneUIFeedback.Center(ownInfo.transform));
            if(target!=null){
                feedback.Strike(to,from,attacker.Health>0&&ownViews.TryGetValue(attackerSlot,out var survivor)?survivor:null);
                if (outcome != null && outcome.AttackerShieldBroken) feedback.ShieldBreak(from);
                else feedback.Damage(oldAttackerHP-Mathf.Max(0,attacker.Health),from,CardAbilities.FormatCardName(attacker.Card.cardName));
                if (outcome != null && outcome.VenomToAttacker > 0) feedback.Venom(outcome.VenomToAttacker, from);
                if (outcome != null && outcome.AttackerDied) feedback.DeathBurst(from);
            }
            if (outcome != null) AddCombatLog($"{outcome.AttackerName} → {outcome.TargetName} ({outcome.DamageToTarget} hasar)");
        }
        public void EndTurn()
        {
            if(!CanInteract||!Match.EndTurn())return;
            feedback.Clear();selectedHand=selectedAttacker=-1;scanGate.Lock();
            bool skip = ArcaneTestMode.SkipHandoff || ArcaneTestMode.VsAI || !Match.PhysicalMode && ArcaneTestMode.Enabled;
            handoff=!Match.IsOver && !skip;Refresh();
            if (handoff)
            {
                passText.text="Ekranı Oyuncu "+(Match.CurrentPlayer+1)+"'e devret.\nDestenden 1 kart çek; hazır olduğunda okut.";passPanel.SetActive(true);
            }
        }
        public void ConfirmHandoff(){if(handoff)ArcaneUIAudio.Play(ArcaneUIAudio.Cue.Turn);handoff=false;scanGate.Lock();scanMessage="Önce kamera alanını boşalt; sonra tek kart okut.";passPanel.SetActive(false);Refresh();}
        public void Refresh()
        {
            if(Match==null){RefreshRegistration();return;}
            if(Match.IsOver&&!resultSoundPlayed){resultSoundPlayed=true;ArcaneUIAudio.Play(ArcaneUIAudio.Cue.Win);ArcaneHaptics.Impact();}
            setupPanel.SetActive(false);if(ArcaneMobile.Enabled){ownInfo.gameObject.SetActive(true);enemyInfo.gameObject.SetActive(true);}
            discardButton.interactable=!handoff;
            if(Match.IsOver)selectedHand=selectedAttacker=-1;
            var own=Match.GetPlayer(Match.CurrentPlayer);var enemy=Match.GetPlayer(1-Match.CurrentPlayer);
            ownInfo.text=$"OYUNCU {Match.CurrentPlayer+1}   ♥ {own.Health}   •   MANA {own.Mana}/{own.MaxMana}   •   DESTE {own.DeckCount}   •   EL {own.Hand.Count}/10   •   KULLANILMIŞ {own.Discard.Count}";
            enemyInfo.text=$"OYUNCU {2-Match.CurrentPlayer}   ♥ {enemy.Health}   •   EL {enemy.Hand.Count}   •   DESTE {enemy.DeckCount}";
            turnInfo.text=Match.IsOver?"MAÇ BİTTİ":Match.OpeningHands?$"BAŞLANGIÇ ELİ\nOYUNCU {Match.CurrentPlayer+1}":$"TUR {Match.Turn}\nOYUNCU {Match.CurrentPlayer+1}";
            status.text=Match.Status;selection.text=Match.PendingDrawCount>0?$"ÇEKME BEKLİYOR\n{Match.PendingDrawCount} kartı tek tek okut.\n\nKartları fiziksel destenin üstünden çek.":"El kartını okut → Oyna\n\nSaldırganı okut → hedefe tıkla";
            if(selectedHand>=0&&selectedHand<own.Hand.Count)
            {
                var c=own.Hand[selectedHand];selection.text=$"{c.cardName}\n\n{MultiCardMatch.CostOf(c)} MANA\n{MultiCardMatch.AttackOf(c)} ATK / {MultiCardMatch.HealthOf(c)} CAN";
            }
            if(selectedAttacker>=0&&selectedAttacker<own.Board.Count)selection.text=own.Board[selectedAttacker].Ready?"SALDIRI HEDEFİ SEÇ\n\nRakip karta veya kahramana tıkla.":"Bu kart sonraki tur saldırabilir.";
            Clear(hand);Clear(ownBoard);Clear(enemyBoard);ownViews.Clear();enemyViews.Clear();
            if(!handoff)for(int i=0;i<own.Hand.Count;i++)
            {
                int slot=i;var c=own.Hand[i];var view=CardButton("HandCard_"+i,hand,c,i,ArcaneMobile.Enabled?own.Hand.Count:Mathf.Max(6,own.Hand.Count),MultiCardMatch.HealthOf(c),MultiCardMatch.AttackOf(c),selectedHand==i,Match.CanPlay(i)?green:ArcaneMainMenu.Panel,()=>SelectHand(slot),true,"");
                view.interactable=CanInteract&&Match.CanAct;
                ArcaneUIHighlight.Show(view.gameObject,selectedHand==i?ArcaneUIHighlight.Kind.Selected:Match.CanPlay(i)&&!Match.IsOver?ArcaneUIHighlight.Kind.Playable:ArcaneUIHighlight.Kind.None);
            }
            for(int i=0;i<own.Board.Count;i++)
            {
                int slot=i;var u=own.Board[i];var view=CardButton("OwnUnit_"+i,ownBoard,u.Card,i,ArcaneMobile.Enabled?own.Board.Count:7,u.Health,u.Attack,selectedAttacker==i,u.Ready?green:ArcaneMainMenu.Panel,()=>SelectAttacker(slot),false,selectedAttacker==i?"SEÇİLİ":u.Ready?"HAZIR":"BEKLİYOR");
                ownViews[i]=view.GetComponent<RectTransform>();view.interactable=CanInteract&&Match.CanAct;
                ArcaneUIHighlight.Show(view.gameObject,handoff||!Match.CanAct?ArcaneUIHighlight.Kind.None:selectedAttacker==i?ArcaneUIHighlight.Kind.Selected:u.Ready?ArcaneUIHighlight.Kind.Ready:ArcaneUIHighlight.Kind.None);
            }
            for(int i=0;i<enemy.Board.Count;i++)
            {
                int slot=i;var u=enemy.Board[i];var view=CardButton("EnemyUnit_"+i,enemyBoard,u.Card,i,ArcaneMobile.Enabled?enemy.Board.Count:7,u.Health,u.Attack,false,new Color(.24f,.11f,.16f),()=>AttackTarget(slot),false,"");
                enemyViews[i]=view.GetComponent<RectTransform>();view.interactable=CanAttackTarget;
                ArcaneUIHighlight.Show(view.gameObject,CanAttackTarget?ArcaneUIHighlight.Kind.Target:ArcaneUIHighlight.Kind.None);
            }
            if(!handoff&&own.Hand.Count==0)ArcaneMainMenu.Label("EmptyHand",hand,Match.PendingDrawCount>0?"Destenden çektiğin kartları tek tek okut.":"Elinde kart yok.",.04f,.30f,.96f,.70f,18,new Color(.65f,.6f,.5f));
            if(own.Board.Count==0)ArcaneMainMenu.Label("Empty",ownBoard,Match.PendingDrawCount>0?"Önce çekilen kartları okut; sonra hamle yap.":"Elinden bir kart seçip masaya oyna.",.04f,.30f,.96f,.70f,18,new Color(.45f,.60f,.60f));
            if(enemy.Board.Count==0)ArcaneMainMenu.Label("Empty",enemyBoard,"Rakip masası boş",.04f,.30f,.96f,.70f,18,new Color(.60f,.45f,.52f));
            play.interactable=CanInteract&&Match.CanPlay(selectedHand);
            draw.interactable=CanInteract&&Match.CanExtraDraw;endTurn.interactable=CanInteract&&Match.CanAct;
            draw.GetComponentInChildren<TMP_Text>().text=Match.PendingDrawCount>0?(ArcaneGuidance.Visible?"ÇEKİLENİ OKUT":"KART BEKLENİYOR"):"EK ÇEKİM · 1 MANA";
            enemyHero.interactable=CanAttackTarget;
            enemyHero.GetComponentInChildren<TMP_Text>().text=CanAttackTarget?"HEDEF: RAKİP KAHRAMAN":"RAKİP KAHRAMAN";
            ArcaneUIHighlight.Show(enemyHero.gameObject,CanAttackTarget?ArcaneUIHighlight.Kind.Target:ArcaneUIHighlight.Kind.None);
        }
        private bool CanScan => !handoff&&!ModalOpen&&((Match==null&&deckRegistry!=null)||(Match!=null&&!Match.IsOver));
        private void OnEnable(){BindScanner();}
        private void BindScanner()
        {
            if(scanner==null||scannerBound)return;
            scanner.OnMarkersFrameCompleted+=CameraBulkFrame;scanner.OnMarkerDetected+=CameraDetected;scanner.OnMarkerLost+=CameraLost;scanner.OnScanFrameCompleted+=CameraFrame;scannerBound=true;
        }
        private void OnDisable()
        {
            if(feedback!=null)feedback.Clear();scanGate.Lock();bulkGate.Reset();
            if(scanner==null||!scannerBound)return;
            scanner.OnMarkersFrameCompleted-=CameraBulkFrame;scanner.OnMarkerDetected-=CameraDetected;scanner.OnMarkerLost-=CameraLost;scanner.OnScanFrameCompleted-=CameraFrame;scannerBound=false;
        }
        // Batch input is only consumed during deck registration, never during a match.
        private void CameraBulkFrame(IReadOnlyList<int> ids)
        { ProcessBulkFrame(ids,Time.unscaledTime); }
        public int ProcessBulkFrame(IReadOnlyList<int> ids,float now)
        {
            if(Match!=null||!CanScan){bulkGate.Reset();return 0;}
            bool wasWaiting=bulkGate.WaitingForClear;
            var ready=bulkGate.Frame(ids,now);
            bool armed=wasWaiting&&!bulkGate.WaitingForClear;
            if(armed)bulkMessage="Hazır: kartları birlikte sabit göster veya kamerayı masada gezdir.";
            var ownIDs=new HashSet<int>(deckRegistry.GetDeck(deckRegistry.CurrentPlayer).Select(c=>c.cardID));
            var otherIDs=new HashSet<int>(deckRegistry.GetDeck(1-deckRegistry.CurrentPlayer).Select(c=>c.cardID));
            var candidates=ready.Where(id=>!ownIDs.Contains(id)&&!otherIDs.Contains(id)).ToArray();
            int free=PhysicalDeckRegistry.DeckSize-deckRegistry.Count;
            if(candidates.Length>free){if(!ArcaneGuidance.Visible)feedback.Popup("DESTEDE YER YOK",ArcaneUIFeedback.Center(setupCount.transform),new Color(1,.55f,.4f));bulkMessage="Fazla kart görünüyor: "+free+" yer kaldı. Fazla kartları çıkarıp kalanları tekrar göster.";Refresh();return 0;}
            int added=0;
            foreach(int id in candidates)if(deckRegistry.Register(id))added++;
            if(ready.Any(id=>otherIDs.Contains(id))){bulkMessage="Diğer oyuncunun kartları eklenmedi. Kendi desteni göster.";if(!ArcaneGuidance.Visible)feedback.Popup("KART DİĞER OYUNCUNUN",ArcaneUIFeedback.Center(setupCount.transform),new Color(1,.55f,.4f));}
            else if(added>0)bulkMessage=added+" yeni kart eklendi · "+deckRegistry.Count+" / 20"+(deckRegistry.CanConfirm?" · DESTENİ KAYDET.":" · Diğer kartları göster.");
            else if(bulkGate.WaitingForClear)bulkMessage="Önce kamera alanını boşalt.";
            else if(ready.Count>0)bulkMessage=deckRegistry.CanConfirm?"20 kart hazır · DESTENİ KAYDET.":"Görünen kartlar zaten kayıtlı. Diğer kartları göster.";
            if(added>0)ArcaneUIAudio.Play(ArcaneUIAudio.Cue.Scan);
            if(added>0||ready.Count>0||armed)Refresh();
            return added;
        }
        private void CameraDetected(int id,Vector2 position)
        {
            if(Match!=null&&scanGate.Observe(id,Time.unscaledTime,CanScan))SelectPhysicalCard(id);
        }
        private void CameraLost(int id){scanGate.Lost();}
        private void CameraFrame(int count)
        {
            if(Match==null)return;
            if(!CanScan){scanGate.Lock();return;}
            bool wasWaiting=scanGate.WaitingForClear;scanGate.Frame(count,Time.unscaledTime);
            if(wasWaiting&&!scanGate.WaitingForClear)scanMessage=Match==null?"Hazır: destene kaydedeceğin bir kartı okut.":Match.PendingDrawCount>0?"Hazır: desteden çektiğin kartı okut.":"Hazır: elindeki veya hazır masa kartını okut.";
            if(count>1)scanMessage="Aynı anda yalnızca bir kart göster.";
        }
        /// <summary>Selects an owned hand card or board attacker; scanning never spends mana or attacks.</summary>
        public bool SelectPhysicalCard(int id)
        {
            if(!CanScan||id<0||id>49)return false;
            if(Match==null)
            {
                bool registered=deckRegistry.Register(id);bulkMessage=scanMessage=deckRegistry.Status;Refresh();return registered;
            }
            if(Match.PendingDrawCount>0)
            {
                int before=Match.CurrentPlayer;bool accepted=Match.AcceptPhysicalDraw(id);scanMessage=Match.Status;
                if(!accepted&&!ArcaneGuidance.Visible)feedback.Popup("KART KABUL EDİLMEDİ",ArcaneUIFeedback.Center(hand),new Color(1,.55f,.4f));
                if(accepted)
                {
                    selectedHand=selectedAttacker=-1;scanGate.Lock();
                    if(Match.CurrentPlayer!=before)
                    {
                        feedback.Clear();handoff=true;passText.text=Match.OpeningHands?"Ekranı Oyuncu 2'ye devret.\nDestenden "+MultiCardRules.SecondOpeningCards+" kart çek ve tek tek okut.":"Başlangıç elleri hazır. Ekranı Oyuncu 1'e devret.\nİlk tur başlayacak.";passPanel.SetActive(true);
                    }
                }
                Refresh();return accepted;
            }
            var own=Match.GetPlayer(Match.CurrentPlayer);
            for(int i=0;i<own.Hand.Count;i++)if(own.Hand[i].cardID==id)
            {
                SelectHand(i);scanMessage="Kart seçildi. Oynamak için KARTI OYNA.";return true;
            }
            for(int i=0;i<own.Board.Count;i++)if(own.Board[i].Card.cardID==id&&own.Board[i].Ready)
            {
                SelectAttacker(i);scanMessage="Saldırgan seçildi. Rakip kartı veya kahramanı seç.";return true;
            }
            scanMessage="Kart aktif oyuncunun elinde değil veya masada hazır değil.";if(!ArcaneGuidance.Visible&&feedback!=null)feedback.Popup("KART KULLANILAMIYOR",ArcaneUIFeedback.Center(hand),new Color(1,.55f,.4f));return false;
        }
        private void BuildTestToolbar()
        {
            testToolsToggle = ArcaneMainMenu.Action("TestToolsToggle", canvas, "TEST ▼", 0.47f, 0.92f, 0.60f, 0.98f, () =>
            {
                testToolsOpen = !testToolsOpen;
                RefreshDrawers();
            });
            testToolsToggle.GetComponentInChildren<TMP_Text>().fontSize = 15;

            testToolbar = ArcaneMainMenu.Box("DigitalTestToolbar", canvas, 0.46f, 0.44f, 0.78f, 0.91f, ArcaneMainMenu.Panel).gameObject;
            testToolbar.GetComponent<Image>().raycastTarget = true;
            testAiButton = ArcaneMainMenu.Action("DT_AI", testToolbar.transform, "", 0.06f, 0.84f, 0.94f, 0.96f, () =>
            {
                ArcaneTestMode.VsAI = !ArcaneTestMode.VsAI;
                RefreshTestToolbar();
            });
            testSkipHandoffButton = ArcaneMainMenu.Action("DT_Handoff", testToolbar.transform, "", 0.06f, 0.70f, 0.94f, 0.82f, () =>
            {
                ArcaneTestMode.SkipHandoff = !ArcaneTestMode.SkipHandoff;
                RefreshTestToolbar();
            });
            ArcaneMainMenu.Action("DT_Mana", testToolbar.transform, "+3 MANA", 0.06f, 0.56f, 0.94f, 0.68f, () =>
            {
                Match?.GrantBonusMana(3); Refresh();
            });
            ArcaneMainMenu.Action("DT_Draw", testToolbar.transform, "+1 KART ÇEK", 0.06f, 0.42f, 0.94f, 0.54f, () =>
            {
                Match?.ForceDrawCard(); Refresh();
            });
            ArcaneMainMenu.Action("DT_Fatigue", testToolbar.transform, "YORGUNLUK TESTİ", 0.06f, 0.28f, 0.94f, 0.40f, () =>
            {
                Match?.EmptyCurrentDeck(); Match?.ForceDrawCard(); Refresh();
            });
            ArcaneMainMenu.Action("DT_Restart", testToolbar.transform, "YENİ DİJİTAL MAÇ", 0.06f, 0.14f, 0.94f, 0.26f, StartDigitalMatch);
            ArcaneMainMenu.Action("DT_Close", testToolbar.transform, "KAPAT", 0.06f, 0.02f, 0.94f, 0.12f, () =>
            {
                testToolsOpen = false;
                RefreshDrawers();
            });

            // Collapsible Combat Log panel
            combatLogPanel = ArcaneMainMenu.Box("CombatLogPanel", canvas, 0.42f, 0.46f, 0.80f, 0.835f, new Color(0.06f, 0.06f, 0.08f, 0.95f)).gameObject;
            combatLogPanel.GetComponent<Image>().raycastTarget = true;
            ArcaneMainMenu.Label("CLTitle", combatLogPanel.transform, "SAVAŞ GÜNLÜĞÜ", 0.05f, 0.84f, 0.80f, 0.96f, 16, ArcaneMainMenu.Gold, TextAnchor.MiddleLeft);
            ArcaneMainMenu.Action("CLClose", combatLogPanel.transform, "×", 0.84f, 0.84f, 0.96f, 0.96f, () => { combatLogOpen = false; RefreshDrawers(); });
            combatLogText = ArcaneMainMenu.Label("CLText", combatLogPanel.transform, "Henüz hamle yok.", 0.05f, 0.06f, 0.95f, 0.82f, 13, Color.white, TextAnchor.UpperLeft);

            RefreshTestToolbar();
            RefreshDrawers();
        }

        private void RefreshDrawers()
        {
            if (testToolbar != null) testToolbar.SetActive(Match != null && !Match.PhysicalMode && testToolsOpen);
            if (testToolsToggle != null)
            {
                testToolsToggle.gameObject.SetActive(Match != null && !Match.PhysicalMode);
                testToolsToggle.GetComponentInChildren<TMP_Text>().text = testToolsOpen ? "TEST ▲" : "TEST ▼";
            }
            if (combatLogPanel != null) combatLogPanel.SetActive(combatLogOpen);
        }

        private void ApplyHandCollapseLayout()
        {
            if (hand == null || ownBoard == null || enemyBoard == null || dividerRect == null || ownInfo == null || handToggleButton == null) return;
            hand.gameObject.SetActive(!handCollapsed);
            handToggleButton.GetComponentInChildren<TMP_Text>().text = handCollapsed ? "ELİM ▲" : "ELİM ▼";
            if (handCollapsed)
            {
                ArcaneUIFactory.Rect((RectTransform)enemyBoard, 0.02f, 0.50f, 0.80f, 0.835f);
                ArcaneUIFactory.Rect(dividerRect, 0.02f, 0.475f, 0.80f, 0.48f);
                ArcaneUIFactory.Rect((RectTransform)ownBoard, 0.02f, 0.10f, 0.80f, 0.465f);
                ArcaneUIFactory.Rect(ownInfo.rectTransform, 0.02f, 0.025f, 0.66f, 0.085f);
                ArcaneUIFactory.Rect(handToggleButton.GetComponent<RectTransform>(), 0.67f, 0.025f, 0.80f, 0.085f);
            }
            else
            {
                ArcaneUIFactory.Rect((RectTransform)enemyBoard, 0.02f, 0.59f, 0.80f, 0.835f);
                ArcaneUIFactory.Rect(dividerRect, 0.02f, 0.57f, 0.80f, 0.575f);
                ArcaneUIFactory.Rect((RectTransform)ownBoard, 0.02f, 0.325f, 0.80f, 0.565f);
                ArcaneUIFactory.Rect(ownInfo.rectTransform, 0.02f, 0.26f, 0.66f, 0.315f);
                ArcaneUIFactory.Rect(handToggleButton.GetComponent<RectTransform>(), 0.67f, 0.26f, 0.80f, 0.315f);
            }
        }

        private void RefreshTestToolbar()
        {
            if (testAiButton != null) testAiButton.GetComponentInChildren<TMP_Text>().text = "AI: " + (ArcaneTestMode.VsAI ? "AÇIK" : "KAPALI");
            if (testSkipHandoffButton != null) testSkipHandoffButton.GetComponentInChildren<TMP_Text>().text = "DEVİR: " + (ArcaneTestMode.SkipHandoff ? "ATLA" : "AÇIK");
        }

        public void StartDigitalMatch()
        {
            if (feedback != null) feedback.Clear();
            resultSoundPlayed = false;
            var allCards = Resources.LoadAll<CardData>("Cards");
            Match = new MultiCardMatch(allCards, Environment.TickCount);
            selectedHand = selectedAttacker = -1;
            handoff = false;
            combatLog.Clear();
            if (setupPanel != null) setupPanel.SetActive(false);
            if (passPanel != null) passPanel.SetActive(false);
            if (discardPanel != null) discardPanel.SetActive(false);
            RefreshTestToolbar();
            Refresh();
        }

        public void LoadSavedPhysicalDecks()
        {
            var allCards = Resources.LoadAll<CardData>("Cards");
            if (!ArcaneDeckStorage.TryLoadDecks(allCards, out var p1, out var p2))
            {
                bulkMessage = "Kayıtlı deste bulunamadı veya geçersiz.";
                Refresh();
                return;
            }
            if (feedback != null) feedback.Clear();
            resultSoundPlayed = false;
            Match = MultiCardMatch.CreatePhysical(p1, p2);
            selectedHand = selectedAttacker = -1;
            scanGate.Lock();
            handoff = true;
            setupPanel.SetActive(false);
            discardPanel.SetActive(false);
            passText.text = "Kayıtlı desteler yüklendi. Fiziksel olarak karıştırın.\nOyuncu 1, destenden " + MultiCardRules.FirstOpeningCards + " kart çek; hazır olduğunda tek tek okut.";
            passPanel.SetActive(true);
            Refresh();
        }

        private void AddCombatLog(string entry)
        {
            if (string.IsNullOrEmpty(entry)) return;
            combatLog.Add("• " + entry);
            if (combatLog.Count > 10) combatLog.RemoveAt(0);
            if (combatLogText != null) combatLogText.text = string.Join("\n", combatLog);
        }

        private System.Collections.IEnumerator RunMultiCardAI()
        {
            aiRunning = true;
            while (ArcaneTestMode.VsAI && Match != null && !Match.IsOver && Match.CurrentPlayer == 1 && !handoff)
            {
                yield return new WaitForSecondsRealtime(0.55f);
                if (Match == null || Match.IsOver || Match.CurrentPlayer != 1 || !ArcaneTestMode.VsAI) break;
                var action = ArcaneAI.DecideMultiCardAction(Match);
                if (action.Kind == MultiCardAIActionKind.PlayCard)
                {
                    selectedHand = action.IndexA;
                    PlaySelected();
                }
                else if (action.Kind == MultiCardAIActionKind.AttackUnit)
                {
                    selectedAttacker = action.IndexA;
                    AttackTarget(action.IndexB);
                }
                else if (action.Kind == MultiCardAIActionKind.AttackHero)
                {
                    selectedAttacker = action.IndexA;
                    AttackTarget(-1);
                }
                else if (action.Kind == MultiCardAIActionKind.ExtraDraw)
                {
                    RequestExtraDraw();
                }
                else if (action.Kind == MultiCardAIActionKind.EndTurn)
                {
                    EndTurn();
                    break;
                }
                else break;
            }
            aiRunning = false;
        }

        private void Update()
        {
            if (ArcaneTestMode.VsAI && Match != null && !Match.IsOver && Match.CurrentPlayer == 1 && !handoff && !aiRunning)
                StartCoroutine(RunMultiCardAI());
            if(scanner==null||scanStatus==null)return;
            scanner.BulkRegistrationMode=Match==null&&CanScan;
            if(!CanScan){scanGate.Lock();bulkGate.Reset();return;}
            if(!scanner.IsCameraRunning)
            {
                bulkGate.Reset();scanGate.Lock();scanStatus.text=string.IsNullOrEmpty(scanner.LastError)?"Kamera bekleniyor. Deste kaydı ve kart çekimi için webcam gerekli.":"Kamera kullanılamıyor: "+scanner.LastError;return;
            }
            if(scanner.LastAnalysisTime<0||Time.unscaledTime-scanner.LastAnalysisTime>scanner.VisibilityTimeout)
            {bulkGate.Reset();scanGate.Lock();scanStatus.text="Kameradan yeni görüntü bekleniyor.";return;}
            if(Match==null){scanStatus.text=(bulkGate.WaitingForClear?"Kamera alanını boşalt.\n":"TOPLU TARAMA · "+deckRegistry.Count+" / 20\n")+bulkMessage;return;}
            scanStatus.text=(scanGate.WaitingForClear?"Kartı kaldır; kamera boş kalsın.\n":"Bir kartı sabit göster.\n")+scanMessage;
        }
        private Button CardButton(string name,Transform parent,CardData card,int index,int slots,int hp,int atk,bool selected,Color color,UnityEngine.Events.UnityAction action,bool isHand,string ready)
        {
            float width=.97f/slots,x=.015f+index*width;
            var button=ArcaneMainMenu.Action(name,parent,"",x,.045f,x+width-.008f,isHand?.88f:.84f,action);
            if(ArcaneMobile.Enabled)ArcaneMobile.CardPosition(parent,button.GetComponent<RectTransform>(),index,slots);
            button.GetComponent<Image>().color=selected?new Color(1f,.88f,.62f):Color.white;
            var rect=button.transform;var art=ArcaneMainMenu.Box("Portrait",rect,.06f,.43f,.94f,.96f,Color.white).GetComponent<Image>();
            art.sprite=Portrait(card);art.preserveAspect=true;art.enabled=art.sprite!=null;
            var label=ArcaneMainMenu.Label("Name",rect,CardAbilities.FormatCardName(card.cardName),.04f,.25f,.96f,.43f,12,Color.white);label.enableAutoSizing=true;label.fontSizeMin=10;label.fontSizeMax=18;
            ArcaneMainMenu.Label("Stats",rect,$"{atk} ATK  /  {hp} CAN",.04f,.065f,.96f,.22f,isHand?11:13,ArcaneMainMenu.Gold);
            var ab = CardAbilities.Of(card);
            if(isHand)
            {
                var cost=ArcaneMainMenu.Box("Cost",rect,0,.75f,.30f,1,blue);ArcaneMainMenu.Label("Value",cost,MultiCardMatch.CostOf(card).ToString(),0,0,1,1,17,Color.white);
                if (ab != CardAbility.None)
                {
                    var badge = ArcaneMainMenu.Box("Cost", rect, 0.34f, 0.82f, 0.98f, 0.98f, CardAbilities.BadgeColor(ab));
                    ArcaneMainMenu.Label("Ability", badge, CardAbilities.Label(ab), 0, 0, 1, 1, 9, Color.white);
                }
            }
            else
            {
                if (!string.IsNullOrEmpty(ready)) ArcaneMainMenu.Label("Ready", rect, ready, 0, .87f, 1, 1, 10, Color.white);
                if (ab != CardAbility.None)
                {
                    var badge = ArcaneMainMenu.Box("Cost", rect, 0.04f, 0.72f, 0.96f, 0.86f, CardAbilities.BadgeColor(ab));
                    ArcaneMainMenu.Label("Ability", badge, CardAbilities.Label(ab), 0, 0, 1, 1, 9, Color.white);
                }
            }
            return button;
        }
        private Sprite Portrait(CardData card)
        {
            if(card.cardIcon==null)return null;
            if(portraits.TryGetValue(card.cardID,out var result))return result;
            var r=card.cardIcon.rect;result=Sprite.Create(card.cardIcon.texture,new Rect(r.x+r.width*.10f,r.y+r.height*.31f,r.width*.80f,r.height*.54f),new Vector2(.5f,.5f));portraits.Add(card.cardID,result);return result;
        }
        private static void Clear(Transform root)
        {
            for(int i=root.childCount-1;i>=0;i--){var go=root.GetChild(i).gameObject;go.SetActive(false);if(Application.isPlaying)Destroy(go);else DestroyImmediate(go);}
        }
        private void OnDestroy(){OnDisable();foreach(var sprite in portraits.Values){if(Application.isPlaying)Destroy(sprite);else DestroyImmediate(sprite);}}
    }
}
