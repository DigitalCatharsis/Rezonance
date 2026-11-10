# Реальный банк голосов — что запечено и из чего

Файл генерируется заново менюшкой `Rezonance/Voice/Bake Real Voice Bank` на каждой
запекке, править его руками смысла нет: правят таблицы выбора в
`Assets/Rezonance/Editor/Tools/VNVoiceLab.cs` (`FamilyTechnique`, `DynamicRank`,
`LengthRankPerArt`).

Пак: `E:/Study/Unity/Rezonance/SamplePack`

## bass — double-bass

Папка `E:/Study/Unity/Rezonance/SamplePack/double bass`, допустимая техника: arco-normal. Окно инструмента 28…71 (44 нот на артикуляцию).

| артикуляция | нота | мс | источник | сдвиг | пик | RMS | RMS синта / почему не запись |
|---|---|---|---|---|---|---|---|
| mellow | E1 (28) | 239 | `double-bass_E1_1_piano_arco-normal` | 0 | 0,139 | 0,0662 | 0,0817 |
| mellow | C2 (36) | 239 | `double-bass_C2_1_mezzo-piano_arco-normal` | 0 | 0,521 | 0,2564 | 0,0776 |
| mellow | Gs2 (44) | 239 | `double-bass_Gs2_1_mezzo-piano_arco-normal` | 0 | 0,378 | 0,1483 | 0,0770 |
| mellow | E3 (52) | 239 | `double-bass_E3_1_mezzo-piano_arco-normal` | 0 | 0,072 | 0,0210 | 0,0736 |
| mellow | C4 (60) | 239 | `double-bass_C4_1_mezzo-piano_arco-normal` | 0 | 0,210 | 0,0779 | 0,0745 |
| mellow | Gs4 (68) | 239 | `double-bass_G4_1_mezzo-piano_arco-normal` | +1 | 0,078 | 0,0276 | 0,0754 |

*mellow: 44 нот из записанных (5 подстроены по высоте), 0 отвергнуто и взято из синта, 0 не было в паке. Громкость группы 0,0761 при цели 0,0761, множитель 1,327x, колено лимитера 0,720 (задели 0 нот), живая динамика внутри группы 0,0155…0,2564.*

| plain | E1 (28) | 180 | `double-bass_E1_05_mezzo-forte_arco-normal` | 0 | 0,175 | 0,0729 | 0,0887 |
| plain | C2 (36) | 180 | `double-bass_C2_05_mezzo-forte_arco-normal` | 0 | 0,371 | 0,1904 | 0,0835 |
| plain | Gs2 (44) | 180 | `double-bass_Gs2_05_mezzo-forte_arco-normal` | 0 | 0,285 | 0,1398 | 0,0811 |
| plain | E3 (52) | 180 | `double-bass_E3_05_mezzo-forte_arco-normal` | 0 | 0,080 | 0,0252 | 0,0782 |
| plain | C4 (60) | 180 | `double-bass_C4_05_mezzo-forte_arco-normal` | 0 | 0,312 | 0,1247 | 0,0743 |
| plain | Gs4 (68) | 180 | `double-bass_G4_05_mezzo-forte_arco-normal` | +1 | 0,206 | 0,0700 | 0,0786 |

*plain: 44 нот из записанных (5 подстроены по высоте), 0 отвергнуто и взято из синта, 0 не было в паке. Громкость группы 0,0799 при цели 0,0799, множитель 0,845x, колено лимитера 0,792 (задели 0 нот), живая динамика внутри группы 0,0183…0,1904.*

| sharp | E1 (28) | 119 | `double-bass_E1_025_fortissimo_arco-normal` | 0 | 0,211 | 0,0905 | 0,0943 |
| sharp | As1 (34) | 120 | `vo_bass_34_sharp.wav` | синт | — | — | нота не читается (саподобие 0,29) |
| sharp | C2 (36) | 119 | `double-bass_C2_05_fortissimo_arco-normal` | 0 | 0,235 | 0,0958 | 0,0915 |
| sharp | Gs2 (44) | 119 | `double-bass_Gs2_025_fortissimo_arco-normal` | 0 | 0,224 | 0,1100 | 0,0839 |
| sharp | E3 (52) | 119 | `double-bass_E3_025_fortissimo_arco-normal` | 0 | 0,218 | 0,0798 | 0,0815 |
| sharp | C4 (60) | 119 | `double-bass_C4_025_fortissimo_arco-normal` | 0 | 0,221 | 0,1076 | 0,0746 |
| sharp | Gs4 (68) | 119 | `double-bass_G4_025_fortissimo_arco-normal` | +1 | 0,232 | 0,0857 | 0,0802 |

*sharp: 43 нот из записанных (5 подстроены по высоте), 1 отвергнуто и взято из синта, 0 не было в паке. Громкость группы 0,0840 при цели 0,0843, множитель 0,496x, колено лимитера 0,850 (задели 0 нот), живая динамика внутри группы 0,0354…0,1148.*


## nylon — guitar

Папка `E:/Study/Unity/Rezonance/SamplePack/guitar`, допустимая техника: normal. Окно инструмента 45…88 (44 нот на артикуляцию).

| артикуляция | нота | мс | источник | сдвиг | пик | RMS | RMS синта / почему не запись |
|---|---|---|---|---|---|---|---|
| mellow | A2 (45) | 239 | `guitar_A2_very-long_piano_normal` | 0 | 0,205 | 0,0604 | 0,0718 |
| mellow | F3 (53) | 239 | `guitar_F3_very-long_piano_normal` | 0 | 0,094 | 0,0337 | 0,0686 |
| mellow | Cs4 (61) | 239 | `guitar_Cs4_very-long_forte_normal` | 0 | 0,328 | 0,0990 | 0,0674 |
| mellow | A4 (69) | 239 | `guitar_A4_very-long_piano_normal` | 0 | 0,242 | 0,0888 | 0,0692 |
| mellow | F5 (77) | 239 | `guitar_E5_very-long_piano_normal` | +1 | 0,133 | 0,0348 | 0,0668 |
| mellow | Cs6 (85) | 239 | `guitar_C6_very-long_piano_normal` | +1 | 0,298 | 0,0895 | 0,0678 |

*mellow: 44 нот из записанных (12 подстроены по высоте), 0 отвергнуто и взято из синта, 0 не было в паке. Громкость группы 0,0671 при цели 0,0671, множитель 2,908x, колено лимитера 0,720 (задели 0 нот), живая динамика внутри группы 0,0184…0,1431.*

| plain | A2 (45) | 180 | `guitar_A2_very-long_forte_normal` | 0 | 0,257 | 0,0677 | 0,0726 |
| plain | F3 (53) | 180 | `guitar_F3_very-long_forte_normal` | 0 | 0,165 | 0,0630 | 0,0681 |
| plain | Cs4 (61) | 180 | `guitar_Cs4_very-long_forte_normal` | 0 | 0,199 | 0,0653 | 0,0642 |
| plain | A4 (69) | 180 | `guitar_A4_very-long_forte_normal` | 0 | 0,242 | 0,0889 | 0,0683 |
| plain | F5 (77) | 180 | `guitar_E5_very-long_forte_normal` | +1 | 0,130 | 0,0365 | 0,0663 |
| plain | Cs6 (85) | 180 | `guitar_C6_very-long_piano_normal` | +1 | 0,181 | 0,0609 | 0,0685 |

*plain: 44 нот из записанных (12 подстроены по высоте), 0 отвергнуто и взято из синта, 0 не было в паке. Громкость группы 0,0657 при цели 0,0657, множитель 1,766x, колено лимитера 0,792 (задели 0 нот), живая динамика внутри группы 0,0273…0,1113.*

| sharp | A2 (45) | 119 | `guitar_A2_very-long_forte_normal` | 0 | 0,235 | 0,0704 | 0,0723 |
| sharp | F3 (53) | 119 | `guitar_F3_very-long_forte_normal` | 0 | 0,149 | 0,0587 | 0,0688 |
| sharp | Cs4 (61) | 119 | `guitar_Cs4_very-long_forte_normal` | 0 | 0,183 | 0,0657 | 0,0660 |
| sharp | A4 (69) | 119 | `guitar_A4_very-long_forte_normal` | 0 | 0,221 | 0,0904 | 0,0674 |
| sharp | F5 (77) | 119 | `guitar_E5_very-long_forte_normal` | +1 | 0,119 | 0,0380 | 0,0631 |
| sharp | Cs6 (85) | 119 | `guitar_C6_very-long_piano_normal` | +1 | 0,166 | 0,0631 | 0,0662 |

*sharp: 44 нот из записанных (12 подстроены по высоте), 0 отвергнуто и взято из синта, 0 не было в паке. Громкость группы 0,0657 при цели 0,0657, множитель 1,618x, колено лимитера 0,850 (задели 0 нот), живая динамика внутри группы 0,0283…0,1091.*


## ukulele — mandolin

Папка `E:/Study/Unity/Rezonance/SamplePack/mandolin`, допустимая техника: normal. Окно инструмента 52…95 (44 нот на артикуляцию).

| артикуляция | нота | мс | источник | сдвиг | пик | RMS | RMS синта / почему не запись |
|---|---|---|---|---|---|---|---|
| mellow | E3 (52) | 239 | `mandolin_G3_very-long_piano_normal` | -3 | 0,150 | 0,0335 | 0,0585 |
| mellow | C4 (60) | 239 | `mandolin_C4_very-long_piano_normal` | 0 | 0,150 | 0,0364 | 0,0595 |
| mellow | Gs4 (68) | 239 | `mandolin_Gs4_very-long_piano_normal` | 0 | 0,266 | 0,0437 | 0,0555 |
| mellow | E5 (76) | 239 | `mandolin_E5_very-long_piano_normal` | 0 | 0,262 | 0,0441 | 0,0563 |
| mellow | C6 (84) | 239 | `mandolin_C6_very-long_piano_normal` | 0 | 0,322 | 0,0552 | 0,0536 |
| mellow | Gs6 (92) | 239 | `mandolin_Gs6_very-long_piano_normal` | 0 | 0,378 | 0,0425 | 0,0550 |

*mellow: 44 нот из записанных (6 подстроены по высоте), 0 отвергнуто и взято из синта, 0 не было в паке. Громкость группы 0,0558 при цели 0,0558, множитель 1,855x, колено лимитера 0,720 (задели 1 нот), живая динамика внутри группы 0,0323…0,1626.*

| plain | E3 (52) | 180 | `mandolin_G3_very-long_piano_normal` | -3 | 0,127 | 0,0297 | 0,0552 |
| plain | C4 (60) | 180 | `mandolin_C4_very-long_piano_normal` | 0 | 0,127 | 0,0333 | 0,0539 |
| plain | Gs4 (68) | 180 | `mandolin_Gs4_very-long_piano_normal` | 0 | 0,225 | 0,0419 | 0,0494 |
| plain | E5 (76) | 180 | `mandolin_E5_very-long_piano_normal` | 0 | 0,222 | 0,0416 | 0,0523 |
| plain | C6 (84) | 180 | `mandolin_C6_very-long_piano_normal` | 0 | 0,273 | 0,0535 | 0,0503 |
| plain | Gs6 (92) | 180 | `mandolin_Gs6_very-long_piano_normal` | 0 | 0,320 | 0,0403 | 0,0515 |

*plain: 44 нот из записанных (6 подстроены по высоте), 0 отвергнуто и взято из синта, 0 не было в паке. Громкость группы 0,0524 при цели 0,0524, множитель 1,572x, колено лимитера 0,792 (задели 1 нот), живая динамика внутри группы 0,0287…0,1583.*

| sharp | E3 (52) | 119 | `mandolin_G3_very-long_piano_normal` | -3 | 0,108 | 0,0266 | 0,0546 |
| sharp | C4 (60) | 119 | `mandolin_C4_very-long_piano_normal` | 0 | 0,108 | 0,0308 | 0,0518 |
| sharp | Gs4 (68) | 119 | `mandolin_Gs4_very-long_piano_normal` | 0 | 0,191 | 0,0413 | 0,0471 |
| sharp | E5 (76) | 119 | `mandolin_E5_very-long_piano_normal` | 0 | 0,189 | 0,0416 | 0,0522 |
| sharp | C6 (84) | 119 | `mandolin_C6_very-long_piano_normal` | 0 | 0,232 | 0,0545 | 0,0486 |
| sharp | Gs6 (92) | 119 | `mandolin_Gs6_very-long_piano_normal` | 0 | 0,272 | 0,0394 | 0,0503 |

*sharp: 44 нот из записанных (6 подстроены по высоте), 0 отвергнуто и взято из синта, 0 не было в паке. Громкость группы 0,0505 при цели 0,0505, множитель 1,334x, колено лимитера 0,850 (задели 0 нот), живая динамика внутри группы 0,0253…0,1609.*


