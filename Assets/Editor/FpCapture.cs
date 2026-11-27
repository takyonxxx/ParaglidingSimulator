using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace ParaglidingSim.EditorTools
{
    /// <summary>
    /// Birinci şahıs (gözlük) görünümünü editörde, gözlük olmadan resme çeker: kanat birinci şahıs çizilir, pilotun
    /// göz noktasına geçici bir kamera konur ve birkaç bakış yönünden PNG kaydedilir (Logs/fp_*.png). Gözlükteki
    /// gövde / kol / koza yerleşimini her seferinde APK kurmadan denetlemek içindir.
    /// Çalıştırma: menü ParaglidingSim > "Birinci şahıs görünümünü resme çek" ya da Logs/FpCapture.flag dosyası
    /// (kod yeniden yüklenince kendiliğinden çalışır). Göz, gözlükteki gibi boyun ekseni çevresinde kayar
    /// (VRBridge.EyeOffset) ve yakın kesme düzlemi aynıdır; yani gözlükte görülecek olanı gösterir.
    /// </summary>
    [InitializeOnLoad]
    public static class FpCapture
    {
        const string Flag = "Logs/FpCapture.flag";

        static FpCapture()
        {
            EditorApplication.delayCall += () =>
            {
                if (!File.Exists(Flag)) return;
                File.Delete(Flag);
                Capture();
            };
        }

        [MenuItem("ParaglidingSim/Birinci şahıs görünümünü resme çek")]
        public static void Capture()
        {
            string log = "";
            try
            {
                ParagliderWing wing = UnityEngine.Object.FindFirstObjectByType<ParagliderWing>();
                if (wing == null) { File.WriteAllText("Logs/fp_result.txt", "kanat bulunamadi"); return; }
                bool fpBefore = wing.firstPerson, pilotBefore = wing.showPilot;
                float lb = wing.leftBrake, rb = wing.rightBrake;
                wing.firstPerson = true;
                wing.showPilot = true;

                GameObject go = new GameObject("FpCaptureCam");
                go.hideFlags = HideFlags.HideAndDontSave;
                Camera cam = go.AddComponent<Camera>();
                cam.nearClipPlane = 0.04f;              // gözlükteki değerle aynı (VRRig)
                cam.farClipPlane = 2000f;
                cam.fieldOfView = 92f;                  // gözlüğün düşey görüş alanına yakın
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.55f, 0.70f, 0.90f);
                const int w = 1100, h = 1000;
                RenderTexture rt = new RenderTexture(w, h, 24);
                cam.targetTexture = rt;
                Texture2D tex = new Texture2D(w, h, TextureFormat.RGB24, false);

                // Bakış yönleri: (ad, aşağı eğim, sağa dönüş), iki fren durumunda.
                string[] names = { "ileri", "asagi30", "asagi60", "sol_asagi", "sag_asagi", "sag", "asagi80", "sag_dik", "yukari45" };
                float[] pitch = { 0f, 30f, 60f, 35f, 35f, 5f, 80f, 65f, -45f };
                float[] yaw = { 0f, 0f, 0f, -50f, 50f, 70f, 0f, 75f, 0f };
                float[] brakes = { 0.08f, 0.60f };
                for (int b = 0; b < brakes.Length; b++)
                {
                    wing.leftBrake = wing.rightBrake = brakes[b];
                    wing.Rebuild();
                    Vector3 eye = wing.PilotEyeWorld;
                    for (int i = 0; i < names.Length; i++)
                    {
                        if (b == 1 && i != 0 && i != 2 && i != 4) continue;
                        // Göz, gözlükteki gibi boyun ekseni çevresinde kayar (VRBridge.EyeOffset).
                        Quaternion rel = Quaternion.Euler(pitch[i], yaw[i], 0f);
                        Quaternion seat = wing.transform.rotation * Quaternion.Euler(-VRBridge.SeatReclineDeg, 0f, 0f);
                        cam.transform.SetPositionAndRotation(eye + seat * VRBridge.EyeOffset(rel), seat * rel);
                        cam.Render();
                        RenderTexture.active = rt;
                        tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                        tex.Apply();
                        RenderTexture.active = null;
                        string path = "Logs/fp_" + (b == 0 ? "" : "fren_") + names[i] + ".png";
                        File.WriteAllBytes(path, tex.EncodeToPNG());
                        log += path + "\n";
                    }
                }
                log += "goz (kanat yerel): " + wing.transform.InverseTransformPoint(wing.PilotEyeWorld).ToString("F3") + "\n";

                cam.targetTexture = null;
                UnityEngine.Object.DestroyImmediate(rt);
                UnityEngine.Object.DestroyImmediate(tex);
                UnityEngine.Object.DestroyImmediate(go);
                wing.firstPerson = fpBefore;
                wing.showPilot = pilotBefore;
                wing.leftBrake = lb;
                wing.rightBrake = rb;
                wing.Rebuild();
                File.WriteAllText("Logs/fp_result.txt", DateTime.Now.ToString("HH:mm:ss") + " tamam\n" + log);
            }
            catch (Exception e)
            {
                File.WriteAllText("Logs/fp_result.txt", DateTime.Now.ToString("HH:mm:ss") + " hata " + e + "\n" + log);
            }
        }
    }
}
