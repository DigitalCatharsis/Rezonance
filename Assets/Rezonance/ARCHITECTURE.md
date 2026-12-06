# RESONANCE — VN-движок v2: архитектура

Универсальный движок: ему безразлично, тот ли это сюжет, другая часть или вообще другая игра.
Весь контент приходит из двух JSON-файлов ScenarioConverter; движок их только читает.

## 0. Контракт поставки контента

Автор готовит MD-сюжет → прогоняет через ScenarioConverter → получает два файла:

- `<Scenario>.json` — сценарий (schema v1.1.0, узлы `content[]`: heading, text, dialogue, menu,
  choice, return, transition, flag_set, condition, frame_cue, sound_cue, audio_command, gameplay,
  director_note);
- `<Scenario>_RESOURCE_REGISTRY.json` — реестр ресурсов (`frame`, `sound`, `portrait`,
  `gameplay_integration`): `resource_id → путь` относительно `Resources/Rezonance/scenario/`.

Оба кладутся в `Assets/Rezonance/Resources/Rezonance/scenario/`. Движок работает только по JSON,
MD в рантайме не читается. Разрешение ресурсов — строго по реестру, никакой магии по именам.

## 1. Модули (namespace `Resonance.Scenario`)

| Файл | Роль |
|---|---|
| `JsonValue.cs` | Минималистичный JSON-парсер без зависимостей |
| `ScenarioProgram.cs` | Компилированная программа: список `Stmt` (Kind, Level, Speaker, тексты, ID ресурсов) |
| `ScenarioBootstrap.cs` | Точка входа в сцене: загружает JSON+реестр, собирает программу, создаёт VnView, стартовый главный меню |
| `VnRuntime.cs` | VM: счётчик `Pc`, флаги, стек меню, история, `RestartTo`/`ExportState`/`ImportState` |
| `ScenarioResources.cs` | Резолвер реестра: `Resources.Load` + `Sprite.Create`-фолбэк для Texture2D-плейсхолдеров |
| `VnView.cs` | Постановка: фон, портрет, озвучка, печатный текст, HUD, гейт модалок, F1 dev-mode |
| `VnUi.cs` | Модальные экраны: MainMenu, Pause, SaveLoad, Settings, Backlog, Glossary, Help (стек) |
| `ScenarioSaves.cs` | Автосейв (slot −1) + 12 ручних слотов, JSON в `persistentDataPath/Rezonance/saves`, атомарная запись |
| `ScenarioSettings.cs` | Настройки + `T(ru, en)` локализация интерфейса; `persistentDataPath/Rezonance/settings.json` |

Editor: `Editor/ScenarioImporter.cs` (меню Rezonance/Scenario — импорт двух JSON, установка
импортов), `Editor/DemoSceneBuilder.cs` (сборка сцены + TMP-шрифт).

## 2. Правила показа игроку

- Названия сцен (`##`/`###`) — структурные, карточкой не показываются; только act-заголовок (`#`)
  даёт титульную карточку.
- После выбора — никакого эхо-карточки выбора; сразу следующий текст.
- `frame_cue`/`sound_cue` с описанием = обычная строка текста в чате + смена фона/звука
  одновременно; отдельно не подсвечиваются.
- `director_note` игроку не показывается никогда.
- Реплики голосов без портрета (ГОЛОС…, ТЕРМИНАЛ) не занимают сцену портретом.

## 3. Управление

Клик/пробел/Enter — дальше (и скип печати); 1…9 — выбор; Esc — меню/пауза; F5/F9 — quick
save/load; F1 — dev-mode (debug-строка состояния). Кнопки HUD: Меню, Сохранить, Бэклог, Настройки.

## 4. Сохранения

Автосейв на каждом заголовке + 12 ручних слотов + «Продолжить» (самый свежий). Состояние —
полный снимок VM: `pc`, флаги, использованные выборы, стек меню, история. Envelope с превью
(последняя строка), act и timestamp.

## 5. Языки

Интерфейс: RU + EN (переключатель в Настройках, мгновенный пересбор HUD и экранов).
Тексты сюжетов — как в JSON; мультиязычный сценарий — отдельная задача конвертера.

## 6. Геймплей-узлы

`gameplay`-узел сценария (`режим: бой | приключение`) теперь реальный переход, а не заглушка.
Узел входит (`GameplayEnter`, поле `id` = GP-ключ) и выходит (`GameplayExit`, несёт
`принять_флаги`); между ними движок режима живёт своим жизнью.

| режим | мост | UI | возврат |
|---|---|---|---|
| `бой` | `Runtime/Combat/CombatSession.cs`: собирает одноразовый хост `ExpeditionRuntime` (синтетический конфиг `GPB_<GP>`), боевой сценарий берётся из `60_combats.json` через `system_map` (`lib.ResolveSystem`) + `62_battles.json` (`FullCombatBridge`) | `Runtime/Combat/BattleViewController.cs` — самостоятельный оверлей `NovelBattle` над новеллой | `FinishAndReturn()` пишет whitelist-флаги (`передать/принять_флаги` + `return_flags` конфига), снимает `GPB_` из библиотеки, удаляет сайдкар, гасит оверлей; `VnView.OnNovelBattleFinished` → `CompleteGameplay()` |
| `приключение` | `ExpeditionSession.StartFromNovel` (тот же путь, что и GP-узлы экспедиции) | `ExpeditionView`/`ExpeditionCanvas` | экспедиция сама вызывает возврат в узел-выход GP |

Правила интеграции:

- Неизвестная `система` или отсутствующая конфигурация — бой НЕ запускается: `VnView` показывает
  красный модал с `CombatSession.LastError` и логирует ошибку ДО входа в режим (не молчит).
- Префлайт на `Bind`: `CombatSession.ValidateProgram` прогоняет все GP-узлы сценария и пишет
  `[RESONANCE][ГЕЙМПЛЕЙ] …` по каждой дыре (нет системы, нет боевого сценария, возврат не в novel).
- Persistность боя посередине: сайдкар `persistentDataPath/Rezonance/saves/novel_battle.json`
  (id GP, конфиг, rf-мапа, take-флаги, полный `ExportState` хоста). Пишется при старте, на каждом
  `Rebuild` оверлея и в автосейвы новеллы; грузится из меню «Продолжить», только если новелла
  стоит ровно на том же `GameplayEnter`. Завершение боя удаляет файл.
- Общий `BattleCore` один на все режимы; на бой — только конфигурация (`BattleScenarioDef` в
  `62_battles.json`), движков на бой нет. Хост-экспедиция бою нужна лишь для переносимого состояния
  (партия, инвентарь, лог) и не видна в списках экспедиций.
- Оффсайд-генератора, найденный живым Play-режимом: собственный `ExpRng` (`ExpeditionRng.cs:26-29`,
  SplitMix64) объявляет `Next(minInclusive, maxInclusive)` — **обе границы включаются** (это не
  `System.Random`, у которого верхняя граница исключается). На двухузловом роуте (синтетические бои
  используют `SizeMin=SizeMax=1`) ветвление маршрута брало `at = rng.Next(1, Math.Max(2, count-1))`
  и при `count=2` попадало в `nodes[2]` → `ArgumentOutOfRangeException`. Исправлено в
  `ExpeditionGenerator.cs` (§8 генерации), тесты NOVEL-COMBAT/EXP/COMBAT зелёны после фикса.

## 7. Платформа

Unity 6000.6.0f1, uGUI + TMP, только новый Input System, базовое разрешение 1920×1080.
PC в приоритете; сохранения и настройки — файловые JSON, совместимые с мобильными путями.
