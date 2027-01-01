# Инвентаризация сцен: пересчёт по логам `Verification` (29.12.2026)

30.12.2026 выполнена [отдельная проверка 228 встроенных сценариев](../SceneRoutes/README.md). Таблицы ниже относятся к историческим журналам. Принудительный запуск резервных потоков не подтверждает их использование в кампании.

## Что сделано и зачем

После серии новых прогонов (в том числе квиддича 29.12.2026) устаревшие `Verification/ScriptCompletionInventory.csv`, `Verification/EmbeddedSceneInventory.csv` и `Verification/SceneRunCoverage.csv` содержали нули по `00308Quidditch*` и не учитывали свежие журналы. Инвентаризация пересчитана по текущему дереву `Verification` (7123 журнала) теми же инструментами, что и раньше:

```powershell
python tools/script_completion_inventory.py --output Verification/_inventory-new/ScriptCompletionInventory.csv
python tools/embedded_scene_inventory.py --root Verification --manifest Verification/EmbeddedSceneManifest.csv --output Verification/_inventory-new/EmbeddedSceneInventory.csv
python tools/scene_run_coverage.py --root Verification/_inventory-new --output Verification/_inventory-new/SceneRunCoverage.csv
```

Новые файлы перенесены в корень `Verification`; предыдущий снимок сохранён в [previous-snapshot](previous-snapshot/): [ScriptCompletionInventory.csv](previous-snapshot/ScriptCompletionInventory.csv), [EmbeddedSceneInventory.csv](previous-snapshot/EmbeddedSceneInventory.csv), [SceneRunCoverage.csv](previous-snapshot/SceneRunCoverage.csv). Снимок до последнего дополнения (после `death5f`) — в [previous-20261229-before-death5f](previous-20261229-before-death5f/); снимок перед дополнением титров и проверки `fidget3` — в [previous-20261229-before-credits](previous-20261229-before-credits/); снимок перед исправлением `GiveMeKids.int` — в [previous-20261229-before-cutscene-fix](previous-20261229-before-cutscene-fix/); снимок перед исправлением `CutScene29` — в [previous-20261229-before-cutsene29](previous-20261229-before-cutsene29/); снимок перед исправлением `PinkLadyCut0` — в [previous-20261229-before-pinklady](previous-20261229-before-pinklady/); снимок перед исправлением `HousePointCeremony` — в [previous-20261229-before-hpc](previous-20261229-before-hpc/). Старые числа из отчёта 07.12.2026 относились к другому набору логов и правил; они остаются в [goals/13-closing.md](../../goals/13-closing.md).

## Результат

| Реестр | Всего | Два лога на одной сборке | Один лог | Старт без `finish` | Без прогонов |
|---|---:|---:|---:|---:|---:|
| Внешние `.int` | 212 | 151 | 1 | 26 | 34 |
| Встроенные в карты | 228 | 69 | 5 | 2 | 152 |
| **Итого** | **440** | **220** | **6** | **28** | **186** |

Актуальные файлы: [ScriptCompletionInventory.csv](../ScriptCompletionInventory.csv), [EmbeddedSceneInventory.csv](../EmbeddedSceneInventory.csv), [SceneRunCoverage.csv](../SceneRunCoverage.csv). Пустые `.int` (2) в реестр не входят; разбивка по каждому сценарию — в `SceneRunCoverage.csv` (колонки `Status`, `TwoRunBuild`, `ExampleLog`, `SecondLogSameBuild`).

## Квиддич (`00308Quidditch*`) в новой сводке

| Сценарий | Статус | Логов на сборке | Пара/пример | Последняя сборка |
| --- | --- | ---: | --- | --- |
| `00308QuidditchIntro.int` | PAIRED | 7 | `ui-quid-death5-1080` / `ui-quid-death5b-1080` (обе сцены Intro завершены, хотя прогоны затем остановлены таймаутом при открытой F1) | `2026-12-29 17:59:29 +01:00` |
| `00308QuidditchLOSS_Seeker.int` | PAIRED | 2 | `ui-quid-loss-final-a-1080` / `ui-quid-loss-final-b-1080` | `17:59:29` |
| `00308QuidditchWIN.int` | PAIRED | 3 | `ui-quid-play2-1080` / `ui-quid-play3-1080` | `17:33:59` |
| `00308Quidditch_EnterTrenchRun.int` | PAIRED | 2 | `ui-quid-play5b-1080` / `ui-quid-play5c-1080` | `17:33:59` |
| `00308Quidditch_LeaveTrenchRun.int` | PAIRED | 2 | `ui-quid-play5b-1080` / `ui-quid-play5c-1080` | `17:33:59` |
| `00308Quidditch_HarryDie.int` | PAIRED | 2 | `ui-quid-death5f-1080` / `ui-quid-death5g-1080` | `2026-12-29 17:59:29 +01:00` |
| `00308QuidditchWinCUP.int` | NO-RUNS | 0 | нет ссылки в картах и сцен в логах | — |

`00308QuidditchIntro` имеет 5 незавершённых стартов в других журналах (обрывы до `finish`); `00308Quidditch_HarryDie` доведена до `finish` в двух прогонах `ui-quid-death5f-1080` и `ui-quid-death5g-1080` на `17:59:29` (до них был полный прогон `ui-quid-death4-1080` на `17:33:59`). Часть промежуточных попыток с автоматическим кликом завершилась таймаутом и не считается завершёнными сценами.

## Особые случаи учёта

- `18040HouseCup.int` — `NEVER-FINISHED`: 14 стартов, 0 финишей. В `GreatHall_G` при `GState180` карта меняется на `Credits.unr` до события `finish`; `SceneRunCoverage.csv` помечает это примечанием, потери прогонов нет.
- `00308QuidditchWinCUP.int` — `NO-RUNS`: нет ссылки в картах и сцен в журналах (неиспользуемый вариант).
- `Grandstaircase_hub.unr.CutScene29` — `PAIRED` после исправления разбора `LeadActor ... * anim=Wave` (сборка `18:50:28`, прогоны `ui-fix24-cutsene29-c/d-1080`; промежуточная проверка — `18:46:56`, `a/b`); до этого сохранялось 5 стартов без `finish` в старых журналах.
- `PinkLadyCut0.int` — `PAIRED` после того, как пропуск отсутствующего актёра (`Percy0` исключён из `GState030`) перестал блокировать поток (сборка `18:55:57`, прогоны `ui-fix25-pinklady-a/b-1080`); предупреждение `SetOnPatrolPointPath actor not found: Percy` остаётся, сцена доходит до `finish`.
- `GiveMeKids.int` — `PAIRED`: после исправления `RunTo GFemSly4_Loc` сцена завершается в двух отдельных прогонах `ui-fix23-givemekids-e/f-1080` и в полном финальном матче `ui-fix23-quid-final-givemekids2-1080` (сборка `18:37:20`, 5 журналов на одной сборке); 11 незавершённых стартов остались в более ранних журналах, когда поток навсегда оставался на строке 2.
- Музыка титров подтверждена журналами [npc-animal-credits-20261208-185310-1](../Routes/npc-animal-credits-20261208-185310-1/player.log) и [2](../Routes/npc-animal-credits-20261208-185310-2/player.log): `SM_FEM_AltThemeOrch_01 queued=True`, затем `Music playing ... isPlaying=True`.

## Ограничения

- Инвентарь подтверждает только наличие стартов/финишей сцен в журналах, но не визуальное качество, звук, анимации и столкновения.
- Пересчёт сделан по всем логам под `Verification`; журналы вне этого дерева в него не входят.
