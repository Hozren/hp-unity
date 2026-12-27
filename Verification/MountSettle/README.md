# Подъём на уступ: устранён «взлёт» Гарри после завершения лазания

Сборка после исправления: `Builds/Windows/Campaign.exe`, метка `Campaign build 2026-12-27 19:58:37 +01:00`.
Собрана через `Hp2.Player.Editor.CampaignBuild.Windows`; журнал сборки — [windows-build.log](windows-build.log).

## Причина

В конце подъёма `LedgeMount` сбрасывал `feet.localPosition` в исходное значение, но
`ResumeAfterMount()` запускал `Idle` с твином `.1s`. Твин сохраняет текущую позу
лазания как стартовую, а корневая кость `Move` в удержанной позе `climb*` смещена
вверх. Получалось: тело уже на уступе, компенсация ног уже снята, а скелет ещё
стоит в верхней позе клипа. На кадре окончания подъёма отрисованный персонаж
подбрасывался вверх и за `.1s` опускался в `Idle`.

Покадровая трассировка до исправления:

| Сценарий | clip | max подъём корневой кости за кадр на стыке |
|---|---|---|
| низкий уступ, `trace-low-02` | `climb32` | `0.812 м` |
| высокий уступ, `trace-tall-01` | `climb96end` | `2.092 м` |

## Исправление

- `Unity/Assets/Scripts/Preview/LedgeMount.cs`: добавлена короткая фаза `settle`.
  По завершении подъёма (или при потере опоры) запускается переход в `Idle`, а
  компенсация `feet.localPosition` плавно сводится к `feetOffset` синхронно с
  твином позы. `Active` остаётся `true` до конца settle, поэтому ввод не
  прерывает переход и персонаж не успевает снова начать движение раньше времени.
- `Unity/Assets/Scripts/Models/PlayableHarryVisual.cs`: длительность твина
  возврата в `Idle` вынесена в `MountSettleTween = .1f`, её же использует
  `LedgeMount`.
- `Unity/Assets/Scripts/Player/Verification/MechanicsQA.cs`: добавлена
  отключаемая трассировка `HP2_MOUNT_TRACE=1` (строки `MTRACE`) для проверки
  отрисованной корневой кости.

## Проверка на финальной сборке

Входные файлы: [low.input](low.input), [medium.input](medium.input), [tall.input](tall.input),
[low-shots.input](low-shots.input), [tall-shots.input](tall-shots.input).
Скрипт проверки: [check_traces.py](check_traces.py), результаты: [check-results.txt](check-results.txt).

| Сценарий | Прогоны | clip | max подъём корневой кости | Итог |
|---|---|---|---|---|
| Низкий уступ, ходьба в стену | `mountsettle-low-01`, `mountsettle-low-02` | `climb32` | `0.064 м` | PASS, тело остаётся на уступе |
| Средний уступ, ходьба в стену | `mountsettle-medium-01`, `mountsettle-medium-02` | `climb64` | `0.014 м` | PASS, тело остаётся на уступе |
| Высокий уступ, прыжок | `mountsettle-tall-01`, `mountsettle-tall-02` | `climb96end` | `0.047 м` | PASS, тело остаётся на уступе |

Контрольные старые трассы `trace-low-02` и `trace-tall-01` той же проверкой
падают с подъёмом `0.812 м` и `2.092 м` соответственно — это воспроизведение
исходного дефекта.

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
