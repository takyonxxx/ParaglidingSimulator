# ParaglidingSim

A paragliding flight simulator built in Unity, modelled on a two-liner competition wing (Ozone Enzo 3) with a pod harness. Everything in the scene is generated from code at start-up: the canopy, lines, harness and pilot, the terrain, villages, trees, clouds and thermals. There are no imported models or textures.

Türkçe özet aşağıda.

## What it does

- **Parametric wing.** Planform, arc, 102 ribs, line tree and risers are built from the published size table and CCC measurement data of the wing, for all six sizes.
- **Flight model.** Speed polar with brakes and speed bar, pendulum roll dynamics (wingovers build up when the brakes are pumped in rhythm), spiral dive, full stall with tail slide, one-sided stall and spin, stall-exit surge with frontal collapse and cascade if the pilot does not catch it.
- **Air.** Wind with gradient, slow variation and gusts; ridge lift and lee sink; thermals that lean with the wind, with a sink ring, edge turbulence and a cloud on top; turbulence-induced collapses at higher settings.
- **Thermal sources.** Chosen from the terrain in two stages: a *collector* (sun-facing, dry or built-up, sheltered from the wind) and a *trigger* downwind/uphill of it (ridge line, surface boundary, forest edge). Strength follows the sun through the day.
- **World.** Procedural mountains with erosion gullies, fields, villages with streets, roads, trees, rocks and hilltop masts; time of day advances in real time and moves the sun.
- **Instruments.** Airspeed, ground speed, vario, glide ratio, altitude above sea level and above ground, wind indicator, last-thermal radar, vario audio.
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
- Stall, spin and collapse behaviour is scripted from descriptions of flight tests and SIV material, tuned by hand. Thermal, turbulence and gust strengths are estimates.

Product names are used only to identify the equipment being modelled. This project is not affiliated with or endorsed by Ozone or GIN Gliders.

## Layout

| Path | Contents |
|---|---|
| `Assets/Scripts/Paraglider/Enzo3Data.cs`, `GenieRace5Data.cs` | published equipment data |
| `Assets/Scripts/Paraglider/Enzo3Geometry.cs`, `ParagliderWing.cs` | wing geometry and mesh generation |
| `Assets/Scripts/Paraglider/FlightSim.cs`, `WingManeuvers.cs` | flight model, collapses, stalls |
| `Assets/Scripts/Paraglider/Atmosphere.cs` | sun, wind, thermals, clouds, vario audio |
| `Assets/Scripts/Paraglider/SimEnvironment.cs` | terrain, villages, roads, trees, rocks |
| `Assets/Scripts/Paraglider/ParagliderShowcaseUI.cs` | panels, HUD, virtual sticks, help |
| `Assets/Resources/Paraglider/` | materials and the cloud / terrain shaders |

---

## Türkçe

Unity ile yazılmış bir yamaç paraşütü uçuş simülatörü. İki kolonlu bir yarış kanadı (Ozone Enzo 3) ve kozalı harness örnek alınmıştır. Sahnedeki her şey açılışta koddan üretilir: kanat, hatlar, pilot, arazi, köyler, ağaçlar, bulutlar ve termikler.

- **Uçuş:** fren ve hızlandırıcıyla hız poları, sarkaç yatış dinamiği (ritimli frenle wingover), spiral, full stol, tek taraflı stol ve spin, yakalanmayan stol çıkışında önden kapanma ve zincirleme.
- **Hava:** gradyanlı ve darbeli rüzgâr, yamaç yükselmesi ve lee çöküşü, rüzgârla yatan termikler, türbülans, bulut tabanı.
- **Termik kaynakları:** güneş alan, kuru ve rüzgârdan korunan yerlerde ısınan hava; sırtlarda ve yüzey sınırlarında kopar.
- **Göstergeler:** hava hızı, yer hızı, vario, süzülüş, deniz ve yer irtifası, rüzgâr göstergesi, termik radarı, vario sesi.

Çalıştırmak için projeyi Unity 6000.6 ile açın; oyunda **F1** kontrol listesini gösterir.

Bu yazılım doğrulanmış bir uçuş modeli değildir; eğitim ya da uçuş kararı için kullanılmamalıdır.
