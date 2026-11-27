using System;
using UnityEditor;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEditor.XR.OpenXR.Features;
using UnityEngine;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR.Features;

namespace ParaglidingSim.EditorTools
{
    /// <summary>
    /// Android için XR (OpenXR) ayarlarını kodla yapar; Project Settings > XR Plug-in Management'ta elle
    /// işaretlemek gerekmez.
    ///
    /// Quest derlemesi: OpenXR yükleyicisi Android'e atanır, açılışta XR başlatılır ve şu özellikler açılır:
    /// Meta Quest Support (uygulamayı gözlükte "sürükleyici VR" olarak işaretler; bu olmadan APK gözlükte düz
    /// bir pencere olarak açılır), Hand Tracking Subsystem, Meta Hand Tracking Aim, Oculus Touch kumanda profili
    /// ve el etkileşim profili.
    /// Telefon / tablet derlemesi: yükleyici kaldırılır, yoksa telefon uygulaması VR uygulaması gibi paketlenir.
    /// </summary>
    public static class QuestXrSetup
    {
        /// <summary>Son istenen Android derlemesi gözlük için mi (QuestManifest bildirimi buna göre düzenler).</summary>
        public static bool VrBuild;
        const string LoaderType = "UnityEngine.XR.OpenXR.OpenXRLoader";
        const string SettingsPath = "Assets/XR/XRGeneralSettingsPerBuildTarget.asset";

        static readonly string[] QuestFeatures =
        {
            "com.unity.openxr.feature.metaquest",                       // Meta Quest Support
            "com.unity.openxr.feature.input.handtracking",              // Hand Tracking Subsystem (XR Hands)
            "com.unity.openxr.feature.input.metahandtrackingaim",       // Meta Hand Tracking Aim (XR Hands)
            "com.unity.openxr.feature.input.oculustouch",               // Oculus Touch Controller Profile
            "com.unity.openxr.feature.input.handinteraction",           // Hand Interaction Profile
            // Meta Quest: Hand Mesh Data. El orgusunu kullanmiyoruz; bu ozellik acilinca paket APK bildirimine el takibi
            // iznini ve ozelligini (com.oculus.permission.HAND_TRACKING, oculus.software.handtracking) ekler. Onlar
            // olmadan gozluk uygulamaya el verisi vermez; paketin bunu ekleyen baska bir yolu yok.
            "com.unity.openxr.feature.metahandmeshdata",
        };

        /// <summary>vr = true: Quest için OpenXR'ı kur. vr = false: Android'den XR'ı kaldır. Yapılanı döndürür.</summary>
        public static string Configure(bool vr)
        {
            VrBuild = vr;
            const BuildTargetGroup group = BuildTargetGroup.Android;
            XRGeneralSettingsPerBuildTarget per;
            if (!EditorBuildSettings.TryGetConfigObject(XRGeneralSettings.settingsKey, out per) || per == null)
            {
                per = AssetDatabase.LoadAssetAtPath<XRGeneralSettingsPerBuildTarget>(SettingsPath);
                if (per == null)
                {
                    if (!vr) return "XR ayarı yok (telefon derlemesi için gerekmez)";
                    if (!AssetDatabase.IsValidFolder("Assets/XR")) AssetDatabase.CreateFolder("Assets", "XR");
                    per = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
                    AssetDatabase.CreateAsset(per, SettingsPath);
                }
                EditorBuildSettings.AddConfigObject(XRGeneralSettings.settingsKey, per, true);
            }
            if (!per.HasSettingsForBuildTarget(group))
            {
                if (!vr) return "Android için XR ayarı yok (telefon derlemesi için gerekmez)";
                per.CreateDefaultSettingsForBuildTarget(group);
            }
            if (!per.HasManagerSettingsForBuildTarget(group)) per.CreateDefaultManagerSettingsForBuildTarget(group);
            XRGeneralSettings settings = per.SettingsForBuildTarget(group);
            XRManagerSettings manager = per.ManagerSettingsForBuildTarget(group);
            if (settings == null || manager == null) return "XR ayarı oluşturulamadı";

            string done;
            if (vr)
            {
                bool assigned = XRPackageMetadataStore.AssignLoader(manager, LoaderType, group);
                settings.InitManagerOnStart = true;
                FeatureHelpers.RefreshFeatures(group);
                OpenXRFeature[] features = FeatureHelpers.GetFeaturesWithIdsForBuildTarget(group, QuestFeatures);
                int on = 0;
                for (int i = 0; i < features.Length; i++)
                {
                    if (features[i] == null) continue;
                    features[i].enabled = true;
                    EditorUtility.SetDirty(features[i]);
                    on++;
                }
                done = "OpenXR yükleyicisi " + (assigned ? "atandı" : "ATANAMADI") + ", " + on + " / " + QuestFeatures.Length
                       + " özellik açıldı, etkin yükleyici sayısı " + manager.activeLoaders.Count;
            }
            else
            {
                XRPackageMetadataStore.RemoveLoader(manager, LoaderType, group);
                settings.InitManagerOnStart = false;
                done = "Android'den OpenXR yükleyicisi kaldırıldı";
            }
            EditorUtility.SetDirty(settings);
            EditorUtility.SetDirty(manager);
            EditorUtility.SetDirty(per);
            AssetDatabase.SaveAssets();
            return done;
        }

        [MenuItem("ParaglidingSim/XR: Quest ayarlarını yap (OpenXR)")]
        static void MenuQuest()
        {
            Debug.Log("Quest XR: " + Configure(true));
        }

        [MenuItem("ParaglidingSim/XR: Android'den kaldır (telefon derlemesi)")]
        static void MenuPhone()
        {
            Debug.Log("Telefon XR: " + Configure(false));
        }
    }
}
