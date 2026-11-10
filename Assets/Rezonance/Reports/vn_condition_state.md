# REZONANCE - state facts the conditionals depend on

- generated: 2026-11-06 11:39 UTC
- bindings file: `Assets/Rezonance/Data/VNConditionBindings.json`
- markers: 79
- answerable from recorded choices alone: 1
- markers that need an authored state name: 78
- distinct state names behind them: 73
- suggestions written into the note field: 79 (expressions of already authored rows were left alone: 0)

> Nothing is bound by this sheet. An unbound marker is currently opened (the import setting
> `unboundConditionalsDefaultTrue`), so no authored line is lost while you decide - binding a
> name that nothing sets is what would hide them. Every suggestion sits in the `note` field of
> its row in `VNConditionBindings.json`, shown by Rezonance/Condition Binder.

## 1. Markers the engine could answer today

> Their wording only asks whether an option was pressed, which the runtime records by itself.
> Still check the conjunctions: the generator turns "after A, B or C - and after D" into A || B || C.

- L9586 `act1.sdelka-kotoraya-mozhet-zakonchitsya-nichem` "После «Чип твой», «Бери меня» или молчания Агаты — и после того, как Вы согласились на её условия без резака:" -> `chosen("act1.sdelka-kotoraya-mozhet-zakonchitsya-nichem.zakhvat-zalozhnitsy.m001-o1") || chosen("act1.sdelka-kotoraya-mozhet-zakonchitsya-nichem.zakhvat-zalozhnitsy.m001-o2")`

## 2. Repeat questions - a ready term, nothing to invent

> Wording that says "you already asked / did this again" is not a fact about the world: the player
> pressed the same option a second time. The runtime counts every entry into the branch the marker
> sits in (`visit.<branchId>`, written before its first line is judged), so the term below opens the
> variant on the second visit and keeps the first answer alone on the first one. Paste it into Rezonance/
> Condition Binder only where the marker really does live inside the repeated question's branch -
> a marker in some later scene needs `seen("<node id of the earlier line>")` instead, which works the
> same way and is listed by its own wording.

- L204 `act1.oshibka-pokhozhaya-na-shans" "Если Вы уже рвали руку:" -> `flag("visit.act1.oshibka-pokhozhaya-na-shans.chto-proiskhodit") > 1` | drafted reading: `flag("vy-uzhe-rvali-ruku")`
- L3659 `act1.klub-yakor" "Если до этого Вы уже требовали у бармена комнату силой:" -> `flag("visit.act1.klub-yakor.skhvatit-za-vorotnik") > 1` | drafted reading: `flag("do-etogo-vy-uzhe-trebovali-u-barmena-komnatu-sil")`
- L4363 `act1.postavka" "Если Вы уже спросили у бармена, чьё это железо:" -> `flag("visit.act1.postavka.vtoroy-zamok") > 1` | drafted reading: `flag("vy-uzhe-sprosili-u-barmena-che-eto-zhelezo")`
- L5085 `act1.komu-nadoelo-pervym" "Если Вы уже спрашивали её про рывок — тогда, у выхода из крыла:" -> `flag("visit.act1.komu-nadoelo-pervym.intro") > 1` | drafted reading: `flag("vy-uzhe-sprashivali-ee-pro-ryvok-togda-u-vykhoda")`
- L5557 `act1.utro-kotoroe-ne-dolzhno-bylo-nachatsya" "Если чип уже показывали бармену:" -> `flag("visit.act1.utro-kotoroe-ne-dolzhno-bylo-nachatsya.intro") > 1` | drafted reading: `flag("chip-uzhe-pokazyvali-barmenu")`
- L5837 `act1.nalet-na-yakor" "Если Вы уже показывали бармену чип:" -> `flag("visit.act1.nalet-na-yakor.uvesti-presledovateley-ot-posetiteley") > 1` | drafted reading: `flag("vy-uzhe-pokazyvali-barmenu-chip")`
- L5925 `act1.nalet-na-yakor" "Если Вы уже показывали бармену чип:" -> `flag("visit.act1.nalet-na-yakor.otklyuchit-pitanie-v-sluzhebnom-schitke") > 1` | drafted reading: `flag("vy-uzhe-pokazyvali-barmenu-chip")`
- L6640 `act1.kvitantsiya-za-vozdukh" "Если жетона уже нет:" -> `flag("visit.act1.kvitantsiya-za-vozdukh.predlozhit-pomosch") > 1` | drafted reading: `!flag("zhetona-uzhe")`
- L6714 `act1.kvitantsiya-za-vozdukh" "Если жетона уже нет:" -> `flag("visit.act1.kvitantsiya-za-vozdukh.dat-zheton") > 1` | drafted reading: `!flag("zhetona-uzhe")`
- L9532 `act1.sdelka-kotoraya-mozhet-zakonchitsya-nichem" "Если Вы соврёте про сестру уже под резаком:" -> `flag("visit.act1.sdelka-kotoraya-mozhet-zakonchitsya-nichem.tragediya-lozh-pri-zalozhnitse") > 1` | drafted reading: `flag("vy-sovrete-pro-sestru-uzhe-pod-rezakom")`
- L9562 `act1.sdelka-kotoraya-mozhet-zakonchitsya-nichem" "Если Вы прикажете Ирене брать её уже под резаком:" -> `flag("visit.act1.sdelka-kotoraya-mozhet-zakonchitsya-nichem.tragediya-ugroza-pri-zalozhnitse") > 1` | drafted reading: `flag("vy-prikazhete-irene-brat-ee-uzhe-pod-rezakom")`
- L9676 `act1.sdelka-kotoraya-mozhet-zakonchitsya-nichem" "Если Вы начали защищать Либерти словами — или если Ирена уже решила, ч..." -> `flag("visit.act1.sdelka-kotoraya-mozhet-zakonchitsya-nichem.otoydi-ya-sama") > 1` | drafted reading: `flag("vy-nachali-zaschischat-liberti-slovami") || !flag("esli-irena-uzhe-reshila-chto-etot-vopros-slovami")`
- L11734 `act1.vykhod-kotoryy-nichego-ne-stiraet" "Если Ирена уже несколько раз использовала усиленный рывок:" -> `flag("visit.act1.vykhod-kotoryy-nichego-ne-stiraet.otpravit-irenu-odnu") > 1` | drafted reading: `flag("irena-uzhe-neskolko-raz-ispolzovala-usilennyy-ry")`

## 3. Distinct state names

| state name | uses | also negated | wordings that asked for it |
| --- | ---: | ---: | --- |
| `chip-uzhe-pokazyvali-barmenu` | 1 | - | Если чип уже показывали бармену: |
| `do-etogo-vy-uzhe-trebovali-u-barmena-komnatu-sil` | 1 | - | Если до этого Вы уже требовали у бармена комнату силой: |
| `doverie-gruppy-esche-derzhitsya-treschina-proshl` | 1 | - | Если доверие группы ещё держится — трещина прошла только по ... |
| `doverie-rukhnulo-u-vsekh-srazu-u-ireny-u-glorii` | 1 | - | Если доверие рухнуло у всех сразу — у Ирены, у Глории и у Ли... |
| `esli-irena-do-etogo-proveryala-vashi-resheniya-d` | 1 | yes | Если Вы остановились на логике терминала — или если Ирена до... |
| `esli-irena-uzhe-reshila-chto-etot-vopros-slovami` | 1 | yes | Если Вы начали защищать Либерти словами — или если Ирена уже... |
| `esli-v-zale-ostalsya-ego-trup` | 1 | - | Если терминал у техника отобрали силой — или если в зале ост... |
| `gruppa-prikryla-ego-v-boyu` | 1 | - | Если группа прикрыла его в бою: |
| `gruppa-shla-cherez-rynok` | 1 | - | Если группа шла через рынок: |
| `gruppa-shla-dvorami` | 1 | - | Если группа шла дворами: |
| `gruppa-shla-prospektom` | 2 | - | Если группа шла проспектом: |
| `gruppa-zaschischala-postoronnikh` | 1 | - | Если группа защищала посторонних или помогала работникам узл... |
| `irena-ostavila-peredatchik-sebe` | 1 | - | Если Ирена оставила передатчик себе: |
| `irena-uzhe-neskolko-raz-ispolzovala-usilennyy-ry` | 1 | - | Если Ирена уже несколько раз использовала усиленный рывок: |
| `kopiyu-ostavili-u-gruppy` | 1 | - | Если копию оставили у группы: |
| `na-turniket` | 1 | - | Если жетон ушёл в городе — на суп в овощном ряду или на турн... |
| `ona-zamknula-v-zhelobe` | 1 | - | Если шашки в сумке нет — Вы отдали её Ирене или она замкнула... |
| `papku-otkryli-srazu` | 2 | - | Если папку открыли сразу: |
| `papku-otkryvali-srazu` | 2 | yes | Если папку не открывали сразу: |
| `peredatchik-ostalsya-lezhat-v-koridore` | 3 | - | Если передатчик остался лежать в коридоре: |
| `plastinu-zabrali` | 1 | yes | Если пластину не забрали: |
| `pokazyvali-emu-chip` | 1 | - | Если Вы угрожали бармену или показывали ему чип: |
| `pomogala-rabotnikam-uzla` | 1 | - | Если группа защищала посторонних или помогала работникам узл... |
| `posle-etogo-potrebovat-ot-nee-vtoroy-ryvok` | 1 | - | Если после этого потребовать от неё второй рывок: |
| `pozzhe-pri-ukhode` | 1 | - | Позже, при уходе: |
| `predlagali` | 1 | yes | Если не предлагали: |
| `prigrozili-ey-razoblacheniem` | 1 | - | Если Вы торговались, повернулись к двери или пригрозили ей р... |
| `shashka-ostalas-u-gruppy` | 1 | - | Если шашка осталась у группы: |
| `shashki-v-sumke-vy-otdali-ee-irene` | 1 | yes | Если шашки в сумке нет — Вы отдали её Ирене или она замкнула... |
| `tekhnika-na-uzle-ostavili-v-zhivykh-i-prinuzhdal` | 1 | yes | Если техника на узле оставили в живых и не принуждали: |
| `tekhnika-ubili` | 1 | - | Если техника убили или запугали: |
| `terminal-u-tekhnika-otobrali-siloy` | 1 | - | Если терминал у техника отобрали силой — или если в зале ост... |
| `tolko-potrebovali-pokazat` | 1 | - | Если только потребовали показать: |
| `u-gruppy-bumazhnoy-kopii` | 1 | yes | Если у группы нет бумажной копии: |
| `v-kanale-vy-vybrali-cheloveka-kotoryy-razbiraets` | 1 | - | Если в канале Вы выбрали человека, который разбирается в имп... |
| `v-kanale-vy-vybrali-druguyu-dorogu` | 1 | - | Если в канале Вы выбрали другую дорогу: |
| `vy-do-etogo-ugrozhali-barmenu-i-pokazyvali-emu-c` | 1 | yes | Если Вы до этого не угрожали бармену и не показывали ему чип... |
| `vy-govorili-s-nim-v-protsedurnoy` | 2 | - | Если Вы говорили с ним в процедурной: |
| `vy-nachali-zaschischat-liberti-slovami` | 1 | - | Если Вы начали защищать Либерти словами — или если Ирена уже... |
| `vy-ostanovilis-na-logike-terminala` | 1 | - | Если Вы остановились на логике терминала — или если Ирена до... |
| `vy-podkhodili-k-ranenomu` | 1 | yes | Если Вы не подходили к раненому: |
| `vy-pokazyvali-ey-zapyaste` | 1 | yes | Если Вы не показывали ей запястье: |
| `vy-polezete-v-terminal-rukami` | 1 | - | Если Вы полезете в терминал руками: |
| `vy-pomogli-agate-sobrat-sumku` | 1 | - | Если Вы помогли Агате собрать сумку: |
| `vy-pozvolili-glorii-brosit` | 1 | yes | Если Вы не позволили Глории бросить: |
| `vy-pozvolili-glorii-brosit-granatu-v-proem` | 2 | - | Если Вы позволили Глории бросить гранату в проём: |
| `vy-predlagali-emu-idti-s-vami` | 1 | - | Если Вы предлагали ему идти с Вами: |
| `vy-predlagali-gloriyu-kak-platu` | 1 | - | Если Вы предлагали Глорию как плату: |
| `vy-prikazhete-irene-brat-ee-uzhe-pod-rezakom` | 1 | - | Если Вы прикажете Ирене брать её уже под резаком: |
| `vy-razreshili-glorii-brosit-banku-v-prokhod` | 1 | - | Если Вы разрешили Глории бросить банку в проход: |
| `vy-rvali-ruku` | 5 | yes | Если Вы рвали руку:; Если Вы не рвали руку: |
| `vy-shli-cherez-tambur-pod-kameru` | 1 | - | Если Вы шли через тамбур, под камеру: |
| `vy-shli-naprolom-po-zhurnalu-marshruta` | 1 | - | Если Вы шли напролом по журналу маршрута: |
| `vy-shli-v-vostochnyy-sektor` | 1 | - | Если Вы шли в восточный сектор: |
| `vy-snachala-osmotreli-tekhdvor` | 1 | - | Если Вы сначала осмотрели техдвор: |
| `vy-sovrete-pro-sestru-uzhe-pod-rezakom` | 1 | - | Если Вы соврёте про сестру уже под резаком: |
| `vy-sprosili-u-okhrannika-pro-dver` | 1 | yes | Если Вы не спросили у охранника про дверь: |
| `vy-spuskali-irenu-pervoy-v-laz` | 1 | - | Если Вы спускали Ирену первой в лаз: |
| `vy-torgovalis-povernulis-k-dveri` | 1 | - | Если Вы торговались, повернулись к двери или пригрозили ей р... |
| `vy-ugrozhali-barmenu` | 1 | - | Если Вы угрожали бармену или показывали ему чип: |
| `vy-ushli-ostaviv-agatu-dodelyvat-povyazku` | 1 | - | Если Вы ушли, оставив Агату доделывать повязку: |
| `vy-uzhe-pokazyvali-barmenu-chip` | 2 | - | Если Вы уже показывали бармену чип: |
| `vy-uzhe-rvali-ruku` | 1 | - | Если Вы уже рвали руку: |
| `vy-uzhe-sprashivali-ee-pro-ryvok-togda-u-vykhoda` | 1 | - | Если Вы уже спрашивали её про рывок — тогда, у выхода из кры... |
| `vy-uzhe-sprosili-u-barmena-che-eto-zhelezo` | 1 | - | Если Вы уже спросили у бармена, чьё это железо: |
| `vy-zabrali-plastinu` | 1 | - | Если Вы забрали пластину: |
| `vy-zhdali-fiksator` | 1 | - | Если Вы ждали фиксатор: |
| `zapugali` | 1 | - | Если техника убили или запугали: |
| `zaschischala` | 1 | yes | Если не защищала: |
| `zheton-esche-u-gruppy` | 1 | - | Если жетон ещё у группы: |
| `zheton-esche-u-vas` | 2 | - | Если жетон ещё у Вас: |
| `zheton-ushel-v-gorode-na-sup-v-ovoschnom-ryadu` | 1 | - | Если жетон ушёл в городе — на суп в овощном ряду или на турн... |
| `zhetona-uzhe` | 2 | yes | Если жетона уже нет: |

## 4. Every marker needing authoring, in document order

| line | scene | source wording | drafted expression | id |
| --- | --- | --- | --- | --- |
| 204 | act1.oshibka-pokhozhaya-na-shans | Если Вы уже рвали руку: | `flag("vy-uzhe-rvali-ruku")` | act1.oshibka-pokhozhaya-na-shans.chto-proiskhodit.c001 |
| 370 | act1.oshibka-pokhozhaya-na-shans | Если Вы рвали руку: | `flag("vy-rvali-ruku")` | act1.oshibka-pokhozhaya-na-shans.mogu-idem.c001 |
| 380 | act1.oshibka-pokhozhaya-na-shans | Если Вы ждали фиксатор: | `flag("vy-zhdali-fiksator")` | act1.oshibka-pokhozhaya-na-shans.mogu-idem.c002 |
| 396 | act1.oshibka-pokhozhaya-na-shans | Если Вы рвали руку: | `flag("vy-rvali-ruku")` | act1.oshibka-pokhozhaya-na-shans.v-koridor.c001 |
| 570 | act1.imya-kotorogo-net | Если Вы рвали руку: | `flag("vy-rvali-ruku")` | act1.imya-kotorogo-net.idti-pryamo-pod-opuskayuschuyusya-stvorku.c001 |
| 580 | act1.imya-kotorogo-net | Если Вы рвали руку: | `flag("vy-rvali-ruku")` | act1.imya-kotorogo-net.svernut-v-smezhnyy-prokhod.c001 |
| 588 | act1.imya-kotorogo-net | Если Вы не рвали руку: | `!flag("vy-rvali-ruku")` | act1.imya-kotorogo-net.svernut-v-smezhnyy-prokhod.c002 |
| 1057 | act1.kamera-s-narisovannoy-dveryu | Если Вы шли в восточный сектор: | `flag("vy-shli-v-vostochnyy-sektor")` | act1.kamera-s-narisovannoy-dveryu.intro.c001 |
| 1063 | act1.kamera-s-narisovannoy-dveryu | Если Вы спускали Ирену первой в лаз: | `flag("vy-spuskali-irenu-pervoy-v-laz")` | act1.kamera-s-narisovannoy-dveryu.intro.c002 |
| 1069 | act1.kamera-s-narisovannoy-dveryu | Если Вы шли через тамбур, под камеру: | `flag("vy-shli-cherez-tambur-pod-kameru")` | act1.kamera-s-narisovannoy-dveryu.intro.c003 |
| 1696 | act1.chto-brosit-a-komu | Если Ирена оставила передатчик себе: | `flag("irena-ostavila-peredatchik-sebe")` | act1.chto-brosit-a-komu.intro.c001 |
| 1702 | act1.chto-brosit-a-komu | Если Вы не спросили у охранника про дверь: | `!flag("vy-sprosili-u-okhrannika-pro-dver")` | act1.chto-brosit-a-komu.intro.c002 |
| 2067 | act1.dva-okhrannika | Если Вы не подходили к раненому: | `!flag("vy-podkhodili-k-ranenomu")` | act1.dva-okhrannika.ostavit-vopros-bez-otveta.c001 |
| 2183 | act1.razgovor-kotoryy-nikto-ne-planiroval | Если передатчик остался лежать в коридоре: | `flag("peredatchik-ostalsya-lezhat-v-koridore")` | act1.razgovor-kotoryy-nikto-ne-planiroval.pochemu-vy-ne-doveryaete-drug-drugu.c001 |
| 3527 | act1.beloe | Если группа шла проспектом: | `flag("gruppa-shla-prospektom")` | act1.beloe.skazat-parol.c001 |
| 3533 | act1.beloe | Если группа шла через рынок: | `flag("gruppa-shla-cherez-rynok")` | act1.beloe.skazat-parol.c002 |
| 3537 | act1.beloe | Если группа шла дворами: | `flag("gruppa-shla-dvorami")` | act1.beloe.skazat-parol.c003 |
| 3633 | act1.klub-yakor | Если Вы полезете в терминал руками: | `flag("vy-polezete-v-terminal-rukami")` | act1.klub-yakor.pokazhi-zhurnal-bronirovaniya-inache-naydu-sam.c001 |
| 3637 | act1.klub-yakor | Если только потребовали показать: | `flag("tolko-potrebovali-pokazat")` | act1.klub-yakor.pokazhi-zhurnal-bronirovaniya-inache-naydu-sam.c002 |
| 3651 | act1.klub-yakor | Если Вы до этого не угрожали бармену и не показывали ему чип: | `!flag("vy-do-etogo-ugrozhali-barmenu-i-pokazyvali-emu-c")` | act1.klub-yakor.skhvatit-za-vorotnik.c001 |
| 3659 | act1.klub-yakor | Если до этого Вы уже требовали у бармена комнату силой: | `flag("do-etogo-vy-uzhe-trebovali-u-barmena-komnatu-sil")` | act1.klub-yakor.skhvatit-za-vorotnik.c002 |
| 3836 | act1.klub-yakor | Если группа шла проспектом: | `flag("gruppa-shla-prospektom")` | act1.klub-yakor.my-razgruzim-postavku-troe-na-odnu-noch.c001 |
| 4363 | act1.postavka | Если Вы уже спросили у бармена, чьё это железо: | `flag("vy-uzhe-sprosili-u-barmena-che-eto-zhelezo")` | act1.postavka.vtoroy-zamok.c001 |
| 5085 | act1.komu-nadoelo-pervym | Если Вы уже спрашивали её про рывок — тогда, у выхода из крыла: | `flag("vy-uzhe-sprashivali-ee-pro-ryvok-togda-u-vykhoda")` | act1.komu-nadoelo-pervym.intro.c001 |
| 5557 | act1.utro-kotoroe-ne-dolzhno-bylo-nachatsya | Если чип уже показывали бармену: | `flag("chip-uzhe-pokazyvali-barmenu")` | act1.utro-kotoroe-ne-dolzhno-bylo-nachatsya.intro.c001 |
| 5651 | act1.utro-kotoroe-ne-dolzhno-bylo-nachatsya | Если Вы угрожали бармену или показывали ему чип: | `flag("vy-ugrozhali-barmenu") || flag("pokazyvali-emu-chip")` | act1.utro-kotoroe-ne-dolzhno-bylo-nachatsya.ty-mozhesh-dat-nam-vykhod.c001 |
| 5837 | act1.nalet-na-yakor | Если Вы уже показывали бармену чип: | `flag("vy-uzhe-pokazyvali-barmenu-chip")` | act1.nalet-na-yakor.uvesti-presledovateley-ot-posetiteley.c001 |
| 5925 | act1.nalet-na-yakor | Если Вы уже показывали бармену чип: | `flag("vy-uzhe-pokazyvali-barmenu-chip")` | act1.nalet-na-yakor.otklyuchit-pitanie-v-sluzhebnom-schitke.c001 |
| 6495 | act1.kvitantsiya-za-vozdukh | Если в канале Вы выбрали человека, который разбирается в имплантах: | `flag("v-kanale-vy-vybrali-cheloveka-kotoryy-razbiraets")` | act1.kvitantsiya-za-vozdukh.masterskaya-brasletov.c001 |
| 6517 | act1.kvitantsiya-za-vozdukh | Если в канале Вы выбрали другую дорогу: | `flag("v-kanale-vy-vybrali-druguyu-dorogu")` | act1.kvitantsiya-za-vozdukh.masterskaya-brasletov.c002 |
| 6612 | act1.kvitantsiya-za-vozdukh | Если жетон ещё у Вас: | `flag("zheton-esche-u-vas")` | act1.kvitantsiya-za-vozdukh.predlozhit-pomosch.c001 |
| 6640 | act1.kvitantsiya-za-vozdukh | Если жетона уже нет: | `!flag("zhetona-uzhe")` | act1.kvitantsiya-za-vozdukh.predlozhit-pomosch.c002 |
| 6694 | act1.kvitantsiya-za-vozdukh | Если жетон ещё у Вас: | `flag("zheton-esche-u-vas")` | act1.kvitantsiya-za-vozdukh.dat-zheton.c001 |
| 6714 | act1.kvitantsiya-za-vozdukh | Если жетона уже нет: | `!flag("zhetona-uzhe")` | act1.kvitantsiya-za-vozdukh.dat-zheton.c002 |
| 7277 | act1.marshrut-kotoryy-nikto-ne-podtverzhdal | Если передатчик остался лежать в коридоре: | `flag("peredatchik-ostalsya-lezhat-v-koridore")` | act1.marshrut-kotoryy-nikto-ne-podtverzhdal.intro.c001 |
| 7301 | act1.marshrut-kotoryy-nikto-ne-podtverzhdal | Если передатчик остался лежать в коридоре: | `flag("peredatchik-ostalsya-lezhat-v-koridore")` | act1.marshrut-kotoryy-nikto-ne-podtverzhdal.intro.c002 |
| 7398 | act1.dver-za-kotoroy-zhdut | Если Вы шли напролом по журналу маршрута: | `flag("vy-shli-naprolom-po-zhurnalu-marshruta")` | act1.dver-za-kotoroy-zhdut.intro.c001 |
| 7402 | act1.dver-za-kotoroy-zhdut | Если Вы сначала осмотрели техдвор: | `flag("vy-snachala-osmotreli-tekhdvor")` | act1.dver-za-kotoroy-zhdut.intro.c002 |
| 7572 | act1.dver-za-kotoroy-zhdut | Если Вы не показывали ей запястье: | `!flag("vy-pokazyvali-ey-zapyaste")` | act1.dver-za-kotoroy-zhdut.dannye-peredatchika.c001 |
| 8040 | act1.napadenie-cherez-okno | Если Вы говорили с ним в процедурной: | `flag("vy-govorili-s-nim-v-protsedurnoy")` | act1.napadenie-cherez-okno.intro.c001 |
| 8044 | act1.napadenie-cherez-okno | Если Вы помогли Агате собрать сумку: | `flag("vy-pomogli-agate-sobrat-sumku")` | act1.napadenie-cherez-okno.intro.c002 |
| 8048 | act1.napadenie-cherez-okno | Если Вы ушли, оставив Агату доделывать повязку: | `flag("vy-ushli-ostaviv-agatu-dodelyvat-povyazku")` | act1.napadenie-cherez-okno.intro.c003 |
| 8167 | act1.napadenie-cherez-okno | Если Вы позволили Глории бросить гранату в проём: | `flag("vy-pozvolili-glorii-brosit-granatu-v-proem")` | act1.napadenie-cherez-okno.doprosit-vyzhivshego.c001 |
| 8177 | act1.napadenie-cherez-okno | Если Вы не позволили Глории бросить: | `!flag("vy-pozvolili-glorii-brosit")` | act1.napadenie-cherez-okno.doprosit-vyzhivshego.c002 |
| 8229 | act1.napadenie-cherez-okno | Если Вы говорили с ним в процедурной: | `flag("vy-govorili-s-nim-v-protsedurnoy")` | act1.napadenie-cherez-okno.ty-znal-chto-zdes-patsient.c001 |
| 8233 | act1.napadenie-cherez-okno | Если Вы позволили Глории бросить гранату в проём: | `flag("vy-pozvolili-glorii-brosit-granatu-v-proem")` | act1.napadenie-cherez-okno.ty-znal-chto-zdes-patsient.c002 |
| 8611 | act1.patsient-kotoryy-ne-khochet-byt-blagodarnym | Если Вы предлагали ему идти с Вами: | `flag("vy-predlagali-emu-idti-s-vami")` | act1.patsient-kotoryy-ne-khochet-byt-blagodarnym.pozvat-agatu.c001 |
| 8874 | act1.vkhod-ne-dlya-nikh | Если Вы забрали пластину: | `flag("vy-zabrali-plastinu")` | act1.vkhod-ne-dlya-nikh.intro.c001 |
| 8882 | act1.vkhod-ne-dlya-nikh | Если пластину не забрали: | `!flag("plastinu-zabrali")` | act1.vkhod-ne-dlya-nikh.intro.c002 |
| 9472 | act1.sdelka-kotoraya-mozhet-zakonchitsya-nichem | Если Вы торговались, повернулись к двери или пригрозили ей разоблачением: | `flag("vy-torgovalis-povernulis-k-dveri") || flag("prigrozili-ey-razoblacheniem")` | act1.sdelka-kotoraya-mozhet-zakonchitsya-nichem.zakhvat-zalozhnitsy.c001 |
| 9532 | act1.sdelka-kotoraya-mozhet-zakonchitsya-nichem | Если Вы соврёте про сестру уже под резаком: | `flag("vy-sovrete-pro-sestru-uzhe-pod-rezakom")` | act1.sdelka-kotoraya-mozhet-zakonchitsya-nichem.tragediya-lozh-pri-zalozhnitse.c001 |
| 9562 | act1.sdelka-kotoraya-mozhet-zakonchitsya-nichem | Если Вы прикажете Ирене брать её уже под резаком: | `flag("vy-prikazhete-irene-brat-ee-uzhe-pod-rezakom")` | act1.sdelka-kotoraya-mozhet-zakonchitsya-nichem.tragediya-ugroza-pri-zalozhnitse.c001 |
| 9652 | act1.sdelka-kotoraya-mozhet-zakonchitsya-nichem | Если Вы остановились на логике терминала — или если Ирена до этого проверяла Ваши решения ... | `flag("vy-ostanovilis-na-logike-terminala") || !flag("esli-irena-do-etogo-proveryala-vashi-resheniya-d")` | act1.sdelka-kotoraya-mozhet-zakonchitsya-nichem.prut-vniz.c001 |
| 9676 | act1.sdelka-kotoraya-mozhet-zakonchitsya-nichem | Если Вы начали защищать Либерти словами — или если Ирена уже решила, что этот вопрос слова... | `flag("vy-nachali-zaschischat-liberti-slovami") || !flag("esli-irena-uzhe-reshila-chto-etot-vopros-slovami")` | act1.sdelka-kotoraya-mozhet-zakonchitsya-nichem.otoydi-ya-sama.c001 |
| 9686 | act1.sdelka-kotoraya-mozhet-zakonchitsya-nichem | Если доверие группы ещё держится — трещина прошла только по Ирене: | `flag("doverie-gruppy-esche-derzhitsya-treschina-proshl")` | act1.sdelka-kotoraya-mozhet-zakonchitsya-nichem.otoydi-ya-sama.c002 |
| 9723 | act1.sdelka-kotoraya-mozhet-zakonchitsya-nichem | Если доверие рухнуло у всех сразу — у Ирены, у Глории и у Либерти: | `flag("doverie-rukhnulo-u-vsekh-srazu-u-ireny-u-glorii")` | act1.sdelka-kotoraya-mozhet-zakonchitsya-nichem.ostatsya.c001 |
| 9816 | act1.okhrana-uzla | Если Вы разрешили Глории бросить банку в проход: | `flag("vy-razreshili-glorii-brosit-banku-v-prokhod")` | act1.okhrana-uzla.ne-razreshat.c001 |
| 9966 | act1.tsena-ispravlennoy-zapisi | Если группа прикрыла его в бою: | `flag("gruppa-prikryla-ego-v-boyu")` | act1.tsena-ispravlennoy-zapisi.intro.c001 |
| 9998 | act1.tsena-ispravlennoy-zapisi | Позже, при уходе: | `flag("pozzhe-pri-ukhode")` | act1.tsena-ispravlennoy-zapisi.obrabotat-ranu-i-dat-kopiyu.c001 |
| 10008 | act1.tsena-ispravlennoy-zapisi | Если группа защищала посторонних или помогала работникам узла: | `flag("gruppa-zaschischala-postoronnikh") || flag("pomogala-rabotnikam-uzla")` | act1.tsena-ispravlennoy-zapisi.ubedit-otlozhit-otpravku.c001 |
| 10022 | act1.tsena-ispravlennoy-zapisi | Если не защищала: | `!flag("zaschischala")` | act1.tsena-ispravlennoy-zapisi.ubedit-otlozhit-otpravku.c002 |
| 10163 | act1.razgovor-na-lestnitse | Если терминал у техника отобрали силой — или если в зале остался его труп: | `flag("terminal-u-tekhnika-otobrali-siloy") || flag("esli-v-zale-ostalsya-ego-trup")` | act1.razgovor-na-lestnitse.spustitsya-i-uyti.c001 |
| 10449 | act1.schet-posle-reyda | Если жетон ушёл в городе — на суп в овощном ряду или на турникет: | `flag("zheton-ushel-v-gorode-na-sup-v-ovoschnom-ryadu") || flag("na-turniket")` | act1.schet-posle-reyda.intro.c001 |
| 10453 | act1.schet-posle-reyda | Если жетон ещё у группы: | `flag("zheton-esche-u-gruppy")` | act1.schet-posle-reyda.intro.c002 |
| 11149 | act1.papka-na-stole | Если папку не открывали сразу: | `!flag("papku-otkryvali-srazu")` | act1.papka-na-stole.intro.c001 |
| 11153 | act1.papka-na-stole | Если папку открыли сразу: | `flag("papku-otkryli-srazu")` | act1.papka-na-stole.intro.c002 |
| 11159 | act1.papka-na-stole | Если папку открыли сразу: | `flag("papku-otkryli-srazu")` | act1.papka-na-stole.intro.c003 |
| 11163 | act1.papka-na-stole | Если папку не открывали сразу: | `!flag("papku-otkryvali-srazu")` | act1.papka-na-stole.intro.c004 |
| 11481 | act1.lestnitsa | Если у группы нет бумажной копии: | `!flag("u-gruppy-bumazhnoy-kopii")` | act1.lestnitsa.intro.c001 |
| 11734 | act1.vykhod-kotoryy-nichego-ne-stiraet | Если Ирена уже несколько раз использовала усиленный рывок: | `flag("irena-uzhe-neskolko-raz-ispolzovala-usilennyy-ry")` | act1.vykhod-kotoryy-nichego-ne-stiraet.otpravit-irenu-odnu.c001 |
| 11742 | act1.vykhod-kotoryy-nichego-ne-stiraet | Если после этого потребовать от неё второй рывок: | `flag("posle-etogo-potrebovat-ot-nee-vtoroy-ryvok")` | act1.vykhod-kotoryy-nichego-ne-stiraet.otpravit-irenu-odnu.c002 |
| 11750 | act1.vykhod-kotoryy-nichego-ne-stiraet | Если техника на узле оставили в живых и не принуждали: | `!flag("tekhnika-na-uzle-ostavili-v-zhivykh-i-prinuzhdal")` | act1.vykhod-kotoryy-nichego-ne-stiraet.servisnaya-otmetka-v-tonnele.c001 |
| 11760 | act1.vykhod-kotoryy-nichego-ne-stiraet | Если техника убили или запугали: | `flag("tekhnika-ubili") || flag("zapugali")` | act1.vykhod-kotoryy-nichego-ne-stiraet.servisnaya-otmetka-v-tonnele.c002 |
| 12017 | act1.pravo-na-sleduyuschiy-shag | Если Вы предлагали Глорию как плату: | `flag("vy-predlagali-gloriyu-kak-platu")` | act1.pravo-na-sleduyuschiy-shag.spor.c001 |
| 12021 | act1.pravo-na-sleduyuschiy-shag | Если не предлагали: | `!flag("predlagali")` | act1.pravo-na-sleduyuschiy-shag.spor.c002 |
| 12056 | act1.pravo-na-sleduyuschiy-shag | Если шашка осталась у группы: | `flag("shashka-ostalas-u-gruppy")` | act1.pravo-na-sleduyuschiy-shag.iskhodnyy-zhurnal-k-9.c001 |
| 12060 | act1.pravo-na-sleduyuschiy-shag | Если шашки в сумке нет — Вы отдали её Ирене или она замкнула в жёлобе: | `!flag("shashki-v-sumke-vy-otdali-ee-irene") || flag("ona-zamknula-v-zhelobe")` | act1.pravo-na-sleduyuschiy-shag.iskhodnyy-zhurnal-k-9.c002 |
| 12202 | act1.litso-v-tranzitnom-zale | Если копию оставили у группы: | `flag("kopiyu-ostavili-u-gruppy")` | act1.litso-v-tranzitnom-zale.posledniy-kadr.c001 |

## 5. What closes this list

- decide which names are real game state (an item the party carries, a promise, a wound) and
  which are only the author's shorthand for "the player picked this option earlier"
- for the shorthand ones, name the option and they become `chosen("option id")`, which works today
- for a repeated question use the term from section 2: `flag("visit.<branch id>") > 1` is written by
  the engine itself on every entry into that branch, no authoring anywhere else needed
- for anything a line of dialogue states about the world, the engine still has no writer: only menu
  choices, seen nodes and branch entries are recorded, so those names stay the author's to define
- write the expression in Rezonance/Condition Binder (or into the JSON above) and reimport
