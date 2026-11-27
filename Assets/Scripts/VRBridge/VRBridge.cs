using UnityEngine;

namespace ParaglidingSim
{
    /// <summary>
    /// VR katmanı (ParaglidingSim.VR derlemesi) ile oyunun geri kalanı arasındaki tek köprü. VR katmanı ayrı bir
    /// derlemededir ki XR paketleri kurulu olmasa da oyun derlensin; iki taraf yalnızca bu alanlar üzerinden konuşur.
    ///  - Oyun yazar: pilotun göz konumu ve duruşu (Seat...).
    ///  - VR yazar: gözlük etkin mi, ellerden okunan frenler, başın yana eğilmesinden ağırlık, başlat / durdur isteği.
    /// </summary>
    public static class VRBridge
    {
        /// <summary>Gözlük takılı ve XR çalışıyor.</summary>
        public static bool Active;

        /// <summary>Pilotun göz noktası ve gövde duruşu (dünya uzayı); kamera buraya oturtulur.</summary>
        public static Vector3 SeatPosition;
        public static Quaternion SeatRotation = Quaternion.identity;
        public static bool HasSeat;
        /// <summary>
        /// Koltuğun O ANKİ duruşunu veren işlev (oyun atar). SeatPosition karenin başında yazılır, kanat ise aynı
        /// karede sonradan hareket eder; kamera onu kullanınca kanadı bir kare geriden izliyor, pilot gövdesi ve
        /// kolonlar titriyordu. Gözlük çizimden hemen önce bunu çağırır.
        /// </summary>
        public static System.Func<Vector3> SeatPositionNow;
        public static System.Func<Quaternion> SeatRotationNow;

        /// <summary>
        /// Baş dönünce gözün göz noktasından kayması (koltuk yerel uzayı): göz boyun ekseninin 8 cm üstünde ve
        /// 8 cm önündedir. Aşağı kayma 6 cm ile sınırlıdır: göz göğse yaklaşırsa yakın kesme düzlemi gövdeyi keser
        /// ve içi görünür. Gözlük (VRRig) ve editördeki deneme resmi (FpCapture) aynı işlevi kullanır.
        /// </summary>
        public static Vector3 EyeOffset(Quaternion headRel)
        {
            Vector3 neckToEye = new Vector3(0f, 0.08f, 0.08f);
            Vector3 e = headRel * neckToEye - neckToEye;
            if (e.y < -0.06f) e.y = -0.06f;
            return e;
        }
        /// <summary>Simülatör çalışıyor (oyun yazar). Çalışmazken baş konumu göz noktasına sürekli ortalanır.</summary>
        public static bool Flying;

        /// <summary>Ellerin yüksekliğinden okunan frenler (0 = eller yukarıda, 1 = eller kalçada).</summary>
        public static float LeftBrake, RightBrake;
        /// <summary>En az bir el (ya da kumanda) izleniyor: frenleri VR yönetir.</summary>
        public static bool BrakesValid;
        /// <summary>Başın yana eğilmesinden ağırlık kaydırma (-1 sol .. +1 sağ).</summary>
        public static float WeightShift;
        /// <summary>Kumanda çubuğundan hızlandırıcı değişim hızı (-1 .. +1 / s).</summary>
        public static float SpeedBarRate;
        /// <summary>Simülatörü başlat / durdur isteği; oyun okur ve sıfırlar.</summary>
        public static bool ToggleRequest;

        // ---- Gözlükteki menü (VRMenu) için ----
        /// <summary>Pilot koltuğu kökü (VRRig kurar); menü ve göstergeler buna bağlanır.</summary>
        public static Transform Origin;
        /// <summary>İşaret parmağı ucu (ya da kumandanın ucu), Origin yerel uzayında.</summary>
        public static Vector3 TipL, TipR;
        public static bool TipLValid, TipRValid;
        /// <summary>Menüyü aç / kapat isteği (VR yazar, oyun okur ve sıfırlar).</summary>
        public static bool MenuRequest;
        /// <summary>Menü açık (oyun yazar): eller düğmelere uzanırken fren sayılmaz.</summary>
        public static bool MenuOpen;
        /// <summary>
        /// Koltuk çerçevesi bu kadar geriye yatıktır (derece): koza pilotu yatık oturur. Başını kaldırınca kanadın
        /// tamamı görünsün ve öndeki harness görüşün altında kalsın diye (kullanıcı kanadın yarısını görüyordu).
        /// </summary>
        public const float SeatReclineDeg = 16f;
        /// <summary>Gözün koltuk yerel uzayındaki yeri (VRRig yazar): menü parmağı gözden bakıldığı gibi düğmeye eşler.</summary>
        public static Vector3 EyeLocal;
        /// <summary>Sıkıştırma (başparmak + işaret parmağı) ya da kumanda tetiği: işaret edilen düğmeye basar.</summary>
        public static bool PinchL, PinchR;
        /// <summary>El kokpit panelindeki düğmelere uzanıyor (VRMenu yazar): o elin freni o sırada değişmez.</summary>
        public static bool HandBusyL, HandBusyR;
        /// <summary>Görünümü yeniden ortala isteği (oyun yazar, VR okur ve sıfırlar).</summary>
        public static bool RecenterRequest;
    }
}
