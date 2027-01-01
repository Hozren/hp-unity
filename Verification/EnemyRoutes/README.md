# Враги кампании · 30 декабря 2026

Windows, 15:27:32 +01:00. [SHA-256 плеера и игровой библиотеки](enemies-20261230-152738-770184/version.json). Сборка через Hp2.Player.Editor.CampaignBuild.Windows. [Предыдущая оценка](../EnemyCoverage/README.md) относится к версии 13:57:39.

Команды и критерии описаны в [Enemy.Tests](../../tests/Enemy.Tests/README.md), [EnemyRoutes](../../tests/EnemyRoutes/README.md), [CombatRoutes](../../tests/CombatRoutes/README.md), [GnomeRoutes](../../tests/GnomeRoutes/README.md) и [TentaculaRoutes](../../tests/TentaculaRoutes/README.md). У каждой игровой серии свой профиль. В таблице приведены журналы и примеры измерений из двух запусков.

| Набор | Первый | Второй |
|---|---|---|
| NUnit, 36 проверок правил и ресурсов | [36/36](enemy1.trx) | [36/36](enemy2.trx) |
| NUnit, гномы и тентакулы | [11](gnome1.trx) + [7](plant1.trx) | [11](gnome2.trx) + [7](plant2.trx) |
| Реестр и привязки на 18 картах, позы 17 типов | [2/2](enemies-20261230-152738-770184/Adv4Greenhouse/poses.csv) | [2/2](enemies-20261230-153200-706140/Adv4Greenhouse/poses.csv) |
| Взаимодействия | [12/12](enemies-20261230-153210-496464) | [12/12](enemies-20261230-153406-895727) |
| Пикси с итоговой проверкой пикселей | [урон и оглушение](../Routes/enemies-20261230-153444-628730-pixie/player.log) | [повтор](../Routes/enemies-20261230-153504-639883-pixie/player.log) |
| Четыре боя с боссами | [4/4](enemies-20261230-152814-440234) | [4/4](enemies-20261230-153048-061050) |
| Adv1Willow → Grounds_Night | [выход](enemies-20261230-152738-763336/willow/player.log) | [выход после возрождения](enemies-20261230-152814-440234/willow/player.log) |
| Урон | [10/10](../CombatRoutes/combat-20261230-152814/results.csv) | [10/10](../CombatRoutes/combat-20261230-153246/results.csv) |
| Кадры игровой камеры | [4/4](../CombatRoutes/visible-20261230-153002/tests.json) | [4/4](../CombatRoutes/visible-20261230-153435/tests.json) |
| Гномы, включая загрузку | [сохранение A](../Routes/gnome-20261230-152911-Adv4Greenhouse-test_save-load/player.log) | [сохранение B](../Routes/gnome-20261230-153223-Adv4Greenhouse-test_save-load/player.log) |
| Тентакулы | [4/4](../Routes/plants-20261230-152911-Adv4Greenhouse/player.log) | [4/4](../Routes/plants-20261230-153033-Adv4Greenhouse/player.log) |

## Исправления и границы проверки

В первом запуске GnomeRoutes прошли 11 тестов. Во втором 10 из 11, [случайное облако спор](../Routes/gnome-20261230-153223-Adv4Greenhouse-test_harry/smaller.png) закрыло часть гнома. Ошибка RGB составила 28,50 при пределе 24. В test_harry камера приближается при начале еды. При тех же эталонах и порогах оба повтора прошли, жёлтых пикселей стало [31 → 0](../Routes/gnome-20261230-153705-Adv4Greenhouse-test_harry/player.log) и [28 → 1](../Routes/gnome-20261230-153715-Adv4Greenhouse-test_harry/player.log).

* [PixieAI](../../Unity/Assets/Scripts/Spells/PixieAI.cs) снимает временную защиту при досрочном переходе к погоне. При контакте после замаха повторно проверяются дистанция, препятствия и возможность управления Гарри. [EnemyRules](../../Unity/Assets/Scripts/Spells/EnemyRules.cs) используется при расчётах урона, атаки мечом и радиусов. Воспроизведение [прежнего сценария](../Routes/enemies-20261230-152814-415598-pixie/player.log) показало нестабильность момента выстрела. Тест мог прервать укус. Увеличена пауза, проверяются здоровье и область кадра [до](../Routes/enemies-20261230-153444-628730-pixie/before.png) и [после](../Routes/enemies-20261230-153444-628730-pixie/after.png). В другом прогоне доступны [начало](../Routes/enemies-20261230-153504-639883-pixie/before.png) и [результат](../Routes/enemies-20261230-153504-639883-pixie/after.png).
* [Броски мимо цели](enemies-20261230-152514-695217) исправлены выбором позиции в тесте. Проверяется выдача бобов и срабатывание счётчика клетки. В [проходе ивы](../../Unity/Assets/Scripts/Player/Verification/WillowRouteVerification.cs) исправлены удержание движения при подъёме и разбег [перед уступом](enemies-20261230-152232-165152/willow/player.log). Игровая физика прыжка и броска сохранена.
* [Проверка поз](../../Unity/Assets/Scripts/Player/Verification/EnemyVerification.cs) снимает деформированную сетку через BakeMesh, чтобы исключить повторное использование одного кадра Unity. На изолированных снимках часть моделей тёмная. Проверки видимости и движения не доказывают точное совпадение с оригиналом или отсутствие пересечений с полом. Нет отдельного игрового сценария укуса через стену.
* [MechanicsQA](../../Unity/Assets/Scripts/Player/Verification/MechanicsQA.cs) поддерживает подвод к актёру, выбор варианта залпа и тестовый выстрел мечом. Переходы между фазами и победы проверяются в плеере. Ручная зарядка меча, случайные траектории всех атак и непрерывное прохождение всей кампании остаются вне проверки. PNG хранятся локально.

Проверка инструкций выполняется через [RepositoryDocs](../../tests/RepositoryDocs/README.md). Журналы [первого](instructions1.txt) и [второго](instructions2.txt) запуска. [Хеши файлов](hashes.txt).
