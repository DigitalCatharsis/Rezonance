# РЕЗОНАНС — режим ПРИКЛЮЧЕНИЕ (Expedition): README функционала

Дата актуальности: 08.12.2026. Режим добавлен поверх новеллы и полностью играбелен: вход из сюжета
(GP003) и из главного меню, полный цикл «контракт → экспедиция → события → полноценный COMBAT на сетке →
итоги → возврат флагов в новеллу». Последний прогон harnesses: **EXPEDITION 42/42, COMBAT 19/19,
NOVEL→COMBAT→NOVEL 7/7**. Через Unity MCP в Play Mode подтверждены вход, карта, окно прибытия,
переход «Осмотреть» в комнату, room controls и переключение обратно на карту; после чистого запуска
Console не содержит ошибок или предупреждений.

Архитектурная справка (модули, контракты) — `Assets/Rezonance/EXPEDITION.md`. Этот файл — про
функционал: чем играть, что где лежит, как добавлять контент.

---

## 1. Как попасть в режим

1. **Сюжетный вход (первый раз).** В Акте I есть хук **GP003**: узел новеллы с авторской пометкой
   режима помечен как «приключение». `VnView` перехватывает его через
   `ExpeditionSession.TryResolveNovelHook` и открывает реальную экспедицию вместо заглушки.
2. **Постоянный вход.** Главное меню новеллы → кнопка **«ЭКСПЕДИЦИИ»** (активна, если первая
   экспедиция уже пройдена/открыта или есть несохранённые партии). Открывается страница контрактов:
   список доступных экспедиций из `80_expeditions.json` + активные сохранённые партии с кнопкой
   «продолжить».
3. **Продолжить.** В экране загрузочных слотов новеллы показываются и сейвы экспедиций
   (`exp_autosave.json`, `exp_slot_N.json`); «Продолжить» в главном меню подхватывает автосейв
   партии и возвращает в тот же экран, на котором всё бросили.

В билд-сцене ничего включать не нужно: весь контент лежит в `Resources`, UI строится кодом.

## 2. Что умеет режим (список функционала)

**Ядро цикла.** Каждая партия — граф узлов (маршрут через регион), генерируемый из конфига
экспедиции детерминированным PRNG от seed: один seed = одна и та же экспедиция. Типы узлов:
`LOCATION` (комната), `EVENT`, `ENCOUNTER`, `STORY_NODE`; узлы бывают обязательные (фиксированный
сценарный костяк, у GP003-партии он весь фиксированный) и опциональные (ветки по желанию).

**Экраны (все процедурные, в общей палитре новеллы, sortingOrder 60):**

| Экран | Что даёт |
|---|---|
| Комната | фон региона, список интерактивных объектов комнаты, кнопки взаимодействия, переходы, статус-бар (время, danger, шум, тревога) |
| Карта | узлы маршрута с прогрессом (min/max_progress), текущая позиция, переходы, открытые/скрытые узлы |
| Событие | модалка текста события + выборы (`Choices`); выборы показывают цену по времени, скрытые проверки, неактивные — с причиной |
| Встреча | overlay встречи: противники/NPC, варианты (`fight / talk / intimidate / deceive / sneak / pay / flee / inspect / special`), бой — опция, никогда не обязательная |
| Бой | компактный пошаговый мини-бой: юниты сторон, HP, инициатива, атаки/навыки/предметы/статусы, ранения, раунд-лимит, исходы victory / defeat / retreat (+objective) |
| Инвентарь | предметы по категориям, использование (лечение, оружие/броня как экипировка через эффекты), вес/стеки |
| Группа | персонажи партии: статы, HP, статусы/ранения, скиллы |
| Журнал | активные/выполненные квесты, найденные улики (clues), записи журнала, цели |
| Итоги | финальный экран: успех/провал, `ResultSummaryRu`, лут, применённые `NovelReturnFlags`, кнопка возврата в новеллу (проверена живьём) |

**Системы.** Время партии и бюджет (`time_budget`, тайм-лимит проваливает партию — тест
`time_limit_fails_run`); шум/тревога (агро врагов, decay из balance); статусы buff/debuff с
длительностью и модификаторами статов; раны (wound, порог из `wound_threshold_pct`); проверки
навыков (`d(1..5)+stat+модификаторы` против difficulty, частичный успех, критпровал, скрытые
сложности, повторные попытки за время); лут-таблицы; флаги мира и «отложенные» эффекты
(DelayedEffect); квесты primary/secondary/hidden; эвакуация по запросу.

**Проверочные навыки (stat):** `наблюдательность, сила, ловкость, техника, воля, контакт`
(дефолт проверки — наблюдательность).

## 3. Интеграция с новеллой

- Флаги новеллы читаются партией на старте (4-й аргумент `ExpeditionRuntime`), события могут быть
  условными по ним (`Conditions`).
- Результаты возвращаются структурой `NovelReturnFlags` (эффект `novel_flag`) и применяются к
  `VnRuntime` на экране итогов — новелла узнаёт, что вы нашли/сделали/с кем говорили.
- Ни один бой не блокирует прохождение: у каждой встречи есть небоевые дороги; у проигранного боя —
  поражение партии с отдельным финалом, а не тупик.
- Изменения на стороне новеллы (этот круг работ): `VnView.cs` (+22 строки — перехват хука),
  `VnUi.cs` (+57 — кнопка «ЭКСПЕДИЦИИ», страница контрактов, слоты), `VnRuntime.cs` (+12 — флаг
  обратной записи от внешних режимов).

## 4. Где что лежит (все добавленные файлы)

```
Assets/Rezonance/Runtime/Expedition/        код движка, namespace Resonance.Expedition (11 файлов)
    ExpeditionDefs.cs        схемы данных + Effect/CheckDef/Conditions
    ExpeditionModel.cs       рантайм-инстансы (ExpNode, RunState) — всё сериализуемо
    ExpeditionRuntime.cs     Stage-машина и вся логика хода
    ExpeditionGenerator.cs   seed → маршрут
    ExpeditionRng.cs         детерминированный PRNG
    ExpeditionCombat.cs      мини-бои (фолбэк, когда полноценный бой собрать не из чего)
    ExpeditionJson.cs        парсер JSON без зависимостей
    ExpeditionSerialization.cs  экспорт/импорт состояния партии
    ExpeditionSaves.cs       слоты экспедиций
    ExpeditionSession.cs     фасад: хук/меню/контракты/возврат
    ExpeditionView.cs        UI (экраны из §2)

Assets/Rezonance/Resources/Rezonance/expedition/   контент (10 JSON, §5; 62_battles.json — бои)
Assets/Resources/Rezonance/expedition/art/         12 фонов-плейсхолдеров EXPBG_FARM_* (1792×1024)
Assets/Rezonance/Runtime/Combat/                   полноценный COMBAT: BattleDefs / BattleCore / CombatIntegration
Assets/Rezonance/Editor/ExpeditionJsonEditors.cs   8 редакторов контента (§6)
Assets/Rezonance/Editor/ExpeditionValidationWindow.cs  окно валидации ссылок (§6)
Assets/Rezonance/Editor/ExpeditionTestHarness.cs   24 автотеста EXPEDITION (§7)
Assets/Rezonance/Editor/CombatTestHarness.cs       21 автотест COMBAT, включая масс-баланс (§7)
Assets/Rezonance/EXPEDITION.md                 архитектурная справка
Docs/EXPEDITION_TECH_PLAN_V1.md                техплан (сопоставление со спецификацией)
Assets/Screenshots/ui_*.png                    доказательства живых проверок UI
```

## 5. Контент: файлы и схемы

Корень каждого файла: `{ "version": 1, "<коллекция>": [...] }`. Поля в JSON — `snake_case`,
двуязычные тексты — пары `*_ru` / `*_en` (интерфейс переключает локаль как новелла).

| Файл | Коллекция | Ключевые поля | Сейчас |
|---|---|---|---|
| `00_core.json` | `regions` | room_tags, event_tags, encounter_tags, threat_level | 1 (Ферма) |
| | `statuses` | kind(buff/debuff), duration, stat_mods | 8 |
| | `characters` | stats, hp_max, skills, portrait | 3 |
| | `balance` | enemy_hp_scale, check_difficulty_shift, noise_decay, wound_threshold_pct, move_time | 4 |
| | `rhythms` | bands — плотность событий по прогрессу | 3 |
| `10_items.json` | `items` | category(medical/tool/resource/weapon/consumable/misc/quest/key/info), rarity, tags, stack_limit, target_type, use_time, usable_in_combat/expedition, effects, consumption_rule | 22 |
| | `loot_tables` | entries | 4 |
| `20_objects.json` | `objects` | group, tags, initial_state, states, interactions | 15 |
| | ↳ `interactions` | type(talk/force/stealth_pass/unlock/inspect/open/search/activate/deactivate/use/hack/disable/read), time_cost, check, repeatable | |
| `30_rooms.json` | `rooms` | region_tags, room_tags, background (ключ арта), danger_level, weight, objects, possible_events | 13 |
| `40_events.json` | `events` | category (16 шт: story/timed/social/discovery/loot/hazard/technical/stealth/route/medical/dilemma/random/ambience/encounter/outcome/system), trigger(story/auto_enter/interaction/random_pool/conditional), repeat_policy, weight, text, choices | 39 |
| | ↳ `choices` | id, text, time_cost, condition, cost, check, on_success/partial/failure/critical, direct, result_text, confirm | |
| | ↳ `check` | stat, difficulty, partial_at, critical_fail_below, roller(actor/best_party/any), hidden, time_cost, modifiers(source/id/add), allow_retry/retry_cost, on_* списки | |
| | ↳ `effect` | kind (clue/flag/time/toast/item_add/item_remove/objective/noise/alert/novel_flag/journal/status_add/remove/wound/heal/hp/loot/object_state/route_unlock/route_block/node_reveal/combat_start/event_queue/event_now/move_party/damage/resource), target, id, amount, value, count, hidden, scope(party/actor/target), condition | |
| `50_enemies_encounters.json` | `enemies` | hp, attack, defense, agility, perception, resolve, weapon, loot_rolls/table, noise_aggro, can_capture/talk/flee, threat | 4 |
| | `encounters` | enemies, npc, ambushed, options | 6 |
| | ↳ `options` | kind(fight/talk/intimidate/deceive/sneak/pay/flee/inspect/special), condition, time_cost, check, on_*, combat_id (эскалация в бой) | |
| `60_combats.json` | `combats` | enemies[{id,count}], round_limit, environment(open/corridor/tight), on_victory/defeat/retreat, objective + on_objective_met, return_to(expedition/novel) | 6 |
| | `system_map` | «система сюжета → id экспедиции/боя» | |
| `70_quests.json` | `quests` | type(primary/secondary/hidden), activate/complete/fail условия, intro, rewards, on_fail | 4 |
| `80_expeditions.json` | `expeditions` | region, size_min/max, event_pool, room_filter, difficulty, rhythm, time_profile, time_budget, max_combat_encounters, party, starting_items, quests, fixed_nodes(id/type/room/event/mandatory/min_progress/max_progress), optional_nodes(+links_from), return_flags, completion_rewards, on_fail, seed_mode | 2 |

Ферма покрыта целиком: экспедиция GP003 — фиксированный маршрут (GATE→YARD→TRACE→…→EXFIL) с
проверяемым полным прохождением до результата `full`.

## 6. Инструменты сценариста (меню `Rezonance/Expedition Editors`)

- **Items / Objects / Rooms / Events / Encounters / Combats / Quests / Expeditions** — восемь
  JSON-редакторов: номера строк, поиск по id, «Сохранить» (блокируется при битом JSON — проверено:
  `broken accepted=False, msg=JSON ошибка…`), «Откатить», «Проверить» (синтаксис + ссылочная
  целостность через `ExpeditionLibrary`).
- **Валидация контента** — загрузка библиотеки целиком: счётчики коллекций (сегодня: items=22,
  rooms=13, events=39, expeditions=2), полный список `LoadErrors`, кнопка «редактор» на каждую
  проблемную коллекцию. Ссылочная целостность: несуществующие room_id/event_id/item_id/enemy_id
  валидатор ловит (тест `validator_negative`).

Правило правки: файл можно редактировать и руками в любом текстовом редакторе — после сохранения
достаточно «Валидация контента», чтобы увидеть, ничего ли не сломалось.

## 7. Тесты

`Rezonance/Verify/Expedition Tests` (editor MenuItem harness, Play не нужен — движок чистый C# по данным).
Вывод в консоль: `EXPTEST PASS/FAIL <кейс>` + `COMBATTEST PASS/FAIL <кейс>` и сводки.
Текущий прогон (08.12.2026): **EXPTEST pass=42 fail=0, COMBATTEST pass=19 fail=0,
NOVEL-COMBAT pass=7 fail=0**. Unity Test Runner отдельно возвращает `total=0`, потому что
эти проверки намеренно реализованы как editor MenuItem harnesses, а не как зарегистрированные
Unity Test Framework tests.

| Кейс EXPEDITION | Что гарантирует |
|---|---|
| library_load_clean | весь контент грузится без LoadErrors, счётчики совпадают |
| validator_negative | битые ссылки/JSON отвергаются, а не проходят |
| generator_determinism_50_seeds | один seed → один маршрут (50 seed) |
| generator_200_seeds_valid | 200 случайных seed → валидный граф без висячих ссылок |
| generator_1000_seeds_symmetric | 1000 seed: обратные рёбра симметричны там, где обязаны |
| full_playthrough_result_full | полное прохождение GP003 даёт результат `full` |
| combat_victory_and_flags | победа в бою ставит обещанные флаги |
| time_limit_fails_run | перерасход времени валит партию |
| save_roundtrip / save_v1_compat_and_bak_recovery | экспорт→импорт точен; v1 и битый файл восстанавливаются из .bak |
| novel_hook_resolution | хук GP003 резолвится в конкретную экспедицию |
| session_facade_and_contracts | меню-фасад: старт/автосейв/resume/возврат |
| meta_carry_over_between_expeditions / meta_file_roundtrip_and_fallback | HP/раны/инвентарь переживают границу режимов |
| routes_bidirectional_100_seeds / backtrack_* | отход работает в обе стороны и через сейв |
| one_shot_interaction_no_reward_duplication / interaction_state_transitions_per_result | объекты: одноразовость и переходы состояний |
| check_opposed_multistage_roller | состязательная многоэтапная проверка |
| background_trigger_fires / repeat_event_rearms_on_revisit | фоновые и повторяемые триггеры |
| stranded_route_block_resolves_run / stranded_means_present_waits | тупик resolves, «застрявший» ждёт предъявления |
| alert_hunts_the_party | тревога реально водит погоню |
| mirror_back_edges_respect_one_way_and_conditions | односторонние рёбра не зеркалятся ломко |

| Кейс COMBAT (сетка) | Что гарантирует |
|---|---|
| battle_data_loaded / json_dom_roundtrip_all_files | `62_battles.json` грузится; DOM-roundtrip не меняет ни одного файла |
| battle_determinism_100_seeds | один seed → один бой (100 seed) |
| battle_los_flank_and_half_cover | LOS, фланг, половина укрытия считаются по-разному |
| battle_ap_cost_and_opportunity_fire | AP за движение/выстрел, принудительный огонь при выходе из контакт |
| battle_shared_character_state / battle_item_use_consumes_shared_inventory | HP и предметы — общие с экспедицией, без параллельных копий |
| battle_save_load_midcombat_exact_replay | сейв посреди боя → точный реплей до конца |
| battle_ai_brute_closes_sniper_kites / support_rallies / coward_flees | архетипы реально различаются поведению |
| battle_retreat_success_and_failure | отход получается и срывается, исход честный |
| battle_hold_zone_hazard_reinforcements | hold-зона, опасности, пополнения работают вместе |
| battle_ability_damage_status_cooldown | способности: урон, статус, кулдаун |
| combat_returns_to_expedition / combat_bridge_full_battle_roundtrip | мост: вход из экспедиции и возврат с последствиями |
| battle_midcombat_in_expedition_save | бой едет внутри экспедиционного сейва |
| chain_vn_expedition_combat_expedition_vn | полная цепочка VN → EXPEDITION → COMBAT → EXPEDITION → VN |
| battle_mass_seed_balance | 9 сценариев × (агрессив/пассив) × 150 seed: бои завершаются, винрейты в коридоре, детерминизм выбранно |

## 8. Сохранения

`%USERPROFILE%\AppData\LocalLow\DefaultCompany\Rezonance\Rezonance\saves\`:
`exp_autosave.json` (слот −1, пишется при выходе из боя/экрана и через фасад сессии) и
`exp_slot_0..11.json` — рядом с сейвами новеллы, но отдельными файлами; запись атомарная.
Сейв партии переносит всё: граф, время, инвентарь, статусы, журнал, состояние боев.

## 9. Арт и как его заменить

Фон комнаты грузится строкой `Resources.Load<Sprite>("Rezonance/expedition/art/" + room.background)`
с фолбэком Texture2D → `Sprite.Create` (поэтому импортированные PNG работают даже как Texture2D).
Сейчас там 12 однотонных плейсхолдеров по ключам комнат:
`EXPBG_FARM_ROAD, _GATE, _YARD, _BOILER, _LAUNDRY, _CORRIDOR, _WARD, _ARCHIVE, _STORAGE, _GREEN, _SHED, _PERIM`.

Замена арта = положить PNG с тем же именем поверх (рекомендуемый размер 1792×1024, импорт
Sprite (2D and UI)); код и JSON править не нужно. Резервные сгенерированные фоны (12 шт) лежат в
`G:\LOCAL_LLM\vibe_images\EXPBG_FARM_*` — можно брать как основу или удалить.

## 10. Что осталось за скобками (ограничения)

- **Регион один** (Ферма). Второй добавляется данными: регион + комнаты + события + конфиг
  экспедиции; движок многорегионен (`system_map` уже резервирует «городская_экспедиция»).
- **Полноценный режим COMBAT реализован** (`Runtime/Combat/`, данные в `62_battles.json`): сетка, AP,
  LOS/укрытия, оружие из общих предметов, способности, статусы, 6 ИИ-архетипов, авторские условия
  победы и тибрейк «по истощению», сохранение посреди боя, отход с последствиями. Баланс проверен
  массово: `G:\LOCAL_LLM\Sandbox\combat_balance.csv` (9 сценариев, 2700 боёв, незавершённых 0).
- **Контент-миграция из спецификации**: все 268 категорий покрыты 16 шаблонами-категориями и
  универсальным `EventDef`, но сами 268 событий как строки `40_events.json` ещё не переносились —
  перенос теперь чисто писательская работа в редакторе событий.
- **Баланс** настроен и машинно проверен (EXPEDITION 1000 seed, COMBAT 9 сценариев × 2 стратегии × 150
  seed), но не «нащупан» длинными людьми-прохождениями.
- **UI боя** собран процедурно и протестирован на уровне движка; поштучные клики по всем кнопкам
  CombatView в play-mode в этом прогоне не проверялись.
- **Арт** — плейсхолдеры по решению Редактора (токены на генерацию не тратить).

## 11. Грабли, о которые спотыкались при реализации

- **Два `Graphic`-компонента на одном GameObject в этом проекте не живут** (`AddComponent<Image>`
  после TMP даёт null). Правило: одна графика на объект, текст кнопки — дочерний TMP.
- **TMP с vertical overflow = Truncate при высоте бокса меньше высоты строки скрывает текст целиком**
  — объект активен, шрифт загружен, а пикселей нет. Заголовок боя лечился расширением полосы до
  0.868–0.923. Любую полосу текста меряют по `font size × lines`, не «на глаз».
- **Растянутые якоря + `offsetMin/Max = 0`** — единственный способ задать rect в долях; скриншотный
  пиксель-скан (см. `G:\LOCAL_LLM\Sandbox\pngscan.js`) — честная проверка «видимо/невидимо»,
  `activeSelf` ничего не доказывает.
- **Play-mode через MCP**: после каждого домен-релоада ставить
  `UnityEngine.Application.runInBackground = true;`, иначе кадеры скриншотов протухают.

## 12. Интеграция UI-ассетов RESONANCE_UI_ASSETS_FOR_AI

09.12.2026 процедурный EXPEDITION UI подключён к тому же `UiArt`/`UI_REGISTRY`, что и COMBAT, без второй системы загрузки и без изменения состояния игры. `PanelArea()` использует `PANEL_CONTENT_LARGE_FRAME_A`, `PanelArea2()` — `PANEL_SECTION_COMPACT_FRAME_A`; `ButtonIn()` выбирает `BUTTON_FRAME_NEUTRAL_ROUNDED` или `BUTTON_FRAME_SELECTED_RED`. Для всех этих элементов установлен `Image.Type.Sliced`; состояние `interactable`, tint через `Button.colors`, TMP-тексты и обработчики сохранены.

В Play Mode на канонической `EXP_FARM_APPROACH` подтверждено фактическое использование текстур: большая панель — 6, компактная — 4, нейтральные кнопки — 12, выбранная кнопка — 1; все 23 найденных новых panel/button images имеют sliced-тип. При переключении процедурных экранов `inventory` и `party` динамический UI сохранился: по 99 TMP-компонентов в построенном runtime-дереве. Предметные иконки, портреты, room backgrounds, HP/fill и игровые обработчики не заменялись графикой пакета.

После интеграции повторно пройдены `EXPTEST pass=42 fail=0`, `COMBATTEST pass=19 fail=0`, `NOVEL-COMBAT pass=7 fail=0`. Настоящие ручные mouse/keyboard Game View проверки остаются открытыми.

В следующем срезе подключены четыре предметные иконки с точным соответствием `10_items.json`:
`ITEM_FLASHLIGHT`, `ITEM_MULTITOOL`, `ITEM_METAL_TAG` и `ITEM_WRENCH`. Они загружаются через
существующий `UiArt.ItemIcon` и используются в реальных строках инвентаря, карточках деталей и
слотах экипировки. Остальные предметные PNG оставлены без назначения, поскольку их имена не
совпадают с текущими `ItemDef`; иконки статусов также не назначались без точного соответствия
статусам из `00_core.json`.

## 13. Интеграция UI-ассетов в NOVEL

09.12.2026 те же registry-ассеты подключены к существующим helper-методам `VnUi` и `VnView`: модальные страницы используют `PANEL_CONTENT_LARGE_FRAME_A`, меню и компактные controls — `BUTTON_FRAME_NEUTRAL_ROUNDED`, а выбранные языковые controls — `BUTTON_FRAME_SELECTED_RED`. Сюжетные choice rows в `VnView.CreateChoiceButton()` также используют нейтральную sliced-рамку; текст, type-bar, горячие клавиши, локализация и обработчики выбора остались отдельными объектами.

В Play Mode фактическая проверка `VN_Demo`: main menu создал 6 больших панелей, 19 нейтральных кнопок и 1 selected-кнопку; settings — 7 больших панелей, 23 нейтральные и 2 selected. Новые элементы используют `Image.Type.Sliced`; в обоих экранах TMP-компоненты сохранены.

## 14. Выход в главное меню

Главный экран маршрута теперь совмещает граф пути с карточкой текущей локации: фон, описание,
тип узла, число доступных объектов и кнопку `ОСМОТРЕТЬ ЛОКАЦИЮ`; экран комнаты по-прежнему даёт
полноценные hotspots и действия. Кнопка `ГЛАВНОЕ МЕНЮ` остаётся поверх встречи, события и popup.
При выходе активная партия записывается в автослот, включая состояние боя. `ПРОДОЛЖИТЬ` в главном
меню вновь открывает тот же экран; итоговый экран восстанавливается как итоговый. Выход не вызывает
`FinishToNovel` и не применяет результат партии; штатная передача флагов остаётся на кнопке возврата
со страницы итогов. Ручная проверка этих потоков в Unity Play Mode обязательна перед релизом.
