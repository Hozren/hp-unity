# Индикация сохранения на книге, звук/анимация карточки и особые эффекты 10-й карточки

> **Проверенная сборка — `2026-12-28 22:51:23 +01:00`** (установлена в
> [Builds/Windows/Campaign.exe](../../Builds/Windows/Campaign.exe)).
> `Campaign.exe` — SHA-256
> `0E1B64A3C0EBA3482F4C7B57F36CF8811997C0CE3BBED914C116CB9D4799FC7C`;
> `Assembly-CSharp.dll` — SHA-256
> `86B93C3CAF176671E49DDC0F5EAD8138A4DCA2584DE5F671D5DE456B7AD3EFDC`;
> `resources.assets` — SHA-256
> `D1876C8C28526B136CC5F0A0959CA5C7F02C65CBE894975EE44E6617DE7CAE30`.
> `build-time.txt` — [22:51:23](../../Builds/Windows/Campaign_Data/build-time.txt).
>
> **Актуальная перепроверка (сборка `2026-12-29 17:33:59 +01:00`).** На 800×600 перепроверены уведомление «Сохранение игры» (`savecaption-800x600c`), подбор бронзовой карточки (`cardfx-800x600`) и празднование 10-й бронзовой карточки (`celebrate-bronze-800x600`). Остальные функции книги и карточек проверялись на `22:51:23` и в этом отчёте не переснимались.

## Что было в оригинале

Источник логики — декомпилированный UnrealScript HP2 PC
(`metallicafan212/HP2UScriptDecompile`, ветка `master`: `SavePoint.uc`,
`WizardCardIcon.uc`, `BronzeCards.uc`, `SilverCards.uc`, `Goldcards.uc`,
`HProp.uc`, `StatusGroup.uc`, `StatusGroupWizardCards.uc`,
`harry.uc` / `CelebrateCardSet`) и разбор `UGameEngine::SaveGame` /
`PaintProgress` в `artemnikonov/hpengine` (`UELevelRuntime.SaveGame.cs`).

### Книга сохранения

`SavePoint.Touch` вызывает `PlayerHarry.SaveGame()`. В `UGameEngine::SaveGame`
на время записи пакета выставляется `LevelAction = LEVACT_Saving`, тик уровня
останавливается, а `PaintProgress` рисует кадр с `FlashFog = (0, 0.1, 0.25, 0.2)`
и подписью `HPMenu.Options_0057` — в русской установке «Сохранение игры».
`baseConsole.DrawLevelAction` показывает её белым шрифтом `HugeInkFont`
(Times New Roman 24) по центру экрана. В прошлом порте книга просто сохраняла
игру без кадра, подписи и паузы.

Реализовано в [CampaignSaveNotice.cs](../../Unity/Assets/Scripts/Player/CampaignSaveNotice.cs):
полноэкранная синевато-тёмная заливка `(0, 0.1, 0.25, 0.2)`, центрированная
подпись из `HPMenu.rus` (`Options_0057`, fallback «Сохранение игры»), пауза
через `Time.timeScale = 0` и блокировка ввода, паузы, переходов карты и F1 на
время показа. Так как сохранение в Unity синхронное и мгновенное, кадр
удерживается 1 секунду (в оригинале он виден, пока пишется пакет). Показ
включён в [MapSavePoints.cs](../../Unity/Assets/Scripts/Preview/MapSavePoints.cs)
при касании книги.

### Карточка волшебника: обычный подбор

`WizardCardIcon.Touch`:

- добавляет карточку в `StatusItem*Cards` и при новой карточке делает
  `FancySpawn(Class'BronzePickup'/'SilverPickup'/'GoldPickup', ...,
  rotPickupFX)`, где `rotPickupFX.Pitch = 16464`;
- `Super.Touch` запускает `HProp.PickupProp`: играет `soundPickup` из
  `HPSounds.Magic_sfx.pickup_WC_bronze/silver/gold`, летит в HUD
  (существовавший в порте полёт сохранён);
- `StatusGroupWizardCards` использует `ET_Fade`: появление 0.5 с
  (`127 → 255`), удержание 3 с, исчезновение 0.2 с (`255 → 127`), затем
  группа снова скрыта.

Причина отсутствия звука в порте: `ActorProperties` возвращает имя звука без
группы (`pickup_WC_bronze`), а `MapSoundEffects.LoadSound` ищет полный путь
экспорта (`Magic_sfx.pickup_WC_bronze`). Теперь
[WizardCardPickups.cs](../../Unity/Assets/Scripts/Spells/WizardCardPickups.cs)
добавляет префикс `Magic_sfx.`, запускает звук и вспышку частиц в момент
касания (до полёта), а [PickupBanner.cs](../../Unity/Assets/Scripts/Preview/PickupBanner.cs)
меняет яркость плашки карточки по таймингам оригинала.

### Карточка волшебника: каждая 10-я бронзовая/серебряная

`WizardCardIcon.Touch` (оригинал):

```text
BronzeCards: nNewCardCount % 10 == 0 ->
    FancySpawn(Class'BronzeStamina', ..., rotPickupFX);
    harry.DoCelebrateCardSet(True);
SilverCards: nNewCardCount % 10 == 0 ->
    FancySpawn(Class'SilverUnlock', ..., rotPickupFX);
    harry.DoCelebrateCardSet(False);
Goldcards: всегда FancySpawn(Class'GoldPickup', ...);
```

`CelebrateCardSet` проигрывает `PlayAnim('celebrate', 1.0, 0.2)`, переводит
камеру в `CM_CutScene` с параметрами `ZOffset=25`, `Pitch=-6000`,
`Distance=100`, `RotStepYaw=-12288`, привязанным к Гарри таргетом и без
синхронизации поворота. Для бронзовой карточки через 1.5 с дополнительно
играет `health_boost1` и увеличивается потенциал здоровья; после анимации
камера возвращается через `CM_Transition`, и только затем восстанавливается
управление.

Реализовано:

- [WizardCardPickups.cs](../../Unity/Assets/Scripts/Spells/WizardCardPickups.cs)
  читает из `hgame.u` карту `Id → Bronze/Silver/Gold`, считает уже
  принадлежащие карточки того же типа и для 10-й выбирает
  `BronzeStamina`/`SilverUnlock` вместо обычной вспышки;
- запускает празднование на Гарри и блокирует ввод/паузу/переходы/ F1 на
  время `celebrate` (`5.67 с` для текущего скелета) плюс короткий возврат
  камеры;
- через 1.5 с для бронзовой карточки играет
  `Magic_sfx.health_boost1`; второй значок здоровья уже выводится
  существующей логикой `PlayerHealthDisplay` (`1 + bronzeCards/10`);
- [PlayableHarryVisual.cs](../../Unity/Assets/Scripts/Models/PlayableHarryVisual.cs)
  получил полнотелый one-shot `Celebrate` (анимация `celebrate`, tween 0.2);
  во время неё `Move` не перетирает анимацию;
- [StandardFollowCamera.cs](../../Unity/Assets/Scripts/Preview/StandardFollowCamera.cs)
  получил режим `BeginCelebration`/`EndCelebration`: цель на `+25 UU` над
  Гарри, дистанция `100 UU`, наклон `-6000`, вращение `-12288`/с, затем
  плавный возврат к обычной камере;
- [CampaignPauseMenu.cs](../../Unity/Assets/Scripts/Player/CampaignPauseMenu.cs),
  [MapPreview.cs](../../Unity/Assets/Scripts/Preview/MapPreview.cs) и
  [CampaignPlayer.cs](../../Unity/Assets/Scripts/Player/CampaignPlayer.cs)
  учитывают `WizardCardPickups.Celebrating` в блокировке ввода.

## Затронутые файлы

- `Unity/Assets/Scripts/Player/CampaignSaveNotice.cs` (новый) и `.meta`;
- `Unity/Assets/Scripts/Preview/MapSavePoints.cs`;
- `Unity/Assets/Scripts/Player/CampaignPauseMenu.cs`;
- `Unity/Assets/Scripts/Preview/MapPreview.cs`;
- `Unity/Assets/Scripts/Player/CampaignPlayer.cs`;
- `Unity/Assets/Scripts/Spells/WizardCardPickups.cs`;
- `Unity/Assets/Scripts/Preview/PickupBanner.cs`;
- `Unity/Assets/Scripts/Models/PlayableHarryVisual.cs`;
- `Unity/Assets/Scripts/Preview/StandardFollowCamera.cs`.

## Сборка

Финальная сборка выполнена вручную через Unity 6000.0.73f1:

```powershell
& 'C:\Program Files\Unity\Hub\Editor\6000.0.73f1\Editor\Unity.exe' `
  -batchmode -quit -projectPath 'D:\repos\hp_claude\hp2_campaign\Unity' `
  -executeMethod 'Hp2.Player.Editor.CampaignBuild.Windows' `
  -campaignBuildPath 'D:\repos\hp_claude\hp2_campaign\Builds\Windows\Campaign.exe' `
  -logFile 'D:\repos\hp_claude\hp2_campaign\Verification\SaveCardNotice\build.log'
```

[Журнал сборки](build.log); `build-time.txt` установленной сборки —
[22:51:23](../../Builds/Windows/Campaign_Data/build-time.txt).

## Прогоны

Все команды запускались из `hp2_campaign` с `--require-build '2026-12-28 22:51:23 +01:00'`.
Для книги нужен телепорт QA-драйвера в существующий `SavePoint0`, поэтому
используется `--flag=--verify-npc-ground`.

```powershell
# Книга сохранения (два прогона)
python tools/run_route.py savecaption-F Verification/SaveHealthPaths/physical-save/1/start-slot.json `
  --input Verification/SaveCardNotice/save.input --flag=--verify-npc-ground `
  --assert-regex 'Save book caption shown: Сохранение игры' `
  --assert-regex 'Save book caption hidden' --assert-regex 'SavePoint SavePoint0 saved'

# Обычная карточка (два прогона)
python tools/run_route.py cardfx-F Verification/InterfacePolish/forest-card-slot.json `
  --input Verification/InterfacePolish/card-pickup.input `
  --assert-regex 'Wizard card pickup sound Magic_sfx\.pickup_WC_(bronze|silver|gold) played=True' `
  --assert-regex 'Wizard card pickup particles (Bronze|Silver|Gold)Pickup' `
  --assert-regex 'Collected wizard card WCOllerton0 #57'

# 10-я бронзовая карточка (два прогона, Grounds_Night)
python tools/run_route.py celebrate-bronze-final-A Verification/SaveCardNotice/ten-bronze-grounds-slot.json `
  --input Verification/SaveCardNotice/ten-bronze-grounds-long.input `
  --assert-regex 'Wizard card pickup particles BronzeStamina' `
  --assert-regex 'Wizard card set celebration bronze duration=5\.67' `
  --assert-regex 'Wizard card bronze health boost sound Magic_sfx\.health_boost1 played=True' `
  --assert-regex 'Wizard card set celebration ended' `
  --assert-regex 'Collected wizard card WCSweeting0 #61'

# 10-я серебряная карточка (два прогона, Grounds_Night)
python tools/run_route.py celebrate-silver-final-A Verification/SaveCardNotice/ten-silver-grounds-slot.json `
  --input Verification/SaveCardNotice/ten-silver-grounds-long.input `
  --assert-regex 'Wizard card pickup particles SilverUnlock' `
  --assert-regex 'Wizard card pickup sound Magic_sfx\.pickup_WC_silver played=True' `
  --assert-regex 'Wizard card set celebration silver duration=5\.67' `
  --assert-regex 'Wizard card set celebration ended' `
  --assert-regex 'Collected wizard card WCOglethorpe0 #45'
```

### Финальная сборка `22:51:23`

| Прогон | Результат | Журнал | Кадры |
|---|---|---|---|
| `savecaption-F` | код 0; подпись показана и скрыта, `SavePoint0 saved` | [player.log](../Routes/savecaption-F/player.log) | [во время сохранения](../Routes/savecaption-F/save-caption.png) · [после паузы](../Routes/savecaption-F/save-after.png) |
| `savecaption-G` | код 0; повтор | [player.log](../Routes/savecaption-G/player.log) | [во время сохранения](../Routes/savecaption-G/save-caption.png) · [после паузы](../Routes/savecaption-G/save-after.png) |
| `savecaption-800x600c` | код 0 на сборке `17:33:59`; 800×600: подпись «Сохранение игры» показана по центру, не обрезается, затем скрыта; `SavePoint0 saved` | [player.log](../Routes/savecaption-800x600c/player.log) | [во время сохранения](../Routes/savecaption-800x600c/save-caption.png) · [после](../Routes/savecaption-800x600c/save-after.png) |
| `cardfx-800x600` | код 0 на сборке `17:33:59`; 800×600: `BronzePickup`, `pickup_WC_bronze played=True`, `Collected wizard card WCOllerton0 #57`; карточка и счётчик в HUD видны | [player.log](../Routes/cardfx-800x600/player.log) | [до](../Routes/cardfx-800x600/card-before.png) · [вспышка/полёт](../Routes/cardfx-800x600/card-flight.png) · [HUD после подбора](../Routes/cardfx-800x600/card-after.png) |
| `celebrate-bronze-800x600` | код 0 на сборке `17:33:59`; 800×600: `celebration bronze duration=5.67`, `health_boost1 played=True`, `WCSweeting0 #61`, `celebration ended`; частицы и счётчик 10 видны | [player.log](../Routes/celebrate-bronze-800x600/player.log) | [10-я карточка](../Routes/celebrate-bronze-800x600/card-10th.png) · [празднование](../Routes/celebrate-bronze-800x600/celebrate-1.png) · [позже](../Routes/celebrate-bronze-800x600/celebrate-3.png) |
| `cardfx-F` | код 0; `played=True`, `BronzePickup`, `Collected wizard card WCOllerton0 #57` | [player.log](../Routes/cardfx-F/player.log) | [до](../Routes/cardfx-F/card-before.png) · [вспышка/полёт](../Routes/cardfx-F/card-flight.png) · [HUD и частицы](../Routes/cardfx-F/card-after.png) |
| `cardfx-G` | код 0; повтор | [player.log](../Routes/cardfx-G/player.log) | [до](../Routes/cardfx-G/card-before.png) · [вспышка/полёт](../Routes/cardfx-G/card-flight.png) · [HUD и частицы](../Routes/cardfx-G/card-after.png) |
| `celebrate-bronze-final-A` | код 0; `BronzeStamina`, `celebration bronze duration=5.67`, `health_boost1 played=True`, `celebration ended`, `WCSweeting0 #61` | [player.log](../Routes/celebrate-bronze-final-A/player.log) | [до](../Routes/celebrate-bronze-final-A/card-10th.png) · [празднование и частицы](../Routes/celebrate-bronze-final-A/celebrate-1.png) · [позже](../Routes/celebrate-bronze-final-A/celebrate-2.png) · [после возврата камеры](../Routes/celebrate-bronze-final-A/celebrate-after.png) |
| `celebrate-bronze-final-B` | код 0; повтор | [player.log](../Routes/celebrate-bronze-final-B/player.log) | [празднование и частицы](../Routes/celebrate-bronze-final-B/celebrate-1.png) · [после возврата камеры](../Routes/celebrate-bronze-final-B/celebrate-after.png) |
| `celebrate-silver-final-A` | код 0; `SilverUnlock`, `pickup_WC_silver played=True`, `celebration silver duration=5.67`, `celebration ended`, `WCOglethorpe0 #45` | [player.log](../Routes/celebrate-silver-final-A/player.log) | [до](../Routes/celebrate-silver-final-A/card-10th.png) · [празднование и ключи](../Routes/celebrate-silver-final-A/celebrate-1.png) · [позже](../Routes/celebrate-silver-final-A/celebrate-3.png) · [после возврата камеры](../Routes/celebrate-silver-final-A/celebrate-after.png) |
| `celebrate-silver-final-B` | код 0; повтор | [player.log](../Routes/celebrate-silver-final-B/player.log) | [празднование и ключи](../Routes/celebrate-silver-final-B/celebrate-1.png) · [после возврата камеры](../Routes/celebrate-silver-final-B/celebrate-after.png) |

### Историческое

Предыдущая сборка `2026-12-28 21:49:25 +01:00` проверялась прогонами
`savecaption-D/E` и `cardfx-D/E` (только книга и обычная карточка, код 0).
Staging-сборки `21:45:48`, `22:48:38` и `22:50:14` использовались для
промежуточных прогонов `savecaption-A`, `cardfx-A`,
`celebrate-bronze-grounds-B` и `celebrate-silver-long-A`; они не входят в
зачёт финальных прогонов. В `celebrate-bronze-A` (Adv8Forest) активная
стартовая кат-сцена двигала Гарри, поэтому для финальной проверки выбран
`Grounds_Night` без стартовой кат-сцены.

## Ограничения

- Кадр сохранения удерживается 1 с: в оригинале подпись видна, пока синхронно
  пишется пакет; в Unity запись мгновенная, выдержка выбрана для
  наблюдаемости.
- Показ подписи сохранения привязан к касанию книги; программные сохранения
  сценарием (`CutsceneDirector.SaveBook`) остаются без него.
- Возврат камеры после `celebrate` выполняется плавным переходом длительностью
  около 0.35 с; оригинал ждёт окончания собственного `CM_Transition`.
- Анимация `celebrate` в текущем скелете длится 5.67 с; это исходная
  длительность, поэтому празднование каждой 10-й карточки занимает
  заметное время.
- Потенциал здоровья для 10-й бронзовой карточки в порте уже выводится из
  числа бронзовых карточек (`1 + bronzeCards/10` в `PlayerHealthDisplay` и
  `DuelEncounter`), поэтому отдельного поля потенциала не добавлено; новый
  эффект — звук `health_boost1` и празднование.
- В прогонах книги использован телепорт QA-драйвера в существующий
  `SavePoint0`; отдельного ручного прохождения к книге не требовалось.
- Проверены реальные акторы `WCSweeting0` (10-я бронзовая) и
  `WCOglethorpe0` (10-я серебряная) на `Grounds_Night`; золотые карточки
  используют прежний `GoldPickup` и отдельно не проверялись.
