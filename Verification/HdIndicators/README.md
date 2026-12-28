# HD-баджи индикаторов HUD

Проверенная сборка: **`2026-12-28 23:23:58 +01:00`**. `Assembly-CSharp.dll` —
SHA-256 `8D06F0A76C9D45C326C0F16CA4EF63CD048CFC30D287C898B546C19E3708E3B1`;
`Campaign.exe` — `0E1B64A3C0EBA3482F4C7B57F36CF8811997C0CE3BBED914C116CB9D4799FC7C`.
[Метка сборки](../../Builds/Windows/Campaign_Data/build-time.txt).

## Что было не так

В `StreamingAssets/UIHD/HP2_Menu` уже лежали HD-версии четырёх баджей для паузы:
`HP2MenuWPotion`, `HP2MenuFMucus`, `HP2MenuWBark`, `HP2MenuJellybeans`. Но HUD-индикаторы
подбора и котлов читали старые имена `HP2WiggenwellPotion`, `HP2FlobberwormMucus`,
`HP2WiggentreeBark`, `HP2beancounter`, для которых HD-файлов не было. Поэтому HUD оставался
в низком разрешении.

Проверка HD-on против HD-off показала, что ориентация файлов `UIHD` для `DrawIcon` верная;
их содержимое менять не нужно. Нужно было подключить их к HUD под HUD-именами.

## Что добавлено

В `Unity/Assets/StreamingAssets/UIHD/HP2_Menu/` добавлены четыре HD-копии в той же
ориентации, что и рабочие меню-баджи:

| HUD-имя (используется в коде) | HD-файл |
| --- | --- |
| `HP2WiggenwellPotion` | `HP2WiggenwellPotion.png` (копия HD `HP2MenuWPotion`) |
| `HP2FlobberwormMucus` | `HP2FlobberwormMucus.png` (копия HD `HP2MenuFMucus`) |
| `HP2WiggentreeBark` | `HP2WiggentreeBark.png` (копия HD `HP2MenuWBark`) |
| `HP2beancounter` | `HP2beancounter.png` (копия HD `HP2MenuJellybeans`) |

Загрузчик `BeanRoomTimer.ReadIcon` уже проверяет `UiTextureOverrides` по имени текстуры,
поэтому `PickupBanner` и `MixingCauldrons` начинают использовать HD автоматически, без
изменения кода. `HP2CardFolio` уже имел HD-файл с тем же именем. При `HP2_HD_TEXTURES=0`
остаётся прежний низкополигональный путь.

## Проверка

[Контактный лист четырёх индикаторов](badges-contact.png) ·
[вход QA](badges4.input).

| Прогон | Журнал | Результат |
| --- | --- | --- |
| A, HD on | [player.log](../Routes/hd-indicators-a/player.log) | В журнале `UIHD HP2_Menu/HP2beancounter`, `HP2WiggentreeBark`, `HP2FlobberwormMucus`, `HP2WiggenwellPotion` — все 256×256; код 0. |
| B, HD on | [player.log](../Routes/hd-indicators-b/player.log) | То же; код 0. |
| HD off, контроль | [player.log](../Routes/hd-indicators-off/player.log) | Ни одной строки `UIHD`; используется исходный путь. |

[Контактный лист четырёх индикаторов](badges-contact.png) ·
[зелье HD-on](potion-hd-on.png) · [зелье HD-off](potion-hd-off.png): в обоих случаях
пробка сверху, зелёная колба снизу — ориентация и вид совпадают.

## Ограничения

- HD-копии добавлены для четырёх индикаторов, у которых есть готовые HD-баджи в `UIHD`
  (`HP2MenuWPotion/FMucus/WBark/Jellybeans`). На сборке `23:23:58` для `Bicorn`, `Boomslang`
  и `StarCounter` отдельных HD-баджей не было; в сборке `23:52:15` они добавлены — см.
  [HudIcons](../HudIcons/README.md).
- Проверен HUD-путь через `PickupBanner` и загрузку всех четырёх HD-баджей; полный
  проход кампании на этой сборке не выполнялся.
