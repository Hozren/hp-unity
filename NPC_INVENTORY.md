# Персонажи и NPC

30.12.2026, 17:59:20. [Слизеринцы замечают Гарри и преследуют его](Verification/ResetLevel/README.md). На постах учитываются направление взгляда, анимация и длительность паузы. При контакте с Гарри срабатывает прежняя тревога. В облике Гойла можно пройти рядом.

В реестр вошли 169 классов из пакетов `hp2_orig/System`. В него включены потомки `HChar`, участники квиддича и связанные классы появления, маршрутов, диалогов и торговли. Столбец `source_offset` указывает начало объявления UnrealScript в пакете, а `map_export_count` показывает число записей класса в экспортах карт. [Реестр классов](npc_classes.csv)

В реестре экспортов 2 681 именованная запись с картой, индексом и классом. Экземпляры, создаваемые во время игры, определяются параметрами генераторов и сценариями. Для обновления обоих реестров выполнить `python hp2_campaign/tools/npc_inventory.py` из корня. [Экспорты карт](npc_map_exports.csv)

## Привидения

Размещено 15 призраков: `BloodyBaron` — 5, `fatfriar` — 6, `NHNick` — 2, `NHNickPetrified` — 1, `MoaningMyrtle` — 1. У 7 экземпляров с `InitialState=patrolFollowSpline` работает `GhostBehavior`: они летают по исходным `InterpolationPoint`-маршрутам (`SplinePathName`, `FirstSplinePoint`, `SplineSpeed`) с анимацией `Fly`. `MoaningMyrtle0` использует `PatrolPoint50` и цепочку из 4 точек. `NHNick`, `NHNickPetrified` и остальные призраки без маршрута остаются статичными или сценарными; `Peeves` обслуживается отдельным `PeevesEncounter`. Подробности и проверенные прогоны — в [отчёте](Verification/GhostBehavior-20261228-004500/README.md).

## Реакция NPC на контакт

| Оригинал | Карты или условия | Работа в Unity |
|---|---|---|
| `HPawn.Bump`, `HChar.Bump`, `HChar.DoBumpLine`, `DoingBumpLine` | В массивах акторов карт найдены 98 переопределений `bUseBumpLine`, 66 `BumpLineSet` и 8 `BumpLineSetPrefix`. Говорящий выбирает реплику по набору и префиксу, поворачивается к Гарри и выдерживает интервал после реплики. Источники — `BumpSet.int`, `BumpDialog.rus` и `AllDialog.uax`. | `PawnBumpLines` обрабатывает контакт контроллера и перекрытие области NPC, включая коллизию у NPC без реплик. |
| `CreatureGenerator`, `PatrolPoint`, `Despawner` | 77 экспортов генераторов на пяти картах. Генератор назначает созданному персонажу `BaseBumpLineSet`. Сценарные `SET BumpSet` и `SET BumpPrefix` могут менять реплики. | `AmbientCreatureGenerators` создаёт NPC с параметрами карты, ведёт их по точкам и учитывает срок жизни и видимость. `CutsceneDirector` передаёт смену наборов реплик. |
| `bCouldWatchForHarry`, `HChar.CaughtHarry` | Флаг включён у 17 студентов в `Adv7SlythComRoom`. Они наследуют `EventName=CallSnape` из `HChar`. Контакт с Гарри без превращения запускает `CutScene17` (`12060SnapeCaughtYou`). | Реакция на контакт, тревожная реплика и блокировка движения и заклинаний до передачи события. |
| `Characters.Bump`, `DuelVendor`, `VendorManager` | Персонажи с настроенным ассортиментом обрабатывают контакт через торговлю. | `VendorInteractions` переносит приглашение, предложение, отказ, нехватку бобов и выдачу товара. Состояние хранит запасы, траты, неоприходованные товары и ставку дуэли. |
| `BroomHarry.TakeDamage`, `QuidditchDirector` | У купленного «Нимбуса-2001» собственное время сближения со снитчем. Защита меняет урон от бладжеров и соперника по `ArmorDamageScale`. | Перенесено в `SnitchLesson` и `SnitchLeague` |
| Специализированные обработчики | У опасных существ и сценических NPC отдельные реакции. Их классы и собственные обработчики перечислены в CSV. | См. записи по отдельным классам |

Флаг `bUseBumpLine` явно включён у 35 акторов `Entryhall_hub`, 29 в `Grounds_hub`, 20 в `Grandstaircase_hub`, 13 в `Adv7SlythComRoom` и у Рона в `Adv1Willow`. Генерируемые акторы получают этот флаг при появлении.

### Расстановка торговцев

Роль определяется полями конкретного экземпляра на карте. Имена ниже — имена акторов карты, которые могут отличаться от имён их классов.

| Карта | Акторы и предложения |
|---|---|
| `Entryhall_hub` | Бронзовые карточки у `GOldMaleGry0`, серебряные у `GFemGry4` и `GOldMaleSly2`, кора у `GFemSly4` и `GOldMaleGry3`, слизь у `GMaleSly2`, дуэли у `DuelVendor0`–`DuelVendor9`. |
| `Grounds_hub` | Защита для квиддича у `GeorgeWeasley1`, «Нимбус-2001» у `FredWeasley1`, бронзовые карточки у `GMaleGry3`, серебряные у `GFemSly4`, кора у `GFemRav3`, слизь у `GMaleGry2`. |
| `Grandstaircase_hub` | Слизь у `GFemSly0`, бронзовые карточки у `GMaleRav0`, серебряные у `GOldMaleHuf0`. |

## Животные

| Оригинал | Карты или условия | Работа в Unity |
|---|---|---|
| `Pig` | На `Grounds_hub` размещены `Pig1`, `Pig2` и `Pig3`. На `Grandstaircase_hub` размещён `Pig0` в роли `MrsNorrisHanged` с начальным `stateIdle`. Скрипт использует `Pig_snort01`–`Pig_snort10`, `pig_squeal1`, анимации `Squeal` и `React`. При завершении реакции предусмотрен вызов `SleepingGoyle.PigWakeGoyle`. | `PigBehavior` переносит звуки, проверку видимости, поворот и реакцию на Риктусемпру. `SleepingGoyle` обрабатывает сигнал свиньи при наличии обоих акторов. |
| `Hedwig` | Начало полёта, связки точек, скорость и звук берутся из класса и карты. На `PrivetDr` стартом управляет сценарий. `CreditsHedwig` продолжает штатный полёт при сценарном захвате. | `HedwigBehavior` использует точки, анимации и звуковой цикл карты. |
| `Fawkes` | В `skFawkesAnims` клипы `Fly`, `hover` и `AttackClaw` вызывают `PlayWingFlap` в заданные моменты. Метод воспроизводит `Critters_sfx.Fawkes_wing_flap` со случайным тоном 0,8–1,0. | `FawkesAudio` слушает исходные метки анимации у `Adv12Chamber/Fawkes0` и воспроизводит фоновый цикл карты. |
| `MrsNorris`, `NorrisPetrified`, `FawkesPerch`, `Snake` и другие | Привязки к картам приведены в CSV. У `MrsNorris` и `FawkesPerch` нет собственных фоновых действий поверх наследуемой логики и кат-сцен. | Инвентаризировано |

`FlyingFordHedwig` — скрытый датчик маршрута летающего автомобиля. Его поведение относится к `FlyingFordDirector`. В `Adv6Goyle` есть `SleepingGoyle0`, а размещённых или создаваемых свиней в локальной версии карты нет.

## Сборка и проверки

Актуальная сборка Windows от 8 декабря 2026, 19:35:56 (UTC+1). Работа распределена между торговлей, реакциями NPC и животными. Перед каждым циклом сборки и запуска прошли ревью и исправления. [Журнал актуальной сборки](Verification/npc-build-20261208-193549.log)

### Прогоны сборки 18:52:40

[Журнал сборки](Verification/npc-build-20261208-185230.log)

| Карта и условия | Наблюдение | Материалы |
|---|---|---|
| `Grounds_hub`, `GState040` | В двух запусках свиньи фыркали, визжали при приближении и проигрывали `React` со звуком после попадания Риктусемпры в `Pig3`. Букля дошла до первой точки `HedwigSpline`. | [Прогон 1](Verification/Routes/npc-animal-grounds-20261208-185310-1/player.log) · [Прогон 2](Verification/Routes/npc-animal-grounds-20261208-185310-2/player.log) · [Кадр попадания](Verification/Routes/npc-animal-grounds-20261208-185310-1/pig-rictusempra.png) |
| `Grandstaircase_hub` | В двух запусках `Pig0` фыркал и визжал при приближении. С выбранной позиции снаряд не дошёл до свиньи. | [Прогон 1](Verification/Routes/npc-animal-grand-20261208-185310-1/player.log) · [Прогон 2](Verification/Routes/npc-animal-grand-20261208-185310-2/player.log) |
| `Ch6WizardCard` | В обоих прогонах воспроизвёлся `owl_wing_flap`, Букля прошла первый участок `Carpath`, вступительная сцена завершилась. | [Прогон 1](Verification/Routes/npc-animal-card-20261208-185310-1/player.log) · [Прогон 2](Verification/Routes/npc-animal-card-20261208-185310-2/player.log) |
| `Ch4Spongify` | В двух запусках Букля дошла до первой точки пути. Вступительная сцена завершилась, после чего инструмент прервал запуски по лимиту времени до команды выхода. | [Запуск 1](Verification/Routes/npc-animal-spongify-20261208-185310-1/player.log) · [Запуск 2](Verification/Routes/npc-animal-spongify-20261208-185310-2/player.log) |
| `Credits` | В двух прогонах воспроизвёлся `owl_wing_flap`, Букля прошла первую часть `Carpath`, сценарий титров дошёл до завершения. | [Прогон 1](Verification/Routes/npc-animal-credits-20261208-185310-1/player.log) · [Прогон 2](Verification/Routes/npc-animal-credits-20261208-185310-2/player.log) |
| `Grandstaircase_hub`, `GState020` | В двух прогонах обычный шаг Гарри остановился у цилиндра `GOldMaleSly0` и запустил реплику из исходного `Oms_Hub2InBumps`. | [Прогон 1](Verification/Routes/npc-grand-bump-20261208-185714-A/player.log) · [Прогон 2](Verification/Routes/npc-grand-bump-20261208-185714-B/player.log) · [Кадр контакта](Verification/Routes/npc-grand-bump-20261208-185714-A/gs-bump.png) |
| `Grandstaircase_hub`, `GState030` | В двух прогонах `GOldMaleHuf3` остановил Гарри при контакте. У этого NPC реплика при столкновении отключена. | [Прогон 1](Verification/Routes/npc-grand-blocker-20261208-185714-A/player.log) · [Прогон 2](Verification/Routes/npc-grand-blocker-20261208-185714-B/player.log) · [Кадр контакта](Verification/Routes/npc-grand-blocker-20261208-185714-A/gs-ordinary-blocker.png) |
| `Adv7SlythComRoom`, `GState120` | В двух прогонах исходная сцена входа превратила Гарри в Гойла. При контакте с `GOldMaleSly1` срабатывали обычные реплики `Oms_SlythComBumps`. | [Прогон 1](Verification/Routes/npc-slytherin-alarm-20261208-185714-A/player.log) · [Прогон 2](Verification/Routes/npc-slytherin-alarm-20261208-185714-B/player.log) |
| `Entryhall_hub`, `GState090`, `GMaleSly2` | Контакт открыл предложение слизи за 50 бобов. Покупка уменьшила остаток с 250 до 200. Гарри подобрал товар. Отказ закрыл следующее предложение. | [Прогон](Verification/Routes/npc-vendor-entry-buy-20261208-190158-1/player.log) · [Предложение](Verification/Routes/npc-vendor-entry-buy-20261208-190158-1/trade-offer-ready.png) |
| `Entryhall_hub`, `GState090`, отказ и нехватка бобов | Отказ от первой покупки сохранил 250 бобов. При балансе 0 сделка за 50 бобов не прошла, баланс сохранился. | [Отказ](Verification/Routes/npc-vendor-entry-decline-20261208-190233-1/player.log) · [Нехватка бобов](Verification/Routes/npc-vendor-entry-poor-20261208-190303-1/player.log) |
| `Entryhall_hub` → `Duel01`, `GState090` | `DuelVendor0` принял ставку 10 бобов, остаток составил 15. `Duel01` загрузился, вступление завершилось и началась дуэль. | [Прогон](Verification/Routes/npc-vendor-duel-20261208-190330-1/player.log) |

### Прогоны сборки 19:04:02

[Журнал сборки](Verification/npc-build-20261208-190355.log)

| Карта и условия | Наблюдение | Материалы |
|---|---|---|
| `Adv12Chamber`, `GState170` | В двух прогонах запустились фоновый цикл и исходный звук `Fawkes_wing_flap` по метке `PlayWingFlap` во время подлёта Фоукса. Кадры показывают полёт в игровой камере. | [Прогон 1](Verification/Routes/npc-animal-fawkes-20261208-190413-1/player.log) · [Прогон 2](Verification/Routes/npc-animal-fawkes-20261208-190413-2/player.log) · [Кадр](Verification/Routes/npc-animal-fawkes-20261208-190413-1/fawkes.png) |
| `Grounds_hub`, `GState040` | В двух прогонах проигрывались фырканье и визг при приближении, а попадание в `Pig3` запускало `React` со звуком. Букля дошла до первой точки исходного маршрута. | [Прогон 1](Verification/Routes/npc-animal-grounds-20261208-190701-1/player.log) · [Прогон 2](Verification/Routes/npc-animal-grounds-20261208-190701-2/player.log) · [Кадр попадания](Verification/Routes/npc-animal-grounds-20261208-190701-1/pig-rictusempra.png) |
| `Grounds_hub`, `GState040`, `CreatureGenerator15` | В одном прогоне Гарри подошёл к созданному `GMaleHuf2` и получил исходную реплику `Gmh_Hub4Bump`. Во втором запуске истекло время поиска актёра до следующего срабатывания генератора. | [Прогон с контактом](Verification/Routes/npc-ground-ambient-lane-20261208-190755-B/player.log) · [Запуск без контакта](Verification/Routes/npc-ground-ambient-lane-20261208-190755-A/player.log) |

### Прогоны сборки 19:10:13

Обработка контакта сохраняет вход в область NPC, пока игровой ввод захвачен. Это устраняет повторный вызов тревоги у того же студента при удерживаемом контакте.

[Журнал сборки](Verification/npc-build-20261208-191006.log)

| Карта и условия | Наблюдение | Материалы |
|---|---|---|
| `Adv7SlythComRoom`, `GState140`, Гарри без превращения | Каждый из двух прогонов дал ровно одну тревожную реплику, один запуск и одно завершение `12060SnapeCaughtYou.int`. Гарри оставался у стражника до начала сценарного сброса позиции. | [Прогон 1](Verification/Routes/npc-slytherin-alarm-final-20261208-191025-A/player.log) · [Прогон 2](Verification/Routes/npc-slytherin-alarm-final-20261208-191025-B/player.log) |
| `Entryhall_hub`, `GState090`, `GMaleSly2` | В обоих прогонах контакт запустил сделку. Покупка слизи уменьшила баланс с 250 до 200. Гарри подобрал слизь и отказался от следующей покупки. | [Прогон 1](Verification/Routes/npc-vendor-entry-buy-20261208-191121-1/player.log) · [Прогон 2](Verification/Routes/npc-vendor-entry-buy-20261208-191121-2/player.log) |
| `Entryhall_hub`, `GState090`, отказ от первой покупки | В двух прогонах отказ закрыл сделку и сохранил все 250 бобов. | [Прогон 1](Verification/Routes/npc-vendor-entry-decline-20261208-191121-1/player.log) · [Прогон 2](Verification/Routes/npc-vendor-entry-decline-20261208-191121-2/player.log) |
| `Grounds_hub`, `GState080`, Фред | В двух прогонах Гарри купил и подобрал «Нимбус-2001» за 700 бобов. Книга сохранила покупку, полученную метлу и расход 700 бобов. | [Прогон 1](Verification/Routes/npc-vendor-grounds-buy-20261208-191121-1/player.log) · [Прогон 2](Verification/Routes/npc-vendor-grounds-buy-20261208-191121-2/player.log) · [Данные сохранения](Verification/Routes/npc-vendor-grounds-buy-20261208-191121-1/nimbus-save-proof.json) |
| `Entryhall_hub` → `Duel01`, `GState090` | В двух прогонах ставка 10 бобов привела к загрузке `Duel01` и началу поединка. Осталось 15 бобов. | [Прогон 1](Verification/Routes/npc-vendor-duel-20261208-191121-1/player.log) · [Прогон 2](Verification/Routes/npc-vendor-duel-20261208-191121-2/player.log) |
| `Grandstaircase_hub`, `GState080`, `GFemSly0` | В двух прогонах контакт запустил предложение. Гарри купил и подобрал слизь за 50 бобов и закрыл повторное предложение с остатком 200. | [Прогон 1](Verification/Routes/npc-vendor-stair-buy-20261208-191121-1/player.log) · [Прогон 2](Verification/Routes/npc-vendor-stair-buy-20261208-191121-2/player.log) |
| `Grandstaircase_hub`, `GState030`, `GOldMaleSly0` | В двух прогонах стартовый сценарий сменил набор реплик. При контакте NPC произнёс `PC_OMS_BUMPLINES_303` из `Oms_Hub3Bump`. | [Прогон 1](Verification/Routes/npc-grand-bump-state-20261208-191606-A/player.log) · [Прогон 2](Verification/Routes/npc-grand-bump-state-20261208-191606-B/player.log) |
| `Grandstaircase_hub`, `GState030`, `GOldMaleHuf3` | В двух прогонах обычный шаг остановился у NPC без реплики. | [Прогон 1](Verification/Routes/npc-grand-blocker-20261208-191606-A/player.log) · [Прогон 2](Verification/Routes/npc-grand-blocker-20261208-191606-B/player.log) |
| `Grounds_hub`, `GState040`, `CreatureGenerator15` | В каждом из двух прогонов сгенерированный студент прошёл по исходному маршруту и отреагировал на обычное движение Гарри. Сработали `Gmh_Hub4Bump` у `GMaleHuf2` и `Gfs_Hub4Bump` у `GFemSly2`. | [Прогон 1](Verification/Routes/npc-ground-ambient-lane-20261208-191606-A/player.log) · [Прогон 2](Verification/Routes/npc-ground-ambient-lane-20261208-191606-B/player.log) |
| `Quidditch`, `GState080`, подготовленный слот с метлой и защитой | В двух прогонах начался матч с параметром сближения `8.33` в секунду и множителем урона `0.50` для защиты. | [Прогон 1](Verification/Routes/npc-quidditch-gear-20261208-191730-1/player.log) · [Прогон 2](Verification/Routes/npc-quidditch-gear-20261208-191848-2/player.log) |

### Счётчик и субтитры в сборке 19:20:05

Остаток бобов использует исходный якорь `StatusItem` (50, 58) внутри значка размером 64 × 64. Цена использует якорь `VendorManager` (76, 74) относительно рамки предложения. Озвученные и текстовые реплики торговцев и остальных NPC выводятся в нижней чёрной полосе с высотой в одну восьмую экрана.

| Карта и условия | Наблюдение | Материалы |
|---|---|---|
| `Grandstaircase_hub`, `GState030` | При контакте `GOldMaleSly0` произносит реплику из `Oms_Hub3Bump`. В двух прогонах текст виден на сплошной чёрной полосе внизу. Перед контактом полоса отсутствует. | [Кадр 1](Verification/Routes/npc-grand-caption-20261208-192018-A/npc-caption.png) · [Кадр 2](Verification/Routes/npc-grand-caption-20261208-192018-B/npc-caption.png) · [До контакта](Verification/Routes/npc-grand-caption-20261208-192018-A/before-caption.png) |
| `Adv7SlythComRoom`, `GState140` | В двух прогонах тревожная реплика «Попался!» появилась на той же полосе. В каждом прогоне сцена со Снейпом запустилась один раз и завершилась. | [Прогон 1](Verification/Routes/npc-slytherin-alarm-final-20261208-192018-A/player.log) · [Прогон 2](Verification/Routes/npc-slytherin-alarm-final-20261208-192018-B/player.log) · [Кадр](Verification/Routes/npc-slytherin-alarm-final-20261208-192018-A/slytherin-alarm.png) |
| `Entryhall_hub`, `GState090`, покупка у `GMaleSly2` | Остаток 250 и затем 200 отображается у нижнего правого края значка бобов. Цена 50 остаётся в рамке предложения. Реплика занимает ту же нижнюю полосу, что и речи остальных NPC. | [До покупки](Verification/Routes/npc-vendor-entry-buy-20261208-192125-1/trade-offer-ready.png) · [После покупки](Verification/Routes/npc-vendor-entry-buy-20261208-192125-1/trade-offer-after-purchase.png) · [Журнал](Verification/Routes/npc-vendor-entry-buy-20261208-192125-1/player.log) |
| `Entryhall_hub`, `GState090`, покупка при нулевом балансе | Ноль отображается на том же месте, попытка купить слизь за 50 вызывает реплику о нехватке бобов и сохраняет нулевой баланс. | [Кадр](Verification/Routes/npc-vendor-entry-poor-20261208-192151-1/trade-offer-ready.png) · [Журнал](Verification/Routes/npc-vendor-entry-poor-20261208-192151-1/player.log) |

## Цель «Я должен спасти Рона!»

В оригинале `00030WhompCrash.int` задаёт `PC_Hry_ObTxt_04` через `SetObjectiveId`. Отрисовка цели находится в `FEInGamePage.PaintObjectiveText`, в игровом меню по Esc. Верхняя плашка Unity удалена. В двух прогонах отдельной сборки 19:27:43 (UTC+1) цель после аварии доступна в разделе «Задание» меню паузы. [Игровой кадр](Verification/Routes/willow-objective-20261208-192736-C/gameplay.png) · [Меню паузы](Verification/Routes/willow-objective-20261208-192736-C/pause.png) · [Повторный прогон](Verification/Routes/willow-objective-20261208-192736-D/player.log) · [Журнал сборки](Verification/objective-hud-build-20261208-192736.log)

В основной сборке 19:35:56 все значения `ObjectiveId` отображаются только через меню паузы. В `Entryhall_hub` исходная сцена `RonLeadsToGryRoom_GState010` задаёт цель «Мне надо попасть в спальню факультета Гриффиндор». Она появляется в «Задании» по Esc. Подсказка при столкновении с котлом использует общий вывод субтитров, соответствующий исходному вызову `SetSubtitleText`. [Игровой кадр в холле](Verification/Routes/global-hud-dorm-20261208-193549-fixed-A/gameplay.png) · [Цель в паузе](Verification/Routes/global-hud-dorm-20261208-193549-fixed-A/pause.png) · [Подсказка у котла](Verification/Routes/global-hud-cauldron-20261208-193549-fixed-A/hint.png)

На основной сборке выполнено по два прогона для сцены Рона в холле, подсказки у котла на Большой лестнице и цели после аварии у Ивы. [Повторный прогон в холле](Verification/Routes/global-hud-dorm-20261208-193549-fixed-B/player.log) · [Повторный кадр у котла](Verification/Routes/global-hud-cauldron-20261208-193549-fixed-B/hint.png) · [Повторный кадр у Ивы](Verification/Routes/global-hud-willow-20261208-193549-fixed-B/gameplay.png)

## Оставшиеся различия

- Для сделки используется статичный ракурс с исходными смещениями камеры. Анимированный пролёт камеры и декоративный боб в руке торговца пока отсутствуют.
- Участки маршрута сгенерированных NPC между исходными точками прямые. Перенос всей логики погони за Гарри выходит за рамки реакции на контакт.
