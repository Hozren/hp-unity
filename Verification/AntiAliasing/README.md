# Сглаживание: FXAA во всех игровых камерах и MSAA 4x в Ultra

Проверенная Windows-сборка: **`2026-12-28 03:47:35 +01:00`**, собрана через
`Hp2.Player.Editor.CampaignBuild.Windows` в `Builds/Windows/Campaign.exe`
(Unity `6000.0.73f1`, Direct3D 11). Метка внутри сборки совпадает:
[build-time.txt](../../Builds/Windows/Campaign_Data/build-time.txt).

- `Assembly-CSharp.dll` — SHA-256 `2E402099DFD267BBA6CC308D4E831DCC94CD8634FBCC99CCEB1BEF6A8FDEBFDB`.
- `Campaign.exe` — SHA-256 `0E1B64A3C0EBA3482F4C7B57F36CF8811997C0CE3BBED914C116CB9D4799FC7C`.
- `Campaign_Data/resources.assets` — SHA-256 `D1876C8C28526B136CC5F0A0959CA5C7F02C65CBE894975EE44E6617DE7CAE30`.
- Сборка: [build-final.log](build-final.log).

## Что изменено

1. В [Hp2Post.shader](../../Unity/Assets/Scripts/Player/Resources/Hp2Post.shader)
   добавлен четвёртый проход `fragFxaa`: FXAA с поиском локального края по
   яркости, определением направления и парой выборок вдоль него. Это тот же
   общий пост-эффект, который уже подключён к игровой камере, камере кат-сцен
   и камере урока заклинаний, поэтому FXAA работает после bloom/цветокоррекции
   на всех этих камерах.
2. [Hp2PostEffect.cs](../../Unity/Assets/Scripts/Rendering/Hp2PostEffect.cs)
   при включённом FXAA сначала пишет результат bloom/грейда в полноразмерную
   временную текстуру, затем пропускает её через FXAA в итоговый кадр. При
   отключённом FXAA используется прежний прямой путь без лишней текстуры.
3. В [QualitySettings.asset](../../Unity/ProjectSettings/QualitySettings.asset#L269-L286)
   для профиля `Ultra` (Windows по умолчанию) MSAA поднят с 2x до 4x. `High`,
   который по умолчанию используется в WebGL, оставлен с `antiAliasing: 0`;
   там работает FXAA.

HUD, субтитры, меню, зеркала и QA-камера по-прежнему рисуются без пост-эффекта.
FXAA можно отключить отдельно переменной `HP2_FXAA=0` (bloom/грейд и MSAA при
этом остаются); `HP2_POSTFX=0` отключает весь пост-проход вместе с FXAA. В
контрольном тесте ниже использовался именно `HP2_FXAA=0`.

## Проверка

### 1. Изолированная проверка FXAA без MSAA (условия, близкие к WebGL)

Для этого собрана отдельная тестовая сборка **`2026-12-28 03:45:50 +01:00`**
(лог: [build-noaa.log](build-noaa.log)) с `Ultra.antiAliasing = 0`, но с тем же
кодом FXAA. На ней сняты пары кадров
`HP2_FXAA=0` и FXAA включён:

- [aa-noaa-cutscene-off](../Routes/aa-noaa-cutscene-off/player.log) и
  [aa-noaa-cutscene-on](../Routes/aa-noaa-cutscene-on/player.log);
- [aa-noaa-entryhall-off](../Routes/aa-noaa-entryhall-off/player.log) и
  [aa-noaa-entryhall-on](../Routes/aa-noaa-entryhall-on/player.log);
- [aa-noaa-grand-off](../Routes/aa-noaa-grand-off/player.log) и
  [aa-noaa-grand-on](../Routes/aa-noaa-grand-on/player.log).

В статичной области оконной рамы кат-сцены (x 680..1010, y 110..280) два
независимых прогона без FXAA дали **0 отличающихся пикселей**, а включение FXAA
изменило **6 199 из 56 100 пикселей (11,05%)**, средняя абсолютная разница
0,14, максимум 41. Изменения лежат на контурах рамы и не задевают HUD и чёрные
полосы: в области HUD/полос — 0 отличий. Это подтверждает, что FXAA реально
выполняется и работает именно на краях.

![Разница от FXAA на оконной раме, усиление x8](aa-fxaa-window-diff-x8.png)

### 2. Финальная Windows-сборка

Исходные кадры для сравнения — сборка `2026-12-28 03:34:03 +01:00` (MSAA 2x,
без FXAA). Финальные кадры — сборка `03:47:35` (MSAA 4x + FXAA). В обеих уже
включены попиксельное освещение и постобработка.

| Сцена | Контроль до FXAA | Финал, прогон A | Финал, прогон B |
| --- | --- | --- | --- |
| `Entryhall_hub`, GState020, игровая камера | [базовый кадр](../Routes/perpixel-final-entryhall-a/main.png) | [final-a](../Routes/aa-final-entryhall-a/player.log) | [final-b](../Routes/aa-final-entryhall-b/player.log) |
| `Grandstaircase_hub`, GState000, игровая камера | [базовый кадр](../Routes/perpixel-final-grand-a/main.png) | [final-a](../Routes/aa-final-grand-a/player.log) | [final-b](../Routes/aa-final-grand-b/player.log) |
| `Entryhall_hub`, GState030, кат-сцена `FirstHousePointCeremony` | [базовый кадр](../Routes/perpixel-final-cutscene-a/main.png) | [final-a](../Routes/aa-final-cutscene-a/player.log) | [final-b](../Routes/aa-final-cutscene-b/player.log) |

Все шесть финальных прогонов завершились с кодом 0, без отсутствующих
ассертов и без ошибок/исключений в журналах. Вход:
[capture-main.input](capture-main.input); 1280×720, оконный режим.

| Сцена | Отличается пикселей от версии без FXAA | Средняя абсолютная разница | PSNR | Разброс A/B |
| --- | ---: | ---: | ---: | ---: |
| `Entryhall_hub`, игра | 6,23% | 0.2134 | 37.20 дБ | 1,45% |
| `Grandstaircase_hub`, игра | 11,35% | 0.1858 | 47.56 дБ | 0,78% |
| `Entryhall_hub`, кат-сцена | 7,35% | 0.1224 | 47.20 дБ | 0,035% |

В кат-сцене повторные прогоны почти совпали (0,035%), поэтому разница 7,35%
здесь почти полностью относится к сглаживанию. В `Entryhall_hub` заметная
доля различий A/B связана с анимированными огнями; в `Grandstaircase_hub` —
с персонажем и бликами. Эти цифры включают совокупный эффект FXAA и MSAA 4x
против MSAA 2x; чистое действие FXAA измерено в тесте без MSAA выше.

## Кадры

### Финальное качество Windows (MSAA 4x + FXAA)

![Кат-сцена: MSAA 2x без FXAA и MSAA 4x + FXAA](aa-final-cutscene-before-after.png)

![Entryhall_hub: до и после](aa-final-entryhall-before-after.png)

### Только FXAA, тестовый профиль без MSAA

![Оконный проём: без FXAA и с FXAA](aa-fxaa-only-cutscene-edge.png)

![Силуэт доспеха: без FXAA и с FXAA](aa-fxaa-only-entryhall-edge.png)

На тёмных интерьерах эффект FXAA на глаз умеренный: основная часть сглаживания
приходится на тонкие контуры, а не на крупные плоскости. Заметнее всего выигрыш
должен быть в WebGL, где до этой правки MSAA был выключен. Для Windows Ultra
дополнительно включён MSAA 4x, но на статичном кадре 720p его вклад мал по
сравнению с уже имевшимся MSAA 2x.

## Воспроизведение

Из каталога `hp2_campaign`:

```powershell
python tools/run_route.py aa-final-cutscene-a Verification/Routes/npc-ground-matrix-candidate-232452-Entryhall_hub-FirstHousePointCeremony.int-GState030-a/campaign-slot-6.json --input Verification/AntiAliasing/capture-main.input --timeout 90 --width 1280 --height 720 --require-build '2026-12-28 03:47:35 +01:00' --assert-regex 'DRV SHOT .*main\.png'
```

Для проверки только FXAA без MSAA используется тестовая сборка `03:45:50`:
запускать с `HP2_FXAA=0` и без этой переменной.

## Ограничения

- FPS и время кадра не измерялись. FXAA добавляет один полноразмерный проход с
  девятью выборками; MSAA 4x против 2x повышает нагрузку на растеризацию.
  На слабых GPU и в WebGL это нужно замерить отдельно.
- WebGL-сборка не собиралась и не запускалась. Тест с `MSAA 0` воспроизводит
  условия отсутствия MSAA, но не заменяет проверку в браузере и на конкретном
  WebGL-железе.
- Проверены три сцены; остальные карты, кат-сцены и камера урока заклинаний
  отдельно не перепроверялись.
- QA-камера `cam` не получает пост-эффект, поэтому её кадры не показывают ни
  bloom, ни FXAA. Для проверки сглаживания использованы настоящие игровые и
  кат-сценные камеры.
- FXAA может слегка смягчать очень тонкие детали; отдельного сравнения
  читаемости мелкого текста и мелких спрайтов в движении нет.
