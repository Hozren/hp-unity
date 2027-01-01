# Гарри V10 в кампании · Windows 2026-12-31 00:21:20 +01:00

Запуск из Builds/Windows через HarryStudio.cmd включает свет, тени, переотражение, лучи и отражения уровня 3 на сеанс. Campaign.exe читает графику из обычных настроек. [Исходники и команды сборки](../../Art/HarryStudio/README.md) · [Команды тестов](../../tests/HarryStudio/README.md) · [Сборка](v3/build.log) · [SHA-256 EXE, DLL и ресурсов](../LightingTrial/light-1231-002520/build.txt).

Игровое представление V10 — 40 708 вершин, 72 684 треугольника, 143 кости. [Экспорт](../../Art/HarryStudio/export_game.py) сохраняет веса и группы материалов. [Загрузка](../../Unity/Assets/Scripts/Models/HarryStudio.cs) и [привязка](../../Unity/Assets/Scripts/Models/StudioBuffer.cs) используют скелет HPModels.u. CharacterModel и PlayableHarryVisual сохраняют исходные движения и крепление палочки. Hp2MeshLighting и HallGeometry используют матовость ткани, глянец кожи и металла. Линзы прозрачные с угловым бликом. PlayerSettings принимает --studio-lighting. Параметр -classicHarry сохраняет исходный облик.

| Проверка | Прогон 1 | Прогон 2 |
| --- | --- | --- |
| NUnit, веса и индексы | [2/2](v3/nunit1.log) | [2/2](v3/nunit2.log) |
| Grounds_hub, подъём и положение капюшона | [PASS](../Routes/studio-20261231-002239-866020-walk/player.log) | [PASS](../Routes/studio-20261231-002255-992413-walk/player.log) |
| Entryhall_hub, тень на полу у огня, камина и свечей | [PASS](../LightingTrial/light-1231-002129/shadows.txt) | [PASS](../LightingTrial/light-1231-002312/shadows.txt) |
| Entryhall_hub, свет и отдельный проход отражений | [PASS](../LightingTrial/light-1231-002507/metrics.txt) | [PASS](../LightingTrial/light-1231-002520/metrics.txt) |

Кадры остаются локальными. Рядом с журналами двора лежат idle.png, climb.png, rise.png и landed.png. В [папке последнего запуска](../LightingTrial/light-1231-002520/light-1231-002520-studio/player.log) находятся portrait.png, north.png и southReflection.png. Диагностика отражений сравнивает область кадра с Гарри и без него. Не проверялись отдельные зеркала, все сцены, смена облика и быстродействие на других видеокартах. В позе подъёма у бедра местами видна ткань брюк. Физика мантии и переключение капюшона в игру не добавлены.

## Предыдущие проверки

[Первая сборка](v1/build.log) выявила пересечение рукавов при подъёме. [Вторая](v2/build.log) скрывает вязку под рукавами, опускает капюшон. [Первый замер света](../LightingTrial/light-1231-002226/metrics.txt) не прошёл из-за движения героя в кат-сцене. [Повтор](../LightingTrial/light-1231-002404/runner.txt) остановился на совпадении имени профиля, ещё один запуск в ту же секунду не создал каталог. Исправлены исходное состояние и уникальность профиля. [Проверка](../LightingTrial/light-1231-002427/metrics.txt) и [повтор](../LightingTrial/light-1231-002440/metrics.txt) прошли перед добавлением портретного кадра.
