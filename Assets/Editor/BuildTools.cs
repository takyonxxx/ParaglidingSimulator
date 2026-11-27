using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;

namespace ParaglidingSim.EditorTools
{
    /// <summary>Windows için bağımsız exe derler: menü ParaglidingSim > Build Windows.</summary>
    public static class BuildTools
    {
        const string RequestFlag = "Logs/BuildRequest.flag";
        const string ResultPath = "Logs/BuildResult.txt";
        const string OutputExe = "Build/ParaglidingSim.exe";

        [InitializeOnLoadMethod]
        static void CheckRequest()
        {
            if (!File.Exists(RequestFlag)) return;
            EditorApplication.delayCall += RunRequested;
        }

        static void RunRequested()
        {
            if (!File.Exists(RequestFlag)) return;
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling)
            {
                EditorApplication.delayCall += RunRequested;
                return;
            }
            File.Delete(RequestFlag);
            BuildWindows();
        }

        const string AndroidFlag = "Logs/BuildAndroidRequest.flag";
        const string OutputAndroidApk = "Build/ParaglidingSimAndroid.apk";

        [InitializeOnLoadMethod]
        static void CheckAndroidRequest()
        {
            if (!File.Exists(AndroidFlag)) return;
            EditorApplication.delayCall += RunAndroidRequested;
        }

        static void RunAndroidRequested()
        {
            if (!File.Exists(AndroidFlag)) return;
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling)
            {
                EditorApplication.delayCall += RunAndroidRequested;
                return;
            }
            File.Delete(AndroidFlag);
            BuildAndroid();
        }

        /// <summary>
        /// XR Plug-in Management kuruluysa Android için "Initialize XR on Startup" seçeneğini açar / kapatır (paket
        /// yoksa hiçbir şey yapmaz; pakete derleme zamanı bağımlılık olmasın diye yansıma ile). Telefon / tablet
        /// derlemesinde kapalı, Quest derlemesinde açık olmalıdır.
        /// </summary>
        static void SetXrInitOnStart(bool on)
        {
            try
            {
                Type t = Type.GetType("UnityEditor.XR.Management.XRGeneralSettingsPerBuildTarget, Unity.XR.Management.Editor");
                if (t == null) return;
                System.Reflection.MethodInfo m = t.GetMethod("XRGeneralSettingsForBuildTarget",
                    System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                object settings = m != null ? m.Invoke(null, new object[] { BuildTargetGroup.Android }) : null;
                if (settings == null) return;
                System.Reflection.PropertyInfo prop = settings.GetType().GetProperty("InitManagerOnStart");
                if (prop == null || !prop.CanWrite) return;
                prop.SetValue(settings, on, null);
                UnityEngine.Object obj = settings as UnityEngine.Object;
                if (obj != null) EditorUtility.SetDirty(obj);
                AssetDatabase.SaveAssets();
            }
            catch (Exception)
            {
            }
        }

        /// <summary>
        /// Android telefon ve tabletler için APK (ARM64, IL2CPP, yatay ekran). Gözlük (XR) başlatılmaz; ekrandaki
        /// sanal çubuklar parmakla kullanılır. Önkoşul: Unity'de Android Build Support modülü.
        /// </summary>
        [MenuItem("ParaglidingSim/Build Android APK - telefon, tablet (Build klasörü)")]
        public static void BuildAndroid()
        {
            try
            {
                SetXrInitOnStart(false);
                PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
                PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
                if ((int)PlayerSettings.Android.minSdkVersion < 29) PlayerSettings.Android.minSdkVersion = (AndroidSdkVersions)29;
                PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
                BuildPlayerOptions opts = new BuildPlayerOptions();
                opts.scenes = new[] { "Assets/Scenes/Main.unity" };
                opts.locationPathName = OutputAndroidApk;
                opts.target = BuildTarget.Android;
                opts.targetGroup = BuildTargetGroup.Android;
                opts.options = BuildOptions.None;
                BuildReport report = BuildPipeline.BuildPlayer(opts);
                BuildSummary s = report.summary;
                File.WriteAllText(ResultPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " ANDROID result=" + s.result
                    + " errors=" + s.totalErrors + " warnings=" + s.totalWarnings + " bytes=" + s.totalSize
                    + " out=" + s.outputPath + "\n");
            }
            catch (Exception e)
            {
                File.WriteAllText(ResultPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " ANDROID exception " + e + "\n");
            }
        }

        const string QuestFlag = "Logs/BuildQuestRequest.flag";
        const string OutputApk = "Build/ParaglidingSimQuest.apk";

        [InitializeOnLoadMethod]
        static void CheckQuestRequest()
        {
            if (!File.Exists(QuestFlag)) return;
            EditorApplication.delayCall += RunQuestRequested;
        }

        static void RunQuestRequested()
        {
            if (!File.Exists(QuestFlag)) return;
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling)
            {
                EditorApplication.delayCall += RunQuestRequested;
                return;
            }
            File.Delete(QuestFlag);
            BuildQuest();
        }

        /// <summary>
        /// Meta Quest 2 / 3 için APK derler (Android, ARM64, IL2CPP). Önkoşullar elle yapılır: Unity'de Android Build
        /// Support modülü; Package Manager'dan "OpenXR Plugin" ve "XR Hands"; Project Settings > XR Plug-in Management >
        /// Android sekmesinde OpenXR, altında "Meta Quest Support" ve "Hand Tracking Subsystem". Derleme etkin
        /// platformu Android'e çevirir (ilk seferde bütün varlıklar yeniden içe aktarılır, uzun sürer).
        /// </summary>
        [MenuItem("ParaglidingSim/Build Quest APK (Build klasörü)")]
        public static void BuildQuest()
        {
            try
            {
                SetXrInitOnStart(true);
                PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
                PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
                if ((int)PlayerSettings.Android.minSdkVersion < 29) PlayerSettings.Android.minSdkVersion = (AndroidSdkVersions)29;
                BuildPlayerOptions opts = new BuildPlayerOptions();
                opts.scenes = new[] { "Assets/Scenes/Main.unity" };
                opts.locationPathName = OutputApk;
                opts.target = BuildTarget.Android;
                opts.targetGroup = BuildTargetGroup.Android;
                opts.options = BuildOptions.None;
                BuildReport report = BuildPipeline.BuildPlayer(opts);
                BuildSummary s = report.summary;
                File.WriteAllText(ResultPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " QUEST result=" + s.result
                    + " errors=" + s.totalErrors + " warnings=" + s.totalWarnings + " bytes=" + s.totalSize
                    + " out=" + s.outputPath + "\n");
            }
            catch (Exception e)
            {
                File.WriteAllText(ResultPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " QUEST exception " + e + "\n");
            }
        }

        [MenuItem("ParaglidingSim/Build Windows (Build klasörü)")]
        public static void BuildWindows()
        {
            try
            {
                BuildPlayerOptions opts = new BuildPlayerOptions();
                opts.scenes = new[] { "Assets/Scenes/Main.unity" };
                opts.locationPathName = OutputExe;
                opts.target = BuildTarget.StandaloneWindows64;
                opts.options = BuildOptions.None;
                BuildReport report = BuildPipeline.BuildPlayer(opts);
                BuildSummary s = report.summary;
                File.WriteAllText(ResultPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " result=" + s.result
                    + " errors=" + s.totalErrors + " warnings=" + s.totalWarnings + " bytes=" + s.totalSize
                    + " out=" + s.outputPath + "\n");
            }
            catch (Exception e)
            {
                File.WriteAllText(ResultPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " exception " + e + "\n");
            }
        }
    }
}
