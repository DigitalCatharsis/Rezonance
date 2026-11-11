# REZONANCE — сборка акта в формат v2

- прогон (UTC): 2026-11-11T19:40:05.472Z
- режим: --from-v1 · акт: act1
- источник текста: Resonance_ACT_1_Readable_V9.md · sha256 1beb3c3b40145404268160f8e5d75ddfdcf6f50e24d873e7009103ba76fa9dbd
- результат: Assets/Rezonance/Resources/Rezonance/data/acts/act1 (63 файлов сцен, 51.0 KiB act.json)
- contentSha: 1a89d4cb6c38262f0b7d5d4873fb02e108793be0e993ae98f0489fc69d813cdb

## Счётчики (по собранному акту, то есть после сайдкара)
- nodes: 5174
- lines: 3039
- withFace: 3724
- inheritFace: 1437
- hideAllFace: 13
- backdropExplicit: 25
- backdropInherit: 5149
- sfxCues: 1535
- sfxDropped: 0
- silentNodes: 4027
- silentSpoken: 2725
- fx: 1
- scenesWithOpeningFx: 1
- conditions: 158
- unboundConditions: 154
- voiceEmpty: 198
- characterCount: 16
- revealCount: 3
- audioCueCount: 65
- locationCount: 52

## Выборы: кто решил поток

- потоки: advance 239 · return 165 · submenu 0 · back 0
- решило: скобка автора 0 · флаг v1 0 · правило вопроса 165 · молчание (advance) 239
- правило вернуло меню 165 пунктов · с обходом графа разошлось 165 (список — Reports/choices_act1.md)

### Значки
- speech: 178 — слово: спросить / ответить
- hand: 48 — руками: сделать / проверить
- walk: 36 — куда идём
- fist: 29 — давление или сила
- heart: 19 — сближение / починить контакт
- mask: 17 — молчание / увод темы
- scale: 15 — принцип, цена, риск
- eye: 14 — скрытность / обход
- door: 13 — закрыть разговор / уйти
- coin: 9 — заплатить / обменять / пройти
- go: 9 — согласиться: действие / идём дальше
- halt: 6 — отказаться: не делать / отложить
- user: 6 — за другого / о себе
- clock: 5 — выбор момента

## Сайдкар режиссуры (§17)

- файл: `E:/Study/Unity/Rezonance/Assets/Rezonance/Data/act1.stage.json` · применено клеток: 16 · не применено: 0 · состояний объявлено: 2

### Что решил человек
- scene act1.oshibka-pokhozhaya-na-shans → openingFx fx.dim-half
- branch act1.oshibka-pokhozhaya-na-shans.v-koridor → 11 строк (лицо/фон по правилу ветки)
- line act1.belaya-komnata.intro.n001
- line act1.belaya-komnata.intro.r001
- line act1.belaya-komnata.intro.st001
- line act1.belaya-komnata.intro.r003
- line act1.belaya-komnata.intro.d006
- line act1.oshibka-pokhozhaya-na-shans.rvanut-levuyu-ruku.r001
- line act1.oshibka-pokhozhaya-na-shans.zhdat-poka-fiksator-otpustit-sam.r001
- range act1.belaya-komnata.intro.n002…act1.belaya-komnata.intro.r005 → 14 строк
- choice act1.belaya-komnata.intro.m001-o3 → flow
- choice act1.kamera-s-narisovannoy-dveryu.obschiy-final.m001-o1 → badge
- condition act1.oshibka-pokhozhaya-na-shans.chto-proiskhodit.c001 → expr
- condition act1.oshibka-pokhozhaya-na-shans.mogu-idem.c001 → expr
- condition act1.oshibka-pokhozhaya-na-shans.mogu-idem.c002 → expr
- condition act1.oshibka-pokhozhaya-na-shans.v-koridor.c001 → expr

## REVEAL-NO-MEETING — раскрытия без момента встречи в этом акте

- `operator` (плашка «ГОЛОС ЗА СТЕКЛОМ», before.face = silhouette) → after nodeReached `act1.belaya-komnata.intro.d001`
  Плашка «ГОЛОС ЗА СТЕКЛОМ» ( aliases ростера: ГОЛОС ЗА СТЕКЛОМ, ЭКРАН, ТЕРМИНАЛ, ГОЛОС ЗА ДВЕРЬЮ, ГОЛОС ИЗ ТЕРМИНАЛА, ЭКРАН ПЕРЕДАТЧИКА, ГОЛОС СИСТЕМЫ). Канонической плашки «ОПЕРАТОР» в Акте I нет: после первого узла за стеклом в Акте I не меняется ничего: канонической плашки «ОПЕРАТОР» нет.
- `devushka` (плашка «ДЕВУШКА», before.face = silhouette) → after nodeReached `act1.kanifol.intro.r013`
  29 реплик в сцене «Канифоль»; за глаза её называют «девушка» и «незнакомка» (V9:318, V9:2671), имени акт не даёт. Плашка «НЕИЗВЕСТНАЯ» (V9:214) ведёт к тому же голосу — это тот же голос, что в белой комнате (V9:216 ↔ V9:2511), поэтому она внесена в алиасы и ведёт канонический голос, а не нового персонажа. after = узел признания 2511 («Голос чуть хриплый. Вы узнаёте его сразу: он звучал в белой комнате.») — единственная идентификация, которую даёт акт; имени она не даёт.
- `vtoroy-golos` (плашка «ВТОРОЙ ГОЛОС», before.face = silhouette) → after nodeReached `act1.belaya-komnata.intro.d002`
  11 реплик в «Белой комнате» и «Ошибке, похожей на шанс»; ни в ростере, ни в карте говорящих канонического id нет. Момент встречи в Акте I отсутствует: after указывает на ближайший канонический узел.

## Основания reveal-записей (цитаты читаемого файла)
- devushka / ДЕВУШКА:
  - V9:2511 «Голос чуть хриплый. Вы узнаёте его сразу: он звучал в белой комнате.»
  - V9:216 «Связь обрывается. Голос женский, незнакомый, без возраста. Вы не успеваете ничего спросить.»
- vtoroy-golos / ВТОРОЙ ГОЛОС:
  - V9:21 «ВТОРОЙ ГОЛОС: «Реагирует. Показатель выше предыдущего.»»
- operator: алиасы из `VNCharacterRoster.asset` (labels id `operator`) + `V9:2886, V9:7118, V9:8415 — слово «оператор» только в чужих репликах`

*Сгенерировано `Tools/vn_act_build.cjs`. В акте нет ни пути наружу, ни даты прогона.*
