# /goal: Этап 12 — остаток механик по оригиналу

## Цель
Закрыть оставшиеся пункты раздела 12 `PLAN.md`, сверяясь с оригиналом (классы/текстуры/поведение), и подтвердить двумя прогонами.

## Что сделать
1. `User.ini`: проверить `Crosshair=0`, `MyAutoAim=1`, `Difficulty=DifficultyEasy`, `fDamageMultiplier_Easy=1.2`, `bMoveWhileCasting=False`; решить, что переносить в рантайм, и реализовать.
2. Враги:
   - пауки в `Adv8Forest` (спавнер/ИИ/урон, если отсутствуют — реализовать);
   - атаки крабов кроме контактной (огненный плевок уже есть — проверить остальные);
   - проверить урон `Imp`, `Peeves`, `Aragog`, `Basilisk` двумя прогонами каждый.
3. Гномы: подтвердить Flipendo-нокдаун отдельным прогоном.
4. Прицел: проверить в игре захват цели (`SpellCursor`, `SpellTarget_Lock/NonLock`), при необходимости поправить.
5. Статические mover-секретки: визуально проверить, что не отличаются цветом от стен.
6. Все проверки — по два прогона, с кадрами.

## Куда смотреть
- `Unity/Assets/Scripts/Spells/` (`PixieAI`, `GnomeAI`, `HorklumpsPoison`, `Aragog*`, `BasiliskEncounter`, `Duel*`).
- `Unity/Assets/Scripts/Preview/` (движение, movers), `Spells/SpellCursor*`.
- `GameData/System/DefUser.ini`, `Documents\Harry Potter II\User.ini`.
- `Builds/Verification/Notes/mechanics-*.md` — уже проверенные механики, не дублируй.

## Приёмка
- Каждый пункт: два прогона на одной текущей сборке, лог с конкретными событиями урона/атаки.
- Для визуальных дефектов — кадры до/после.
- Отчёт со ссылками.

## Ограничение
Не трогай кадры входа теплицы после шкуры бумсланга и не переписывай уже закрытые пункты механик.

## Координация
- Сборка/запуск только под общим локом (`goals/COORDINATION.md`).
- `PLAN.md`/`STATUS.md`/`README.md` не редактируй; верни отчёт.
- Результат допиши в конец этого файла.

## Контрольные кадры HUD, 8 декабря 2026

Проверена привязка кадров из `Builds/Verification/PickupMenuFix` к журналам сборки `00:31:03`.

- В `Adv1Willow` после подбора карточки № 7 появляются значок и счётчик `1`. [Журнал](../Builds/Verification/PickupMenuFix/willow-play.log) · [Кадр](../Builds/Verification/PickupMenuFix/willow-card-hud.png)
- В `BeanRewardRoom` после подбора двух бобов показаны значок, счётчик `2` и таймер. [Журнал](../Builds/Verification/PickupMenuFix/bean-room.log) · [Кадр](../Builds/Verification/PickupMenuFix/bean-room-pickup.png)
- В `Ch1Rictusempra` подтверждено попадание Флипендо по `bronzecauldron0`. Кадр показывает результат попадания. Подбор бобов из этого котла в данном журнале не зафиксирован. [Журнал](../Builds/Verification/PickupMenuFix/ch1.log) · [Кадр](../Builds/Verification/PickupMenuFix/ch1-cauldron-beans.png)

Эти свидетельства относятся к тестовому плееру `00:31:03`. У приёмки HUD на опубликованной Windows-сборке остаются отдельные прогоны.
