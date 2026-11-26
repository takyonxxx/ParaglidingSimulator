using UnityEngine;

namespace ParaglidingSim
{
    /// <summary>Ozone renk seçeneği: harf kodu (Ozone renk referansı) ve renk değeri.</summary>
    [System.Serializable]
    public struct OzoneColour
    {
        public string code;
        public string name;
        public Color color;

        public OzoneColour(string code, string name, int r, int g, int b)
        {
            this.code = code;
            this.name = name;
            this.color = new Color(r / 255f, g / 255f, b / 255f, 1f);
        }
    }

    /// <summary>
    /// flyozone.com Enzo 3 sayfasındaki renk seçenekleri (Kasım 2026'da okundu).
    /// Kanat iki bölgeden oluşur: Zone 1 (14 renk) ve Zone 2 (9 renk).
    /// Standart renk: Gold Edition = Y/U. Harf kodları ve RGB değerleri siteden;
    /// Türkçe adlar açıklama amaçlıdır (site ad vermiyor).
    /// </summary>
    public static class OzoneColours
    {
        public const string StandardZone1 = "Y";
        public const string StandardZone2 = "U";

        public static readonly OzoneColour[] Zone1 =
        {
            new OzoneColour("R", "Kırmızı", 254, 0, 6),
            new OzoneColour("O", "Turuncu", 255, 147, 4),
            new OzoneColour("U", "Altın", 255, 203, 0),
            new OzoneColour("Y", "Sarı", 255, 253, 54),
            new OzoneColour("H", "Limon yeşili", 198, 244, 43),
            new OzoneColour("X", "Turkuaz", 8, 164, 178),
            new OzoneColour("I", "Petrol mavisi", 0, 138, 181),
            new OzoneColour("B", "Lacivert", 25, 0, 210),
            new OzoneColour("A", "Gri mavi", 80, 109, 133),
            new OzoneColour("P", "Mor", 149, 1, 208),
            new OzoneColour("W", "Beyaz", 255, 255, 255),
            new OzoneColour("G", "Gri yeşil", 115, 134, 111),
            new OzoneColour("L", "Açık mavi", 6, 151, 222),
            new OzoneColour("T", "Pembe", 235, 52, 157),
        };

        public static readonly OzoneColour[] Zone2 =
        {
            new OzoneColour("R", "Kırmızı", 254, 0, 6),
            new OzoneColour("O", "Turuncu", 255, 147, 4),
            new OzoneColour("U", "Altın", 255, 203, 0),
            new OzoneColour("Y", "Sarı", 255, 253, 54),
            new OzoneColour("H", "Limon yeşili", 198, 244, 43),
            new OzoneColour("I", "Petrol mavisi", 0, 138, 181),
            new OzoneColour("A", "Gri mavi", 80, 109, 133),
            new OzoneColour("W", "Beyaz", 255, 255, 255),
            new OzoneColour("L", "Açık mavi", 6, 151, 222),
        };

        public static OzoneColour Find(OzoneColour[] list, string code, string fallback)
        {
            for (int i = 0; i < list.Length; i++)
                if (list[i].code == code) return list[i];
            for (int i = 0; i < list.Length; i++)
                if (list[i].code == fallback) return list[i];
            return list[0];
        }

        /// <summary>Kask renkleri (genel seçenekler).</summary>
        public static readonly OzoneColour[] Helmet =
        {
            new OzoneColour("R", "Kırmızı", 215, 40, 30),
            new OzoneColour("O", "Turuncu", 240, 130, 20),
            new OzoneColour("Y", "Sarı", 245, 215, 40),
            new OzoneColour("G", "Yeşil", 60, 160, 70),
            new OzoneColour("B", "Mavi", 35, 90, 200),
            new OzoneColour("W", "Beyaz", 240, 240, 240),
            new OzoneColour("A", "Gri", 120, 125, 130),
            new OzoneColour("K", "Siyah", 25, 25, 28),
        };

        public static OzoneColour GetHelmet(string code) { return Find(Helmet, code, "R"); }

        /// <summary>Yedek paraşüt renkleri (genel seçenekler; varsayılan turuncu).</summary>
        public static readonly OzoneColour[] Reserve =
        {
            new OzoneColour("Y", "Sarı", 238, 204, 40),
            new OzoneColour("O", "Turuncu", 245, 107, 23),
            new OzoneColour("W", "Beyaz", 247, 247, 242),
            new OzoneColour("R", "Kırmızı", 214, 40, 34),
            new OzoneColour("L", "Açık mavi", 60, 160, 225),
            new OzoneColour("G", "Yeşil", 70, 170, 80),
        };

        public const string DefaultReserve = "O";
        public static OzoneColour GetReserve(string code) { return Find(Reserve, code, DefaultReserve); }

        public static OzoneColour GetZone1(string code) { return Find(Zone1, code, StandardZone1); }
        public static OzoneColour GetZone2(string code) { return Find(Zone2, code, StandardZone2); }
    }
}
