# POC: переключение светильников Люмосом в Grandstaircase_hub

> Исходный POC на одной карте. Он расширен на все не-дуэльные карты кампании для светильников с открытым огнём; актуальный охват и проверки — в [отчёте о расширении](../LumosFixtureRollout/README.md).

## Что работает

В `Grandstaircase_hub` заклинание Люмос, направленное на физический светильник, переключает его:

- горящий светильник гаснет: скрывается пламя, выключается привязанный `Torch_light`, при необходимости созданный динамический источник;
- негорящий светильник зажигается: появляется пламя, включается свет;
- состояние входит в сохранение карты и восстанавливается после загрузки.

В POC входит открытый огонь: свечи и подсвечники, факелы, камин. Лампы и люстры пока не входят: для них не решено, считать ли их целью. На других картах компонент не создаётся, поведение карт не меняется.

## Почему у горящей свечи был симптом «сначала ярче, потом тусклее»

В карте найдены две пары HProp-акторов, занимающих **одно и то же место**:

| Физическая свеча | Основной актор | Дублирующий актор |
|---|---|---|
| Левая свеча на столе | `CandlesTableSingleCandle4` | `CandlesTableSingleCandle2` |
| Правая свеча на столе | `CandlesTableSingleCandle5` | `CandlesTableSingleCandle3` |

Огонь `CandleF` был привязан к одному имени пары. Второе имя POC сначала считал негорящей свечой. Первый Люмос добавлял ему второй огонёк и новый источник света — свеча выглядела ярче. Второй Люмос убирал только добавленное, а исходное пламя оставалось — казалось, что свеча лишь потускнела.

Исправление: в `LumosLightFixtures.Prepare` одинаковые по классу акторы в пределах 2 UU (≈5 см) объединяются в один физический светильник. Оба имени остаются целями и переключают общее состояние. В журнале это видно как:

```text
LUMOSFIX ALIAS CandlesTableSingleCandle2 -> CandlesTableSingleCandle4
LUMOSFIX ALIAS CandlesTableSingleCandle3 -> CandlesTableSingleCandle5
```

Итог по карте: **121 уникальный светильник**, **123 имени-цели** (два имени — алиасы). Из них 112 изначально горят, 9 не горят. У 100 светильников есть штатный `Torch_light`; 21 получил динамический источник, потому что штатного света у него нет. Все 9 изначально негорящих не имеют привязанного `Torch_light`.

## Как устроено

| Файл | Назначение |
|---|---|
| [LumosLightFixtures.cs](../../Unity/Assets/Scripts/Spells/LumosLightFixtures.cs) | Связывает светильники, огни, `Torch_light`, динамические источники и сохранение |
| [MapTriggerLights.cs](../../Unity/Assets/Scripts/Actors/MapTriggerLights.cs) | Принимает обычные источники как управляемые и отдаёт их яркость рендеру |
| [BspLighting.cs](../../Unity/Assets/Scripts/Geometry/BspLighting.cs) | Перепекает затронутые тайлы запечённого света при переключении |
| [WorldLights.cs](../../Unity/Assets/Scripts/Actors/WorldLights.cs) | Учитывает созданные источники при освещении моделей |
| [MapSceneContents.cs](../../Unity/Assets/Scripts/Preview/MapSceneContents.cs) | Подключает POC только на `Grandstaircase_hub` |
| [SpellInteraction.cs](../../Unity/Assets/Scripts/Spells/SpellInteraction.cs) | Регистрирует светильники как цели Люмоса |
| [MechanicsQA.cs](../../Unity/Assets/Scripts/Player/Verification/MechanicsQA.cs) | Только для проверок: `lumosfixtures`, `stage` |

Пламя `CandleF`/`candleflame` скрывается и показывается как игровой объект, `TorchFire01` управляется через `OriginalParticleEmitter.SetEmission`. Для изначально негорящей свечи клонируется спрайт пламени в вычисленную позицию фитиля; для камина создаётся `FireHP2_bigtorch1` через штатную фабрику частиц `MapParticleEffects.CreateEmitter`. Синтетические источники света не имеют авторской маски теней — это приближение POC.

## Проверка на исторической сборке POC

Это проверка исходного односоставного POC до расширения на остальные карты. Актуальная проверка Люмоса на всех не-дуэльных картах — в [отчёте о расширении](../LumosFixtureRollout/README.md).

Сборка: **27.12.2026 23:25:37 +01:00**, `Hp2.Player.Editor.CampaignBuild.Windows`.
Постоянный путь: `hp2_campaign/Builds/Windows/Campaign.exe`.

- SHA-256 `Campaign.exe`: `0E1B64A3C0EBA3482F4C7B57F36CF8811997C0CE3BBED914C116CB9D4799FC7C`
- SHA-256 `Campaign_Data/Managed/Assembly-CSharp.dll`: `50E074080376EDA23F75011B81FFD2F5A3B7E08ED591DCA0DD04785B87B31C3A`
- Журнал сборки: [LumosFixturePOC-build-final-dupfix.log](../LumosFixturePOC-build-final-dupfix.log)

Два полных прогона реальным вводом (`aimhold`/`aimrelease`) с одинаковым сценарием:

| Прогон | Результат | Переключений | Кадров | Исключений |
|---|---|---:|---:|---:|
| [lumos-fixture-v2-A](../Routes/lumos-fixture-v2-A/player.log) | exit 0 | 10 | 15 | 0 |
| [lumos-fixture-v2-B](../Routes/lumos-fixture-v2-B/player.log) | exit 0 | 10 | 15 | 0 |

В каждом прогоне проверены:

1. **Пара дублирующихся свечей** `CandlesTableSingleCandle2/4`: с 1-го Люмоса свеча полностью гаснет вместе со светом, со 2-го — зажигается. До/после: [dup-before](../Routes/lumos-fixture-v2-A/dup-before.png) → [dup-off](../Routes/lumos-fixture-v2-A/dup-off.png) → [dup-on](../Routes/lumos-fixture-v2-A/dup-on.png).
2. **Тройной настенный подсвечник** `CandlesWallTripleCandle17`: все 3 пламени и один `Torch_light` гаснут и возвращаются. [до](../Routes/lumos-fixture-v2-A/wallcandle-before.png) · [погашен](../Routes/lumos-fixture-v2-A/wallcandle-off.png) · [снова горит](../Routes/lumos-fixture-v2-A/wallcandle-on.png).
3. **Факел** `NorrisTorch1` с одним `Torch_light`: [до](../Routes/lumos-fixture-v2-A/torch-before.png) · [погашен](../Routes/lumos-fixture-v2-A/torch-off.png) · [снова горит](../Routes/lumos-fixture-v2-A/torch-on.png).
4. **Изначально негорящая свеча** `CandlesPlainCandle0`: первый Люмос создаёт пламя и динамический свет, второй полностью убирает оба. [до](../Routes/lumos-fixture-v2-A/plaincandle-before.png) · [зажжена](../Routes/lumos-fixture-v2-A/plaincandle-on.png) · [погашена](../Routes/lumos-fixture-v2-A/plaincandle-off.png).
5. **Камин** `WoodFireplaceLogs0`: первый Люмос зажигает огонь и свет, второй гасит. [до](../Routes/lumos-fixture-v2-A/fireplace-before.png) · [горит](../Routes/lumos-fixture-v2-A/fireplace-on.png) · [погашен](../Routes/lumos-fixture-v2-A/fireplace-off.png).

### Сохранение и загрузка

Сценарий: погасить `NorrisTorch1`, зажечь `CandlesPlainCandle0` и `WoodFireplaceLogs0`, сохранить слот, завершить процесс, загрузить слот новым процессом.

- [Сохранение](../Routes/lumos-fixture-v2-save/player.log), [сохранённый слот](../Routes/lumos-fixture-v2-save/campaign-slot-6.json)
- [Загрузка](../Routes/lumos-fixture-v2-load/player.log)

После загрузки: `NorrisTorch1 lit=0 active_flames=0`, `CandlesPlainCandle0 lit=1 active_flames=1`, `WoodFireplaceLogs0 lit=1 active_flames=1`. Состояние пламени и динамического света восстановлено.

### Контроль остальных карт

На исторической сборке POC были загружены карты с `TriggerLight`, но тогда без POC: `Adv1Willow` и `Entryhall_hub`. Обе завершились с кодом 0, без исключений; `LUMOSFIX` на них тогда не создавался. Сейчас Люмос работает и на этих картах; см. отчёт о расширении. Журналы: [Willow](../Routes/lumos-fixture-v2-smoke-willow/player.log), [Entry Hall](../Routes/lumos-fixture-v2-smoke-entryhall/player.log).

## Границы POC

- Лампы, люстры и настенные бра (`wallsconceCh`) в этот POC не входят; свечи, факелы и камин входят.
- Для 12 горящих свечей, у которых не нашлось штатного `Torch_light`, добавлен локальный динамический источник. Он немного меняет исходную яркость этих свечей уже при загрузке.
- Динамический источник POC не учитывает затенение геометрией в запечённом BSP-слое.
- Цели имеют увеличенные подобранные объёмы наведения; это не окончательная настройка точности прицела.
- В масштабе всей кампании обнаружены ещё три пары совпадающих факелов в `Adv1Willow`; перед переносом POC на все карты нужна такая же проверка дублей и отдельное решение по лампам и люстрам.
