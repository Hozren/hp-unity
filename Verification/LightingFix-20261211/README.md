# Текстуры, свет и напольная плита подвижной геометрии

> **Исторический отчёт (сборка 11.12.2026).** Описанное исправление остаётся в силе, но позже были найдены и исправлены ещё два общих пересвета: браши без прямых источников в собственной карте света и статические браши без проекции на стену. Актуальная проверка и реестр: [LightingOverbright-20261227](../LightingOverbright-20261227/README.md).

Порт использовал BSP подвижного браша для отрисовки и коллизий. В копии для коллизий у поверхностей отсутствуют индексы карт освещения, а у четырёх перекладин карточного замка `Texture=None`. Оригинальный `UModel` хранит видимые `FPoly`, базис и смещение текстур, а также собственные карты света. Индекс `iBrushPoly` указывает на запись карты света. `iLink` может ссылаться на BSP уровня и для этого сопоставления не используется.

Теперь отрисовка берёт видимые грани и карты света из исходного браша. Образцы света вычисляются в позе `BrushRaytraceKey`. Запечённая карта на каждой створке двери принадлежит её собственной геометрии. Браши с авторским `bDynamicLightMover` получают динамический свет. Коллизии используют существующий BSP. Проверены исходные пакеты всех 42 карт. [Реестр исходных карт освещения](native-brush-lightmaps.csv) · [Реестр стыков и дверей](../LightingAudit/README.md)

## Grandstaircase_hub

| Наблюдение | Результат в Windows |
|---|---|
| `230500`. Четыре белые полосы `Mover1`–`Mover4` | Видна исходная древесина и отдельные таблички всех четырёх карточных замков. [До](before-card-locks/Inputs/Grandstaircase_hub/GState020/pass-2/Mover2-closed.png) · [После](after/Inputs/Grandstaircase_hub/GState020/pass-2/Mover2-closed.png) |
| `230518`. Рельеф покрывает всю панель `Mover96`, `CSecret01` | Исходный `FPoly` ограничивает `monkeyman_B` прямоугольником 64 × 64 UU. В порте один рельеф, окружённый камнем. [Оригинал](Native-recheck/Grandstaircase_hub/Mover96/native.png) · [До](staircase-before/Inputs/PortraitAndRelief/GState020/pass-2/Mover96-closed.png) · [После](staircase-after/Inputs/PortraitAndRelief/GState020/pass-2/Mover96-closed.png) |
| `230536`. Светлые прямоугольники `Mover12` и `Mover13` | Обе стеновые панели получают запечённый свет. [Mover12](after/Windows-20261210-231950/Grandstaircase_hub/GState020/pass-2/Mover12-closed.png) · [Mover13](after/Windows-20261210-231950/Grandstaircase_hub/GState020/pass-2/Mover13-closed.png) |
| `230552` и `230557`. Чёрная дверь `Mover66`, `GSSecret00` | Видны камень и рельеф шута `fool_B`. [После](after/Windows-20261210-231950/Grandstaircase_hub/GState020/pass-2/Mover66-closed.png) |
| `230604`. Тёмный портрет `Mover94`, `ISecret01` | Лицо и одежда снова читаются. Оригинальная игра ярче показывает и портрет, и окружающий камень. [Оригинал](Native-recheck/Grandstaircase_hub/Mover94/native.png) · [До](staircase-before/Inputs/PortraitAndRelief/GState020/pass-2/Mover94-closed.png) · [После](staircase-after/Inputs/PortraitAndRelief/GState020/pass-2/Mover94-closed.png) |
| `230623`. Тёмная полоса скрытых ступеней `InfirmaryStairs` | На закрытых ступенях читается рисунок плитки `infStone_GS` и освещение продолжается через стык с соседним полом. [После](after/Horizontal-20261210-231950/Grandstaircase_hub/GState020/pass-2/Mover73-closed.png) |
| `230710`. Отсутствует напольная плита `Mover67`, `Plate01` | Плита видна, опускается на 16 UU и открывает `Mover20`, `PSecretCeiling`. [Плита](Plate-GState020/pass-2/plate-before.png) · [После нажатия](Plate-GState020/pass-2/plate-pressed.png) · [Проход](Plate-GState020/pass-2/secret-ceiling.png) · [Журнал](Plate-GState020/pass-2/player.log) |

У `Plate01` унаследовано состояние `BumpOpenTimed`, и отсутствует исходящий `Event`. Раньше такой актор пропускался при загрузке. Теперь экземпляр с движением между ключами создаётся, а его коллизия активирует `Trigger32`, когда Гарри наступает на плиту. Исходная позиция `(-16, -3264, 1400)` UU соответствует `(-82.9056, 35.56, -0.4064)` м в Unity. В реестре 21 браш с унаследованным состоянием и движением между ключами, из них 19 без исходящего `Event`. [Реестр](inherited-bump-movers.csv)

## Проверка Windows

Сборка от 11 декабря 2026 года, 01:18:32 +01:00, SHA-256 `Assembly-CSharp.dll` — `454072bc9be96520f7694e370b0738a36e696cc2c2598b37a3dedb54acb2848e`. Сборка выполнена после независимого статического ревью. [Журнал сборки](windows-build.log)

- 114 прогонов с кадрами подвижной геометрии на 27 картах завершились с кодом 0. Совпали ожидаемые и полученные количества записей. Дополнительно выполнено 30 входных прогонов на остальных 15 картах. [Подвижная геометрия](after/run-summary.json) · [Стартовые кадры](remaining-maps/coverage.csv)
- 27 наблюдений повторно сняты по два раза. У всех 27 подтверждены материалы с атласом. На дверях `MainBarnDoors`, `LibrarySecret`, `FinalStorageRoomEntrance` и `CauldronRoomExit` снова читаются обе створки, как на кадрах оригинала. [Сравнение 1](comparison-1.jpg) · [Сравнение 2](comparison-2.jpg) · [Сравнение 3](comparison-3.jpg) · [Замеры кадров](lighting-before-after.csv)
- В `GState000` и `GState020` по два раза совершён физический контакт с плитой. Во всех четырёх прогонах `Mover67` вошёл в `Trigger32`, оба браша дошли до ключа 1, `CutScene14` завершилась. [Сценарий](plate-motion.input) · [GState000](Plate01/pass-2/player.log) · [GState020](Plate-GState020/pass-2/player.log)
- Исключение `ElevatorMover10` с авторским динамическим освещением проверено в закрытом и открытом положении. В журнале наблюдений `bakedAtlas=false`. Для авторского `BrushRaytraceKey=1` идентифицированы два бревна в `Adv8Forest`; отдельного кадра движения каждого бревна нет. [Кадр ElevatorMover10](after/Windows-20261210-231950/Grandstaircase_hub/GState020/pass-2/ElevatorMover10-open.png) · [Наблюдения](after/Windows-20261210-231950/Grandstaircase_hub/GState020/pass-2/observations.json)

Снимки Unity делались из тех же точек, что и в первоначальном аудите. Медиана яркости зависит от материала и положения кадра. Критерий для дверей и секретов — воспроизведение освещения из браша оригинальной карты, с сохранением авторской разницы в свете, материалах и повторе текстур. Для 10 из 27 сцен есть сопоставимый кадр оригинальной игры. Остальные сверены по данным исходных карт и двум запускам Windows. Проверка охватывает выбранные сюжетные состояния и ракурсы. Скриншоты и исполняемая сборка хранятся локально.

В `Ch4Spongify` тёмная область на границе `Mover43` видна и в оригинале. Исходная верхняя грань с текстурой `infStone_SP` ссылается на лайтмап 3 размером 2 × 4 без прямых источников. Кадр снят сверху над стыком в `GState140`. [Оригинал](Native-boundary/Ch4Spongify/Mover43-floor/native.png) · [Кадр Unity](after/Horizontal-20261210-231950/Ch4Spongify/GState140/pass-2/Mover43-closed.png)

Из корня `hp_claude` можно повторить прогоны с кадрами подвижной геометрии.

```powershell
python hp2_campaign/Verification/LightingFix-20261211/replay-lighting.py --output after-recheck
```
