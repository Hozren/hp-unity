# Подъём на уступ: плавное завершение лазания без подлёта и дёрганья

> **Историческая проверка (сборка `2026-12-28 00:54:16 +01:00`).** После неё
> собрана `2026-12-28 02:19:29 +01:00` с исправлением спуска по лестницам;
> см. [StairsTraversal](../StairsTraversal/README.md). Раздел ниже сохранён как
> история для указанной сборки.

## Проверенная сборка (историческая: 00:54:16)

- Метка: `Campaign build 2026-12-28 00:54:16 +01:00` ([build-time.txt](../../Builds/Windows/Campaign_Data/build-time.txt)).
- `Campaign.exe` SHA-256: `0E1B64A3C0EBA3482F4C7B57F36CF8811997C0CE3BBED914C116CB9D4799FC7C`.
- `Campaign_Data/Managed/Assembly-CSharp.dll` SHA-256: `BA2549531B737A4B31A7C9027E8F5CD0A4E6FACCA14CDC52BD76553B23452A1E`.
- Снимок метки и хешей: [build-sha256-20261228-005416.txt](build-sha256-20261228-005416.txt).

Текущая сборка сделана с параллельными изменениями других работ; наши правки
входят в неё, проверка ниже выполнена против этого файла `Campaign.exe`.

### Геометрия и причина дефекта

- `Grounds_hub`, школьная лестница у входа Diffindo: широкая лестница вдоль
  `x≈−40…−27`, `z≈−22…−17`; боковой уступ имеет верх `y=0.4` и ширину `≈0.9 м`.
- После подтягивания скелет удерживается в позе `climb*`, где корневая кость
  `Move` смещена вверх. Раньше компенсация ног сбрасывалась сразу, а `Idle`
  запускался с твином `.1s`: модель подскакивала вверх на `0.812 м` (низкий
  уступ) и `2.092 м` (высокий) и затем опускалась.
- Раньше после settle капсула падала на `LandingClearance`, включала `Land`, а
  `FollowSupportingFloor` за один кадр подтягивал меш на `4.3 см`.
- Для одиночного `climb96end` считалось смещение `82 UU` вместо `96 UU`: в
  конце подъёма модель висела примерно на `35 см` выше и опускалась за время
  твина `Idle`.
- Автоматический маунт срабатывал при удержании движения. Перенесённый через
  подъём ввод сразу переводил Гарри в бег; с узкого бокового уступа лестницы
  `Grounds_hub` он сбегал и падал на нижнюю поверхность. В трассе корень за два
  кадра уходил вниз на `0.408 м` и отскакивал вверх на `0.368 м`.

### Что изменено

- `Unity/Assets/Scripts/Preview/LedgeMount.cs`: после подъёма добавлена фаза
  `settle`; компенсация ног и выравнивание модели по полу сводятся синхронно с
  твином `Idle`; капсула плавно садится на опору; у одиночного `climb96end`
  исправлено номинальное смещение `82 → 96 UU`; `Active` удерживается до конца
  settle.
- `Unity/Assets/Scripts/Models/CharacterModel.cs`: расчёт положения модели по
  опорному полу вынесен в `AlignedLocalPositionAt(actorPosition)` и используется
  и `FollowSupportingFloor`, и `LedgeMount`.
- `Unity/Assets/Scripts/Models/PlayableHarryVisual.cs`: длительность перехода
  вынесена в `MountSettleTween = .1f`; первый переход в бег/шаг/стрейф после
  маунта получает тот же твин.
- `Unity/Assets/Scripts/Preview/PreviewMovement.cs`: удерживаемый с момента
  автоматического маунта ввод не переносится через подъём. После подъёма Гарри
  остаётся на уступе, пока клавиша движения не будет отпущена и нажата снова.
- `Unity/Assets/Scripts/Player/Verification/MechanicsQA.cs`: отключаемая
  трассировка `HP2_MOUNT_TRACE=1` (строки `MTRACE`); после начала маунта
  QA-команда `jump` не удерживает направление вперёд.

### Результаты текущей сборки

Проверка: [check_traces.py](check_traces.py), результаты:
[check-results.txt](check-results.txt), покадровый разбор стыка:
[settle_frames.py](settle_frames.py). Все прогоны завершились с кодом `0` на
метке `2026-12-28 00:54:16 +01:00`.

| Сценарий | Прогоны | clip | Смещение корня за settle | После mount | Итог |
|---|---|---|---|---|---|
| `Grounds_hub`, лестница, остановка ввода | [01](../Routes/mountsettle-20261228-grounds-stairs-01/player.log), [02](../Routes/mountsettle-20261228-grounds-stairs-02/player.log) | `climb96start` | `+0.010 м` | `Idle`, без `Land` | PASS |
| `Grounds_hub`, лестница, удерживаемое движение | [01](../Routes/mountsettle-20261228-grounds-stairs-hold-01/player.log), [02](../Routes/mountsettle-20261228-grounds-stairs-hold-02/player.log) | `climb96start` | `+0.010 / +0.014 м` | `Idle`, стоит на уступе, ввод не переносится | PASS |
| Низкий уступ | [01](../Routes/mountsettle-20261228-low-01/player.log), [02](../Routes/mountsettle-20261228-low-02/player.log) | `climb32` | `+0.015 м` | `Idle`, без `Land` | PASS |
| Средний уступ | [01](../Routes/mountsettle-20261228-medium-01/player.log), [02](../Routes/mountsettle-20261228-medium-02/player.log) | `climb64` | `+0.011 м` | `Idle`, без `Land` | PASS |
| Высокий уступ, прыжок | [01](../Routes/mountsettle-20261228-tall-01/player.log), [02](../Routes/mountsettle-20261228-tall-02/player.log) | `climb96end` | `+0.009 м` | `Idle`, без `Land` | PASS |
| Высокий уступ, ходьба, ввод удерживается | [01](../Routes/mountsettle-20261228-high-walk-01/player.log), [02](../Routes/mountsettle-20261228-high-walk-02/player.log) | `climb96start → climb96end` | `+0.025 / +0.021 м` | `Idle`, остаётся на уступе | PASS |

Контроль снятия блокировки ввода на текущей сборке:
[mountsettle-20261228-grounds-stairs-release-01](../Routes/mountsettle-20261228-grounds-stairs-release-01/player.log)
и [02](../Routes/mountsettle-20261228-grounds-stairs-release-02/player.log):
после маунта и отпускания клавиши повторное нажатие снова двигает Гарри
(`(-35.410, 1.493, -22.174) ground=True` → `(-35.410, 1.087, -23.498) ground=True`).

Кадры с игровой камеры текущей сборки (PNG лежат локально, в Git не добавляются):

- низкий уступ: `Verification/Routes/mountsettle-20261228-low-shots/mountsettle-low-before.png`,
  `...-during.png`, `...-top.png`, `...-after.png`;
- высокий уступ: `Verification/Routes/mountsettle-20261228-tall-shots/mountsettle-tall-before.png`,
  `...-after.png`;
- `Grounds_hub`, лестница: `Verification/Routes/mountsettle-20261228-grounds-stairs-shots/mountsettle-grounds-stairs-before.png`,
  `...-after.png`.

### Ограничения

- Проверка выполнена QA-драйвером с контрольными позициями и записью покадровой
  трассировки корневой кости; это не полный сквозной проход по школе.
- Визуальная оценка «дерганья» подтверждается кадрами и трассой; отдельного
  ручного прохождения всех лестниц и уступов всех карт нет.
- Текущая сборка содержит параллельные изменения других работ; хеши и метка
  относятся к файлам, проверенным в этом отчёте. После следующей пересборки
  `Builds/Windows/Campaign.exe` хеши нужно сверить заново.

### Команды воспроизведения

```powershell
$env:HP2_MOUNT_TRACE = '1'
python tools/run_mechanics_route.py mountsettle-check --route Verification/MountSettle/grounds-stairs-hold.input --slot Verification/Routes/spellfix35-lumos-bsp-floor-probe-20261210-164630/initial-slot-6.json
python Verification/MountSettle/check_traces.py Verification/Routes/mountsettle-check/player.log
```

## Исторические сборки

- `2026-12-27 20:53:31 +01:00` — первая сборка, где проверены все четыре
  исправления (settle, посадка на опору, `96 UU`, подавление ввода). Прогоны
  `mountsettle-low/medium/tall/grounds-stairs*` и
  [check-results-20261227-2053.txt](check-results-20261227-2053.txt) сохранены.
  Хеши `Campaign.exe`/`Assembly-CSharp.dll` для этой сборки в отчёте не
  фиксировались.
- `2026-12-27 20:39:04 +01:00` — проверка плавного перехода `Idle → Run` после
  маунта (до подавления удерживаемого ввода).
- `2026-12-27 20:24:18 +01:00` — исправление смещения `climb96end` на `96 UU`.
- `2026-12-27 20:09:53 +01:00` — посадка капсулы и выравнивание модели по полу.
- `2026-12-27 19:55` — диагностическая сборка для контрольных старых трасс
  `trace-low-02` и `trace-tall-01`; обе трассы той же проверкой падают:
  подъём `0.812 м` и `2.092 м`, после mount включается `Land`.
