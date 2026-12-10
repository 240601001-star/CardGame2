#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace CardGame.Editor
{
    /// <summary>Explicit Android test build; restores shared settings after a build attempt.</summary>
    public static class ArcaneAndroidBuild
    {
        [MenuItem("Arcane Duel/Android/Mobil ekran önizlemesini aç-kapat")]
        public static void TogglePreview()
        {
            bool value=!EditorPrefs.GetBool("ArcaneDuel.MobilePreview",false);EditorPrefs.SetBool("ArcaneDuel.MobilePreview",value);
            Debug.Log("Mobil ekran önizlemesi "+(value?"AÇIK":"KAPALI")+". Play'i yeniden başlat. Bu bir Android cihaz testi değildir.");
        }
        public static string CheckTools()
        {
            string path=Path.Combine(EditorApplication.applicationContentsPath,"PlaybackEngines/AndroidPlayer");
            if(!Directory.Exists(path))return "Android Build Support eksik. Unity Hub > Installs > 6000.6.4f1 > Add modules: Android Build Support, Android SDK & NDK Tools, OpenJDK.";
            if(!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Android,BuildTarget.Android))return "Android modülü yüklenemedi; Unity'yi yeniden başlat.";
            if(!Directory.Exists(Path.Combine(path,"SDK"))||!Directory.Exists(Path.Combine(path,"NDK"))||!Directory.Exists(Path.Combine(path,"OpenJDK")))return "Unity ile gelen Android SDK, NDK veya OpenJDK eksik. Hub üzerinden modülleri tamamla.";
            return "";
        }
        [MenuItem("Arcane Duel/Android/Fiziksel test APK oluştur")]
        public static void Build()
        {
            string issue=CheckTools();if(issue.Length>0){Debug.LogWarning(issue);return;}
            string output=EditorUtility.SaveFilePanel("Fiziksel test APK","","ArcaneDuel-Physical-Test.apk","apk");if(string.IsNullOrEmpty(output))return;
            BuildTo(output);
        }
        /// <summary>Batch entry: -executeMethod CardGame.Editor.ArcaneAndroidBuild.BuildFromCommandLine -apkOutput &lt;path.apk&gt;.</summary>
        public static void BuildFromCommandLine()
        {
            try{
                string output=null;var args=Environment.GetCommandLineArgs();
                for(int i=0;i<args.Length-1;i++)if(args[i]=="-apkOutput")output=args[i+1];
                if(string.IsNullOrWhiteSpace(output))throw new ArgumentException("-apkOutput ile APK dosya yolu belirt.");
                BuildTo(output);EditorApplication.Exit(0);
            }catch(Exception error){Debug.LogException(error);EditorApplication.Exit(1);}
        }
        [Serializable]
        private sealed class BuildReceipt
        {
            public string applicationId,unityVersion,createdUtc,architecture,sha256;
            public long bytes;public int minimumAndroidApi;public bool developmentBuild;
        }
        public static void WriteReceipt(string apk)
        {
            if(!File.Exists(apk))throw new FileNotFoundException("APK bulunamadı.",apk);
            string checksum;using(var stream=File.OpenRead(apk))using(var sha=System.Security.Cryptography.SHA256.Create())checksum=BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","").ToLowerInvariant();
            var receipt=new BuildReceipt{applicationId="com.arcaneduel.physicaltest",unityVersion=Application.unityVersion,createdUtc=DateTime.UtcNow.ToString("O"),architecture="ARM64",sha256=checksum,bytes=new FileInfo(apk).Length,minimumAndroidApi=26,developmentBuild=true};
            File.WriteAllText(apk+".build.json",JsonUtility.ToJson(receipt,true));
        }
        public static void BuildTo(string output)
        {
            if(string.IsNullOrWhiteSpace(output)||!string.Equals(Path.GetExtension(output),".apk",StringComparison.OrdinalIgnoreCase))throw new ArgumentException("Çıktı yolu .apk uzantılı olmalı.");
            output=Path.GetFullPath(output);
            string issue=CheckTools();if(issue.Length>0)throw new InvalidOperationException(issue);
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            var target=UnityEditor.Build.NamedBuildTarget.Android;
            string id=PlayerSettings.GetApplicationIdentifier(target);var backend=PlayerSettings.GetScriptingBackend(target);
            var arch=PlayerSettings.Android.targetArchitectures;var min=PlayerSettings.Android.minSdkVersion;
            var orientation=PlayerSettings.defaultInterfaceOrientation;bool portrait=PlayerSettings.allowedAutorotateToPortrait,up=PlayerSettings.allowedAutorotateToPortraitUpsideDown,left=PlayerSettings.allowedAutorotateToLandscapeLeft,right=PlayerSettings.allowedAutorotateToLandscapeRight;
            bool bundle=EditorUserBuildSettings.buildAppBundle,export=EditorUserBuildSettings.exportAsGoogleAndroidProject;var active=EditorUserBuildSettings.activeBuildTarget;
            try{
                PlayerSettings.SetApplicationIdentifier(target,"com.arcaneduel.physicaltest");PlayerSettings.SetScriptingBackend(target,ScriptingImplementation.IL2CPP);PlayerSettings.Android.targetArchitectures=AndroidArchitecture.ARM64;PlayerSettings.Android.minSdkVersion=AndroidSdkVersions.AndroidApiLevel26;
                PlayerSettings.defaultInterfaceOrientation=UIOrientation.AutoRotation;PlayerSettings.allowedAutorotateToPortrait=PlayerSettings.allowedAutorotateToPortraitUpsideDown=false;PlayerSettings.allowedAutorotateToLandscapeLeft=PlayerSettings.allowedAutorotateToLandscapeRight=true;
                EditorUserBuildSettings.buildAppBundle=false;EditorUserBuildSettings.exportAsGoogleAndroidProject=false;
                var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions{scenes=new[]{"Assets/Scenes/MainMenu.unity","Assets/Scenes/SampleScene.unity","Assets/Scenes/MultiCardScene.unity"},locationPathName=output,target=BuildTarget.Android,options=BuildOptions.Development});
                if(report.summary.result!=BuildResult.Succeeded)throw new InvalidOperationException("APK oluşturulamadı: "+report.summary.result);
                WriteReceipt(output);
                Debug.Log("Fiziksel test APK: "+output+". İki telefon arasında maç henüz bağlı değil.");
            }finally{
                PlayerSettings.SetApplicationIdentifier(target,id);PlayerSettings.SetScriptingBackend(target,backend);PlayerSettings.Android.targetArchitectures=arch;PlayerSettings.Android.minSdkVersion=min;
                PlayerSettings.defaultInterfaceOrientation=orientation;PlayerSettings.allowedAutorotateToPortrait=portrait;PlayerSettings.allowedAutorotateToPortraitUpsideDown=up;PlayerSettings.allowedAutorotateToLandscapeLeft=left;PlayerSettings.allowedAutorotateToLandscapeRight=right;
                EditorUserBuildSettings.buildAppBundle=bundle;EditorUserBuildSettings.exportAsGoogleAndroidProject=export;
                if(EditorUserBuildSettings.activeBuildTarget!=active)EditorUserBuildSettings.SwitchActiveBuildTarget(BuildPipeline.GetBuildTargetGroup(active),active);
            }
        }
    }
}
#endif
