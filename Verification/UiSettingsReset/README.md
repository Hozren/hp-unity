# Сброс параметров управления

## Что изменено и зачем

На странице «Управление» не было возможности вернуть параметры к значениям по умолчанию, хотя в оригинальном интерфейсе такая функция предусмотрена. Добавлена кнопка **«Сбросить»**, которая возвращает к значениям `DefUser.ini` только параметры этой страницы:

- чувствительность мыши — `MouseSensitivity=5` → 1,0×;
- инверсия мыши — выкл.;
- прицел — выкл.;
- автоприцеливание — вкл.;
- автоцентровка камеры — выкл.;
- прицеливание с клавиатуры — выкл.

Значения по умолчанию читаются из оригинального `DefUser.ini` через новый `GameIni.GetDefault`; изменение сохраняется обычными сеттерами в пользовательский `User.ini`. Если строка в `DefUser.ini` отсутствует, используются прежние fallback-значения `PlayerSettings`.

Кнопка расположена справа от «Назад» на той же строке. Она использует общий механизм фокуса FrontEnd, поэтому доступна с клавиатуры через Tab/стрелки и активируется Enter/Space, как остальные кнопки меню.

Затронутые файлы:

- [GameIni.cs](../../Unity/Assets/Scripts/Player/GameIni.cs) — копия значений по умолчанию и `GetDefault`.
- [PlayerSettings.cs](../../Unity/Assets/Scripts/Player/PlayerSettings.cs) — `ResetControls`, чтение значений по умолчанию в `Number`/`Flag`.
- [CampaignFrontEnd.cs](../../Unity/Assets/Scripts/Player/CampaignFrontEnd.cs) — кнопка `reset-controls` и метод `ResetControls`, применяющий автоцентровку к текущей камере.
- [HerbWalkQA.cs](../../Unity/Assets/Scripts/Player/Verification/HerbWalkQA.cs) — только QA-команда `resetcontrols` для воспроизводимой проверки; в обычной игре не используется.
- [tools/ui_inventory.py](../../tools/ui_inventory.py) — новая позиция `fe-controls-reset`, реестр обновлён до 255 позиций (117 интерактивных).

## Сборка

Windows-плеер пересобран через `Hp2.Player.Editor.CampaignBuild.Windows` **2026-12-29 13:30:25 +01:00**.

- `Campaign.exe` — SHA-256 `0E1B64A3C0EBA3482F4C7B57F36CF8811997C0CE3BBED914C116CB9D4799FC7C`;
- `Assembly-CSharp.dll` — SHA-256 `02857AAFDC6BE0CF957E6497F184FC621B7499F3508BE41A97626A2D9C832BEC`;
- `resources.assets` — SHA-256 `D1876C8C28526B136CC5F0A0959CA5C7F02C65CBE894975EE44E6617DE7CAE30`.

Журнал сборки: [build.log](build.log). Ошибок компиляции и исключений сборки нет.

## Проверка

Использованы два изолированных каталога настроек через `--config-dir`, чтобы не менять пользовательский `User.ini`. В каждом каталоге перед запуском лежал [User.nondefault.ini](User.nondefault.ini) с чувствительностью 1,6×, включёнными инверсией/прицелом/автоцентровкой/клавиатурным прицеливанием и выключенным автоприцелом. Маршрут [reset-controls.input](reset-controls.input) открывает паузу → «Управление», снимает кадр до, вызывает `ResetControls`, затем снимает кадр после.

| Прогон | Размер | Что проверено | Результат | Журнал |
| --- | --- | --- | --- | --- |
| `ui-settings-reset-1080` | 1920×1080 | До: 1,6× и нестандартные флажки; после: 1,0× и значения DefUser.ini | exit 0; [до](../Routes/ui-settings-reset-1080/controls-before.png) · [после](../Routes/ui-settings-reset-1080/controls-after.png) · [лог](../Routes/ui-settings-reset-1080/player.log) |
| `ui-settings-reset-720` | 1280×720 | То же на 720p и втором изолированном ini | exit 0; [до](../Routes/ui-settings-reset-720/controls-before.png) · [после](../Routes/ui-settings-reset-720/controls-after.png) · [лог](../Routes/ui-settings-reset-720/player.log) |
| `ui-settings-reset-regress-pages-1080` | 1920×1080 | Все страницы паузы старым маршрутом после новой сборки | exit 0; [лог](../Routes/ui-settings-reset-regress-pages-1080/player.log) |

Обе строки журнала подтверждают:

```text
DRV RESETCONTROLS before sensitivity=1.6 invert=True crosshair=True autoaim=False autocenter=True keyboard=True after sensitivity=1 invert=False crosshair=False autoaim=True autocenter=False keyboard=False
```

После прогонов в обоих `User.ini` записаны значения по умолчанию: `MouseSensitivity=5`, `bInvertMouse=False`, `Crosshair=0`, `MyAutoAim=1`, `bAutoCenterCamera=False`, `bEnableKBMove=False`. В журналах нет `Exception`, `NullReference`, `MissingMethod`, `UIHD failed`, `HDTEX failed` и `ERROR`.

## Ограничения

- Физическое нажатие новой кнопки мышью отдельным UI-автоматизированным прогоном не проверялось: проверены наличие кнопки на кадрах и тот же метод `ResetControls`, который она вызывает. Обработчик кнопки — обычный `GUI.Button` в общем списке фокуса FrontEnd.
- Сброс затрагивает только шесть параметров страницы «Управление». FOV, Dolly Zoom, звук, разрешение и остальные параметры не изменяются.
- Успешный сброс не показывает отдельного уведомления; результат виден по изменившимся значениям ползунка и флажков.
