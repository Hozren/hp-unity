# Встроенные сцены и вступление, 30.12.2026

Дополнение от 18:09:18. Старый критерий пропускал персонажей с отключённой опорой. [Рон у спальни и проверка всех мгновенных FlyTo](Contact.md).

**227 из 228 записей завершились в обеих сериях.** Из них 211 выбираются как встроенные, ещё 16 имеют приоритетный внешний сценарий. Одна резервная версия у Ивы зависла в обоих запусках. Полный набор сохраняет FAIL. Обычный запуск освобождения Рона по RonFree прошёл дважды.

Проверен Windows-плеер Builds/Windows/Campaign.exe, сборка 2026-12-30 17:31:47 +01:00. SHA-256 плеера `0E1B64A3C0EBA3482F4C7B57F36CF8811997C0CE3BBED914C116CB9D4799FC7C`, Assembly-CSharp.dll `A086A2AD5D27DF1BE5DBB41B3C70BBCEEA6F1DD68E8A7DA7CE56B1B8D6790035`. Сборка через Hp2.Player.Editor.CampaignBuild.Windows. [Тесты и команды](../../tests/SceneRoutes/README.md) · [NUnit](../../tests/Scene.Tests/README.md).

| Проверка | Серия A | Серия B |
|---|---|---|
| Старт и завершение | [227/228](scenes-261230-173152/coverage.csv) | [227/228](scenes-261230-173512/coverage.csv) |
| Сравнение с картой, координаты и поворот | [995 объектов](scenes-261230-173152/objects.csv) | [995 объектов](scenes-261230-173512/objects.csv) |
| Два PNG на каждую запись | [228 пар](scenes-261230-173152/frames.csv) | [228 пар](scenes-261230-173512/frames.csv) |
| Отрицательные замеры NPCHEADING | [0 из 11 742](scenes-261230-173152/review.txt) | [0 из 11 339](scenes-261230-173512/review.txt) |
| Начало PrivetDr | [журнал](scenes-261230-173152/scenes-261230-173152-opening/player.log) · [окно](scenes-261230-173152/scenes-261230-173152-opening/street2.png) | [журнал](scenes-261230-173554/scenes-261230-173554-opening/player.log) · [окно](scenes-261230-173554/scenes-261230-173554-opening/street2.png) |
| Рон после переноса, GState010 | [журнал](scenes-261230-173512/scenes-261230-173512-return/player.log) · [кадр](scenes-261230-173512/scenes-261230-173512-return/ron-speaking.png) | [журнал](scenes-261230-173554/scenes-261230-173554-return/player.log) · [кадр](scenes-261230-173554/scenes-261230-173554-return/ron-speaking.png) |
| RonFree, 00050WhompFree.int | [журнал](scenes-261230-173631/scenes-261230-173631-willow/player.log) · [освобождение](scenes-261230-173631/scenes-261230-173631-willow/release.png) · [машина](scenes-261230-173631/scenes-261230-173631-willow/car.png) | [журнал](scenes-261230-173554/scenes-261230-173554-willow/player.log) · [освобождение](scenes-261230-173554/scenes-261230-173554-willow/release.png) · [машина](scenes-261230-173554/scenes-261230-173554-willow/car.png) |

Оба прогона `python tests/MotionRoutes/test_motion.py -v` прошли 6/6 ([A](../Motion/motion-20261230-174018-530404/), [B](../Motion/motion-20261230-174048-263813/)). NUnit Scene.Tests 2/2, Motion.Tests 4/4, тест манифеста 2/2.

## Как воспроизвести

Для обзора A переменная HP2_SCENE_BATCH равна scenes-261230-173152, HP2_SCENE_RECHECK равна scenes-261230-173631,scenes-261230-173734. Для B соответственно scenes-261230-173512 и scenes-261230-173554,scenes-261230-173754. Затем выполнить `python tests/SceneRoutes/test_review.py -v`. В CSV путь к журналу или кадру отсчитывается от каталога CSV. Повторные маршруты перезапускают всю соответствующую группу на той же сборке. Изначально переходы затемняли кадры следующих сцен. Их перенесли в конец группы. В Grounds_Night для завершения сопровождения Рона нужна следующая сцена входа. В Grounds_hub и Adv4Greenhouse Гарри теперь стартует около события. Принудительный старт с другого конца карты вёл через препятствия и давал зазор над провалом.

## Изменения и результаты

- [WorldCharacterModels](../../Unity/Assets/Scripts/Models/WorldCharacterModels.cs) исключает Hagrid0 только в PrivetDr. Рон остаётся связан со сценарием и скрыт до телепорта. [До исправления](scenes-261230-171918/scenes-261230-171918-opening/house.png) · [после](scenes-261230-173512/scenes-261230-173512-opening/house.png). Дополнительный ракурс изолирует модели на чёрном фоне. Проверка также требует непустых кадров игровой камеры.
- [CharacterModel](../../Unity/Assets/Scripts/Models/CharacterModel.cs) проверяет возможность приземления при начальной установке ходящих NPC. [CutsceneDirector](../../Unity/Assets/Scripts/Cutscenes/CutsceneDirector.cs) сбрасывает старую поправку при захвате Гарри. В Ch7Gryffindor исчез зазор 0,85–0,87 м. [CutsceneWalking](../../Unity/Assets/Scripts/Cutscenes/CutsceneWalking.cs) учитывает локальную опору и направление после столкновения. В двух сериях не выявлено устойчивого зависания по критерию теста. В A был один отрицательный замер Гарри в резервной Adv11aCorridor.CutScene1, в B он не повторился.
- [CutsceneScript](../../Unity/Assets/Scripts/Cutscenes/CutsceneScript.cs) распознаёт release sorting hat. Adv12Chamber.CutScene5 теперь завершается. [CutsceneActorPaths](../../Unity/Assets/Scripts/Cutscenes/CutsceneActorPaths.cs) учитывает Fixed. При отсутствии и звука, и субтитров сценарий выдаёт предупреждение и продолжает работу. В Ch3Diffindo.CutScene7 пропущена PC_Spr_Chal3Diff_11. В резервных потоках отсутствуют PC_Ron_WhompTut1_08, PC_Ron_WhompTut1_09 и точка LPoint01. Содержимое пропусков не восстанавливалось.
- [MapPreview](../../Unity/Assets/Scripts/Preview/MapPreview.cs) удерживает карту только при --verify-embedded-only. В обычном режиме сохраняется выбор внешнего файла. [Журнал A](scenes-261230-173152/scenes-261230-173152-Adv1Willow-GState000-CutScene0/player.log) и [журнал B](scenes-261230-173512/scenes-261230-173512-Adv1Willow-GState000-CutScene0/player.log) показывают остановку старой версии на строке 19. EndCarPoint отсутствует среди имён и проверенных меток. Действующий сценарий использует LastCarSplinePoint и сплайн. Подставлять в старый сценарий другую траекторию без подтверждения не стали.

## Границы проверки

Прямой запуск на 800×450 с ускорением проверяет выполнение потоков порта. Прохождение маршрутов, точное совпадение мизансцен с оригиналом и все промежуточные позы не подтверждены. В Adv11bSecrets.CutScene9 после finish неподвижного игрока вернуло к началу при погоне. Последующий игровой участок не проверен. Проекция NPC измеряется при наземном движении. Для Гарри и персонажей из реестра есть дополнительная выборка по перемещению между кадрами. Скриптовые полёты, отсутствие найденной опоры и намеренный поворот на месте не доказывают ошибку. Тест объектов сверяет выборку видимых моделей по координатам корня и горизонтальному углу без наклона. Контраст не доказывает правильную композицию. В 134 и 133 парах изменение изображения мало, в том числе у мгновенных служебных команд. PNG остаются локально.
