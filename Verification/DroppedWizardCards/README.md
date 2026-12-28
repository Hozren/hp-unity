# Выпавшие из сундуков карточки волшебников

Проверенная сборка: **`2026-12-28 12:53:20 +01:00`**. `Assembly-CSharp.dll` —
SHA-256 `BAA54452DEA756807A64245FFFA639F8474B623F5037AB95B534B4B5BF7F7492`;
`Campaign.exe` — `0E1B64A3C0EBA3482F4C7B57F36CF8811997C0CE3BBED914C116CB9D4799FC7C`.
[Метка сборки](../../Builds/Windows/Campaign_Data/build-time.txt) ·
[журнал сборки](../../Builds/npc-build-dropcard-probe3-20261228-125307.log).

## Причина

Размещённые на карте карточки (`WizardCardIcon`) стояли корректно, но **выпавшая из
сундука карточка** — это динамический предмет, создаваемый в `ContainerDrops.Spawn`.
Для всех выпадающих предметов там добавлялся `SphereCollider`:

```csharp
sphere.radius = Mathf.Clamp(model.Renderer.bounds.extents.magnitude * .5f, .035f, .22f);
```

Центр сферы совпадал с корнем предмета, а радиус был меньше половины высоты карточки
(у меша `skWizardCardIconMesh` нижняя грань на `-0,241` м от корня). Карточка получала
опору в виде маленькой сферы у центра, поэтому после падения её нижняя часть уходила
под пол — это и видно на [исходном кадре](before-user.png).

## Исправление

Для выпадающей карточки (`spec.WizardCard`) коллайдер теперь центрируется по фактическому
мешу и покрывает его вертикальный размер:

```csharp
var bounds = model.Renderer.bounds;
sphere.center = item.transform.InverseTransformPoint(bounds.center);
sphere.radius = Mathf.Max(.035f, bounds.extents.y);
```

`DroppedWizardCardMotion` сохраняет `FreezeRotation`, поэтому вертикальный полуразмер
`bounds.extents.y` — это именно контактный радиус, при котором нижняя грань карточки
садится на пол. Остальные выпадающие предметы (бобы, шоколадные лягушки и т. п.) не
затрагивались.

Дополнительно в `DroppedWizardCardMotion` добавлен диагностический вывод только при
`HP2_DROP_PROBE=1`: через 8 секунд после спавна он пишет `DROPCARD <имя> pos=… bottom=…
floor=… speed=…`. Без переменной окружения поведение не меняется.

Затронутые файлы:
[ContainerDrops.cs](../../Unity/Assets/Scripts/Spells/ContainerDrops.cs),
[DroppedWizardCardMotion.cs](../../Unity/Assets/Scripts/Spells/DroppedWizardCardMotion.cs).

## Проверка

Сценарий: `Adv4Greenhouse`, сундук `ChestWood1`, карточка `WCTugwood`. Игрок отведён в
сторону, сундук открыт через QA-команду `open`; камера направлена на место падения.
[Вход](greenhouse-drop.input).

| Прогон | Журнал | Кадр | Результат |
| --- | --- | --- | --- |
| A | [player.log](../Routes/dropcard-final-greenhouse-a/player.log) | [drop-a-15.png](../Routes/dropcard-final-greenhouse-a/drop-a-15.png) | `DROPCARD WCTugwood … bottom=-3.251 floor=-3.251 speed=0.000`; код возврата 0. |
| B | [player.log](../Routes/dropcard-final-greenhouse-b/player.log) | [drop-a-15.png](../Routes/dropcard-final-greenhouse-b/drop-a-15.png) | `DROPCARD WCTugwood … bottom=-3.251 floor=-3.251 speed=0.000`; код возврата 0. |

В обоих прогонах нижняя грань меша совпадает с полом, карточка лежит на поверхности,
а не вкопана в неё. [Кадр до правки](before-user.png) приложен пользователем.

## Ограничения

- Проверены два прогона на `ChestWood1` (`WCTugwood`); другие сундуки используют тот же
  путь `ContainerDrops.Spawn` → `DroppedWizardCardMotion`.
- Для остальных типов выпадающих предметов критерий коллайдера не менялся.
- Полный проход кампании на этой сборке не выполнялся.
