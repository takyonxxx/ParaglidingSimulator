# ParaglidingSim — çalışma notları

Bu dosya projede çalışan bir sonraki oturum içindir: projenin ne olduğu, nasıl çalışıldığı, neyin doğrulanmadığı.
Kullanıcıya dönük özet `README.md` içindedir.

## Kullanıcı ve çalışma biçimi

- Kullanıcı Türkçe yazar; **bütün yanıtlar Türkçe** olmalı. Kod içi yorumlar da Türkçedir.
- Kullanıcı yamaç paraşütü pilotudur; fiziğin "gerçek" olmasını ister, sık sık gerçek kanat fotoğrafı ve ekran
  görüntüsü atar. Bir şey sorduğunda ("olur mu, önce söyle") önce yanıt bekler, sonra uygulama.
- **Commit yalnızca istenince yapılır; push asla yapılmaz.** Kullanıcı GitHub Desktop ile kendi gönderir
  (uzak depo: `https://github.com/takyonxxx/ParaglidingSimulator.git`).
- Oturum dışına bildirim gönderilmez.
- Görsel sonuçları ben göremem: kullanıcı ekran görüntüsü atar. Bir değişikliği "oyunda görmedim" diye açıkça
  belirtmek gerekir; gölgelendiriciler ve ses önceden sınanamaz.

## Derleme ve doğrulama

- Unity **6000.6.11f1**, URP, yeni Input System, arayüz IMGUI (`OnGUI`). Sahne: `Assets/Scenes/Main.unity`.
- Unity yalnızca penceresi öne gelince derler. `Logs/BuildRequest.flag` dosyası bırakılırsa
  `Assets/Editor/BuildTools.cs` alan yeniden yüklenince `Build/ParaglidingSim.exe` üretir; sonuç
  `Logs/BuildResult.txt` içine yazılır. (`Logs` ve `Build` depoda yoktur; taze klonda klasörü elle oluştur.)
- **Derleme kontrolü Unity olmadan** Unity'nin kendi Roslyn derleyicisiyle yapılır:

  ```bash
  E="/c/Program Files/Unity/Hub/Editor/6000.6.11f1/Editor/Data"
  "$E/DotNetSdk/dotnet.exe" "$E/DotNetSdk/sdk/8.0.318/Roslyn/bincore/csc.dll" -nologo -nostdlib -target:library \
    -langversion:9 -nowarn:CS1701,CS1702,CS0649,CS0414,CS0219,CS0162 -out:check.dll \
    -r:<Build/ParaglidingSim_Data/Managed içindeki her dll, Assembly-CSharp.dll hariç> Assets/Scripts/Paraglider/*.cs
  ```

  Başvuru dll'leri bir kez derlenmiş oyundan gelir; taze klonda önce Unity ile bir kez derlemek gerekir
  (ya da `Library/ScriptAssemblies` ve Unity kurulumundaki dll'ler kullanılır).
- Düzenleme yöntemi: kabukta heredoc Türkçe karakter ve tırnakta bozuluyor. Çok satırlı değişiklikler için geçici
  klasöre bir Python yama betiği yazılır (`rep(s, eski, yeni)` ve `assert s.count(eski) == 1`), `python -I` ile
  çalıştırılır. Küçük değişiklikler doğrudan düzenleme aracıyla yapılır.
- `Mathf.SmoothStep(a, b, t)` GLSL `smoothstep` DEĞİLDİR; `SimEnvironment.Step(a, b, x)` GLSL biçimli yardımcıdır.
- Sahnedeki kanat nesnesinde alan değerleri kayıtlı değildir; renk ve yazı seçenekleri `[System.NonSerialized]`
  tutulur ki koddaki varsayılan her açılışta geçerli olsun (editörde açık sahne eski değeri ezer).

## Mimari (hepsi `Assets/Scripts/Paraglider/`)

| Dosya | İçerik |
|---|---|
| `Enzo3Data.cs`, `GenieRace5Data.cs`, `Enzo3Geometry.cs` | Yayımlanmış kanat / harness verisi, parametrik geometri, `CanopyState` (kapanma, önden, stol, çırpınma, duruş) |
| `ParagliderWing.cs` | Kanopi, hatlar, harness, pilot ağları; renk deseni dokusu; alt yüzey yazıları ve amblem |
| `FlightSim.cs` | Uçuş modeli: hız poları, sarkaç yatış, stol / spin / spiral, hava örnekleme, kapanma tetikleme, hazır hareketler, yedek paraşüt, iniş |
| `WingManeuvers.cs` | Kapanma / stol senaryoları, zorluk, biçimin sürekli (sıçramasız) değişmesi |
| `Atmosphere.cs` | `AirModel` (rüzgâr, darbe, termik, türbülans, hava durumu, CB, yağmur), güneş ve gök, bulutlar, termik sütunları, `VarioAudio` (vario + rüzgâr / kanat sesi) |
| `SimEnvironment.cs` | Gerçek arazi (Ölüdeniz DEM), deniz, doku, yerleşimler, oteller, teleferik, ağaçlar, başlangıç noktası |
| `ParagliderShowcaseUI.cs`, `Loc.cs` | Panel, göstergeler, sanal çubuklar, yardım; Türkçe -> İngilizce sözlük (`L.T("...")`) |
| `ReserveChute.cs`, `DustPuff.cs`, `OrbitCamera.cs`, `WingColorScheme.cs`, `CreditSplash.cs` | Yedek paraşüt, iniş tozu, kamera, renkler, açılış yazısı |

Gölgelendiriciler `Assets/Resources/Paraglider/` içindedir (Resources sayesinde derlemeye girer; desteklenmezse
kod eski malzemeye düşer): `TerrainHaze`, `Water`, `SoftCloud`, `SunDisc`, `Sky`. `AirGlow.mat` saydam ışıksız malzemedir
(çalışma anında saydamlık anahtarı açmak derlenmiş oyunda işe yaramaz, bu yüzden hazır varlık).
Ortak gölgelendirici değerleri betikten gelir: `_PgSunDir`, `_PgSunLight`, `_PgHaze`, `_PgCloudOffset`,
`_PgCloudShadow`, `_PgCloudCover`, `_PgZenith`.

## Dünya: Ölüdeniz – Babadağ

- Harita 12 x 12 km, merkez 36.540° K, 29.150° D; +x doğu, +z kuzey, y = deniz seviyesinden metre. Ağ 400 hücre (30 m).
- Yükseklik `Assets/Resources/Paraglider/OludenizDem.bytes`: 401 x 401, 16 bit küçük uçlu,
  değer = (yükseklik + 50) x 20. `Tools/dem_game.py` AWS "Terrain Tiles" karolarından (zoom 12, x 2378-2380,
  y 1600-1602) üretir; deniz dibi (kıyıdan uzaklaştıkça derinleşen) orada eklenir.
- Bilinen noktalar (yerel x, z): Babadağ zirvesi 2730, -1080 (veride 1937 m); 1700 m pisti 1800, -90;
  başlangıç 1775, -92 (tam pistin üstü, yön 265° = pistin baktığı yön, yerden 60 m = ~1765 m irtifa); Ölüdeniz -2310, 900; Hisarönü -1520, 3667;
  Ovacık 179, 4556; teleferik iki bölüm: pistten sırtın en sivri hattı boyunca (312°) 1200 m ara istasyonuna (495, 1085), oradan
  288° yönünde alt istasyona (-1400, 1700; ~255 m). Kullanıcı önceki üç güzergâhı (324°, 284°, 321°+293°) reddetti
  ("sağda / solda kaldı"); bu dördüncüsü henüz onaylanmadı. Antenler hatta 350 m'den yakına konmaz.
- **Gerçek olan:** arazi biçimi, kıyı, yerleşimlerin yeri. **Üretilmiş olan:** bitki örtüsü (yüksekliğe / eğime
  göre renk), binalar, oteller, yollar, deniz dibi, teleferik güzergâhı ve bina biçimleri, pistin tam yeri
  (veride 1700 m'deki en düz sırt noktası seçildi).
- Harita dışı (veri yok) `RawHeightAndGully` içinde üretilir: merkezden 190-310° yönleri deniz (kıyı kenardan
  350-1500 m açıkta), gerisi kara (tepeler, uzakta dağlar, 46 km'ye kadar; `BuildSkirt` ağı ve kendi dokusu).
  Gerçeğe uygun olması için daha geniş alanın yükseklik verisi indirilmeli (kullanıcıdan indirme izni gerekir).
- Arazi dokusu satırları `Parallel.For` ile hesaplanır (açılış süresi); olmazsa sıraya düşer.
- `SimEnvironment` içindeki göl / baraj kodu (`PickLakes`, `BuildWater`, `ApplyLakes`) artık çalışmaz
  (`PickLakes` hemen döner); temizlenebilir.

## Ufuk, uzak kara / deniz, uydu dokusu (27 Kasım 2026 oturumu)

- Kullanıcının şikâyeti: uzakta kara ve deniz parçaları karışıyor; ufukta yeşilimsi sis var.
- Gök artık kendi gölgelendiricimizdir (`Sky`): tepe `_PgZenith`, ufuk ve ufuk altı tam olarak `_PgHaze`.
  Arazi ve deniz pusu 14 km'den sonra hızla artıp 40 km'de tam pus rengine varır. `Sky` yüklenemezse
  `Atmosphere` eski hazır gökyüzüne düşer.
- Deniz ile kara artık üst üste çizilmez: arazi ve etek, bütün köşeleri su altında (< -1 m) olan kareleri
  çizmez; dış deniz etekle aynı halkalı ağı kullanır (`SkirtRings`, `SkirtPerSide`, `SkirtScale`, `SkirtEdge`)
  ve bütün köşeleri karada olan kareleri çizmez. `Water` gölgelendiricisindeki `Offset 1, 1` kaldırıldı
  (sıyırma açısında uzak denizi dibin arkasına itiyordu). Harita dışında deniz dibi hızla derinleşir.
  Yakın kesme düzlemi 0.5 m.
- **Yüzey nesneleri kapalı** (`SimEnvironment.SurfaceObjects = false`): binalar, oteller, yollar, ağaçlar,
  kayalar, antenler, teleferik ve kalkış tesisi çizilmez; kullanıcı yüzeyde yalnızca uydu görüntüsü istiyor.
  Kod duruyor (`BuildSettlements`, `BuildCableCar`); aşağıdaki "1700 m kalkış alanı" bölümü artık yalnızca
  bayrak açılırsa geçerli.
- **Gerçek veri oyun çalışırken iner** (`SatelliteTiles.cs`; kullanıcı kendi GCS uygulamasında da Esri'yi böyle
  kullanıyor ve bunu istedi). Üç iş, sırayla:
  1. harita dışının (+-52 km) yükseklikleri: AWS Terrain Tiles zoom 11 -> 1041 x 1041 ızgara (100 m);
     `SimEnvironment.SetFarDem` eteği ve dış denizi yeniden kurar, `RawHeightAndGully` harita dışında bunu
     örnekler (kenarda 500 m yumuşak geçiş). Veri yokken eski üretilmiş tepeler çalışır.
  2. harita dışının görüntüsü: Esri zoom 12 -> tek 4096 doku (`SetFarTexture`, etek UV'si +-FarHalf karesi).
  3. haritanın görüntüsü: Esri zoom 17 (2500 karo, ~0,96 m/piksel). Arazi 4 x 4 parçadır (`TerrainChunks`,
     `TerrainMats`), her parçaya 4096 DXT1 doku; pist ve Ölüdeniz iniş alanını içeren parçalar
     (`DetailSpots`) zoom 18 ve 8192 doku ile iner. Karolar çift doğrusal ara değerle yerleştirilir ve yüksek
     kaliteli sıkıştırılır (kullanıcı ilk sürümde "kare kare kutucuklar" gördü: en yakın komşu + hızlı DXT).
     Normaller ızgaradan hesaplanır (parça sınırında dikiş olmasın).
  Hepsi `Application.persistentDataPath/Satellite` altında durur; **depoya konmaz** (Esri karoların yeniden
  dağıtılmasına izin vermiyor). Sonraki açılışta önbellekten okunur. Sol altta ilerleme ve kaynak yazısı var.
  Harita içi yükseklik zaten gerçek veridir (30 m); daha ince açık veri bilmiyorum.
  `Tools/sat_game.py` ve `Resources/OludenizSat.bytes` yolu artık kullanılmıyor (betik silinebilir).
  Bu tur **derlenmedi ve oyunda görülmedi**.
- Bu oturum Linux sanal makinesinde çalıştı, Unity'nin Roslyn derleyicisine erişim yoktu. İlk tur (gök, pus,
  deniz / etek) kullanıcıda derlendi ve "uzaktaki kısımlar düzgün" onayını aldı; `SatelliteTiles.cs` de derlendi ve çalıştı (uydu dokusu ekran
  görüntüsünde göründü). Uçuş modeli düzeltmeleri **derlenmedi**, elle gözden geçirildi.

## Uçuş modeli: Enzo 3 belgelerinden düzeltmeler (27 Kasım 2026)

Kullanıcı Ozone'un Enzo 3 belge paketini verdi (kılavuz v1.1, CCC hat / kolon tabloları, beden başına hat
kontrol tabloları, hat mukavemetleri). **Pakette hız, polar ya da fren yolu verisi yok**; polar hâlâ varsayım.
Kılavuzdaki davranış tariflerine göre `FlightSim.cs` içinde yapılanlar (hiçbiri oyunda sınanmadı):

- Asılma boyu bedene göre: `lineM = ArcTopHeightXXS x ölçek` (XXS 7,42 ... XL 8,76 m). Yatış sarkacının
  frekansı `sqrt(g / lineM)`, kanopinin hava örnekleme yüksekliği ve uç örnekleri (izdüşüm açıklığının yarısı).
- Hızlandırıcı: yarım bara kadar süzülüş kaybının yalnızca %12'si (kılavuz: "belirgin biçimde bozulmaz").
- Kapanmış kanat daha az frenle stola girer (stol freni %80 -> %58).
- B tutamakları iki yandan dibe çekilirse tam stol (kılavuz: B-stol yapılamaz, sert çekiş tam stoldur).
- Paraşütal stol (`_para`, `Parachutal`): stoldayken fren %20-45 arasında tutulursa kanat tepede kalır ama
  uçmaz (ileri ~1 m/s, düşüş ~5 m/s). Çıkış: fren `StallReleaseBrake` (%20) altına ya da hızlandırıcı > %30.
  Eskiden %45'in altı doğrudan çıkıştı. **Eşik tahmin; kullanıcının pilot olarak onayı gerekiyor.**
- Spiral: derinleşme yavaş başlar, kendini besler ("spirale düşmeden önce neredeyse 360° döner"); çok derin
  spiral (> %90, düşüş > 14 m/s) girdi bırakılınca çözülmez, karşı girdi ister.
- Yapılmayan: kuvvet tabanlı (dilimli kanat, iki kütle) model; kulaklar (big ears); kravat; önden kapanmada
  15-20 cm frenle hızlı toparlama ve kapanan tarafı pompalama (WingManeuvers'a bakılmadı).

## Termik denetimi, küçük harita, denize git (27 Kasım 2026)

- Kullanıcı sordu: termikler gerçekten arazi biçimine ve 13:00 güneşine göre mi oluşuyor? Denetim sonucu:
  arazi biçimi evet (gerçek yükseklikten eğim / güneşlenme, sırt-çukur, rüzgâr altı, tetik araması; deniz
  elenir). Güneş: kaynak seçimi sabit 14:00 güneşiyle yapılıyordu -> artık o anki saat (açılışta 13:00 = güneş
  öğlesi); güneş modelinin enlemi 38° idi -> 36,54°. Yüzey örtüsü (kuruluk / orman) üretilmiş gürültüydü ->
  uydu görüntüsü indiyse zoom 12 karolarının renginden okunur (`SatelliteTiles.ReadLandCover` ->
  `SimEnvironment.ClassifyCover` -> `Cover`). Sınıflama görüntünün kendi dağılımına göredir (yalnızca kara
  hücrelerinin parlaklık ve yeşillik yüzdelikleri): orman = koyu yarı + ortalamadan yeşil; kuru = parlak yarı +
  ortalamadan az yeşil, ayrıca en parlak %10. İlk sürüm sabit eşik kullanıyordu ve arazinin %58'ini orman,
  %11'ini kuru sayıyordu (kasaba ve çıplak yamaç bile kuru çıkmıyordu); yeni kural önbellekteki gerçek karolarla
  Python'da denendi: orman 0,39, kuru 0,23, Ovacık / Hisarönü ve Babadağ'ın çıplak yamacı kuru çıkıyor. Oyunda
  `Player.log` içinde "Yüzey örtüsü (uydu görüntüsünden): ..." satırı ortalamaları yazar. Yamaç gölgesi hâlâ
  ormana kayabilir. İlk açılışta
  (görüntü inmeden) eski kural çalışır; termikler oturum içinde yeniden seçilmez. Özet `Player.log` içinde
  "Termik kaynakları: ..." satırında.
- "Simülatörü başlat" saati `AirModel.StartHour` değerine alır (ayarlar panelinde "Başlangıç saati", varsayılan
  13:00); mevsim temmuz ortasıdır (`DeclinationDeg` 21,5°). Saat gerçek hızda akar. Güneş 15 dakika
  ilerleyince (ya da saat sürgüsü oynayınca) `BuildThermals(true)` kaynakları o anki güneşle yeniden seçer;
  `MergeThermals` yerinde kalanı korur, seçilmeyeni söndürüp (45 s + bulutun dağılması) yeni kaynağa taşır
  (`Thermal.fade / retiring / hasNext`). Hiçbir termik çalışırken yer değiştirmez.
- Bulut tabanı konuma bağlı (`AirModel.CloudBaseAt`): kıyıda 2500-3200 m (saate göre), iç kesime (kuzeydoğu)
  doğru +800 m, üst sınır 4000 m. Her termiğin tavanı ve bulutu kendi kaynağının üstündeki tabana göredir.
- Çubuk ile hazır hareket aynı tepkiyi versin diye: fren farkı %35-62 arasında pilot o yana kendiliğinden
  ağırlık verir (`lean`, `FlightSim` dönüş bölümü); hazır wingover'ın ritmi uçuş modelinin sarkaç frekansını
  kullanır (beden boyu). Çubuk eğrisi (expo) duruyor: %70 fren için çubuk ~%84 çekilmeli.
- Kurtarma zorlaştırıldı (kullanıcı: "fren basınca hemen düzeliyor"): stol çıkışında erken / fazla fren yeniden
  stol; öne atılma frenle daha yavaş söner; spin çıkışı için fren %25'in altına, dönüş daha geç durur; spiral
  karşı girdiyle 3-6 s'de çözülür, sert çıkış öne atılma yapar. Katsayılar tahmin, pilot onayı bekliyor.
- `MiniMap.cs`: panelde "Harita" düğmesi; sağda 300 px, kuzey yukarı, uzak uydu dokusundan 12 x 12 km,
  paraşüt oku, altında enlem / boylam ve irtifa.
- "Denize git (Belcekız)": `SimEnvironment.SeaOffBelcekiz` kumsala (36.5497 K, 29.1245 D; koordinat bellekten,
  doğrulanmadı) en yakın kıyıyı yükseklik verisinden bulur, 200 m açığa, 1000 m irtifaya, kıyıya dönük koyar.
- Derlenmedi, oyunda görülmedi.

## 1700 m kalkış alanı (kullanıcının fotoğraflarından)

> Şu an çizilmiyor: `SimEnvironment.SurfaceObjects = false` (yüzeyde yalnızca uydu görüntüsü). Aşağıdakiler
> bayrak açılırsa geçerlidir.

- Pist tam denize (265°, `PadHeadingDeg`) bakan açık renkli beton eğik düzlemdir (68 x 64 m), ortasında pusula gülü; arkasında taş
  döşeli hazırlık alanı, onun arkasında boyunca ahşap restoran + teras, kuzey ucunda iki katlı bölüm.
- Teleferik üst istasyonu (koyu çatı, kırmızı duvar) pistin sağ ön çaprazında, sırtın burnundadır; denizden
  bakınca istasyon solda (kuzeyde), pist ortada, dağ sağda yükselir.
- Pistin arkasından telesiyej zirve yönüne (üst pistlere) çıkar.
- Hepsi `SimEnvironment.BuildCableCar` içindedir; ölçüler ve yerleşim fotoğraflardan gözle alındı, onaylanmadı.

## Kanat görünümü (kullanıcının fotoğraflarından)

- Varsayılan renkler kırmızı / sarı (Zone 1 hücum kenarı, Zone 2 firar kenarı). Renk sınırı doku ile çizilir:
  ortada sivri V, her yarıda ~%57'de tek boynuz (`PatternEta` / `PatternU`).
- Alt yüzey varsayılan beyaz; üst desen içinden soluk görünür, hücum kenarı şeridi ve uçlar renkli. Gerçek
  saydamlık yok.
- Alt yüzey yazıları dolu "bıçak darbesi" harflerdir (`BladeGlyphs`, `WordGlyphs`, `OzoneEmblem`), kumaşla birlikte
  buruşur. Pilotun sağ ucunda ENZO 3, sol ucunda amblem + OZONE, ortada amblem (önde) + OZONE (arkada).
  Harflerin üstü iki uçta da kanat ortasına bakar; yön denemesi ayna görüntüsünü önler (işareti `> 0`).
  **Bu yönler kullanıcı tarafından son haliyle onaylanmadı**; panelde iki "çevir" kutusu geçici olarak duruyor.

## Doğrulanmış durum (27 Kasım 2026, masaüstü Windows makinesi)

- Öbür makineden gelen dört commit (uydu dokusu, gök, uçuş modeli düzeltmeleri, termik yenileme, küçük harita, VR
  ve Android altyapısı) burada Unity ile derlendi (`Logs/BuildResult.txt`: 18:24, 0 hata) ve oyun hatasız açıldı
  (`Player.log` temiz). Uydu önbelleği bu makineye indi (112 MB). Yani yukarıda "derlenmedi" diye geçen
  masaüstü tarafı derleniyor; **davranışı ve görüntüsü hâlâ kullanıcı onayı bekliyor**. VR ve Android APK
  derlemeleri denenmedi.
- Makinenin ekran kartı tümleşik (Intel UHD 630); kullanıcı bunu sorun etmiyor, kare hızı ölçülmedi.
- `Claude outputs/` (12 ekran görüntüsü) depodan silindi. `ozoneenzo3.zip` kullanıcının isteğiyle depoda kalıyor
  (üreticinin herkese açık belgeleri).

## Doğrulanmamış / açık konular

- Son turlardaki değişikliklerin hiçbirini oyunda görmedim: Ölüdeniz arazisi, deniz, oteller, teleferik ve tesis,
  doku çözünürlüğü (2048), bulut yumuşatma, güneş diski, hava durumu / CB / çisenti, rüzgâr ve kanat sesleri,
  açılış yazısı (kurulum yazının arkasına alındı: `SimEnvironment.Init` -> `CreditSplash.Begin(Build)`).
- Kullanıcının bildirdiği, çözüldüğü doğrulanmayan: ufukta sarı-yeşil bant (ışık rengi beyaza çekildi), güneşin
  beyaz görünmesi (ayrı sarı disk eklendi).
- Açılış süresi ve kare hızı ölçülmedi (2048 doku, ~1.500 bina, 13.000 ağaç, daha ince bulut ağı).
- Halat, direk ve binalarla çarpışma yok. Suya iniş normal iniş gibi işlenir (toz çıkar).
- Fizik katsayılarının çoğu elle ayarlanmış tahmindir; yalnızca trim hızı ve süzülüş oranı gerçek bir uçuş kaydıyla
  karşılaştırıldı.

## VR: Meta Quest 2 / 3 (1. aşama; derlenmedi, gözlükte görülmedi)

- Hedef: gözlükte bağımsız APK, el takibi + kumanda yedeği, menü gözlükte.
- Gözlükteki arayüz `VRMenu.cs` (ana derlemede, XR'a bağlı değil; el bilgisi `VRBridge` üzerinden): koltuğa bağlı
  gösterge (her zaman), dokunmatik menü (Uçuş / Hareketler / Hava / Kanat; sürgü yerine - / + düğmeleri) ve harita.
  Düğmeye parmak ucu (ya da kumanda ucu) yüzeyden geçince basılır; menü açıkken eller fren sayılmaz.
  Gölgelendirici `Resources/Paraglider/VRPanel.shader`, yazılar eski `TextMesh` (yerleşik `LegacyRuntime.ttf`).
  Eksik: beden / renk seçimi, yardım penceresi, rüzgâr ve termik kadranları. Panel konumları ve ölçüleri tahmindir.
  Menüye yeni eklenen yazıların İngilizcesi `Loc.cs` içinde yok (Türkçe kalır).
- `Assets/Scripts/VRBridge/` (`ParaglidingSim.VRBridge`): statik `VRBridge` köprüsü. `Assets/Scripts/ParagliderVR/`
  (`ParaglidingSim.VR`): `VRRig`. XR Hands paketi varsa `PG_XR_HANDS` tanımlanır; yoksa yalnız kumanda çalışır.
  Paketler `manifest.json` içine yazıldı (bu editörün önerdiği sürümler): `com.unity.xr.openxr` 1.18.0,
  `com.unity.xr.hands` 1.9.0, `com.unity.xr.management` 4.7.0. XR Hands kurulunca `PG_XR_HANDS` tanımlanır ve
  `VRRig` içindeki el takibi kodu ilk kez derlenir (**o yol daha önce hiç derlenmedi**). Elle yapılması
  gerekenler: Project Settings > XR Plug-in Management > Android sekmesinde OpenXR, altında "Meta Quest Support"
  ve "Hand Tracking Subsystem". Masaüstü (Standalone) sekmesinde OpenXR işaretlenmemeli, yoksa oyun gözlük arar.
  Masaüstü makinesinde (Windows) Unity'nin **Android Build Support modülü kurulu değil**: Quest / Android APK
  orada derlenemez, Unity Hub'dan eklenmeli.
- Kamera `ParagliderWing.PilotEyeWorld` noktasına oturur; pilot gövdesi **çizilir** (`firstPerson = true`,
  `showPilot = true`), aşağıdaki "Gözlükte birinci şahıs" bölümüne bak.
- Fren = baş yüksekliği - el yüksekliği: `clamp01((fark - 0.05) / 0.55)`, eğri yok. Ağırlık = başın yana eğilmesi.
  Sağ çubuk = hızlandırıcı, A = başlat / durdur, sol Y ya da iki eli 1 sn birleştirmek = menü, sol X = yeniden ortala.
  Bu eşikler tahmindir, gözlükte ayarlanmalı.
- Beş gölgelendiriciye tek geçişli stereo makroları eklendi. Uydu parça önbelleği biçimden bağımsız (`.fmt` yan dosyası;
  Quest'te ETC2 / ASTC). `BuildTools.BuildQuest` (menü ya da `Logs/BuildQuestRequest.flag`) -> `Build/ParaglidingSimQuest.apk`.
- Açık: Quest'te bellek ve kare hızı (16 uydu parçası, 52 km etek, bulutlar), çalışma anında `Texture2D.Compress`'in
  Android'de ne ürettiği, gözlükte yükleme ilerleme yazısının (IMGUI) görünmemesi.

## Gözlükte birinci şahıs (27 Kasım 2026; Quest 2'de çalışıyor, son hali gözlükte onaylanmadı)

- Quest APK bu makinede derleniyor (Android Build Support kuruldu) ve gerçek VR uygulaması olarak açılıyor;
  eller algılanıyor. `Assets/Editor/QuestXrSetup.cs` OpenXR yükleyicisini ve özellikleri (Meta Quest, el takibi,
  `metahandmeshdata` yalnızca el izni manifestte çıksın diye) koddan açar; `BuildQuest` bunu çağırır. Elle ayar
  gerekmez. Derleme günlüğündeki OpenXR doğrulama `NullReferenceException`'ı zararsızdır.
- **Unity gözlük görüntüsünü kameranın yerel duruşundan çizmez**: gözlüğün ham baş duruşunu kameranın ÜST
  nesnesine uygular. Ortalama / kaydırma bu yüzden `VRRig._track` (izleme uzayı) üzerinde yapılır.
- **Görüş sanal başa kilitlidir** (`VRRig.ApplyHead`): bakış yönü gözlükten, gözün yeri gövdeden gelir
  (`PilotEyeWorld` + `VRBridge.EyeOffset`: boyun ekseni çevresinde dönüş, aşağı kayma en çok 6 cm). Gerçek baş
  konumu kullanılınca göz gövdeden 20-30 cm uzaklaşıyor, kollar yarım, gövde eksik görünüyordu. Bedeli: öne /
  yana eğilince görüntü kaymaz. Ağırlık kaydırma hâlâ gerçek başın yana kaymasından okunur.
- **Asıl "vücut eksik" nedeni yakın kesme düzlemiydi:** `SimEnvironment` arazi kurulurken kameraya 0,5 m yazıyor
  ve bu `VRRig`'in ayarından SONRA çalışıyor; gözün yarım metre yakınındaki her şey (göğüs, omuz, üst kol)
  çizilmiyor, ön kol ve bacaklar kesik görünüyordu. Artık gözlükte yazılmaz ve `VRRig` her karede 4 cm'ye
  zorlar. Bundan önce yapılan "pilotu geri çek" ayarları bu hatayı telafi etmeye çalışıyordu; fazla gelebilir.
- **Bütün malzemeler çift yüzlüdür** (`_Cull 0`): göz bir parçaya yakın kesme düzleminden (4 cm) fazla yaklaşırsa
  parça kesilir ve İÇİ görünür ("içim gözüküyor" şikâyeti). Birinci şahısta göze yakın parçalar bu yüzden yok ya
  da alçak: baş, kask, boyun, yaka ve omuz çubuğu çizilmez; göğüs yassı elipsoiddir; kozanın kokpit arkasındaki
  üst yarısı çizilmez; bacakları kucak örtüsü (neopren yaka) kapatır (açıkta "çok uzun" görünüyorlardı).
- Birinci şahısta pilot gövde boyunca geride (`PilotBackT` 0,12) oturur, yükseltilmez (`PilotUpRef` 0: kullanıcı
  kolonları ve sıfır fren elini daha yukarıda istedi), göz omuz hattının önündedir; eller 6 cm öne alınır
  (`fpForward`), sıfır frende el makaranın 7 cm altındadır. Gerçek elde sıfır fren = el göz hizasının 5 cm üstü
  (`VRRig.BrakeZeroAboveM`). Alet paneli birinci şahısta göğsün 5-10 cm önünde, alçakta, düz siyah bir yastıktır
  (`CockpitT` / `CockpitRef` özellikleri; alet kutuları çizilmez). Gösterge kokpit panelinin üstündedir
  (`CockpitPanelWorld`, `VRMenu.UpdateHud`), harness'e sabittir. Panel renkleri opaktır.
- Sonraki tur (gözlükte görülmedi): `PilotUpRef` -0,07 (kolonlar daha yukarıda), `CockpitRef` 0,185, panel 38 x 23 cm,
  B tutamağı kolonun %74'ünde. Kokpit panelinde iki dokunmatik düğme var (`VRMenu.HudBtn`: BAŞLAT / DURDUR, MENÜ);
  el panele uzanırken o elin freni donar (`VRBridge.HandBusyL/R`). Düğmeye dokunarak ya da üstünde 0,8 s
  bekleyerek basılır (`VRMenu.Poke`; kullanıcı "el kontrolleri çok zayıf, menüyü kapatamadım" dedi). El eklemleri
  ve uç küresi her zaman üstte çizilir (`VRPanel` `_ZTest` 8). `Assets/Editor/QuestManifest.cs` Quest APK
  bildirimine `com.oculus.feature.BOUNDARYLESS_APP` ekler (koruma duvarı çizilmesin; üretilen bildirimde
  doğrulandı, gözlükte etkisi doğrulanmadı).
- **Titreme (kullanıcı: "pilot ve kolonlar sürekli titriyor"):** `VRBridge.SeatPosition` `FlightSim.Update`'in
  başında yazılır, kanat aynı karede sonra hareket eder; kamera kanadı bir kare geriden izliyordu. `VRRig` artık
  koltuğu çizimden hemen önce `VRBridge.SeatPositionNow / SeatRotationNow` ile okur. Ayrıca görüş kilidi anlık
  değil yumuşatılmış (0,35 s) baş konumuna göredir (`VRRig.SmoothHead`): hızlı baş hareketi birebir geçer,
  kalıcı kayma sıfırlanır. Menü simülasyon başlayınca kapanır, altında boydan boya "MENÜYÜ KAPAT" vardır;
  bekleyerek basma 0,6 s, düğme beklerken beyazlaşır. Gözlükte doğrulanmadı.
- Sonraki tur (gözlükte görülmedi): gösterge her kare koltuğa göre yerel konumla yerleşir (`VRMenu.PlaceHud`;
  eskiden 10 Hz dünya konumu yazılıyor, uçarken panelin üstünde kayıyordu). Koltuk çerçevesi 8° geriye yatık
  (`VRBridge.SeatReclineDeg`; 45° yukarı bakınca kanadın tamamı görünür, editör resmi `fp_yukari45.png`).
  `PilotBackT` 0,15, kollar birinci şahısta %12 uzun (tutamağa yetişsin), panel alçak ve yatık (`CockpitRef`
  0,125, eğim 30°), kozanın üst yarısı t > 0,375'ten sonra çizilmez. Dokunma artık derinlik aramaz: gözden
  parmak ucuna giden ışın yüzeyle kesiştirilir, işaret edilen düğmeye 0,6 s bekleyerek, sıkıştırarak
  (`VRBridge.PinchL/R`; kumandada tetik) ya da dokunarak basılır. Menü 3 s kullanılmazsa kapanır.
- Sonraki tur (kullanıcı derleyecek; gözlükte görülmedi): kozanın üst yarısı birinci şahısta basık ve kapalı
  (`HarnessDeckK` 0,40; tam yükseklikte burun görüşü kapatıyor, açılınca içi görünüyordu), `PilotBackT` 0,19, eller
  pilotla birlikte geride kalır (`fpForward`), koltuk 16° yatık, panel göğsün ~17 cm önünde (eğim 38°). Gözlükte
  uydu parçaları 2048 yerine 4096 (`SatelliteTiles.ChunkSize`, bellek >= 5 GB; Quest'te bellek yeterliliği
  doğrulanmadı). **Derlemeyi kullanıcı kendi yapar** ("derleme işlemini bana bırak"): bayrak bırakma.
- **`Assets/Editor/FpCapture.cs`**: gözlükteki görünümü editörde resme çeker (`Logs/FpCapture.flag` ya da menü ->
  `Logs/fp_*.png`, sonuç `Logs/fp_result.txt`). Aynı göz kayması ve yakın düzlemle çeker; gözlük değişikliklerini
  APK kurmadan önce bununla denetle. Unity'yi öne almak için `SetForegroundWindow` + Alt tuşu gerekir
  (`AppActivate` her zaman işe yaramıyor); bayraklar yalnızca kod yeniden yüklenince okunur (bir betiğe dokun).
- Sanal kollar fren değerine göre tutamağa uzanır, gerçek eli birebir izlemez; gerçek el eklemleri ayrıca küçük
  kürelerle çizilir. Açık: tam aşağı (80°) bakınca göğsün arkasında koltuk görünür (sırt yok).

## Windows derlemesinde siyah ekran (27 Kasım 2026)

- Belirti: oyun açılır, yalnızca siyah ekran. `Player.log`: "Couldn't find the required resources for the
  ScreenSpaceAmbientOcclusion render feature" + `NullReferenceException` (URP işleyicisi kurulamıyor), sonra her
  karede "Blitter is already initialized".
- Neden: Quest / Android derlemesi `Assets/Settings/UniversalRenderPipelineGlobalSettings.asset` içindeki
  `m_RuntimeSettings.m_List`'ten SSAO kaynaklarını (rid ...4113, ...4114) çıkarmış halde bırakıyor; etkin platform
  Android'ken yapılan Windows derlemesi bu listeyi kullanıyor (PC işleyicisinde SSAO var).
- İlk düzeltme (dosyayı geri al + `BuildWindows` önce platformu Windows'a çevirsin) yalnızca BİR derleme tuttu:
  her derleme listeyi yeniden soyulmuş bırakıyor, sonraki derleme siyah ekran veriyor. Kalıcı çözüm: SSAO
  özelliği `Assets/Settings/PC_Renderer.asset`'ten kaldırıldı (artık o kaynaklara ihtiyaç yok). Görüntüde hafif
  temas gölgesi kaybı dışında fark beklenmez. Bu düzeltmeyle derlenip açıldığı **doğrulanmadı**.

## Pilot gözünden bakış: masaüstü ve telefon (derlenmedi, oyunda görülmedi)

- Kullanıcı gözlük ayarlarını "böyle kalsın" diye dondurdu (başı döndü); ardından aynı bakışı PC ve Android'e istedi,
  "pilot hep karşıya bakıyormuş gibi".
- `OrbitCamera.PilotView` (statik): panelde "Pilot gözünden bakış (V)" düğmesi ya da V tuşu. Kamera `LateUpdate`'te
  `ParagliderWing.PilotEyeWorld` noktasına oturur, harness yönüne 6° aşağı bakar; baş hareketi yok, fare / dokunuş
  çevirmez. Yakın kesme 0,05 m ve görüş açısı 78° (çıkınca eskisi geri gelir). `FlightSim` bu bayrakla
  `firstPerson`'ı açar (gözlükle aynı gövde / koza / panel geometrisi; koltuk yatıklığı yalnızca gözlüktedir).

## Güneş ışığı ve bulut gölgeleri (oyunda görülmedi)

- Kullanıcı görüntüyü soluk buldu; güneş alan yer ile gölgenin ayrılmasını ve bulut gölgelerini istedi (termik arayan
  pilot için). `TerrainHaze`: gök ışığı düşürüldü, güneş güçlendirildi, uydu dokusunun doygunluğu 1.22, yakın pus 0.50.
- Bulut gölgesi artık gerçek bulutlardan gelir: `Atmosphere.UpdateCloudShadows` en yakın 64 bulutu (termik bulutları +
  sürüklenen kümülüsler) `_PgClouds` dizisine yazar (x, taban, z, yarıçap); arazi ve deniz gölgelendiricileri noktadan
  güneşe doğru bulut tabanına çıkıp bakar (`pgCloudShadow`; mobilde 24 bulut). Eski gürültü lekeleri yalnızca kapalı havada.
- Termik gücü bulut gölgesinden etkilenmez (yalnızca görüntü); istenirse eklenebilir.

## Android telefon / tablet (derlenmedi, aygıtta görülmedi)

- `BuildTools.BuildAndroid` (menü ya da `Logs/BuildAndroidRequest.flag`) -> `Build/ParaglidingSimAndroid.apk`; yatay ekran,
  XR "Initialize on Startup" yansıma ile kapatılır (Quest derlemesi geri açar). Etkin platform Android'e geçer.
- `ParagliderShowcaseUI.TouchMode` (mobil + dokunmatik + gözlük yok): arayüz ölçeği 720 satır (`GuiScale`), sanal çubuklar
  büyür ve ekranın iki yanına alınır (`StickLayout`), çok dokunuş `UpdateTouch` içinde Input System `Touchscreen` ile
  okunur (IMGUI tek dokunuş bilir). Kamera: boş alanda tek parmak = döndür, iki parmak = yakınlaş (`OrbitCamera.TouchOrbit`).
- Emülatör denemesi (27 Kasım 2026): bu makinede AVD `T527_api30` var (Android 11, x86_64, 1280 x 720 yatay;
  `%LOCALAPPDATA%\Android\Sdk`). ARM64 telefon APK'sı kuruluyor ve Unity başlıyor ama ilk karelerde
  `ndk_translation: Undefined instruction 0x5ee1b901` -> SIGILL ile çöküyor: emülatörün ARM çevirmeni Unity'nin
  bir komutunu tanımıyor (uygulama hatası değil; gerçek ARM64 aygıtta beklenmez, ama aygıtta da denenmedi).
  x86_64 APK derlemek de mümkün değil: Unity 6000.6 "Target architecture x86_64 is no longer supported and has
  been removed" diyor (denendi, menü maddesi geri kaldırıldı). **Android sürümü yalnızca gerçek ARM64 aygıtta
  denenebilir.** Günlükte ayrıca zararsız bir hata var:
  "class 'SphereCollider' doesn't exist" (`CreatePrimitive`, kod soyma; çarpıştırıcı zaten siliniyor).
- Açık: panel düğmeleri IMGUI'nin dokunuşu fareye çevirmesine dayanır (aygıtta doğrulanmadı); telefonda kare hızı ve bellek.
