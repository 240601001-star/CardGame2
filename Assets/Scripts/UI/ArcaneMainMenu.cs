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
            Rect(modesButton.GetComponent<RectTransform>(), .075f, .56f, .39f, .64f);
            Action("TestModeButton", leftRoot, "HIZLI TEST · KAMERASIZ", .075f, .46f, .39f, .54f, () => ArcaneTestHubPanel.Open(transform));
            Action("CollectionButton", leftRoot, "KART KOLEKSİYONU", .075f, .36f, .39f, .44f, () => ArcaneCollectionPanel.Open(transform));
            Rect(settingsButton.GetComponent<RectTransform>(), .075f, .26f, .39f, .34f);
            Rect(quitButton.GetComponent<RectTransform>(), .075f, .16f, .39f, .24f);
            Action("VisualRecognitionTestButton",modes.transform,"GÖRSELDEN TANIMA · DENEY",.075f,.005f,.925f,.09f,()=>VisualRecognitionPanel.Open(transform));
            var onlineEntry=modes.transform.Find("OnlineButton");if(onlineEntry!=null)Rect(onlineEntry.GetComponent<RectTransform>(),.075f,.10f,.925f,.18f);
            Rect(multiButton.GetComponent<RectTransform>(),.085f,.195f,.915f,.29f);
            Rect(settingsStatus.rectTransform,.08f,.755f,.92f,.80f);
            Action("FeedbackSettingsButton",settings.transform,"GERİ BİLDİRİM",.08f,.16f,.48f,.235f,()=>ArcaneFeedbackOptions.Show(transform));
            Action("CameraSettingsButton",settings.transform,"KAMERA AYARLARI",.52f,.16f,.92f,.235f,()=>ArcaneCameraSettingsPanel.Open(transform));
            if(ArcaneMobile.Enabled){multiButton.GetComponentInChildren<TMP_Text>(true).text="FİZİKSEL KART · TELEFON TESTİ";var online=modes.transform.Find("OnlineButton");if(online!=null)online.gameObject.SetActive(false);}
            ShowModes();
        }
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
        public void ShowModes(){modes.SetActive(true);settings.SetActive(false);}
        public void ShowSettings()
        {
            volume.value=AudioListener.volume;volumeValue.text=Mathf.RoundToInt(volume.value*100)+"%";fullscreen.isOn=Screen.fullScreen;
            quality.value=QualitySettings.GetQualityLevel();quality.RefreshShownValue();settingsStatus.text="";modes.SetActive(false);settings.SetActive(true);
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
