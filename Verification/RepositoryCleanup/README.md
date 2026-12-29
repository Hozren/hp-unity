# Очистка `Verification` от промежуточных файлов прогонов

Дата: 2026-12-29. База: `c214d713` (main).

## Что удалено

- **6572 JSON-снимка сохранений** в `Verification/Routes` — автосохранения
  `campaign-slot-*.json`, `initial-slot-*.json`, `start-slot.json`,
  `result-*-slot.json` (в основном `campaign-slot-6.json` и
  `initial-slot-6.json`). Эти файлы записывает/копирует `tools/run_route.py`
  для каждого прогона; они дублируют исходный слот и не нужны как отчётность.
- **12 каталогов `bin/` и `obj/`** (167 файлов) сборок аудит-утилит в
  `Verification`: `ChestAndCauldronTextures/DumpTextures`,
  `ChestAndCauldronTextures/UvDump`, `LumosFixturesAudit`,
  `StairObjectsAudit`, `StairsTraversal/geomprobe`, `UvSeamAudit`. Это
  воспроизводимые build-выходы .NET; исходники оставлены.

Итого удалено **6739 файлов, ~1243,9 МБ**. Размер `Verification` уменьшился с
**1686,7 МБ / 33350 файлов** до **442,8 МБ / 26611 файлов**.

## Что оставлено и почему

- Журналы `player.log`, `exit.txt`, `build.txt`, `route.input`, метаданные,
  отчёты и кадры/видео — это доказательная база прогонов.
- **23 JSON-слота**, на которые ссылаются README, goals или скрипты
  (например, `candy-final-short-A/campaign-slot-6.json`,
  `codex-stage4-current-sponge-lesson-control-1796706675/campaign-slot-6.json`,
  `aa-final-entryhall-a/initial-slot-6.json`). Они найдены сканированием
  текстовых документов и сохранены; остальные слоты под `Routes` удалены.
- Слоты вне `Verification/Routes` (например,
  `Verification/SaveHealthPaths/physical-save/1/start-slot.json`) не
  затрагивались.

## Защита от повторного раздувания

В `.gitignore` добавлены
`/Verification/Routes/**/campaign-slot-*.json`,
`/Verification/Routes/**/initial-slot-*.json`,
`/Verification/Routes/**/start-slot.json`,
`/Verification/Routes/**/result-*-slot.json`,
`/Verification/**/bin/`, `/Verification/**/obj/`.
`tools/run_route.py` по-прежнему пишет слоты локально (они нужны для
продолжения прогонов), но новые снимки больше не попадут в git. Уже
отслеживаемые исключения остаются в индексе.

## Ограничения

- Удаление не переписывает историю git: старые blob-объекты остаются в
  `.git` и при клоне истории. Для реального уменьшения репозитория нужна
  отдельная операция `git filter-repo`/force-push, она не выполнялась.
- Код игры и сборки не менялись; проверка игры не требовалась.
