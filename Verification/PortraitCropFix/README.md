# Ещё два исправления обрезки: `GRS_883` и `GRS_911`

**28 декабря 2026 года.** По замечанию заказчика проверены и исправлены две
картины, которые выглядели обрезанными: женщина с воротником-раффом
(`GRS_883`) и мужчина в красном халате с палочкой (`Stowe104` в `GRS_911`).

## `GRS_883`: женщина с раффом

Её исходник `GrandStaircase.GrandPortraits.PortraitRm_256_3B/1` обрезан
**верхним краем самой атласной текстуры** (`touches_texture_edge=yes`): в
исходном PNG головы уже нет, поэтому восстановить её кропом невозможно.
Картина заменена полным портретом:

- файл: `PaintingInventory/External/AIC/Portraits/AIC_80539_Portrait_of_a_Young_Lady.jpg`;
- название: *Portrait of a Young Lady*;
- автор: Paulus Moreelse (Dutch, 1571–1638);
- дата: около 1620;
- материал: Oil on panel;
- источник: Art Institute of Chicago, `is_public_domain=true`;
- [страница AIC](https://www.artic.edu/artworks/80539).

Замена внесена 49-й строкой в
[AIC replacements.csv](../../PaintingInventory/External/AIC/replacements.csv).
В зале теперь 49 картин AIC и 36 использованных HP2; остальные 195 позиций
не изменились. Панель `GRS_883` осталась на месте, портрет полностью
показывается в её верхнем правом слоте.

## `GRS_911`: `Stowe104`

У мужчины в красном халате исходник 128×128 содержит полную голову. Прежний
кроп `19,18,107,109` (88×91) срезал края; новый ручной кроп —
`18,17,111,110`, **93×93**. Он применяется после раскладки, поэтому картина
осталась в том же слоте панели `GRS_911`. Апскейл к ней в этом исправлении не
применялся.

## До / после

![Было и стало: женщина с раффом и Stowe104](before_after.png)

- [все сравнения в одном изображении](before_after.png).

## Сборка

- сборка: **`2026-12-28 00:24:37 +01:00`**, выполнена с `-cleanCampaignBuild`
  (инкрементальная сборка ранее не подхватывала новые текстуры); эти прогоны —
  историческая проверка кропов, более поздняя сборка `00:32:49` добавила
  BSP-освещение накладок и проверена заново — см.
  [PortraitLighting](../PortraitLighting/README.md);
- `Builds/Windows/Campaign.exe` —
  SHA-256 `0E1B64A3C0EBA3482F4C7B57F36CF8811997C0CE3BBED914C116CB9D4799FC7C`;
- `Campaign_Data/Managed/Assembly-CSharp.dll` —
  SHA-256 `2DF83AB7F8625DD8B19449DA4BB01B6E5C2A40ED80954E3EA94E8EA825B43FE6`;
- журнал сборки — [windows-build.log](windows-build.log).

## Проверка в игре

Маршрут — [grand_staircase_cropfix.input](../Routes/grand_staircase_cropfix.input).
Снято QA-камерой в двух независимых прогонах; на обоих кадрах проверяемые
картины видны целиком.

| Прогон | Результат | Кадры | Журнал |
| --- | --- | --- | --- |
| `run-1` | код 0; сборка `00:24:37`; 2 камеры; 2 кадра; 0 исключений; `PORTRAIT_WALL surfaces=67`; `PORTRAIT_OVERRIDE panels=67 portraits=196` | [883](runs/run-1/cropfix-883.png), [911](runs/run-1/cropfix-911.png) | [player.log](runs/run-1/player.log) |
| `run-2` | код 0; та же сборка; 2 камеры; 2 кадра; 0 исключений | [883](runs/run-2/cropfix-883.png), [911](runs/run-2/cropfix-911.png) | [player.log](runs/run-2/player.log) |

![Две исправленные картины в игре](ingame_contact.png)

## Изменённые файлы

- [grand_staircase_portraits.py](../../tools/grand_staircase_portraits.py) —
  `MANUAL_FULL_CROPS` пополнен `Stowe104`, проверка AIC-замен обновлена до 49;
- [AIC replacements.csv](../../PaintingInventory/External/AIC/replacements.csv)
  и [AIC manifest.csv](../../PaintingInventory/External/AIC/manifest.csv) —
  новая замена и метаданные AIC 80539;
- [CleanPortraits](../../PaintingInventory/CleanPortraits) — новый чистый
  файл AIC 80539 вместо обрезанного HP2-исходника и исправленный `Stowe104`;
- [AIC README](../../PaintingInventory/External/AIC/README.md) — обновлены
  количество и причина замены.
