using CardGame.Core;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace CardGame.UI
{
    /// <summary>Inspector-wired menu. Its visual modules are reusable prefabs.</summary>
    public sealed class ArcaneMainMenu : MonoBehaviour
    {
        public const string SceneName="MainMenu",DuelSceneName="SampleScene";
        public const string VolumeKey="ArcaneDuel.Volume",FullscreenKey="ArcaneDuel.Fullscreen",QualityKey="ArcaneDuel.Quality";
        [SerializeField] private GameObject modes,settings;
        [SerializeField] private Slider volume;
        [SerializeField] private Toggle fullscreen;
        [SerializeField] private TMP_Dropdown quality;
        [SerializeField] private TMP_Text volumeValue,settingsStatus;
        [SerializeField] private Button modesButton,settingsButton,quitButton,localButton,multiButton,backButton,saveButton;
        private bool loading;
        private GameObject developer;
        public static readonly Color Ink=ArcaneUIFactory.Ink,Panel=new Color(.08f,.065f,.055f),Gold=ArcaneUIFactory.Gold;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void ApplySavedSettings()
        {
            AudioListener.volume=Mathf.Clamp01(PlayerPrefs.GetFloat(VolumeKey,1));
            if(PlayerPrefs.HasKey(FullscreenKey))Screen.fullScreen=PlayerPrefs.GetInt(FullscreenKey)!=0;
            if(PlayerPrefs.HasKey(QualityKey))QualitySettings.SetQualityLevel(Mathf.Clamp(PlayerPrefs.GetInt(QualityKey),0,QualitySettings.names.Length-1));
        }
        private void Awake()
        {
            modesButton.onClick.AddListener(ShowModes);settingsButton.onClick.AddListener(ShowSettings);quitButton.onClick.AddListener(Quit);
            localButton.onClick.AddListener(PlayLocal);multiButton.onClick.AddListener(()=>{ArcaneTestMode.ResetForPhysicalPlay();Load(MultiCardTable.SceneName);});
            backButton.onClick.AddListener(ShowModes);saveButton.onClick.AddListener(SaveSettings);
            volume.onValueChanged.AddListener(value=>{volumeValue.text=Mathf.RoundToInt(value*100)+"%";AudioListener.volume=value;});
            PolishVolumeSlider();BindPhoneLobby();
            var leftRoot = modesButton.transform.parent;
            modesButton.GetComponentInChildren<TMP_Text>(true).text = "OYNA";
            settingsButton.GetComponentInChildren<TMP_Text>(true).text = "AYARLAR";
            quitButton.GetComponentInChildren<TMP_Text>(true).text = "ÇIKIŞ";
            Rect(modesButton.GetComponent<RectTransform>(), .075f, .55f, .39f, .635f);
            Action("CollectionButton", leftRoot, "KOLEKSİYON", .075f, .44f, .39f, .525f, () => ArcaneCollectionPanel.Open(transform));
            Rect(settingsButton.GetComponent<RectTransform>(), .075f, .33f, .39f, .415f);
            Rect(quitButton.GetComponent<RectTransform>(), .075f, .22f, .39f, .305f);
            ArcaneUIFactory.Quiet(Action("DeveloperButton", leftRoot, "GELİŞTİRİCİ", .16f, .055f, .305f, .11f, ShowDeveloper));
            BuildModes();BuildDeveloper();
            Rect(settingsStatus.rectTransform,.08f,.755f,.92f,.80f);
            Action("FeedbackSettingsButton",settings.transform,"GERİ BİLDİRİM",.08f,.16f,.48f,.235f,()=>ArcaneFeedbackOptions.Show(transform));
            Action("CameraSettingsButton",settings.transform,"KAMERA AYARLARI",.52f,.16f,.92f,.235f,()=>ArcaneCameraSettingsPanel.Open(transform));
            if(ArcaneMobile.Enabled){var online=developer.transform.Find("OnlineButton");if(online!=null)online.gameObject.SetActive(false);}
            ShowModes();
        }
        /// <summary>Three equal choices: the quick duel, the tactical 3v3 and the full table.</summary>
        private void BuildModes()
        {
            if(modes.transform.Find("LocalDuel") is RectTransform local)Rect(local,.075f,.565f,.925f,.80f);
            // Same inner layout as the two boxes below.
            var heading=modes.transform.Find("LocalDuel/LocalHeading") as RectTransform;if(heading!=null)Rect(heading,.06f,.68f,.94f,.93f);
            var summary=modes.transform.Find("LocalDuel/LocalHelp") as RectTransform;
            if(summary!=null){Rect(summary,.06f,.42f,.94f,.66f);summary.GetComponent<TMP_Text>().text="Tek kart • Gizli taktikler • Beş raund";}
            if(localButton.transform.parent.name=="LocalDuel")Rect(localButton.GetComponent<RectTransform>(),.10f,.10f,.90f,.41f);
            var trio=Box("TrioMode",modes.transform,.075f,.32f,.925f,.555f,Panel);
            Label("TrioHeading",trio,"ÜÇE ÜÇ",.06f,.68f,.94f,.93f,25,Gold);
            Label("TrioSummary",trio,"3 kart • Her karta emir ver • Uzaktan oynanabilir",.06f,.42f,.94f,.66f,18,Color.white);
            Action("PlayTrioButton",trio,"TAKIMINI KUR",.10f,.10f,.90f,.41f,()=>{ArcaneTestMode.ResetForPhysicalPlay();Load(TrioTable.SceneName);});
            var box=Box("MultiCardMode",modes.transform,.075f,.075f,.925f,.31f,Panel);
            Label("MultiHeading",box,"ÇOKLU KART",.06f,.68f,.94f,.93f,25,Gold);
            Label("MultiSummary",box,"Kendi 20 kartlık desten • Mana • Masa savaşı",.06f,.42f,.94f,.66f,18,Color.white);
            var help=modes.transform.Find("MultiHelp");if(help!=null)help.gameObject.SetActive(false);
            multiButton.transform.SetParent(box,false);Rect(multiButton.GetComponent<RectTransform>(),.10f,.10f,.90f,.41f);
            multiButton.GetComponentInChildren<TMP_Text>(true).text="MASAYI KUR";
        }
        /// <summary>Tests and experiments stay reachable without competing with the real game modes.</summary>
        private void BuildDeveloper()
        {
            var source=(RectTransform)modes.transform;
            var root=Box("DeveloperPanel",source.parent,source.anchorMin.x,source.anchorMin.y,source.anchorMax.x,source.anchorMax.y,Panel);
            root.offsetMin=source.offsetMin;root.offsetMax=source.offsetMax;developer=root.gameObject;
            Label("Heading",root,"GELİŞTİRİCİ",.08f,.80f,.92f,.94f,32,Gold);
            Label("Help",root,"Testler ve deneysel özellikler. Oynamak için gerekli değiller.",.08f,.68f,.92f,.79f,16,Color.white);
            Action("TestModeButton",root,"HIZLI TEST · KAMERASIZ",.10f,.52f,.90f,.62f,()=>ArcaneTestHubPanel.Open(transform));
            Action("VisualRecognitionTestButton",root,"GÖRSELDEN TANIMA · DENEY",.10f,.38f,.90f,.48f,()=>VisualRecognitionPanel.Open(transform));
            var online=modes.transform.Find("OnlineButton");
            if(online!=null){online.SetParent(root,false);Rect(online.GetComponent<RectTransform>(),.10f,.24f,.90f,.34f);}
            ArcaneUIFactory.Quiet(Action("DeveloperBackButton",root,"GERİ",.35f,.08f,.65f,.17f,ShowModes));
            developer.SetActive(false);
        }
        private void ShowDeveloper(){modes.SetActive(false);settings.SetActive(false);developer.SetActive(true);}
        private void BindPhoneLobby()
        {
            var online=modes.transform.Find("OnlineButton");if(online==null)return;
            var button=online.GetComponent<Button>();button.interactable=true;
            online.GetComponentInChildren<TMP_Text>(true).text="TELEFON ODASI · TEST";
            button.onClick.AddListener(()=>{
                var lobby=GetComponent<CardGame.Phone.PhoneLobbyPanel>();
                if(lobby==null)lobby=gameObject.AddComponent<CardGame.Phone.PhoneLobbyPanel>();lobby.Open();
            });
        }
        private void PolishVolumeSlider()
        {
            var area=volume.fillRect.parent as RectTransform;
            Rect(area,.05f,.35f,.95f,.65f);
            var track=new GameObject("VolumeTrack",typeof(RectTransform),typeof(Image));track.transform.SetParent(volume.transform,false);
            Rect(track.GetComponent<RectTransform>(),.05f,.35f,.95f,.65f);track.transform.SetSiblingIndex(0);
            track.GetComponent<Image>().color=new Color(.08f,.12f,.14f);track.GetComponent<Image>().raycastTarget=false;
            var fill=volume.fillRect.GetComponent<Image>();fill.sprite=null;fill.color=new Color(.25f,.68f,.74f);fill.raycastTarget=false;
            var slide=new GameObject("VolumeHandleArea",typeof(RectTransform));slide.transform.SetParent(volume.transform,false);
            Rect(slide.GetComponent<RectTransform>(),.05f,.18f,.95f,.82f);
            var handle=new GameObject("VolumeHandle",typeof(RectTransform),typeof(Image));handle.transform.SetParent(slide.transform,false);
            var rect=handle.GetComponent<RectTransform>();rect.sizeDelta=new Vector2(18,0);handle.GetComponent<Image>().color=Gold;handle.GetComponent<Image>().raycastTarget=false;volume.handleRect=rect;
        }
        public void ShowModes(){modes.SetActive(true);settings.SetActive(false);developer.SetActive(false);}
        public void ShowSettings()
        {
            volume.value=AudioListener.volume;volumeValue.text=Mathf.RoundToInt(volume.value*100)+"%";fullscreen.isOn=Screen.fullScreen;
            quality.value=QualitySettings.GetQualityLevel();quality.RefreshShownValue();settingsStatus.text="";modes.SetActive(false);developer.SetActive(false);settings.SetActive(true);
        }
        public void SaveSettings()
        {
            AudioListener.volume=volume.value;Screen.fullScreen=fullscreen.isOn;QualitySettings.SetQualityLevel(quality.value);
            PlayerPrefs.SetFloat(VolumeKey,volume.value);PlayerPrefs.SetInt(FullscreenKey,fullscreen.isOn?1:0);PlayerPrefs.SetInt(QualityKey,quality.value);PlayerPrefs.Save();settingsStatus.text="Ayarlar kaydedildi.";ArcaneUIAudio.Play(ArcaneUIAudio.Cue.Scan);
        }
        public void PlayLocal(){ArcaneTestMode.ResetForPhysicalPlay();Load(DuelSceneName);}
        private void Load(string scene)
        {
            if(loading)return;
            if(!Application.CanStreamedLevelBeLoaded(scene)){settingsStatus.text="Oyun sahnesi bulunamadı.";return;}
            loading=true;SceneManager.LoadSceneAsync(scene);
        }
        private static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying=false;
#else
            Application.Quit();
#endif
        }
        // Shared API retained for the independent multi-card mode and navigation.
        public static Transform CreateCanvas(string name,int order)=>ArcaneUIFactory.Canvas(name,order);
        public static void Rect(RectTransform rect,float x0,float y0,float x1,float y1)=>ArcaneUIFactory.Rect(rect,x0,y0,x1,y1);
        public static RectTransform Box(string name,Transform parent,float x0,float y0,float x1,float y1,Color color)=>ArcaneUIFactory.Panel(name,parent,x0,y0,x1,y1,color);
        public static TMP_Text Label(string name,Transform parent,string value,float x0,float y0,float x1,float y1,int size,Color color,TextAnchor align=TextAnchor.MiddleCenter)=>ArcaneUIFactory.Label(name,parent,value,x0,y0,x1,y1,size,color,align);
        public static Button Action(string name,Transform parent,string value,float x0,float y0,float x1,float y1,UnityEngine.Events.UnityAction action)=>ArcaneUIFactory.Button(name,parent,value,x0,y0,x1,y1,action);
    }
}
