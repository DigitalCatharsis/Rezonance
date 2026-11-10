# REZONANCE — сборка акта в формат v2

- прогон (UTC): 2026-11-10T16:48:24.358Z
- режим: --from-v1 · акт: act1
- источник текста: Resonance_ACT_1_Readable_V9.md · sha256 1beb3c3b40145404268160f8e5d75ddfdcf6f50e24d873e7009103ba76fa9dbd
- результат: Assets/Rezonance/Resources/Rezonance/data/acts/act1 (63 файлов сцен, 48.4 KiB act.json)
- contentSha: 5e426457e661f1a365c622b0daf00b15a8573d5d2a84ec6661b184ec8c2a87fd

## Счётчики
- nodes: 5174
- lines: 3039
- withFace: 3723
- inheritFace: 1439
- hideAllFace: 12
- backdropExplicit: 0
- backdropInherit: 5174
- sfxCues: 1660
- sfxDropped: 0
- silentNodes: 3984
- silentSpoken: 2706
- fx: 0
- conditions: 158
- unboundConditions: 158
- voiceEmpty: 199
- characterCount: 16
- revealCount: 3
- audioCueCount: 66
- locationCount: 52

## REVEAL-NO-MEETING — раскрытия без момента встречи в этом акте

- `operator` (плашка «ГОЛОС ЗА СТЕКЛОМ», before.face = silhouette) → after nodeReached `act1.belaya-komnata.intro.d001`
  Плашка «ГОЛОС ЗА СТЕКЛОМ» ( aliases ростера: ГОЛОС ЗА СТЕКЛОМ, ЭКРАН, ТЕРМИНАЛ, ГОЛОС ЗА ДВЕРЬЮ, ГОЛОС ИЗ ТЕРМИНАЛА, ЭКРАН ПЕРЕДАТЧИКА, ГОЛОС СИСТЕМЫ). Канонической плашки «ОПЕРАТОР» в Акте I нет: слово встречается только в чужих репликах (V9:2886, V9:7118, V9:8415) — после первого узла за стеклом nothing не меняется.
- `devushka` (плашка «ДЕВУШКА», before.face = silhouette) → after nodeReached `act1.kanifol.intro.r013`
  29 реплик в сцене «Канифоль»; за глаза её называют «девушка» и «незнакомка» (V9:318, V9:2671), имени акт не даёт. after = узел признания 2511 («Голос чуть хриплый. Вы узнаёте его сразу: он звучал в белой комнате.») — единственная идентификация, которую даёт акт; имени она не даёт.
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
