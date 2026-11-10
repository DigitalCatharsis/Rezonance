# REZONANCE — проверка акта формата v2 и сайдкара режиссуры

- прогон (UTC): 2026-11-10T19:01:37.865Z
- режим: собранный акт — что не так
- акт: act1 (порядок 1, включён) · каталог: Assets/Rezonance/Resources/Rezonance/data/acts/act1
- файлов сцен проверено: 63 · узлов: 5174 · веток: 521 · опций меню: 404
- contentSha на диске: 19c053c37b9fe78a590a1bf7360527987909ff65051e38f0f0f1523a5d1283d4 · в индексе: 19c053c37b9fe78a590a1bf7360527987909ff65051e38f0f0f1523a5d1283d4
- сайдкар: не найден · скелет для сверки id: 19c053c37b9f

## Вердикт

- ошибок (E-*): **0** — сборка действительна
- предупреждений (W-*): 164
- реестры: персонажей 16 · локаций 52 · куэ 65 · fx 0 · мини-игр 12 · глоссарий 25 · состояний 0
- ссылок на флаги: чтений 0 · записей 0

## Находки по кодам

### I-CUE-UNUSED — 1 (справка)
- `Assets/Rezonance/Resources/Rezonance/data/acts/act1/act.json` — куэ объявлено, но акт его ни разу не просит: 5 из 65 — это Candidates в звуковой смете, не ошибка

### I-STAGE-MISSING — 1 (справка)
- `Assets/Rezonance/Data/act1.stage.json` — сайдкар не найден: режиссуру решает только правило движка (см. W-STAGE-INHERITED)

### I-VOICE-CLAMP — 1 (справка)
- `Assets/Rezonance/Resources/Rezonance/data/acts/act1/act.json` — персонаж «gloria»: корень 200 прижимается к 95 (окно 52…95)

### W-ART-GAP — 3 (проходит, но видно)
- `Assets/Rezonance/Resources/Rezonance/data/acts/act1/act.json` — лиц, запрошенных актом и отсутствующих на диске: 18 из 20 (первые: por_agata_angry, por_agata_calm, por_agata_cold, por_agata_serious, por_agata_soft, por_agata_tired) — смета: node Tools/vn_art_gap.cjs
- `Assets/Rezonance/Resources/Rezonance/data/acts/act1/act.json` — фонов запрошенных и отсутствующих на диске: 48 из 52 (первые: bg_anneks-14, bg_anneks-14_aftermath, bg_anneks-corridor, bg_anneks-corridor_alarm, bg_arhiv, bg_avtoklinika)
- `Assets/Rezonance/Resources/Rezonance/data/acts/act1/act.json` — куэ из audioCues без wav-файла: 65 из 65 (первые: amb_cell-roomtone, amb_checkpoint_queue, amb_clinic_queue, amb_club_roomtone, amb_drip-metal)

### W-COND-UNBOUND — 158 (проходит, но видно)
- `act1.oshibka-pokhozhaya-na-shans.chto-proiskhodit.c001` — условие без expr («Если Вы уже рвали руку:»), движок считает его ложью
- `act1.oshibka-pokhozhaya-na-shans.chto-proiskhodit.r003` — условие без expr («Если Вы уже рвали руку:»), движок считает его ложью, а узел не Conditional
- `act1.oshibka-pokhozhaya-na-shans.mogu-idem.c001` — условие без expr («Если Вы рвали руку:»), движок считает его ложью
- `act1.oshibka-pokhozhaya-na-shans.mogu-idem.r003` — условие без expr («Если Вы рвали руку:»), движок считает его ложью, а узел не Conditional
- `act1.oshibka-pokhozhaya-na-shans.mogu-idem.c002` — условие без expr («Если Вы ждали фиксатор:»), движок считает его ложью
- `act1.oshibka-pokhozhaya-na-shans.mogu-idem.r005` — условие без expr («Если Вы ждали фиксатор:»), движок считает его ложью, а узел не Conditional
- `act1.oshibka-pokhozhaya-na-shans.v-koridor.c001` — условие без expr («Если Вы рвали руку:»), движок считает его ложью
- `act1.oshibka-pokhozhaya-na-shans.v-koridor.r002` — условие без expr («Если Вы рвали руку:»), движок считает его ложью, а узел не Conditional
- `act1.imya-kotorogo-net.idti-pryamo-pod-opuskayuschuyusya-stvorku.c001` — условие без expr («Если Вы рвали руку:»), движок считает его ложью
- `act1.imya-kotorogo-net.idti-pryamo-pod-opuskayuschuyusya-stvorku.r003` — условие без expr («Если Вы рвали руку:»), движок считает его ложью, а узел не Conditional
- `act1.imya-kotorogo-net.svernut-v-smezhnyy-prokhod.c001` — условие без expr («Если Вы рвали руку:»), движок считает его ложью
- `act1.imya-kotorogo-net.svernut-v-smezhnyy-prokhod.r002` — условие без expr («Если Вы рвали руку:»), движок считает его ложью, а узел не Conditional
- … ещё 146 (полный список: `--all-ids`)

### W-STAGE-INHERITED — 1 (проходит, но видно)
- `Assets/Rezonance/Resources/Rezonance/data/acts/act1/act.json` — строк, где режиссуру решил не человек, а правило движка: 5113 (первые: act1.belaya-komnata.intro.n001… — face+back+state; act1.belaya-komnata.intro.r001… — face+back+sfx+state; act1.belaya-komnata.intro.n002… — face+back+state; act1.belaya-komnata.intro.n003… — face+back+sfx+state; act1.belaya-komnata.intro.r002… — face+back+state; act1.belaya-komnata.intro.d001… — face+back+sfx+state; act1.belaya-komnata.intro.d005… — face+back+state; act1.belaya-komnata.intro.iv001… — face+back+sfx+state) — это список того, что стоит посмотреть глазами (§14)

### W-VOICE-COVERAGE — 2 (проходит, но видно)
- `Assets/Rezonance/Resources/Rezonance/data/acts/act1/act.json` — персонаж «devushka»: в ростере нет строки с инструментом — голос берётся из кодовой таблицы партитуры (§11)
- `Assets/Rezonance/Resources/Rezonance/data/acts/act1/act.json` — персонаж «vtoroy-golos»: в ростере нет строки с инструментом — голос берётся из кодовой таблицы партитуры (§11)

## Чеклист незаполненного (§18 п.1)

Строки сгруппированы **диапазонами**: у всех строк диапазона незаполнено одно и то же, поэтому одно
решение сайдкара (одна клетка `lines` с `id` либо пара `from`/`to`) закрывает весь диапазон. Слоты:
`face` — лицо, `back` — фон, `sfx` — звук строки, `cond` — условие, `state` — запись состояния.

| # | сцена | ветка | строк | слоты | первый id | последний id |
| --- | --- | --- | --- | --- | --- | --- |
| 1 | belaya-komnata | intro | 1 | face+back+state | `act1.belaya-komnata.intro.n001` | `act1.belaya-komnata.intro.n001` |
| 2 | belaya-komnata | intro | 1 | face+back+sfx+state | `act1.belaya-komnata.intro.r001` | `act1.belaya-komnata.intro.r001` |
| 3 | belaya-komnata | intro | 1 | face+back+state | `act1.belaya-komnata.intro.n002` | `act1.belaya-komnata.intro.n002` |
| 4 | belaya-komnata | intro | 5 | face+back+sfx+state | `act1.belaya-komnata.intro.n003` | `act1.belaya-komnata.intro.n006` |
| 5 | belaya-komnata | intro | 1 | face+back+state | `act1.belaya-komnata.intro.r002` | `act1.belaya-komnata.intro.r002` |
| 6 | belaya-komnata | intro | 4 | face+back+sfx+state | `act1.belaya-komnata.intro.d001` | `act1.belaya-komnata.intro.d004` |
| 7 | belaya-komnata | intro | 2 | face+back+state | `act1.belaya-komnata.intro.d005` | `act1.belaya-komnata.intro.r003` |
| 8 | belaya-komnata | intro | 2 | face+back+sfx+state | `act1.belaya-komnata.intro.iv001` | `act1.belaya-komnata.intro.r004` |
| 9 | belaya-komnata | intro | 1 | face+back+state | `act1.belaya-komnata.intro.r005` | `act1.belaya-komnata.intro.r005` |
| 10 | belaya-komnata | intro | 2 | face+back+sfx+state | `act1.belaya-komnata.intro.d006` | `act1.belaya-komnata.intro.m001` |
| 11 | belaya-komnata | chto-vy-mne-vveli | 4 | face+back+sfx+state | `act1.belaya-komnata.chto-vy-mne-vveli.d001` | `act1.belaya-komnata.chto-vy-mne-vveli.d004` |
| 12 | belaya-komnata | chto-vy-mne-vveli | 1 | face+back+state | `act1.belaya-komnata.chto-vy-mne-vveli.r001` | `act1.belaya-komnata.chto-vy-mne-vveli.r001` |
| 13 | belaya-komnata | chto-vy-mne-vveli | 6 | face+back+sfx+state | `act1.belaya-komnata.chto-vy-mne-vveli.st001` | `act1.belaya-komnata.chto-vy-mne-vveli.d009` |
| 14 | belaya-komnata | chto-vy-mne-vveli | 1 | face+back+state | `act1.belaya-komnata.chto-vy-mne-vveli.r002` | `act1.belaya-komnata.chto-vy-mne-vveli.r002` |
| 15 | belaya-komnata | chto-vy-mne-vveli | 1 | face+back+sfx+state | `act1.belaya-komnata.chto-vy-mne-vveli.iv001` | `act1.belaya-komnata.chto-vy-mne-vveli.iv001` |
| 16 | belaya-komnata | skolko-ya-zdes | 5 | face+back+sfx+state | `act1.belaya-komnata.skolko-ya-zdes.d001` | `act1.belaya-komnata.skolko-ya-zdes.d005` |
| 17 | belaya-komnata | skolko-ya-zdes | 2 | face+back+state | `act1.belaya-komnata.skolko-ya-zdes.r001` | `act1.belaya-komnata.skolko-ya-zdes.r002` |
| 18 | belaya-komnata | skolko-ya-zdes | 1 | face+back+sfx+state | `act1.belaya-komnata.skolko-ya-zdes.r003` | `act1.belaya-komnata.skolko-ya-zdes.r003` |
| 19 | belaya-komnata | popytatsya-proiznesti-imya | 4 | face+back+sfx+state | `act1.belaya-komnata.popytatsya-proiznesti-imya.r001` | `act1.belaya-komnata.popytatsya-proiznesti-imya.iv001` |
| 20 | belaya-komnata | popytatsya-proiznesti-imya | 1 | face+back+state | `act1.belaya-komnata.popytatsya-proiznesti-imya.r003` | `act1.belaya-komnata.popytatsya-proiznesti-imya.r003` |
| 21 | belaya-komnata | popytatsya-proiznesti-imya | 4 | face+back+sfx+state | `act1.belaya-komnata.popytatsya-proiznesti-imya.d002` | `act1.belaya-komnata.popytatsya-proiznesti-imya.r004` |
| 22 | belaya-komnata | popytatsya-proiznesti-imya | 1 | face+back+state | `act1.belaya-komnata.popytatsya-proiznesti-imya.r005` | `act1.belaya-komnata.popytatsya-proiznesti-imya.r005` |
| 23 | belaya-komnata | molchat | 1 | face+back+sfx+state | `act1.belaya-komnata.molchat.d001` | `act1.belaya-komnata.molchat.d001` |
| 24 | belaya-komnata | molchat | 1 | face+back+state | `act1.belaya-komnata.molchat.r001` | `act1.belaya-komnata.molchat.r001` |
| 25 | belaya-komnata | molchat | 2 | face+back+sfx+state | `act1.belaya-komnata.molchat.d002` | `act1.belaya-komnata.molchat.d003` |
| 26 | belaya-komnata | molchat | 2 | face+back+state | `act1.belaya-komnata.molchat.r002` | `act1.belaya-komnata.molchat.r003` |
| 27 | belaya-komnata | obschiy-final-protsedury | 10 | face+back+sfx+state | `act1.belaya-komnata.obschiy-final-protsedury.r001` | `act1.belaya-komnata.obschiy-final-protsedury.r003` |
| 28 | belaya-komnata | obschiy-final-protsedury | 1 | face+back+state | `act1.belaya-komnata.obschiy-final-protsedury.r004` | `act1.belaya-komnata.obschiy-final-protsedury.r004` |
| 29 | belaya-komnata | obschiy-final-protsedury | 1 | face+back+sfx+state | `act1.belaya-komnata.obschiy-final-protsedury.st001` | `act1.belaya-komnata.obschiy-final-protsedury.st001` |
| 30 | oshibka-pokhozhaya-na-shans | intro | 1 | face+back+state | `act1.oshibka-pokhozhaya-na-shans.intro.n001` | `act1.oshibka-pokhozhaya-na-shans.intro.n001` |
| 31 | oshibka-pokhozhaya-na-shans | intro | 3 | face+back+sfx+state | `act1.oshibka-pokhozhaya-na-shans.intro.d001` | `act1.oshibka-pokhozhaya-na-shans.intro.d003` |
| 32 | oshibka-pokhozhaya-na-shans | intro | 4 | face+back+state | `act1.oshibka-pokhozhaya-na-shans.intro.r001` | `act1.oshibka-pokhozhaya-na-shans.intro.r004` |
| 33 | oshibka-pokhozhaya-na-shans | intro | 2 | face+back+sfx+state | `act1.oshibka-pokhozhaya-na-shans.intro.iv001` | `act1.oshibka-pokhozhaya-na-shans.intro.m001` |
| 34 | oshibka-pokhozhaya-na-shans | chto-proiskhodit | 2 | face+back+sfx+state | `act1.oshibka-pokhozhaya-na-shans.chto-proiskhodit.d001` | `act1.oshibka-pokhozhaya-na-shans.chto-proiskhodit.d002` |
| 35 | oshibka-pokhozhaya-na-shans | chto-proiskhodit | 1 | face+back+state | `act1.oshibka-pokhozhaya-na-shans.chto-proiskhodit.r001` | `act1.oshibka-pokhozhaya-na-shans.chto-proiskhodit.r001` |
| 36 | oshibka-pokhozhaya-na-shans | chto-proiskhodit | 2 | face+back+sfx+state | `act1.oshibka-pokhozhaya-na-shans.chto-proiskhodit.d003` | `act1.oshibka-pokhozhaya-na-shans.chto-proiskhodit.r002` |
| 37 | oshibka-pokhozhaya-na-shans | chto-proiskhodit | 1 | face+back+sfx+cond+state | `act1.oshibka-pokhozhaya-na-shans.chto-proiskhodit.c001` | `act1.oshibka-pokhozhaya-na-shans.chto-proiskhodit.c001` |
| 38 | oshibka-pokhozhaya-na-shans | chto-proiskhodit | 1 | face+back+state | `act1.oshibka-pokhozhaya-na-shans.chto-proiskhodit.r003` | `act1.oshibka-pokhozhaya-na-shans.chto-proiskhodit.r003` |
| 39 | oshibka-pokhozhaya-na-shans | kto-nibud-menya-slyshit | 2 | face+back+state | `act1.oshibka-pokhozhaya-na-shans.kto-nibud-menya-slyshit.r001` | `act1.oshibka-pokhozhaya-na-shans.kto-nibud-menya-slyshit.d001` |
| 40 | oshibka-pokhozhaya-na-shans | kto-nibud-menya-slyshit | 3 | face+back+sfx+state | `act1.oshibka-pokhozhaya-na-shans.kto-nibud-menya-slyshit.r002` | `act1.oshibka-pokhozhaya-na-shans.kto-nibud-menya-slyshit.r003` |
| 41 | oshibka-pokhozhaya-na-shans | rvanut-levuyu-ruku | 2 | face+back+sfx+state | `act1.oshibka-pokhozhaya-na-shans.rvanut-levuyu-ruku.r001` | `act1.oshibka-pokhozhaya-na-shans.rvanut-levuyu-ruku.r002` |
| 42 | oshibka-pokhozhaya-na-shans | rvanut-levuyu-ruku | 1 | face+back+state | `act1.oshibka-pokhozhaya-na-shans.rvanut-levuyu-ruku.r003` | `act1.oshibka-pokhozhaya-na-shans.rvanut-levuyu-ruku.r003` |
| 43 | oshibka-pokhozhaya-na-shans | zhdat-poka-fiksator-otpustit-sam | 1 | face+back+state | `act1.oshibka-pokhozhaya-na-shans.zhdat-poka-fiksator-otpustit-sam.r001` | `act1.oshibka-pokhozhaya-na-shans.zhdat-poka-fiksator-otpustit-sam.r001` |
| 44 | oshibka-pokhozhaya-na-shans | zhdat-poka-fiksator-otpustit-sam | 2 | face+back+sfx+state | `act1.oshibka-pokhozhaya-na-shans.zhdat-poka-fiksator-otpustit-sam.r002` | `act1.oshibka-pokhozhaya-na-shans.zhdat-poka-fiksator-otpustit-sam.r003` |
| 45 | oshibka-pokhozhaya-na-shans | zhdat-poka-fiksator-otpustit-sam | 1 | face+back+state | `act1.oshibka-pokhozhaya-na-shans.zhdat-poka-fiksator-otpustit-sam.r004` | `act1.oshibka-pokhozhaya-na-shans.zhdat-poka-fiksator-otpustit-sam.r004` |
| 46 | oshibka-pokhozhaya-na-shans | otvlech-nablyudateley | 2 | face+back+sfx+state | `act1.oshibka-pokhozhaya-na-shans.otvlech-nablyudateley.d001` | `act1.oshibka-pokhozhaya-na-shans.otvlech-nablyudateley.d002` |
| 47 | oshibka-pokhozhaya-na-shans | otvlech-nablyudateley | 4 | face+back+state | `act1.oshibka-pokhozhaya-na-shans.otvlech-nablyudateley.d003` | `act1.oshibka-pokhozhaya-na-shans.otvlech-nablyudateley.r002` |
| 48 | oshibka-pokhozhaya-na-shans | obschiy-final-pobega | 1 | face+back+state | `act1.oshibka-pokhozhaya-na-shans.obschiy-final-pobega.r001` | `act1.oshibka-pokhozhaya-na-shans.obschiy-final-pobega.r001` |
| 49 | oshibka-pokhozhaya-na-shans | obschiy-final-pobega | 3 | back+sfx+state | `act1.oshibka-pokhozhaya-na-shans.obschiy-final-pobega.d001` | `act1.oshibka-pokhozhaya-na-shans.obschiy-final-pobega.d003` |
| 50 | oshibka-pokhozhaya-na-shans | obschiy-final-pobega | 1 | back+state | `act1.oshibka-pokhozhaya-na-shans.obschiy-final-pobega.r002` | `act1.oshibka-pokhozhaya-na-shans.obschiy-final-pobega.r002` |
| 51 | oshibka-pokhozhaya-na-shans | obschiy-final-pobega | 1 | face+back+state | `act1.oshibka-pokhozhaya-na-shans.obschiy-final-pobega.r003` | `act1.oshibka-pokhozhaya-na-shans.obschiy-final-pobega.r003` |
| 52 | oshibka-pokhozhaya-na-shans | obschiy-final-pobega | 2 | back+sfx+state | `act1.oshibka-pokhozhaya-na-shans.obschiy-final-pobega.d004` | `act1.oshibka-pokhozhaya-na-shans.obschiy-final-pobega.d005` |
| 53 | oshibka-pokhozhaya-na-shans | obschiy-final-pobega | 1 | face+back+sfx+state | `act1.oshibka-pokhozhaya-na-shans.obschiy-final-pobega.m001` | `act1.oshibka-pokhozhaya-na-shans.obschiy-final-pobega.m001` |
| 54 | oshibka-pokhozhaya-na-shans | kak-tebya-zovut | 3 | back+sfx+state | `act1.oshibka-pokhozhaya-na-shans.kak-tebya-zovut.d001` | `act1.oshibka-pokhozhaya-na-shans.kak-tebya-zovut.d003` |
| 55 | oshibka-pokhozhaya-na-shans | kak-tebya-zovut | 1 | face+back+sfx+state | `act1.oshibka-pokhozhaya-na-shans.kak-tebya-zovut.r001` | `act1.oshibka-pokhozhaya-na-shans.kak-tebya-zovut.r001` |
| 56 | oshibka-pokhozhaya-na-shans | kak-tebya-zovut | 1 | back+sfx+state | `act1.oshibka-pokhozhaya-na-shans.kak-tebya-zovut.d004` | `act1.oshibka-pokhozhaya-na-shans.kak-tebya-zovut.d004` |
| 57 | oshibka-pokhozhaya-na-shans | kak-tebya-zovut | 1 | face+back+sfx+state | `act1.oshibka-pokhozhaya-na-shans.kak-tebya-zovut.r002` | `act1.oshibka-pokhozhaya-na-shans.kak-tebya-zovut.r002` |
| 58 | oshibka-pokhozhaya-na-shans | kak-tebya-zovut | 1 | back+sfx+state | `act1.oshibka-pokhozhaya-na-shans.kak-tebya-zovut.d005` | `act1.oshibka-pokhozhaya-na-shans.kak-tebya-zovut.d005` |
| 59 | oshibka-pokhozhaya-na-shans | chto-so-mnoy-delali | 3 | back+sfx+state | `act1.oshibka-pokhozhaya-na-shans.chto-so-mnoy-delali.d001` | `act1.oshibka-pokhozhaya-na-shans.chto-so-mnoy-delali.d003` |
| 60 | oshibka-pokhozhaya-na-shans | chto-so-mnoy-delali | 1 | face+back+sfx+state | `act1.oshibka-pokhozhaya-na-shans.chto-so-mnoy-delali.r001` | `act1.oshibka-pokhozhaya-na-shans.chto-so-mnoy-delali.r001` |
| … | | | | ещё 2752 диапазонов, всего 2812 | | |

**Итого по слотам:** `back` 5174 · `cond` 79 · `face` 1439 · `sfx` 4027 · `state` 5162

Полный список диапазонов по id — `Reports/act_slots.tsv` (одна строка = диапазон, колонки: акт, сцена,
ветка, число строк, слоты, первый id, последний id). Это вход для того, кто заполняет сайдкар: id из
него не могут быть выдуманы, потому что они взяты из собранного скелета (§17 п.1).

## Порядок слияния (§17 п.2, исправленный)

1. значение, написанное автором в читаемом источнике (текст строки, её явные поля);
2. сайдкар `не найден`;
3. правило генератора/движка (§8: унаследованное лицо, фон сцены, куэ по слову в тексте);
4. ручные клетки Unity-ассетов — и только для голоса, инструмента и чатового лица (§11).

Всё, что генератор подсмотрел из таблиц постановки (overlay/speaker map), — пункт 3, а не пункт 1:
сайдкар его перебивает. Иначе ручная режиссура была бы невозможна в принципе.

- узлов, закрытых сайдкаре: 0
- узлов, где решает правило движка (W-STAGE-INHERITED): 5113
- конфликтов сайдкара с собранным актом: 0
  - пусто

*Сгенерировано `Tools/vn_act_validate.cjs`. Отчёт — не часть контента: здесь живут время прогона и всё неточное.*
