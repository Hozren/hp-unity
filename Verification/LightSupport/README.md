# Световые лучи и опорные коллайдеры

Проверенная сборка: **`2026-12-28 22:51:23 +01:00`**. `Assembly-CSharp.dll` —
SHA-256 `86B93C3CAF176671E49DDC0F5EAD8138A4DCA2584DE5F671D5DE456B7AD3EFDC`;
`Campaign.exe` — `0E1B64A3C0EBA3482F4C7B57F36CF8811997C0CE3BBED914C116CB9D4799FC7C`.
[Метка сборки](../../Builds/Windows/Campaign_Data/build-time.txt).

> **Историческое уточнение.** В этой сборке `22:51:23` игрок был исключён из столкновений
> со всеми trigger-опорами `HProp`, поэтому мебель тоже перестала его останавливать.
> В сборке `2026-12-28 23:23:58 +01:00` твёрдость предметов с исходными флагами
> `bBlockPlayers`/`bCollideActors` возвращена отдельным коллайдером, а лучи остаются
> проходимыми. См. [SolidProps](../SolidProps/README.md).

## Причина

В сборке `2026-12-28 12:19:19` мы добавили trigger-поверхности для всех статических
`HProp`, чтобы персонажи не проваливались в кровать/стол. К `HProp` относятся и
световые лучи: `LightRay`, `LightRayBig`, `ChLightRay`, `SecretLightRays`. В этом плеере
`CharacterController` всё равно упирается в такие `MeshCollider`-поверхности, поэтому
игрок останавливался на границе светового пятна.

Воспроизведение: `Entryhall_hub`, `GState020`, класс с `LightRayBig6`. Игрок шёл по прямой
от `z=-104` к `z=-112` при `x=7.5`. На сборке `21:49:25`, где луч ещё получал опору,
`DRV BLOCK` остановил его на `z=-106.17` — за 1,9 м до центра луча (`z=-108.10`).
После исправления оба прогона доходят до `z=-111.76`, затем игрок продолжает до
`z=-112.27`.

Тот же механизм означал, что trigger-опоры сундуков, свечей, ламп и другой мебели тоже
могли останавливать игрока. Поэтому исправление сделано в двух местах сразу.

## Что изменено

1. Все `HProp`, имя класса которых содержит `LightRay` (`LightRay`, `LightRayBig`,
   `ChLightRay`, `SecretLightRays`), больше не получают опорную поверхность вообще.
   Они являются прозрачным эффектом, а не полом или мебелью.
   [WorldCharacterModels.cs:223](../../Unity/Assets/Scripts/Models/WorldCharacterModels.cs#L223).
2. Для остальных опорных поверхностей игрок явно исключён из физических столкновений:
   `Physics.IgnoreCollision(player, support, true)`. Это сохраняет поверхности для
   запросов пола NPC/расстановки, но не даёт им останавливать `CharacterController`.
   [CharacterModel.cs:286](../../Unity/Assets/Scripts/Models/CharacterModel.cs#L286).
   Слой `Ignore Raycast` и `isTrigger` оставлены для корректной фильтрации опорных
   запросов; существующие `BlockPlayer`/`BlockAll` не затрагивались.

## Проверка

Вход: [entry-classroom.input](entry-classroom.input), слот `Entryhall_hub` `GState020`.
Команда: `tp 7.5 -12.0 -104.0`, затем `walk 7.5 -12.0 -112.0`.

| Прогон | Журнал | Кадр | Результат |
| --- | --- | --- | --- |
| До правки, сборка `21:49:25` | [player.log](../Routes/light-support-walk-before/player.log) | — | `DRV BLOCK … z=-106.17`: игрок упирается в луч. |
| A, сборка `22:51:23` | [player.log](../Routes/light-support-walk-a/player.log) | [light-passed.png](../Routes/light-support-walk-a/light-passed.png) | `DRV ARRIVED … pos=(7.50, -11.92, -111.76)`, затем `z=-112.27`; код 0. |
| B, сборка `22:51:23` | [player.log](../Routes/light-support-walk-b/player.log) | [light-passed.png](../Routes/light-support-walk-b/light-passed.png) | То же: `DRV ARRIVED … z=-111.76`, затем `z=-112.27`; код 0. |
| Регресс Добби, сборка `22:51:23` | [player.log](../Routes/light-support-dobby/player.log) | — | `NPCGROUND dobby0 teleport … sole=5.693 support=Support surface@5.693`: опора на кровати продолжает работать. |

## Ограничения

- Исправление исключает из опор все классы с `LightRay` в имени; это покрывает
  `LightRay`, `LightRayBig`, `ChLightRay` и `SecretLightRays`. Визуальный рендер лучей
  не менялся.
- Проверен один класс `Entryhall_hub` и регресс Добби; полный проход кампании на этой
  сборке не выполнялся. Другие `BlockAll`/`BlockPlayer` (настоящие невидимые границы)
  не трогались.
