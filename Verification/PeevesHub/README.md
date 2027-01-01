# Голос Пивза на Большой лестнице

При загрузке Grandstaircase_hub актор Peeves1 сразу начинает AnnoyanceTaunt. [Журнал оригинала](original-observations.log) подтверждает запуск актора, но не громкость. В порте DialoguePlayback запускал смех через общий двумерный источник. В [PeevesEncounter.cs](../../Unity/Assets/Scripts/Spells/PeevesEncounter.cs) смех и реакция на попадание теперь звучат на самом Пивзе. Для режима Annoyance, включая появление из сундука, голос и броски затихают до нуля на 700 единицах Unreal (17,78 м). Радиус выбран по голосу боевого Пивза. Сам бой не менялся.

Windows 2026-12-31 03:28:25 +01:00. [SHA-256 первого прогона](../EnemyRoutes/enemies-20261231-032841-406426/version.json) и [второго](../EnemyRoutes/enemies-20261231-032903-837622/version.json) совпадают.

Запуск [теста](../../tests/EnemyRoutes/test_bosses.py) из корня проекта через `python tests/EnemyRoutes/test_bosses.py Bosses.test_peeves_hub_voice -v`. Слот GState100, прямой вход с пропуском вступления и отдельный запуск с переносом к Пивзу.

| Прогон | Вход | Рядом |
|---|---|---|
| 1 PASS | [Журнал](../Routes/enemies-20261231-032841-406426-peeves-entry/player.log) · [Кадр](../Routes/enemies-20261231-032841-406426-peeves-entry/taunt.png) | [Журнал](../Routes/enemies-20261231-032841-406426-peeves-near/player.log) · [Кадр](../Routes/enemies-20261231-032841-406426-peeves-near/taunt.png) |
| 2 PASS | [Журнал](../Routes/enemies-20261231-032903-837622-peeves-entry/player.log) · [Кадр](../Routes/enemies-20261231-032903-837622-peeves-entry/taunt.png) | [Журнал](../Routes/enemies-20261231-032903-837622-peeves-near/player.log) · [Кадр](../Routes/enemies-20261231-032903-837622-peeves-near/taunt.png) |

У входа расстояние 112,534 м, вблизи менее 4,445 м. Проверены воспроизведение клипа, привязка к актору, пространственный режим, линейное затухание и радиусы. Записи итогового микса нет. Старый плеер не выводил параметры источника, до исправления тест не запускался. Сундук и реакция на попадание отдельно не проверялись. Кадры хранятся локально.
