# Возврат конфет из сундуков и рыцарей, конфета и удар за переход GState

## Повторное открытие и старые сохранения, 29 декабря 2026

Windows `2026-12-29 22:38:16 +01:00`, SHA-256

- Campaign.exe `0E1B64A3C0EBA3482F4C7B57F36CF8811997C0CE3BBED914C116CB9D4799FC7C`
- Assembly-CSharp.dll `FA32EB83CFF69F06D4F638C13057C6C4822073C26526EC2241BA2F445168996C`
- resources.assets `D1876C8C28526B136CC5F0A0959CA5C7F02C65CBE894975EE44E6617DE7CAE30`

На [сборке 19:35:39](../Routes/candy-collision-before/player.log) в Entryhall_hub при старых pickedBeans и нулевых счётчиках три сундука ушли на перезарядку без предметов. У статуи сработал звук, конфет не было. Рыцарь успешно пропустил занятые номера. [Промежуточная проверка](../Routes/candy-collision-A/player.log) выявила отдельную проблему ChestIron1. В активном слоте лежала карточка, а унаследованные конфеты за пределами Count включали перезарядку с пустой партией.

В Unity/Assets/Scripts/Spells в KnightCandyRules и ContainerDrops при новой выдаче выбирается свободный идентификатор с сохранением номера слота. Восстановление выпавших предметов сохраняет прежние ключи. Полученная ранее карточка сундука заменяется конфетой, пустое конфетное пополнение получает одну конфету. GenericSpellSpawner и TriggeredItemSpawns применяют тот же выбор ключа. Повторный контакт во время выдачи больше не отменяет анимацию источника с одними конфетами.

Сборка через Unity `-batchmode -quit -projectPath Unity -executeMethod Hp2.Player.Editor.CampaignBuild.Windows` ([журнал](collision-final-build.log)). Добавлены пять случаев в tests/CandyRules.Tests/KnightCandyRulesTests.cs. Команда `dotnet test tests/CandyRules.Tests/CandyRules.Tests.csproj --no-restore` дала [28/28](collision-tests.log).

Для каждого запуска использовался отдельный профиль. В PowerShell задать `$env:HP2_CANDY_COOLDOWN=5` и выполнить `python tools/run_route.py RUN Verification/CandyRespawn/collision.json --input Verification/CandyRespawn/collision.input` с новым именем RUN. В игре по умолчанию 60 секунд.

| Прогон | ChestGold0 / ChestWood2 | ChestIron0 / ChestIron1 | Статуя / рыцарь | Локальные кадры |
|---|---|---|---|---|
| [A](../Routes/candy-collision-final-A/player.log) | 8 / 8 | 1 / 1 + 1 после перезарядки | 2 / 2 | [Сундук](../Routes/candy-collision-final-A/chest.png), [статуя](../Routes/candy-collision-final-A/prop.png), [рыцарь](../Routes/candy-collision-final-A/knight.png) |
| [B](../Routes/candy-collision-final-B/player.log) | 8 / 8 | 1 / 1 + 1 после перезарядки | 4 / 2 | [Сундук](../Routes/candy-collision-final-B/chest.png), [статуя](../Routes/candy-collision-final-B/prop.png), [рыцарь](../Routes/candy-collision-final-B/knight.png) |

[Контроль без карточек](../Routes/candy-collision-card/player.log) с final-slot.json и card.input дал [WCAndros](../Routes/candy-collision-card/card.png), затем [конфету](../Routes/candy-collision-card/refill.png). Проверяли физическое появление по Dropped item. Для ChestWood2, InvisibleSpawn0 и Knightspawn0 запускали снаряд через use, для остальных сундуков вызывали обработчик через open. Ручное наведение, подбор всей партии, одновременные удары, котлы, SpawnThingy и другие карты в этой проверке не проходили.

## Историческая проверка 02:55

> **Проверенная сборка — `2026-12-29 02:55:00 +01:00`**
> ([build-time.txt](../../Builds/Windows/Campaign_Data/build-time.txt)).
> `Campaign.exe` — SHA-256
> `0E1B64A3C0EBA3482F4C7B57F36CF8811997C0CE3BBED914C116CB9D4799FC7C`;
> `Assembly-CSharp.dll` — SHA-256
> `69D812247E4B93E7355570D3071ADFE50CB811C5FE3F7ACABE6362CF627F3F23`;
> `resources.assets` — SHA-256
> `D1876C8C28526B136CC5F0A0959CA5C7F02C65CBE894975EE44E6617DE7CAE30`.

## Что изменено и зачем

В исходном порте открытый сундук и исчерпанный рыцарь (`GenericSpawner`
класса `Knightspawn`) оставались пустыми навсегда, конфеты за сюжетные
переходы не начислялись, а попадание в рыцаря при старом сохранении могло
не дать видимых конфет. Теперь:

- сундук с конфетным лутом после выдачи всей партии уходит в кулдаун **60 с**,
  затем закрывается и снова доступен для открытия; новая партия получает новые
  ID предметов (`ChestGold0/1/0…`), поэтому уже собранные конфеты прошлой
  партии не мешают новой выдаче;
- рыцарь `Knightspawn` после исчерпания жизней уходит в кулдаун **60 с**, затем
  получает исходное число жизней; счётчик `serial` не сбрасывается, поэтому
  следующие конфеты имеют новые ID;
- успешное попадание в рыцаря гарантирует **минимум одну новую конфету**:
  занятые в `pickedBeans` ID пропускаются с увеличением `serial`, а если
  физический выброс всё же не удался, одна конфета начисляется в инвентарь.
  Это исправляет старые сохранения, где `serial` начинался с `0`, но конфеты
  `Knightspawn0/0…` уже были собраны;
- при реальной смене `GState` через `Harry ChangeGameState` теперь начисляются
  **обе награды сразу**: **+1 конфета** (с HUD-плашкой) и **+1 общая попытка
  удара по рыцарям**. Повторная команда с тем же состоянием и восстановление
  состояния при загрузке сохранения награды не дают;
- общая попытка хранится в `CampaignState.KnightAttempts` и тратится первой при
  следующем успешном попадании в **любого** `Knightspawn`; пока она есть,
  базовые жизни этого рыцаря не расходуются. Когда общих попыток нет и базовые
  жизни исчерпаны, рыцарь уходит в кулдаун. Каждое попадание выдаёт авторское
  число конфет рыцаря (в основном 1–3, у отдельных рыцарей фиксированное
  значение), но не меньше одной новой конфеты;
- общие попытки и состояние кулдауна (поколение/счётчик и момент готовности в
  UTC) сохраняются в слот кампании и переживают смену карты, сохранение и
  загрузку. Просроченный таймер обрабатывается один раз после применения
  снимка мира, без повторного запуска кулдауна.

Кулдаун по умолчанию — 60 с; для ускоренных проверок его можно переопределить
переменной окружения `HP2_CANDY_COOLDOWN` (положительное число секунд).
В проверочных прогонах ниже использован ускоренный кулдаун 5 с; путь с
60 секундами по умолчанию проверялся на предыдущей сборке `02:00:35` и с тех
пор в расчёте длительности не менялся.

## Затронутые файлы

- [CandyRegeneration.cs](../../Unity/Assets/Scripts/Spells/CandyRegeneration.cs) —
  ключи источников, UTC-время, длительность кулдауна;
- [KnightCandyRules.cs](../../Unity/Assets/Scripts/Spells/KnightCandyRules.cs) —
  чистые правила гарантии минимум одной конфеты (без зависимостей от UnityEngine),
  используемые игровым кодом и юнит-тестами;
- [CampaignState.cs](../../Unity/Assets/Scripts/Cutscenes/CampaignState.cs) —
  поколения/таймеры источников, `KnightAttempts`, выдача обеих наград за
  смену `GState`;
- [StoryStateProgress.cs](../../Unity/Assets/Scripts/Cutscenes/StoryStateProgress.cs) —
  число сюжетных переходов для каждого `GState` (для отладочного переключения
  состояния);
- [CampaignSaves.cs](../../Unity/Assets/Scripts/Player/CampaignSaves.cs) — слот
  кампании сохраняет и восстанавливает `candies` и `knightAttempts`;
- [CampaignPlayer.cs](../../Unity/Assets/Scripts/Player/CampaignPlayer.cs) —
  отладочное открытие карты в выбранном `GState` выдаёт накопленные за этот
  `GState` конфеты и общие попытки;
- [MapPreview.cs](../../Unity/Assets/Scripts/Preview/MapPreview.cs) — загрузка
  состояния не начисляет награды за переход;
- [PlacedSpellTargets.cs](../../Unity/Assets/Scripts/Spells/PlacedSpellTargets.cs) —
  кулдаун и повторное закрытие сундуков, новые ID партий;
- [GenericSpellSpawner.cs](../../Unity/Assets/Scripts/Spells/GenericSpellSpawner.cs) —
  кулдаун, возврат жизней, продолжение `serial`, пропуск уже собранных ID,
  гарантированная конфета за попадание и расходование общих попыток;
- [ContainerDrops.cs](../../Unity/Assets/Scripts/Spells/ContainerDrops.cs) —
  генерация новых ID конфет, разбор вложенного ID при восстановлении предметов,
  фильтр «только конфеты» для повторных партий;
- [HerbWalkQA.cs](../../Unity/Assets/Scripts/Player/Verification/HerbWalkQA.cs) —
  только проверочные команды `gstate <GState>` и `candystate <имя>`; `gstate`
  теперь пишет и число общих попыток.
- [CandyRules.Tests.csproj](../../tests/CandyRules.Tests/CandyRules.Tests.csproj) и
  [KnightCandyRulesTests.cs](../../tests/CandyRules.Tests/KnightCandyRulesTests.cs) —
  NUnit-тесты чистых правил.

## Сборка

```powershell
& 'C:\Program Files\Unity\Hub\Editor\6000.0.73f1\Editor\Unity.exe' `
  -batchmode -quit -projectPath 'D:\repos\hp_claude\hp2_campaign\Unity' `
  -executeMethod 'Hp2.Player.Editor.CampaignBuild.Windows' `
  -campaignBuildPath 'D:\repos\hp_claude\hp2_campaign\Builds\Windows\Campaign.exe' `
  -logFile 'D:\repos\hp_claude\hp2_campaign\Verification\CandyRespawn\build.log'
```

[Журнал сборки](build.log). Предыдущие сборки `01:12:29`, `01:14:36`,
`01:24:03`, `02:00:35`, `02:15:31` и `02:44:02` оставлены историческими: в `01:14:36` ещё не был
исправлен порядок применения снимка мира после загрузки сохранения, в
`01:24:03` попадание в рыцаря могло не дать конфет при занятых ID, а в
`02:00:35` за переход `GState` начислялась только конфета без общей попытки
удара; в `02:15:31` правила гарантии ещё не были вынесены в покрытый
юнит-тестами `KnightCandyRules`; в `02:44:02` уже были тесты, но отладочное
переключение на `GState180` ещё не выдавало накопленные попытки.
`Campaign.exe` — лаунчер с неизменным хешем; фактическую сборку
подтверждают метка [build-time.txt](../../Builds/Windows/Campaign_Data/build-time.txt)
и хеш `Assembly-CSharp.dll`.

## Прогоны

Команды запускались из `hp2_campaign`. Для ускорения кулдаун задавался
`HP2_CANDY_COOLDOWN=5`.

### Сквозной сценарий: сундук, рыцарь и обе награды GState

```powershell
$env:HP2_CANDY_COOLDOWN = '5'
python tools/run_route.py candy-final-short-A2 Verification/CandyRespawn/final-slot.json `
  --input Verification/CandyRespawn/final-short.input `
  --require-build '2026-12-29 02:44:02 +01:00' --timeout 180 `
  --assert-regex 'DRV GSTATE after=GState095 beans=[0-9]+ attempts=1' `
  --assert-regex 'DRV GSTATE before=GState095 beans=[0-9]+ attempts=1' `
  --assert-regex 'DRV GSTATE after=GState090 beans=[0-9]+ attempts=2' `
  --assert-regex 'Candy cooldown chest ChestGold0 cycle=0 seconds=5' `
  --assert-regex 'Candy restock chest ChestGold0 cycle=1' `
  --assert-regex 'Dropped item ChestGold0/1/0 \(' `
  --assert-regex 'Dropped item ChestGold0/1/7 \(' `
  --assert-regex 'Candy cooldown knight Knightspawn0 serial=4 seconds=5' `
  --assert-regex 'Candy restock knight Knightspawn0 serial=4 lives=2' `
  --assert-regex 'Dropped item Knightspawn0/4 \(' `
  --assert-regex 'Dropped item Knightspawn0/5 \(' `
  --assert-regex 'Knight Knightspawn0 used shared attempt, remaining=1, baseLives=1' `
  --assert-regex 'Dropped item Knightspawn0/6 \(' `
  --assert-regex 'Dropped item Knightspawn0/7 \('
```

Второй прогон — `candy-final-short-B3` с теми же проверками; число подобранных
конфет в проверках не фиксируется, потому что игрок может автоматически
подобрать упавшую конфету.

| Прогон | Результат | Журнал | Кадры |
|---|---|---|---|
| `candy-final-short-A2` | код 0, все проверки пройдены | [player.log](../Routes/candy-final-short-A2/player.log) | [сундук закрыт](../Routes/candy-final-short-A2/chest-closed.png) · [открыт](../Routes/candy-final-short-A2/chest-open.png) · [после кулдауна](../Routes/candy-final-short-A2/chest-restocked.png) · [рыцарь до](../Routes/candy-final-short-A2/knight-before.png) · [после выдачи](../Routes/candy-final-short-A2/knight-empty.png) · [после кулдауна](../Routes/candy-final-short-A2/knight-restocked.png) |
| `candy-final-short-B3` | код 0, все проверки пройдены | [player.log](../Routes/candy-final-short-B3/player.log) | [сундук](../Routes/candy-final-short-B3/chest-restocked.png) · [рыцарь](../Routes/candy-final-short-B3/knight-restocked.png) |

В обоих прогонах подтверждено:

- `GState090 → GState095`: `beans=1, attempts=1`; повторный `GState095`
  оставил `beans=1, attempts=1`; `GState095 → GState090` дал
  `beans=2, attempts=2` — обе награды и отсутствие начисления за повтор;
- `ChestGold0`: первая партия `ChestGold0/0…7`, кулдаун, после него
  `Candy restock chest … cycle=1`, вторая партия `ChestGold0/1/0…7`;
- `Knightspawn0`: две базовые жизни потрачены, `serial=4`, кулдаун, после него
  `Candy restock knight … serial=4 lives=2`, затем попадание выдало
  `Knightspawn0/4` и `Knightspawn0/5`;
- после двух переходов `GState` общая попытка была потрачена следующим
  попаданием в рыцаря (`remaining=1, baseLives=1`), и выпали
  `Knightspawn0/6` и `Knightspawn0/7`.

### Общий запас попыток

```powershell
$env:HP2_CANDY_COOLDOWN = '5'
python tools/run_route.py candy-attempts-A2 Verification/CandyRespawn/final-slot.json `
  --input Verification/CandyRespawn/knight-attempts.input `
  --require-build '2026-12-29 02:44:02 +01:00' --timeout 180 `
  --assert-regex 'DRV GSTATE after=GState095 beans=[0-9]+ attempts=1' `
  --assert-regex 'DRV GSTATE after=GState090 beans=[0-9]+ attempts=2' `
  --assert-regex 'Knight Knightspawn0 used shared attempt, remaining=1, baseLives=2' `
  --assert-regex 'Knight Knightspawn0 used shared attempt, remaining=0, baseLives=2' `
  --assert-regex 'Candy cooldown knight Knightspawn0 serial=8 seconds=5' `
  --assert-regex 'Candy restock knight Knightspawn0 serial=8 lives=2' `
  --assert-regex 'Dropped item Knightspawn0/9 \('
```

Второй прогон — `candy-attempts-B2` с теми же проверками.

| Прогон | Результат | Журнал |
|---|---|---|
| `candy-attempts-A2` | код 0, все проверки пройдены | [player.log](../Routes/candy-attempts-A2/player.log) |
| `candy-attempts-B2` | код 0, все проверки пройдены | [player.log](../Routes/candy-attempts-B2/player.log) |

После двух переходов `GState` общих попыток стало 2, прямых конфет — 2.
Первые два попадания в `Knightspawn0` потратили общие попытки (остатки 1 и 0),
базовые жизни остались `2`; следующие два попадания потратили базовые жизни
(`lives 2 → 1 → 0`) и включили кулдаун `serial=8`. Все четыре попадания
выдали по две конфеты (`Knightspawn0/0…7`), после кулдауна и восстановления
жизней следующее попадание выдало `Knightspawn0/8` и `Knightspawn0/9`.
Состояние рыцаря после этого: `lives=1, serial=10`.

### Старое сохранение с занятыми ID

```powershell
$env:HP2_CANDY_COOLDOWN = '5'
python tools/run_route.py candy-knight-old-3A Verification/CandyRespawn/knight-old-save-slot.json `
  --input Verification/CandyRespawn/knight-old-save.input `
  --require-build '2026-12-29 02:15:31 +01:00' --timeout 180 `
  --assert-regex 'Dropped item Knightspawn0/4 \(' `
  --assert-regex 'Dropped item Knightspawn0/5 \(' `
  --assert-regex 'Candy cooldown knight Knightspawn0 serial=8 seconds=5' `
  --assert-regex 'Candy restock knight Knightspawn0 serial=8 lives=2' `
  --assert-regex 'Dropped item Knightspawn0/8 \(' `
  --assert-regex 'Dropped item Knightspawn0/9 \('
```

Второй прогон — `candy-knight-old-3B`. В слоте
[knight-old-save-slot.json](knight-old-save-slot.json) заранее записаны
`Entryhall_hub/Knightspawn0/0…3` в `pickedBeans` и нет данных о поколениях.
Оба прогона с кодом 0: новые попадания пропустили занятые ID и выдали
`Knightspawn0/4…9`; старые ID `0…3` не выпадали.

### Сохранение и загрузка

- В слоте `candy-final-short-A/campaign-slot-6.json` записаны `beans=2`,
  `knightAttempts=1`, поколения `Entryhall_hub/ChestGold0 = 2` и
  `Entryhall_hub/Knightspawn0 = 8`.
- [candy-attempts-load-A/player.log](../Routes/candy-attempts-load-A/player.log) —
  загрузка этого слота: `DRV GSTATE before=GState090 beans=2 attempts=1` и
  после той же команды `beans=2 attempts=1`. Общие попытки и прямые конфеты
  восстанавливаются из слота; повторная команда с тем же `GState` награды не
  даёт.
- Проверка сохранения/загрузки таймера сундука с кулдауном 10 с
  (`candy-persist2-A/B2`) выполнена на сборке `01:24:03`; логика хранения
  кулдауна с тех пор не менялась.

## Юнит-тесты гарантии «минимум 1 конфета»

```powershell
dotnet test tests/CandyRules.Tests/CandyRules.Tests.csproj --nologo
```

Результат: **23 теста, 23 пройдено, 0 ошибок**
([журнал](unit-tests.log)). Тесты NUnit проверяют
производственный класс [KnightCandyRules](../../Unity/Assets/Scripts/Spells/KnightCandyRules.cs),
который вызывается из `GenericSpellSpawner`:

- `EmptyPlan_AddsOneGuaranteedCandy`, `NullPlan_StillGivesOneCandy`,
  `PlanWithoutCandy_AddsOneGuaranteedCandy` — при пустом или неконфетном плане
  добавляется `Jellybean`, итог — ровно одна конфета;
- `AnyAuthoredRange_AlwaysPlansAtLeastOneCandy(0..4)` — даже при авторском
  диапазоне 0 конфет план всё равно содержит минимум одну;
- `PlanWithCandy_IsNotChangedAndDoesNotAddAnExtraOne` — если конфеты уже
  запланированы, лишняя не добавляется;
- `NextAvailableId_*` — ID, уже лежащие в `pickedBeans` старого сохранения,
  пропускаются; выбирается первый свободный ID;
- `NoPhysicalDrop_NeedsFallbackAndStillCountsAsOneCandy`,
  `PhysicalDrops_AreKeptAndAlreadySatisfyTheMinimum(1..4)` и
  `WorstCaseHit_EmptyPlanCollectedIdsNoSpawn_IsStillAtLeastOneCandy` — при
  нулевом физическом выбросе срабатывает страховка +1 конфета; при одном и
  более физическом выбросе конфеты сохраняются, итог всегда `>= 1`.
- `DebugStoryState_GrantsCanonicalTransitionCount` и
  `GState180_GivesTwentySixBeansAndTwentySixAttempts` — для `GState180`
  накапливается 26 переходов, то есть 26 конфет и 26 общих попыток; при
  отладочном переключении на `GState180` рыцарь получает не только две базовые
  жизни, но и общий запас попыток.

Тесты используют тот же исходный файл правил, что и Unity-проект
(`Compile Include` в [CandyRules.Tests.csproj](../../tests/CandyRules.Tests/CandyRules.Tests.csproj)),
а не отдельную копию логики.

### Отладочное переключение на `GState180`

Раньше выбор `GState180` в отладочной панели (или открытие карты сразу в этом
состоянии) не проходил 26 сюжетных переходов, поэтому общий запас попыток был
равен 0 и у рыцаря оставались только 2 базовые жизни. Теперь при таком
отладочном открытии карты `CampaignState.GrantDebugStoryRewards()` начисляет
накопленные за выбранный `GState` награды.

Проверка на финальной сборке `02:55:00`, запуск `Entryhall_hub` сразу в
`GState180`:

```powershell
Campaign.exe --game-data ... --map Entryhall_hub --game-state GState180 `
  --verify-scenes --logFile Verification/Routes/candy-debug180/player.log
```

В [player.log](../Routes/candy-debug180/player.log):

- `Debug story state GState180: granted 26 beans and 26 knight attempts`;
- `DRV GSTATE before=GState180 beans=26 attempts=26`;
- `Knightspawn0` загружен с `lives=2` и общим запасом 26 попыток — следующие
  26 успешных попаданий тратят общий запас, а не две базовые жизни.

Регресс [candy-attempts-A4/player.log](../Routes/candy-attempts-A4/player.log)
на этой же сборке прошёл с кодом 0: две общие попытки от переходов
`GState`, расход попыток, четыре попадания по две конфеты, кулдаун и возврат
жизней.

После пересборки старый уже запущенный процесс `Campaign.exe` нужно закрыть и
запустить заново: Unity-плеер не подменяет код в работающем процессе.

## Ограничения и охват

- **Сколько наград к `GState180`:** от новой игры набирается **26 реальных
  переходов** `GState` (25 состояний `GState000…GState180` дают 24 перехода по
  возрастанию плюс два перехода на старте `PrivetDr`: `000 → 010 → 000 → 010`
  через `Part2`, `Part3` и `00030WhompCrash`). Значит, к `GState180` начислено
  **26 прямых конфет и 26 общих попыток удара**. Если все попытки потратить на
  рыцарей, они дадут дополнительно авторское число конфет за каждое попадание
  (минимум по одной; диапазоны у рыцарей разные, в основном 1–3); итог зависит
  от того, по каким рыцарям бить. Повторный `GState010` в `Grounds_Night` при
  уже текущем `010` и закомментированные команды наград не дают.
- Прямая конфета за переход начисляется через `AddBeans`; общая попытка — через
  `AddKnightAttempts`. Обе награды идут только при фактической смене `Current`.
- Проверка выполнена на `Entryhall_hub` (4 `Knightspawn` и 18 `Chest*`).
  Затронут общий код для 20 карт с сундуками и 6 карт с рыцарями
  (`Adv1Willow`, `Adv7SlythComRoom`, `Ch2Skurge`, `Ch3Diffindo`,
  `Entryhall_hub`, `Grandstaircase_hub`); остальные карты отдельными прогонами
  не проверялись.
- Кулдаун применяется к сундукам с конфетным лутом и к `Knightspawn`;
  котлы, горшки, ящики и прочие `GenericSpawner` не изменены. В повторных
  партиях сундука выдаются только конфеты, без случайных шоколадных жаб.
- Несобранные конфеты прошлой партии остаются лежать в мире и могут быть
  собраны позже; они не блокируют следующую партию.
- У рыцаря при повторном входе на карту середины цикла число базовых жизней
  по-прежнему сбрасывается исходной логикой карты; кулдаун и общие попытки
  касаются состояния после исчерпания жизней.
- Время кулдауна — реальное UTC-время, поэтому таймер продолжает идти, пока
  игра закрыта.
