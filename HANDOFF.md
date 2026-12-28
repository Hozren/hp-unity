# Передача задач по HP2 PC → Unity

> **Актуальное дополнение (28.12.2026).** Люмос на светильниках открытого огня реализован на 22 не-дуэльных картах: 1 278 уникальных светильников / 1 283 имени-цели; фонари всех типов, `Arena` и `Duel01`–`Duel10` исключены. Проверенная сборка — `2026-12-28 00:54:16 +01:00`. См. [отчёт о расширении](Verification/LumosFixtureRollout/README.md), [STATUS.md](STATUS.md) и актуальную метку в `Builds/Windows/Campaign_Data/build-time.txt`. Раздел ниже — историческая передача от 7 декабря 2026 года; актуальное состояние и свежие проверки ведите в [STATUS.md](STATUS.md) и отчётах `Verification/`.

> **Текущая локальная сборка (28.12.2026) — `2026-12-28 02:48:33 +01:00`.** Исправлены меню выхода, значки подбора и видимость чисел очков факультетов: [InterfacePolish](Verification/InterfacePolish/README.md). Предыдущая локальная сборка `2026-12-28 02:19:29 +01:00` с исправлением лестниц и прыжка на бегу — историческая: [StairsTraversal](Verification/StairsTraversal/README.md). Метка `00:54:16` выше относится к проверке люмов на предыдущей сборке.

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
