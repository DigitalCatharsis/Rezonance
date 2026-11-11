# ЗАДАЧА: заполнить режиссуру Акта I в сайдкаре (`act1.stage.json`)

Задание для внешней модели. Ведущий, который это выдаёт, ждёт в ответ **JSON-клетки сайдкара**, а не
пересказ сюжета и не правки текста.

## 0. Что вы заполняете и почему это отдельный файл

Игра («РЕЗОНАНС», визуальная новелла на Unity) читает акт из машинных файлов:

```
Assets/Rezonance/Resources/Rezonance/data/acts/act1/act.json          ← реестры акта
Assets/Rezonance/Resources/Rezonance/data/acts/act1/scene-NN-slug.json ← 63 файла сцен
Assets/Rezonance/Resources/Rezonance/data/acts/index.json              ← список актов
```

Они **сгенерированы и пересобираются** из читаемой версии сюжета. Правка их руками стирается первой
же пересборкой, а diff на 5174 узлов никто не рецензирует. Поэтому всё, что решает режиссура (какое
лицо, чей фон, какой звук на этой реплике, что за условие скрывает ветку, какой флаг эта вилка
ставит), живёт в **одном** рукописном файле на акт:

```
Assets/Rezonance/Data/act1.stage.json
```

Он маленький (сейчас 5.7 КиБ, потолок 200 КиБ) и читается человеком. Ваша работа — наполнить его,
не трогая ничего другого.

## 1. Законы, нарушение которых отбрасывает всю работу

1. **Только id из чеклиста.** Каждый `id`, `from`, `to` обязан существовать в собранном акте. Список
   незаполненных диапазонов по id — `Assets/Rezonance/Reports/act_slots.tsv` (2809 строк: акт, сцена,
   ветка, число строк, какие слоты пустуют, первый id, последний id). Выдуманный адрес = сборка падает
   с `E-SIDECAR-NO-SUCH-ID`. Не «похожий id», не «должно быть где-то тут» — берёте строку из tsv.
2. **Формат — словарь, а не фантазия.** Разрешённые секции и поля перечислены в §17 спеки
   `Docs/ACT_FORMAT_V2.md` и в `Tools/vn_act_format.cjs` (`STAGE_FIELDS`). Неизвестное поле =
   `E-STAGE-FORMAT`, сборка стоит.
3. **Текст не трогают.** Ни одна клетка не меняет реплики. Клетка `markup` существует в схеме, но
   сборка её принципиально не применяет (правка текста — не режиссура, а Readable). Если строка
   требует другой формулировки — это отдельный вопрос человеку-редактору, в ответе помечаете
   списком, и всё.
4. **Никаких путей и имён файлов.** Только ключи реестров (см. словари ниже). `Assets/…`, `.wav`,
   `.png`, абсолютные пути, `..` — ловится валидатором (`E-PATH-EXTERNAL`, `E-RESOURCE-PATH`).
5. **Решения на уровень выше экономят работу.** `scenes` и `branches` закрывают десятки строк; `lines`
   — крайний случай, когда именно эта реплика отличается от прохода.
6. **`skeleton` не менять.** Это отпечаток скелета, на который ссылаются адреса:
   `1a750a0b1f42d871836a65a0dcb9441aad77d97df6ced34cbc56e22c1a80014f`. Если он разойдётся со
   собранным скелетом — `E-STAGE-STALE`, и значит адреса больше не trustworthy. Перепинивает
   скелет не руками, а одной командой (она правит ровно эту строку):
   `node Tools/vn_act_build.cjs --act act1 --from-v1 --out Tmp/skeleton --no-stage --pin-sidecar`.

## 2. Закрытые словари (правильные значения — только эти)

Эмоция (`face.emotion`, `delivery`) — 16 значений, словарь закрыт приказом Редактора, нового ключа не
бывает (неизвестная эмоция = `E-EMOTION-UNKNOWN`):

```
neutral  soft  angry  sad  smile  happy  surprised  serious
thinking  mocking  worried  tense  cold  calm  tired  blank
```

Слот лица (`face.slot`): `None`, `FarLeft`, `Left`, `Center`, `Right`, `FarRight`.
Режим лица (`face.mode`): `set`, `inherit`, `hide-all`, `auto` (auto = движок сам решает по персонажу).
Куда цепляется звук (`sfx[].at`): `start`, `char` (тогда обязано целое `index` — номер символа в
строке), `end`.

Локация/фон (`backdrop`, `scenes[].location`) — 52 ключа реестра:

```
loc.anneks-14-dvor, loc.anneks-14-dvor-aftermath, loc.anneks-14-koridor, loc.anneks-14-koridor-alarm,
loc.arhiv-s-zhurnalami, loc.avtoklinika, loc.belaya-komnata, loc.belaya-komnata-alarm, loc.dvory,
loc.gruzovoy-koridor, loc.kabinet-salvatora, loc.kanal, loc.kladovaya-klub, loc.kladovaya-klub-morning,
loc.kladovaya-klub-night, loc.kladovaya-uchrezhdeniya, loc.klinicheskaya-podsobka,
loc.klub-yakor-sluzhebnyj-vkhod, loc.klub-yakor-zal, loc.klub-yakor-zal-alarm, loc.kollektor,
loc.komnata-nad-masterskoy, loc.komnata-nad-masterskoy-morning, loc.lestnica-masterskoy,
loc.lestnichnaya-kletka, loc.masterskaya-ruty, loc.masterskaya-ruty-day, loc.narisovannaya-dver,
loc.obshchestvennyy-terminal, loc.podtoplennyy-dvor, loc.postavka-pristan, loc.prachechnaya,
loc.priemnaya-agaty, loc.priemnaya-agaty-ruined, loc.proceduralnaya, loc.prospekt, loc.remontnyy-ryad,
loc.rynok, loc.shakhta, loc.shlyuz, loc.staryy-transporternyy-koridor,
loc.staryy-transporternyy-koridor-dark, loc.stoika-provery, loc.tambur-pod-kameroj,
loc.tehkoridor-uchrezhdeniya, loc.tehkoridor-uchrezhdeniya-dark, loc.tranzitnaya-podgrotovka,
loc.tranzitnyy-zal, loc.uzel-servernyy-zal, loc.uzel-servernyy-zal-alarm, loc.uzel-servernyy-zal-ruined,
loc.uzel-teh-koridor
```

Звук (`sfx[].cue`) — 65 ключей: 25 `amb_*` (фоновые), 24 `mus_*` (темы), 16 `sfx_*` (события):

```
amb_cell-roomtone, amb_checkpoint_queue, amb_clinic_queue, amb_club_roomtone, amb_drip-metal,
amb_hum-ventilation, amb_hydraulics, amb_loading, amb_machinery-deep, amb_market-crowd,
amb_monitor-hum, amb_paper-room, amb_roomtone-large, amb_roomtone-small, amb_server-fans,
amb_stair-echo, amb_street-traffic, amb_tools-idle, amb_trains-distant, amb_transit_pa, amb_washers,
amb_water-drip, amb_water-flow, amb_water-still, amb_yard-distant,
mus_ada, mus_agata, mus_annex_approach, mus_chip_theme, mus_city_bed, mus_extraction, mus_failover,
mus_finale_transit, mus_first_air, mus_gloria_mother, mus_hands, mus_irena_thread, mus_liberty,
mus_market_bed, mus_minerva, mus_pressure_hold, mus_raid, mus_registry, mus_salvator,
mus_storeroom_night, mus_teren, mus_undercity, mus_workshop_motif, mus_yakor_room,
sfx_alarm_burst, sfx_breath, sfx_door_heavy, sfx_footsteps, sfx_glass_break, sfx_hum_shift,
sfx_impact_metal, sfx_interface_beep, sfx_knife_metal, sfx_lock_click, sfx_paper, sfx_power_arc,
sfx_scanner, sfx_shot, sfx_thruster_pass, sfx_water
```

Персонажи (`characters`, для справки — их голоса и лица настраиваются не здесь, а в Unity-ассете):

```
irena, gloria, agata, liberty, minerva, teren, nika, ruta, salvator, bartender, semen, rem,
operator, player, devushka, vtoroy-golos
```

Эффекты (`effects[].id`) — единственное, что вы имеете право придумать сами, потому что реестр
эффектов акта приходит только из вашей секции `effects[]`. Форма — `fx.<slug>` по-английски, `kind` —
одно слово, что именно происходит (`dim`, `flash`, `grain`, `chroma`, `vignette`, `shake`),
`intensity` — 0…1. Уже в акте лежат `fx.dim-half` и `fx.white-bloom` — на них можно ссылаться.

Поток пункта (`choices[].flow`) — одна из четырёх дорог, больше не бывает:

```
advance   меню закроется, сцена поедет дальше          (правый угол пустой)
return    пункт ответит и вернёт это же меню обратно    (справа петля)
submenu   пункт откроет второй список этого же меню     (справа дверца)
back      пункт закроет этот список в родительский      (справа стрелка назад)
```

Значок тона (`choices[].badge`) — закрытый словарь 15 ключей; картинку рисует движок, вы выбираете
только смысл. Неизвестный ключ = `E-CHOICE-BADGE`, и в UI клетка молчит:

```
heart  сближение / починить контакт     door  закрыть разговор / уйти
go     согласиться: действие / идём      halt  отказаться: не делать / отложить
fist   давление или сила                 mask  молчание / увод темы
eye    скрытность / обход                walk  куда идём
clock  выбор момента                     scale принцип, цена, риск
hand   руками: сделать / проверить       coin  заплатить / обменять / пройти
user   за другого / о себе               speech слово: спросить / ответить
dot    нейтральная точка, когда смысла из списка нет
```

Тем, что уже стоит в акте, можно не делиться: `flow` и `badge` из сайдкара **перекрывают** и
авторскую скобку в подписи, и правило вопроса (§3 п.7). Остальные два поля клетки `choices[]` —
`writes` и `outcome` — движок не исполняет, это заметка для человека.

## 3. Что исполняет движок сегодня — читайте, это сокращает половину работы

Это не «как нам кажется», а проверено по исходникам (`Runtime/Engine/VNRuntime.cs`,
`Runtime/Engine/ConditionEvaluator.cs`, `Runtime/Core/VNActProjector.cs`) и сторожится валидатором.
Нарушение = `W-STAGE-UNSUPPORTED` в отчёте, то есть клетка поедет в акт, но играть не будет.

1. **DSL условий маленький.** Разбираются только `seen("act1.сцена.ветка.узел")`, `flag("имя")`,
   `chosen("menuId")`, голое слово (трактуется как имя флага), `or`/`and`/`not`/`!`, `== != > >= < <=`,
   скобки и литералы. Функций `visit(...)`/`menu(...)`/`scene(...)`/`eval` не существует — для счётика
   заходов есть `flag("visit.<ветка>") > 1` (см. п.2 ниже). Выражение вне грамматики не разбирается
   вообще (`E-COND-PARSE`), и сборка стоит.
2. **`chosen(...)` работает, но понимает id меню, а не подпись выбора.** В момент выбора движок пишет
   `chosen.<optionId> = 1` и `chosen.<menuId> = индекс опции` (`FlagLedger.cs:265-272`, вызов из
   `VNRuntime.cs:455`). Поэтому `chosen("act1.<сцена>.<ветка>.m001") == 2` — это «игрок выбрал третью
   кнопку», а `chosen("act1.<сцена>.<ветка>.m001") >= 0` — «на этом меню уже отвечали». Второе
   работающее без выдумывания имён условие — повтор: `flag("visit.<id ветки>") > 1` («сюда уже
   заходили»). Прочие `flag("…")` требуют объявления в `states`.
3. **Записать из акта можно только булев флаг.** Канал `stateWrites` заканчивается
   `flags.Set(w, true)`. Поэтому `rep.gloria += 1` или `status = alive` не сработают: создастся флаг с
   именем из всей строки. `kind: "int"`/`"enum"` форма принимает, но до починки рантайма в Акте I
   живут только `bool`.
4. **Запись состояния с опции до движка не доходит двояки образом.** Сайдкар кладёт в опцию ключи
   `writes` и `outcome`, а модель движка `VNOptionV2` (`VNDataV2.cs:387-412`) знает `id label branch
   goto returnsToMenu flow marker badge stateWrites` — то есть `writes` для неё пустое место, а
   `outcome` поля нет вовсе. Даже когда ключ сойдётся, проектор v2 (`VNActProjector.cs:130-152`)
   переносит в плоский `VNMenuOption` поток, значок и `stateWrites`, а ни `writes`, ни `outcome` —
   нет. Поэтому `choices[].writes`/`choices[].outcome` сегодня — только заметка для человека:
   запись состояния привязывайте к строке, куда приводит выбор (`lines[].stateWrites`), а не к
   опции.
5. **Эффекты (`fx`, `openingFx`) записываются, но пока не рисуются** — контракт `IVNFxDirector`
   (`VNContracts.cs:281-294`) не реализован никто, и поле `deps.Fx` (`VNRuntimeDependencies.cs:45`)
   не назначает ни один сборщик: `ApplyFx` (`VNRuntime.cs:1104-1111`) выходит в первую строку.
   Клетку всё равно ставить: это заказ слою и вход в смету, но ждать картинки нельзя.
   Реестр эффектов акта приходит **только** из секции `effects[]` сайдкара: fx, на который ссылается
   `fx`/`openingFx` и которого нет в `effects[]`, не применяется.
6. **Текст сильнее режиссуры там, где он сам всё сказал.** Если эмоция прочитывается из реплики или
   вариант места написан автором в строке, сайдкар это не перебивает — сборка честно пишет отказ в
   отчёт. Порядок слияния (сверху сильнее): текст автора → явная `lines` → диапазон → `branches` →
   `scenes` → правило движка → ручные клетки Unity-ассетов (голос/портрет: там всегда побеждает ассет).
7. **В выборах порядок другой: клетка сильнее и скобки, и правила.** `choices[].flow` и
   `choices[].badge` применяются последними (`vn_act_build.cjs`, ветка `for (const e of stage.choices)`),
   потому что сайдкар — это решение автора, а скобка в подписи только намёк, и правило вопроса вообще
   додумывает. Знак пересилания здесь работает против вас: без крайней причины поток не трогайте.
   Поводы крайние и проверяемые: вопрос по форме, который по сюжету есть дело (тогда `advance`), или
   нериторический вопрос, на который отвечают и меню открывают снова (тогда `return`, хотя правило
   его и так вернёт). Значок правьте молча, если классификатор тона промахнулся по ключевому слову, —
   образец чинит ровно такой случай («рывок» прочитан как сила).
   Кандидатов на сверку не ищите по всему акту: `Reports/choices_act1.md` уже разложил их на четыре
   списка (решила скобка / вернуло правило / наследие flat-входа / спорит с обходом графа).

## 4. Порядок работы и приоритет

1. Сначала **условия**. В Акте I 158 плашек с условием, но текстов всего **66 уникальных** (одна
   плашка повторяется до 8 раз). Сегодня без `expr` 154 из 158 — а плавка без условия значит «ветка
   закрыта навсегда», то есть развилки не существует. Для каждой уникальной плашки: имя флага в
   `states` (bool, `default: false`, `note` — одной фразой, откуда он берётся) + `conditions[]` с
   `expr` и `why`. Не знаете, что за условие — так и пишете в списке вопросов, не угадываете.
2. Потом **`states`** целиком: что акт вообще помнит между сценами и актами.
3. Потом **`scenes`** (локация, `openingFx`) и **`branches`** (фон/лицо прохода). Одно решение здесь
   закрывает десятки строк из tsv.
4. В конце **`lines`**: лицо, звук на реплике, `hold` (секунды, 0…30), `screenText`, `stateWrites`.
   Диапазон `from`/`to` — только внутри одной ветки, только вперёд по порядку, и он никогда не
   перетирает явно написанную строку (`E-STAGE-SCOPE`).
5. Отдельной строкой, и очень узко — **`choices`** (см. §3 п.7): `flow`/`badge` только там, где
   правило вопроса или классификатор тона явно промахнулись. Список кандидатов готовый, его не надо
   собирать руками: `Reports/choices_act1.md`. Сегодня на реальном акте это 165 пунктов, поток
   которым решила форма подписи (авторских скобок — 0), и в образце уже разобраны два случая:
   возврат, которого форма не обещала, и значок, подобранный по неверному ключевому слову.
   Глобально перекраивать потоки всем актом — не ваша работа.
6. В начале ответа — батч по 8–12 сцен, с перечнем «что я закрыл» и «что осталось и почему».

## 5. Формат ответа

Отдаёте **полный JSON** файла `act1.stage.json` (или патч — секции целиком, не «дописать в конец»).
Обязательная шапка:

```json
{ "format": "rezonance.stage/1", "act": "act1",
  "skeleton": "1a750a0b1f42d871836a65a0dcb9441aad77d97df6ced34cbc56e22c1a80014f",
  "states": [], "effects": [], "scenes": [], "branches": [], "lines": [],
  "choices": [], "conditions": [], "reveal": [] }
```

Поля `note`/`why` — по-русски, коротко и по делу: откуда решение и почему именно так. Отчёт по ним не
строят, но по ним через месяц человек понимает, что тут происходило.

Открытый образец, уже собранный и проверенный, — `Assets/Rezonance/Data/act1.stage.json`: две
секции `states`, `effects` с двумя эффектами, одна `scenes`, одна `branches`, семь клеток `lines`
(включая диапазон), две клетки `choices` (одна чинит поток, вторая — значок), четыре `conditions`.
Он не задаёт тон «так надо всем», он показывает форму.

## 6. Самопроверка перед сдачей

Если у вас есть доступ к репозиторию и Node — прогнать ровно это (иначе передайте JSON ведущему и
он прогонит сам; в ответе честно напишите, какой из двух вариантов):

```
node Tools/vn_act_build.cjs    --act act1 --from-v1 --out Tmp/skeleton --no-stage --no-report
node Tools/vn_act_validate.cjs --act act1 --skeleton
node Tools/vn_act_build.cjs    --act act1 --from-v1
node Tools/vn_act_validate.cjs --act act1
```

Что должно быть в выводе последнего запуска. Состояние «до вашей работы»: сцен 63 · узлов 5174 ·
веток 521 · опций 404, незаполненных диапазонов 2809, `errors 0 · warnings 160`, из них
`W-COND-UNBOUND: 154`.

* `errors 0` — это обязательное условие сдачи, а не «почти получилось»;
* `W-COND-UNBOUND` обязан **пасть** с 154 ровно на число закрытых вами плавок. Он не изменился —
  значит ваши `expr` не доехали до акта;
* `E-STAGE-SCOPE` / `E-SIDECAR-NO-SUCH-ID` / `E-STAGE-FORMAT` — ваши адреса или поля неверны, чините,
  а не спорите с валидатором;
* `W-STAGE-UNSUPPORTED` — вы предложили то, что текущий движок не исполнит (см. §3). Такую клетку в
  финальном файле быть не должно, она остаётся в списке предложений ведущему;
* файл больше 200 КиБ (`W-STAGE-SIZE`) — значит режиссура разъехалась по строкам, сворачивайте в
  `branches`/диапазоны.

Если правки меняли скелет (а они не должны) — пересоберите скелет и обновите `skeleton`.

## 7. Чего в задании нет

Голоса персонажей, выбор инструмента, струна — уже решены и настраиваются в
`VNCharacterRoster.asset` (инспектор), не здесь. Арт и звуки — не генерить и не заказывать: смета
считается из собранного акта (`Docs/ART_GAP_V2.md`, `Tools/vn_art_gap.cjs`), то есть вашим же
сайдкаром, и появится автоматически. Readable (`Docs/…Readable…md`) — не править: это источник, у
него другой хозяин.
