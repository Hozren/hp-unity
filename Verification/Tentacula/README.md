# Тентакулы в кампании

Windows, 30.12.2026 12:53:22 +01:00, Unity 6000.0.73f1. [Журнал сборки](build3.log). Метод Hp2.Player.Editor.CampaignBuild.Windows.

| Файл | SHA-256 |
|---|---|
| Builds/Windows/Campaign.exe | 0E1B64A3C0EBA3482F4C7B57F36CF8811997C0CE3BBED914C116CB9D4799FC7C |
| Campaign_Data/Managed/Assembly-CSharp.dll | E2008881575AC9DBCF0F14B944BF584F099CEB7FFBF2D7B4978FF974736A5007 |

[Исходный прогон](test0.txt) воспроизвёл пропажу голов. На Ch3Diffindo второй стебель был привязан к VENOM L Calf. В начале атаки голова находилась ниже основания. Удалённые стебли выключались целиком. [Только замены точек крепления](test1.txt) оказалось недостаточно из-за переворота осей. После исправления ориентации [редкая выборка](test2.txt) пропустила короткую атаку в Adv6Goyle. Теперь MechanicsQA снимает кадр одновременно с измерением раскрытия челюстей с шагом 25 мс.

В TentaculaLimbs.cs и TentaculaRules.cs используются Attach_00…07 с поправкой крена на 180° вокруг направления стебля. На расстоянии больше 512 UU сохраняется видимость, а контакт и прицеливание отключаются. Корпус поворачивается к Гарри ближайшим по углу живым стеблем. При атаке воспроизводится один из трёх VT_big_attack.

Номера креплений, направления, выбор головы, состояния и звуки сверены с классами Tentacula и TentaculaLimb в GameData/System/hgame.u. [Параметры экземпляров](../../ObjectInventory/SpellAudit/diffindo_tentacula_states.csv) задают 18 двухголовых, одну трёхголовую и одну четырёхголовую тентакулу. Поворот 360°/с и поправка ориентации выбраны для Unity. Покадровое совпадение с оригинальным плеером и громкость звука не проверялись.

## Проверки

`dotnet test tests/Tentacula.Tests` прошёл дважды, по 7 случаев. [Первый TRX](first.trx) и [второй TRX](second.trx). Проверяются в том числе ноль, одна голова и значения за пределами диапазона.

`python tests/TentaculaRoutes/test_plants.py -v` запускает [четыре маршрута](../../tests/TentaculaRoutes/README.md) и отдельную загрузку сохранения. Начальная поза проверяется для всех 43 голов. Контакт, атака и отсечение проверяются на одном растении каждой карты. Для заклинаний маршрут запускает снаряды по имени цели. Ручной захват метки мышью не проверяется.

| Карта | Урон укуса / основания до множителя | HP после первого укуса | Первый журнал | Второй журнал |
|---|---|---|---|---|
| Adv4Greenhouse | 20 / 15 | 76 | [1](../Routes/plants-20261230-125710-Adv4Greenhouse/player.log) | [2](../Routes/plants-20261230-125832-Adv4Greenhouse/player.log) |
| Ch3Diffindo | 20 / 15 | 76 | [1](../Routes/plants-20261230-125710-Ch3Diffindo/player.log) | [2](../Routes/plants-20261230-125832-Ch3Diffindo/player.log) |
| Adv6Goyle | 30 / 25 | 64 | [1](../Routes/plants-20261230-125710-Adv6Goyle/player.log) | [2](../Routes/plants-20261230-125832-Adv6Goyle/player.log) |
| Adv8Forest | 35 / 5 | 58 | [1](../Routes/plants-20261230-125710-Adv8Forest/player.log) | [2](../Routes/plants-20261230-125832-Adv8Forest/player.log) |

В тестовых слотах действует множитель 1,2. После первого укуса маршрут продолжает бой. Повторный контакт с головой возможен в течение секунды после отсечения. На Adv6Goyle после двух контактов по 36 HP и удара основания на 30 HP Гарри погиб и возродился. На Ch3Diffindo отсечённая голова не восстановилась при загрузке, у Гарри сохранились 76 HP. [Загрузка 1](../Routes/plants-20261230-125710-Ch3Diffindo-load/player.log) и [загрузка 2](../Routes/plants-20261230-125832-Ch3Diffindo-load/player.log).

Эталоны укуса для [теплицы](../../tests/TentaculaRoutes/reference/Adv4Greenhouse.png), [испытания Диффиндо](../../tests/TentaculaRoutes/reference/Ch3Diffindo.png), [Гойла](../../tests/TentaculaRoutes/reference/Adv6Goyle.png) и [леса](../../tests/TentaculaRoutes/reference/Adv8Forest.png) сохранены в Git. Локальные кадры frame0…frame20 и rest.png лежат рядом с каждым журналом.

[Первый прогон](test7.txt) и [повтор](test8.txt) дали по 4 успешных теста и 5 завершившихся с кодом 0 процессов плеера. При пороге 9 максимальная ошибка совпадения пасти составила 0,35 из 255. При возврате к покою ошибка относительно открытой пасти во всех сценах превысила 16. PowerShell при перенаправлении stderr пометил строку unittest «ok» как NativeCommandError и вернул 1. Контрольный запуск без обработки stderr в PowerShell записан [отдельно](test9.txt).

Ссылки и команды проверяются через `python tests/TentaculaRoutes/test_docs.py -v` и `python -m unittest discover -s tests/RepositoryDocs -v`.
Контрольный прогон 12:59:59 завершился с кодом 0, все 4 теста прошли за 75,012 с. Оба запуска проверки ссылок и оба запуска RepositoryDocs прошли.
