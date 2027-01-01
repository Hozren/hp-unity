# Прогрессия матчей квиддича: рост `QuidditchMatchIndex` и защита повторного интро

> **Проверенная сборка — `2026-12-29 17:33:59 +01:00`** (`Assembly-CSharp.dll` SHA-256 `AA567876CA678601FBCD103C97D869E0D344C41486B02E3F2CEF208C07B3BDC2`). История: `17:15:12` (чистое подключение QA-драйвера), `17:03:19` (защита от падения после победы при возврате в хаб), `16:50:49` (защита от падения в повторном интро), `16:35:20` (исправлена прогрессия индекса), `16:30:17` (QA-драйвер остаётся на `Quidditch`, `quidcatch` ещё нет), `16:22:31` (базовая линия до исправления).

> **Дополнение (сборка `2026-12-29 18:37:20 +01:00`, SHA-256 `06EB9FF4C60565865D4ED6BE2FB4A92733ED83C4AA71764A31A5CDED2581F134`).** Зависание `GiveMeKids.int` на `GFemSly4 RunTo GFemSly4_Loc` исправлено: маркер `CutMark30` с тегом `GFemSly4` разрешается fallback-ом для `CutMark`, опечатка `Figet_2` находит `fidget_2`. Полный финальный матч [ui-fix23-quid-final-givemekids2-1080](../Routes/ui-fix23-quid-final-givemekids2-1080/player.log) (индекс 5, здоровье 40): победа 150–130, `GiveMeKids` start→finish (time 139.65), `LeaveTrenchRun` finish (time 148.29), итоговый индекс 5 и шесть результатов. Подробности — [CutsceneAnimations](../CutsceneAnimations/README.md).

> **Регресс (сборка `2026-12-29 18:58:16 +01:00`, SHA-256 `9947617D9E41699A2EC428B485D49E18CC297896B7C74495450890B308263C46`).** Полный финальный матч [ui-fix28-quid-final-regress2-1080](../Routes/ui-fix28-quid-final-regress2-1080/player.log): победа 160–120, `GiveMeKids` finish (time 139.28), `LeaveTrenchRun` finish (time 147.94), итоговый индекс 5 и шесть результатов (последний 160–120). В журнале 6 разных музыкальных треков (`Music playing`) и SFX `Fanfare_Win`/`FanFare_Win`; одного `Front_End_Music` недостаточно. Короткий [ui-fix28-quid-final-regress-1080](../Routes/ui-fix28-quid-final-regress-1080/player.log) дал 170–130, но остановился до конца траншеи. Подробности — [CutsceneAnimations](../CutsceneAnimations/README.md).

## Что было не так: индекс не рос

`SnitchLeague.ResolveLeague` записывал результат матча через `league.RecordQuidditch(Mathf.Clamp(league.QuidditchMatchIndex, 0, 5), ...)`, но сам `QuidditchMatchIndex` нигде не увеличивался. В итоге каждый матч писался в ячейку 0 и перезаписывал предыдущий результат. Это расходится с сохранённым тестовым слотом [quidditch-results-slot.json](../UiPolish/quidditch-results-slot.json), где при пяти сыгранных матчах `quidditchMatchIndex = 5` и заполнены ячейки 0–4.

### Исправление прогрессии

В `Unity/Assets/Scripts/Cutscenes/SnitchLeague.cs` после `RecordQuidditch` добавлено:

```csharp
if (!died) league.QuidditchMatchIndex = Mathf.Min(5, league.QuidditchMatchIndex + 1);
```

- Обычное завершение матча (снитч поймала любая сторона, победа или поражение) сдвигает индекс на следующую ячейку, поэтому результаты идут по порядку и не перезаписываются.
- Смерть Гарри в полёте (`died == true`) индекс не меняет: игрок возвращается в `Grounds_hub` переиграть тот же матч.
- `Mathf.Min(5, ...)` не выпускает индекс за пределы шести ячеек `quidditchResults`.

Для проверки не-смертельного пути в partial-класс `SnitchLesson` (файл `SnitchLeague.cs`) добавлен тестовый хук `DebugRivalCatch()` (соперник ловит снитч без смерти), а в QA-драйвер — команда `quidcatch`. В `HerbWalkQA.Allowed()` добавлена карта `Quidditch`, чтобы драйвер оставался на ней и матч успевал начаться. Это изменения только тестовой инфраструктуры, геймплей не затрагивают.

## Второй дефект: урон от падения в повторном интро

После исправления прогрессии открылся путь ко второму матчу, и выяснилось, что вступительная сцена повторного матча (`00308QuidditchIntro.int`, ветка `NotFirstNorFinalMatch`) наносит Гарри урон от падения. При переходе из хаба по событию `ChangeLevelQuiditch` (`Grounds_hub GState035` → `Quidditch.unr GState035`) герой при выпуске из кат-сцены оказывается над ареной и падает: в журнале `Harry damaged 60 (raw 50)`.

- При здоровье 100 Гарри выживал (оставалось 40), но терял здоровье на ровном месте; матч 1 стартовал.
- При здоровье 40 (обычное значение после матча) урон убивал Гарри, карта перезагружалась, интро начиналось заново — в `ui-quid-next2-1080` два `DRV RESPAWN`, матч так и не начался.
- Первый матч, загруженный напрямую (`Quidditch.unr GState035`, индекс 0), урона не получал ни при 100, ни при 40 HP.

### Исправление

- `Unity/Assets/Scripts/Preview/PreviewMovement.cs` — добавлен `internal void ProtectFromFall(float seconds = .5f)`, продлевающий тот же `fallProtectionTime`, что даёт `NoFallingDamageTrigger`.
- `Unity/Assets/Scripts/Cutscenes/SnitchLesson.cs` — в `Update()` при `phase == Phase.Idle && league != null` защита от падения продлевается каждый кадр. Как только матч стартует (`phase = Pursuit`), продление прекращается и защита истекает. На другие карты и обычную игру это не влияет: `SnitchLesson` есть только на карте квиддича.

Затронутые файлы этой части:

- `Unity/Assets/Scripts/Preview/PreviewMovement.cs` — `ProtectFromFall`;
- `Unity/Assets/Scripts/Cutscenes/SnitchLesson.cs` — продление защиты в `Update()`, пока лига ждёт старта;
- входные файлы: [quidditch-next.input](quidditch-next.input), [quidditch-next2.input](quidditch-next2.input), [hub-index1-health100-slot.json](hub-index1-health100-slot.json) (копия сейва хаба с `health: 100`);
- исходный сейв хаба с 40 HP — [campaign-slot-6.json](../Routes/ui-quid-match1-1080/campaign-slot-6.json).

## Третий дефект: падение после победы при возврате в хаб

Автопилот `--verify-final-quidditch` полностью сыграл матч 1 и выиграл его. После победы `00308QuidditchWIN.int` по `LoadGrounds` загружает `Grounds_hub`, и на сборке `16:50:49` во время этой загрузки срабатывало `Harry damaged 120 (raw 100), health 0`: защита от падения в `SnitchLesson.Update` стояла после раннего выхода `BlocksDebugInput`, а он истинен при активном экране загрузки. Защита истекала, и после освобождения Гарри в победной сцене гравитация сбрасывала его с высоты до смены карты. Срабатывал `DRV RESPAWN`, и итоговый слот оставался с `quidditchMatchIndex 1` и пустой ячейкой 1 — победа терялась.

### Исправление (сборка `17:03:19`)

- `Unity/Assets/Scripts/Cutscenes/SnitchLesson.cs` — блок продления `ProtectFromFall()` при `phase == Phase.Idle && league != null` перенесён выше проверки `Hp2.Player.CampaignPauseMenu.BlocksDebugInput`, поэтому защита действует и во время экрана загрузки хаба. После старта матча (`phase = Pursuit`) она по-прежнему не продлевается и истекает.

## Четвёртый дефект: падение при входе в финальную траншею

Финальный матч (индекс 5) на сборке `17:15:12` при здоровье 40 погибал после входа в траншею: `00308Quidditch_EnterTrenchRun.int` выпускал Гарри с высоты — `Harry damaged 60 (raw 50), health 0`, `DRV RESPAWN`, результат не записывался. Причина: защита от падения в `SnitchLesson.Update` продлевалась только при `phase == Phase.Idle`, а вход в траншею идёт через `Phase.TrenchIntro`.

### Исправление (сборка `17:33:59`)

`SnitchLesson.Update` теперь продлевает `ProtectFromFall()` при `league != null` в любой фазе загруженного матча. Урон падения не относится к полёту (в матче здоровьем управляет `flyingHealth`), поэтому это не меняет урон от соперника, стен и бладжеров.

## Проверка прогрессии

Все прогоны — Windows-сборка, 1920×1080, стартовый слот [initial-slot-6.json](../Routes/readme-gallery-quidditch-2/initial-slot-6.json) (`Quidditch.unr`, `GState035`), если не указано иное. Матч 0 начинается примерно через 29 секунд после загрузки.

### Базовая линия до исправления (сборка `16:30:17`)

| Прогон | Что проверено | Результат |
| --- | --- | --- |
| `ui-quid-baseline3-1080` | F1 во время полёта → физический клик «Обнулить HP» → смерть Гарри | exit 0; в журнале `Quidditch league result 0-150 ... event=HarryDie`; сохранённая отладочная копия: `quidditchMatchIndex 0`, заполнена только ячейка 0; [лог](../Routes/ui-quid-baseline3-1080/player.log) · [F1 в полёте](../Routes/ui-quid-baseline3-1080/flight-debug.png) |

Базовая линия подтвердила: результат записывается, но индекс не растёт. (Первый прогон этого же входа на `16:22:31` не успел начать матч — QA-драйвер тогда завершал процесс на карте `Quidditch`; это и привело к добавлению карты в `Allowed()`.)

### После исправления прогрессии (сборка `16:35:20`)

| Прогон | Что проверено | Результат |
| --- | --- | --- |
| `ui-quid-rival-1080` | Соперник ловит снитч (`quidcatch`) — обычное завершение без смерти; `save` | exit 0; `Quidditch league match 0 started`, `Quidditch league result 0-150, ... event=LOSS`, `DRV QUIDCATCH True`; в сохранённом `campaign-slot-6.json` — **`quidditchMatchIndex 1`**, результат записан в ячейку 0; [лог](../Routes/ui-quid-rival-1080/player.log) · [кадр после матча](../Routes/ui-quid-rival-1080/after-quidcatch.png) |
| `ui-quid-death-1080` | Смерть в полёте (F1 → физический клик «Обнулить HP», как в базовой линии) | exit 0; `event=HarryDie`; в отладочной копии **`quidditchMatchIndex 0`**, результат записан в ячейку 0; [лог](../Routes/ui-quid-death-1080/player.log) · [F1 в полёте](../Routes/ui-quid-death-1080/flight-debug.png) |
| `ui-quid-start-1080` | Чистый старт матча без принудительного результата (`quidditch-start.input`) | exit 0; `Quidditch league match 0 started`, строки `Quidditch league result` в журнале нет |

Итог: индекс растёт только после завершённого матча и не растёт после смерти. Смерть по-прежнему возвращает в `Grounds_hub` с тем же матчем для переигровки.

### Проверка на сборке `16:50:49`

| Прогон | Что проверено | Результат |
| --- | --- | --- |
| `ui-quid-rival2-1080` | Обычное завершение матча 0 (`quidcatch`) на финальной сборке | exit 0; `event=LOSS`, `DRV QUIDCATCH True`; сохранённый слот — `Quidditch.unr GState035`, **`quidditchMatchIndex 1`**, результат 0–150 в ячейке 0; ошибок в журнале нет; [лог](../Routes/ui-quid-rival2-1080/player.log) · [кадр после матча](../Routes/ui-quid-rival2-1080/after-quidcatch.png) |
| `ui-quid-death2-1080` | Смерть в полёте (F1 → физический клик «Обнулить HP») на финальной сборке | exit 0; `event=HarryDie`; в отладочной копии **`quidditchMatchIndex 0`**; ошибок нет; [лог](../Routes/ui-quid-death2-1080/player.log) |
| `ui-quid-health40-first2-1080` | Первый матч при здоровье 40 (регресс) | exit 0; `Quidditch league match 0 started`, `Harry damaged` отсутствует; [кадр](../Routes/ui-quid-health40-first2-1080/match-running-2.png) · [лог](../Routes/ui-quid-health40-first2-1080/player.log) |

### Повторный матч из хаба

| Прогон | Что проверено | Результат |
| --- | --- | --- |
| `ui-quid-next-title-1080` | на `16:35:20`, `--verify-npc-ground`: попытка дойти до матча 1 через `tp` к `QuidditchKiosk0` | exit 0; переход не сработал (киоск не является триггером), матч не начался; [лог](../Routes/ui-quid-next-title-1080/player.log) |
| `ui-quid-next2-1080` | на `16:35:20`, сейв хаба с 40 HP, событие `ChangeLevelQuiditch` | **дефект воспроизведён**: `Harry damaged 60 (raw 50), health 0`, два `DRV RESPAWN`, матч не стартовал; [лог](../Routes/ui-quid-next2-1080/player.log) |
| `ui-quid-next3-1080` | на `16:35:20`, тот же переход с 100 HP | `Harry damaged 60 (raw 50), health 40`, но матч 1 стартовал; [кадр матча 1](../Routes/ui-quid-next3-1080/quidditch-match.png) · [лог](../Routes/ui-quid-next3-1080/player.log) |
| `ui-quid-next4-1080` | на `16:50:49`, сейв хаба с 40 HP, тот же переход | exit 0; `Quidditch league match 1 started`, `Harry damaged` отсутствует, `DRV RESPAWN` отсутствует; [кадр матча 1](../Routes/ui-quid-next4-1080/quidditch-match2.png) · [лог](../Routes/ui-quid-next4-1080/player.log) |
| `ui-quid-next5-1080` | на `16:50:49`, тот же переход с 100 HP | exit 0; `Quidditch league match 1 started`, `Harry damaged` отсутствует; [кадр матча 1](../Routes/ui-quid-next5-1080/quidditch-match2.png) · [лог](../Routes/ui-quid-next5-1080/player.log) |

В `ui-quid-next4-1080` и `ui-quid-next5-1080` в журналах есть по 70 и 73 `NullReferenceException` в `HerbWalkQA.Tick` во время загрузки карты — это шум тестового флага `--verify-npc-ground` (в прогонах `ui-quid-next2-1080` и `ui-quid-next3-1080` на прежней сборке таких исключений тоже 70 и 72). Игрового кода и результатов матча это не касается; прогоны завершились с кодом 0.

### Проверка на сборке `17:03:19`

| Прогон | Что проверено | Результат |
| --- | --- | --- |
| `ui-quid-play1-1080` | До исправления (`16:50:49`), автопилот матча 1 | победа 150–110, `event=WIN`, но затем `Harry damaged 120 (raw 100), health 0`, `DRV RESPAWN`; итоговый слот — `Grounds_hub.unr GState035`, **`quidditchMatchIndex 1`**, ячейка 1 пустая; [лог](../Routes/ui-quid-play1-1080/player.log) |
| `ui-quid-play1b-1080` | После исправления, тот же автопилот матча 1 | exit 0; матч 1 выигран 150–120 (`event=WIN`), `Harry damaged` и `DRV RESPAWN` отсутствуют, возврат в `Grounds_hub`, в финальном слоте — **`quidditchMatchIndex 2`**, результаты: матч 0 — 0–150 поражение, матч 1 — 150–120 победа; [полёт матча 1](../Routes/ui-quid-play1b-1080/auto-30.png) · [лог](../Routes/ui-quid-play1b-1080/player.log) |
| `ui-quid-next6-1080` | Сейв хаба после победы (`quidditchMatchIndex 2`, здоровье 40), событие `ChangeLevelQuiditch` | exit 0; `Quidditch league match 2 started`, `Harry damaged` и `DRV RESPAWN` отсутствуют, HUD показывает соперника Слизерин; [кадр матча 2](../Routes/ui-quid-next6-1080/quidditch-match2.png) · [лог](../Routes/ui-quid-next6-1080/player.log) |
| `ui-quid-page-1080` | Экран результатов квиддича в паузе на реальном сейве после победы (`quidditchMatchIndex 2`) | exit 0; страница показывает «Сыграно матчей: 2  Побед: 1»: матч 1 (Пуффендуй) — 0:150 поражение, матч 2 (Равенкло) — 150:120 победа, матчи 3–6 — «Не сыгран»; [экран результатов](../Routes/ui-quid-page-1080/quidditch-results.png) · [лог](../Routes/ui-quid-page-1080/player.log) |
| `ui-quid-health40-first3-1080` | Первый матч при 40 HP | exit 0; `Quidditch league match 0 started`, `Harry damaged` отсутствует; [лог](../Routes/ui-quid-health40-first3-1080/player.log) |
| `ui-quid-rival3-1080` | Обычное завершение матча 0 (`quidcatch`) | exit 0; `DRV QUIDCATCH True`, сохранённый слот — **`quidditchMatchIndex 1`**, результат 0–150 в ячейке 0; [лог](../Routes/ui-quid-rival3-1080/player.log) |
| `ui-quid-death3-1080` | Смерть в полёте (F1 → физический клик «Обнулить HP») | exit 0; `event=HarryDie`, отладочная копия — **`quidditchMatchIndex 0`**; [лог](../Routes/ui-quid-death3-1080/player.log) |

В `ui-quid-play1b-1080` журнал содержит 72 `NullReferenceException` в `HerbWalkQA.Tick` — тот же шум флага `--verify-npc-ground`; ошибок игры и урона нет.

### Проверка на сборке `17:15:12` (исправление QA-драйвера)

На сборке `17:15:12` изменён только тестовый QA-драйвер: `HerbWalkQA.Tick()` теперь ждёт появления `CutsceneDirector` и `SpellInteraction` перед подключением к карте, поэтому `NullReferenceException` при `--verify-npc-ground` больше не возникает. Игровая логика совпадает с `17:03:19`.

| Прогон | Что проверено | Результат |
| --- | --- | --- |
| `ui-quid-next7-1080` | Матч 1 из сейва хаба (индекс 1, здоровье 40) с `--verify-npc-ground` | exit 0; `Quidditch league match 1 started`, `Harry damaged` и `DRV RESPAWN` отсутствуют, **`NullReferenceException` — 0**; [лог](../Routes/ui-quid-next7-1080/player.log) |
| `ui-quid-page2-1080` | Страница результатов в паузе на сейве после победы (`quidditchMatchIndex 2`) с `--verify-npc-ground` | exit 0; «Сыграно матчей: 2  Побед: 1», матч 1 — 0:150, матч 2 — 150:120, остальные «Не сыгран»; **NRE — 0**; [экран результатов](../Routes/ui-quid-page2-1080/quidditch-results.png) · [лог](../Routes/ui-quid-page2-1080/player.log) |
| `ui-quid-play2-1080` | Автопилот матча 2 из сейва после победы в матче 1 (индекс 2, здоровье 40) | exit 0; матч 2 (Слизерин) выигран 150–110 (`event=WIN`), `Harry damaged` и `DRV RESPAWN` отсутствуют; в финальном слоте — **`quidditchMatchIndex 3`**, заполнены результаты матчей 0–2; **NRE 0**; [лог](../Routes/ui-quid-play2-1080/player.log) |
| `ui-quid-page3-1080` | Страница результатов после двух побед (`quidditchMatchIndex 3`) | exit 0; «Сыграно матчей: 3  Побед: 2»: матч 1 (Пуффендуй) — 0:150, матч 2 (Равенкло) — 150:120, матч 3 (Слизерин) — 150:110, матчи 4–6 — «Не сыгран»; **NRE 0**; [экран результатов](../Routes/ui-quid-page3-1080/quidditch-results.png) · [лог](../Routes/ui-quid-page3-1080/player.log) |
| `ui-quid-play3-1080` | Автопилот матча 3 | exit 0; победа 150–120, слот с `quidditchMatchIndex 4`, результаты 0–3; без урона, NRE 0; [лог](../Routes/ui-quid-play3-1080/player.log) |
| `ui-quid-play4-1080` | Автопилот матча 4 | exit 0; победа 150–120, слот с `quidditchMatchIndex 5`, результаты 0–4; без урона, NRE 0; [лог](../Routes/ui-quid-play4-1080/player.log) |
| `ui-quid-play5-1080` | Финальный матч (индекс 5) при здоровье 40, до исправления | **дефект воспроизведён**: после `00308Quidditch_EnterTrenchRun.int` — `Harry damaged 60 (raw 50), health 0`, `DRV RESPAWN`, результат 5 не записан; [лог](../Routes/ui-quid-play5-1080/player.log) |

### Проверка на финальной сборке `17:33:59`

| Прогон | Что проверено | Результат |
| --- | --- | --- |
| `ui-quid-play5b-1080` | Финальный матч (индекс 5) при здоровье 40 с траншеей | exit 0; `Quidditch league result 160-120, Gryffindor won=True, event=LeaveTrenchRun`, `Fanfare_Win`, `Snitch released by seeker`, `WonQuidditch`, возврат в `Grounds_hub`; `Harry damaged` и `DRV RESPAWN` отсутствуют; в финальном слоте — `quidditchMatchIndex 5`, заполнены все шесть результатов (матч 5 — 160–120 победа); NRE 0; [лог](../Routes/ui-quid-play5b-1080/player.log) · [церемония, субтитр](../Routes/ui-quid-play5b-1080/auto-105.png) · [церемония крупно](../Routes/ui-quid-play5b-1080/auto-120.png) |
| `ui-quid-page4-1080` | Экран результатов после финала | exit 0; «Сыграно матчей: 6  Побед: 5»: 0:150 (поражение), 150:120, 150:110, 150:120, 150:120, 160:120 (победы), все шесть карточек заполнены; NRE 0; [экран результатов](../Routes/ui-quid-page4-1080/quidditch-results.png) · [лог](../Routes/ui-quid-page4-1080/player.log) |
| `ui-quid-play5c-1080` | Финальный матч (индекс 5) при здоровье 40, повторный независимый прогон | exit 0; победа **160–120**, `LeaveTrenchRun`/`WonQuidditch`/`Fanfare_Win`, возврат в `Grounds_hub`; `Harry damaged` и `DRV RESPAWN` отсутствуют, NRE 0; слот с `quidditchMatchIndex 5` и результатом 5 — 160–120 победа; [лог](../Routes/ui-quid-play5c-1080/player.log) |
| `ui-quid-loss-final-a-1080` | Загрузка слота с индексом 1 и поражением 0–150 (карта `Quidditch.unr GState035`) на финальной сборке | exit 0; `00308QuidditchLOSS_Seeker.int` start→finish, затем `Campaign checkpoint Grounds_hub.unr GState035`; ошибок нет; [лог](../Routes/ui-quid-loss-final-a-1080/player.log) |
| `ui-quid-loss-final-b-1080` | Повтор того же прогона | exit 0; сцена поражения снова пройдена, `Campaign checkpoint Grounds_hub.unr GState035`; ошибок нет; [лог](../Routes/ui-quid-loss-final-b-1080/player.log) |
| `ui-quid-death5c-1080` | Смерть в полёте на финальной сборке: F1 → «Обнулить HP» после поднятия окна topmost | exit 0; `Quidditch league result 0-150, Gryffindor won=False, event=HarryDie`; `00308Quidditch_HarryDie.int` начата; отладочная копия — `quidditchMatchIndex 0`; сцена не успела завершиться до `stop` (поэтому не засчитана как второй полный прогон `HarryDie`); [лог](../Routes/ui-quid-death5c-1080/player.log) |
| `ui-quid-death5f-1080` | Смерть в полёте на финальной сборке (повтор после `death5c`), F1 → «Обнулить HP» | exit 0; `event=HarryDie`, `00308Quidditch_HarryDie.int` start→finish, `DRV EXIT ...Grounds_hub.unr GState035`; отладочная копия — **`quidditchMatchIndex 0`**, результат 0–150; [лог](../Routes/ui-quid-death5f-1080/player.log) |
| `ui-quid-death5g-1080` | Второй полный прогон смерти на финальной сборке | exit 0; `event=HarryDie`, `00308Quidditch_HarryDie.int` start→finish, `DRV EXIT ...Grounds_hub.unr GState035`; отладочная копия — **`quidditchMatchIndex 0`**, результат 0–150; [лог](../Routes/ui-quid-death5g-1080/player.log) |
| `ui-quid-play0-1080` | Свежий слот (`Quidditch.unr GState035`, здоровье 100), матч 0 автопилотом | exit 0; матч 0 (Пуффендуй) выигран 150–130 (`event=WIN`), `Harry damaged` и `DRV RESPAWN` отсутствуют; финальный слот — `Grounds_hub.unr GState035`, **`quidditchMatchIndex 1`**, результат 0 записан; NRE 0; [лог](../Routes/ui-quid-play0-1080/player.log) |
| `ui-quid-death4-1080` | Смерть в полёте (F1 → физический клик «Обнулить HP») | exit 0; `Quidditch league result 0-150, Gryffindor won=False, event=HarryDie`; отладочная копия — **`quidditchMatchIndex 0`**; [лог](../Routes/ui-quid-death4-1080/player.log) |

### Ранее наблюдавшееся: переход после поражения

| Прогон | Что проверено | Результат |
| --- | --- | --- |
| `ui-quid-match1-1080` | Загрузка слота `ui-quid-rival-1080` (индекс 1, `Quidditch.unr GState035`): выбор сцены после матча и возврат в хаб | exit 0; запущена `00308QuidditchLOSS_Seeker.int`, затем `Campaign checkpoint Grounds_hub.unr GState035`; итоговый `campaign-slot-6.json` — `Grounds_hub.unr GState035`, **`quidditchMatchIndex 1`**, в ячейке 0 сохранено поражение 0–150; [лог](../Routes/ui-quid-match1-1080/player.log) |
| `ui-quid-match1b-1080` | Загрузка этого сейва хаба (`Grounds_hub.unr GState035`, индекс 1) на `16:35:20` без `--verify-npc-ground` | QA-драйвер завершает процесс на `Grounds_hub`, матч 1 не наблюдался; [лог](../Routes/ui-quid-match1b-1080/player.log) |

Первый прогон подтверждает, что после поражения игра штатно возвращается в `Grounds_hub`, а индекс 1 и результат сохраняются в слоте кампании. Прямая загрузка `Quidditch.unr GState035` с индексом 1 не начинает следующий матч, а проигрывает сцену поражения и уводит в хаб. Запуск следующего матча из хаба подтверждён выше в `ui-quid-next4-1080` и `ui-quid-next5-1080` (с флагом `--verify-npc-ground` и событием `ChangeLevelQuiditch`).

## Ограничения

- Серия из шести матчей пройдена до финала: матч 0 — поражение 0–150 (ранее зафиксировано в `ui-quid-match1-1080`), матчи 1–4 и финальный матч 5 выиграны автопилотом (150–120, 150–110, 150–120, 150–120, 160–120), в слоте хаба `quidditchMatchIndex 5` и заполнены все шесть ячеек; экран результатов — «Сыграно матчей: 6  Побед: 5». Полный цикл кампании от финального матча до титров в этом отчёте не проверялся.
- Матчи 1–5 полностью сыграны только автопилотом `--verify-final-quidditch` (`ui-quid-play1b-1080`, `ui-quid-play2-1080`, `ui-quid-play3-1080`, `ui-quid-play4-1080`, `ui-quid-play5b-1080`, `ui-quid-play5c-1080`); финальный матч проверен в двух независимых прогонах. Без автопилота проверен только старт матча 1.
- В кадрах матча 1 без автопилота (`ui-quid-next4-1080`, `ui-quid-next5-1080`) камера показана с земли: QA `ReplayInput` не выполняет ветку `ApplyFlight`, которая ведёт камеру за Гарри. В `ui-quid-play1b-1080` с автопилотом ветка работает — на кадре [auto-30.png](../Routes/ui-quid-play1b-1080/auto-30.png) обычный вид полёта и HUD (Гриффиндор — Равенкло, 0–30).
- На сборке `17:15:12` шум тестового драйвера `HerbWalkQA.Tick` при `--verify-npc-ground` устранён: в `ui-quid-next7-1080` и `ui-quid-page2-1080` ноль `NullReferenceException`. В более ранних прогонах с этим флагом шум есть (см. выше); без флага его нет.
- Экран результатов в паузе проверен на реальном сейве после победы (`ui-quid-page-1080`): 2 сыгранных матча, 1 победа, счёт 0:150 и 150:120, остальные четыре — «Не сыгран». Кнопок переигровки и полной турнирной сетки по-прежнему нет ([UiPolish](../UiPolish/README.md)).
- Внешние экраны и HUD в этом отчёте не проверялись; см. [UiVisualPass](../UiVisualPass/README.md).
