# Подъём на уступ: плавное завершение лазания без подлёта и дёрганья

Финальная сборка: `Builds/Windows/Campaign.exe`, метка `Campaign build 2026-12-27 20:24:18 +01:00`.
Собрана через `Hp2.Player.Editor.CampaignBuild.Windows`; журнал — [windows-build-final.log](windows-build-final.log).

## Причина

После подтягивания на уступ скелет ещё находится в удержанной позе `climb*`, где
корневая кость `Move` смещена вверх. В исходном коде `LedgeMount` сбрасывал
компенсацию `feet.localPosition` сразу, а `ResumeAfterMount()` запускал `Idle` с
твином `.1s`. На кадре окончания подъёма отрисованный персонаж подскакивал вверх
(на низком уступе `0.812 м`, на высоком `2.092 м`) и затем опускался.

После синхронизации компенсации с твином позы остались ещё два источника рывка:

1. Капсула заканчивала подъём на `LandingClearance` (5.08 см) выше уступа,
   падала, включала анимацию `Land`, а `FollowSupportingFloor` в один кадр
   подтягивал меш на `4.3 см` (`+0.047 м` по корневой кости).
2. Для одиночного клипа `climb96end` (подъём прыжком на высокий уступ) код
   считал авторское смещение `82 UU`, хотя клип смещает корень на `96 UU`.
   Из-за ошибки на `14.2 UU` (`≈35 см`) модель в конце подъёма оказывалась выше
   нужной позиции и за время твина `Idle` опускалась вниз — это ощущалось как
   рывок вниз.

## Исправление

- `Unity/Assets/Scripts/Preview/LedgeMount.cs`:
  - после подтягивания запускается `settle` длительностью с твин `Idle`;
  - компенсация ног и смещение модели к полу уступа плавно сводятся синхронно с
    позой;
  - капсула за то же время постепенно опускается на опору на
    `LandingClearance - skinWidth`, поэтому после settle персонаж уже стоит на
    уступе и не запускает `Land`;
  - номинальное смещение одиночного `climb96end` исправлено с `82` на `96 UU`
    (для двухклипового `climb96start → climb96end` значение уже было `96`);
  - `Active` удерживается до конца settle, ввод не прерывает переход.
- `Unity/Assets/Scripts/Models/CharacterModel.cs`: вычисление положения модели по
  опорному полу вынесено в `AlignedLocalPositionAt(actorPosition)`;
  `FollowSupportingFloor` использует его же. `LedgeMount` заранее считает
  приземлённое положение и вносит его в settle, поэтому при включении обычного
  следования за полом в конце перехода скачка нет.
- `Unity/Assets/Scripts/Models/PlayableHarryVisual.cs`: длительность перехода
  вынесена в `MountSettleTween = .1f`.
- `Unity/Assets/Scripts/Player/Verification/MechanicsQA.cs`: добавлена
  отключаемая трассировка `HP2_MOUNT_TRACE=1` (строки `MTRACE`); после начала
  маунта QA-команда `jump` больше не удерживает направление вперёд, чтобы не
  начинать новый бег в кадре приземления.

## Результаты на финальной сборке

Входные файлы: [low.input](low.input), [medium.input](medium.input), [tall.input](tall.input),
[low-shots.input](low-shots.input), [tall-shots.input](tall-shots.input).
Проверка: [check_traces.py](check_traces.py), результаты: [check-results.txt](check-results.txt),
покадровый вывод стыка: [settle_frames.py](settle_frames.py).

| Сценарий | Прогоны | clip | Смещение корня за settle | Подъём после mount | Приземление | Итог |
|---|---|---|---|---|---|---|
| Низкий уступ, ходьба в стену | `mountsettle-low-01`, `02` | `climb32` | `+0.015 м` | `0.000 м` | `Idle`, без `Land` | PASS |
| Средний уступ, ходьба в стену | `mountsettle-medium-01`, `02` | `climb64` | `+0.011 м` | `0.000 м` | `Idle`, без `Land` | PASS |
| Высокий уступ, прыжок | `mountsettle-tall-01`, `02` | `climb96end` | `+0.009 м` | `0.000 м` | `Idle`, без `Land` | PASS |

Контрольные старые трассы `trace-low-02` и `trace-tall-01` той же проверкой
падают: подъём `0.812 м` и `2.092 м`, после mount включается `Land`.
Сдвиг корня на высоком уступе при ошибке `82 UU` был `−0.346 м`; после
исправления на `96 UU` — `+0.009 м` вверх, без движения вниз.

Кадры с игровой камеры (PNG лежат локально, в Git не добавляются):

- `Verification/Routes/mountsettle-low-shots/mountsettle-low-before.png`, `...-during.png`,
  `...-top.png`, `...-after.png`;
- `Verification/Routes/mountsettle-tall-shots/mountsettle-tall-before.png`, `...-after.png`.

## Воспроизведение проверки

```powershell
$env:HP2_MOUNT_TRACE = '1'
python tools/run_mechanics_route.py mountsettle-low-01 --route Verification/MountSettle/low.input --slot Verification/Routes/wallclimb-tallblock-01/initial-slot-6.json
python Verification/MountSettle/check_traces.py Verification/Routes/mountsettle-low-01/player.log
```
