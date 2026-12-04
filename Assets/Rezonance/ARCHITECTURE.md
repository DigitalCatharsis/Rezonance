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

`gameplay` — заглушка-модалка с описанием режима и кнопкой возврата; интеграция мини-игр будет
по `gameplay_integration` из реестра (Геймлпей.md — отдельный трек).

## 7. Платформа

Unity 6000.6.0f1, uGUI + TMP, только новый Input System, базовое разрешение 1920×1080.
PC в приоритете; сохранения и настройки — файловые JSON, совместимые с мобильными путями.
