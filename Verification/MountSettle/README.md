# Подъём на уступ: плавное завершение лазания без подлёта и дёрганья

Финальная сборка: `Builds/Windows/Campaign.exe`, метка `Campaign build 2026-12-27 20:53:31 +01:00`.
Собрана через `Hp2.Player.Editor.CampaignBuild.Windows`; журнал — [windows-build-final.log](windows-build-final.log).

## Причины

1. После подтягивания на уступ скелет ещё находится в удержанной позе `climb*`,
   где корневая кость `Move` смещена вверх. Исходный `LedgeMount` сбрасывал
   компенсацию `feet.localPosition` сразу, а `Idle` запускался с твином `.1s`.
   Персонаж подскакивал вверх на `0.812 м` (низкий уступ) и `2.092 м` (высокий)
   и затем опускался.
2. Капсула заканчивала подъём выше уступа на `LandingClearance`, падала,
   включала `Land`, а `FollowSupportingFloor` за один кадр подтягивал меш на
   `4.3 см`.
3. Для одиночного `climb96end` считалось смещение `82 UU` вместо `96 UU`:
   модель в конце подъёма висела на `≈35 см` выше и опускалась за время твина
   `Idle`.
4. Если после автоматического маунта игрок продолжал держать движение, ввод
   сразу переводил Гарри в бег. На узком уступе у лестницы в `Grounds_hub`
   (лестница к входу Diffindo, `x≈−40…−27`, `z≈−22…−17`) он сбегал с уступа
   и проваливался на нижнюю поверхность: в трассе корень за два кадра уходил
   вниз на `0.408 м` и отскакивал вверх на `0.368 м`.

## Исправление

- `Unity/Assets/Scripts/Preview/LedgeMount.cs`:
  - после подтягивания запускается `settle` длительностью с твин `Idle`;
  - компенсация ног и смещение модели к полу уступа плавно сводятся синхронно
    с позой;
  - капсула за то же время опускается на опору на
    `LandingClearance - skinWidth`, поэтому `Land` не запускается;
  - номинальное смещение одиночного `climb96end` исправлено с `82` на `96 UU`;
  - `Active` удерживается до конца settle.
- `Unity/Assets/Scripts/Models/CharacterModel.cs`: расчёт положения модели по
  опорному полу вынесен в `AlignedLocalPositionAt(actorPosition)`;
  `FollowSupportingFloor` и `LedgeMount` используют один и тот же расчёт.
- `Unity/Assets/Scripts/Models/PlayableHarryVisual.cs`: длительность перехода
  вынесена в `MountSettleTween = .1f`; первый переход в бег/шаг/стрейф после
  маунта получает тот же твин.
- `Unity/Assets/Scripts/Preview/PreviewMovement.cs`: ввод, удерживаемый с момента
  автоматического маунта, не переносится через подъём. После подъёма Гарри
  остаётся на уступе, пока клавиша движения не будет отпущена и нажата снова.
  Это устраняет сход с узкого бокового уступа лестницы в `Grounds_hub`.
- `Unity/Assets/Scripts/Player/Verification/MechanicsQA.cs`: отключаемая
  трассировка `HP2_MOUNT_TRACE=1` (строки `MTRACE`); после начала маунта
  QA-команда `jump` больше не удерживает направление вперёд.

## Проверка на финальной сборке

### Лестница в `Grounds_hub`

Воспроизведён подъём с лестницы сбоку (`x≈−35.5`, шаг на `y≈−2.0`) на боковой
уступ `y=0.4`, по два прогона:

| Сценарий | Прогоны | clip | Смещение корня за settle | После mount | Итог |
|---|---|---|---|---|---|
| С остановкой ввода | `mountsettle-grounds-stairs-01`, `02` | `climb96start` | `+0.010 м` | `Idle`, без `Land`, стоит на уступе | PASS |
| С удерживаемым движением | `mountsettle-grounds-stairs-hold-01`, `02` | `climb96start` | `+0.010 м` | `Idle`, стоит на уступе, ввод не переносится | PASS |

Контроль снятия блокировки: в `mountsettle-grounds-stairs-release-01/02` после
маунта и отпускания клавиши повторное нажатие снова двигает Гарри
(`(-35.410, 1.493, -22.174) ground=True` → `(-35.410, 1.125, -23.398)`).

### Остальные контрольные точки

[low.input](low.input), [medium.input](medium.input), [tall.input](tall.input),
[low-hold.input](low-hold.input), [high-walk-hold.input](high-walk-hold.input),
[grounds-stairs.input](grounds-stairs.input), [grounds-stairs-hold.input](grounds-stairs-hold.input),
[grounds-stairs-release.input](grounds-stairs-release.input).
Проверка: [check_traces.py](check_traces.py), результаты: [check-results.txt](check-results.txt),
покадровый вывод стыка: [settle_frames.py](settle_frames.py).

| Сценарий | Прогоны | clip | Смещение корня за settle | После mount | Итог |
|---|---|---|---|---|---|
| Низкий уступ, остановка | `mountsettle-low-01`, `02` | `climb32` | `+0.015 м` | `Idle`, без `Land` | PASS |
| Средний уступ, остановка | `mountsettle-medium-01`, `02` | `climb64` | `+0.011 м` | `Idle`, без `Land` | PASS |
| Высокий уступ, прыжок | `mountsettle-tall-01`, `02` | `climb96end` | `+0.009 м` | `Idle`, без `Land` | PASS |
| Низкий уступ, движение удерживается | `mountsettle-low-hold-01`, `02` | `climb32` | `+0.015 м` | остаётся в `Idle` на уступе | PASS |
| Высокий уступ, ходьба в стену, движение удерживается | `mountsettle-high-walk-01`, `02` | `climb96start → climb96end` | `+0.020 м` | остаётся в `Idle` на уступе | PASS |

Контрольные старые трассы `trace-low-02` и `trace-tall-01` той же проверкой
падают: подъём `0.812 м` и `2.092 м`, после mount включается `Land`.

Кадры с игровой камеры (PNG лежат локально, в Git не добавляются):

- `Verification/Routes/mountsettle-low-shots/mountsettle-low-before.png`, `...-during.png`,
  `...-top.png`, `...-after.png`;
- `Verification/Routes/mountsettle-tall-shots/mountsettle-tall-before.png`, `...-after.png`.

## Воспроизведение проверки

```powershell
$env:HP2_MOUNT_TRACE = '1'
python tools/run_mechanics_route.py mountsettle-grounds-stairs-hold-01 --route Verification/MountSettle/grounds-stairs-hold.input --slot Verification/Routes/spellfix35-lumos-bsp-floor-probe-20261210-164630/initial-slot-6.json
python Verification/MountSettle/check_traces.py Verification/Routes/mountsettle-grounds-stairs-hold-01/player.log
```
