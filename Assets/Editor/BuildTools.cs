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
            BuildAndroidFor(AndroidArchitecture.ARM64, OutputAndroidApk, "ANDROID");
        }

        // Emülatör için x86_64 APK DERLENEMEZ: Unity 6000.6 Android'de x86_64 mimarisini kaldırdı ("Target architecture
        // x86_64 is no longer supported and has been removed"). Bu makinedeki x86_64 AVD ise ARM64 APK'yı çeviriyle
        // çalıştırırken "Undefined instruction" ile çöküyor. Yani Android sürümü yalnızca gerçek ARM64 aygıtta denenir.
        static void BuildAndroidFor(AndroidArchitecture arch, string output, string tag)
        {
            try
            {
                // Telefon uygulamasi VR olarak paketlenmesin: OpenXR yukleyicisi Android'den kaldirilir (Quest derlemesi geri kurar).
                UnityEngine.Debug.Log("Telefon XR: " + QuestXrSetup.Configure(false));
                SetXrInitOnStart(false);
                PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
                PlayerSettings.Android.targetArchitectures = arch;
                if ((int)PlayerSettings.Android.minSdkVersion < 29) PlayerSettings.Android.minSdkVersion = (AndroidSdkVersions)29;
                PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
                BuildPlayerOptions opts = new BuildPlayerOptions();
                opts.scenes = new[] { "Assets/Scenes/Main.unity" };
                opts.locationPathName = output;
                opts.target = BuildTarget.Android;
                opts.targetGroup = BuildTargetGroup.Android;
                opts.options = BuildOptions.None;
                BuildReport report = BuildPipeline.BuildPlayer(opts);
                BuildSummary s = report.summary;
                File.WriteAllText(ResultPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " " + tag + " result=" + s.result
                    + " errors=" + s.totalErrors + " warnings=" + s.totalWarnings + " bytes=" + s.totalSize
                    + " out=" + s.outputPath + "\n");
            }
            catch (Exception e)
            {
                File.WriteAllText(ResultPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " " + tag + " exception " + e + "\n");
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
                // Etkin platform Android değilse önce ona geçilir ve derleme, kod yeniden yüklendikten sonra kendiliğinden
                // yeniden başlar. Neden: QuestManifest (koruma duvarını kapatan bildirim satırı) yalnızca etkin platform
                // Android'ken derlenir (#if UNITY_ANDROID); Windows derlemesinden hemen sonra yapılan Quest derlemesinde
                // o sınıf yoktu ve satır APK'ya girmiyordu (27 Kasım 23:07 derlemesinde böyle oldu).
                if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
                {
                    File.WriteAllText(QuestFlag, "platform degisti, yeniden dene");
                    File.WriteAllText(ResultPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")
                        + " QUEST platform Android'e cevriliyor, derleme ardindan kendiliginden baslar\n");
                    if (!EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android))
                    {
                        File.Delete(QuestFlag);
                        File.WriteAllText(ResultPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " QUEST platform Android'e cevrilemedi\n");
                        return;
                    }
                    // Platform değişimi kodu yeniden yüklerse bayrak derlemeyi başlatır; yüklemezse biz başlatırız.
                    EditorApplication.delayCall += RunQuestRequested;
                    return;
                }
                // OpenXR'ı Android için kur (yükleyici, Meta Quest Support, el takibi). Bu yapılmazsa APK gözlükte düz
                // bir pencere olarak açılır.
                string xr = QuestXrSetup.Configure(true);
                UnityEngine.Debug.Log("Quest XR: " + xr);
                SetXrInitOnStart(true);
                // OpenXR paketinin derleme oncesi denetimi "secili platform grubu"nun ayarlarina bakar; etkin platform
                // Windows iken orada Meta Quest ozelligi yoktur ve denetim NullReferenceException yazar (derlemeyi
                // durdurmaz ama hata olarak gorunur). Secili grup derleme boyunca Android yapilir, sonra geri alinir.
                BuildTargetGroup selectedBefore = EditorUserBuildSettings.selectedBuildTargetGroup;
                EditorUserBuildSettings.selectedBuildTargetGroup = BuildTargetGroup.Android;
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
                EditorUserBuildSettings.selectedBuildTargetGroup = selectedBefore;
                BuildSummary s = report.summary;
                File.WriteAllText(ResultPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " QUEST result=" + s.result
                    + " errors=" + s.totalErrors + " warnings=" + s.totalWarnings + " bytes=" + s.totalSize
                    + " out=" + s.outputPath + " | XR: " + xr + "\n");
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
                // Etkin platform Android'ken (Quest / telefon derlemesinden sonra) Windows derlenirse URP, çalışma
                // anı kaynak listesini Android'e göre (mobil işleyici, SSAO yok) bırakıyor: oyun "SSAO kaynakları
                // bulunamadı" hatasıyla işleyiciyi kuramıyor ve yalnızca SİYAH EKRAN geliyor. Önce platforma geçilir.
                if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.StandaloneWindows64)
                    EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Standalone, BuildTarget.StandaloneWindows64);
                BuildPlayerOptions opts = new BuildPlayerOptions();
                opts.scenes = new[] { "Assets/Scenes/Main.unity" };
                opts.locationPathName = OutputExe;
                opts.target = BuildTarget.StandaloneWindows64;
                opts.targetGroup = BuildTargetGroup.Standalone;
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
