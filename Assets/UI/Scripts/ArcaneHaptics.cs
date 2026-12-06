using UnityEngine;

namespace CardGame.UI
{
    public static class ArcaneHaptics
    {
        private static float next;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset(){next=0;}
        public static bool Eligible(bool enabled,bool android,bool focused,float now,float allowedAt)=>enabled&&android&&focused&&now>=allowedAt;
        public static bool Impact()
        {
            if(!Eligible(ArcaneFeedbackPreferences.Get(FeedbackOption.Haptics),Application.platform==RuntimePlatform.Android,Application.isFocused,Time.unscaledTime,next))return false;
            next=Time.unscaledTime+.3f;
#if UNITY_ANDROID && !UNITY_EDITOR
            try{
                using(var player=new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using(var activity=player.GetStatic<AndroidJavaObject>("currentActivity"))
                    activity.Call("runOnUiThread",new AndroidJavaRunnable(()=>{
                        try{
                            using(var p=new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                            using(var a=p.GetStatic<AndroidJavaObject>("currentActivity"))
                            using(var window=a.Call<AndroidJavaObject>("getWindow"))
                            using(var view=window.Call<AndroidJavaObject>("getDecorView"))
                                view.Call<bool>("performHapticFeedback",6); // CONTEXT_CLICK; respects system haptic settings.
                        }catch(System.Exception){} // Unsupported hardware is silent.
                    }));
                return true;
            }catch(System.Exception){return false;}
#else
            return false;
#endif
        }
    }
}
