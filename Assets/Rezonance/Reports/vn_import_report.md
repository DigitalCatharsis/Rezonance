# REZONANCE - VN import report

- source: `Source/Resonance_ACT_1_Readable_V9.md`
- bytes: 963567, lines: 12433
- sha256: `1beb3c3b40145404268160f8e5d75ddfdcf6f50e24d873e7009103ba76fa9dbd`
- generated json: `Assets/Rezonance/Resources/Rezonance/data/act1.json` (formatVersion 1)
- imported at (UTC): 2026-11-10 00:13:25
- note: the timestamp is NOT inside the JSON; see the determinism section below.

## 1. Counters against the reference

| artifact | actual | expected (V9) |
| --- | ---: | ---: |
| scenes (`## `) | 63 | 63 ok |
| branches (`### ` + scene intros) | 521 | 521 ok |
| menu blocks | 111 | 111 ok |
| conditional markers | 79 | 79 ok |
| mini-game markers | 12 | 12 ok |
| source lines with backticks | 54 | 54 ok |
| nodes total | 5174 | - |
| screen text nodes | 60 | - |
| menu options | 404 | - |
| glossary entries | 25 | - |
| localization keys | 5803 | - |
| implicit scene-intro branches | 63 | - |
| fuzzy matched options | 13 | - |
| manually bound options | 32 | - |
| options authored as questions | 0 | - |
| question-shaped options awaiting a tick | 165 | - |

> ARCHITECTURE.md section 1 quotes 77 conditional markers while V9 has 79; the source wins, the document line is stale.

## 2. Determinism

- JSON byte-identical to the previous import; timestamp-free fingerprint identical (fingerprint 66051064c7d07abc)
- RU/EN table self-check (RuTableChecksum): 1468680 (119 canonical ui.* keys)
- node ids are derived from slugs and per-branch ordinals only, so editing a neighbour
  never shifts another id; all iterations walk lists in document order, never dictionaries.

## 3. Duplicate node ids

- none

## 4. Nodes with empty text

- none

## 5. Menu options without a branch

- none: every option resolves to a branch

## 6. Resume rule (branch after the last option)

- fallback (L800) act1.signal.intro.m001 Option group ends scene "Сигнал"; resume = act1.kamera-s-narisovannoy-dveryu.intro
- fallback (L1520) act1.kamera-s-narisovannoy-dveryu.obschiy-final.m001 Option group ends scene "Камера с нарисованной дверью"; resume = act1.chto-brosit-a-komu.intro
- fallback (L1818) act1.chto-brosit-a-komu.intro.m001 Option group ends scene "Что бросить, а кому"; resume = act1.dva-okhrannika.intro
- fallback (L2038) act1.dva-okhrannika.pomoch-ranenomu-perevernut-proverit-dykhanie.m001 Option group ends scene "Два охранника"; resume = act1.razgovor-kotoryy-nikto-ne-planiroval.intro
- fallback (L2167) act1.razgovor-kotoryy-nikto-ne-planiroval.intro.m001 Option group ends scene "Разговор, который никто не планировал"; resume = act1.snaruzhi.intro
- fallback (L2388) act1.snaruzhi.prikrytie-poprosit-pokazat-propusk-na-skaner.m001 Option group ends scene "Снаружи"; resume = act1.kanifol.intro
- fallback (L2765) act1.dve-tochki-nablyudeniya.intro.m001 Option group ends scene "Две точки наблюдения"; resume = act1.terminal-kotoryy-khochet-pomoch.intro
- fallback (L2990) act1.terminal-kotoryy-khochet-pomoch.tot-kto-sprashivaet-kuda-vy-toropites.m001 Option group ends scene "Терминал, который хочет помочь"; resume = act1.chelovek-kotoryy-ne-razgovarivaet-s-ekranom.intro
- fallback (L3141) act1.chelovek-kotoryy-ne-razgovarivaet-s-ekranom.tri-dorogi.m001 Option group ends scene "Человек, который не разговаривает с экраном"; resume = act1.beloe.intro
- fallback (L3434) act1.beloe.kto-takoy-posrednik.m001 Option group ends scene "«Белое»"; resume = act1.klub-yakor.intro
- fallback (L3997) act1.klub-yakor.poyti-k-drugomu-sluzhebnomu-vkhodu-i-dozhdatsya.m001 Option group ends scene "Клуб «Якорь»"; resume = act1.postavka.intro
- fallback (L4427) act1.postavka.vtoroy-zamok.m001 Option group ends scene "Поставка"; resume = act1.kladovaya-bez-okna.intro
- fallback (L4617) act1.kladovaya-bez-okna.intro.m001 Option group ends scene "Кладовая без окна"; resume = act1.komu-nadoelo-pervym.intro
- fallback (L5119) act1.komu-nadoelo-pervym.intro.m001 Option group ends scene "Кому надоело первым"; resume = act1.spor-o-noske.intro
- fallback (L5336) act1.paltsy-ne-razzhimayutsya.intro.m001 Option group ends scene "Пальцы не разжимаются"; resume = act1.utro-kotoroe-ne-dolzhno-bylo-nachatsya.intro
- fallback (L6402) act1.pod-gorodom.voprosy-u-vody.m001 Option group ends scene "Под городом"; resume = act1.kvitantsiya-za-vozdukh.intro
- fallback (L6844) act1.kvitantsiya-za-vozdukh.vstrecha-s-nikoy.m001 Option group ends scene "Квитанция за воздух"; resume = act1.vopros-kotoryy-nika-ne-khochet-slyshat.intro
- fallback (L7063) act1.vopros-kotoryy-nika-ne-khochet-slyshat.intro.m001 Option group ends scene "Вопрос, который Ника не хочет слышать"; resume = act1.rebenok-s-dvumya-profilyami.intro
- fallback (L7208) act1.rebenok-s-dvumya-profilyami.intro.m001 Option group ends scene "Ребёнок с двумя профилями"; resume = act1.marshrut-kotoryy-nikto-ne-podtverzhdal.intro
- fallback (L7461) act1.marshrut-kotoryy-nikto-ne-podtverzhdal.kto-pisal-etot-zhurnal.m001 Option group ends scene "Маршрут, который никто не подтверждал"; resume = act1.dver-za-kotoroy-zhdut.intro
- fallback (L7720) act1.dver-za-kotoroy-zhdut.dannye-peredatchika.m001 Option group ends scene "Дверь, за которой ждут"; resume = act1.istoriya-agaty-ne-ispoved-a-dopros.intro
- fallback (L7867) act1.istoriya-agaty-ne-ispoved-a-dopros.intro.m001 Option group ends scene "История Агаты: не исповедь, а допрос"; resume = act1.pochemu-za-agatoy-prishli.intro
- fallback (L7999) act1.pochemu-za-agatoy-prishli.intro.m001 Option group ends scene "Почему за Агатой пришли"; resume = act1.napadenie-cherez-okno.intro
- fallback (L8231) act1.napadenie-cherez-okno.on-saditsya-u-steny.m001 Option group ends scene "Нападение через окно"; resume = act1.signal-bez-otveta.intro
- fallback (L8461) act1.signal-bez-otveta.u-vnutrenney-dveri.m001 Option group ends scene "Сигнал без ответа"; resume = act1.chelovek-kotoryy-ne-boets.intro
- fallback (L8514) act1.chelovek-kotoryy-ne-boets.voprosy-k-agate.m001 Option group ends scene "Человек, который не боец"; resume = act1.patsient-kotoryy-ne-khochet-byt-blagodarnym.intro
- fallback (L8612) act1.patsient-kotoryy-ne-khochet-byt-blagodarnym.chto-otvetit-terenu.m001 Option group ends scene "Пациент, который не хочет быть благодарным"; resume = act1.chto-znachit-pomoch.intro
- fallback (L8869) act1.ne-baza-a-zadacha.voprosy-pered-vyborom.m001 Option group ends scene "Не база, а задача"; resume = act1.vkhod-ne-dlya-nikh.intro
- fallback (L8988) act1.vkhod-ne-dlya-nikh.razvedka.m001 Option group ends scene "Вход не для них"; resume = act1.zhenschina-za-terminalom.intro
- fallback (L9098) act1.zhenschina-za-terminalom.voprosy-k-liberti.m001 Option group ends scene "Женщина за терминалом"; resume = act1.sdelka-kotoraya-mozhet-zakonchitsya-nichem.intro
- fallback (L9804) act1.sdelka-kotoraya-mozhet-zakonchitsya-nichem.otoydi-ya-sama.m001 Option group ends scene "Сделка, которая может закончиться ничем"; resume = act1.okhrana-uzla.intro
- fallback (L9958) act1.okhrana-uzla.ne-tratit-ni-schelchka.m001 Option group ends scene "Охрана узла"; resume = act1.tsena-ispravlennoy-zapisi.intro
- fallback (L10070) act1.tsena-ispravlennoy-zapisi.intro.m001 Option group ends scene "Цена исправленной записи"; resume = act1.razgovor-na-lestnitse.intro
- fallback (L10192) act1.razgovor-na-lestnitse.voprosy-k-liberti-o-tsene.m001 Option group ends scene "Разговор на лестнице"; resume = act1.funktsioniruet.intro
- fallback (L10297) act1.funktsioniruet.voprosy-k-liberti-o-sestre.m001 Option group ends scene "«Функционирует»"; resume = act1.stroki-posle-tishiny.intro
- fallback (L10469) act1.stroki-posle-tishiny.voprosy-posle-svyazi.m001 Option group ends scene "Строки после тишины"; resume = act1.schet-posle-reyda.intro
- fallback (L10575) act1.schet-posle-reyda.intro.m001 Option group ends scene "Счёт после рейда"; resume = act1.komnata-nad-masterskoy.intro
- fallback (L10708) act1.komnata-nad-masterskoy.voprosy-rute.m001 Option group ends scene "Комната над мастерской"; resume = act1.fotografii-kotorye-ne-opravdyvayut.intro
- fallback (L10855) act1.fotografii-kotorye-ne-opravdyvayut.voprosy-o-fotografiyakh.m001 Option group ends scene "Фотографии, которые не оправдывают"; resume = act1.oshibka-v-zhurnale.intro
- fallback (L11006) act1.oshibka-v-zhurnale.chto-budet-esli-perestanem-iskat.m001 Option group ends scene "Ошибка в журнале"; resume = act1.proverka-vremeni.intro
- fallback (L11081) act1.proverka-vremeni.voprosy-o-vremeni-v-zhurnale.m001 Option group ends scene "Проверка времени"; resume = act1.razgovor-bez-salvatora.intro
- fallback (L11256) act1.tri-korotkikh-stuka.ne-otkryvat-i-uyti-cherez-zadniy-prokhod.m001 Option group ends scene "Три коротких стука"; resume = act1.papka-na-stole.intro
- fallback (L11359) act1.papka-na-stole.intro.m001 Option group ends scene "Папка на столе"; resume = act1.tri-versii-odnogo-shlyuza.intro
- fallback (L11433) act1.tri-versii-odnogo-shlyuza.proverka-arkhiva.m001 Option group ends scene "Три версии одного шлюза"; resume = act1.nesovpadenie.intro
- fallback (L11524) act1.nesovpadenie.vybor-kopii.m001 Option group ends scene "Несовпадение"; resume = act1.lestnitsa.intro
- fallback (L11705) act1.imya-v-zhurnale.chto-skazat-minerve.m001 Option group ends scene "Имя в журнале"; resume = act1.ruki.intro
- fallback (L12065) act1.salvator-ne-rad.chto-delat-s-kopiey.m001 Option group ends scene "Сальватор не рад"; resume = act1.pravo-na-sleduyuschiy-shag.intro
- fallback (L12189) act1.pravo-na-sleduyuschiy-shag.spor.m001 Option group ends scene "Право на следующий шаг"; resume = act1.litso-v-tranzitnom-zale.intro

- options authored as questions (answer returns to the menu): 0
- labels that read as a question and are not authored yet: 165
  - L41 act1.belaya-komnata.intro.m001-o1
  - L42 act1.belaya-komnata.intro.m001-o2
  - L184 act1.oshibka-pokhozhaya-na-shans.intro.m001-o1
  - L185 act1.oshibka-pokhozhaya-na-shans.intro.m001-o2
  - L282 act1.oshibka-pokhozhaya-na-shans.obschiy-final-pobega.m001-o1
  - L283 act1.oshibka-pokhozhaya-na-shans.obschiy-final-pobega.m001-o2
  - L284 act1.oshibka-pokhozhaya-na-shans.obschiy-final-pobega.m001-o3
  - L285 act1.oshibka-pokhozhaya-na-shans.obschiy-final-pobega.m001-o4
  - L464 act1.imya-kotorogo-net.intro.m001-o1
  - L465 act1.imya-kotorogo-net.intro.m001-o2
  - L521 act1.imya-kotorogo-net.chto-oznachayut-indikatory.m001-o2
  - L805 act1.signal.intro.m001-o4
  - L806 act1.signal.intro.m001-o5
  - L807 act1.signal.intro.m001-o6
  - L808 act1.signal.intro.m001-o7
  - L809 act1.signal.intro.m001-o8
  - L1109 act1.kamera-s-narisovannoy-dveryu.uzkaya-dver-bez-nomera.m001-o1
  - L1110 act1.kamera-s-narisovannoy-dveryu.uzkaya-dver-bez-nomera.m001-o2
  - L1111 act1.kamera-s-narisovannoy-dveryu.uzkaya-dver-bez-nomera.m001-o3
  - L1276 act1.kamera-s-narisovannoy-dveryu.idti-ne-oborachivayas.m001-o2
  - L1370 act1.kamera-s-narisovannoy-dveryu.za-tyazheloy-dveryu.m001-o2
  - L1522 act1.kamera-s-narisovannoy-dveryu.obschiy-final.m001-o1
  - L1523 act1.kamera-s-narisovannoy-dveryu.obschiy-final.m001-o2
  - L1524 act1.kamera-s-narisovannoy-dveryu.obschiy-final.m001-o3
  - L1525 act1.kamera-s-narisovannoy-dveryu.obschiy-final.m001-o4
  - L1820 act1.chto-brosit-a-komu.intro.m001-o1
  - L1821 act1.chto-brosit-a-komu.intro.m001-o2
  - L1822 act1.chto-brosit-a-komu.intro.m001-o3
  - L1823 act1.chto-brosit-a-komu.intro.m001-o4
  - L2169 act1.razgovor-kotoryy-nikto-ne-planiroval.intro.m001-o1
  - L2170 act1.razgovor-kotoryy-nikto-ne-planiroval.intro.m001-o2
  - L2171 act1.razgovor-kotoryy-nikto-ne-planiroval.intro.m001-o3
  - L2172 act1.razgovor-kotoryy-nikto-ne-planiroval.intro.m001-o4
  - L2767 act1.dve-tochki-nablyudeniya.intro.m001-o1
  - L2768 act1.dve-tochki-nablyudeniya.intro.m001-o2
  - L2769 act1.dve-tochki-nablyudeniya.intro.m001-o3
  - L2904 act1.terminal-kotoryy-khochet-pomoch.intro.m001-o1
  - L3391 act1.beloe.aktivirovat-chip.m001-o1
  - L3392 act1.beloe.aktivirovat-chip.m001-o2
  - L3436 act1.beloe.kto-takoy-posrednik.m001-o1
  - L3437 act1.beloe.kto-takoy-posrednik.m001-o2
  - L3438 act1.beloe.kto-takoy-posrednik.m001-o3
  - L3439 act1.beloe.kto-takoy-posrednik.m001-o4
  - L3440 act1.beloe.kto-takoy-posrednik.m001-o5
  - L3604 act1.klub-yakor.intro.m001-o4
  - L3605 act1.klub-yakor.intro.m001-o5
  - L3606 act1.klub-yakor.intro.m001-o6
  - L3607 act1.klub-yakor.intro.m001-o7
  - L3999 act1.klub-yakor.poyti-k-drugomu-sluzhebnomu-vkhodu-i-dozhdatsya.m001-o1
  - L4365 act1.postavka.zanesti-ego-v-kladovku-zapechatannym.m001-o2
  - L4619 act1.kladovaya-bez-okna.intro.m001-o1
  - L4620 act1.kladovaya-bez-okna.intro.m001-o2
  - L4621 act1.kladovaya-bez-okna.intro.m001-o3
  - L4622 act1.kladovaya-bez-okna.intro.m001-o4
  - L4623 act1.kladovaya-bez-okna.intro.m001-o5
  - L4624 act1.kladovaya-bez-okna.intro.m001-o6
  - L4669 act1.kladovaya-bez-okna.kak-my-syuda-popali.m001-o1
  - L4670 act1.kladovaya-bez-okna.kak-my-syuda-popali.m001-o2
  - L4730 act1.kladovaya-bez-okna.vy-znali-drug-druga-do-uchrezhdeniya.m001-o1
  - L4731 act1.kladovaya-bez-okna.vy-znali-drug-druga-do-uchrezhdeniya.m001-o2
  - (+ 105 more)
> Reading is a heuristic on the wording ("ask", "clarify", a trailing "?"); nothing about the
> flow changes until the option is ticked in the Menu Binder and the act is reimported.

## 7. Other parser findings

- [GLOSSARY_NOISE] L12382  Ignored line inside the glossary block: Глоссарий

## 8. Speaker map coverage

- labels found in the script: 56
- new rows seeded: 0, existing rows refreshed: 56
- histogram (label, lines):
  - ИРЕНА = 768
  - Вы = 699
  - ГЛОРИЯ = 494
  - АГАТА = 280
  - ЛИБЕРТИ = 138
  - БАРМЕН = 111
  - МИНЕРВА = 63
  - САЛЬВАТОР = 61
  - НИКА = 53
  - РУТА = 35
  - ДЕВУШКА = 29
  - ТЕРЕН = 28
  - ЖЕНЩИНА = 23
  - РЕМ = 23
  - МАСТЕР = 21
  - ТЕХНИК = 19
  - ГОЛОС ЗА СТЕКЛОМ = 17
  - СЕМЁН = 16
  - НАПАДАЮЩИЙ = 15
  - СОТРУДНИК = 15
  - ПОДРОСТОК = 13
  - ВТОРОЙ ГОЛОС = 11
  - ПРОДАВЩИЦА = 10
  - ОХРАННИК = 9
  - СТАРШИЙ ГРУЗЧИК = 9
  - ГОЛОС ЗА ДВЕРЬЮ = 6
  - ГРУЗЧИК = 6
  - ЖЕНЩИНА-МАСТЕР = 5
  - МАЛЬЧИК = 5
  - ПАЦИЕНТ = 5
  - ЧЕЛОВЕК = 5
  - ЧЕЛОВЕК В КУРТКЕ = 5
  - ГОЛОС СОТРУДНИКА = 4
  - КУРЬЕР = 4
  - ПРОДАВЕЦ = 4
  - ТЕРМИНАЛ = 4
  - ЭКРАН = 4
  - РЕБЁНОК = 3
  - БАБУШКА = 2
  - КЛИЕНТ = 2
  - МУЖЧИНА = 2
  - СЛУЖАЩИЙ = 2
  - ТОРГОВЕЦ = 2
  - АРХИВНАЯ СТРОКА = 1
  - ВТОРОЙ = 1
  - ГОЛОС ВЕДУЩЕЙ = 1
  - ГОЛОС ИЗ ПАМЯТИ = 1
  - ГОЛОС ИЗ ТЕРМИНАЛА = 1
  - ГОЛОС СИСТЕМЫ = 1
  - ГОЛОС СЛУЖБЫ = 1
  - ЖЕНСКИЙ ГОЛОС = 1
  - ЖЕНСКИЙ ГОЛОС ИЗ ДИНАМИКА = 1
  - КТО-ТО ИЗ ПОСЕТИТЕЛЕЙ = 1
  - НЕИЗВЕСТНАЯ = 1
  - ЧЕЛОВЕК У СЧИТЫВАТЕЛЯ = 1
  - ЭКРАН ПЕРЕДАТЧИКА = 1

> Missing rows are impossible by construction (the seeder creates one per label); a label
> is only "missing" when the map file was edited away between the seed and the write.

## 9. Conditional bindings

- markers: 79
- bound by the bindings file: 0
- markers defaulted to "true": 79
- lines opened by those markers (they share one token): 158
- without a binding:
  - act1.oshibka-pokhozhaya-na-shans.chto-proiskhodit.c001
  - act1.oshibka-pokhozhaya-na-shans.mogu-idem.c001
  - act1.oshibka-pokhozhaya-na-shans.mogu-idem.c002
  - act1.oshibka-pokhozhaya-na-shans.v-koridor.c001
  - act1.imya-kotorogo-net.idti-pryamo-pod-opuskayuschuyusya-stvorku.c001
  - act1.imya-kotorogo-net.svernut-v-smezhnyy-prokhod.c001
  - act1.imya-kotorogo-net.svernut-v-smezhnyy-prokhod.c002
  - act1.kamera-s-narisovannoy-dveryu.uzkaya-dver-bez-nomera.c001
  - act1.kamera-s-narisovannoy-dveryu.uzkaya-dver-bez-nomera.c002
  - act1.kamera-s-narisovannoy-dveryu.uzkaya-dver-bez-nomera.c003
  - act1.chto-brosit-a-komu.intro.c001
  - act1.chto-brosit-a-komu.intro.c002
  - act1.dva-okhrannika.ostavit-vopros-bez-otveta.c001
  - act1.razgovor-kotoryy-nikto-ne-planiroval.pochemu-vy-ne-doveryaete-drug-drugu.c001
  - act1.beloe.skazat-parol.c001
  - act1.beloe.skazat-parol.c002
  - act1.beloe.skazat-parol.c003
  - act1.klub-yakor.pokazhi-zhurnal-bronirovaniya-inache-naydu-sam.c001
  - act1.klub-yakor.pokazhi-zhurnal-bronirovaniya-inache-naydu-sam.c002
  - act1.klub-yakor.skhvatit-za-vorotnik.c001
  - act1.klub-yakor.skhvatit-za-vorotnik.c002
  - act1.klub-yakor.my-razgruzim-postavku-troe-na-odnu-noch.c001
  - act1.postavka.vtoroy-zamok.c001
  - act1.komu-nadoelo-pervym.intro.c001
  - act1.utro-kotoroe-ne-dolzhno-bylo-nachatsya.intro.c001
  - act1.utro-kotoroe-ne-dolzhno-bylo-nachatsya.ty-mozhesh-dat-nam-vykhod.c001
  - act1.nalet-na-yakor.uvesti-presledovateley-ot-posetiteley.c001
  - act1.nalet-na-yakor.otklyuchit-pitanie-v-sluzhebnom-schitke.c001
  - act1.kvitantsiya-za-vozdukh.masterskaya-brasletov.c001
  - act1.kvitantsiya-za-vozdukh.masterskaya-brasletov.c002
  - act1.kvitantsiya-za-vozdukh.predlozhit-pomosch.c001
  - act1.kvitantsiya-za-vozdukh.predlozhit-pomosch.c002
  - act1.kvitantsiya-za-vozdukh.dat-zheton.c001
  - act1.kvitantsiya-za-vozdukh.dat-zheton.c002
  - act1.marshrut-kotoryy-nikto-ne-podtverzhdal.intro.c001
  - act1.marshrut-kotoryy-nikto-ne-podtverzhdal.intro.c002
  - act1.dver-za-kotoroy-zhdut.intro.c001
  - act1.dver-za-kotoroy-zhdut.intro.c002
  - act1.dver-za-kotoroy-zhdut.dannye-peredatchika.c001
  - act1.napadenie-cherez-okno.intro.c001
  - act1.napadenie-cherez-okno.intro.c002
  - act1.napadenie-cherez-okno.intro.c003
  - act1.napadenie-cherez-okno.doprosit-vyzhivshego.c001
  - act1.napadenie-cherez-okno.doprosit-vyzhivshego.c002
  - act1.napadenie-cherez-okno.ty-znal-chto-zdes-patsient.c001
  - act1.napadenie-cherez-okno.ty-znal-chto-zdes-patsient.c002
  - act1.patsient-kotoryy-ne-khochet-byt-blagodarnym.pozvat-agatu.c001
  - act1.vkhod-ne-dlya-nikh.intro.c001
  - act1.vkhod-ne-dlya-nikh.intro.c002
  - act1.sdelka-kotoraya-mozhet-zakonchitsya-nichem.zakhvat-zalozhnitsy.c001
  - act1.sdelka-kotoraya-mozhet-zakonchitsya-nichem.tragediya-lozh-pri-zalozhnitse.c001
  - act1.sdelka-kotoraya-mozhet-zakonchitsya-nichem.tragediya-ugroza-pri-zalozhnitse.c001
  - act1.sdelka-kotoraya-mozhet-zakonchitsya-nichem.prut-poperek.c001
  - act1.sdelka-kotoraya-mozhet-zakonchitsya-nichem.prut-vniz.c001
  - act1.sdelka-kotoraya-mozhet-zakonchitsya-nichem.otoydi-ya-sama.c001
  - act1.sdelka-kotoraya-mozhet-zakonchitsya-nichem.otoydi-ya-sama.c002
  - act1.sdelka-kotoraya-mozhet-zakonchitsya-nichem.ostatsya.c001
  - act1.okhrana-uzla.ne-razreshat.c001
  - act1.tsena-ispravlennoy-zapisi.intro.c001
  - act1.tsena-ispravlennoy-zapisi.obrabotat-ranu-i-dat-kopiyu.c001
  - act1.tsena-ispravlennoy-zapisi.ubedit-otlozhit-otpravku.c001
  - act1.tsena-ispravlennoy-zapisi.ubedit-otlozhit-otpravku.c002
  - act1.razgovor-na-lestnitse.spustitsya-i-uyti.c001
  - act1.schet-posle-reyda.intro.c001
  - act1.schet-posle-reyda.intro.c002
  - act1.papka-na-stole.intro.c001
  - act1.papka-na-stole.intro.c002
  - act1.papka-na-stole.intro.c003
  - act1.papka-na-stole.intro.c004
  - act1.lestnitsa.intro.c001
  - act1.vykhod-kotoryy-nichego-ne-stiraet.otpravit-irenu-odnu.c001
  - act1.vykhod-kotoryy-nichego-ne-stiraet.otpravit-irenu-odnu.c002
  - act1.vykhod-kotoryy-nichego-ne-stiraet.servisnaya-otmetka-v-tonnele.c001
  - act1.vykhod-kotoryy-nichego-ne-stiraet.servisnaya-otmetka-v-tonnele.c002
  - act1.pravo-na-sleduyuschiy-shag.spor.c001
  - act1.pravo-na-sleduyuschiy-shag.spor.c002
  - act1.pravo-na-sleduyuschiy-shag.iskhodnyy-zhurnal-k-9.c001
  - act1.pravo-na-sleduyuschiy-shag.iskhodnyy-zhurnal-k-9.c002
  - act1.litso-v-tranzitnom-zale.posledniy-kadr.c001

## 10. Menu option bindings

- authored file: `Assets/Rezonance/Data/VNMenuBindings.json` (Rezonance/Menu Binder edits it, the importer applies it)
- options: 404, resolved by the title ladder: 372, fuzzy: 13, authored: 32 (of them 0 matched by wording), unresolved: 0
- bindings with a target: 32, stale (option id gone): 0, unused (wording no longer in the source): 0, ids written back this pass: 0

## 11. Asset tools

- overlay rows: 0 scene rows added, 0 filled in, 0 mini-game rows added
- art: asset coverage: 0 backdrops, 0 portraits, 0 audio cues missing of 75 keys -> Assets/Rezonance/Reports/vn_asset_coverage.md

## 12. TODO(contract) and assumptions

- bindings file holds 79 rows, 0 markers are bound - stale or unauthored rows exist
- Condition grammar is live (seen/flag/chosen + comparisons). chosen("x") reads the flag chosen.{x}: pass a generated option id for a boolean test, a menu node id with == N for the picked index. The binder drafts against option ids, an author renaming a menu breaks chosen() references silently - reimport and re-run tests
- VNGlossaryEntry has no term_en field, so EN term names go through the extra key gl.{slug}.term in ui.csv
- VNNode has no miniGameId field: the id is derived from the node id (mg_{branch}_{ordinal}) and stored in VNStageOverlay rows
- ARCHITECTURE 1 lists 77 conditional markers; a line count of V9 gives 79 *(Если …:)* rows, and the grep of the source agrees. The source is the truth and VNExpectedCounts carries 79 - ARCHITECTURE needs the number corrected by the Editor
- ARCHITECTURE 10 asks for UTF-8 with BOM in .cs files while the build brief says no BOM; the Cyrillic literals are kept in data tables only and the report prints RuTableChecksum so a mangling accident is visible

