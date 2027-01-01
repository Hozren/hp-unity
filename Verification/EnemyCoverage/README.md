# Покрытие врагов на 30 декабря 2026

Исторический срез до расширения тестов. [Текущая проверка моделей, взаимодействий и боссов](../EnemyRoutes/README.md).

Windows, 13:57:39 +01:00, [SHA-256 плеера и Assembly-CSharp.dll](../SpellRoutes/spelltests-20261230-144737/sha256.json). Использованы изолированные профили. Код игры не менялся. Ниже считаются типы из [реестра](../../enemy_inventory.csv), два размера крабов раздельно, Пивз один раз. Дуэли, ловушки и эктоплазма в число 17 не включены.

## Поведение

| Запуск из корня | Первый | Второй | Что проверено |
|---|---|---|---|
| `dotnet test tests/Gnome.Tests` и `dotnet test tests/Tentacula.Tests` | 11 + 7 | 11 + 7 | Логика гномов, грибов и тентакул |
| `python tests/CombatRoutes/run.py` | [9/10](../CombatRoutes/combat-20261230-144604/results.csv) | [8/10](../CombatRoutes/combat-20261230-144905/results.csv) | Урон от двух размеров крабов, большого паука и колючего растения. Арагог не перешёл к охоте |
| `python tests/CombatRoutes/run.py --only aragog --hunt` | [0/1](../CombatRoutes/combat-20261230-145019/results.csv) | [1/1](../CombatRoutes/combat-20261230-145042/results.csv) | Загружена фаза охоты после восьми креплений |
| `python tests/SpellRoutes/run.py --jobs 1 --only Adv11bSecrets-imp0 Ch2Skurge-orangesnail0 Ch3Diffindo-bowtruckle0 Adv7SlythComRoom-ectoblob1 Adv7SlythComRoom-ectoplasmabig0` | [5/5](../SpellRoutes/spelltests-20261230-144737/results.csv) | [5/5](../SpellRoutes/spelltests-20261230-144959/results.csv) | Оглушение беса, попадание в улитку, кора лукотруса, удаление двух форм эктоплазмы |

В [обычном маршруте](../../tests/CombatRoutes/aragog.input) нет отсечения креплений. В фазе охоты при [pattern=1](../Routes/combat-20261230-145019-aragog/player.log) пять снарядов попали в окружение, при [pattern=0](../Routes/combat-20261230-145042-aragog/player.log) центральный снаряд направлен на Гарри, HP снизились со 100 до 70. В buckets [первый выстрел с подтверждённым уроном](../Routes/combat-20261230-144604-buckets/player.log) снял 12 HP, во [второй серии](../Routes/combat-20261230-144905-buckets/player.log) снаряд firecrabSmall1 попал в стену. Обе проверки попадания нестабильны.

## Изображение

Добавлен [unittest](../../tests/CombatRoutes/test_visible.py) поверх существующего запуска плеера. В [запускателе](../../tests/CombatRoutes/run.py) выделен префикс visible после совпадения времени запуска с combat-20261230-144905. [Критерии](../../tests/CombatRoutes/README.md) и [правила](../../AGENTS.md) обновлены. На двух предварительных сериях 144926 и 144953 прошли три проверки цвета. На сериях 145146 и 145230 точное наложение одного кадра Арагога дало FAIL по голове (4,37 и 3,90 при пороге 3). При просмотре видно боковое движение. Добавлены вторая поза и поиск горизонтального смещения при прежнем пороге.

Итоговый запуск `python tests/CombatRoutes/test_visible.py -v` дал 4/4 дважды. Ниже указаны пары локальных кадров. Снимки хранятся рядом с журналами. В Git включены только два эталона из tests.

| Объект | Первая серия | Вторая серия | Результат |
|---|---|---|---|
| Малый краб | [кадр](../Routes/visible-20261230-145326-gryffindor/crab-0-before.png) | [кадр](../Routes/visible-20261230-145410-gryffindor/crab-0-before.png) | Минимум 1140 пикселей при требовании 220 |
| Большой краб | [кадр](../Routes/visible-20261230-145326-goyle/large-crab-before.png) | [кадр](../Routes/visible-20261230-145410-goyle/large-crab-before.png) | Минимум 1201 при требовании 450 |
| Колючее растение | [кадр](../Routes/visible-20261230-145326-thorns/plant-before.png) | [кадр](../Routes/visible-20261230-145410-thorns/plant-before.png) | Минимум 1511 зелёных и 556 оранжевых пикселей |
| Арагог | [журнал](../Routes/visible-20261230-145326-aragog/player.log), [кадр](../Routes/visible-20261230-145326-aragog/aragog-spit-sequence-one.png) | [журнал](../Routes/visible-20261230-145410-aragog/player.log), [кадр](../Routes/visible-20261230-145410-aragog/aragog-spit-sequence-one.png) | Максимальная ошибка по шести областям 2,80 и 2,72 при пороге 3 |

Тентакулы проверены через `python tests/TentaculaRoutes/test_plants.py -v` на четырёх картах. Оба раза 4/4, в том числе атака, урон, сравнение пасти и отсечение. [Первая серия](../Routes/plants-20261230-144627-Ch3Diffindo/player.log) и [вторая серия](../Routes/plants-20261230-145119-Ch3Diffindo/player.log).

Гномы и грибы на 12 картах через `python tests/GnomeRoutes/test_gnomes.py -v` дали 11/11 дважды. Сравнение изображения относится к еде в теплице, где видны гном и уменьшающаяся шляпка. [Первый журнал](../Routes/gnome-20261230-144746-Adv4Greenhouse-test_harry/player.log) и [второй журнал](../Routes/gnome-20261230-145237-Adv4Greenhouse-test_harry/player.log).

В `python tests/CampaignLighting/test_details.py -v` дважды 2/2. В [первом](../LightingTrial/light-1230-145054/light-1230-145054-Adv4Greenhouse/player.log) и [втором](../LightingTrial/light-1230-145535/light-1230-145535-Adv4Greenhouse/player.log) запусках найдено 55 428 и 55 358 тёплых пикселей при пороге 6 000. Область включает фон, поэтому совпадение формы большого паука эта проверка не устанавливает.

Ручной просмотр показал, что в [лесу](../Routes/combat-20261230-144604-forest/player.log) Гарри загораживает паука. В кадре before улитки видна стена, бес обрезан снизу, лукотрус показан слишком близко. В hall-spiders-one маленькие пауки видны на полу. У этих маршрутов успешное попадание или наличие снимка не гарантирует видимость цели.

Для пикси, маленького паука, помощника Арагога, ивы, Пивза и Василиска в tests не найдено отдельных утверждений о действиях врага. Проверка освещения на карте ивы не проверяет движение ветвей. Совпадение с оригинальной игрой по моделям, текстурам и анимации не установлено.

## Воспроизводимость

Проверка документации `python -m unittest discover -s tests/RepositoryDocs -v` охватывает инструкции и ссылки отчёта. Два запуска по 4/4. SHA-256 проверенных файлов на 30 декабря 2026 приведены ниже.

| Файл | SHA-256 |
|---|---|
| tests/CombatRoutes/test_visible.py | A3A474526EB00FBD16A06244758CDF328C8EFCD8B923617444FBFB57339AFE1C |
| tests/CombatRoutes/run.py | 5C612AE12408BA328BC040A4C7C435DE1E96745E352BA5DB3C668B0ECBA18AF4 |
| tests/RepositoryDocs/test_instructions.py | 597E28294AFF47BFC98AE6C60EA81920775A801EDBD9D2D86A175028E1D343A7 |
