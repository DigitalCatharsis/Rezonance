# RESONANCE — режим ПРИКЛЮЧЕНИЕ (Expedition): архитектура и контент-контракт

Режим приключения живёт рядом с новеллой и переиспользует её системы: персонажи, флаги, инвентарь-подобные
предметы, сохранения — свои словари, но общий формат и мосты. Движок данных не содержит: весь контент из JSON.

## 0. Контракт поставки контента

Девять файлов в `Assets/Rezonance/Resources/Rezonance/expedition/`, корень каждого —
`{ "version": 1, "<коллекция>": [...] }`:

| Файл | Коллекции | Текущее наполнение (Ферма) |
|---|---|---|
| `00_core.json` | regions, statuses, characters, balance, rhythms | 1 регион, 8 статусов, 3 персонажа |
| `10_items.json` | items, loot_tables | 23 предмета (включая дальнобойный `ITEM_FLAREGUN`), 4 таблицы лута |
| `20_objects.json` | objects | 15 интерактивных объектов |
| `30_rooms.json` | rooms | 13 комнат |
| `40_events.json` | events | 39 событий (16 категорий-шаблонов: story, timed, social, discovery, loot, hazard, technical, stealth, route, medical, dilemma, random, ambience, encounter, outcome, system) |
| `50_enemies_encounters.json` | enemies, encounters | 4 врага, 6 встреч |
| `60_combats.json` | combats, system_map | 6 боёв + карта систем |
| `62_battles.json` | statuses, abilities, ai_archetypes, battle_scenarios | 2 статуса, 5 способностей, 6 ИИ-архетипов, 9 боевых сценариев (6 авторских + 3 шаблона для боевок из встреч) |
| `70_quests.json` | quests | 4 квеста |
| `80_expeditions.json` | expeditions | 2 экспедиции (фикс. маршрут GP003 + генерируемая) |

Категории событий — данные, не классы: универсальный шаблон `EventDef` (проверки навыков, исходы,
выборы `Choices`, награды/флаги) покрывает все категории спецификации. При переносе контента из
`RESONANCE_EXPEDITION_SYSTEM_FINAL.md` новые события добавляются строками в `40_events.json`.

Библиотека грузится `ExpeditionLibrary.LoadFromResources()`; ошибки ссылочной целостности
(`ValidateReferences`) накапливаются в `LoadErrors` и показываются в окне валидации, игра не падает.

## 1. Модули (namespace `Resonance.Expedition`, `Runtime/Expedition/`)

| Файл | Роль |
|---|---|
| `ExpeditionDefs.cs` | Схемы данных: RoomDef, ItemDef, EventDef/EventChoice, EncounterDef, EnemyDef, CombatDef, QuestDef, ExpeditionConfig, StatusDef |
| `ExpeditionModel.cs` | Рантайм-инстансы (ExpNode, RunState): всё сериализуемо в сейв, инстанс — данные, не код |
| `ExpeditionJson.cs` / `ExpeditionSerialization.cs` | Парсер и состояние экспедиции (экспорт/импорт JSON) |
| `ExpeditionRng.cs` | Детерминированный PRNG от seed |
| `ExpeditionGenerator.cs` | Генерация маршрута из ExpeditionConfig (seed → граф узлов) |
| `ExpeditionRuntime.cs` | Ядро: Stage-машина (Map/Room/Event/Encounter/Combat/Completed/Failed), `TryMove`, `BestAt(stat)`, `ChooseEventOption`/`ChooseEncounterOption`, `SearchRoom`, время, журнал, `NovelReturnFlags`, `ResultSummaryRu` |
| `ExpeditionCombat.cs` | Компактный бой: юниты, HP, оружие, статусы/ранения, `PlayerAttack`, исход victory/defeat/retreat |
| `ExpeditionSaves.cs` | Слоты `exp_autosave.json` / `exp_slot_N.json` в `persistentDataPath/Rezonance/saves`, атомарная запись |
| `ExpeditionSession.cs` | Фасад меню/новеллы: `TryResolveNovelHook`, `StartFromMenu`, `Resume`, `Autosave`, `FinishToNovel` |
| `ExpeditionView.cs` | UI 100% процедурный (как VnView). Специка 07.12 §3: карта — главный экран (единый UI перемещения, рёбра с шевронами направления), комната — отдельное оконное состояние («Осмотреть» по прибытии / клик по текущему узлу, «Выйти из комнаты» → карта), fade-переход между узлами, модалки события/встречи перекрывают верхнюю панель и блокируют навигацию до развязки, предвыбор объекта убран, кнопка «УЙТИ» снята (завершение только на финальном узле) |

Палитра и Canvas совпадают с новеллой; sortingOrder 60; шрифт TMP общий
(`Resources/Rezonance/fonts/ScenarioArial SDF`). Фоновые арты: `Resources.Load<Sprite>("Rezonance/expedition/art/<KEY>")`
с фолбэком Texture2D→`Sprite.Create`; сейчас там 12 плейсхолдеров `EXPBG_FARM_*` (ключ = имя файла, реальный арт
подставляется заменой PNG без правки кода).

## 2. Интеграция с новеллой

- Первый выход — реальный сюжетный хук GP003 (`Stmt` с GameMode/GameSystem резолвится
  `ExpeditionSession.TryResolveNovelHook` в конфиг экспедиции); дальше — постоянный вход из главного меню
  и доска контрактов (`70_quests.json`).
- Флаги новеллы передаются в рантайм (4-й аргумент конструктора), результаты возвращаются структурой
  `NovelReturnFlags` и на экране «итоги» применяются к новелле; бой не обязателен ни в одной ветке.
- Сохранения режимов раздельны по слотам, но в одной папке; рестарт сцены не нужен.

## 3. Редакторы сценариста (меню `Rezonance/Expedition Editors`)

Восемь JSON-редакторов (Items/Objects/Rooms/Events/Encounters/Combats/Quests/Expeditions): строки с номерами,
поиск по id, кнопки Сохранить/Откатить/Проверить; сохранение блокируется при синтаксической ошибке JSON.
«Валидация контента» — загрузка библиотеки, счётчики коллекций, список LoadErrors с кнопками перехода в редактор.

## 4. Полноценный режим COMBAT (namespace `Resonance.Combat`, `Runtime/Combat/`)

| Файл | Роль |
|---|---|
| `BattleDefs.cs` | Схемы `62_battles.json`: CellDef, SpawnDef (id/x/y/archetype/weapon), WeaponRule, StatusDef, AbilityDef, AiArchetypeDef, BattleScenarioDef (win=rout/survive/hold, `tiebreak: attrition`, objective_zone, round_limit, weapon_rules, reinforcements, on_victory/defeat/retreat/stalemate) |
| `BattleCore.cs` | Боёвка: Chebyshev-сетка, инициатива d6+ловкость, AP-активации, перемещение/принудительный огонь, LOS и укрытия, попадания и урон по данным оружия, статусы, способности, пополнения, исход; `AutoPlayParty` (жадный) и `SmartPlayParty` (эталонная стратегия для балансировки); полный посимвольно-детерминированный экспорт/импорт боя (RNG, очередь, эффекты) |
| `CombatIntegration.cs` | `FullCombatBridge` —registered как `ExpeditionRuntimeStatics.Bridge`: любая боевая заявка (встреча, CombatDef, новелл-бой) собирается в общий `BattleState` на той же модели персонажей и инвентаря; сценарий берётся из данных (`battle_scenario` → `combat_defaults[environment]`); возврат через `ExpeditionRuntime.CombatFinished` |

Все параметры боя (сетки, AP, оружия, ИИ, условий победы, тибрейка) — в `62_battles.json` / `10_items.json` /
`50_enemies_encounters.json`; в коде нет ни одного зашитого боевого значения. Мини-бой остался только как
фолбэк, когда полноценный бой собрать не из чего (нет живых участников).

## 5. Тесты (меню `Rezonance/Verify/Expedition Tests`)

Два харнеста без play-mode (движок — чистый C# по данным Resources). Формат вывода:
`EXPTEST PASS/FAIL <name>` / `COMBATTEST PASS/FAIL <name>` + сводки `*_SUMMARY`.

- `Editor/ExpeditionTestHarness.cs` — **27 кейсов** (загрузка, негативный валидатор, детерминизм 50/200/1000 seed,
  прохождение до `result=full`, время, сейвы/миграция/.bak, новелл-хук, фасад, carry-over мета-состояния,
  направленные маршруты §3.2 (обратные рёбра только авторские; блок/анблок дороги дейстуют на обе половины LinkId),
  состояния объектов, one-shot взаимодействия, цифры карточек предметов §2.1, экипировка §2.2–2.3 (перемещение
  предмета, сохранность слота и рюкзака через save/load), состязательные проверки, триггеры, тревога/погоня).
- `Editor/CombatTestHarness.cs` — **21 кейс** (данные боёв, детерминизм 100 seed, LOS/фланг/укрытия,
  AP и принудительный огонь, общая модель персонажей, сейв/лоад посреди боя с точным реплеем,
  различие ИИ-архетипов (brute/skirmisher/support/coward), отход успех/провал, hold-зона/опасности/пополнения,
  предметы через общий инвентарь, способности/кулдауны, roundtrip через мост, бой внутри экспедиции-сейва,
  цепочка VN→EXP→COMBAT→EXP→VN, DOM-roundtrip всех JSON, масс-баланс 9 сценариев × 2 стратегии × 150 seed).

Текущий прогон (07.12.2026, после спеки 07.12): **EXPTEST pass=27 fail=0, COMBATTEST pass=19 fail=0,
NOVEL-COMBAT pass=7 fail=0, VERIFY PASS=30 FAIL=0**; таблица баланса —
`G:\LOCAL_LLM\Sandbox\combat_balance.csv` (все 9 сценариев в коридоре: агрессивная стратегия ≥4 % побед,
пассивная ≤30 %, незавершённых боёв 0).

## 6. Ограничения

- Регион один (Ферма); генератор поддерживает новые конфигами, но баланс настроен на неё.
- Арт — плейсхолдеры по ключам; композиция UI рассчитана на 1792×1024 фоны.
- Баланс COMBAT машинный (SmartPlayParty как «сильный игрок»); живыми длинными прохождениями не нащупан.
- Play-mode UI боя (CombatView) собран процедурно и покрывается тестом через движок; поштучные клики
  мышью по всем кнопкам в этом прогоне не проверялись.
