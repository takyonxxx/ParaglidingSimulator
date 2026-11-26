using UnityEngine;

namespace ParaglidingSim
{
    /// <summary>Ozone Enzo 3 bedenleri (kılavuz: Technical Specifications, s.28).</summary>
    public enum Enzo3Size { XXS = 0, XS = 1, S = 2, M = 3, L = 4, XL = 5 }

    /// <summary>Bir bedenin kılavuzdaki teknik verileri.</summary>
    [System.Serializable]
    public struct Enzo3SizeSpec
    {
        public string name;
        /// <summary>XXS'e göre doğrusal ölçek oranı (CCC Canopy Measurements tablosu).</summary>
        public float scaleRatio;
        public float projectedAreaM2;
        public float flatAreaM2;
        public float projectedSpanM;
        public float flatSpanM;
        public float rootChordM;
        public float gliderWeightKg;
        public float minFlightWeightKg;
        public float maxFlightWeightKg;
        /// <summary>CAD açıklık değeri (mm) - CCC ölçüm tablosu.</summary>
        public float cadSpanMm;
        /// <summary>Hat mukavemet hesabına göre izin verilen azami ağırlık (kg).</summary>
        public float lineLoadLimitKg;

        public Enzo3SizeSpec(string name, float scaleRatio, float projectedAreaM2, float flatAreaM2,
            float projectedSpanM, float flatSpanM, float rootChordM, float gliderWeightKg,
            float minFlightWeightKg, float maxFlightWeightKg, float cadSpanMm, float lineLoadLimitKg)
        {
            this.name = name;
            this.scaleRatio = scaleRatio;
            this.projectedAreaM2 = projectedAreaM2;
            this.flatAreaM2 = flatAreaM2;
            this.projectedSpanM = projectedSpanM;
            this.flatSpanM = flatSpanM;
            this.rootChordM = rootChordM;
            this.gliderWeightKg = gliderWeightKg;
            this.minFlightWeightKg = minFlightWeightKg;
            this.maxFlightWeightKg = maxFlightWeightKg;
            this.cadSpanMm = cadSpanMm;
            this.lineLoadLimitKg = lineLoadLimitKg;
        }
    }

    /// <summary>
    /// Ozone Enzo 3 kılavuzundan (EN v1.1, Kasım 2025) alınan veriler.
    /// "Kılavuz" etiketli değerler doğrudan kılavuzdandır; "Türetilmiş" etiketliler bu
    /// değerlere uydurulmuş model parametreleridir.
    /// </summary>
    public static class Enzo3Data
    {
        // ---- Kılavuz: genel ----
        public const string ModelName = "Ozone Enzo 3";
        public const string Certification = "CCC (CIVL Competition Class 2016 rev.1)";
        public const int Cells = 101;
        public const int RibsPerSide = 51;
        public const float ProjectedAspectRatio = 5.5f;
        public const float FlatAspectRatio = 7.55f;
        public const int RisersPerSide = 2;

        // ---- Kılavuz: kolonlar (mm, maillon dahil, bütün bedenlerde aynı) ----
        public const float RiserA1Mm = 530f;
        public const float RiserA2Mm = 524f;
        public const float RiserBMm = 518f;
        /// <summary>Trim farkı A1-B (mm).</summary>
        public const float TrimDeltaMm = 12f;
        /// <summary>Tam hızlandırıcıda B-A1 (mm).</summary>
        public const float AccelDeltaMm = 128f;
        /// <summary>Hızlandırıcı toplam hareketi (mm) - CCC üretim limiti.</summary>
        public const float SpeedTravelMm = 140f;
        /// <summary>Sertifikasyon hızının işaretlendiği hızlandırıcı hareketi (mavi etiket, mm).</summary>
        public const float CertifiedSpeedTravelMm = 100f;
        /// <summary>Fren boşluğu: firar kenarı bozulmadan önceki asgari serbest hareket (mm).</summary>
        public const float BrakeFreePlayMm = 100f;
        /// <summary>Türbülansta önerilen aktif uçuş fren miktarı (mm).</summary>
        public const float ActiveFlyingBrakeMm = 200f;
        /// <summary>Test edilen göğüs kayışı genişliği (m); izin verilen aralık 0.44-0.48.</summary>
        public const float ChestStrapM = 0.45f;
        /// <summary>Yük testi normu (G).</summary>
        public const float LoadTestG = 23f;

        // ---- Kılavuz: beden tablosu ----
        // Kanat ağırlıkları flyozone.com'daki güncel tablodan (5.3/5.5/5.6/5.9/6.2/6.4 kg);
        // kılavuz v1.1'de 5.13/5.26/5.58/5.92/6.22/6.4 kg yazıyor.
        public static readonly Enzo3SizeSpec[] Sizes =
        {
            //                 ad     ölçek      izd.A  düz A  izd.b  düz b  kök   kg     min   max   CAD b    hat limiti
            new Enzo3SizeSpec("XXS", 1.00000f, 16.2f, 19.1f,  9.4f, 12.0f, 2.00f, 5.30f,  80f,  90f, 12011f, 117.5f),
            new Enzo3SizeSpec("XS",  1.02522f, 17.2f, 20.3f,  9.7f, 12.4f, 2.05f, 5.50f,  85f,  95f, 12314f, 117.5f),
            new Enzo3SizeSpec("S",   1.07211f, 18.6f, 22.0f, 10.1f, 12.9f, 2.14f, 5.60f,  90f, 105f, 12876f, 117.5f),
            new Enzo3SizeSpec("M",   1.11344f, 20.1f, 23.7f, 10.5f, 13.4f, 2.22f, 5.90f,  95f, 115f, 13373f, 117.5f),
            new Enzo3SizeSpec("L",   1.15782f, 21.7f, 25.7f, 10.9f, 13.9f, 2.31f, 6.20f, 105f, 125f, 13906f, 133.8f),
            new Enzo3SizeSpec("XL",  1.18069f, 22.6f, 26.7f, 11.1f, 14.2f, 2.36f, 6.40f, 115f, 130f, 14181f, 133.8f),
        };

        public static Enzo3SizeSpec Get(Enzo3Size size)
        {
            int i = Mathf.Clamp((int)size, 0, Sizes.Length - 1);
            return Sizes[i];
        }

        // ---- Kılavuz: XXS referans hat boyları (mm, kanopiye kadar, kolon hariç) ----
        // Diğer bedenler ölçek oranı ile doğrudan ölçeklenir.
        /// <summary>A sırası (Aa bağlantısı). Son ikisi stabilo.</summary>
        public static readonly float[] LinesA_XXS =
            { 6995, 6887, 6858, 6909, 6794, 6662, 6599, 6624, 6401, 6358, 6278, 6277, 6222, 6228, 6119, 6097 };
        /// <summary>A sırasının ikinci bağlantısı (Ab), iç 8 hat.</summary>
        public static readonly float[] LinesAb_XXS =
            { 6979, 6870, 6842, 6894, 6781, 6649, 6587, 6614 };
        /// <summary>B sırası. Son ikisi stabilo.</summary>
        public static readonly float[] LinesB_XXS =
        {
            6995, 6949, 6864, 6861, 6836, 6829, 6864, 6889, 6810, 6762, 6665, 6659, 6612,
            6598, 6618, 6641, 6450, 6393, 6377, 6310, 6313, 6272, 6280, 6123, 6123
        };
        /// <summary>C bağlantıları (yalnızca iç 4).</summary>
        public static readonly float[] LinesC_XXS = { 7100, 7057, 6975, 6970 };
        /// <summary>Fren hatları (K).</summary>
        public static readonly float[] LinesK_XXS =
            { 7895, 7638, 7453, 7380, 7192, 7080, 7047, 7122, 6919, 6840, 6794, 6750, 6853 };

        // ---- Kılavuz: XXS CAD kaburga ölçüleri (mm) ----
        public const float ChordRib1Mm = 1995f;
        public const float ChordRib3Mm = 1991f;
        public const float ChordRib20Mm = 1771f;
        public const float ChordRib22Mm = 1727f;
        public const float ChordRib46Mm = 824f;
        public const float HalfTrailingEdgeMm = 6182f;

        // Bağlantı noktalarının hücum kenarından veter oranı (CAD tablosundan hesaplandı).
        // Kaburga 3 / 20 / 46 için.
        public static readonly float[] TabRibs = { 3f, 20f, 46f };
        public static readonly float[] TabAa = { 0.1361f, 0.1361f, 0.1553f };
        public static readonly float[] TabAb = { 0.1808f, 0.1813f, 0.1813f };
        public static readonly float[] TabB = { 0.5550f, 0.5641f, 0.6553f };
        public const float TabC = 0.6720f;
        /// <summary>Hava girişi (SharkNose) üst ve alt kenarı, veter oranı.</summary>
        public const float InletTop = 0.0377f;
        public const float InletBottom = 0.0477f;

        // ---- Türetilmiş: XXS planform modeli ----
        // veter(s) = C0 * (1 - (s / (b/2 * (1+Eps)))^P)^Q ; hücre genişliği uca doğru doğrusal daralır.
        // Kaburga 3/20/22/46 veterlerine, CAD alanına (AR 7.61) ve yarım firar kenarı boyuna uydurulmuştur.
        public const float PlanC0 = 1.996f;
        public const float PlanP = 1.8914f;
        public const float PlanQ = 0.4974f;
        public const float PlanEps = 0.02062f;
        /// <summary>Uç hücre genişliği = merkez * (1 - CellTaper).</summary>
        public const float CellTaper = 0.4272f;
        /// <summary>Hücum kenarının uca doğru geriye kayma oranı (veter farkının kesri).</summary>
        public const float LeadingEdgeSweep = 0.325f;

        // ---- Türetilmiş: XXS kemer (ark) modeli ----
        /// <summary>Elips yayının uçtaki parametre açısı (derece).</summary>
        public const float ArcTipParamDeg = 88f;
        /// <summary>Karabinadan kanopi tepesindeki B bağlantısına yükseklik (m), kolon dahil.</summary>
        public const float ArcTopHeightXXS = 7.42f;
        /// <summary>Merkezde B bağlantısının karabinaya göre geri mesafesi (m). A1/B1 hat boylarından.</summary>
        public const float CenterBTabAftXXS = 0.30f;

        // ---- Kılavuz: malzemeler ----
        public const string ClothUpper = "Dominico DOKDO 30D MF / Porcher 7000 E71";
        public const string ClothLower = "Porcher 7000 E71";
        public const string ClothRibs = "Porcher 9017 E29 / Porcher 7000 E91";
        public const string LinesRiser = "Edelrid 8000U 360/190/130/050kg - Liros DSL 140kg";
        public const string LinesMiddle = "Edelrid 8000U 190/130/090/070/050/025kg";
        public const string LinesUpper = "Edelrid 8000U 130/090/070/050/025kg";
        public const string RiserWebbing = "12mm zero stretch polyester";

        public static float Interp3(float rib, float[] values)
        {
            if (rib <= TabRibs[0]) return values[0];
            if (rib >= TabRibs[2]) return values[2];
            if (rib <= TabRibs[1])
                return Mathf.Lerp(values[0], values[1], (rib - TabRibs[0]) / (TabRibs[1] - TabRibs[0]));
            return Mathf.Lerp(values[1], values[2], (rib - TabRibs[1]) / (TabRibs[2] - TabRibs[1]));
        }
    }
}
