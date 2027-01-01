# PotterAsGoyle ResetLevel • 30.12.2026

## Обнаружение Гарри и посты • 17:59:20

[Windows-плеер](watch-windows.log) собран через Hp2.Player.Editor.CampaignBuild.Windows в Builds/Windows/Campaign.exe. Метка 2026-12-30 17:59:20 +01:00 записана в Campaign_Data/build-time.txt. Открытая игра блокировала изменение времени файла exe. [Версии A](../EnemyRoutes/enemies-20261230-175933-573568/version.json) и [B](../EnemyRoutes/enemies-20261230-180041-810110/version.json) имеют одинаковые SHA-256. Campaign.exe — 0e1b64a3c0eba3482f4c7b57f36cf8811997c0ce3bbed914c116cb9d4799fc7c, Assembly-CSharp.dll — ec2fb79057b73df990ac12b6d01090422ab42ee2a82fe10bfdc1128bacfb8c48.

В hgame.u проверены HChar.Tick, CanSeeHarry, SaySomethingFirstTime, NotifyOthersOfHarry, followHarry и Bump. У HChar дальность обзора 512 единиц, оповещения 600, порог скалярного произведения −0,7. В [PawnWatch](../../Unity/Assets/Scripts/Dialogue/PawnWatch.cs) видимость проверяется по двум лучам к краям внутренней половины цилиндра. Данные поступают из ActorProperties и PlacedModelDefaults. При контакте PawnBumpLines сохраняет прежнюю тревожную реплику и отправляет CallSnape. CutsceneDirector и CutsceneLeadActor запускают патрули при загрузке и после ResetLevel. Учитываются PauseTime, PauseAnim, bUseLookDir и Rotation.

На [17:31:47](../Routes/enemies-20261230-175505-443662-watch/player.log) Гарри оставался на месте, [тест упал](watch-before.log) из-за отсутствия обнаружения. На [промежуточной версии](watch-build.log) погоня прошла, а прежний тест ожидал один маршрут. Он обнаружил пять, включая четыре ожидающих на постах. Теперь проверяются все пять и отдельно единственное активное движение.

Запуск из hp2_campaign — `dotnet test tests/ResetLevel.Tests` ([A](watch-nunit-A.log), [B](watch-nunit-B.log), по 16 PASS), `python tests/EnemyRoutes/test_reset_level.py -v` и `python tests/ResetLevel.Tests/test_docs.py -v`.

В каждом прогоне прошли 3 из 3 сценариев. GOldMaleSly1 заметил Гарри с 5,66 м и 5,68 м соответственно, GMaleSly5 услышал предупреждение с 12,16 м. После контакта в каждом случае 12060SnapeCaughtYou стартовал и завершился ровно один раз. Гойл не вызвал тревогу. На пяти маршрутах восстановились четыре поста и один обход.

| Сценарий | Прогон A | Прогон B |
|---|---|---|
| GState140, Гарри, без отправки триггера тестом | [журнал](../Routes/enemies-20261230-175933-573568-watch/player.log) · [кадр](../Routes/enemies-20261230-175933-573568-watch/watch.png) | [журнал](../Routes/enemies-20261230-180041-810110-watch/player.log) · [кадр](../Routes/enemies-20261230-180041-810110-watch/watch.png) |
| GState140, та же позиция, облик Гойла | [журнал](../Routes/enemies-20261230-175933-573568-disguise/player.log) · [кадр](../Routes/enemies-20261230-175933-573568-disguise/disguised.png) | [журнал](../Routes/enemies-20261230-180041-810110-disguise/player.log) · [кадр](../Routes/enemies-20261230-180041-810110-disguise/disguised.png) |
| GState130, прямой CallSnape | [журнал](../Routes/enemies-20261230-175933-573568-snape/player.log) · [кадр](../Routes/enemies-20261230-175933-573568-snape/returned.png) | [журнал](../Routes/enemies-20261230-180041-810110-snape/player.log) · [кадр](../Routes/enemies-20261230-180041-810110-snape/returned.png) |

Критерии проверки постов в сохранениях — направление с допуском 0,1°, активное ожидание и циклическая анимация. На точках 44 и 45 ожидается ReachHigh с паузой 20 с, на 47 и 52 — Idle с паузой 100 с. Тест измеряет остаток паузы через несколько секунд. Кадры остаются локально.

Ограничения. Сравнение с оригиналом выполнено по байткоду. Тест помещает игрока в коридор через tp. Поиск после потери видимости упрощён до движения к последней известной позиции и возврата к маршруту через четыре секунды. Сохранение в середине погони и полный цикл случайного поиска не проверялись.

## Историческая проверка команды • 17:20:10

В Adv7SlythComRoom команда выполняется после переноса Гарри к HarryBackToGoyleLoc2 и до CutEnd. В исходном hgame.u функция harry.CutCommand_ResetLevel обходит Characters, вызывает RestartPatrol при SavedFirstNavP != None и отправляет CutCue. HPawn.RestartPatrol вызывает SetLocation2 с SavedFirstNavP.Location, снимает bPlayRunAnim и вызывает FollowPatrolPoints. Проверка по байткоду, без запуска исходной игры. SHA-256 пакета совпадает с hp2_orig/System/hgame.u — 415d678e2ae7af8e763aab3253e45381313a8f94382353b1517146346881f594.

В порте WorldCharacterModels и CutActorRegistry запоминают начальные точки загруженных персонажей в состоянии patrol. Это приближение к записи SavedFirstNavP в patrol.startup. CutsceneDirector вызывает CutsceneLeadActor, который переносит каждого на точку с привязкой к полу и запускает WalkTo через PatrolRoute. Переходы в patrol из других состояний, паузы и поворот на постах, обнаружение игрока и естественный вызов Снейпа этим тестом не покрыты.

## Проверки

[Команды и зависимости](../../tests/ResetLevel.Tests/README.md). Дважды выполнен dotnet test tests/ResetLevel.Tests, 11 из 11 в [первом](nunit1.log) и [втором](nunit2.log) запуске. Во время разработки теста исправлены ошибочные смещения операндов.

В [старой сборке 16:38:26](../Routes/enemies-20261230-171738-149539-snape/player.log) сцена завершилась с подтверждением команды, тест упал на пустом списке патрулей. [Сборка Unity](build.log) через Hp2.Player.Editor.CampaignBuild.Windows дала [промежуточный прогон 17:19:28](../Routes/enemies-20261230-171950-486307-snape/player.log) с ускорением. До приёмки общий плеер был пересобран.

Финальные запуски python tests/EnemyRoutes/test_reset_level.py -v на Builds/Windows/Campaign.exe от 2026-12-30 17:20:10 +01:00, отдельные слоты GState130, trigger CallSnape через MechanicsQA, обычная скорость. [Хеши A](../EnemyRoutes/enemies-20261230-172037-579102/version.json) и [хеши B](../EnemyRoutes/enemies-20261230-172128-188689/version.json) совпали. SHA-256 Campaign.exe 0e1b64a3c0eba3482f4c7b57f36cf8811997c0ce3bbed914c116cb9d4799fc7c, Assembly-CSharp.dll dcbb20e398a4bb136dc65eb682d49d2a58b58cf5cf9cdf466606c05075934c5f.

| Прогон | Завершение SnapeCaughtYou | Результат | Локальные кадры |
|---|---|---|---|
| [A](../Routes/enemies-20261230-172037-579102-snape/player.log) | кадр 1074 | PASS | [возврат](../Routes/enemies-20261230-172037-579102-snape/returned.png), [через 2 с](../Routes/enemies-20261230-172037-579102-snape/walking.png) |
| [B](../Routes/enemies-20261230-172128-188689-snape/player.log) | кадр 1077 | PASS | [возврат](../Routes/enemies-20261230-172128-188689-snape/returned.png), [через 2 с](../Routes/enemies-20261230-172128-188689-snape/walking.png) |

В обоих прогонах проверены координаты XZ с допуском 1 см. GFemSly9, GMaleSly1, GFemSly14 и GMaleSly5 достигли одиночных точек 47, 52, 44 и 45. GOldMaleSly1 вернулся на точку 0 и продолжил движение. Сохранение содержит его активное движение и маршрут 0 → 1 → 46 → 3 → 4 → 5 → 6. Состояние осталось GState130. Кадры служат для просмотра, результат определяют координаты, события движения и сохранение.
