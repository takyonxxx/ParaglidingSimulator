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
kod eski malzemeye düşer): `TerrainHaze`, `Water`, `SoftCloud`, `SunDisc`. `AirGlow.mat` saydam ışıksız malzemedir
(çalışma anında saydamlık anahtarı açmak derlenmiş oyunda işe yaramaz, bu yüzden hazır varlık).
Ortak gölgelendirici değerleri betikten gelir: `_PgSunDir`, `_PgSunLight`, `_PgHaze`, `_PgCloudOffset`,
`_PgCloudShadow`, `_PgCloudCover`.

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

## 1700 m kalkış alanı (kullanıcının fotoğraflarından)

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
