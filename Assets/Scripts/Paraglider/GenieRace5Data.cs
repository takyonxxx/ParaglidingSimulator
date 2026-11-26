using UnityEngine;

namespace ParaglidingSim
{
    /// <summary>GIN Genie Race 5 bedenleri (gingliders.com).</summary>
    public enum GenieRace5Size { XS = 0, S = 1, M = 2, L = 3, XL = 4 }

    [System.Serializable]
    public struct GenieRace5Spec
    {
        public string name;
        /// <summary>Pilot boyu aralığı (cm). XS için alt sınır verilmemiştir (&lt;160).</summary>
        public float pilotMinCm;
        public float pilotMaxCm;
        public float weightKg;
        public float rescueVolumeCm3;
        public float carabinerDistanceCm;
        public float seatWidthCm;
        public float seatLengthCm;
        public float ballastLitres;
        /// <summary>Tahmini toplam gövde boyu (m) - üretici vermiyor.</summary>
        public float bodyLengthM;

        public GenieRace5Spec(string name, float pilotMinCm, float pilotMaxCm, float weightKg, float rescueVolumeCm3,
            float carabinerDistanceCm, float seatWidthCm, float seatLengthCm, float ballastLitres, float bodyLengthM)
        {
            this.name = name;
            this.pilotMinCm = pilotMinCm;
            this.pilotMaxCm = pilotMaxCm;
            this.weightKg = weightKg;
            this.rescueVolumeCm3 = rescueVolumeCm3;
            this.carabinerDistanceCm = carabinerDistanceCm;
            this.seatWidthCm = seatWidthCm;
            this.seatLengthCm = seatLengthCm;
            this.ballastLitres = ballastLitres;
            this.bodyLengthM = bodyLengthM;
        }
    }

    /// <summary>
    /// GIN Genie Race 5 yarış harnesi verileri.
    /// Boy aralığı, ağırlık ve kurtarma hacmi: gingliders.com ürün sayfası.
    /// Karabina mesafesi, oturak ölçüleri, balast hacmi: kullanım kılavuzu v1.0 (XS-L; XL için L değerleri varsayıldı).
    /// Gövde boyu ve dış kesit ölçüleri üretici tarafından verilmez; modelde tahminidir.
    /// </summary>
    public static class GenieRace5Data
    {
        public const string ModelName = "GIN Genie Race 5";
        public const string Certification = "EN / LTF / CE";
        /// <summary>Azami askı yükü (kg) - kılavuz: 120 daN.</summary>
        public const float MaxClipInWeightKg = 120f;
        public const string Protector = "9 cm Neo-Koroyd";
        public const int RescueContainers = 2;
        public const float RescueBridleMm = 1220f;
        public const float BackPocketLitres = 30f;

        public static readonly GenieRace5Spec[] Sizes =
        {
            //                 ad    boy min/max  kg     kurtarma  karab. otur.en otur.boy balast gövde
            new GenieRace5Spec("XS", 150f, 160f, 7.07f,  9800f, 44f, 31f, 43f, 10.0f, 2.50f),
            new GenieRace5Spec("S",  160f, 175f, 7.37f,  9800f, 45f, 32f, 44f, 10.0f, 2.63f),
            new GenieRace5Spec("M",  170f, 185f, 7.68f,  9800f, 45f, 33f, 45f, 10.0f, 2.73f),
            new GenieRace5Spec("L",  180f, 190f, 8.08f, 11000f, 47f, 35f, 47f, 10.5f, 2.80f),
            new GenieRace5Spec("XL", 190f, 200f, 8.13f, 11000f, 47f, 35f, 47f, 10.5f, 2.90f),
        };

        public static GenieRace5Spec Get(GenieRace5Size size)
        {
            int i = Mathf.Clamp((int)size, 0, Sizes.Length - 1);
            return Sizes[i];
        }
    }
}
