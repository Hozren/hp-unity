# Передача задач по HP2 PC → Unity

> **Актуальное дополнение (28.12.2026).** Люмос на светильниках открытого огня реализован на 22 не-дуэльных картах: 1 278 уникальных светильников / 1 283 имени-цели; фонари всех типов, `Arena` и `Duel01`–`Duel10` исключены. Проверенная сборка — `2026-12-28 00:54:16 +01:00`. См. [отчёт о расширении](Verification/LumosFixtureRollout/README.md), [STATUS.md](STATUS.md) и актуальную метку в `Builds/Windows/Campaign_Data/build-time.txt`. Раздел ниже — историческая передача от 7 декабря 2026 года; актуальное состояние и свежие проверки ведите в [STATUS.md](STATUS.md) и отчётах `Verification/`.

> **Текущая локальная сборка (28.12.2026) — `2026-12-28 12:53:20 +01:00`.** Исправлена общая постановка персонажей на опору: статические `HProp` (кровати, столы и т. п.) теперь дают опорную поверхность, поэтому Добби в первой сцене не проваливается в кровать; у Гарри сброшен старый сдвиг после загрузки (подошва `4.877` при поле `4.877`, ранее `4.623`); порог досаживания снижен с 35–40 см до 2 см, поэтому `Duellist0` в `Arena` больше не висит над полом. По два прогона `PrivetDr` и `Arena`, общий регресс `DuelSnake`: [CollisionSupport](Verification/CollisionSupport/README.md). Дополнительно исправлены выпавшие из сундуков карточки: [DroppedWizardCards](Verification/DroppedWizardCards/README.md). `Assembly-CSharp.dll` — SHA-256 `BAA54452DEA756807A64245FFFA639F8474B623F5037AB95B534B4B5BF7F7492`.

> **Предыдущая локальная сборка (28.12.2026) — `2026-12-28 11:31:29 +01:00`.** Исправлены HD-текстуры: 225 текстур персонажей ×4 (450 файлов) и 947 декодируемых текстур статических стен ×2 (1 894 файла), 2 344 PNG / около 937 МБ в `StreamingAssets/TexturesHD`: [TextureUpscale](Verification/TextureUpscale/README.md). Подмена ограничена статическими вертикальными BSP-стенами и персонажами; полы, ковры и `Mover`-браши остаются оригинальными (ковры Spongify и дверь кат-сцены проверены по HD-off кадрам). Историческая сборка `2026-12-28 04:38:18 +01:00` (1 654 PNG / 702 МБ) имела неверный набор стен и больше не актуальна. Предыдущая сборка `2026-12-28 03:47:35 +01:00` с FXAA и MSAA 4x — [AntiAliasing](Verification/AntiAliasing/README.md); сборка `2026-12-28 03:34:03 +01:00` с попиксельным освещением — [PerPixelLighting](Verification/PerPixelLighting/README.md); сборка `2026-12-28 03:27:07 +01:00` с bloom/цветокоррекцией — [PostEffects](Verification/PostEffects/README.md); сборка `2026-12-28 03:16:17 +01:00` с 16x AF и смещением мип-уровней −0.5 — [TextureFiltering](Verification/TextureFiltering/README.md). Более ранняя сборка `2026-12-28 02:48:33 +01:00` с исправлениями меню выхода, значков подбора и видимости чисел очков факультетов — [InterfacePolish](Verification/InterfacePolish/README.md); сборка `2026-12-28 02:19:29 +01:00` с исправлением лестниц и прыжка на бегу — [StairsTraversal](Verification/StairsTraversal/README.md). Метка `00:54:16` выше относится к проверке люмов на предыдущей сборке.

Обновлено: 7 декабря 2026, сборка `00:51:20` (правка актуализирует пункт 1 ниже — он был закрыт раньше, чем обновили этот файл; см. `STATUS.md`/`PLAN.md`, п.3).

## Текущее состояние
- `GState100` подтверждён дважды на сборке 00:51:20: `Builds/Verification/Routes/confirm-Q/player.log` и `confirm-R/player.log` (`state=GState100`, `Campaign checkpoint BeanRewardRoom.unr GState100`).
- Этап 1 и 3 в `PLAN.md` отмечены выполненными.
- NPC и cutscene-Гарри стоят на полу; у скелетных pawn'ов восстановлена наземная тень `ActorShadow`, `Hermione0` в `ThirdGoToHPCe` стоит на ковре ([разбор](Builds/Verification/Notes/floating-hermione-handoff.md)); двойное выравнивание Гарри убрано; включён `Application.runInBackground`.
- **Очки домов — готово.** Найдены и используются оригинальные BSP-панели 3148–3151 (`Grifpnt`/`SlythPnt`/`HuffPnt`/`RavePnt`), числа рисуются мировыми подписями шрифтом `IntMedFont`/Times New Roman 144 прямо на панелях, GUI-оверлей по `PointsCamPos`/`PointsTarget` убран. Проверено на сборке 23:02:50 (`points-world3`, 80/140/100/90) и повторно в 00:51:20. [Разбор](Builds/Verification/Notes/house-point-plaques.md).
- Баджи предметов — в оригинальных HUD-группах (бобы слева-сверху и т.д.), счётчик внутри иконки. [Разбор](Builds/Verification/Notes/pickup-badge-layout.md)
- «Пищащий» звук убран: в QA-водителе больше нет `pitch=3`.

## Что осталось и где искать

### 1. Точная высота cutscene-Гарри
**Закрыто в сборке `2026-12-28 12:53:20 +01:00`.** Остаточное расхождение давал старый
`settledOffset` от загрузки, не сбрасываемый при телепорте, и проверка подошвы без `2,5 UU`.
Теперь при телепорте игрока вызывается `CancelSettle`, `SnapSoleToFloor` использует
`standingHeight`; в двух прогонах `PrivetDr` подошва Гарри `4.877` при полу `4.877`
(ранее `4.623`). [CollisionSupport](Verification/CollisionSupport/README.md). Текст ниже —
историческое описание состояния до этой сборки.

`SetPlacement` выравнивает по bind-pose; `BakeMesh` показывает низ на ~0,22 м ниже пола на части меток:
`PAWNFLOOR Harry1 ... bottom=-1.846 floor=-1.626`.
Сейчас работает симметричный дожим `SettleToFloor`/`SnapSoleToFloor` (только `MeshCollider` мира, без `CharacterController`).

Нужно: сверить с оригиналом (`Location`, `PrePivot`, `CollisionHeight`, `bAlignBottom`) и убрать остаточное расхождение без покадрового подпрыгивания.

Код: `Unity/Assets/Scripts/Models/CharacterModel.cs` (`SetPlacement`, `SettleToFloor`, `SnapSoleToFloor`, `FollowSupportingFloor`, `placementHalfHeight`, `settledOffset`), `WorldCharacterModels.cs`, `PlayableHarryVisual.cs`.

### 2. Дальнейшие этапы плана
`PLAN.md`: этапы 2 (Adv4Greenhouse, `GState090 → GState095`), 4–7, 9, 13.
Для этапа 2 есть слот `Builds/Verification/GreenhouseArrival.json` (`Adv4Greenhouse`, `GState090`) и описание в `Builds/Verification/Notes/greenhouse.md`. Нужны два прогона на текущей сборке и кадры до/после.

## Как собирать и проверять
Сборка:
```
Unity.exe -batchmode -quit -projectPath D:\repos\hp_claude\hp2_campaign\Unity -executeMethod Hp2.Player.Editor.CampaignBuild.Windows
```
Перед сборкой закрыть `Campaign.exe`, иначе `IOException`.
Прогон:
```
python hp2_campaign\tools\run_route.py <имя> hp2_campaign\Builds\Verification\AfterGreenhouse\campaign-slot-6.json --input hp2_campaign\Builds\Verification\Routes\confirm.input --timeout 180
```
Снимки: `%TEMP%\hp2-route-<имя>\*.png`.
Слот с очками для визуальной проверки: `Builds/Verification/Routes/hp-points-slot.json` (80/140/100/90).
