# REZONANCE — проверка акта формата v2 и сайдкара режиссуры

- прогон (UTC): 2026-11-11T19:40:10.699Z
- режим: собранный акт — что не так
- акт: act1 (порядок 1, включён) · каталог: Assets/Rezonance/Resources/Rezonance/data/acts/act1
- файлов сцен проверено: 63 · узлов: 5174 · веток: 521 · опций меню: 404
- contentSha на диске: 1a89d4cb6c38262f0b7d5d4873fb02e108793be0e993ae98f0489fc69d813cdb · в индексе: 1a89d4cb6c38262f0b7d5d4873fb02e108793be0e993ae98f0489fc69d813cdb
- сайдкар: Assets/Rezonance/Data/act1.stage.json (7.0 КиБ) · скелет для сверки id: 1a750a0b1f42

## Вердикт

- ошибок (E-*): **0** — сборка действительна
- предупреждений (W-*): 160
- реестры: персонажей 16 · локаций 52 · куэ 65 · fx 2 · мини-игр 12 · глоссарий 25 · состояний 2
- ссылок на флаги: чтений 8 · записей 4

## Находки по кодам

### I-CUE-UNUSED — 1 (справка)
- `Assets/Rezonance/Resources/Rezonance/data/acts/act1/act.json` — куэ объявлено, но акт его ни разу не просит: 5 из 65 — это Candidates в звуковой смете, не ошибка

### I-VOICE-CLAMP — 4 (справка)
- `Assets/Rezonance/Resources/Rezonance/data/acts/act1/act.json` — персонаж «irena»: корень 25 прижимается к 50 (окно 50…93)
- `Assets/Rezonance/Resources/Rezonance/data/acts/act1/act.json` — персонаж «gloria»: корень 40 прижимается к 52 (окно 52…95)
- `Assets/Rezonance/Resources/Rezonance/data/acts/act1/act.json` — персонаж «bartender»: корень 40 прижимается к 45 (окно 45…88)
- `Assets/Rezonance/Resources/Rezonance/data/acts/act1/act.json` — персонаж «player»: корень 38 прижимается к 45 (окно 45…88)

### W-ART-GAP — 3 (проходит, но видно)
- `Assets/Rezonance/Resources/Rezonance/data/acts/act1/act.json` — лиц, запрошенных актом и отсутствующих на диске: 18 из 20 (первые: por_agata_angry, por_agata_calm, por_agata_cold, por_agata_serious, por_agata_soft, por_agata_tired) — смета: node Tools/vn_art_gap.cjs
- `Assets/Rezonance/Resources/Rezonance/data/acts/act1/act.json` — фонов запрошенных и отсутствующих на диске: 48 из 52 (первые: bg_anneks-14, bg_anneks-14_aftermath, bg_anneks-corridor, bg_anneks-corridor_alarm, bg_arhiv, bg_avtoklinika)
- `Assets/Rezonance/Resources/Rezonance/data/acts/act1/act.json` — куэ из audioCues без wav-файла: 65 из 65 (первые: amb_cell-roomtone, amb_checkpoint_queue, amb_clinic_queue, amb_club_roomtone, amb_drip-metal)

### W-COND-UNBOUND — 154 (проходит, но видно)
- `act1.oshibka-pokhozhaya-na-shans.chto-proiskhodit.r003` — условие без expr («Если Вы уже рвали руку:»), движок считает его ложью, а узел не Conditional
- `act1.oshibka-pokhozhaya-na-shans.mogu-idem.r003` — условие без expr («Если Вы рвали руку:»), движок считает его ложью, а узел не Conditional
- `act1.oshibka-pokhozhaya-na-shans.mogu-idem.r005` — условие без expr («Если Вы ждали фиксатор:»), движок считает его ложью, а узел не Conditional
- `act1.oshibka-pokhozhaya-na-shans.v-koridor.r002` — условие без expr («Если Вы рвали руку:»), движок считает его ложью, а узел не Conditional
- `act1.imya-kotorogo-net.idti-pryamo-pod-opuskayuschuyusya-stvorku.c001` — условие без expr («Если Вы рвали руку:»), движок считает его ложью
- `act1.imya-kotorogo-net.idti-pryamo-pod-opuskayuschuyusya-stvorku.r003` — условие без expr («Если Вы рвали руку:»), движок считает его ложью, а узел не Conditional
- `act1.imya-kotorogo-net.svernut-v-smezhnyy-prokhod.c001` — условие без expr («Если Вы рвали руку:»), движок считает его ложью
- `act1.imya-kotorogo-net.svernut-v-smezhnyy-prokhod.r002` — условие без expr («Если Вы рвали руку:»), движок считает его ложью, а узел не Conditional
- `act1.imya-kotorogo-net.svernut-v-smezhnyy-prokhod.c002` — условие без expr («Если Вы не рвали руку:»), движок считает его ложью
- `act1.imya-kotorogo-net.svernut-v-smezhnyy-prokhod.r003` — условие без expr («Если Вы не рвали руку:»), движок считает его ложью, а узел не Conditional
- `act1.kamera-s-narisovannoy-dveryu.uzkaya-dver-bez-nomera.c001` — условие без expr («Если Вы шли в восточный сектор:»), движок считает его ложью
- `act1.kamera-s-narisovannoy-dveryu.uzkaya-dver-bez-nomera.r009` — условие без expr («Если Вы шли в восточный сектор:»), движок считает его ложью, а узел не Conditional
- … ещё 142 (полный список: `--all-ids`)

### W-STAGE-INHERITED — 1 (проходит, но видно)
- `Assets/Rezonance/Resources/Rezonance/data/acts/act1/act.json` — строк, где режиссуру решил не человек, а правило движка: 5117 (первые: act1.belaya-komnata.intro.n001… — back+state; act1.belaya-komnata.intro.r001… — face+back+state; act1.belaya-komnata.intro.n002… — face+state; act1.belaya-komnata.intro.n003… — face+sfx+state; act1.belaya-komnata.intro.r002… — face+state; act1.belaya-komnata.intro.d001… — face+sfx+state; act1.belaya-komnata.intro.d005… — face+state; act1.belaya-komnata.intro.iv001… — face+sfx+state) — это список того, что стоит посмотреть глазами (§14)

### W-VOICE-COVERAGE — 2 (проходит, но видно)
- `Assets/Rezonance/Resources/Rezonance/data/acts/act1/act.json` — персонаж «devushka»: в ростере нет строки с инструментом — голос берётся из кодовой таблицы партитуры (§11)
- `Assets/Rezonance/Resources/Rezonance/data/acts/act1/act.json` — персонаж «vtoroy-golos»: в ростере нет строки с инструментом — голос берётся из кодовой таблицы партитуры (§11)

## Чеклист незаполненного (§18 п.1)

Строки сгруппированы **диапазонами**: у всех строк диапазона незаполнено одно и то же, поэтому одно
решение сайдкара (одна клетка `lines` с `id` либо пара `from`/`to`) закрывает весь диапазон. Слоты:
`face` — лицо, `back` — фон, `sfx` — звук строки, `cond` — условие, `state` — запись состояния.

| # | сцена | ветка | строк | слоты | первый id | последний id |
| --- | --- | --- | --- | --- | --- | --- |
| 1 | belaya-komnata | intro | 1 | back+state | `act1.belaya-komnata.intro.n001` | `act1.belaya-komnata.intro.n001` |
| 2 | belaya-komnata | intro | 1 | face+back+state | `act1.belaya-komnata.intro.r001` | `act1.belaya-komnata.intro.r001` |
| 3 | belaya-komnata | intro | 1 | face+state | `act1.belaya-komnata.intro.n002` | `act1.belaya-komnata.intro.n002` |
| 4 | belaya-komnata | intro | 5 | face+sfx+state | `act1.belaya-komnata.intro.n003` | `act1.belaya-komnata.intro.n006` |
| 5 | belaya-komnata | intro | 1 | face+state | `act1.belaya-komnata.intro.r002` | `act1.belaya-komnata.intro.r002` |
| 6 | belaya-komnata | intro | 4 | face+sfx+state | `act1.belaya-komnata.intro.d001` | `act1.belaya-komnata.intro.d004` |
| 7 | belaya-komnata | intro | 2 | face+state | `act1.belaya-komnata.intro.d005` | `act1.belaya-komnata.intro.r003` |
| 8 | belaya-komnata | intro | 2 | face+sfx+state | `act1.belaya-komnata.intro.iv001` | `act1.belaya-komnata.intro.r004` |
| 9 | belaya-komnata | intro | 1 | face+state | `act1.belaya-komnata.intro.r005` | `act1.belaya-komnata.intro.r005` |
| 10 | belaya-komnata | intro | 1 | back+sfx+state | `act1.belaya-komnata.intro.d006` | `act1.belaya-komnata.intro.d006` |
| 11 | belaya-komnata | intro | 1 | face+back+sfx+state | `act1.belaya-komnata.intro.m001` | `act1.belaya-komnata.intro.m001` |
| 12 | belaya-komnata | chto-vy-mne-vveli | 4 | face+back+sfx+state | `act1.belaya-komnata.chto-vy-mne-vveli.d001` | `act1.belaya-komnata.chto-vy-mne-vveli.d004` |
| 13 | belaya-komnata | chto-vy-mne-vveli | 1 | face+back+state | `act1.belaya-komnata.chto-vy-mne-vveli.r001` | `act1.belaya-komnata.chto-vy-mne-vveli.r001` |
| 14 | belaya-komnata | chto-vy-mne-vveli | 6 | face+back+sfx+state | `act1.belaya-komnata.chto-vy-mne-vveli.st001` | `act1.belaya-komnata.chto-vy-mne-vveli.d009` |
| 15 | belaya-komnata | chto-vy-mne-vveli | 1 | face+back+state | `act1.belaya-komnata.chto-vy-mne-vveli.r002` | `act1.belaya-komnata.chto-vy-mne-vveli.r002` |
| 16 | belaya-komnata | chto-vy-mne-vveli | 1 | face+back+sfx+state | `act1.belaya-komnata.chto-vy-mne-vveli.iv001` | `act1.belaya-komnata.chto-vy-mne-vveli.iv001` |
| 17 | belaya-komnata | skolko-ya-zdes | 5 | face+back+sfx+state | `act1.belaya-komnata.skolko-ya-zdes.d001` | `act1.belaya-komnata.skolko-ya-zdes.d005` |
| 18 | belaya-komnata | skolko-ya-zdes | 2 | face+back+state | `act1.belaya-komnata.skolko-ya-zdes.r001` | `act1.belaya-komnata.skolko-ya-zdes.r002` |
| 19 | belaya-komnata | skolko-ya-zdes | 1 | face+back+sfx+state | `act1.belaya-komnata.skolko-ya-zdes.r003` | `act1.belaya-komnata.skolko-ya-zdes.r003` |
| 20 | belaya-komnata | popytatsya-proiznesti-imya | 4 | face+back+sfx+state | `act1.belaya-komnata.popytatsya-proiznesti-imya.r001` | `act1.belaya-komnata.popytatsya-proiznesti-imya.iv001` |
| 21 | belaya-komnata | popytatsya-proiznesti-imya | 1 | face+back+state | `act1.belaya-komnata.popytatsya-proiznesti-imya.r003` | `act1.belaya-komnata.popytatsya-proiznesti-imya.r003` |
| 22 | belaya-komnata | popytatsya-proiznesti-imya | 4 | face+back+sfx+state | `act1.belaya-komnata.popytatsya-proiznesti-imya.d002` | `act1.belaya-komnata.popytatsya-proiznesti-imya.r004` |
| 23 | belaya-komnata | popytatsya-proiznesti-imya | 1 | face+back+state | `act1.belaya-komnata.popytatsya-proiznesti-imya.r005` | `act1.belaya-komnata.popytatsya-proiznesti-imya.r005` |
| 24 | belaya-komnata | molchat | 1 | face+back+sfx+state | `act1.belaya-komnata.molchat.d001` | `act1.belaya-komnata.molchat.d001` |
| 25 | belaya-komnata | molchat | 1 | face+back+state | `act1.belaya-komnata.molchat.r001` | `act1.belaya-komnata.molchat.r001` |
| 26 | belaya-komnata | molchat | 2 | face+back+sfx+state | `act1.belaya-komnata.molchat.d002` | `act1.belaya-komnata.molchat.d003` |
| 27 | belaya-komnata | molchat | 2 | face+back+state | `act1.belaya-komnata.molchat.r002` | `act1.belaya-komnata.molchat.r003` |
| 28 | belaya-komnata | obschiy-final-protsedury | 10 | face+back+sfx+state | `act1.belaya-komnata.obschiy-final-protsedury.r001` | `act1.belaya-komnata.obschiy-final-protsedury.r003` |
| 29 | belaya-komnata | obschiy-final-protsedury | 1 | face+back+state | `act1.belaya-komnata.obschiy-final-protsedury.r004` | `act1.belaya-komnata.obschiy-final-protsedury.r004` |
| 30 | belaya-komnata | obschiy-final-protsedury | 1 | face+back+sfx+state | `act1.belaya-komnata.obschiy-final-protsedury.st001` | `act1.belaya-komnata.obschiy-final-protsedury.st001` |
| 31 | oshibka-pokhozhaya-na-shans | intro | 1 | face+back+state | `act1.oshibka-pokhozhaya-na-shans.intro.n001` | `act1.oshibka-pokhozhaya-na-shans.intro.n001` |
| 32 | oshibka-pokhozhaya-na-shans | intro | 3 | face+back+sfx+state | `act1.oshibka-pokhozhaya-na-shans.intro.d001` | `act1.oshibka-pokhozhaya-na-shans.intro.d003` |
| 33 | oshibka-pokhozhaya-na-shans | intro | 4 | face+back+state | `act1.oshibka-pokhozhaya-na-shans.intro.r001` | `act1.oshibka-pokhozhaya-na-shans.intro.r004` |
| 34 | oshibka-pokhozhaya-na-shans | intro | 2 | face+back+sfx+state | `act1.oshibka-pokhozhaya-na-shans.intro.iv001` | `act1.oshibka-pokhozhaya-na-shans.intro.m001` |
| 35 | oshibka-pokhozhaya-na-shans | chto-proiskhodit | 2 | face+back+sfx+state | `act1.oshibka-pokhozhaya-na-shans.chto-proiskhodit.d001` | `act1.oshibka-pokhozhaya-na-shans.chto-proiskhodit.d002` |
| 36 | oshibka-pokhozhaya-na-shans | chto-proiskhodit | 1 | face+back+state | `act1.oshibka-pokhozhaya-na-shans.chto-proiskhodit.r001` | `act1.oshibka-pokhozhaya-na-shans.chto-proiskhodit.r001` |
| 37 | oshibka-pokhozhaya-na-shans | chto-proiskhodit | 3 | face+back+sfx+state | `act1.oshibka-pokhozhaya-na-shans.chto-proiskhodit.d003` | `act1.oshibka-pokhozhaya-na-shans.chto-proiskhodit.c001` |
| 38 | oshibka-pokhozhaya-na-shans | chto-proiskhodit | 1 | face+back+state | `act1.oshibka-pokhozhaya-na-shans.chto-proiskhodit.r003` | `act1.oshibka-pokhozhaya-na-shans.chto-proiskhodit.r003` |
| 39 | oshibka-pokhozhaya-na-shans | kto-nibud-menya-slyshit | 2 | face+back+state | `act1.oshibka-pokhozhaya-na-shans.kto-nibud-menya-slyshit.r001` | `act1.oshibka-pokhozhaya-na-shans.kto-nibud-menya-slyshit.d001` |
| 40 | oshibka-pokhozhaya-na-shans | kto-nibud-menya-slyshit | 3 | face+back+sfx+state | `act1.oshibka-pokhozhaya-na-shans.kto-nibud-menya-slyshit.r002` | `act1.oshibka-pokhozhaya-na-shans.kto-nibud-menya-slyshit.r003` |
| 41 | oshibka-pokhozhaya-na-shans | rvanut-levuyu-ruku | 1 | face+back+sfx | `act1.oshibka-pokhozhaya-na-shans.rvanut-levuyu-ruku.r001` | `act1.oshibka-pokhozhaya-na-shans.rvanut-levuyu-ruku.r001` |
| 42 | oshibka-pokhozhaya-na-shans | rvanut-levuyu-ruku | 1 | face+back+sfx+state | `act1.oshibka-pokhozhaya-na-shans.rvanut-levuyu-ruku.r002` | `act1.oshibka-pokhozhaya-na-shans.rvanut-levuyu-ruku.r002` |
| 43 | oshibka-pokhozhaya-na-shans | rvanut-levuyu-ruku | 1 | face+back+state | `act1.oshibka-pokhozhaya-na-shans.rvanut-levuyu-ruku.r003` | `act1.oshibka-pokhozhaya-na-shans.rvanut-levuyu-ruku.r003` |
| 44 | oshibka-pokhozhaya-na-shans | zhdat-poka-fiksator-otpustit-sam | 1 | face+back | `act1.oshibka-pokhozhaya-na-shans.zhdat-poka-fiksator-otpustit-sam.r001` | `act1.oshibka-pokhozhaya-na-shans.zhdat-poka-fiksator-otpustit-sam.r001` |
| 45 | oshibka-pokhozhaya-na-shans | zhdat-poka-fiksator-otpustit-sam | 2 | face+back+sfx+state | `act1.oshibka-pokhozhaya-na-shans.zhdat-poka-fiksator-otpustit-sam.r002` | `act1.oshibka-pokhozhaya-na-shans.zhdat-poka-fiksator-otpustit-sam.r003` |
| 46 | oshibka-pokhozhaya-na-shans | zhdat-poka-fiksator-otpustit-sam | 1 | face+back+state | `act1.oshibka-pokhozhaya-na-shans.zhdat-poka-fiksator-otpustit-sam.r004` | `act1.oshibka-pokhozhaya-na-shans.zhdat-poka-fiksator-otpustit-sam.r004` |
| 47 | oshibka-pokhozhaya-na-shans | otvlech-nablyudateley | 2 | face+back+sfx+state | `act1.oshibka-pokhozhaya-na-shans.otvlech-nablyudateley.d001` | `act1.oshibka-pokhozhaya-na-shans.otvlech-nablyudateley.d002` |
| 48 | oshibka-pokhozhaya-na-shans | otvlech-nablyudateley | 4 | face+back+state | `act1.oshibka-pokhozhaya-na-shans.otvlech-nablyudateley.d003` | `act1.oshibka-pokhozhaya-na-shans.otvlech-nablyudateley.r002` |
| 49 | oshibka-pokhozhaya-na-shans | obschiy-final-pobega | 1 | face+back+state | `act1.oshibka-pokhozhaya-na-shans.obschiy-final-pobega.r001` | `act1.oshibka-pokhozhaya-na-shans.obschiy-final-pobega.r001` |
| 50 | oshibka-pokhozhaya-na-shans | obschiy-final-pobega | 3 | back+sfx+state | `act1.oshibka-pokhozhaya-na-shans.obschiy-final-pobega.d001` | `act1.oshibka-pokhozhaya-na-shans.obschiy-final-pobega.d003` |
| 51 | oshibka-pokhozhaya-na-shans | obschiy-final-pobega | 1 | back+state | `act1.oshibka-pokhozhaya-na-shans.obschiy-final-pobega.r002` | `act1.oshibka-pokhozhaya-na-shans.obschiy-final-pobega.r002` |
| 52 | oshibka-pokhozhaya-na-shans | obschiy-final-pobega | 1 | face+back+state | `act1.oshibka-pokhozhaya-na-shans.obschiy-final-pobega.r003` | `act1.oshibka-pokhozhaya-na-shans.obschiy-final-pobega.r003` |
| 53 | oshibka-pokhozhaya-na-shans | obschiy-final-pobega | 2 | back+sfx+state | `act1.oshibka-pokhozhaya-na-shans.obschiy-final-pobega.d004` | `act1.oshibka-pokhozhaya-na-shans.obschiy-final-pobega.d005` |
| 54 | oshibka-pokhozhaya-na-shans | obschiy-final-pobega | 1 | face+back+sfx+state | `act1.oshibka-pokhozhaya-na-shans.obschiy-final-pobega.m001` | `act1.oshibka-pokhozhaya-na-shans.obschiy-final-pobega.m001` |
| 55 | oshibka-pokhozhaya-na-shans | kak-tebya-zovut | 3 | back+sfx+state | `act1.oshibka-pokhozhaya-na-shans.kak-tebya-zovut.d001` | `act1.oshibka-pokhozhaya-na-shans.kak-tebya-zovut.d003` |
| 56 | oshibka-pokhozhaya-na-shans | kak-tebya-zovut | 1 | face+back+sfx+state | `act1.oshibka-pokhozhaya-na-shans.kak-tebya-zovut.r001` | `act1.oshibka-pokhozhaya-na-shans.kak-tebya-zovut.r001` |
| 57 | oshibka-pokhozhaya-na-shans | kak-tebya-zovut | 1 | back+sfx+state | `act1.oshibka-pokhozhaya-na-shans.kak-tebya-zovut.d004` | `act1.oshibka-pokhozhaya-na-shans.kak-tebya-zovut.d004` |
| 58 | oshibka-pokhozhaya-na-shans | kak-tebya-zovut | 1 | face+back+sfx+state | `act1.oshibka-pokhozhaya-na-shans.kak-tebya-zovut.r002` | `act1.oshibka-pokhozhaya-na-shans.kak-tebya-zovut.r002` |
| 59 | oshibka-pokhozhaya-na-shans | kak-tebya-zovut | 1 | back+sfx+state | `act1.oshibka-pokhozhaya-na-shans.kak-tebya-zovut.d005` | `act1.oshibka-pokhozhaya-na-shans.kak-tebya-zovut.d005` |
| 60 | oshibka-pokhozhaya-na-shans | chto-so-mnoy-delali | 3 | back+sfx+state | `act1.oshibka-pokhozhaya-na-shans.chto-so-mnoy-delali.d001` | `act1.oshibka-pokhozhaya-na-shans.chto-so-mnoy-delali.d003` |
| … | | | | ещё 2749 диапазонов, всего 2809 | | |

**Итого по слотам:** `back` 5147 · `cond` 75 · `face` 1437 · `sfx` 4026 · `stage:back` 16 · `stage:cond` 4 · `stage:face` 2 · `stage:fx` 1 · `stage:sfx` 1 · `stage:state` 2 · `state` 5160

Полный список диапазонов по id — `Reports/act_slots.tsv` (одна строка = диапазон, колонки: акт, сцена,
ветка, число строк, слоты, первый id, последний id). Это вход для того, кто заполняет сайдкар: id из
него не могут быть выдуманы, потому что они взяты из собранного скелета (§17 п.1).

## Порядок слияния (§17 п.2, исправленный)

1. значение, написанное автором в читаемом источнике (текст строки, её явные поля);
2. сайдкар `Assets/Rezonance/Data/act1.stage.json`;
3. правило генератора/движка (§8: унаследованное лицо, фон сцены, куэ по слову в тексте);
4. ручные клетки Unity-ассетов — и только для голоса, инструмента и чатового лица (§11).

Всё, что генератор подсмотрел из таблиц постановки (overlay/speaker map), — пункт 3, а не пункт 1:
сайдкар его перебивает. Иначе ручная режиссура была бы невозможна в принципе.

- узлов, закрытых сайдкаре: 25
- узлов, где решает правило движка (W-STAGE-INHERITED): 5117
- конфликтов сайдкара с собранным актом: 0
  - пусто

*Сгенерировано `Tools/vn_act_validate.cjs`. Отчёт — не часть контента: здесь живут время прогона и всё неточное.*
