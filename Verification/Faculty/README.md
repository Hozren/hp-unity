# Комната преподавателей и взрослых

## V15 · 31 декабря 2026, 17:14:16 +01:00

В Builds/SchoolV15 выполнены проверки всех 11 взрослых, включая обе модели Дамблдора. Для корневой GameData прошли room-20261231-171434 и room-20261231-171640. Без внешних HD-пакетов прошли room-20261231-171444 и room-20261231-171650. В каждом случае проверены ходьба, лицо, волосы, обувь и кисти. Средняя яркость двух контрольных участков Снейпа около 65 и 78. Оба встроенных атласа 1024 × 1024 сохранились. В Blender дважды проверены геометрия 22 кистей, веса, толщина подкладок, пряди и UV бород. В Verification/CastV15 смотри локальные журналы final-rig, final-catalog, final-eyes, final-room и final-base с номерами 1 и 2.

| Файл | SHA-256 |
| --- | --- |
| Campaign.exe | 0e1b64a3c0eba3482f4c7b57f36cf8811997c0ce3bbed914c116cb9d4799fc7c |
| Assembly-CSharp.dll | 12863176ddd8c37520b9446c0290eb6cb711e4fe54e98a64b0766eb06adcd985 |
| resources.assets | 679ad1af652dcf48f87c3296b7db616e88f858ad40e30479da78f2135bf08fc7 |

Волосы и бороды следуют исходным костям. На приближении у Флитвика различимы отдельные короткие пряди под подбородком. Внешность Снейпа оставлена из ранее принятой версии проекта, его лицо отличается от модели 2002 года.

## Очки · 2026-12-31 03:00:46 +01:00

[Генератор](../../Art/eyewear.py) заменяет текстурные плоскости на объёмные оправы со стеклом. В [Faculty](../../Art/Faculty/Faculty.blend) три модели, в [Students](../../Art/Students/Students.blend) восемь, у Гарри V14 (архив) одна. Модели без очков оставлены без них. У HarryIsGoyle сохранена анимация сползающих очков. Проверены кадры анимации в галерее, всю цепочку сюжетных сцен не проходили.

[Сборка](../HarryGame/faculty51/build.log) · [SHA-256](room-20261231-030047/version.json). Campaign.exe `0e1b64a3c0eba3482f4c7b57f36cf8811997c0ce3bbed914c116cb9d4799fc7c`, Assembly-CSharp.dll `c4a9eadc1940b3dc6baa7e168626f471ed9a3749f29ddb97f2a1a7c5b34513ee`, resources.assets `abf61d768a9134f3cebdaf0c32ece7b45d99778e8294fadd10b9391975f31d40`.

Дважды пройдены test_eyewear.py, test_rigs.py, test_sources.py в Blender, dotnet test для Students и HarryStudio, проверки плеера test_room.py, test_player.py, test_game.py и test_finish.py.

- [Очки](eyes51.log) · [взрослые](rigs51.log) · [ученики](srig51.log) · [NUnit](buffers51.log) · [Гарри](harrytest51.log) · [комната](room-20261231-030047/player.log) · [портреты](room-20261231-030047/hair.png) · [галерея](../Students/cast-20261231-030110/player.log) · [Миртл](../Students/cast-20261231-030110/MoaningMyrtle-0.png) · [кампания](game51.log) · [зал](hall51.log) · [крупный план](../LightingTrial/light-1231-030111/light-1231-030111-studio/optics.png)
- [Очки](eyes52.log) · [взрослые](rigs52.log) · [ученики](srig52.log) · [NUnit](buffers52.log) · [Гарри](harrytest52.log) · [комната](room-20261231-030059/player.log) · [портреты](room-20261231-030059/hair.png) · [галерея](../Students/cast-20261231-030128/player.log) · [Миртл](../Students/cast-20261231-030128/MoaningMyrtle-0.png) · [кампания](game52.log) · [зал](hall52.log) · [крупный план](../LightingTrial/light-1231-030146/light-1231-030146-studio/optics.png)

## Сапоги и туфли · 2026-12-31 02:53:01 +01:00

[Сборка Windows](../HarryGame/faculty45/build.log) · [версия и SHA-256](room-20261231-025303/version.json). Assembly-CSharp.dll `9cd18cbda441d7cb03d5549c42bf910e553b74a1476bf3cd083f97ffdc984a54`, resources.assets `11147ad832f433a28c9ff6247c54f4b3d8b42ad7a2f8aed5bf0fc28c8de6b9f7`. Campaign.exe без изменений.

[Генератор](../../Art/Faculty/shoes.py) и [сцена](../../Art/Faculty/Faculty.blend) обновлены. Филч и оба Дамблдора носят высокие сапоги. Макгонагалл, Помфри и Стебль носят лодочки с отдельным каблуком. Длинная мантия Дамблдора скрывает голенища. Выбери персонажа и нажми K для осмотра обуви без одежды, F для обычного ракурса. В промежуточной версии обнаружена растянутая строчка. В [финальном экспорте](blender17.log) перенесена на мысок.

Дважды пройдены test_rigs.py, dotnet test tests/Students и test_room.py.

- [Blender](rigs45.log) · [NUnit](buffers45.log) · [плеер](room-20261231-025303/player.log) · [с одеждой](room-20261231-025303/footwear.png) · [отдельно](room-20261231-025303/sole.png)
- [Blender](rigs46.log) · [NUnit](buffers46.log) · [плеер](room-20261231-025314/player.log) · [с одеждой](room-20261231-025314/footwear.png) · [отдельно](room-20261231-025314/sole.png)

## Волосы · 2026-12-31 02:38:27 +01:00

В [Faculty.blend](../../Art/Faculty/Faculty.blend) у 11 взрослых есть отдельные объекты волос с весами. [Генератор](../../Art/Faculty/hair.py) задаёт форму прядей, [SnapeHair.cs](../../Unity/Assets/Scripts/Models/SnapeHair.cs) дополнительно создаёт длинные локоны в игре. В комнате клавиша P приближает голову. У Хагрида вблизи виден переход к исходной текстуре. Отдельной симуляции нет.

Гарри V13 (архив) хранит проекцию прядей на исходную текстуру. При [сохранении](harry40.log) результат экспорта V12 сравнивается с игровым ресурсом побайтно. После сохранения дважды запущен [экспортёр](../../Art/HarryStudio/export_game.py) в режиме --verify-hair-source на V13, [первый запуск](harry41.log) и [повтор](harry42.log). В игре по-прежнему используется название формата V12.

[Сборка](../HarryGame/faculty38/build.log) · [версия](room-20261231-023828/version.json). SHA-256 Campaign.exe `0e1b64a3c0eba3482f4c7b57f36cf8811997c0ce3bbed914c116cb9d4799fc7c`, Assembly-CSharp.dll `d9a095e28b7393cd52e7ad20306b672791a84f73c41c0a8863e151bb0a9621a2`, resources.assets `ac12ae9801cf3e14fc05727f7f691fbe49d80cedb77e7547354f6f7f5785d00c`.

Два прогона test_rigs.py, dotnet test tests/Students и tests/HarryStudio, test_room.py, test_game.py, test_finish.py на финальной версии.

- [Blender](rigs38.log) · [буферы](buffers38.log) · [Гарри](harrytest38.log) · [комната](room-20261231-023828/player.log) · [лица](room-20261231-023828/hair.png) · [затылки](room-20261231-023828/nape.png) · [кампания](game38.log) · [вестибюль](hall38.log) · [крупный план](../LightingTrial/light-1231-023848/light-1231-023848-studio/crown.png)
- [Blender](rigs39.log) · [буферы](buffers39.log) · [Гарри](harrytest39.log) · [комната](room-20261231-023838/player.log) · [лица](room-20261231-023838/hair.png) · [затылки](room-20261231-023838/nape.png) · [кампания](game39.log) · [вестибюль](hall39.log) · [крупный план](../LightingTrial/light-1231-023914/light-1231-023914-studio/crown.png)

## Windows · 2026-12-31 02:25:38 +01:00

Повторная [сборка](../HarryGame/faculty30/build.log) через Hp2.Player.Editor.CampaignBuild.Windows без изменения исходников. [SHA-256](room-20261231-022540/version.json) исполняемого файла, сборки C# и игровых ресурсов совпали с версией 02:21:04. По два успешных запуска `python tests/Faculty/test_room.py` и `python tests/HarryStudio/test_game.py`. Проверены 11 моделей и участок Grounds_hub на изолированном профиле. Полную кампанию не проходили.

- [Комната](room-20261231-022540/player.log) · [кисти](room-20261231-022540/hands.png) · [кампания](game30.log) · [подъём](../Routes/studio-20261231-022544-802480-walk/climb-review.png)
- [Комната](room-20261231-022548/player.log) · [кисти](room-20261231-022548/hands.png) · [кампания](game31.log) · [подъём](../Routes/studio-20261231-022601-550892-walk/climb-review.png)

## Единая сетка кисти · 2026-12-31 02:21:04 +01:00

Все 22 кисти пересобраны. Сравнение крупным планом у Снейпа [до](room-20261231-021534/ProfSnape-handR.png) и [после](room-20261231-022105/ProfSnape-handR.png). Сохранены общие кости у части пальцев. При скрещённых руках у Люциуса контур у манжеты остаётся угловатым.

[Экспорт](blender10.log) · [Windows](../HarryGame/faculty26/build.log) · [Blender](rigs26.log) и [повтор](rigs27.log) · [NUnit](buffers26.log) и [повтор](buffers27.log). Суммы exe и dll совпадают с версией 02:15:33. Для resources.assets SHA-256 равна `5d030df85dee88310192e461f1c4a6622a79077889e6c4886c6f7a0ec24621f1`.

- С HD · [журнал](room-20261231-022105/player.log) · [версия](room-20261231-022105/version.json) · [кисти](room-20261231-022105/hands.png)
- С HD · [журнал](room-20261231-022113/player.log) · [версия](room-20261231-022113/version.json) · [кисти](room-20261231-022113/hands.png)
- Без HD · [журнал](room-20261231-022122/player.log) · [версия](room-20261231-022122/version.json) · [кисти](room-20261231-022122/hands.png)
- Без HD · [журнал](room-20261231-022129/player.log) · [версия](room-20261231-022129/version.json) · [кисти](room-20261231-022129/hands.png)

## Кисти и цвет Снейпа · 2026-12-31 02:15:33 +01:00

Обновлены 22 кисти у 11 моделей, включая оба варианта Дамблдора. Пять отдельных пальцев на руке используют доступные кости старого скелета. В некоторых жестах пальцы движутся вместе. У Люциуса при скрещённых руках вблизи виден угловатый переход к манжете.

В Blender и ресурсы игры встроены прежние атласы Снейпа. Проверены контрольные суммы исходников, цвет лица и рук в комнате с HD и без внешних HD-пакетов. В промежуточном [запуске Blender](blender5.log) исправлена ошибка генератора. После подгонки манжет выполнены [экспорт](blender8.log), [сборка Windows](../HarryGame/faculty18/build.log), [проверка Blender](rigs18.log) и [повтор](rigs19.log), [NUnit](buffers18.log) и [повтор](buffers19.log).

Campaign.exe `0e1b64a3c0eba3482f4c7b57f36cf8811997c0ce3bbed914c116cb9d4799fc7c`

Assembly-CSharp.dll `0559472a1316be0750509af8968111b2ec4d5d8270d8ffbedaa27a326bec529d`

resources.assets `64c52f4f0123e87f500e17133d51513d253ebe017b09fd9e6b60857074be7427`

- С HD · [журнал](room-20261231-021534/player.log) · [версия](room-20261231-021534/version.json) · [комната](room-20261231-021534/room.png) · [кисти](room-20261231-021534/hands.png) · [Снейп](room-20261231-021534/ProfSnape.png) · [ходьба](room-20261231-021534/ProfSnape-1.png)
- С HD · [журнал](room-20261231-021543/player.log) · [версия](room-20261231-021543/version.json) · [комната](room-20261231-021543/room.png) · [кисти](room-20261231-021543/hands.png) · [Снейп](room-20261231-021543/ProfSnape.png) · [ходьба](room-20261231-021543/ProfSnape-1.png)
- Без HD · [журнал](room-20261231-021552/player.log) · [версия](room-20261231-021552/version.json) · [комната](room-20261231-021552/room.png) · [кисти](room-20261231-021552/hands.png) · [Снейп](room-20261231-021552/ProfSnape.png) · [ходьба](room-20261231-021552/ProfSnape-1.png)
- Без HD · [журнал](room-20261231-021559/player.log) · [версия](room-20261231-021559/version.json) · [комната](room-20261231-021559/room.png) · [кисти](room-20261231-021559/hands.png) · [Снейп](room-20261231-021559/ProfSnape.png) · [ходьба](room-20261231-021559/ProfSnape-1.png)

## Предыдущая версия · 02:01:54

В версии 02:01:54 при автоматическом выборе Builds/Windows/GameData отсутствовали HD-пакеты Снейпа. Проверка корневой GameData подтвердила сохранность его лица и кистей. [Первый кадр](room-20261231-020800/ProfSnape.png) · [повтор](room-20261231-020807/ProfSnape.png).

[Windows](../HarryGame/faculty3/build.log) от 2026-12-31 02:01:54 +01:00. Запуск через Builds/Windows/FacultyRoom.cmd. [Исходники, сборка и управление](../../Art/Faculty/README.md) · [тесты](../../tests/Faculty/README.md).

На общем плане десять персонажей. Во время индивидуального осмотра доступна также вторая версия Дамблдора. У каждой модели отдельная верхняя одежда с подкладкой. У трёх женщин туфли с ремешком, у остальных ботинки на шнуровке. Зазор измерен между соответствующими вершинами оболочки и подкладки в исходной позе, 4–8 мм с округлением. Увеличение текстур в Unity выполняется бикубической фильтрацией с локальным повышением резкости, в том числе с 256 до 1024 пикселей. Исходные текстуры в Blender сохранены в оригинальном разрешении. Сглаживание и фильтрация сохраняют стилизацию оригинала.

| Проверка | Первый запуск | Повтор |
|---|---|---|
| Blender, слои, зазор и обувь | [журнал](rigs6.log) | [журнал](rigs7.log) |
| NUnit, буферы и привязки | [журнал](buffers6.log) | [журнал](buffers7.log) |
| Все 11 моделей, разрешения и ходьба | [журнал](room-20261231-020205/player.log) · [комната](room-20261231-020205/room.png) | [журнал](room-20261231-020211/player.log) · [комната](room-20261231-020211/room.png) |
| Вид с двух сторон | [спереди](room-20261231-020205/cast.png) · [сзади](room-20261231-020205/cast-back.png) | [спереди](room-20261231-020211/cast.png) · [сзади](room-20261231-020211/cast-back.png) |
| Крупный план обуви | [кадры](room-20261231-020205/footwear.png) | [кадры](room-20261231-020211/footwear.png) |
| Проверка учеников | [журнал](cast3.log) | [журнал](cast4.log) |
| Grounds_hub, передвижение | [журнал](game3.log) · [кадр](../Routes/studio-20261231-020245-415409-walk/idle.png) | [журнал](game4.log) · [кадр](../Routes/studio-20261231-020424-383517-walk/idle.png) |
| Entryhall_hub, освещение и отражения | [журнал](finish3.log) · [кадр](../LightingTrial/light-1231-020302/light-1231-020302-studio/drape.png) | [журнал](finish4.log) · [кадр](../LightingTrial/light-1231-020440/light-1231-020440-studio/drape.png) |
| Тени и настройки | [журнал](shadows3.log) | [журнал](shadows4.log) |

Кадры хранятся локально. В [первой проверке](room0.log) подиум закрывал модель при повороте камеры. Позиция одиночного осмотра перенесена вперёд. После [первой обработки](room-20261231-015843/ProfLockhart.png) удалены дубли полигонов, создававшие треугольники на подкладке. После [примерки обуви](room-20261231-020010/ProfSprout-shoes.png) исправлены пересечения старой обуви с гольфами и посадка шнуровки. [Итоговый кадр](room-20261231-020211/ProfSprout-shoes.png).

Комната использует загрузчик игровых моделей и собственное освещение. Проверена ходьба в двух фазах. Проверка не охватывает каждую кат-сцену и все возможные позы. Длинные мантии частично закрывают туфли. Изменения одежды следуют скелету без физической симуляции.

SHA-256 совпадают в [первом](room-20261231-020205/version.json) и [втором](room-20261231-020211/version.json) прогонах.

- Campaign.exe `0e1b64a3c0eba3482f4c7b57f36cf8811997c0ce3bbed914c116cb9d4799fc7c`
- Assembly-CSharp.dll `14dc8eabb3f57c9d61f8076c0d7f2b49c1662adbf127d09be2c4c6129965e6d5`
- resources.assets `3df48d1e4abfccaedfcfc6d1056d4309439f54de476669cd053044d6a9fa05b1`

