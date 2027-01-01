using System;
using System.Collections.Generic;
using System.Linq;
using CardGame.Core;
using CardGame.Data;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace CardGame.UI
{
    public sealed class MultiCardTable : MonoBehaviour
    {
        public const string SceneName="MultiCardScene";
        public MultiCardMatch Match { get; private set; }
        private Transform canvas,hand,ownBoard,enemyBoard;
        private RectTransform handFrame,ownFrame,enemyFrame,promptBox,cardDetail,sidebar;
        private TMP_Text turnInfo,prompt,passText;
        private HeroBar ownBar,enemyBar;
        /// <summary>One line per hero: health as a bar, mana as crystals.</summary>
        private sealed class HeroBar
        {
            public RectTransform Root,Fill;
            public TMP_Text Name,Health,Info;
            public Image[] Crystals;
        }
        private string notice="";
        private float noticeUntil;
        private bool severalCards;
        private WebCamArucoManager scanner;
        private readonly MultiCardScanGate scanGate=new MultiCardScanGate(0.14f,0.20f);
        private bool scannerBound;
        private Button cameraToggle,handToggle,discardButton,newMatchButton;
        private GameObject menuPanel;
        private GameObject cameraPreviewPanel;
        private bool previewOpen=true;
        private GameObject testToolbar, combatLogPanel;
        private Button loadSavedDecksButton, testAiButton, testSkipHandoffButton, testToolsToggle;
        private TMP_Text combatLogText;
        private bool aiRunning, handCollapsed, testToolsOpen, combatLogOpen;
        private readonly List<string> combatLog = new List<string>(10);
        private readonly MultiCardBulkScanGate bulkGate=new MultiCardBulkScanGate(0.14f,0.20f);
        private string bulkMessage="Önce kamera alanını boşalt.";
        private Button play,draw,endTurn,enemyHero;
        private GameObject passPanel,leavePanel;
        private int selectedHand=-1,selectedAttacker=-1;
        private bool handoff;
        // Card shown to the camera in hidden-hand mode; the app does not know the rest of the hand.
        private int selectedHiddenID=-1;
        private readonly MultiCardHoldGate holdGate=new MultiCardHoldGate();
        private const float PlayHoldSeconds=1f,HeroHoldSeconds=1.5f;
        private const string HiddenHandsKey="ArcaneDuel.HiddenHands";
        private static bool HiddenHandsPreferred
        {
            get=>PlayerPrefs.GetInt(HiddenHandsKey,1)!=0;
            set{PlayerPrefs.SetInt(HiddenHandsKey,value?1:0);PlayerPrefs.Save();}
        }
        private Button undoMove,handModeButton;
        private RectTransform holdBar,holdFill;
        private readonly ArcanePlaytestLog playtest=new ArcanePlaytestLog();
        private bool Digital=>Match!=null&&!Match.PhysicalMode;
        private bool AITurn=>ArcaneTestMode.VsAI&&Digital&&Match.CurrentPlayer==1;
        private void ClearSelection(){selectedHand=selectedAttacker=selectedHiddenID=-1;holdGate.Cancel();}
        private bool resultSoundPlayed;
        private PhysicalDeckRegistry deckRegistry;
        private GameObject setupPanel,discardPanel,deckResetPanel,rulesPanel;
        private TMP_Text setupHeading,setupCount,setupLeft,setupRight,setupMessage,discardLeft,discardRight,setupHelp;
        private Button confirmDeck,undoDeck;
        public PhysicalDeckRegistry DeckRegistration => deckRegistry;
        private bool ModalOpen => (menuPanel!=null&&menuPanel.activeSelf)||ArcaneFeedbackOptions.IsOpen|| (leavePanel!=null&&leavePanel.activeSelf)||(discardPanel!=null&&discardPanel.activeSelf)||(deckResetPanel!=null&&deckResetPanel.activeSelf)||(rulesPanel!=null&&rulesPanel.activeSelf);
        private bool CanInteract => Match!=null&&!handoff&&!ModalOpen;
        private ArcaneUIFeedback feedback;
        private readonly Dictionary<int,RectTransform> ownViews=new Dictionary<int,RectTransform>(),enemyViews=new Dictionary<int,RectTransform>();
        private bool CanAttackTarget => CanInteract&&Match.CanAct&&selectedAttacker>=0&&selectedAttacker<Match.GetPlayer(Match.CurrentPlayer).Board.Count&&Match.GetPlayer(Match.CurrentPlayer).Board[selectedAttacker].Ready;
        private readonly Dictionary<int,Sprite> portraits=new Dictionary<int,Sprite>();
        private readonly Color blue=new Color(.18f,.40f,.66f);
        private void Awake(){Initialize();}
        public void Initialize()
        {
            if(canvas!=null)return;
            var rootCanvas=ArcaneMainMenu.CreateCanvas("MultiCardCanvas",10);rootCanvas.SetParent(transform,false);
            ArcaneUIFactory.FullBackdrop("Background",rootCanvas,new Color(0.68f,0.66f,0.64f,1f),true);
            canvas=ArcaneUIFactory.SafeContent(rootCanvas);
            float right=ArcaneMobile.Enabled?.70f:.80f,side=right+.015f;
            turnInfo=ArcaneMainMenu.Label("TurnInfo",canvas,"",.02f,.93f,.45f,.985f,20,ArcaneMainMenu.Gold,TextAnchor.MiddleLeft);
            ArcaneUIFactory.Quiet(ArcaneMainMenu.Action("TableMenuButton",canvas,"MENÜ",ArcaneMobile.Enabled?.82f:.86f,ArcaneMobile.Enabled?.925f:.93f,.98f,ArcaneMobile.Enabled?.995f:.985f,OpenMenu));
            enemyBar=BuildHeroBar("EnemyInfo",right,false);ownBar=BuildHeroBar("OwnInfo",right,true);
            enemyHero=ArcaneMainMenu.Action("EnemyHeroButton",enemyBar.Root,"KAHRAMANA SALDIR",.76f,0,1,1,()=>AttackTarget(-1));
            enemyFrame=ArcaneMainMenu.Box("EnemyBoard",canvas,.02f,.55f,right,.855f,Color.white);
            ownFrame=ArcaneMainMenu.Box("OwnBoard",canvas,.02f,.13f,right,.445f,Color.white);
            handFrame=ArcaneMainMenu.Box("Hand",canvas,.02f,.02f,right,.23f,Color.white);
            enemyBoard=enemyFrame;ownBoard=ownFrame;hand=handFrame;
            promptBox=ArcaneMainMenu.Box("Prompt",canvas,.02f,.455f,right,.54f,Color.clear);
            prompt=ArcaneMainMenu.Label("PromptText",promptBox,"",.01f,.16f,.99f,1,22,Color.white);
            holdBar=ArcaneMainMenu.Box("Portrait",promptBox,.10f,0,.90f,.14f,new Color(.12f,.11f,.10f));
            holdFill=ArcaneMainMenu.Box("Fill",holdBar,0,0,0,1,ArcaneMainMenu.Gold);holdBar.gameObject.SetActive(false);
            sidebar=ArcaneMainMenu.Box("Controls",canvas,side,.02f,.98f,.92f,ArcaneMainMenu.Panel);
            cardDetail=ArcaneMainMenu.Box("CardDetail",sidebar,.07f,.35f,.93f,.745f,Color.clear);
            play=ArcaneMainMenu.Action("PlayCardButton",sidebar,"KARTI OYNA",.07f,.265f,.93f,.34f,PlaySelected);
            draw=ArcaneMainMenu.Action("DrawCardButton",sidebar,"EK ÇEKİM · 1 MANA",.07f,.195f,.93f,.255f,RequestExtraDraw);
            undoMove=ArcaneMainMenu.Action("UndoMoveButton",sidebar,"GERİ AL",.07f,.125f,.93f,.185f,UndoMove);
            endTurn=ArcaneMainMenu.Action("EndTurnButton",sidebar,"TURU BİTİR",.07f,.02f,.93f,.115f,EndTurn);
            ArcaneUIFactory.Quiet(draw);ArcaneUIFactory.Quiet(undoMove);
            if(ArcaneMobile.Enabled)
            {
                // Finger-sized buttons; the selected card gives up a little room.
                ArcaneUIFactory.Rect(cardDetail,.07f,.445f,.93f,.755f);
                ArcaneUIFactory.Rect(play.GetComponent<RectTransform>(),.07f,.345f,.93f,.435f);
                ArcaneUIFactory.Rect(draw.GetComponent<RectTransform>(),.07f,.245f,.93f,.335f);
                ArcaneUIFactory.Rect(undoMove.GetComponent<RectTransform>(),.07f,.145f,.93f,.235f);
                ArcaneUIFactory.Rect(endTurn.GetComponent<RectTransform>(),.07f,.02f,.93f,.135f);
            }
            endTurn.GetComponentInChildren<TMP_Text>().fontSizeMax=32;
            var cameraBox=ArcaneMainMenu.Box("CameraPreviewBox",sidebar,.07f,.76f,.93f,.98f,Color.black);cameraPreviewPanel=cameraBox.gameObject;
            var previewObject=new GameObject("MultiCardCameraPreview",typeof(RectTransform),typeof(RawImage));
            var cameraViewport=ArcaneMainMenu.Box("CameraViewport",cameraBox,.06f,.08f,.94f,.92f,Color.clear);
            previewObject.transform.SetParent(cameraViewport,false);
            var preview=previewObject.GetComponent<RawImage>();preview.raycastTarget=false;preview.enabled=false;
            ArcaneMainMenu.Rect(preview.rectTransform,0,0,1,1);
            var aspect=previewObject.AddComponent<AspectRatioFitter>();aspect.aspectMode=AspectRatioFitter.AspectMode.FitInParent;aspect.aspectRatio=16f/9f;
            if(ArcaneMobile.Enabled){ownBoard=ArcaneMobile.ScrollArea(ownBoard);enemyBoard=ArcaneMobile.ScrollArea(enemyBoard);hand=ArcaneMobile.ScrollArea(hand);}
            var cameraObject=new GameObject("MultiCardWebcam");cameraObject.transform.SetParent(transform,false);
            scanner=cameraObject.AddComponent<WebCamArucoManager>();scanner.ConfigureDisplay(preview);BindScanner();BuildPhysicalPanels();
            passPanel=Overlay("PassPanel","SIRA DİĞER OYUNCUDA",out passText);
            ArcaneMainMenu.Action("ReadyButton",passPanel.transform,"HAZIRIM • ELİMİ GÖSTER",.31f,.31f,.69f,.40f,ConfirmHandoff);
            leavePanel=Overlay("TableLeavePanel","ANA MENÜYE DÖN?",out var leaveText);
            leaveText.text="Devam eden maç sona erecek.";
            ArcaneMainMenu.Action("CancelTableLeaveButton",leavePanel.transform,"VAZGEÇ",.28f,.31f,.48f,.40f,()=>leavePanel.SetActive(false));
            ArcaneMainMenu.Action("ConfirmTableLeaveButton",leavePanel.transform,"ANA MENÜ",.52f,.31f,.72f,.40f,()=>SceneManager.LoadSceneAsync(ArcaneMainMenu.SceneName));
            feedback=canvas.gameObject.AddComponent<ArcaneUIFeedback>();BuildMenu();BuildTestToolbar();leavePanel.SetActive(false);
            if (ArcaneTestMode.Enabled || ArcaneTestMode.MultiCardDigital) StartDigitalMatch();
            else ResetDecks();
        }
        private HeroBar BuildHeroBar(string name,float right,bool mana)
        {
            var bar=new HeroBar();bar.Root=ArcaneMainMenu.Box(name,canvas,.02f,.865f,right,.92f,Color.clear);
            bar.Name=ArcaneMainMenu.Label("Name",bar.Root,"",0,0,.13f,1,16,ArcaneMainMenu.Gold,TextAnchor.MiddleLeft);
            var track=ArcaneMainMenu.Box("Portrait",bar.Root,.14f,.12f,.44f,.88f,new Color(.13f,.10f,.10f));
            bar.Fill=ArcaneMainMenu.Box("Fill",track,0,0,1,1,Color.white);
            bar.Health=ArcaneMainMenu.Label("Health",track,"",0,0,1,1,20,Color.white);
            bar.Info=ArcaneMainMenu.Label("Info",bar.Root,"",mana?.76f:.46f,0,mana?1:.75f,1,15,Color.white,mana?TextAnchor.MiddleRight:TextAnchor.MiddleLeft);
            bar.Crystals=new Image[mana?MultiCardRules.MaximumMana:0];
            for(int i=0;i<bar.Crystals.Length;i++)
            {
                var crystal=ArcaneMainMenu.Box("Fill",bar.Root,0,0,0,0,Color.white);
                crystal.anchorMin=crystal.anchorMax=new Vector2(.475f+i*.028f,.5f);crystal.sizeDelta=Vector2.one*(ArcaneMobile.Enabled?15:21);
                crystal.localEulerAngles=new Vector3(0,0,45);bar.Crystals[i]=crystal.GetComponent<Image>();
            }
            return bar;
        }
        private void ShowHero(HeroBar bar,int index)
        {
            var player=Match.GetPlayer(index);float ratio=Mathf.Clamp01((float)player.Health/player.MaxHealth);
            bar.Name.text="OYUNCU "+(index+1);bar.Health.text=player.Health.ToString();
            bar.Fill.anchorMax=new Vector2(ratio,1);
            bar.Fill.GetComponent<Image>().color=ratio>.5f?new Color(.20f,.50f,.32f):ratio>.25f?new Color(.70f,.48f,.14f):new Color(.72f,.20f,.17f);
            bar.Info.text="EL "+player.HandCount+"  •  DESTE "+player.DeckCount;
            for(int i=0;i<bar.Crystals.Length;i++)
            {
                bar.Crystals[i].gameObject.SetActive(i<player.MaxMana);
                bar.Crystals[i].color=i<player.Mana?new Color(.30f,.66f,.95f):new Color(.16f,.20f,.26f);
            }
        }
        /// <summary>Everything that is not needed during a normal turn lives here.</summary>
        private void BuildMenu()
        {
            var root=ArcaneMainMenu.Box("TableMenu",canvas,0,0,1,1,new Color(.025f,.03f,.065f,.99f));
            root.GetComponent<Image>().raycastTarget=true;menuPanel=root.gameObject;
            ArcaneMainMenu.Label("Title",root,"MENÜ",.20f,.82f,.80f,.94f,34,ArcaneMainMenu.Gold);
            Button Entry(string name,string label,int column,int row,UnityEngine.Events.UnityAction action)
            {
                float x=column==0?.17f:.51f,y=.56f-row*.125f;
                var button=ArcaneMainMenu.Action(name,root,label,x,y,x+.32f,y+.10f,()=>{menuPanel.SetActive(false);scanGate.Lock();action();});
                ArcaneUIFactory.Quiet(button);return button;
            }
            ArcaneMainMenu.Action("ResumeTableButton",root,"DEVAM ET",.17f,.69f,.83f,.80f,()=>{menuPanel.SetActive(false);scanGate.Lock();});
            Entry("RulesButton","KURALLAR",0,0,ShowRules);
            discardButton=Entry("DiscardButton","KULLANILMIŞ KARTLAR",0,1,ShowDiscard);
            Entry("CombatLogButton","SAVAŞ GÜNLÜĞÜ",0,2,()=>{combatLogOpen=true;RefreshDrawers();});
            handToggle=Entry("HandToggleButton","",0,3,()=>{handCollapsed=!handCollapsed;Refresh();});
            cameraToggle=Entry("CameraViewButton","",1,0,()=>previewOpen=!previewOpen);
            Entry("RetryCameraButton","KAMERAYI YENİDEN DENE",1,1,()=>scanner.RetryCamera());
            Entry("MatchFeedbackSettings","SES VE EFEKTLER",1,2,()=>ArcaneFeedbackOptions.Show(transform));
            newMatchButton=Entry("RestartTableButton","YENİ MAÇ",1,3,()=>{if(Digital)StartDigitalMatch();else Restart();});
            Entry("DeckSetupButton","DESTELERİ DEĞİŞTİR",0,4,RequestDeckReset);
            Entry("LeaveTableButton","ANA MENÜ",1,4,()=>leavePanel.SetActive(true));
            menuPanel.SetActive(false);
        }
        public void OpenMenu()
        {
            if(ModalOpen)return;feedback.Clear();scanGate.Lock();holdGate.Cancel();
            discardButton.interactable=newMatchButton.interactable=Match!=null;
            handToggle.interactable=Match!=null&&!Match.HiddenHands;
            handToggle.GetComponentInChildren<TMP_Text>().text=handCollapsed?"ELİ GÖSTER":"ELİ GİZLE";
            cameraToggle.interactable=!Digital;
            cameraToggle.GetComponentInChildren<TMP_Text>().text=previewOpen?"KAMERA GÖRÜNTÜSÜNÜ GİZLE":"KAMERA GÖRÜNTÜSÜNÜ GÖSTER";
            menuPanel.transform.SetAsLastSibling();menuPanel.SetActive(true);
        }
        private void LateUpdate()
        {
            if(prompt==null)return;
            cameraPreviewPanel.SetActive(!Digital&&!handoff&&(previewOpen||Match==null));
            prompt.text=PromptText();if(Match==null)return;
            prompt.color=Time.unscaledTime<noticeUntil&&!holdGate.Active&&!Match.IsOver?new Color(1,.68f,.45f):Color.white;
        }
        private void Notice(string message,float seconds=2.5f){notice=message;noticeUntil=Time.unscaledTime+seconds;}
        /// <summary>The single instruction on the table: what should the current player do right now?</summary>
        private string PromptText()
        {
            if(Match==null||handoff)return "";
            if(Match.IsOver)return Match.PhysicalMode?Match.Status+"\n"+playtest.Summary:Match.Status;
            if(AITurn)return "Rakip oynuyor…";
            if(holdGate.Active)return selectedAttacker>=0?"KAHRAMANA SALDIRI · tut ya da rakip kartı göster":"KART OYNANIYOR · tutmaya devam et";
            if(Time.unscaledTime<noticeUntil)return notice;
            var own=Match.GetPlayer(Match.CurrentPlayer);
            if(Match.PhysicalMode)
            {
                if(scanner.LastError.Length>0)return "Kamera kesildi, yeniden açılıyor…";
                if(!scanner.IsCameraRunning)return "Kamera bekleniyor…";
                if(severalCards)return "Aynı anda tek kart göster";
            }
            if(Match.PendingDrawCount>0)return "Destenden "+Match.PendingDrawCount+" kart çek, tek tek okut";
            if(selectedAttacker>=0&&selectedAttacker<own.Board.Count)
            {
                if(!own.Board[selectedAttacker].Ready)return "Bu kart bu tur saldıramaz";
                bool taunt=Match.HasTaunt(1-Match.CurrentPlayer);
                if(Match.PhysicalMode)return taunt?"KALKAN'lı rakip kartı göster":"Rakip kartı göster ya da kahramana saldır";
                return taunt?"KALKAN'lı rakip kartı seç":"Saldıracağın hedefi seç";
            }
            var card=ChosenCard;
            if(card!=null)
            {
                if(own.Board.Count>=MultiCardMatch.BoardLimit)return "Masan dolu";
                if(MultiCardMatch.CostOf(card)>own.Mana)return "Manan yetmiyor · "+MultiCardMatch.CostOf(card)+" gerekli";
                return Match.PhysicalMode?"Oynamak için tekrar göster ve tut":"Oynamak için KARTI OYNA";
            }
            if(!Match.PhysicalMode)return "Kart oyna ya da saldır";
            if(scanGate.WaitingForClear&&scanner.DetectedMarkerID>=0)return "Kartı kameradan kaldır";
            if(Match.LastTurnDraw&&!Match.CanUndo)return "Destenden 1 kart çek · oynamak için kartını göster ve tut";
            return "Kartını göster ve tut";
        }
        private CardData ChosenCard
        {
            get
            {
                var own=Match.GetPlayer(Match.CurrentPlayer);
                return selectedHand>=0&&selectedHand<own.Hand.Count?own.Hand[selectedHand]:Match.FindHiddenCard(selectedHiddenID);
            }
        }
        private void ShowCardDetail(CardData card,int health)
        {
            Clear(cardDetail);if(card==null)return;
            var art=ArcaneMainMenu.Box("Portrait",cardDetail,0,.44f,1,1,Color.white).GetComponent<Image>();
            art.sprite=Portrait(card);art.type=Image.Type.Simple;art.preserveAspect=true;art.enabled=art.sprite!=null;
            var ability=CardAbilities.Of(card);
            ArcaneMainMenu.Label("Name",cardDetail,CardAbilities.FormatCardName(card.cardName),0,.345f,1,.44f,18,Color.white);
            ArcaneMainMenu.Label("Cost",cardDetail,MultiCardMatch.CostOf(card)+" MANA  •  "+card.attackPower+" ATK  •  "+health+" CAN",0,.25f,1,.34f,15,ArcaneMainMenu.Gold);
            ArcaneMainMenu.Label("Ability",cardDetail,CardAbilities.Label(ability),0,.15f,1,.25f,16,CardAbilities.BadgeColor(ability));
            ArcaneMainMenu.Label("AbilityHint",cardDetail,CardAbilities.TableHint(ability),0,0,1,.15f,14,Color.white);
        }
        /// <summary>With hidden hands the boards take over the space an on-screen hand would need.</summary>
        private void ApplyLayout()
        {
            bool playing=Match!=null,showHand=playing&&!Match.HiddenHands&&!handCollapsed;
            foreach(var node in new[]{enemyBar.Root,ownBar.Root,enemyFrame,ownFrame,promptBox,cardDetail})node.gameObject.SetActive(playing);
            handFrame.gameObject.SetActive(showHand);
            draw.gameObject.SetActive(playing);undoMove.gameObject.SetActive(playing);endTurn.gameObject.SetActive(playing);
            float right=ArcaneMobile.Enabled?.70f:.80f;
            void Row(RectTransform rect,float y0,float y1)=>ArcaneUIFactory.Rect(rect,.02f,y0,right,y1);
            Row(enemyFrame,showHand?.625f:.55f,.855f);
            Row(promptBox,showHand?.545f:.455f,showHand?.615f:.54f);
            Row(ownFrame,showHand?.305f:.13f,showHand?.535f:.445f);
            Row(ownBar.Root,showHand?.24f:.05f,showHand?.295f:.115f);
        }
        private GameObject Overlay(string name,string title,out TMP_Text description)
        {
            var overlay=ArcaneMainMenu.Box(name,canvas,0,0,1,1,new Color(.025f,.03f,.065f,.99f));overlay.GetComponent<Image>().raycastTarget=true;
            ArcaneMainMenu.Label("Title",overlay,title,.15f,.60f,.85f,.73f,35,ArcaneMainMenu.Gold);
            description=ArcaneMainMenu.Label("Description",overlay,"",.18f,.45f,.82f,.59f,22,Color.white);return overlay.gameObject;
        }
        private void BuildPhysicalPanels()
        {
            setupPanel=ArcaneMainMenu.Box("PhysicalDeckSetup",canvas,.025f,.11f,ArcaneMobile.Enabled?.695f:.79f,.915f,ArcaneMainMenu.Panel).gameObject;
            var root=setupPanel.transform;
            setupHeading=ArcaneMainMenu.Label("SetupHeading",root,"DESTE KAYDI",.055f,.82f,.46f,.96f,30,ArcaneMainMenu.Gold);
            handModeButton=ArcaneMainMenu.Action("HandModeButton",root,"",.47f,.84f,.75f,.94f,()=>{HiddenHandsPreferred=!HiddenHandsPreferred;Refresh();});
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
        }
        private static string CardNames(IReadOnlyList<CardData> cards,int offset,int count)
        {return string.Join("\n",cards.Skip(offset).Take(count).Select((c,i)=>(offset+i+1)+". "+c.cardName));}
        private void RefreshRegistration()
        {
            setupPanel.SetActive(!handoff);ApplyLayout();
            setupHeading.text="OYUNCU "+(deckRegistry.CurrentPlayer+1)+" · DESTE";
            handModeButton.GetComponentInChildren<TMP_Text>().text=HiddenHandsPreferred?"EL: SENDE · HIZLI":"EL: EKRANDA · OKUTMALI";
            setupCount.text=deckRegistry.Count+" / "+PhysicalDeckRegistry.DeckSize;
            var cards=deckRegistry.GetDeck(deckRegistry.CurrentPlayer);
            setupLeft.text=cards.Count==0?"Henüz kart kaydedilmedi.":DeckNames(cards,0,10);setupRight.text=DeckNames(cards,10,10);setupMessage.text=bulkMessage;
            double average=cards.Count==0?0:cards.Average(c=>MultiCardMatch.CostOf(c));int cheap=cards.Count(c=>MultiCardMatch.CostOf(c)<=MultiCardRules.StartingMana);
            setupHelp.text="Kartları birlikte göster veya kamerayı masada gezdir. Aynı kart iki desteye eklenemez.\nKayıttan sonra fiziksel olarak karıştır.\nMana ortalaması: "+average.ToString("F1")+" · "+MultiCardRules.StartingMana+" ve altı: "+cheap+" kart. Ucuz ve pahalı kartları karıştır.";
            confirmDeck.interactable=deckRegistry.CanConfirm&&!handoff;undoDeck.interactable=cards.Count>0&&!handoff;
            if(loadSavedDecksButton!=null)loadSavedDecksButton.interactable=ArcaneDeckStorage.HasSavedDecks&&!handoff;
            turnInfo.text="DESTE KAYDI";play.gameObject.SetActive(false);
            Clear(hand);Clear(ownBoard);Clear(enemyBoard);ownViews.Clear();enemyViews.Clear();
        }
        private static string DeckNames(IReadOnlyList<CardData> cards,int offset,int count)
        {return string.Join("\n",cards.Skip(offset).Take(count).Select((c,i)=>(offset+i+1)+". "+c.cardName+" · "+MultiCardMatch.CostOf(c)+" MANA"));}
        private void BuildRulesPanel()
        {
            rulesPanel=ArcaneMainMenu.Box("MultiCardRules",canvas,0,0,1,1,new Color(.025f,.03f,.065f,.99f)).gameObject;rulesPanel.GetComponent<Image>().raycastTarget=true;rulesPanel.GetComponent<Image>().sprite=null;rulesPanel.GetComponent<Image>().color=new Color(.025f,.02f,.018f,1);
            ArcaneMainMenu.Box("RulesFrame",rulesPanel.transform,.04f,.035f,.96f,.965f,ArcaneMainMenu.Panel);
            ArcaneMainMenu.Label("Title",rulesPanel.transform,"FİZİKSEL MASA KURALLARI",.10f,.83f,.90f,.95f,32,ArcaneMainMenu.Gold);
            string first="SIRANDA\n1. Destenden 1 kart çek.\n2. Kart oyna, saldır; istediğin sırayla.\n3. TURU BİTİR"+(ArcaneMobile.Enabled?"":" (T tuşu)")+".\n\nKAMERAYLA OYNA\nKartını göster: seçilir, manası görünür.\nTutmaya devam et: oynanır.\nMasadaki hazır kartını göster, sonra rakip kartı göster: saldırır.\nHazır kartını tutmaya devam et: kahramana saldırır.\nYanlış okunursa GERİ AL"+(ArcaneMobile.Enabled?"":" (Z tuşu)")+".\n\nKAZANMA\nRakip kahramanın "+MultiCardRules.HeroHealth+" canını bitir.";
            string second="SAVAŞ\nKarttaki HP ve ATK aynen geçerlidir.\nYeni oynanan kart sonraki tur saldırır.\nHer kart turda bir kez saldırır.\nİki kart aynı anda hasar verir.\nÖleni kullanılmış yığınına ayır.\n\nMANA\nİlk oyuncu "+MultiCardRules.StartingMana+", ikinci "+MultiCardRules.SecondStartingMana+" ile başlar.\nHer turunda +1; en fazla "+MultiCardRules.MaximumMana+".\nEk çekim: turda bir kez, 1 mana.\n\nDESTE VE EL\n20 kartlık deste; "+MultiCardRules.FirstOpeningCards+" kartla başla.\nElde en fazla "+CardHand.MaxCards+", masada "+MultiCardMatch.BoardLimit+" kart.\nDeste bitince her çekişte artan hasar: "+MultiCardRules.FatigueStep+", "+(MultiCardRules.FatigueStep*2)+", "+(MultiCardRules.FatigueStep*3)+"…";
            string third="YETENEKLER\n\n"+string.Join("\n\n",new[]{CardAbility.Taunt,CardAbility.Charge,CardAbility.Shield,CardAbility.Venom,CardAbility.Lifesteal}.Select(a=>CardAbilities.Label(a)+"\n"+CardAbilities.TableHint(a)))+"\n\nMana ve yetenek kartta basılı değil: başvuru listesini yanında tut veya kartı kameraya göster.";
            ArcaneMainMenu.Label("PrintedStatsRules",rulesPanel.transform,first,.075f,.18f,.355f,.82f,17,Color.white,TextAnchor.UpperLeft);
            ArcaneMainMenu.Label("ManaDrawRules",rulesPanel.transform,second,.375f,.18f,.655f,.82f,17,Color.white,TextAnchor.UpperLeft);
            ArcaneMainMenu.Label("AbilityRules",rulesPanel.transform,third,.675f,.18f,.93f,.82f,17,Color.white,TextAnchor.UpperLeft);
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
            ClearSelection();handoff=false;scanGate.Lock();
            passPanel.SetActive(false);discardPanel.SetActive(false);deckResetPanel.SetActive(false);rulesPanel.SetActive(false);Refresh();
        }
        public void Restart()
        {
            if(deckRegistry==null||!deckRegistry.IsComplete){ResetDecks();return;}
            if(feedback!=null)feedback.Clear();
            resultSoundPlayed=false;Match=MultiCardMatch.CreatePhysical(deckRegistry.GetDeck(0),deckRegistry.GetDeck(1),HiddenHandsPreferred);playtest.Begin(Time.realtimeSinceStartup);
            ClearSelection();scanGate.Lock();handoff=true;setupPanel.SetActive(false);discardPanel.SetActive(false);
            passText.text="Tüm kartları kendi destelerinize geri alın ve karıştırın.\n"+OpeningInstruction;
            passPanel.SetActive(true);Refresh();
        }
        private string OpeningInstruction=>Match.HiddenHands?"Her oyuncu kendi destesinden "+MultiCardRules.FirstOpeningCards+" kart çeksin; okutmaya gerek yok.\nOyuncu 1 başlar ve ilk turunda kart çekmez.":"Oyuncu 1, destenden "+MultiCardRules.FirstOpeningCards+" kart çek; hazır olduğunda tek tek okut.";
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
            bool drawn=Match.ExtraDraw();if(drawn){ClearSelection();scanGate.Lock();}Refresh();
            if(drawn&&Match.HiddenHands)Notice("Ek çekim: destenden 1 kart daha çek",4);
        }
        public void SelectHand(int index)
        {
            if(!CanInteract||!Match.CanAct)return;
            ClearSelection();selectedHand=index;Refresh();
        }
        public void PlaySelected()
        {
            if(!CanInteract)return;
            bool played=Match.HiddenHands?Match.PlayHidden(selectedHiddenID):Match.Play(selectedHand);
            if(played){ClearSelection();scanGate.Lock();AddCombatLog("Oyuncu "+(Match.CurrentPlayer+1)+": "+Match.Status);}Refresh();
            if(played&&ownViews.TryGetValue(Match.GetPlayer(Match.CurrentPlayer).Board.Count-1,out var view)){feedback.Played(ArcaneUIFeedback.Center(view));feedback.CardPop(view);}
        }
        public void SelectAttacker(int index)
        {
            if(!CanInteract||!Match.CanAct)return;
            ClearSelection();selectedAttacker=index;Refresh();
        }
        public void AttackTarget(int index)
        {
            if(!CanInteract)return;
            var own=Match.GetPlayer(Match.CurrentPlayer);var enemy=Match.GetPlayer(1-Match.CurrentPlayer);
            // Snapshot the visible actors before the rules remove lethal units / rebuild the UI.
            var attacker=selectedAttacker>=0&&selectedAttacker<own.Board.Count?own.Board[selectedAttacker]:null;
            var target=index>=0&&index<enemy.Board.Count?enemy.Board[index]:null;
            Vector3 from=ownViews.TryGetValue(selectedAttacker,out var sourceView)?ArcaneUIFeedback.Center(sourceView):ArcaneUIFeedback.Center(ownBoard);
            Vector3 to=index<0?ArcaneUIFeedback.Center(enemyBar.Root):enemyViews.TryGetValue(index,out var targetView)?ArcaneUIFeedback.Center(targetView):ArcaneUIFeedback.Center(enemyBoard);
            int attackerSlot=selectedAttacker;
            int oldAttackerHP=attacker!=null?attacker.Health:0,oldTargetHP=target!=null?target.Health:enemy.Health;
            bool accepted=Match.Attack(selectedAttacker,index);
            if(accepted){ClearSelection();scanGate.Lock();}Refresh();
            if(!accepted)return;
            var outcome = Match.LastAttack;
            RectTransform defenderMotion=index<0?enemyBar.Root:target!=null&&target.Health>0&&enemyViews.TryGetValue(index,out var defender)?defender:null;
            feedback.Strike(from,to,defenderMotion);
            if (outcome != null && outcome.TargetShieldBroken) feedback.ShieldBreak(to);
            else feedback.Damage(oldTargetHP-Mathf.Max(0,target!=null?target.Health:enemy.Health),to,target!=null?CardAbilities.FormatCardName(target.Card.cardName):"RAKİP KAHRAMAN");
            if (outcome != null && outcome.VenomToTarget > 0) feedback.Venom(outcome.VenomToTarget, to);
            if (outcome != null && outcome.TargetDied) feedback.DeathBurst(to);
            if (outcome != null && outcome.AttackerHealed > 0) feedback.Heal(outcome.AttackerHealed, ArcaneUIFeedback.Center(ownBar.Root));
            if(target!=null){
                feedback.Strike(to,from,attacker.Health>0&&ownViews.TryGetValue(attackerSlot,out var survivor)?survivor:null);
                if (outcome != null && outcome.AttackerShieldBroken) feedback.ShieldBreak(from);
                else feedback.Damage(oldAttackerHP-Mathf.Max(0,attacker.Health),from,CardAbilities.FormatCardName(attacker.Card.cardName));
                if (outcome != null && outcome.VenomToAttacker > 0) feedback.Venom(outcome.VenomToAttacker, from);
                if (outcome != null && outcome.AttackerDied) feedback.DeathBurst(from);
            }
            if (outcome != null) AddCombatLog($"{outcome.AttackerName} → {outcome.TargetName} ({outcome.DamageToTarget} hasar)");
        }
        public void UndoMove()
        {
            if(!CanInteract||AITurn||!Match.Undo())return;
            feedback.Clear();ClearSelection();scanGate.Lock();playtest.Undos++;Notice(Match.Status);AddCombatLog("Son hamle geri alındı.");
            Refresh();feedback.Popup("GERİ ALINDI",ArcaneUIFeedback.Center(ownBoard),ArcaneMainMenu.Gold);
        }
        public void EndTurn()
        {
            if(!CanInteract||!Match.EndTurn())return;
            feedback.Clear();ClearSelection();scanGate.Lock();
            bool skip = ArcaneTestMode.SkipHandoff || ArcaneTestMode.VsAI || Match.HiddenHands || !Match.PhysicalMode && ArcaneTestMode.Enabled;
            handoff=!Match.IsOver && !skip;Refresh();
            if (handoff)
            {
                passText.text="Ekranı Oyuncu "+(Match.CurrentPlayer+1)+"'e devret.\nDestenden 1 kart çek; hazır olduğunda okut.";passPanel.SetActive(true);
            }
            else if(Match.HiddenHands&&!Match.IsOver)
            {
                // Nothing secret is on screen, so the turn passes without a hand-over step.
                if(!Match.LastTurnDraw)Notice(Match.Status,4);ArcaneUIAudio.Play(ArcaneUIAudio.Cue.Turn);
                feedback.Popup("SIRA: OYUNCU "+(Match.CurrentPlayer+1),ArcaneUIFeedback.Center(ownBoard),ArcaneMainMenu.Gold);
            }
        }
        public void ConfirmHandoff(){if(handoff)ArcaneUIAudio.Play(ArcaneUIAudio.Cue.Turn);handoff=false;scanGate.Lock();passPanel.SetActive(false);Refresh();}
        public void Refresh()
        {
            bool starting=Match!=null&&Match.HiddenHands;
            passPanel.transform.Find("Title").GetComponent<TMP_Text>().text=starting?"MAÇ BAŞLIYOR":"SIRA DİĞER OYUNCUDA";
            passPanel.transform.Find("ReadyButton").GetComponentInChildren<TMP_Text>(true).text=starting?"BAŞLA":Match==null?"HAZIRIM":"HAZIRIM • ELİMİ GÖSTER";
            if(Match==null){RefreshRegistration();return;}
            if(Match.IsOver&&!resultSoundPlayed){resultSoundPlayed=true;ArcaneUIAudio.Play(ArcaneUIAudio.Cue.Win);ArcaneHaptics.Impact();if(Match.PhysicalMode)playtest.Finish(Match,Time.realtimeSinceStartup);}
            setupPanel.SetActive(false);ApplyLayout();
            if(Match.IsOver)ClearSelection();
            var own=Match.GetPlayer(Match.CurrentPlayer);var enemy=Match.GetPlayer(1-Match.CurrentPlayer);
            ShowHero(ownBar,Match.CurrentPlayer);ShowHero(enemyBar,1-Match.CurrentPlayer);
            turnInfo.text=Match.IsOver?"MAÇ BİTTİ":Match.OpeningHands?$"OYUNCU {Match.CurrentPlayer+1}  •  BAŞLANGIÇ ELİ":$"OYUNCU {Match.CurrentPlayer+1}  •  TUR {Match.Turn}";
            var attackerUnit=selectedAttacker>=0&&selectedAttacker<own.Board.Count?own.Board[selectedAttacker]:null;
            if(attackerUnit!=null)ShowCardDetail(attackerUnit.Card,attackerUnit.Health);
            else{var chosen=handoff?null:ChosenCard;ShowCardDetail(chosen,chosen!=null?chosen.health:0);}
            Clear(hand);Clear(ownBoard);Clear(enemyBoard);ownViews.Clear();enemyViews.Clear();
            if(!handoff&&!AITurn)for(int i=0;i<own.Hand.Count;i++)
            {
                int slot=i;var c=own.Hand[i];var view=CardButton("HandCard_"+i,hand,c,i,ArcaneMobile.Enabled?own.Hand.Count:Mathf.Max(6,own.Hand.Count),MultiCardMatch.HealthOf(c),MultiCardMatch.AttackOf(c),selectedHand==i,()=>SelectHand(slot),true,CardAbilities.Of(c));
                view.interactable=CanInteract&&Match.CanAct;
                ArcaneUIHighlight.Show(view.gameObject,selectedHand==i?ArcaneUIHighlight.Kind.Selected:Match.CanPlay(i)&&!Match.IsOver?ArcaneUIHighlight.Kind.Playable:ArcaneUIHighlight.Kind.None);
            }
            for(int i=0;i<own.Board.Count;i++)
            {
                int slot=i;var u=own.Board[i];var view=CardButton("OwnUnit_"+i,ownBoard,u.Card,i,ArcaneMobile.Enabled?own.Board.Count:7,u.Health,u.Attack,selectedAttacker==i,()=>SelectAttacker(slot),false,Shown(u));
                if(!u.Ready&&!handoff)view.gameObject.AddComponent<CanvasGroup>().alpha=.55f;
                ownViews[i]=view.GetComponent<RectTransform>();view.interactable=CanInteract&&!AITurn&&Match.CanAct;
                ArcaneUIHighlight.Show(view.gameObject,handoff||!Match.CanAct?ArcaneUIHighlight.Kind.None:selectedAttacker==i?ArcaneUIHighlight.Kind.Selected:u.Ready?ArcaneUIHighlight.Kind.Ready:ArcaneUIHighlight.Kind.None);
            }
            for(int i=0;i<enemy.Board.Count;i++)
            {
                int slot=i;var u=enemy.Board[i];var view=CardButton("EnemyUnit_"+i,enemyBoard,u.Card,i,ArcaneMobile.Enabled?enemy.Board.Count:7,u.Health,u.Attack,false,()=>AttackTarget(slot),false,Shown(u));
                enemyViews[i]=view.GetComponent<RectTransform>();bool target=!AITurn&&CanAttackTarget&&Match.CanAttackUnit(selectedAttacker,i);view.interactable=target;
                ArcaneUIHighlight.Show(view.gameObject,target?ArcaneUIHighlight.Kind.Target:ArcaneUIHighlight.Kind.None);
            }
            play.interactable=CanInteract&&!AITurn&&(Match.HiddenHands?Match.CanPlayHidden(selectedHiddenID):Match.CanPlay(selectedHand));
            play.gameObject.SetActive(play.interactable);
            undoMove.interactable=CanInteract&&!AITurn&&Match.CanUndo;
            draw.interactable=CanInteract&&!AITurn&&Match.CanExtraDraw;endTurn.interactable=CanInteract&&!AITurn&&Match.CanAct;
            enemyHero.gameObject.SetActive(!AITurn&&CanAttackTarget&&Match.CanAttackHero(selectedAttacker));
            ArcaneUIHighlight.Show(enemyHero.gameObject,ArcaneUIHighlight.Kind.Target);
        }
        private static CardAbility Shown(MultiCardMatch.Unit unit)=>unit.Ability==CardAbility.Shield&&!unit.HasShield?CardAbility.None:unit.Ability;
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
            if(candidates.Length>free){feedback.Popup("DESTEDE YER YOK",ArcaneUIFeedback.Center(setupCount.transform),new Color(1,.55f,.4f));bulkMessage="Fazla kart görünüyor: "+free+" yer kaldı. Fazla kartları çıkarıp kalanları tekrar göster.";Refresh();return 0;}
            int added=0;
            foreach(int id in candidates)if(deckRegistry.Register(id))added++;
            if(ready.Any(id=>otherIDs.Contains(id))){bulkMessage="Diğer oyuncunun kartları eklenmedi. Kendi desteni göster.";feedback.Popup("KART DİĞER OYUNCUNUN",ArcaneUIFeedback.Center(setupCount.transform),new Color(1,.55f,.4f));}
            else if(added>0)bulkMessage=added+" yeni kart eklendi · "+deckRegistry.Count+" / 20"+(deckRegistry.CanConfirm?" · DESTENİ KAYDET.":" · Diğer kartları göster.");
            else if(bulkGate.WaitingForClear)bulkMessage="Önce kamera alanını boşalt.";
            else if(ready.Count>0)bulkMessage=deckRegistry.CanConfirm?"20 kart hazır · DESTENİ KAYDET.":"Görünen kartlar zaten kayıtlı. Diğer kartları göster.";
            if(added>0)ArcaneUIAudio.Play(ArcaneUIAudio.Cue.Scan);
            if(added>0||ready.Count>0||armed)Refresh();
            return added;
        }
        private void CameraDetected(int id,Vector2 position)
        {
            if(Match==null)return;
            float now=Time.unscaledTime;
            if(holdGate.Active&&CanScan)
            {
                if(holdGate.Observe(id,now))CommitHold();
                return;
            }
            if(!scanGate.Observe(id,now,CanScan))return;
            bool drawing=Match.PendingDrawCount>0;
            if(!SelectPhysicalCard(id)){playtest.Rejected++;return;}
            playtest.Scans++;ArcaneUIAudio.Play(ArcaneUIAudio.Cue.Scan);
            if(drawing)return;
            if(play.interactable)holdGate.Begin(id,now,PlayHoldSeconds);
            else if(selectedAttacker>=0&&Match.CanAttackHero(selectedAttacker))holdGate.Begin(id,now,HeroHoldSeconds);
        }
        /// <summary>The selected card stayed in front of the camera: play it, or strike the hero with it.</summary>
        private void CommitHold()
        {
            if(selectedAttacker>=0)AttackTarget(-1);else PlaySelected();
            
        }
        private void UpdateHold()
        {
            holdGate.Tick(Time.unscaledTime);
            holdBar.gameObject.SetActive(holdGate.Active);
            if(!holdGate.Active)return;
            holdFill.anchorMax=new Vector2(Mathf.Clamp01(holdGate.Progress),1);
        }
        private void CameraLost(int id){scanGate.Lost();}
        private void CameraFrame(int count)
        {
            if(Match==null)return;
            if(!CanScan){scanGate.Lock();return;}
            scanGate.Frame(count,Time.unscaledTime);
            severalCards=count>1;
        }
        /// <summary>Selects an owned hand card or board attacker; scanning never spends mana or attacks.</summary>
        public bool SelectPhysicalCard(int id)
        {
            if(!CanScan||id<0||id>49)return false;
            if(Match==null)
            {
                bool registered=deckRegistry.Register(id);bulkMessage=deckRegistry.Status;Refresh();return registered;
            }
            if(Match.PendingDrawCount>0)
            {
                int before=Match.CurrentPlayer;bool accepted=Match.AcceptPhysicalDraw(id);
                if(!accepted)Notice(Match.Status);
                if(accepted)
                {
                    ClearSelection();scanGate.Lock();
                    if(Match.CurrentPlayer!=before)
                    {
                        feedback.Clear();handoff=true;passText.text=Match.OpeningHands?"Ekranı Oyuncu 2'ye devret.\nDestenden "+MultiCardRules.SecondOpeningCards+" kart çek ve tek tek okut.":"Başlangıç elleri hazır. Ekranı Oyuncu 1'e devret.\nİlk tur başlayacak.";passPanel.SetActive(true);
                    }
                }
                Refresh();return accepted;
            }
            var own=Match.GetPlayer(Match.CurrentPlayer);var enemy=Match.GetPlayer(1-Match.CurrentPlayer);
            for(int i=0;i<enemy.Board.Count;i++)if(enemy.Board[i].Card.cardID==id)
            {
                if(!CanAttackTarget){Refuse("Önce saldıracak kendi kartını göster.");return false;}
                if(!Match.CanAttackUnit(selectedAttacker,i)){Refuse("Önce KALKAN yetenekli rakip karta saldırmalısın.");return false;}
                AttackTarget(i);return true;
            }
            if(Match.FindHiddenCard(id)!=null)
            {
                ClearSelection();selectedHiddenID=id;Refresh();
                return true;
            }
            for(int i=0;i<own.Hand.Count;i++)if(own.Hand[i].cardID==id)
            {
                SelectHand(i);return true;
            }
            for(int i=0;i<own.Board.Count;i++)if(own.Board[i].Card.cardID==id&&own.Board[i].Ready)
            {
                SelectAttacker(i);return true;
            }
            if(own.Board.Any(u=>u.Card.cardID==id)){Refuse("Bu kart bu tur saldıramaz.");return false;}
            Refuse("Kart sıradaki oyuncunun elinde veya masasında değil.");return false;
        }
        private void Refuse(string message)
        {
            Notice(message);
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
            testToolbar.AddComponent<ArcanePanelTransition>();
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
            combatLogPanel.AddComponent<ArcanePanelTransition>();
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
            ClearSelection();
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
            Match = MultiCardMatch.CreatePhysical(p1, p2, HiddenHandsPreferred);
            playtest.Begin(Time.realtimeSinceStartup);
            ClearSelection();
            scanGate.Lock();
            handoff = true;
            setupPanel.SetActive(false);
            discardPanel.SetActive(false);
            passText.text = "Kayıtlı desteler yüklendi. Fiziksel olarak karıştırın.\n" + OpeningInstruction;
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
            if(scanner==null)return;
            UpdateHold();UpdateShortcuts();
            scanner.BulkRegistrationMode=Match==null&&CanScan;
            if(!CanScan){scanGate.Lock();bulkGate.Reset();return;}
            if(!scanner.IsCameraRunning||scanner.LastError.Length>0)
            {
                bulkGate.Reset();scanGate.Lock();
                if(Match==null)setupMessage.text=string.IsNullOrEmpty(scanner.LastError)?"Kamera bekleniyor…":scanner.LastError;
                return;
            }
            if(scanner.LastAnalysisTime<0||Time.unscaledTime-scanner.LastAnalysisTime>scanner.VisibilityTimeout){bulkGate.Reset();scanGate.Lock();}
            if(Match==null)setupMessage.text=bulkMessage;
        }
        /// <summary>Keyboard shortcuts for a player whose hands are full of cards.</summary>
        private void UpdateShortcuts()
        {
#if ENABLE_INPUT_SYSTEM
            var keys=Keyboard.current;
            if(keys==null||AITurn||!CanInteract)return;
            if(keys.tKey.wasPressedThisFrame&&Match.CanAct)EndTurn();
            else if(keys.zKey.wasPressedThisFrame)UndoMove();
#endif
        }
        private Button CardButton(string name,Transform parent,CardData card,int index,int slots,int hp,int atk,bool selected,UnityEngine.Events.UnityAction action,bool isHand,CardAbility ability)
        {
            float width=.97f/slots,x=.015f+index*width;
            var button=ArcaneMainMenu.Action(name,parent,"",x,.045f,x+width-.008f,.955f,action);
            TrioHover.Bind(button.gameObject,()=>{if(selectedAttacker<0&&ChosenCard==null)ShowCardDetail(card,hp);});
            if(ArcaneMobile.Enabled)ArcaneMobile.CardPosition(parent,button.GetComponent<RectTransform>(),index,slots);
            button.GetComponent<Image>().color=selected?new Color(1f,.88f,.62f):Color.white;
            var rect=button.transform;var art=ArcaneMainMenu.Box("Portrait",rect,.06f,.42f,.94f,.95f,Color.white).GetComponent<Image>();
            art.sprite=Portrait(card);art.type=Image.Type.Simple;art.preserveAspect=true;art.enabled=art.sprite!=null;
            ArcaneMainMenu.Label("Name",rect,CardAbilities.FormatCardName(card.cardName),.05f,.30f,.95f,.42f,15,Color.white);
            if(ability!=CardAbility.None)ArcaneMainMenu.Label("Ability",rect,CardAbilities.Label(ability),.05f,.21f,.95f,.31f,13,Color.Lerp(CardAbilities.BadgeColor(ability),Color.white,.25f));
            ArcaneMainMenu.Label("Attack",rect,"<size=60%>ATK</size> "+atk,.09f,.05f,.50f,.21f,19,ArcaneMainMenu.Gold,TextAnchor.MiddleLeft);
            ArcaneMainMenu.Label("Health",rect,"<size=60%>CAN</size> "+hp,.50f,.05f,.91f,.21f,19,hp<card.health?new Color(1,.45f,.38f):new Color(.60f,.90f,.66f),TextAnchor.MiddleRight);
            if(isHand)
            {
                var cost=ArcaneMainMenu.Box("Cost",rect,0,.78f,.26f,1,blue);ArcaneMainMenu.Label("Value",cost,MultiCardMatch.CostOf(card).ToString(),0,0,1,1,17,Color.white);
            }
            return button;
        }
        private Sprite Portrait(CardData card)
        {
            if(card.cardIcon==null)return null;
            if(portraits.TryGetValue(card.cardID,out var result))return result;
            var r=card.cardIcon.rect;result=Sprite.Create(card.cardIcon.texture,new Rect(r.x+r.width*.08f,r.y+r.height*.42f,r.width*.84f,r.height*.46f),new Vector2(.5f,.5f));portraits.Add(card.cardID,result);return result;
        }
        private static void Clear(Transform root)
        {
            for(int i=root.childCount-1;i>=0;i--){var go=root.GetChild(i).gameObject;go.SetActive(false);if(Application.isPlaying)Destroy(go);else DestroyImmediate(go);}
        }
        private void OnDestroy(){OnDisable();foreach(var sprite in portraits.Values){if(Application.isPlaying)Destroy(sprite);else DestroyImmediate(sprite);}}
    }
}
