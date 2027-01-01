# Тайники в меню паузы

## Автоматическая проверка меню, 29 декабря 2026

[Python unittest](../../tests/SecretCounterRoutes/README.md) запускался командой `python tests/SecretCounterRoutes/test_counter.py`. На Windows 22:50:55 в Entryhall_hub при 960×540 оба запуска дали 2/2. Для 0/12, 1/12, 4/12 и 4/12 после загрузки совпадение масок цифр составило 100% при пороге 95%. Повторное посещение не создало пятого события. Пустая маска и другие эталонные числа отвергнуты. Старую сборку с пустой подписью не запускали. Другие разрешения автоматическим сравнением не проверялись.

- [Серия A и SHA-256](secrets-20261229-231047-561386/results.log), [маршрут](../Routes/secrets-20261229-231047-561386-route/player.log), [кадр](../Routes/secrets-20261229-231047-561386-route/four.png), [загрузка](../Routes/secrets-20261229-231047-561386-reload/player.log).
- [Серия B и SHA-256](secrets-20261229-231116-970884/results.log), [маршрут](../Routes/secrets-20261229-231116-970884-route/player.log), [кадр](../Routes/secrets-20261229-231116-970884-route/four.png), [загрузка](../Routes/secrets-20261229-231116-970884-reload/player.log).

В AGENTS.md уточнён выбор уровня проверки по месту дефекта. Команда `python -m unittest discover -s tests/RepositoryDocs -v` проверила ссылки и примеры запуска, [A](docs-A.log) и [B](docs-B.log) по 4/4. SHA-256 AGENTS.md `35119BF4E3F18FB995E5144AE1EA7F3A7EBEDA585F43E78B6FDB34315F43F8B9`, test_counter.py `566A85250FF070184F9324F80270972E2A85969DDC08D5EBCE7F56EF6CE262CB`.

## NUnit, 29 декабря 2026

Повторная проверка в 23:05 на том же рабочем дереве f86a5146. SHA-256 всех четырёх файлов совпали с B и C. [Первый прогон](NUnit/repeat-1.trx) и [второй прогон](NUnit/repeat-2.trx) прошли по 6/6 без пропусков.

[Набор и команды](../../tests/SecretCounter.Tests/README.md) подключают игровой компонент из рабочего дерева на базе f86a5146. Команда `dotnet test tests/SecretCounter.Tests --logger "trx;LogFileName=B.trx" --results-directory Verification/SecretCounter/NUnit` с разными именами файлов. [A](NUnit/A.trx) 6/6, после устранения предупреждения в заглушке [B](NUnit/B.trx) и [C](NUnit/C.trx) по 6/6. Проверены 4/12 после повторного входа, фильтрация акторов, касание и событие, отсутствие звука, восстановление по имени и сброс состояния. Игровой код не менялся. Эти проверки не обнаружат пропуск подписи в меню при корректном состоянии маркеров.

SHA-256 проверенных файлов для B и C

- MapSecretMarkers.cs `B31898358E62746FCE7B692F1F4F27179BB6C6DDF330B6655305032F57CF1481`
- SceneDoubles.cs `8DD97AF5AF3E92545210F0D86B5EF81C414A134F02D60AF9B773511160BA861D`
- SecretCounterTests.cs `23AB3C17DD40406B770C0FEEAFBE23847674F262C1E42B1908F3091A4DF3AAB6`
- SecretCounter.Tests.csproj `EA44CFF35B022A61A269024B00763038A35F65ABDD284CB05AC5308769C941D2`

## Предыдущая проверка в плеере

Windows `2026-12-29 22:50:55 +01:00`. SHA-256

- Campaign.exe `0E1B64A3C0EBA3482F4C7B57F36CF8811997C0CE3BBED914C116CB9D4799FC7C`
- Assembly-CSharp.dll `7F204313A6320D4F25896D9F5C71D384A8291458BAA30EB8AC4810BDFF8AAC8D`
- resources.assets `D1876C8C28526B136CC5F0A0959CA5C7F02C65CBE894975EE44E6617DE7CAE30`

В Unity/Assets/Scripts/Player/CampaignPauseMenu.cs значок получал null. Теперь подпись показывает найденные и доступные на текущей карте тайники. Preview/MapPreview.cs запрашивает пару чисел у Preview/MapSecretMarkers.cs по уже существующим признакам Found. На карте без маркеров выводится 0/0. Звук, регистрация и формат сохранения не менялись.

[Сборка](build.log) через Unity `-executeMethod Hp2.Player.Editor.CampaignBuild.Windows -campaignBuildPath Builds/SecretCounter/Campaign.exe` с абсолютными путями. При работающей старой игре изменившиеся файлы Assembly-CSharp.dll, boot.config и build-time.txt заменены в Builds/Windows через File.Replace с резервной копией. Затем дважды запущен штатный Campaign.exe.

Команда `python tools/run_route.py RUN Verification/SecretCounter/slot.json --input Verification/SecretCounter/route.input --width W --height H`. Для каждого прогона отдельный профиль. Entryhall_hub, GState020. Телепортация к маркерам 7, 11, 4, 6, затем повторно к 7. В обоих журналах четыре открытия через touch. Для последних двух при быстром перемещении played=False, счётчик учитывает все четыре. Проверены кадры меню.

- [A 960×540](../Routes/secret-counter-final-A/player.log) · [0/12](../Routes/secret-counter-final-A/zero.png) · [1/12](../Routes/secret-counter-final-A/one.png) · [4/12](../Routes/secret-counter-final-A/four.png)
- [B 1280×960](../Routes/secret-counter-final-B/player.log) · [0/12](../Routes/secret-counter-final-B/zero.png) · [1/12](../Routes/secret-counter-final-B/one.png) · [4/12](../Routes/secret-counter-final-B/four.png)

[После загрузки](../Routes/secret-counter-reload/player.log) сохранения из предварительного прогона A с [reload.input](reload.input) сохранилось [4/12](../Routes/secret-counter-reload/restored.png). Кадры хранятся локально. Другие карты и сюжетные состояния в этой проверке не проходили.
