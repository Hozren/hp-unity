# HD-иконки HUD

Проверенная сборка: **`2026-12-28 23:52:15 +01:00`**. `Assembly-CSharp.dll` — SHA-256
`65E7BB9D109527029B25F307FFC106BFBA80640D4D31B4FE501A16FEFD9D3715`; `Campaign.exe` —
`0E1B64A3C0EBA3482F4C7B57F36CF8811997C0CE3BBED914C116CB9D4799FC7C`. 
[Метка сборки](../../Builds/Windows/Campaign_Data/build-time.txt).

> Актуальный общий пакет `UIHD` на 29.12.2026 — 100 PNG (96 уникальных + 4 HUD-копии): кнопки FrontEnd снова готовые оригинальные и в UIHD не входят, чекбоксы/ползунок/рамки остаются перерисованными; числа 102/98 ниже относятся к проверенной сборке этого отчёта.

## Что сделано

Все иконки HUD, которые игра использует в коде, теперь берут улучшенные версии из
`StreamingAssets/UIHD`. В `HP2_Menu` добавлены **35 новых HD-текстур** (`realesrgan-x4plus-anime`,
×4); вместе с четырьмя HUD-копиями баджей из предыдущей сборки и двумя
HD-заглушками пустых карточек фолианта ([FolioHD](../FolioHD/README.md)) в
`UIHD` теперь **102 PNG** (98 уникальных HD-текстур и 4 копии под HUD-именами).
Манифест — 98 строк: [ui-hd-manifest.csv](../UiUpscale/ui-hd-manifest.csv).

Текстуры здоровья в `hgame.u` уже **1024×1024 DXT5**, их апскейлить не нужно. Для
не-DXT5-фолбэка в `HP2_Menu` дополнительно увеличены `HP2HealthOrangeInside` и
`HP2HealthBorder` (64→256).

Добавлены:

- подбор и счёт: `HP2Bicorn`, `HP2boomslang`, `HP2StarCounter`, `HP2BigChallengeScore`;
- здоровье: `HP2EnemyHealthAragog`, `HP2EnemyHealthBasilisk`, `HP2EnemyHealthEmpty`,
  `HP2EnemyHealthPeeves`, `HP2EnemyHealthWizard`, `HP2HealthBorder`, `HP2HealthOrangeInside`;
- квиддич: `HP2_QuidBarEmpty`, `HP2_QuidBarFull`, `HP2_QuidBarGryf`, `HP2_QuidBarHuff`,
  `HP2_QuidBarRave`, `HP2_QuidBarSlyth`, `HP2QuidditchBarWhite`, `HP2GriffindorCrestSm`,
  `HP2HufflepuffCrestSm`, `HP2RavenclawCrestSm`, `HP2SlytherinCrestSm`;
- торговцы: `HP2Nimbus2001`, `HP2QuidditchArmor`, `HP2VendorBarLeft`, `HP2VendorBarRight`,
  `HP2VendorFMucus`, `HP2VendorWBark`, `HP2VendorWizDuel`;
- дуэльные заклинания: `HP2SpellExpelliarmus`, `HP2SpellExpelliarmusSelect`,
  `HP2SpellMimblewimble`, `HP2SpellMimbleWimbleSelect`, `HP2SpellRictusempra`,
  `HP2SpellRictusempraSelect`.

## Ориентация и раскладка

- Обычные HUD-иконки рисуются через `BeanRoomTimer.DrawIcon`/`DrawTextureWithTexCoords`
  с переворотом UV, поэтому их HD-файлы остаются в ориентации исходного UI-пака.
- Четыре малых герба `*CrestSm` в квиддиче (`SnitchLeague.DrawScore`) рисуются прямым
  `GUI.DrawTexture` без переворота. Их HD-файлы **вертикально перевёрнуты** относительно
  ориентации `DrawIcon`; иначе гербы отображались вверх ногами. Это зафиксировано в
  `DIRECT_DRAW` в `tools/upscale_hud_icons.py`, хеши в манифесте обновлены.
- В `DuelHud`, `BossHealthDisplay`, `CutsceneChallenge`, `SnitchLesson`, `SnitchLeague` и
  `VendorInteractions` размеры отрисовки переведены с пикселей текстуры на логические
  размеры оригинала (64/128/256), поэтому ×4-текстуры не раздувают HUD. В
  `CutsceneChallenge.LoadScoreIcons` загрузка переведена на `BeanRoomTimer.ReadIcon`, чтобы
  работала подмена UI-HD.

Файлы: [HudTextureInventory.cs](../../Unity/Assets/Editor/HudTextureInventory.cs),
[upscale_hud_icons.py](../../tools/upscale_hud_icons.py),
`Unity/Assets/StreamingAssets/UIHD/HP2_Menu/`.

## Проверка на финальной сборке

Для каждого экрана выполнено по два независимых прогона; все завершились с кодом 0.
Входные файлы — в этой папке, журналы — в `Verification/Routes/<прогон>/player.log`.

| Сценарий | Прогоны | HD-загрузки в журнале | Кадр |
| --- | --- | --- | --- |
| Подбор: Bicorn, Boomslang, Star, Potion | [C](../Routes/hudicons-banners-c/player.log) · [D](../Routes/hudicons-banners-d/player.log) | 4/4, 256×256 | [banner-contact.png](banner-contact.png) |
| Дуэль: заклинания, портрет и полоса врага | [C](../Routes/hudicons-duel-c/player.log) · [D](../Routes/hudicons-duel-d/player.log) | 5/5, 256/512 | [duel-hud.png](duel-hud.png) |
| Квиддич: полосы, искатель, гербы | [6](../Routes/hudicons-quidditch6/player.log) · [7](../Routes/hudicons-quidditch7/player.log) | 7/7, 256/512 | [quidditch-hud.png](quidditch-hud.png), [after.png](quidditch-after.png) |
| Испытание: счёт, таймер, награды | [5](../Routes/hudicons-challenge5/player.log) · [6](../Routes/hudicons-challenge6/player.log) | 5/5, 256/512 | [challenge-hud.png](challenge-hud.png) |
| Торговец: бары, товар, кнопки | [3](../Routes/hudicons-vendor3/player.log) · [4](../Routes/hudicons-vendor4/player.log) | 11/11, 256/512/1024 | [vendor-hud.png](vendor-hud.png) |

В квиддиче оба финальных прогона логируют `Quidditch league match 0 started`; на кадре
[after.png](quidditch-after.png) гербы в правом верхнем углу стоят правильно, полосы
искателя и прогресса не раздуты. В испытании оба прогона логируют `Challenge Ch2Skurge
started` и загружают все пять иконок; на кадре видна живая верхняя панель со счётом.

Команды:

```powershell
# экспорт исходников HUD-иконок (Unity batchmode)
Unity.exe -batchmode -quit -projectPath hp2_campaign\Unity -executeMethod Hp2.Editor.HudTextureInventory.Run -logFile ...
python hp2_campaign\tools\upscale_hud_icons.py
# проверка (пример; аналогично для остальных входов)
python hp2_campaign\tools\run_route.py hudicons-banners-c ^
  hp2_campaign\Verification\Routes\w4-entryhall-a\initial-slot-6.json ^
  --input hp2_campaign\Verification\HudIcons\badges.input --timeout 80 ^
  --flag=--verify-npc-ground --require-build "2026-12-28 23:52:15 +01:00"
python hp2_campaign\tools\run_mechanics_route.py hudicons-vendor3 ^
  --route hp2_campaign\Verification\HudIcons\vendor-mech.input ^
  --slot hp2_campaign\Verification\Routes\w4-entryhall-a\initial-slot-6.json --timeout 90
```

Входы: [badges.input](badges.input), [duel.input](duel.input),
[quidditch-waitdone.input](quidditch-waitdone.input), [challenge-wait.input](challenge-wait.input),
[vendor-mech.input](vendor-mech.input).

## Ограничения

- Бои с Арагогом, Василиском и Пивзом отдельно не запускались: их HD-портреты
  (`HP2EnemyHealthAragog/Basilisk/Peeves`) созданы и подключены, но кадров из этих боёв нет.
- В испытании проверена живая панель счёта; режим наград (герб, бобы, звёзды) использует
  тот же `Icon()` с логическими размерами 128/64, все пять HD-иконок при этом загружаются,
  но отдельного кадра режима наград нет.
- Фолбэк `HP2_Menu` для здоровья без DXT5 на Windows не срабатывает (используются
  `hgame`-текстуры 1024×1024); HD-копии в `HP2_Menu` предназначены для этого фолбэка.
- Полный проход кампании на этой сборке не выполнялся.
