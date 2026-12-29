# Гербы факультетов на мантиях учеников — итог (чистые гербы Wikimedia)

> **Актуальная сборка — `2026-12-28 17:51:42 +01:00`.** Гербы ученических
> мантий проверены на `16:59:05`; в `17:51:42` вошли экран загрузки
> (`17:41:00`) и расширенный UI-HD-пакет ([UiUpscale](../UiUpscale/README.md)),
> гербы мантий и `TexturesHD` не менялись. Полные гербы на странице очков
> факультетов входят в UI-HD-пакет, а не в этот набор.

Проверенная Windows-сборка: **`2026-12-28 16:59:05 +01:00`**,
[Campaign.exe](../../Builds/Windows/Campaign.exe),
[build-time.txt](../../Builds/Windows/Campaign_Data/build-time.txt).
`Assembly-CSharp.dll` — `096B8B2C816E5A9E902F5865C12C5FC48F6361E0BAB13289C881B0120D021857`;
`Campaign.exe` — `0E1B64A3C0EBA3482F4C7B57F36CF8811997C0CE3BBED914C116CB9D4799FC7C`;
`resources.assets` — `D1876C8C28526B136CC5F0A0959CA5C7F02C65CBE894975EE44E6617DE7CAE30`.
Набор текстур: 2 400 PNG / 996,4 МБ; `HPModels` — 506 файлов (253 текстуры ×2),
из них 32 ученических листа (64 файла). Полное описание HD-набора —
[TextureUpscale](../TextureUpscale/README.md).

## Что в итоге стоит на мантиях

Чистые гербы четырёх факультетов взяты с **Wikimedia Commons** (векторные SVG,
прозрачный фон, без полотна флагов и без надписей), рендер 800 px,
лицензия **CC BY-SA 3.0**:

- [Blason Gryffondor.svg](https://commons.wikimedia.org/wiki/File:Blason_Gryffondor.svg) — Гриффиндор;
- [Blason Serpentard.svg](https://commons.wikimedia.org/wiki/File:Blason_Serpentard.svg) — Слизерин;
- [Coat of arms Hufflepuff.svg](https://commons.wikimedia.org/wiki/File:Coat_of_arms_Hufflepuff.svg) — Пуффендуй;
- [Blason Serdaigle.svg](https://commons.wikimedia.org/wiki/File:Blason_Serdaigle.svg) — Когтевран.

Локальные исходники: `D:\repos\hp_claude\_out\crest_web\*.svg` и `*.png`
(960×1056), итоговые ассеты: [web_crests](web_crests/) и
[tools/crest_assets](../../tools/crest_assets). Изображения обрезаны по
прозрачным полям, фон прозрачный. На мантию герб вписывается по ширине старой
нашивки (+2 px в исходнике) с сохранением пропорций; в игре он отображается
вверх, как на исходнике (при записи в PNG переворачивается по вертикали из-за
V-оси листов персонажей). Все 32 ученических листа `Tex1` (Гриффиндор `0/1`,
Слизерин `2/3`, Пуффендуй `4/5`, Когтевран `6/7`) получили соответствующий
герб; `Tex0` (лицо/волосы/кисти) не менялся.

### Кадры

**Гербы Wikimedia (на тёмном фоне):**

![Чистые гербы факультетов](web-crest-candidates-dark.png)

**В игре, сборка 16:35:15 (гербы не менялись; текущая — 16:59:05) — Слизерин, Когтевран, Пуффендуй и исходные ассеты:**

![Гербы в игре](final8-web-crests-in-game.png)

**До/после на мантиях (промежуточные варианты → 16:35:15; гербы не менялись):**

![До и после: чистые гербы на мантиях](final8-web-crests-before-after.png)

## Проверка

Сборка `2026-12-28 16:59:05 +01:00` проверена 23 прогонами (18 на staged-копии
`_out/seam_build2` и 5 на основном пути). Гербы Wikimedia в `16:59:05` не
менялись относительно `16:35:15`, поэтому отдельная серия `final8-*` (16:35)
остаётся исторической проверкой гербов; на `16:59:05` их видно в
[seam3-houses-a](../Routes/seam3-houses-a/player.log) /
[b](../Routes/seam3-houses-b/player.log) и
[seam3-torso-a](../Routes/seam3-torso-a/player.log) /
[b](../Routes/seam3-torso-b/player.log). Сцены — по два HD-прогона и HD-off:
[seam3-entryhall-a](../Routes/seam3-entryhall-a/player.log) /
[b](../Routes/seam3-entryhall-b/player.log) /
[off](../Routes/seam3-entryhall-off/player.log),
[seam3-grand-a](../Routes/seam3-grand-a/player.log) /
[b](../Routes/seam3-grand-b/player.log) /
[off](../Routes/seam3-grand-off/player.log),
[seam3-cutscene-a](../Routes/seam3-cutscene-a/player.log) /
[b](../Routes/seam3-cutscene-b/player.log) /
[off](../Routes/seam3-cutscene-off/player.log),
[seam3-spongify-a](../Routes/seam3-spongify-a/player.log) /
[b](../Routes/seam3-spongify-b/player.log) /
[off](../Routes/seam3-spongify-off/player.log). Подробный разбор швов —
[SeamFix](../SeamFix/README.md).

Все 23 прогона — код 0, без `HDTEX failed` и исключений. В `Entryhall_hub`
загружается 228 `HDTEX` (из них 101 `HPModels`), в `Grandstaircase_hub` —
245 (120), в кат-сцене — 226 (99), в `Ch4Spongify` — 81 (15); HD-off — 0.
В игре (серия 16:35) проверены все четыре дома; у Когтеврана орёл, у
Пуффендуя барсук, у Слизерина змей и у Гриффиндора лев смотрят вверх, фон
флагов отсутствует. В 16:59 гербы не менялись.

По проверкам стен/полов/ковров: чистовые области без персонажей
совпадают с HD-off — `Spongify` ковёр и пол 0.000, `Grandstaircase` пол слева
0.002, `Entryhall` пол справа 0.005, кат-сцена пол 0.000 (подробные цифры и
оговорки — в [TextureUpscale](../TextureUpscale/README.md)).

## История вариантов

1. **Иконки `HP2_Menu`** — щиты с «клюющими вниз» орлом/барсуком; после
   подъёма эмблем пользователь всё равно видел перевёрнутые гербы.
2. **Гербы с баннеров** — красивые, но с полотном флага; вырезать чисто не
   удалось («волны остались»), от варианта отказались.
3. **Текущий вариант** — чистые векторные гербы Wikimedia; фон отсутствует
   полностью, цвета ровные, животные не перевёрнуты.

Предыдущие проверки: 17 прогонов staged-сборки `15:27:22`, 16 — основной
`15:47:18`, 21 — `16:35:15` (там исправлены 34 PNG швов).
В `16:59:05` дополнительно к `16:35:15` изменены 16 PNG мужских `Tex1` и
`Assembly-CSharp.dll` (сшивка нормалей); гербы не менялись. [SeamFix](../SeamFix/README.md).

## Сборка и ограничения

- Плеер `16:59:05` собран через `Hp2.Player.Editor.CampaignBuild.Windows`
  в staged-путь `_out/seam_build2`, проверен и установлен в `Builds/Windows`
  после закрытия игры (скопированы `Assembly-CSharp.dll`, `boot.config`,
  `build-time.txt`, `StreamingAssets/TexturesHD`; `GameData` сохранена).
  Относительно `16:35:15` изменены 16 PNG мужских `Tex1` и DLL (сшивка
  нормалей); гербы Wikimedia не менялись. [SeamFix](../SeamFix/README.md).
- Гербы Wikimedia распространяются по **CC BY-SA 3.0**; при публикации сборки
  нужно сохранить атрибуцию (ссылки выше). Стиль — классические гербовые щиты,
  он проще оригинальных игровых нашейвок; это осознанный выбор в пользу
  чистоты и ровности.
- Windows/D3D11; WebGL-загрузчик не реализован. Три варианта `Tex1`
  (`female1_5Tex1`, `female1_7Tex1`, `male1_5Tex1`) в проверенной сцене не
  встречались, но входят в набор.
