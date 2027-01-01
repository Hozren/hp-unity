# Клавиатурная навигация в меню паузы

> **Текущее оформление фокуса.** В сборке `2026-12-29 14:49:25` плоская золотая рамка заменена на фиолетовую ауру с мерцающими искрами `MagicFocus` (см. [UiVisualPass](../UiVisualPass/README.md)). Кадры этого отчёта сняты на сборках `13:37:37`–`14:19:33` и сохранены как история; логика навигации и подсказок не менялась.

## Что изменено и зачем

До этого меню паузы управлялось мышью; с клавиатуры работали только Escape и отдельные сочетания вроде PageUp/PageDown в фолианте. Добавлен единый фокус для:

- главной страницы паузы — все десять иконочных кнопок;
- подстраниц с единственной кнопкой «Назад»;
- модального подтверждения выхода — «Да» и «Нет».

Управление:

- **Tab / Shift+Tab** — следующий/предыдущий элемент в порядке отрисовки;
- **стрелки** — пространственный переход по геометрии кнопок. Для горизонтальных стрелок сильнее штрафуется смещение по вертикали, чтобы фокус не перескакивал на диагональные иконки;
- **Enter / KeypadEnter / Space** — активировать элемент в фокусе;
- **Escape** — прежнее поведение (закрыть паузу, вернуться с подстраницы, выйти из настроек);
- фокус подсвечивается фиолетовым свечением с искрами (`MagicFocus`, см. [UiVisualPass](../UiVisualPass/README.md)); нажатие мышью также переносит на него фокус.

При навигации с клавиатуры нижняя панель главной страницы и подтверждения выхода показывает название элемента в фокусе: «Очки факультетов», «Испытания», «Карта», «Дуэльный клуб», «Квиддич», «Карточки волшебников: N», «Выход», «Управление», «Звук и видео», «Продолжить игру», а в модалке — «Да»/«Нет». Подсказка берётся из того же текста, что показывается при наведении мыши. Как только мышь сдвигается, приоритет снова получает подсказка под курсором, а без неё — текущее задание. На подстраницах с единственной кнопкой «Назад» нижней панели нет, как и раньше.

Безопасные значения по умолчанию: при открытии паузы фокус стоит на «Продолжить игру», в подтверждении выхода — на «Нет». Кнопка «Продолжить игру» вызывается из клавиатуры только явным Enter/Space, а не автоматически.

Настройки из паузы по-прежнему обслуживаются собственной клавиатурной навигацией `CampaignFrontEnd`. В фолианте стрелки влево/вправо перебирают карточки, вверх/вниз переключают серию; это описано в отдельном отчёте [UiFolioKeyboard](../UiFolioKeyboard/README.md).

Затронутые файлы:

- [CampaignPauseMenu.cs](../../Unity/Assets/Scripts/Player/CampaignPauseMenu.cs) — реестр `FocusControl`, `FocusId`, `FocusIndex`, `DrawFocus`, `HandleFocusKeys`, `NavigateFocus`; фокус-идентификаторы у иконочных кнопок, «Назад» и кнопок подтверждения; поле `Tooltip` у элемента фокуса; флаг `focusFromKeyboard` и отрисовка текста нижней панели после страницы, чтобы подхватить фокус модалки «Да/Нет».
- [HerbWalkQA.cs](../../Unity/Assets/Scripts/Player/Verification/HerbWalkQA.cs) — QA-команда `pausekey` для воспроизводимой проверки переходов фокуса.
- [tools/ui_inventory.py](../../tools/ui_inventory.py) — новая позиция `pa-chrome-focus`, три привязки клавиатуры и уточнённые строки-якоря.

## Сборка

Windows-плеер пересобран через `Hp2.Player.Editor.CampaignBuild.Windows` **2026-12-29 14:14:44 +01:00**.

- `Campaign.exe` — SHA-256 `0E1B64A3C0EBA3482F4C7B57F36CF8811997C0CE3BBED914C116CB9D4799FC7C`;
- `Assembly-CSharp.dll` — SHA-256 `B5E0EA992B1E33FC33763C12ED8CCAD8C30999A6249B3389F01497C7E44E422C`;
- `resources.assets` — SHA-256 `D1876C8C28526B136CC5F0A0959CA5C7F02C65CBE894975EE44E6617DE7CAE30`.

Журнал сборки: [build-focus-hint-2.log](build-focus-hint-2.log). Ошибок компиляции и исключений сборки нет.

Исторические сборки этого отчёта: `2026-12-29 13:37:37 +01:00` — первая версия клавиатурного фокуса без подписи в нижней панели (DLL `83514AD5…`), журнал [build.log](build.log); `2026-12-29 14:10:26 +01:00` — сборка после перерисовки ползунка (код фокуса не менялся); `2026-12-29 14:13:49 +01:00` — промежуточная сборка с подсказкой на главной странице, но ещё без подписи модалки, журнал [build-focus-hint.log](build-focus-hint.log).

## Проверка

Вход [keyboard-pause.input](keyboard-pause.input): открыть паузу, Tab → «Очки факультетов», Tab → «Испытания», Enter (открывается страница), Enter (фокус на «Назад», возврат), два LeftArrow → «Звук и видео» → «Управление», Enter (открываются настройки FrontEnd).

| Прогон | Размер | Что проверено | Результат | Журнал |
| --- | --- | --- | --- | --- |
| `ui-keyboard-final2-1080` | 1920×1080 | Последовательность фокуса, открытие/закрытие подстраницы, переход к настройкам | exit 0; [фокус на «Продолжить»](../Routes/ui-keyboard-final2-1080/main-focus-back.png) · [фокус на гербе](../Routes/ui-keyboard-final2-1080/main-focus-houses.png) · [фокус на «Назад» в испытаниях](../Routes/ui-keyboard-final2-1080/challenges-focus-back.png) · [фокус на «Управлении»](../Routes/ui-keyboard-final2-1080/main-focus-controls.png) · [открытые настройки](../Routes/ui-keyboard-final2-1080/controls-page.png) · [лог](../Routes/ui-keyboard-final2-1080/player.log) |
| `ui-keyboard-final-720` | 1280×720 | Та же последовательность на 720p | exit 0; [фокус на гербе](../Routes/ui-keyboard-final-720/main-focus-houses.png) · [фокус на «Управлении»](../Routes/ui-keyboard-final-720/main-focus-controls.png) · [лог](../Routes/ui-keyboard-final-720/player.log) |
| `ui-keyboard-quit-1080` | 1920×1080 | Подтверждение выхода: фокус по умолчанию на «Нет», Enter возвращает на главную паузы | exit 0; [фокус на «Нет»](../Routes/ui-keyboard-quit-1080/quit-focus-no.png) · [после Enter](../Routes/ui-keyboard-quit-1080/after-quit-no.png) · [лог](../Routes/ui-keyboard-quit-1080/player.log) |
| `ui-keyboard-regress-pages-1080` | 1920×1080 | Полный старый маршрут по страницам паузы после новой сборки | exit 0; [лог](../Routes/ui-keyboard-regress-pages-1080/player.log) |
| `ui-keyboard-hint2-1080` | 1920×1080 | Подсказки фокуса на новой сборке: задание до навигации, Tab → «Очки факультетов», вправо → «Карта», вниз → «Квиддич», модалка «Нет» → «Да» | exit 0; [до навигации](../Routes/ui-keyboard-hint2-1080/hint-before.png) · [герб](../Routes/ui-keyboard-hint2-1080/hint-houses.png) · [карта](../Routes/ui-keyboard-hint2-1080/hint-map.png) · [квиддич](../Routes/ui-keyboard-hint2-1080/hint-quidditch.png) · [«Нет»](../Routes/ui-keyboard-hint2-1080/hint-quit-no.png) · [«Да»](../Routes/ui-keyboard-hint2-1080/hint-quit-yes.png) · [лог](../Routes/ui-keyboard-hint2-1080/player.log) |
| `ui-keyboard-hint-720` | 1280×720 | Те же переходы и подсказки на 720p | exit 0; [герб](../Routes/ui-keyboard-hint-720/hint-houses.png) · [«Нет»](../Routes/ui-keyboard-hint-720/hint-quit-no.png) · [лог](../Routes/ui-keyboard-hint-720/player.log) |
| `ui-keyboard-hint-regress-1080` | 1920×1080 | Прежний маршрут `keyboard-pause.input` после добавления подсказок | exit 0; [лог](../Routes/ui-keyboard-hint-regress-1080/player.log) |
| `ui-keyboard-hint-pages-1080` | 1920×1080 | Полный регресс всех страниц паузы после изменения порядка отрисовки нижней панели | exit 0; [лог](../Routes/ui-keyboard-hint-pages-1080/player.log) |
| `ui-keyboard-hint-quit-1080` | 1920×1080 | Подтверждение выхода: Enter на «Нет» возвращает в паузу, игра не закрывается | exit 0; [лог](../Routes/ui-keyboard-hint-quit-1080/player.log) |

Ключевые строки журнала:

```text
DRV PAUSEKEY Tab focus=pa-main-houses
DRV PAUSEKEY Tab focus=pa-main-challenges
DRV PAUSEKEY LeftArrow focus=pa-main-sound
DRV PAUSEKEY LeftArrow focus=pa-main-controls
DRV PAUSEKEY Return focus=quit-no
DRV PAUSEKEY Tab focus=pa-main-houses
DRV PAUSEKEY RightArrow focus=pa-main-map
DRV PAUSEKEY DownArrow focus=pa-main-quidditch
DRV PAUSEKEY LeftArrow focus=quit-yes
```

После промежуточного прогона с коэффициентом 3 горизонтальная стрелка от «Звука» уходила на квиддич; коэффициент перпендикулярного смещения увеличен до 6, после чего последовательность стала предсказуемой. В журналах финальных прогонов нет `Exception`, `NullReference`, `MissingMethod`, `UIHD failed`, `HDTEX failed` и `ERROR`.

## Ограничения

- QA-команда `pausekey` вызывает тот же `NavigateFocus`, что и обработчик `HandleFocusKeys`, но не отправляет настоящее системное нажатие клавиши через `Input`. Проверены логика переходов, активация и отрисовка фокуса; отдельный OS-level прогон реальными нажатиями клавиатуры не выполнялся.
- Навигация внутри фолианта (карточки, серии, страницы) вынесена в [UiFolioKeyboard](../UiFolioKeyboard/README.md); здесь проверяются только общий фокус паузы и подсказки.
- Контроллер (геймпад) не подключён: изменения касаются только клавиатуры и мыши.
- Подсказка фокуса появляется только у главной страницы и модалки выхода; на подстраницах с кнопкой «Назад» нижней панели нет, поэтому названия там не выводятся.
