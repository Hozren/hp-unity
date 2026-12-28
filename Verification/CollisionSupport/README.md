# Опора персонажей на пол и на предметы (опорные поверхности)

> **Историческая проверка.** Отчёт относится к исправлению опоры/досаживания на сборке
> `2026-12-28 12:19:19 +01:00`. Позже выпавшие карточки были исправлены отдельно —
> [DroppedWizardCards](../DroppedWizardCards/README.md), а световые лучи исключены из опор
> и остальные опоры отключены от столкновения с игроком — [LightSupport](../LightSupport/README.md)
> (текущая сборка `22:51:23`).

Проверенная сборка этого исправления: **`2026-12-28 12:19:19 +01:00`**. `Assembly-CSharp.dll` —
SHA-256 `1BF9096F914C6360442573D2206C13B716669B8CD1F782670995227456062DE9`;
`Campaign.exe` — `0E1B64A3C0EBA3482F4C7B57F36CF8811997C0CE3BBED914C116CB9D4799FC7C`.
[Метка сборки](../../Builds/Windows/Campaign_Data/build-time.txt) ·
[журнал сборки](../../Builds/npc-build-sole-20261228-121857.log).

## Причина

Дефект был общим для всей постановки персонажей, а не локальным для одной сцены.
В коде совпали три проблемы.

1. **Поиск пола не видел предметы.** Код искал опору только среди геометрии BSP/муверов
   (`WorldGeometry.IsWorldCollision` или `MeshCollider` вообще). Меши предметов `HProp`
   (кровати, столы и прочая мебель) физического коллайдера не имеют. В начальной сцене
   `PrivetDr` Добби по сценарию `00001PrivetIntro.int` телепортируется на `CutMark7` у
   кровати. На прежней сборке `2026-12-28 11:31:29` трассировка показала
   `root=(15.881, 5.753, -24.365)`, `sole=4.877`, `support=Map geometry@4.877`.
   Верх кровати (`skharrybedMesh`) находится на `5.693`, то есть персонаж был опущен на
   **0,816 м** и визуально сидел в кровати. [Исходный журнал](Before-Dobby/player.log) ·
   [кадр до](Before-Dobby/dobby-44.png).

2. **Слишком большой порог «досаживания».** Для неходячих акторов посадка на пол
   запускалась только при зазоре не меньше 35 см
   (`CutsceneDirector.SnapSoleToFloor(.35f, 2.5f)`), а при загрузке — не меньше 40 см
   (`WorldCharacterModels`: `SettleToFloor(.4f, 2.3f, 8)`). В `Arena` у `Duellist0`
   метка `CutMark13` даёт подошву примерно на 20 см выше пола; такой зазор игнорировался.
   Расчёт по [motions.csv](../NpcGround/motions.csv) и
   [actors.csv](../NpcGround/actors.csv): `sole=5.49`, пол `5.28`, зазор `+0.20 м`
   в старой конвенции подошвы.

3. **У Гарри оставался старый сдвиг от загрузки, а подошва для досаживания считалась
   на 2,5 UU выше видимой.** При загрузке `SettleToFloor` сдвигал меш Гарри в старой
   стартовой точке. Кат-сцена затем телепортировала его на `CutMark12` в спальню, но
   `settledOffset=-0.254` не сбрасывался: подошва оказывалась на `4.623` при полу
   `4.877`, то есть на **0,254 м ниже пола** — это и есть «провалился по колено» в первой
   сцене. Кроме того, `SnapSoleToFloor` проверял `Location - CollisionHeight` без
   `2,5 UU` (`standingHeight`), поэтому даже корректная посадка оставляла меш на 6,35 см
   ниже пола.

## Что изменено

- В `CharacterModel` добавлена общая опора `TryNearestFloor`: она учитывает и мировую
  геометрию, и опорные поверхности предметов. На её основе работают `TryNpcFloor`
  (постановка, шаг, падение, патруль), `SnapSoleToFloor`, `FollowSupportingFloor`,
  `AlignedLocalPositionAt`, `WalkingDestination` и тень `ActorShadow`.
  [CharacterModel.cs:271](../../Unity/Assets/Scripts/Models/CharacterModel.cs#L271).
- Для статических размещённых `HProp` создаётся дочерний объект `Support surface`
  с trigger-`MeshCollider` на слое `Ignore Raycast` (слой 2). Обычные запросы движения,
  заклинаний и подбора этот слой не видят; опорные запросы персонажей подключаются к нему
  явно. [CharacterModel.cs:286](../../Unity/Assets/Scripts/Models/CharacterModel.cs#L286) ·
  [WorldCharacterModels.cs:217](../../Unity/Assets/Scripts/Models/WorldCharacterModels.cs#L217).
- Порог посадки при загрузке для NPC снижен с 40 см до 2 см, а при телепорте в кат-сцене —
  с 35 см до 2 см. Если под персонажем есть настоящий предмет, общий поиск опоры сначала
  выбирает его верх, поэтому уменьшение порога не топит персонажа в мебели.
  [WorldCharacterModels.cs:242](../../Unity/Assets/Scripts/Models/WorldCharacterModels.cs#L242) ·
  [CutsceneDirector.cs:916](../../Unity/Assets/Scripts/Cutscenes/CutsceneDirector.cs#L916).
- При телепорте игрока в кат-сцене накопленный сдвиг сбрасывается (`CancelSettle`), после
  чего Гарри заново садится на опору. `SnapSoleToFloor` теперь использует полную
  `standingHeight` (с `2,5 UU`), то есть ту же подошву, что и `PutOnNpcFloor`.
  [CutsceneDirector.cs:867](../../Unity/Assets/Scripts/Cutscenes/CutsceneDirector.cs#L867) ·
  [CharacterModel.cs:668](../../Unity/Assets/Scripts/Models/CharacterModel.cs#L668).
- `CutsceneWalking.ResolveFloor` для `WalkTo`/`RunTo` игрока теперь использует тот же
  общий поиск опоры. [CutsceneWalking.cs:168](../../Unity/Assets/Scripts/Cutscenes/CutsceneWalking.cs#L168).

Физическая коллизия мебели для игрока не добавлялась: меняется только определение опоры
при расстановке и движении персонажей по полу. Намеренно висящие акторы без `bAlignBottom`
не затрагиваются.

## Проверка

Команды сборки и прогонов:

```powershell
Unity.exe -batchmode -quit -projectPath hp2_campaign/Unity -executeMethod Hp2.Player.Editor.CampaignBuild.Windows
python hp2_campaign/tools/run_route.py collision-support-3-dobby-a hp2_campaign/Verification/Routes/npc-heading-privet-story-a-20261210-023039/initial-slot-6.json --input hp2_campaign/Verification/CollisionSupport/dobby.input --flag=--verify-npc-ground --timeout 140
python hp2_campaign/tools/run_route.py collision-support-3-duelintro-a <слот Arena GState070> --input hp2_campaign/Verification/CollisionSupport/duelintro.input --flag=--verify-npc-ground --timeout 140
```

Для журналов включались `HP2_PAWN_PROBE=1`, `HP2_NPC_GROUND_TRACE=dobby0`
(для Dobby) и `HP2_PAWN_DETAIL=1`.

| Сценарий | Прогон A | Прогон B | Результат |
| --- | --- | --- | --- |
| `PrivetDr`, `00001PrivetIntro.int`, Добби на кровати | [журнал](../Routes/collision-support-3-dobby-a/player.log) · [кадр 44 с](../Routes/collision-support-3-dobby-a/dobby-44.png) | [журнал](../Routes/collision-support-3-dobby-b/player.log) · [кадр 44 с](../Routes/collision-support-3-dobby-b/dobby-44.png) | В обоих прогонах `NPCGROUND dobby0 teleport root=(15.881, 6.570, -24.365) sole=5.693 support=Support surface@5.693`; код возврата 0, ошибок нет. Подошва совпадает с верхом кровати, посадка в мебель устранена. |
| `PrivetDr`, Гарри в спальне | [журнал](../Routes/collision-support-3-dobby-a/player.log) · [кадр 30 с](../Routes/collision-support-3-dobby-a/dobby-30.png) | [журнал](../Routes/collision-support-3-dobby-b/player.log) · [кадр 30 с](../Routes/collision-support-3-dobby-b/dobby-30.png) | В обоих прогонах `PAWNFLOOR Harry1` даёт `bottom=4.877` при поле BSP `4.877`; в замере `PAWNMESHMIN` подошва `y=4.877` точно совпадает с полом. До правки было `bottom=4.623` (на 25,4 см ниже пола). |
| `Arena`, `07040DuelIntro.int`, `Duellist0` | [журнал](../Routes/collision-support-3-duelintro-a/player.log) · [кадр](../Routes/collision-support-3-duelintro-a/duelintro-b.png) | [журнал](../Routes/collision-support-3-duelintro-b/player.log) · [кадр](../Routes/collision-support-3-duelintro-b/duelintro-b.png) | В обоих прогонах первый замер: `SNAPPROBE Duellist0 ... floor=5.28 gap=0.14`; следующий: `gap=0.00`, подошва `5.28`. Парение на ~20 см (14 см в новой конвенции подошвы) исправлено. |
| `Arena`, `07070DuelSnake.int` (общий регресс) | [журнал](../Routes/collision-support-3-duelsnake-a/player.log) | [журнал](../Routes/collision-support-3-duelsnake-b/player.log) | Оба прогона завершились с кодом 0, без исключений; акторы на полу и их шаги не изменились. |

Дополнительно сохранены [вход Dobby](dobby.input) и [вход дуэльной сцены](duelintro.input).
Исходный журнал проблемного поведения Добби до правки —
[Before-Dobby/player.log](Before-Dobby/player.log) (сборка `11:31:29`).

## Сундуки, свечи, лампы и карточки

- **Сундуки, свечи и лампы не стали физическими препятствиями.** В аудите
  [StairObjects](../StairObjects/prop_placements.csv) классы `ChestWood`, `LampEntrance`,
  `CandlesFloorSingleCandle` и `CandlesFloorTrippleCandle` относятся к семейству `HProp`.
  Они получили только trigger-`MeshCollider` на слое 2 (`Ignore Raycast`) — такой же, как
  кровати и столы. `CharacterController`, обычные запросы NPC и заклинаний слой 2 и
  триггеры не видят; опорные запросы персонажей подключаются к ним явно. Поэтому сундук
  или лампа не начинают блокировать проход игрока или NPC; меняется только выбор высоты,
  если персонаж по сценарию ставится на их верх. Существующие интерактивные коллизии
  сундуков не затрагивались.
- **Карточки этим исправлением не менялись.** Размещённые карточки — это класс
  `WizardCardIcon` (через `Goldcards`/`SilverCards`/`BronzeCards`), а не `HProp`; они не
  получают новую опорную поверхность и не проходят новый порог досаживания. На сборке
  `2026-12-28 12:19:19 +01:00` проверены журналы с `PAWNFLOOR WC…`: в `Ch6WizardCard`
  все 11 карточек имеют нижнюю грань выше пола на `+0.128…+1.693` м
  ([журнал](Cards/ch6/player.log)); в `Ch2Skurge` — `+0.117` м
  ([журнал](Cards/ch2skurge/player.log), [кадр](Cards/ch2skurge-camera/card-cam.png));
  в `Adv8Forest` — `+0.670` м ([журнал](Cards/forest/player.log)); в `Grounds_Night`
  три карточки — `+0.186…+0.829` м ([журнал](Cards/grounds-night/player.log)).
  То есть в проверенных сценах карточки стоят выше пола, а не вкопаны в него. Если
  конкретная карточка всё ещё уходит в пол, это отдельный случай, не связанный с данной
  правкой; нужен кадр или карта/состояние.
- **Выпавшие из сундуков карточки** — отдельный динамический предмет, а не размещённая
  карточка. Он исправлен в сборке `2026-12-28 12:53:20 +01:00`: сфера коллайдера теперь
  центрируется по мешу и покрывает высоту карточки. Два прогона `ChestWood1` и кадры —
  [DroppedWizardCards](../DroppedWizardCards/README.md).

## Ограничения

- Опорные поверхности создаются только для статических `HProp`; произвольные объекты вне
  этого класса по-прежнему не считаются полом. Поза скинированного предмета фиксируется
  на момент загрузки (для статичной мебели это совпадает с видимой позой).
- Проверены начальная сцена и две дуэльные кат-сцены на Windows; полный проход кампании
  на этой сборке не выполнялся.
- Для игрока мебель всё ещё не является физическим препятствием; правка отвечает за
  корректную высоту персонажей, а не за новую физику предметов.
