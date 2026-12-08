# /goal: Этап 13 — закрытие: инвентаризация и протоколы

## Цель
Закрыть раздел 13 `PLAN.md`: пересчитать инвентаризацию и подготовить протоколы.

## Что сделать
1. Пересчитать `ScriptCompletionInventory.csv` и `EmbeddedSceneInventory.csv`: все сценарии с двумя прогонами.
   - Учесть map-embedded сцены (например, `Adv4Greenhouse.unr.CutScene0..4`), которые текущий генератор может не видеть.
   - Зафиксировать `18040HouseCup.int` (14 стартов, 0 в инвентаризации из-за смены карты до `finish`).
   - Отметить `00308Quidditch*`.
2. Собрать список всех сцен с двумя разными логами на одной сборке; отметить пробелы.
3. Подготовить черновики обновлений `STATUS.md`, `README.md`, `CAMPAIGN.md` и протоколы прогонов (не перезаписывай оригиналы — верни diff/текст родителю).
4. Приложить ссылки на логи/кадры.

## Куда смотреть
- `Builds/Verification/ScriptCompletionInventory.csv`, `EmbeddedSceneInventory.csv`.
- `Builds/Verification/Routes/*/player.log` — источники двух прогонов.
- `PLAN.md` (раздел 13), `AGENTS.md`.

## Приёмка
- CSV пересчитаны, каждому сценарию сопоставлены два лога (или явно отмечен пробел).
- Готовые тексты/диффы для `STATUS.md`/`README.md`/`CAMPAIGN.md`.
- Отчёт со ссылками.

## Ограничение
Не трогай кадры входа теплицы после шкуры бумсланга.

## Координация
- Файлы `PLAN.md`/`STATUS.md`/`README.md`/`CAMPAIGN.md` не перезаписывай — верни предложения.
- Сборка/запуск (если нужны) только под общим локом (`goals/COORDINATION.md`).
- Результат допиши в конец этого файла.

## Результат

Выполнено 2026-12-07, снимок **00:30:34 +01:00**, просканировано **1313** журналов `*.log`. Сборка и запуск не выполнялись, общий лок не требовался; кадры и логи теплицы не изменялись (только чтение).

### Что пересчитано

- `Builds/Verification/ScriptCompletionInventory.csv` — 212 непустых `System/cutscenes/*.int` (два файла по 0 байт исключены: `17020GoToMM.int`, `17090OpenErUp2.int`). Добавлены колонки `TwoRunBuild` и `UnfinishedStarts`; `ExampleLog`/`SecondLogSameBuild` теперь всегда показывают пару с одной сборки.
- `Builds/Verification/EmbeddedSceneInventory.csv` — 228 встроенных `Map.unr.CutSceneN` с `aThreadScripts` на 21 карте. 139 из них раньше не попадали в реестр, потому что не встречались в логах; теперь отмечены как `NO-RUNS`.
- `Builds/Verification/SceneRunCoverage.csv` — новый сводный файл на 440 строк: `Kind`, `Script`, `Map`, `Status` (`PAIRED`/`ONE-RUN`/`NEVER-FINISHED`/`NO-RUNS`), `TwoRunBuild`, два лога, `LatestBuildWithCompletion`, `UnfinishedStarts`, примечания.
- `Builds/Verification/EmbeddedSceneManifest.csv` — статический список 451 акторов `CutScene`; 228 с `aThreadScripts`, 223 с внешним `.int`/без встроенных потоков.
- Инструменты: `tools/script_completion_inventory.py`, `tools/embedded_scene_inventory.py`, `tools/scene_run_coverage.py`.
- Резервные копии старых CSV: `Builds/Verification/PreviousInventory-20261207-0030/`.

Проверка пар: для всех 218 строк `Status=PAIRED` оба журнала существуют, имеют одинаковую метку `TwoRunBuild` и содержат `finish` этого сценария — расхождений 0. Байт-идентичных пар 0, то есть это разные файлы.

### Итоги

| Реестр | Всего | Два лога на одной сборке | Один лог | Старт без `finish` | Нет прогонов |
|---|---:|---:|---:|---:|---:|
| `.int` | 212 | 138 | 1 | 9 | 64 |
| Встроенные | 228 | 80 | 7 | 2 | 139 |
| **Итого** | **440** | **218** | **8** | **11** | **203** |

### Спецслучаи

- `18040HouseCup.int`: **14 стартов, 0 финишей**. `GreatHall_G` в `GState180` уходит в `Credits` до `finish`; старты в `HouseCup-1/2`, `HouseCup-fix1/2`, `CupWalk-*`, `CupFloor081935-12/13`, `PlacedTorch081540-Maps/*`. Протокол: `CupWalk-082219-EarnedA/B.log`, кадр `CupWalk-082219-EarnedA.png`.
- `00308Quidditch*`: устаревшие нули заменены реальными парами — у `Intro` максимум 8 логов, пара на 19:17:23 (`Routes/quid-final-C/D`); `EnterTrenchRun` 5, `LeaveTrenchRun` 5, `HarryDie` 4 (09:03:35), `WIN` 2 (08:50:54), `LOSS_Seeker` 2 (08:47:35). `00308QuidditchWinCUP.int`, `00307QuidditchCamLesson1/2.int`, `TEMPQuidCup.int` не встречаются ни в картах, ни в логах.
- `Adv4Greenhouse.unr.CutScene0..4`: все 5 подтверждены как встроенные (`aThreadScripts`). Пары: `CutScene1` — `BoomslangTouch-3/4.log`; `CutScene3` — `Routes/green-A` + `Routes/green-probe`. `CutScene0/2/4` — по одному прогону `Routes/green-A`; это пробел, прогоны принадлежат параллельной цели по теплице и в протокол этапа 13 не включались.
- `HPCSetUp.int` (0 прогонов) после пересчёта карт получил `Entryhall_hub`; также заполнены `SetRon&HerGStair_GState115.int` и `SetUpRon&HerGStairs_GState160.int` (`Grandstaircase_hub`). Это исправление колонки карт, а не новые прогоны.
- `17090OpenErUp2.int` (0 байт) упоминается в `Grandstaircase_hub.unr`, но сценарием не является; при появлении содержимого его нужно добавить в реестр.

### Пробелы

- `.int` без `finish` (9): `04070FollowVoice`, `1040Password`, `13020GoToSponge`, `14050Riddle`, `18040HouseCup`, `Ch1RictuEnd`, `Ch2SkurgeIntro`, `FirstHousePointCeremony`, `GiveMeKids`.
- `.int` с одним прогоном (1): `12060Adv7EctoStreamCut.int`.
- `.int` без прогонов (64), в т.ч. 12 без ссылки на карту: `00307QuidditchCamLesson1/2.int`, `00308QuidditchWinCUP.int`, `02080Ch1BridgeCounterWRoom.int`, `02080Ch1BridgeCounterWRoom2.int`, `10050DumbHat.int`, `105000GoldExplain.int`, `15050Adv9aForest.int`, `HagridBumpScene020.int`, `LevelStart_GrandStairHub_GState140/150.int`, `TEMPQuidCup.int`.
- Встроенные без `finish` (2): `Adv7SlythComRoom.unr.CutScene7` (12 стартов), `Grounds_Night.unr.CutScene0` (6).
- Встроенные с одним прогоном (7): `Adv4Greenhouse.unr.CutScene0/2/4`, `Adv7SlythComRoom.unr.CutScene16`, `Ch2Skurge.unr.CutScene2`, `Ch3Diffindo.unr.CutScene9`, `Grounds_hub.unr.CutScene11`.
- Встроенные без прогонов (139): полный список в `EmbeddedSceneInventory.csv` / `SceneRunCoverage.csv`; больше всего `Grandstaircase_hub` (35), `Entryhall_hub` (17), `Ch3Diffindo` (15), `Ch2Skurge` (12), `Adv3DungeonQuest` (11), `Adv7SlythComRoom` (8).

### Документы

Готовые тексты для `STATUS.md`, `README.md`, `CAMPAIGN.md` и `PLAN.md` §13 — в `Builds/Verification/Notes/closing-stage13.md`, раздел 7. Оригиналы не перезаписывались. Там же методика, таблица покрытия по картам, протоколы и ссылки на логи/кадры.

### Ограничения

- Сборка в `Builds/Windows` обновилась параллельной целью в **00:29:42** уже во время снимка; двух прогонов именно этой сборки нет (единственный журнал `Routes/mech-probe-ch3/player.log` без завершённых сцен). В шапке `STATUS.md` на момент снимка всё ещё было `00:15:59` — при применении черновика учесть актуальную метку.
- Журналы теплицы продолжали дописываться; числа по `Adv4Greenhouse` могут вырасти. Снимок зафиксирован в 00:30:34.
- Инвентарь подтверждает только запуск/парное завершение сценариев, но не визуальное совпадение, анимации, свет, звук, камеру и столкновения; приёмка по `AGENTS.md` по-прежнему требует отдельных проверок и кадров.
