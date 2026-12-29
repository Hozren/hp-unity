# Витрина README и кадры «до / после»

29.12.2026. Документационная правка: корневой `README.md` переписан из технического журнала в страницу проекта, а для него подготовлены девять оптимизированных изображений. Код игры, `GameData` и сборка не менялись.

Первый вариант обложки и кадра «после» забракован по замечанию пользователя: Гарри перекрывали перила и лампа, он выглядел стоящим в геометрии лестницы. Эти кадры удалены из витрины и рабочей копии; ниже описаны только итоговые кадры.

## Что и зачем

- [README.md](../../README.md) рассказывает, что это за проект, что уже есть в игре, как запустить Windows- и веб-версию, какое управление и системные требования. Обложка — вход на Большую лестницу; в паре «оригинал → Unity 6» Гарри полностью виден на площадке у стены портретов; остальные кадры — дуэль, квиддич, холл с доспехами, Гарри в замке, карточки и загрузка.
- Старый README с инвентаризацией, историей сборок, хешами и техническими подробностями сохранён в [INVENTORY.md](../../INVENTORY.md). В начало добавлено примечание о переносе, а шесть ссылок на отсутствующие в рабочей копии файлы `Builds/Verification/...` переведены из ссылок в исторические пути в виде кода.
- Технические ссылки из витрины ведут в [STATUS.md](../../STATUS.md), [INVENTORY.md](../../INVENTORY.md) и этот отчёт.

## Изображения

Все JPEG лежат в [docs/media](../../docs/media), уменьшены до ширины 1440 px, пережаты без изменения композиции и цвета. PNG-оригиналы остаются в `Verification` локально согласно правилам проекта.

| Файл в README | Исходный кадр | Источник |
| --- | --- | --- |
| `hero-grand-staircase.jpg` | [after-loading.png](../Routes/readme-gallery-loading-1/after-loading.png) | текущая сборка |
| `staircase-original-2002.jpg` | [original-game-shot.png](../UvSeamAudit/original-game-shot.png) | оригинальная PC-игра |
| `staircase-unity6.jpg` | [start-b.png](../Routes/readme-start-explore-1/start-b.png) | текущая сборка |
| `duel.jpg` | [duel-b.png](../Routes/readme-gallery-duel-1/duel-b.png) | текущая сборка |
| `quidditch.jpg` | [quidditch-b.png](../Routes/readme-gallery-quidditch-2/quidditch-b.png) | текущая сборка |
| `armour-hall.jpg` | [armour-hall.png](../Routes/readme-gallery-entryhall-1/armour-hall.png) | текущая сборка |
| `castle-hall.jpg` | [start-c.png](../Routes/readme-start-explore-1/start-c.png) | текущая сборка |
| `wizard-cards.jpg` | [wizard-cards.png](../Routes/readme-gallery-folio-1/wizard-cards.png) | текущая сборка |
| `loading.jpg` | [loading-b.png](../Routes/readme-gallery-loading-1/loading-b.png) | текущая сборка |

Все восемь кадров Unity сняты на сборке `2026-12-29 02:55:00 +01:00`. Кадр оригинала — проверенный эталон из `UvSeamAudit`; оригинальная игра в этой правке не запускалась.

## Проверенная сборка

- Метка: `2026-12-29 02:55:00 +01:00` (совпадает с `Builds/Windows/Campaign_Data/build-time.txt`).
- `Campaign.exe`, SHA-256: `0E1B64A3C0EBA3482F4C7B57F36CF8811997C0CE3BBED914C116CB9D4799FC7C`.
- `Assembly-CSharp.dll`, SHA-256: `69D812247E4B93E7355570D3071ADFE50CB811C5FE3F7ACABE6362CF627F3F23`.
- Пересборка не требовалась: изменены только Markdown, изображения и журналы проверки.

## Прогоны

Все шесть прогонов выполнены на одной сборке с `--require-build`, завершились кодом 0, кадры — 1920 × 1080. В захваченных PNG нет отладочных панелей.

| Прогон | Что снято | Результат | Журнал и вход | Кадры |
| --- | --- | --- | --- | --- |
| `readme-start-explore-1` | Чистая площадка с Гарри у стены портретов; четыре ракурса, в витрину взяты `start-b` и `start-c` | код 0 | [player.log](../Routes/readme-start-explore-1/player.log), [route.input](../Routes/readme-start-explore-1/route.input) | [a](../Routes/readme-start-explore-1/start-a.png), [b](../Routes/readme-start-explore-1/start-b.png), [c](../Routes/readme-start-explore-1/start-c.png), [d](../Routes/readme-start-explore-1/start-d.png) |
| `readme-gallery-duel-1` | Дуэль в `Duel08`, две фазы | код 0 | [player.log](../Routes/readme-gallery-duel-1/player.log), [mechanics.input](../Routes/readme-gallery-duel-1/mechanics.input) | [a](../Routes/readme-gallery-duel-1/duel-a.png), [b](../Routes/readme-gallery-duel-1/duel-b.png) |
| `readme-gallery-quidditch-2` | Матч по квиддичу, две фазы | код 0 | [player.log](../Routes/readme-gallery-quidditch-2/player.log), [mechanics.input](../Routes/readme-gallery-quidditch-2/mechanics.input) | [a](../Routes/readme-gallery-quidditch-2/quidditch-a.png), [b](../Routes/readme-gallery-quidditch-2/quidditch-b.png) |
| `readme-gallery-entryhall-1` | Холл с доспехами | код 0 | [player.log](../Routes/readme-gallery-entryhall-1/player.log), [route.input](../Routes/readme-gallery-entryhall-1/route.input) | [armour-hall.png](../Routes/readme-gallery-entryhall-1/armour-hall.png) |
| `readme-gallery-folio-1` | Страница карточек волшебников | код 0 | [player.log](../Routes/readme-gallery-folio-1/player.log), [route.input](../Routes/readme-gallery-folio-1/route.input) | [wizard-cards.png](../Routes/readme-gallery-folio-1/wizard-cards.png) |
| `readme-gallery-loading-1` | Экран загрузки и вход на Большую лестницу | код 0 | [player.log](../Routes/readme-gallery-loading-1/player.log), [route.input](../Routes/readme-gallery-loading-1/route.input) | [loading-a](../Routes/readme-gallery-loading-1/loading-a.png), [loading-b](../Routes/readme-gallery-loading-1/loading-b.png), [after-loading](../Routes/readme-gallery-loading-1/after-loading.png) |

### Как получены кадры

Чистая площадка с Гарри, вход на лестницу, холл, фолиант и загрузка сняты через `tools/run_route.py` и `verify-scenes`; для ракурсов использовалась свободная QA-камера без телепорта персонажа:

```powershell
python hp2_campaign/tools/run_route.py readme-start-explore-1 hp2_campaign/Verification/Routes/loadingprogress-final-expelliarmus-1080/campaign-slot-6.json --input _out/readme-start-explore.input --width 1920 --height 1080 --timeout 180 --require-build "2026-12-29 02:55:00 +01:00"
```

Для дуэли и квиддича `HerbWalkQA` не обслуживает эти карты, поэтому использован `MechanicsQA` через `HP2_MECH_QA_FILE` и тот же `run_route.py` без `--input`:

```powershell
$env:HP2_MECH_QA_FILE = (Resolve-Path '_out/readme-duel-mech.input').Path
python hp2_campaign/tools/run_route.py readme-gallery-duel-1 hp2_campaign/Verification/Routes/hudicons-duel-d/initial-slot-6.json --width 1920 --height 1080 --timeout 180 --require-build "2026-12-29 02:55:00 +01:00"
```

Команды дуэли: `wait 1`, `trigger DuelTrigger`, `wait 0.8`, `shot duel-a`, `wait 0.6`, `shot duel-b`, `stop`. Команды квиддича: `wait 3`, `shot quidditch-a`, `wait 2`, `shot quidditch-b`, `stop`. Файлы кадров скопированы из `_out` в папки прогонов.

Для сборки JPEG использован Pillow 13.0.0: RGB, Lanczos до ширины 1440, JPEG quality 86, progressive, optimize. Итоговые SHA-256 изображений:

| Файл | SHA-256 |
| --- | --- |
| `hero-grand-staircase.jpg` | `01DF8B704C7C6072D28A4F9AF49676857C4B610B269A7062A949579C48E77CB7` |
| `staircase-original-2002.jpg` | `773A9F5D2A1D6C192A63A5412F1E50AE09961AFD1076F5925AC1CE8F4D672506` |
| `staircase-unity6.jpg` | `8F331F834B7FEFF0B92710F8733AC2E4AFC733FAEF47CEC76F4A7924F37AF137` |
| `duel.jpg` | `1CFCF8F77D00F0C1D19C4F71654E0B4275FDDF487FE2F997810DA1350965E527` |
| `quidditch.jpg` | `FB3D05318645D4F8D58C6724B3875A38025A63AA728460DDA2EEAFE8348C9E45` |
| `armour-hall.jpg` | `7323CFE156C0EEF7927C0AFF86A592104B38483CABDC7D31F3EA80D270FE709C` |
| `castle-hall.jpg` | `29AC731D5434D5A3B83A2C63613E049EBCD2C62FB059344E2D3D753500A9DD6D` |
| `wizard-cards.jpg` | `4AB1B3F9800AC8AA375C690207961B95423943CB94C4585121B02AE74BE86430` |
| `loading.jpg` | `AE5232C9556BE86336CD2F89869C6CDE1CB700A8A0EF2D929495083F52CF6D72` |

## Ограничения

- Кадры сделаны с помощью проверочных команд: они выбирают ракурс свободной камерой, запускают дуэль, переходят на карту или открывают страницу меню. Это настоящие кадры игры, но не доказательство полного прохождения и не замер производительности.
- Пара «до / после» показывает Большую лестницу с разных точек: оригинал — с лестничного марша, порт — со стартовой площадки. Ракурсы не совпадают; кадр порта выбран так, чтобы Гарри и архитектура были видны полностью.
- Промежуточные кадры, где Гарри перекрывали перила или лампа, а также кадры с незавершёнными кат-сценами в витрину не вошли и удалены из рабочей копии.
- Веб-версия, GitHub Actions и сквозное прохождение в рамках этой документационной правки не перепроверялись.
- В `armour-hall.jpg` у ног Гарри виден выпавший красный предмет из загруженного слота; кадр не редактировался.
