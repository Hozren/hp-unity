# Инвентаризация локализаций оригинала

Дата: 2026-12-28. Область: `hp2_orig`, сверка с `hp2_campaign/GameData`.
Изменений в игре не вносилось, сборка не требовалась.

## Главное

- В `hp2_orig/Sounds` физически есть только две оригинальные озвучки, обе английские:
  UK English (`AllDialog.uax.bak`) и US English (`AllDialog.USA_uax` / `.bak`).
  Других языковых озвучек в установке нет.
- Русский язык присутствует только текстом: шесть таблиц `.rus` и `SAPFont.rus`.
  Отдельного русского аудиопакета в `hp2_orig` нет.
- Текущее состояние `hp2_orig` уже изменено проектом: активный `AllDialog.uax` собран
  из сербского TTS (2396 записей, набор имён совпадает с UK-пакетом), активные
  `HPDialog.rus` и `BumpDialog.rus` содержат сербский текст. Оригиналы лежат в `.bak`.
  `hp2_campaign/GameData` использует именно оригиналы.
- Остальные языки представлены только графикой интерфейса, сплэшами/шрифтами/EULA;
  их диалоговых таблиц и озвучки в папке нет.

## Звук

| Пакет | Содержимое | Sound-экспортов |
| --- | --- | --- |
| `hp2_orig/Sounds/AllDialog.uax.bak` | оригинальная UK-озвучка | 2396 |
| `hp2_orig/Sounds/AllDialog.USA_uax` | оригинальная US-озвучка | 2520 |
| `hp2_orig/Sounds/AllDialog.USA_uax.bak` | US-озвучка, резервная копия | 2520 |
| `hp2_orig/Sounds/AllDialog.uax` | активный сербский TTS (не оригинал) | 2396 |
| `hp2_orig/System/HPSounds.u` | SFX/эмбиент/музыка + английские реплики | 1114, из них 53 `PC_*` |

US-пакет является надмножеством UK: в нём 124 реплики, которых нет в UK-наборе
(`CBS_*`, `ML_*`, `FVR_*`, `Hut_*`, `BefDada_*`, `PC_Nar_WhompTut_04` и другие).
В `HPSounds.u` 53 реплики `PC_*`: 45 совпадают по именам с `AllDialog`, 8 уникальны
(`PC_HRY_BUMPLINES_981/983/984/986/987`, `PC_Hry_faint1/2/3`).

Активный сербский TTS покрывает UK-набор из 2396 имён и не покрывает 124 US-only
реплики. Английские реплики в `HPSounds.u` при этом не перезаписывались.

SHA-256 звуковых пакетов:

- `AllDialog.uax.bak` (UK): `0B0472DA9DEE621F149A4806913CD147AD4C1BB19FF2F7B9D30850148764E0AB`
- `AllDialog.uax` (активный сербский TTS): `0E180E99A1C3793D8A45AEA8F25F8ADF8B95C444182B2FBB63DE901F6ECE2B17`
- `AllDialog.USA_uax`: `2B4B3CC3991C0594FD43610F6F4977E2E65BD738A22251139319F74C14A91CF7`
- `AllDialog.USA_uax.bak`: `6157A717A402B52286B1BD5703760F8A3C1C2328AC423B87451B4A8A948528DE`

`hp2_campaign/GameData/Sounds/AllDialog.uax` совпадает с UK-бэкапом,
`hp2_campaign/GameData/Sounds/AllDialog.USA_uax` — с US-пакетом.

## Текст

Английские исходники — `System/*.int` и сценарии `System/cutscenes/*.int`.
Русские таблицы (`System/*.rus`):

| Таблица | Ключей `.rus` | Ключей `.int` | Примечание |
| --- | ---: | ---: | --- |
| `HPDialog.rus` | 1935 | 1935 | активный = сербский; `.bak` = оригинал |
| `BumpDialog.rus` | 411 | 411 | активный = сербский; `.bak` = оригинал |
| `HPMenu.rus` | 624 | 624 | русский |
| `M212Menu.rus` | 270 | 270 | русский |
| `Startup.rus` | 88 | 88 | русский |
| `HPCredits.rus` | 389 | 383 | русский |
| `SAPFont.rus` | — | — | конфиг шрифта, не текст |

Оригинальный русский `HPDialog.rus.bak` (SHA-256
`8985E4650C80E6755009E89076DCA4F36983A4B29EBEC6EF151497FEB95F5410`) и
`BumpDialog.rus.bak` (SHA-256
`F038F6B4C4492000BF8A4E5721277503E00B99706B65D15391D33966A201DD15`)
побайтно равны `hp2_campaign/GameData/System/HPDialog.rus` и `BumpDialog.rus`.

Других языковых `.int`/`.rus`-таблиц диалогов и меню в `hp2_orig` нет.

## Остальные языки в установке

- `Textures/MenuArt.<код>_utx`: 23 варианта — `bra, che, cze, dan, dut, eng, fin,
  fre, ger, gre, ita, jap, kor, nor, pol, por, Rus, sim, spa, swe, Tai, tha, Tra`;
  плюс `Textures/Old textures/MenuArt.hun_utx`. Это только графика меню.
- `Help/help/splash*.bmp`: локализованные сплэши для тех же языков плюс `int`, `usa`.
- `System/SAPFont.*`: 9 конфигов шрифтов — `che, gre, jap, kor, pol, rus, sim, tha, tra`.
- `Support/*_eula.txt`: `de`, `en-uk`, `en-us`, `fr`, `nl`.

## Официальные дубли вне этой папки

По данным сообщества, у PC-версии было 16 официальных дублей: Brazilian Portuguese,
Danish, Dutch, Finnish, French, German, Italian, Japanese, Norwegian, Polish,
Portuguese, Russian, Spanish, Swedish, US English, UK English. Полный русский дубль
(СофтКлаб) вышел в российском издании 2005 года; на дисках InstallShield он лежит как
`AllDialog.RUS_uax`. Ранний русский диск 2002 года был только с субтитрами и английской
озвучкой.

В `hp2_orig` этих пакетов нет; ничего не скачивалось. Источники:
[hp2-language-randomizer](https://github.com/basmulder03/hp2-language-randomizer) и
[extracting-languages.md](https://github.com/basmulder03/hp2-language-randomizer/blob/main/docs/extracting-languages.md),
[hp-games.net о русских локализациях](https://hp-games.net/article-russian-localizations-of-hp-games),
[hpengine issue #11](https://github.com/artemnikonov/hpengine/issues/11).

## Команды и ограничения

- Списки экспортов и количество Sound-объектов получены через
  `tools/umodel/umodel_64.exe -list <package>`; сравнение наборов имён UK/US/активного
  пакета — по выводу этой команды.
- Язык UK/US определён по именам пакетов и документации проекта; аудио на слух не
  сверялось.
- Подсчёт ключей и определение сербского текста — чтение `.rus` с учётом UTF-16 BOM.
- Внешние дубли не проверялись на дисках и не скачивались.
