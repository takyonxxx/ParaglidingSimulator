#if UNITY_ANDROID
using System.IO;
using UnityEditor.Android;

namespace ParaglidingSim.EditorTools
{
    /// <summary>
    /// Quest derlemesinde APK bildirimine "sınırsız uygulama" özelliğini ekler: oturarak uçulan bir simülatörde
    /// gözlüğün oda koruma duvarı (Guardian ızgarası) eller frene uzandıkça sürekli beliriyordu.
    /// Bu özellikle gözlük uygulama açıkken duvarı hiç çizmez. Oturarak, çevrende boş alanla kullan.
    /// </summary>
    class QuestManifest : IPostGenerateGradleAndroidProject
    {
        const string Feature = "com.oculus.feature.BOUNDARYLESS_APP";

        public int callbackOrder { get { return 10000; } }

        public void OnPostGenerateGradleAndroidProject(string path)
        {
            if (!QuestXrSetup.VrBuild) return;
            string file = Path.Combine(path, "src/main/AndroidManifest.xml");
            if (!File.Exists(file)) return;
            string xml = File.ReadAllText(file);
            if (xml.Contains(Feature)) return;
            int at = xml.LastIndexOf("</manifest>");
            if (at < 0) return;
            xml = xml.Substring(0, at) + "  <uses-feature android:name=\"" + Feature + "\" android:required=\"true\" />\n" + xml.Substring(at);
            File.WriteAllText(file, xml);
        }
    }
}
#endif
