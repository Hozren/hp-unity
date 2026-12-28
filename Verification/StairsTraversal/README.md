# Спуск по лестницам: сохранение ходьбы и прыжок на бегу

## Текущая проверенная сборка

- Метка: `Campaign build 2026-12-28 02:19:29 +01:00` ([build-time.txt](../../Builds/Windows/Campaign_Data/build-time.txt)).
- [Campaign.exe](../../Builds/Windows/Campaign.exe) SHA-256: `0E1B64A3C0EBA3482F4C7B57F36CF8811997C0CE3BBED914C116CB9D4799FC7C`.
- [Assembly-CSharp.dll](../../Builds/Windows/Campaign_Data/Managed/Assembly-CSharp.dll) SHA-256: `51843381BC96210D4564FDED5752E904AF6A33F5DEC5955DA80B5CF78AE9C1DE`.
- Снимок метки и хешей: [build-sha256-2026-12-280219290100.txt](build-sha256-2026-12-280219290100.txt).

## Дефект и причина

При беге вниз по лестнице Гарри переставал считаться стоящим на опоре на каждой
ступени: `CharacterController.isGrounded` был `false` несколько кадров подряд,
включались воздушные скорость/ускорение и `stepOffset = 0`, а `Land`/`Fall`
мигали в анимации. ПКМ (Unity input `Jump` привязан к `mouse 1`) принималась
только в кадре с `grounded`: нажатие в «воздушный» кадр терялось. Пользователь
описал это как «он по лестнице летит почти что» и «ПКМ срабатывает далеко не
каждый раз».

В оригинале нативная `APawn::physWalking` из [Engine.dll](../../../hp2_orig/System/Engine.dll)
сама ищет пол и обрабатывает ступени (`walkMove`, `checkFloor`, `findNewFloor`,
`stepUp`), оставаясь в состоянии ходьбы, пока под персонажем есть проходимый пол
в пределах `MaxStepHeight`. Параметры Гарри совпадают с портом: `GroundSpeed=210`,
`AirSpeed=400`, `AccelRate=1024`, `AirControl=0.25`, `JumpZ=245`,
`GroundJumpSpeed=200`, `Pawn.MaxStepHeight=25` UU = 0,635 м. Поэтому проблема
была не в константах, а в отсутствии шага вниз у `CharacterController`.

## Что изменено

- [PreviewMovement.cs](../../Unity/Assets/Scripts/Preview/PreviewMovement.cs#L271-L306):
  добавлен `TryStepDown`. Когда кадр начался в ходьбе, но после `Move` персонаж
  оказался без опоры, пять лучей вниз из-под капсулы ищут ближайший проходимый пол
  (BSP-коллизия или `MoverBrush`) не ниже `MaxStepHeight`; контроллер опускается на
  него тем же `MoveController`. Хиты на уровне/выше дна капсулы игнорируются, чтобы
  край верхней ступени не маскировал реальную нижнюю.
- [PreviewMovement.cs](../../Unity/Assets/Scripts/Preview/PreviewMovement.cs#L421-L422):
  вызов `TryStepDown` после основного `Move` и восстановления `stepOffset`, только
  при `walking && !spongifyAirborne && verticalSpeed <= 0 && !controller.isGrounded`.
  Прыжок, spongify-полёт, отбрасывание вверх и падение с уступа выше
  `MaxStepHeight` шаг вниз не запускают; coyote time и буфер прыжка не добавлялись,
  чтобы не разрешать прыжок там, где оригинал его уже не разрешал.
- [MechanicsQA.cs](../../Unity/Assets/Scripts/Player/Verification/MechanicsQA.cs#L466-L475):
  только для QA добавлена команда `release` (и флаг `released`), возвращающая ввод
  игроку после телепорта; на обычную игру не влияет.

Независимое ревью выполнено сабагентом `stair-fix-review`; он нашёл один реальный
крайний случай (хит верхней ступени ближе нижней) и исправил его условием
`hit.distance <= lift`, после чего одобрил изменение. Сборка и игровые прогоны —
только после этого ревью.

## Результаты прогонов

Все прогоны ниже выполнены на сборке `2026-12-28 02:19:29 +01:00`; раннер —
`tools/run_mechanics_route.py`, трассировка `HP2_MOUNT_TRACE=1`. В `player.log`
каждого прогона есть `Campaign build` этой сборки.

| Сценарий | Прогоны | Результат |
|---|---|---|
| `Grandstaircase_hub`, больничная лестница (10 ступеней по 0,406 м), бег вниз 1,0 с | [01](../Routes/stairs-fix-hospital-down-01/player.log), [02](../Routes/stairs-fix-hospital-down-02/player.log) | 61 кадр в каждом: `grounded=True` во всех 61, `motion=run` во всех 61; `y` 43,352 → 40,315, персонаж остаётся на ступенях. До исправления на той же геометрии (сборка 02:10:28, [журнал](../Routes/stair-explore-hospital-stair-1/player.log)): 54 из 73 кадров без опоры, `Fall:28`, `Land:22`. |
| `Grandstaircase_hub`, прыжок на бегу с той же лестницы (после 0,55 с бега) | [01](../Routes/stairs-fix-hospital-jump-01/player.log), [02](../Routes/stairs-fix-hospital-jump-02/player.log) | В обоих `MECH JUMP clip=Jump2 speed=5.080 rise=1.489 landed=True`; итоговая позиция `ground=True`. До исправления ([журнал](../Routes/stair-explore-hospital-jump-baseline-1/player.log)): `clip=Fall speed=7.285 rise=0.000 landed=True` — нажатие ПКМ не запускало прыжок. |
| `Grounds_hub`, ступень 0,406 м у входа Diffindo, бег вниз 3,0 с | [01](../Routes/stairs-fix-grounds-down-01/player.log), [02](../Routes/stairs-fix-grounds-down-02/player.log) | 181 кадр в каждом: 0 кадров без опоры, `motion=run` во всех; `y` 1,493 → 1,087. До исправления (сборка 00:54:16, [журнал](../Routes/stair-baseline-explore-1/player.log)): 8 кадров без опоры (f=597–604), `Land:1`. |
| `Grounds_hub`, прыжок во время спуска с той же ступени (после 0,24 с бега) | [01](../Routes/stairs-fix-grounds-jump-01/player.log), [02](../Routes/stairs-fix-grounds-jump-02/player.log) | В обоих `MECH JUMP clip=Jump2 speed=5.080 rise=1.489 landed=True`; `MOVE end` на `y=1,225`. |
| Настоящий уступ 2,27 м (`Grounds_hub`, z≈−16,6 → нижний пол) | [1](../Routes/stairs-fix-ledge-fall-1/player.log) | 26 из 50 кадров без опоры, в анимации `run:42 Fall:6 Land:1 Idle:1`; шаг вниз не «приклеил» персонажа к уступу — падение осталось падением. |
| Автоматический маунт на уступ 2,25 м (`Grounds_hub`) | [1](../Routes/stairs-fix-mount-regression-1/player.log) | `MOUNT begin clip=climb96start height=2.250 start=(-35.410, -0.776, -21.341) dest=(-35.410, 1.524, -22.174)`; `MECH MOVE end` в точке назначения. Путь маунта не сломан. |

Ручная проверка пользователем: исправленная сборка `2026-12-28 02:19:29 +01:00`
запущена на больничном крыле (`Grandstaircase_hub`, `GState100`), управление
возвращено игроку QA-командой `release`. Пользователь подтвердил, что спуск и
прыжок теперь работают («всё получилось»).

## Входные файлы и воспроизведение

Входные сценарии лежат рядом: [hospital-descent.input](hospital-descent.input),
[hospital-jump.input](hospital-jump.input), [grounds-descent.input](grounds-descent.input),
[grounds-jump.input](grounds-jump.input), [grounds-ledge-fall.input](grounds-ledge-fall.input);
исходный [baseline-explore.input](baseline-explore.input). Геометрия ступеней
больничной лестницы — [hospital-floorpolys.txt](hospital-floorpolys.txt).

```powershell
$env:HP2_MOUNT_TRACE = '1'
python tools/run_mechanics_route.py stairs-fix-hospital-down-01 `
  --route Verification/StairsTraversal/hospital-descent.input `
  --slot Verification/Routes/ghost-behavior-goyle-a/initial-slot-6.json
python tools/run_mechanics_route.py stairs-fix-grounds-down-01 `
  --route Verification/StairsTraversal/grounds-descent.input `
  --slot Verification/Routes/spellfix35-lumos-bsp-floor-probe-20261210-164630/initial-slot-6.json
```

Проверка чисел в журналах: считать строки `MTRACE` между `MECH MOVE start` и
`MECH MOVE end`, у всех кадров `grounded=True` и `motion=run`; строка `MECH JUMP`
должна иметь `clip=Jump2` и `rise=1.489`.

## Ограничения

- Проверка выполнена QA-маршрутами с контрольными телепортами, а не сквозным
  прохождением всех 28 карт. Проверены две лестницы (`Grandstaircase_hub`,
  `Grounds_hub`) и одна широкая ступень; узкие винтовые марши и все остальные
  лестницы кампании отдельно не прогонялись.
- Spongify-полёт и езда на движущихся платформах в этом проходе отдельными
  маршрутами не перепроверялись; изменённый путь к ним не применяется
  (`!spongifyAirborne`, только `walking`). Регрессия автоматического маунта
  проверена одним прогоном.
- Визуальные кадры именно спуска по лестнице в этом проходе не сохранялись;
  подтверждение — покадровая трасса `MTRACE`, строки `MECH JUMP` и ручная проверка
  пользователя. PNG лежат локально и в Git не добавлены.
- В текущей сборке есть параллельные изменения других работ; хеши относятся к
  проверенному файлу `Campaign.exe`/`Assembly-CSharp.dll` на момент этого отчёта.
  После следующей пересборки метку и хеши нужно сверить заново.
