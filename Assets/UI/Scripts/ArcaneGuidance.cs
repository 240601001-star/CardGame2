using UnityEngine;

namespace CardGame.UI
{
    /// <summary>Presentation preference only; never alters scanning or legal actions.</summary>
    public static class ArcaneGuidance
    {
        public const string PreferenceKey="ArcaneDuel.Guidance";
        public static bool Visible=>PlayerPrefs.GetInt(PreferenceKey,0)!=0;
        public static void SetVisible(bool value){PlayerPrefs.SetInt(PreferenceKey,value?1:0);PlayerPrefs.Save();}
        public static string ButtonLabel=>Visible?"YARDIM: AÇIK":"YARDIM: KAPALI";
    }
}
