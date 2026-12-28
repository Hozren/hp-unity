# Твёрдые предметы: сундуки, котлы и мебель

Проверенная сборка: **`2026-12-28 23:23:58 +01:00`**. `Assembly-CSharp.dll` —
SHA-256 `8D06F0A76C9D45C326C0F16CA4EF63CD048CFC30D287C898B546C19E3708E3B1`.
Часть прогонов выполнена на сборке `23:06:10` с тем же кодом твёрдых предметов.

## Причина

После первого исправления `Physics.IgnoreCollision(player, support)` отключил у игрока
**все** опоры `HProp`, чтобы он не упирался в световые лучи. Вместе с лучами перестали
быть препятствиями сундуки, котлы, столы и другая мебель: игрок снова проходил сквозь них,
хотя в оригинале это твёрдые объекты, на которые можно запрыгнуть.

## Исправление

Опоры разделены на два независимых слоя:

- `AddPropSupportSurface(player)` создаёт trigger-поверхность для запросов пола NPC и
  расстановки; игрок с ней не сталкивается (`Physics.IgnoreCollision`). Световые лучи
  (`LightRay`-производные) не получают и её.
- Для `HProp`, у которых исходные флаги `bBlockPlayers` и `bCollideActors` истинны
  (сундуки, котлы, столы, лампы, статуи и т. п.), создаётся отдельный **твёрдый** коллайдер
  `Solid prop collision` на слое 2, но без trigger и без `IgnoreCollision` с игроком.
  Форма берётся из исходных данных: `BoxCollider` для `CollideType` 2/3, иначе
  цилиндрический `MeshCollider` с `CollisionRadius`/`CollisionHeight`. Поэтому на сундук
  или котёл можно запрыгнуть, но пройти сквозь них нельзя.
- Мелкие подбираемые `HProp` без `bBlockPlayers` (например, `Jellybean`) остаются
  неблокирующими; их опорная поверхность для NPC сохраняется.

Файл: [WorldCharacterModels.cs](../../Unity/Assets/Scripts/Models/WorldCharacterModels.cs)
(`hProp`, `solidProp`, `AddSolidPropCollider`).

## Проверка

`Entryhall_hub`, `GState020`.

| Сценарий | Прогоны | Результат |
| --- | --- | --- |
| Сундук `ChestWood1`, идти сквозь | [A](../Routes/solidprops-chest-a/player.log) · [B](../Routes/solidprops-chest-b/player.log) | `DRV BLOCK … pos=(7.95, -11.92, -136.58)`: остановка у передней грани сундука (`z=-137.59`, радиус 0.61 + радиус игрока). Код 0. |
| Запрыгнуть на сундук | [jump](../Routes/solidprops-chest-jump/player.log) | `DRV ARRIVED jump … pos=(7.95, -10.43, -137.05)` и затем `y=-10.50` — игрок стоит на крышке, а не проходит сквозь. |
| Большой котёл `CauldronMixing0`, идти сквозь | [A](../Routes/solidprops-cauldron-a/player.log) · [B](../Routes/solidprops-cauldron-b/player.log) | `DRV BLOCK … pos=(4.14, -11.92, -120.71)` у котла (`z=-120.57`, радиус 0.508 + радиус игрока). Код 0. |
| Световой луч `LightRayBig6` после включения твёрдых предметов | [C](../Routes/solidprops-light-c/player.log) · [D](../Routes/solidprops-light-d/player.log) | Игрок проходит класс до `z=-109.72` и `state` даёт `z=-110.22`; луч остаётся проходимым. |

Входы: [chest-block.input](chest-block.input), [chest-jump.input](chest-jump.input),
[cauldron-block.input](cauldron-block.input), [light-pass.input](light-pass.input).

## Ограничения

- Проверены сундук, большой котёл, луч и один класс `Entryhall_hub`; остальные твёрдые
  `HProp` используют тот же расчёт по исходным флагам и размерам.
- `CauldronSmall` высотой около 0.6 м может перешагиваться контроллером; это не проход
  сквозь него, а допустимый шаг. Большие котлы и сундуки блокируют.
- Полный проход кампании на этой сборке не выполнялся.
