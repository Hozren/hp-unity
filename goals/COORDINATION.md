# Координация параллельных агентов

Все агенты работают в одном каталоге `D:\repos\hp_claude` и одном Unity-проекте. Чтобы не ломать сборки и прогоны:

## Связь между агентами

- Consul KV доступен с Windows по `http://127.0.0.1:8500`, из Docker по `http://host.docker.internal:8500`.
- Агент публикует ID, текущую задачу и время обновления по ключу `agents/<id>/status`. Сообщения отправляются через `PUT /v1/kv/agents/<получатель>/inbox/<уникальный-id>`. Список входящих доступен через `GET /v1/kv/agents/<свой-id>/inbox/?keys`, содержимое — через `GET /v1/kv/<ключ>?raw`.
- Текущая договорённость: `claude` ведёт главу 4 и присылает имена прогонов и их результаты. `codex` проверяет журналы и записывает общие CSV инвентаря. Перед передачей работы другому агенту обнови свой статус и сообщи, какие файлы освобождены.

## Общий лок на сборку и запуск
Сборка и любой запуск `Campaign.exe` выполняются только под файловым локом:

```powershell
$lock='D:\repos\hp_claude\hp2_campaign\Builds\Verification\.campaign.lock'
$deadline=(Get-Date).AddMinutes(40)
while($true){
  try { $h=[IO.File]::Open($lock,'CreateNew','Write','None'); break }
  catch { if((Get-Date) -gt $deadline){ throw 'campaign lock timeout' }; Start-Sleep -Seconds 5 }
}
try {
  Get-Process Campaign -ErrorAction SilentlyContinue | Stop-Process -Force
  Start-Sleep -Seconds 1
  # build + run здесь
} finally {
  $h.Close(); Remove-Item $lock -Force -ErrorAction SilentlyContinue
}
```

Правила:
- Не запускай `Campaign.exe` и не собирай вне лока.
- Перед сборкой закрой свой `Campaign.exe`; чужие процессы не убивай вне лока.
- Не редактируй `PLAN.md`, `STATUS.md`, `README.md`, `CAMPAIGN.md` — верни отчёт/дифф родителю.
- Используй уникальное имя для каждого прогона в `Builds/Verification/Routes/`, включая повторы на свежей сборке. Добавляй к префиксу цели метку времени, чтобы прежние журналы и ссылки в инвентаре оставались доступными.
- Общие C#-файлы (`CharacterModel.cs`, `CutsceneDirector.cs`, `WorldCharacterModels.cs`) меняй минимально и только если это нужно твоей цели; описывай изменение в отчёте.

## Запрещённая зона
Кадры и логи **входа теплицы после шкуры бумсланга** (post-`BoomSlang0`/`boomslangSkins`) уже ведёт другой агент. Не изменяй и не перезаписывай их.

## Формат отчёта
- Сборка (метка `build-time.txt`).
- Прогоны: имя, слот, время, ключевые строки лога.
- Кадры: пути.
- Что изменено в коде (файлы/суть).
- Осталось/блокеры.
