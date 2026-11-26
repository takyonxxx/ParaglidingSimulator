# ParaglidingSim

A paragliding flight simulator built in Unity, modelled on a two-liner competition wing (Ozone Enzo 3) with a pod harness. The setting is Ölüdeniz and Mount Babadağ near Fethiye, Türkiye, built from real elevation data; the flight starts in front of the 1700 m take-off. Everything else in the scene is generated from code at start-up: the canopy, lines, harness and pilot, ground cover, towns, cable car, trees, clouds and thermals. There are no imported models or textures.

Türkçe özet aşağıda.

## What it does

- **Parametric wing.** Planform, arc, 102 ribs, line tree and risers are built from the published size table and CCC measurement data of the wing, for all six sizes.
- **Flight model.** Speed polar with brakes and speed bar, pendulum roll dynamics (wingovers build up when the brakes are pumped in rhythm), spiral dive, full stall with tail slide, one-sided stall and spin, stall-exit surge with frontal collapse and cascade if the pilot does not catch it.
- **Air.** Wind with gradient, slow variation and gusts; ridge lift and lee sink; thermals that lean with the wind, with a sink ring, edge turbulence and a cloud on top; turbulence-induced collapses at higher settings.
- **Thermal sources.** Chosen from the terrain in two stages: a *collector* (sun-facing, dry or built-up, sheltered from the wind) and a *trigger* downwind/uphill of it (ridge line, surface boundary, forest edge). Strength follows the sun through the day.
- **Weather.** A weather setting from clear sky through cumulus to cumulonimbus and storm: clouds grow and darken, the sun is cut off, wind strengthens and gusts; a developed CB sucks strongly towards its base and drizzles underneath.
- **World.** Real terrain of Ölüdeniz – Babadağ (12 × 12 km) with the sea, the lagoon and the 1937 m summit; generated ground cover, the towns of Ölüdeniz, Hisarönü and Ovacık with hotels and pools, the Babadağ cable car with its stations, the 1700 m take-off with restaurant terrace and windsock; time of day advances in real time and moves the sun.
- **Wing appearance.** Colour pattern, white lower surface, tip lettering and centre emblem modelled after photographs of the real wing; selectable colours.
- **Emergencies.** Square reserve parachute that sways and drifts with the air, main-wing release, graded collapse difficulty.
- **Sound.** Vario, wind and wing noise (airflow, line whistle, fabric rustle in collapses and stalls), all synthesised.
- **Instruments.** Airspeed, ground speed, vario, glide ratio, altitude above sea level and above ground, wind indicator, last-thermal radar.
- **Language.** Turkish (default) and English, switchable in the panel.
- **Ready-made manoeuvres.** Wingover, spiral and spin flown by the simulator, plus triggered asymmetric/frontal collapses and stalls.

## Running

- Unity **6000.6** (URP, Input System). Open the project folder in Unity Hub and open `Assets/Scenes/Main.unity`.
- Menu **ParaglidingSim > Build Windows** produces `Build/ParaglidingSim.exe`.
- In the game press **F1** for the control reference.

### Controls

| | Gamepad | Keyboard (no gamepad) |
|---|---|---|
| Left / right brake | left / right stick back | `S` / `Down` |
| Hands up | stick forward | `W` / `Up` |
| Weight shift | left stick left, right stick right | `A`, `Right` |
| Speed bar | D-pad up / down | `E` / `Q` |
| Start / stop | Start | `Space` |
| Reset height | Back | `R` |

Without a gamepad two on-screen sticks appear; drag with the mouse, release with the right button to pin a stick. `Alt+Enter` toggles windowed mode.

## Accuracy

This is not a validated flight-dynamics model and must not be used for flight training or decision making.

- Geometry and size data come from the manufacturer's published specifications.
- Trim speed and glide ratio were checked against one real cross-country flight log and agree with the values used; top speed is an assumption.
- Stall, spin and collapse behaviour is scripted from descriptions of flight tests and SIV material, tuned by hand. Thermal, turbulence, gust and cloud-suck strengths are estimates.
- The terrain shape and coastline are real; ground cover, buildings, the cable-car route and the exact position of the take-off are approximations.

Product names are used only to identify the equipment being modelled. This project is not affiliated with or endorsed by Ozone or GIN Gliders.

## Layout

| Path | Contents |
|---|---|
| `Assets/Scripts/Paraglider/Enzo3Data.cs`, `GenieRace5Data.cs` | published equipment data |
| `Assets/Scripts/Paraglider/Enzo3Geometry.cs`, `ParagliderWing.cs` | wing geometry and mesh generation |
| `Assets/Scripts/Paraglider/FlightSim.cs`, `WingManeuvers.cs` | flight model, collapses, stalls |
| `Assets/Scripts/Paraglider/Atmosphere.cs` | sun, wind, thermals, clouds, vario audio |
| `Assets/Scripts/Paraglider/SimEnvironment.cs` | real terrain, sea, towns, cable car, trees, rocks |
| `Assets/Scripts/Paraglider/ReserveChute.cs`, `CreditSplash.cs`, `Loc.cs` | reserve parachute, opening credit, translations |
| `Tools/dem_game.py` | rebuilds the elevation file from downloaded terrain tiles |
| `CLAUDE.md` | working notes: build and check workflow, known coordinates, open issues (Turkish) |
| `Assets/Scripts/Paraglider/ParagliderShowcaseUI.cs` | panels, HUD, virtual sticks, help |
| `Assets/Resources/Paraglider/` | materials, shaders (terrain, water, cloud, sun) and the elevation data |

## Terrain data

The world is the Ölüdeniz – Babadağ area near Fethiye, Türkiye (12 × 12 km centred on 36.540° N, 29.150° E), starting in front of the 1700 m take-off. Elevation comes from the AWS Open Data "Terrain Tiles" set (Mapzen / Tilezen Joerd, zoom 12, about 30 m resolution, derived from SRTM and other open sources) and is stored resampled in `Assets/Resources/Paraglider/OludenizDem.bytes`. The sea floor, land cover, buildings and roads are generated, not surveyed.

---

## Türkçe

Unity ile yazılmış bir yamaç paraşütü uçuş simülatörü. İki kolonlu bir yarış kanadı (Ozone Enzo 3) ve kozalı harness örnek alınmıştır. Sahnedeki her şey açılışta koddan üretilir: kanat, hatlar, pilot, arazi, köyler, ağaçlar, bulutlar ve termikler.

- **Uçuş:** fren ve hızlandırıcıyla hız poları, sarkaç yatış dinamiği (ritimli frenle wingover), spiral, full stol, tek taraflı stol ve spin, yakalanmayan stol çıkışında önden kapanma ve zincirleme.
- **Hava:** gradyanlı ve darbeli rüzgâr, yamaç yükselmesi ve lee çöküşü, rüzgârla yatan termikler, türbülans, bulut tabanı.
- **Termik kaynakları:** güneş alan, kuru ve rüzgârdan korunan yerlerde ısınan hava; sırtlarda ve yüzey sınırlarında kopar.
- **Göstergeler:** hava hızı, yer hızı, vario, süzülüş, deniz ve yer irtifası, rüzgâr göstergesi, termik radarı, vario sesi.

Çalıştırmak için projeyi Unity 6000.6 ile açın; oyunda **F1** kontrol listesini gösterir.

Bu yazılım doğrulanmış bir uçuş modeli değildir; eğitim ya da uçuş kararı için kullanılmamalıdır.

**Arazi verisi:** Ortam Fethiye Ölüdeniz – Babadağ bölgesidir (12 × 12 km, merkez 36.540° K, 29.150° D); uçuş 1700 m kalkış pistinin önünden başlar. Yükseklikler AWS Open Data "Terrain Tiles" setinden (Mapzen / Tilezen Joerd, yaklaşık 30 m çözünürlük, SRTM ve diğer açık kaynaklardan) alınmıştır. Deniz dibi, bitki örtüsü, binalar ve yollar üretilmiştir, ölçüm değildir.
