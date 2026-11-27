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
        /// <summary>Görünümü yeniden ortala isteği (oyun yazar, VR okur ve sıfırlar).</summary>
        public static bool RecenterRequest;
    }
}
