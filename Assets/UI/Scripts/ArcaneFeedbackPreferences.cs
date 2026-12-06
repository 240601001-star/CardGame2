using UnityEngine;

namespace CardGame.UI
{
    public enum FeedbackOption { UISounds, BattleSounds, Haptics, Shake, FloatingMessages, PulsingHighlights, ReducedEffects }
    public static class ArcaneFeedbackPreferences
    {
        public static string Key(FeedbackOption option)=>"ArcaneDuel.Feedback."+option;
        public static bool Get(FeedbackOption option)=>PlayerPrefs.GetInt(Key(option),option==FeedbackOption.ReducedEffects?0:1)!=0;
        public static void Set(FeedbackOption option,bool value){PlayerPrefs.SetInt(Key(option),value?1:0);PlayerPrefs.Save();ArcaneUIAudio.StopMuted();}
        public static bool Reduced=>Get(FeedbackOption.ReducedEffects);
        public static bool Motion=>!Reduced;
        public static bool Shake=>Motion&&Get(FeedbackOption.Shake);
        public static bool Floating=>!Reduced&&Get(FeedbackOption.FloatingMessages);
        public static bool Pulse=>Motion&&Get(FeedbackOption.PulsingHighlights);
        public static bool AudioEnabled(ArcaneUIAudio.Cue cue)=>Get(cue==ArcaneUIAudio.Cue.Click||cue==ArcaneUIAudio.Cue.Scan?FeedbackOption.UISounds:FeedbackOption.BattleSounds);
    }
}
