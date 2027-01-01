# Первые 10 регрессионных тестов боевой механики

## Повторная проверка 30 декабря 2026, 16:55

На Windows-сборке 16:38:26 +01:00 дважды запущена команда `python tests/CombatRoutes/run.py --only aragog buckets`. [SHA-256 плеера](combat-20261230-165515/Campaign.exe.sha256) и [игровой библиотеки](combat-20261230-165515/Assembly-CSharp.dll.sha256). Игровой код и тесты в этой проверке не менялись.

| Прогон | Арагог | Крабы |
|---|---|---|
| [A, 2/2](combat-20261230-165515/results.csv) | [100 → 70](../Routes/combat-20261230-165515-aragog/player.log), [кадр](../Routes/combat-20261230-165515-aragog/aragog-late-c.png) | [100 → 58](../Routes/combat-20261230-165515-buckets/player.log), [кадр](../Routes/combat-20261230-165515-buckets/moving-crab-after-volley-two.png) |
| [B, 2/2](combat-20261230-165538/results.csv) | [100 → 70](../Routes/combat-20261230-165538-aragog/player.log), [кадр](../Routes/combat-20261230-165538-aragog/aragog-late-c.png) | [100 → 46](../Routes/combat-20261230-165538-buckets/player.log), [кадр](../Routes/combat-20261230-165538-buckets/moving-crab-after-volley-two.png) |

Текущие [условия](../../tests/CombatRoutes/README.md) включают контрольную точку охоты и фиксированный вариант атаки. В обоих случаях подтверждён ожидаемый урон. Число дополнительных попаданий различается. Все случайные траектории и сквозное прохождение не проверялись. Переходы между фазами проверяет [отдельный набор](../EnemyRoutes/README.md).

## Диагностика 29 декабря 2026, 23:20–23:22

Плеер 22:50:55 +01:00, [SHA-256 EXE](combat-20261229-232218/Campaign.exe.sha256) и [SHA-256 DLL](combat-20261229-232218/Assembly-CSharp.dll.sha256). Повторно проверены также [100 журналов SpellRoutes](../SpellRoutes/comparison.csv), 50 пар прошли. Игровой код не менялся.

- `python tests/CombatRoutes/run.py --only aragog buckets`. Огнекраб дважды снял 12 HP. [A](../Routes/combat-20261229-232043-buckets/player.log), [кадр](../Routes/combat-20261229-232043-buckets/moving-crab-after-volley-two.png), [B](../Routes/combat-20261229-232046-buckets/player.log), [кадр](../Routes/combat-20261229-232046-buckets/moving-crab-after-volley-two.png). В [FireCrabVolley.Small](../../Unity/Assets/Scripts/Spells/FireCrabVolley.Small.cs) направление выстрела имеет случайный разброс. Предыдущие промахи остаются значимыми.
- Арагог при старте карты дважды не перешёл к плевку. [A](../Routes/combat-20261229-232043-aragog/player.log), [кадр](../Routes/combat-20261229-232043-aragog/aragog-late-c.png), [B](../Routes/combat-20261229-232046-aragog/player.log), [кадр](../Routes/combat-20261229-232046-aragog/aragog-late-c.png). [Маршрут](../../tests/CombatRoutes/aragog.input) не разрушает крепления паутины, необходимые для перехода к охоте в [AragogEncounter](../../Unity/Assets/Scripts/Spells/AragogEncounter.cs).
- В [существующий тест](../../tests/CombatRoutes/run.py) добавлен диагностический старт `python tests/CombatRoutes/run.py --only aragog --hunt`. Взята [сохранённая фаза охоты](../UiTextureEdges/20261209-223857/scenarios/Aragog/1/initial-slot-6.json), путь к карте сделан переносимым. Оба раза есть прямое попадание плевком на 30 HP. [A](../Routes/combat-20261229-232155-aragog/player.log) завершился FAIL после смерти и восстановления здоровья, [кадр](../Routes/combat-20261229-232155-aragog/aragog-late-c.png). [B](../Routes/combat-20261229-232218-aragog/player.log) завершился PASS, [кадр](../Routes/combat-20261229-232218-aragog/aragog-late-c.png). Требуется раздельная проверка попадания и выживания. Переход между фазами при обычной игре не проверялся.

## Исторический результат первых двух серий

Итог двух серий — 8/10 и 9/10. Восемь тестов прошли дважды, один нестабилен, один не прошёл ни разу. Все 20 процессов завершились с кодом 0. В дополнительной проверке по девяти успешным журналам B увеличение ожидаемого урона на единицу привело к девяти отказам.

29 декабря 2026. Запуск [набора](../../tests/CombatRoutes/README.md) на изолированной копии Windows-плеера 2026-12-29 22:50:55 +01:00 в Builds/CombatTests-225055. SHA-256 Campaign.exe — 0E1B64A3C0EBA3482F4C7B57F36CF8811997C0CE3BBED914C116CB9D4799FC7C. SHA-256 Assembly-CSharp.dll — 7F204313A6320D4F25896D9F5C71D384A8291458BAA30EB8AC4810BDFF8AAC8D. Игровые файлы не менялись. Добавлены [проверки](../../tests/CombatRoutes/run.py), [условия и источники](../../tests/CombatRoutes/cases.json), десять входов .input и материалы запусков.

~~~powershell
$env:HP2_TEST_PLAYER='Builds/CombatTests-225055/Campaign.exe'
python tests/CombatRoutes/run.py
python tests/CombatRoutes/run.py
~~~

Обе серии оценены одним и тем же итоговым кодом проверки по сохранённым журналам. В ячейках указаны последовательные показания HP. Кадры хранятся локально. Урон задан до и после применения модификатора. Цель проверки — воспроизвести механику из архивных журналов. Точность относительно оригинального HP2 и качество изображения здесь не оценивались.

| Тест | Карта | Урон | [A](combat-20261229-225245/results.csv) | [B](combat-20261229-225544/results.csv) |
|---|---|---:|---|---|
| slytherin | Adv7SlythComRoom | 3 → 3 | [PASS 97/94](../Routes/combat-20261229-225245-slytherin/player.log) [кадр](../Routes/combat-20261229-225245-slytherin/spider-after-spell.png) | [PASS 97/94](../Routes/combat-20261229-225544-slytherin/player.log) [кадр](../Routes/combat-20261229-225544-slytherin/spider-after-spell.png) |
| forest | Adv8Forest | 25 → 30 | [PASS 70/70](../Routes/combat-20261229-225245-forest/player.log) [кадр](../Routes/combat-20261229-225245-forest/spider-after-spell.png) | [PASS 70/70](../Routes/combat-20261229-225544-forest/player.log) [кадр](../Routes/combat-20261229-225544-forest/spider-after-spell.png) |
| greenhouse | Adv4Greenhouse | 15 → 18 | [PASS 100/64/64](../Routes/combat-20261229-225245-greenhouse/player.log) [кадр](../Routes/combat-20261229-225245-greenhouse/greenhouse-spider-stunned.png) | [PASS 100/64/64](../Routes/combat-20261229-225544-greenhouse/player.log) [кадр](../Routes/combat-20261229-225544-greenhouse/greenhouse-spider-stunned.png) |
| thorns | Adv4Greenhouse | 8 → 9 | [PASS 100/82](../Routes/combat-20261229-225245-thorns/player.log) [кадр](../Routes/combat-20261229-225245-thorns/plant-after-contact.png) | [PASS 100/82](../Routes/combat-20261229-225544-thorns/player.log) [кадр](../Routes/combat-20261229-225544-thorns/plant-after-contact.png) |
| goyle | Adv6Goyle | 10 → 12 | [PASS 91/43](../Routes/combat-20261229-225245-goyle/player.log) [кадр](../Routes/combat-20261229-225245-goyle/large-crab-flip.png) | [PASS 91/43](../Routes/combat-20261229-225544-goyle/player.log) [кадр](../Routes/combat-20261229-225544-goyle/large-crab-flip.png) |
| diffindo | Ch3Diffindo | 8 → 9 | [PASS 100/91](../Routes/combat-20261229-225245-diffindo/player.log) [кадр](../Routes/combat-20261229-225245-diffindo/spike-recovered.png) | [PASS 100/91](../Routes/combat-20261229-225544-diffindo/player.log) [кадр](../Routes/combat-20261229-225544-diffindo/spike-recovered.png) |
| gryffindor | Ch7Gryffindor | 5 → 6 | [PASS 100/88/76](../Routes/combat-20261229-225245-gryffindor/player.log) [кадр](../Routes/combat-20261229-225245-gryffindor/crab-after-spell.png) | [PASS 100/88/76](../Routes/combat-20261229-225544-gryffindor/player.log) [кадр](../Routes/combat-20261229-225544-gryffindor/crab-after-spell.png) |
| corridor | Adv11aCorridor | 10 → 12 | [PASS 88/64/40](../Routes/combat-20261229-225245-corridor/player.log) [кадр](../Routes/combat-20261229-225245-corridor/crab-after-spell.png) | [PASS 100/76/52](../Routes/combat-20261229-225544-corridor/player.log) [кадр](../Routes/combat-20261229-225544-corridor/crab-after-spell.png) |
| buckets | Adv3DungeonQuest | 10 → 12 | [FAIL 100/100](../Routes/combat-20261229-225245-buckets/player.log) [кадр](../Routes/combat-20261229-225245-buckets/moving-crab-after-volley-two.png) | [PASS 100/88](../Routes/combat-20261229-225544-buckets/player.log) [кадр](../Routes/combat-20261229-225544-buckets/moving-crab-after-volley-two.png) |
| aragog | Adv9Aragog | 25 → 30 | [FAIL 97/94/67/34](../Routes/combat-20261229-225245-aragog/player.log) [кадр](../Routes/combat-20261229-225245-aragog/aragog-late-c.png) | [FAIL 97/94/61/28](../Routes/combat-20261229-225544-aragog/player.log) [кадр](../Routes/combat-20261229-225544-aragog/aragog-late-c.png) |

## Дополнительные проверки

Первая диагностическая серия combat-20261229-225159 исключена из подсчёта. На постоянном пути версия сменилась с 22:38:16 на 22:50:55. В ней [Арагог](../Routes/combat-20261229-225159-aragog/player.log) превысил начальный лимит 90 секунд. В зачётных сериях лимит 150 секунд.

В подземелье в A два краба стреляли, здоровье осталось 100. В B зарегистрирован удар на 12 HP. [Отдельный повтор двух тестов](combat-20261229-225625/results.csv) снова выявил промах. При [смещении цели и увеличении ожидания](position-probes/buckets.input) в [одном запуске](../Routes/combat-position-buckets-a/player.log) прошёл только остаточный урон, [в другом](../Routes/combat-position-buckets-b/player.log) было прямое попадание. Условие нестабильно.

У Арагога в [архиве](../Routes/spellfix8-20261210-135245-aragog-muzzle-1/player.log) позиция Гарри (-85.689, -46.056, 108.471). После вступления в новых сериях она (-90.700, -46.056, 116.603). [Перенос до вступления](../Routes/combat-position-aragog-a/player.log) отменяется сценой. Отдельно проверен [перенос после вступления](after-intro/aragog.input) в [A](../Routes/combat-after-intro-aragog-a/player.log) и [B](../Routes/combat-after-intro-aragog-b/player.log).
В обеих пробах после вступления координаты совпали с архивом. Плевок не зарегистрирован, урон наносился по 3 HP. Разница в позиции сама по себе не объясняет сбой. Требуется сверить состояние боя с архивным запуском.
