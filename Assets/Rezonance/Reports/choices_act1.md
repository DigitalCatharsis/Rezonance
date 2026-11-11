# REZONANCE — потоки и значки выборов (act1)

Приоритет решения: скобка автора > флаг v1 (то, что уже стояло в act1.json) > правило вопроса > молчание (advance).
Словарь: `Tools/vn_choice_semantics.cjs`; тот же словарь генерирует `VNChoiceSemantics.cs`, которым пользуется UI.

## Решила скобка автора — 0

Эти пункты Редактор разметил сам; правило к ним не применялось.

- пусто

## Вернуло меню правило вопроса — проверить — 165

Вопрос по форме, скобки нет: движок отдаст это меню обратно. Если вопрос здесь звучит как приказ или как дело, поставьте в конце строки `(продолжить)`.

| строка источника | узел меню | пункт | что написано | поток | значок |
|---|---|---|---|---|---|
| 39 | `act1.belaya-komnata.intro.m001` | `m001-o1` | Что вы мне ввели? | return | speech |
| 39 | `act1.belaya-komnata.intro.m001` | `m001-o2` | Сколько я здесь? | return | speech |
| 182 | `act1.oshibka-pokhozhaya-na-shans.intro.m001` | `m001-o1` | Что происходит? | return | speech |
| 182 | `act1.oshibka-pokhozhaya-na-shans.intro.m001` | `m001-o2` | Кто-нибудь меня слышит? | return | speech |
| 280 | `act1.oshibka-pokhozhaya-na-shans.obschiy-final-pobega.m001` | `m001-o1` | Как тебя зовут? | return | speech |
| 280 | `act1.oshibka-pokhozhaya-na-shans.obschiy-final-pobega.m001` | `m001-o2` | Что со мной делали? | return | speech |
| 280 | `act1.oshibka-pokhozhaya-na-shans.obschiy-final-pobega.m001` | `m001-o3` | Ты одна? | return | speech |
| 280 | `act1.oshibka-pokhozhaya-na-shans.obschiy-final-pobega.m001` | `m001-o4` | Почему у тебя кровь? | return | speech |
| 462 | `act1.imya-kotorogo-net.intro.m001` | `m001-o1` | Почему ты всё-таки вернулась за мной? | return | speech |
| 462 | `act1.imya-kotorogo-net.intro.m001` | `m001-o2` | Что означают индикаторы? | return | speech |
| 518 | `act1.imya-kotorogo-net.chto` | `m001-o2` | Спросить, что значит красное. | return | speech |
| 800 | `act1.signal.intro.m001` | `m001-o4` | Victis. Это что-то тебе говорит? | return | speech |
| 800 | `act1.signal.intro.m001` | `m001-o5` | Ты знаешь, кто в восточном секторе? | return | speech |
| 800 | `act1.signal.intro.m001` | `m001-o6` | Сальватор. Кто он? | return | speech |
| 800 | `act1.signal.intro.m001` | `m001-o7` | Почему ты не потребовала от Сальватора объяснений? | return | speech |
| 800 | `act1.signal.intro.m001` | `m001-o8` | Почему ты сказала своё имя — будто заключила договор? | return | speech |
| 1107 | `act1.kamera-s-narisovannoy-dveryu.uzkaya-dver-bez-nomera.m001` | `m001-o1` | Почему ты не подошла к выходу? | return | speech |
| 1107 | `act1.kamera-s-narisovannoy-dveryu.uzkaya-dver-bez-nomera.m001` | `m001-o2` | Что с тобой сделали? | return | speech |
| 1107 | `act1.kamera-s-narisovannoy-dveryu.uzkaya-dver-bez-nomera.m001` | `m001-o3` | Рисунок. Он помогает? | return | speech |
| 1273 | `act1.kamera-s-narisovannoy-dveryu.idti-ne` | `m001-o2` | Уговаривать не буду. Идёшь или нет? | return | speech |
| 1367 | `act1.kamera-s-narisovannoy-dveryu.za-tyazheloy-dveryu.m001` | `m001-o2` | Спросить у раненого охранника, куда ведёт дверь. | return | speech |
| 1520 | `act1.kamera-s-narisovannoy-dveryu.obschiy-final.m001` | `m001-o1` | Что будет, если рывок повторится? | return | fist |
| 1520 | `act1.kamera-s-narisovannoy-dveryu.obschiy-final.m001` | `m001-o2` | Ты можешь контролировать силу? | return | speech |
| 1520 | `act1.kamera-s-narisovannoy-dveryu.obschiy-final.m001` | `m001-o3` | Почему ты скрываешь дрожь? | return | speech |
| 1520 | `act1.kamera-s-narisovannoy-dveryu.obschiy-final.m001` | `m001-o4` | Это сделало тебя лучше? | return | speech |
| 1818 | `act1.chto-brosit-a-komu.intro.m001` | `m001-o1` | Откуда ты знаешь, куда бросить? | return | speech |
| 1818 | `act1.chto-brosit-a-komu.intro.m001` | `m001-o2` | Почему я умею собирать такие вещи? | return | speech |
| 1818 | `act1.chto-brosit-a-komu.intro.m001` | `m001-o3` | Почему мы не можем просто драться? | return | speech |
| 1818 | `act1.chto-brosit-a-komu.intro.m001` | `m001-o4` | Ты доверяешь мне устройство? | return | speech |
| 2167 | `act1.razgovor-kotoryy-nikto-ne-planiroval.intro.m001` | `m001-o1` | Что ты почувствовала, когда вцепилась в банку? | return | speech |
| 2167 | `act1.razgovor-kotoryy-nikto-ne-planiroval.intro.m001` | `m001-o2` | Ты хотела ударить её? | return | speech |
| 2167 | `act1.razgovor-kotoryy-nikto-ne-planiroval.intro.m001` | `m001-o3` | Почему вы не доверяете друг другу? | return | speech |
| 2167 | `act1.razgovor-kotoryy-nikto-ne-planiroval.intro.m001` | `m001-o4` | Сколько у нас времени? | return | speech |
| 2765 | `act1.dve-tochki-nablyudeniya.intro.m001` | `m001-o1` | Что система может узнать через импланты? | return | speech |
| 2765 | `act1.dve-tochki-nablyudeniya.intro.m001` | `m001-o2` | Как люди попадают в такие места? | return | speech |
| 2765 | `act1.dve-tochki-nablyudeniya.intro.m001` | `m001-o3` | Почему никто на нас не смотрит? | return | speech |
| 2902 | `act1.terminal-kotoryy-khochet-pomoch.intro.m001` | `m001-o1` | Почему вы не отключите имплант? | return | speech |
| 3389 | `act1.beloe.aktivirovat-chip.m001` | `m001-o1` | Открытый канал. Это был ты? | return | speech |
| 3389 | `act1.beloe.aktivirovat-chip.m001` | `m001-o2` | Кто такой посредник? | return | speech |
| 3434 | `act1.beloe.kto-takoy-posrednik.m001` | `m001-o1` | Ты доверяешь Сальватору? | return | speech |
| 3434 | `act1.beloe.kto-takoy-posrednik.m001` | `m001-o2` | Что может услышать кто-то ещё? | return | speech |
| 3434 | `act1.beloe.kto-takoy-posrednik.m001` | `m001-o3` | Почему он не сказал, кто нас ждёт? | return | speech |
| 3434 | `act1.beloe.kto-takoy-posrednik.m001` | `m001-o4` | Ферма. Что это за слово? | return | speech |
| 3434 | `act1.beloe.kto-takoy-posrednik.m001` | `m001-o5` | Может, уйти? | return | speech |
| 3599 | `act1.klub-yakor.intro.m001` | `m001-o4` | Кто обычно бронирует комнаты? | return | speech |
| 3599 | `act1.klub-yakor.intro.m001` | `m001-o5` | Вы давно здесь работаете? | return | speech |
| 3599 | `act1.klub-yakor.intro.m001` | `m001-o6` | У вас часто бывают люди без документов? | return | speech |
| 3599 | `act1.klub-yakor.intro.m001` | `m001-o7` | Ферма. Слышали это слово? | return | speech |
| 3997 | `act1.klub-yakor.poyti-k-drugomu-sluzhebnomu-vkhodu-i-dozhdatsya.m001` | `m001-o1` | Можно позвонить? | return | speech |
| 4362 | `act1.postavka.zanesti-ego-v-kladovku-zapechatannym.m001` | `m001-o2` | Спросить, почему на кладовой без товара стоит электронный замок. | return | speech |
| 4617 | `act1.kladovaya-bez` | `m001-o1` | Как мы сюда попали? | return | speech |
| 4617 | `act1.kladovaya-bez` | `m001-o2` | Что с нами делали? | return | speech |
| 4617 | `act1.kladovaya-bez` | `m001-o3` | Что мы будем делать дальше? | return | speech |
| 4617 | `act1.kladovaya-bez` | `m001-o4` | Можно посмотреть на чип? | return | speech |
| 4617 | `act1.kladovaya-bez` | `m001-o5` | Зачем ты с нами? | return | speech |
| 4617 | `act1.kladovaya-bez` | `m001-o6` | Который час? | return | speech |
| 4667 | `act1.kladovaya-bez` | `m001-o1` | Что такое стабилизация? | return | speech |
| 4667 | `act1.kladovaya-bez` | `m001-o2` | Вы знали друг друга до учреждения? | return | speech |
| 4728 | `act1.kladovaya-bez` | `m001-o1` | Спросить о них по отдельности. | return | speech |
| 4728 | `act1.kladovaya-bez` | `m001-o2` | Что на самом деле делает Сальватор? | return | speech |
| 4757 | `act1.kladovaya-bez` | `m001-o1` | Почему память потерял только я? | return | speech |
| 4757 | `act1.kladovaya-bez` | `m001-o2` | Что случилось с тобой во время того рывка? | return | speech |
| 4864 | `act1.kladovaya-bez` | `m001-o1` | Что на самом деле делает Сальватор? | return | speech |
| 4864 | `act1.kladovaya-bez` | `m001-o2` | Спросить о них по отдельности. | return | speech |
| 4903 | `act1.kladovaya-bez` | `m001-o1` | Ирена, что ты не помнишь? | return | speech |
| 4903 | `act1.kladovaya-bez` | `m001-o2` | Глория, что ты рисовала до всего этого? | return | speech |
| 4903 | `act1.kladovaya-bez` | `m001-o3` | А что помню я? | return | speech |
| 4975 | `act1.kladovaya-bez` | `m001-o3` | Уйти от ответа: А ты зачем вернулась? | return | speech |
| 5119 | `act1.komu-nadoelo-pervym.intro.m001` | `m001-o1` | Ты снова так сделаешь, если нам будет грозить захват? | return | speech |
| 5119 | `act1.komu-nadoelo-pervym.intro.m001` | `m001-o3` | Ты боишься нас? | return | speech |
| 5336 | `act1.paltsy-ne-razzhimayutsya.intro.m001` | `m001-o3` | Использовать момент: Что с тобой сделали? | return | speech |
| 5591 | `act1.utro-kotoroe-ne-dolzhno-bylo-nachatsya.intro.m001` | `m001-o1` | Ты знал, кто мы? | return | speech |
| 5591 | `act1.utro-kotoroe-ne-dolzhno-bylo-nachatsya.intro.m001` | `m001-o2` | Почему сказал, что брони не было? | return | speech |
| 5591 | `act1.utro-kotoroe-ne-dolzhno-bylo-nachatsya.intro.m001` | `m001-o3` | Кто тебе платит? | return | speech |
| 5591 | `act1.utro-kotoroe-ne-dolzhno-bylo-nachatsya.intro.m001` | `m001-o4` | Ты можешь дать нам выход? | return | speech |
| 6844 | `act1.kvitantsiya-za-vozdukh.vstrecha-s-nikoy.m001` | `m001-o1` | Кто ты? | return | speech |
| 6844 | `act1.kvitantsiya-za-vozdukh.vstrecha-s-nikoy.m001` | `m001-o2` | Почему ты приняла нас за отказников? | return | speech |
| 6844 | `act1.kvitantsiya-za-vozdukh.vstrecha-s-nikoy.m001` | `m001-o3` | Что здесь называют нестабильными? | return | speech |
| 6844 | `act1.kvitantsiya-za-vozdukh.vstrecha-s-nikoy.m001` | `m001-o4` | Кто такие серые? | return | speech |
| 6844 | `act1.kvitantsiya-za-vozdukh.vstrecha-s-nikoy.m001` | `m001-o5` | Ты знаешь, что такое ферма? | return | speech |
| 6844 | `act1.kvitantsiya-za-vozdukh.vstrecha-s-nikoy.m001` | `m001-o6` | Ты можешь скрыть наши сигналы? | return | speech |
| 6844 | `act1.kvitantsiya-za-vozdukh.vstrecha-s-nikoy.m001` | `m001-o7` | Ты знаешь мастерские, где чинят приёмники и утюги? | return | speech |
| 6844 | `act1.kvitantsiya-za-vozdukh.vstrecha-s-nikoy.m001` | `m001-o8` | Кто здесь работает со старыми форматами записей? | return | speech |
| 6844 | `act1.kvitantsiya-za-vozdukh.vstrecha-s-nikoy.m001` | `m001-o9` | Почему ты нам помогаешь? | return | speech |
| 7063 | `act1.vopros-kotoryy-nika-ne-khochet-slyshat.intro.m001` | `m001-o2` | Сколько стоит расследование? | return | speech |
| 7079 | `act1.vopros-kotoryy-nika-ne-khochet-slyshat.ostavit-vopros.m001` | `m001-o1` | Спросить ещё раз. | return | speech |
| 7274 | `act1.rebenok-s-dvumya-profilyami.poprosit-pogovorit-s` | `m001-o1` | Спросить, кого именно подтвердили. | return | speech |
| 7387 | `act1.marshrut-kotoryy-nikto-ne-podtverzhdal.intro.m001` | `m001-o3` | Кто писал этот журнал? | return | speech |
| 7538 | `act1.dver-za-kotoroy-zhdut.pervye-voprosy-k-agate.m001` | `m001-o1` | Кто ты? | return | speech |
| 7538 | `act1.dver-za-kotoroy-zhdut.pervye-voprosy-k-agate.m001` | `m001-o3` | Чем ты занималась здесь? | return | speech |
| 7538 | `act1.dver-za-kotoroy-zhdut.pervye-voprosy-k-agate.m001` | `m001-o4` | Что ты можешь сделать с нашими имплантами? | return | speech |
| 7538 | `act1.dver-za-kotoroy-zhdut.pervye-voprosy-k-agate.m001` | `m001-o6` | Ты знаешь слово "ферма"? | return | speech |
| 7720 | `act1.dver-za-kotoroy-zhdut.dannye-peredatchika.m001` | `m001-o1` | Идём дальше. Что в этом здании? | return | speech |
| 7720 | `act1.dver-za-kotoroy-zhdut.dannye-peredatchika.m001` | `m001-o2` | Почему ты осталась здесь, если приём окончен? | return | speech |
| 7720 | `act1.dver-za-kotoroy-zhdut.dannye-peredatchika.m001` | `m001-o3` | Что значит "ручная сверка"? | return | speech |
| 7720 | `act1.dver-za-kotoroy-zhdut.dannye-peredatchika.m001` | `m001-o4` | Можно забрать носитель? | return | speech |
| 7867 | `act1.istoriya-agaty-ne-ispoved-a-dopros.intro.m001` | `m001-o1` | Ты могла отказаться? | return | speech |
| 7867 | `act1.istoriya-agaty-ne-ispoved-a-dopros.intro.m001` | `m001-o2` | Ищешь искупления? | return | speech |
| 7999 | `act1.pochemu-za-agatoy-prishli.intro.m001` | `m001-o4` | Настоять: Почему ты в базе как активный специалист? | return | speech |
| 8231 | `act1.napadenie-cherez` | `m001-o3` | Ты знал, что здесь пациент? | return | speech |
| 8514 | `act1.chelovek-kotoryy-ne-boets.voprosy-k-agate.m001` | `m001-o1` | Ты не боишься, что снова начнёшь делать то же самое? | return | speech |
| 8514 | `act1.chelovek-kotoryy-ne-boets.voprosy-k-agate.m001` | `m001-o2` | Почему ты не пошла к властям и не рассказала всё? | return | speech |
| 8514 | `act1.chelovek-kotoryy-ne-boets.voprosy-k-agate.m001` | `m001-o3` | Что будет, если ты отключишь имплант человека и он пострадает? | return | speech |
| 8514 | `act1.chelovek-kotoryy-ne-boets.voprosy-k-agate.m001` | `m001-o4` | Ты можешь научить меня отключать импланты? | return | speech |
| 8612 | `act1.patsient-kotoryy-ne-khochet-byt-blagodarnym.chto` | `m001-o1` | Ты хочешь, чтобы мы помогли тебе найти сестру? | return | speech |
| 8612 | `act1.patsient-kotoryy-ne-khochet-byt-blagodarnym.chto` | `m001-o2` | Ты хочешь вернуть прежние чувства, даже если вернётся паника? | return | speech |
| 8612 | `act1.patsient-kotoryy-ne-khochet-byt-blagodarnym.chto` | `m001-o3` | Ты хочешь, чтобы Агата ушла? | return | speech |
| 8612 | `act1.patsient-kotoryy-ne-khochet-byt-blagodarnym.chto` | `m001-o4` | Идёшь с нами? | return | speech |
| 8869 | `act1.ne-baza-a-zadacha.voprosy-pered-vyborom.m001` | `m001-o1` | Что такое "Гармония"? | return | speech |
| 8869 | `act1.ne-baza-a-zadacha.voprosy-pered-vyborom.m001` | `m001-o2` | Почему узел не отключён? | return | speech |
| 8869 | `act1.ne-baza-a-zadacha.voprosy-pered-vyborom.m001` | `m001-o3` | Кто-то уже скрывает людей? | return | speech |
| 8869 | `act1.ne-baza-a-zadacha.voprosy-pered-vyborom.m001` | `m001-o4` | Можно просто уехать из города? | return | speech |
| 8988 | `act1.vkhod-ne-dlya-nikh.razvedka.m001` | `m001-o1` | Что мы будем менять? | return | speech |
| 8988 | `act1.vkhod-ne-dlya-nikh.razvedka.m001` | `m001-o2` | Кто ещё может быть внутри? | return | speech |
| 8988 | `act1.vkhod-ne-dlya-nikh.razvedka.m001` | `m001-o3` | Что случится с районом, если узел отключится? | return | speech |
| 9098 | `act1.zhenschina-za-terminalom.voprosy-k-liberti.m001` | `m001-o1` | Кто ты такая? | return | speech |
| 9098 | `act1.zhenschina-za-terminalom.voprosy-k-liberti.m001` | `m001-o2` | Почему ты удаляешь записи? | return | speech |
| 9098 | `act1.zhenschina-za-terminalom.voprosy-k-liberti.m001` | `m001-o3` | Ты работаешь на сопротивление? | return | speech |
| 9098 | `act1.zhenschina-za-terminalom.voprosy-k-liberti.m001` | `m001-o4` | Почему система восстанавливает копию? | return | speech |
| 9098 | `act1.zhenschina-za-terminalom.voprosy-k-liberti.m001` | `m001-o5` | Что ты пытаешься стереть? | return | speech |
| 9098 | `act1.zhenschina-za-terminalom.voprosy-k-liberti.m001` | `m001-o6` | Ты знаешь Сальватора? | return | speech |
| 9098 | `act1.zhenschina-za-terminalom.voprosy-k-liberti.m001` | `m001-o8` | Что за графа "доноры" в транспортных журналах? | return | speech |
| 9248 | `act1.sdelka-kotoraya-mozhet-zakonchitsya-nichem.razgovor-do-sdelki.m001` | `m001-o1` | Что ты знаешь о V.V.? | return | speech |
| 9248 | `act1.sdelka-kotoraya-mozhet-zakonchitsya-nichem.razgovor-do-sdelki.m001` | `m001-o2` | Почему ты ищешь сестру именно здесь? | return | speech |
| 9248 | `act1.sdelka-kotoraya-mozhet-zakonchitsya-nichem.razgovor-do-sdelki.m001` | `m001-o3` | Что будет, если ты найдёшь её, а она не захочет возвращаться? | return | speech |
| 9248 | `act1.sdelka-kotoraya-mozhet-zakonchitsya-nichem.razgovor-do-sdelki.m001` | `m001-o4` | Как ты относишься к обязательной стабилизации? | return | speech |
| 9248 | `act1.sdelka-kotoraya-mozhet-zakonchitsya-nichem.razgovor-do-sdelki.m001` | `m001-o5` | Ты вообще собираешься нам помогать? | return | speech |
| 9248 | `act1.sdelka-kotoraya-mozhet-zakonchitsya-nichem.razgovor-do-sdelki.m001` | `m001-o6` | Контур восстановления — это то, что мы называем "фермой"? | return | speech |
| 10192 | `act1.razgovor-na-lestnitse.voprosy-k-liberti` | `m001-o1` | Ты считаешь, что я должен был помочь? | return | speech |
| 10192 | `act1.razgovor-na-lestnitse.voprosy-k-liberti` | `m001-o2` | Если сестра не захочет возвращаться, ты оставишь её? | return | speech |
| 10192 | `act1.razgovor-na-lestnitse.voprosy-k-liberti` | `m001-o3` | Ты всегда говоришь так, будто споришь сама с собой? | return | speech |
| 10297 | `act1.funktsioniruet.voprosy-k-liberti` | `m001-o1` | Когда ты видела её в последний раз? | return | speech |
| 10297 | `act1.funktsioniruet.voprosy-k-liberti` | `m001-o2` | Почему ты думаешь, что она не может сама выйти? | return | speech |
| 10297 | `act1.funktsioniruet.voprosy-k-liberti` | `m001-o3` | Что значит "функционирует" — своими словами? | return | speech |
| 10297 | `act1.funktsioniruet.voprosy-k-liberti` | `m001-o4` | Ты знаешь, чего она хотела до программы? | return | speech |
| 10297 | `act1.funktsioniruet.voprosy-k-liberti` | `m001-o5` | Ты хочешь спасти её или вернуть прежнюю? | return | speech |
| 10469 | `act1.stroki-posle-tishiny.voprosy-posle-svyazi.m001` | `m001-o1` | Он злится, потому что мы ошиблись или потому что план сорвался? | return | speech |
| 10469 | `act1.stroki-posle-tishiny.voprosy-posle-svyazi.m001` | `m001-o2` | Почему мы должны продолжать с ним? | return | speech |
| 10469 | `act1.stroki-posle-tishiny.voprosy-posle-svyazi.m001` | `m001-o3` | Что значит "кто подписал форму"? | return | speech |
| 10469 | `act1.stroki-posle-tishiny.voprosy-posle-svyazi.m001` | `m001-o4` | Почему он не отвечает, когда он нам нужен? | return | speech |
| 10575 | `act1.schet-posle-reyda.intro.m001` | `m001-o4` | Спросить, что у нас кроме шашек. | return | speech |
| 10708 | `act1.komnata-nad-masterskoy.voprosy-rute.m001` | `m001-o1` | Почему вы помогаете Агате, если не доверяете ей? | return | speech |
| 10708 | `act1.komnata-nad-masterskoy.voprosy-rute.m001` | `m001-o2` | Вы знаете, что такое ферма? | return | speech |
| 10708 | `act1.komnata-nad-masterskoy.voprosy-rute.m001` | `m001-o3` | Почему вы не отключите импланты всем, кто просит? | return | speech |
| 10708 | `act1.komnata-nad-masterskoy.voprosy-rute.m001` | `m001-o4` | Кто ещё приходит сюда? | return | speech |
| 10708 | `act1.komnata-nad-masterskoy.voprosy-rute.m001` | `m001-o5` | Здесь чинят приёмники и утюги? | return | speech |
| 10855 | `act1.fotografii-kotorye-ne` | `m001-o1` | Почему ты сохранила этот снимок? | return | speech |
| 10855 | `act1.fotografii-kotorye-ne` | `m001-o2` | Ты хочешь снова показать ей свои работы? | return | speech |
| 10855 | `act1.fotografii-kotorye-ne` | `m001-o3` | Ты злишься на неё или на себя? | return | speech |
| 10963 | `act1.oshibka-v-zhurnale.voprosy` | `m001-o1` | Кто мог нас выпустить? | return | speech |
| 10963 | `act1.oshibka-v-zhurnale.voprosy` | `m001-o2` | Сальватор мог знать? | return | speech |
| 10963 | `act1.oshibka-v-zhurnale.voprosy` | `m001-o3` | Почему система ждёт контактов? | return | speech |
| 10963 | `act1.oshibka-v-zhurnale.voprosy` | `m001-o4` | Что будет, если мы перестанем искать ответы? | return | speech |
| 11081 | `act1.proverka-vremeni.voprosy` | `m001-o1` | Можно ли подделать время в журнале? | return | speech |
| 11081 | `act1.proverka-vremeni.voprosy` | `m001-o2` | Кто мог подготовить маршрут заранее? | return | speech |
| 11081 | `act1.proverka-vremeni.voprosy` | `m001-o3` | Почему они не схватили нас сразу? | return | speech |
| 11081 | `act1.proverka-vremeni.voprosy` | `m001-o4` | Мог ли Сальватор быть частью этого? | return | speech |
| 11359 | `act1.papka-na-stole.intro.m001` | `m001-o2` | Почему мы должны тебе верить? | return | speech |
| 11433 | `act1.tri-versii` | `m001-o1` | Что именно ты подписала? | return | speech |
| 11433 | `act1.tri-versii` | `m001-o2` | Почему список погибших появился раньше? | return | speech |
| 11705 | `act1.imya-v-zhurnale.chto-skazat-minerve.m001` | `m001-o1` | Спросить, что именно она знала о ручных правках. | return | speech |
| 12030 | `act1.salvator-ne-rad.voprosy-posle-svyazi` | `m001-o1` | Ты использовал нас как приманку? | return | speech |
| 12030 | `act1.salvator-ne-rad.voprosy-posle-svyazi` | `m001-o2` | Ты знаешь, что произошло в К-9? | return | speech |
| 12030 | `act1.salvator-ne-rad.voprosy-posle-svyazi` | `m001-o3` | Что случится, если отключить систему? | return | speech |
| 12030 | `act1.salvator-ne-rad.voprosy-posle-svyazi` | `m001-o4` | Почему тебе нужна копия? | return | speech |

## Молча продвигает сцену — 239

Остальные пункты без скобки и без вопроса: поток `advance`, отдельной проверки не требуют.

## Наследие flat-входа — 0

returnsToMenu пришёл из act1.json, собранного импортёром движка; скобка его не перебила.

- пусто

## Правило спорит с обходом графа — 165

Постановочный документ знает, куда реально приходит обход после пункта. Здесь он не согласен с формой подписи - это находка уровня сценария: либо ветка должна возвращаться к меню, либо подпись обещает лишнее. Файл всё равно делает то, что велит `flow`; список только на чтение глазами.

| узел меню | пункт | что написано | поток файла | обход графа |
|---|---|---|---|---|
| `act1.belaya-komnata.intro.m001` | `m001-o1` | Что вы мне ввели? | return | обход уходит из меню (converged) |
| `act1.belaya-komnata.intro.m001` | `m001-o2` | Сколько я здесь? | return | обход уходит из меню (converged) |
| `act1.oshibka-pokhozhaya-na-shans.intro.m001` | `m001-o1` | Что происходит? | return | обход уходит из меню (converged) |
| `act1.oshibka-pokhozhaya-na-shans.intro.m001` | `m001-o2` | Кто-нибудь меня слышит? | return | обход уходит из меню (converged) |
| `act1.oshibka-pokhozhaya-na-shans.obschiy-final-pobega.m001` | `m001-o1` | Как тебя зовут? | return | обход уходит из меню (converged) |
| `act1.oshibka-pokhozhaya-na-shans.obschiy-final-pobega.m001` | `m001-o2` | Что со мной делали? | return | обход уходит из меню (converged) |
| `act1.oshibka-pokhozhaya-na-shans.obschiy-final-pobega.m001` | `m001-o3` | Ты одна? | return | обход уходит из меню (converged) |
| `act1.oshibka-pokhozhaya-na-shans.obschiy-final-pobega.m001` | `m001-o4` | Почему у тебя кровь? | return | обход уходит из меню (converged) |
| `act1.imya-kotorogo-net.intro.m001` | `m001-o1` | Почему ты всё-таки вернулась за мной? | return | обход уходит из меню (converged) |
| `act1.imya-kotorogo-net.intro.m001` | `m001-o2` | Что означают индикаторы? | return | обход уходит из меню (next-choice) |
| `act1.imya-kotorogo-net.chto-oznachayut-indikatory.m001` | `m001-o2` | Спросить, что значит красное. | return | обход уходит из меню (converged) |
| `act1.signal.intro.m001` | `m001-o4` | Victis. Это что-то тебе говорит? | return | обход уходит из меню (scene-advance) |
| `act1.signal.intro.m001` | `m001-o5` | Ты знаешь, кто в восточном секторе? | return | обход уходит из меню (scene-advance) |
| `act1.signal.intro.m001` | `m001-o6` | Сальватор. Кто он? | return | обход уходит из меню (scene-advance) |
| `act1.signal.intro.m001` | `m001-o7` | Почему ты не потребовала от Сальватора объяснений? | return | обход уходит из меню (scene-advance) |
| `act1.signal.intro.m001` | `m001-o8` | Почему ты сказала своё имя — будто заключила договор? | return | обход уходит из меню (scene-advance) |
| `act1.kamera-s-narisovannoy-dveryu.uzkaya-dver-bez-nomera.m001` | `m001-o1` | Почему ты не подошла к выходу? | return | обход уходит из меню (converged) |
| `act1.kamera-s-narisovannoy-dveryu.uzkaya-dver-bez-nomera.m001` | `m001-o2` | Что с тобой сделали? | return | обход уходит из меню (converged) |
| `act1.kamera-s-narisovannoy-dveryu.uzkaya-dver-bez-nomera.m001` | `m001-o3` | Рисунок. Он помогает? | return | обход уходит из меню (converged) |
| `act1.kamera-s-narisovannoy-dveryu.idti-ne-oborachivayas.m001` | `m001-o2` | Уговаривать не буду. Идёшь или нет? | return | обход уходит из меню (converged) |
| `act1.kamera-s-narisovannoy-dveryu.za-tyazheloy-dveryu.m001` | `m001-o2` | Спросить у раненого охранника, куда ведёт дверь. | return | обход уходит из меню (next-choice) |
| `act1.kamera-s-narisovannoy-dveryu.obschiy-final.m001` | `m001-o1` | Что будет, если рывок повторится? | return | обход уходит из меню (next-choice) |
| `act1.kamera-s-narisovannoy-dveryu.obschiy-final.m001` | `m001-o2` | Ты можешь контролировать силу? | return | обход уходит из меню (scene-advance) |
| `act1.kamera-s-narisovannoy-dveryu.obschiy-final.m001` | `m001-o3` | Почему ты скрываешь дрожь? | return | обход уходит из меню (next-choice) |
| `act1.kamera-s-narisovannoy-dveryu.obschiy-final.m001` | `m001-o4` | Это сделало тебя лучше? | return | обход уходит из меню (scene-advance) |
| `act1.chto-brosit-a-komu.intro.m001` | `m001-o1` | Откуда ты знаешь, куда бросить? | return | обход уходит из меню (next-choice) |
| `act1.chto-brosit-a-komu.intro.m001` | `m001-o2` | Почему я умею собирать такие вещи? | return | обход уходит из меню (scene-advance) |
| `act1.chto-brosit-a-komu.intro.m001` | `m001-o3` | Почему мы не можем просто драться? | return | обход уходит из меню (scene-advance) |
| `act1.chto-brosit-a-komu.intro.m001` | `m001-o4` | Ты доверяешь мне устройство? | return | обход уходит из меню (scene-advance) |
| `act1.razgovor-kotoryy-nikto-ne-planiroval.intro.m001` | `m001-o1` | Что ты почувствовала, когда вцепилась в банку? | return | обход уходит из меню (scene-advance) |
| `act1.razgovor-kotoryy-nikto-ne-planiroval.intro.m001` | `m001-o2` | Ты хотела ударить её? | return | обход уходит из меню (scene-advance) |
| `act1.razgovor-kotoryy-nikto-ne-planiroval.intro.m001` | `m001-o3` | Почему вы не доверяете друг другу? | return | обход уходит из меню (scene-advance) |
| `act1.razgovor-kotoryy-nikto-ne-planiroval.intro.m001` | `m001-o4` | Сколько у нас времени? | return | обход уходит из меню (scene-advance) |
| `act1.dve-tochki-nablyudeniya.intro.m001` | `m001-o1` | Что система может узнать через импланты? | return | обход уходит из меню (scene-advance) |
| `act1.dve-tochki-nablyudeniya.intro.m001` | `m001-o2` | Как люди попадают в такие места? | return | обход уходит из меню (scene-advance) |
| `act1.dve-tochki-nablyudeniya.intro.m001` | `m001-o3` | Почему никто на нас не смотрит? | return | обход уходит из меню (scene-advance) |
| `act1.terminal-kotoryy-khochet-pomoch.intro.m001` | `m001-o1` | Почему вы не отключите имплант? | return | обход уходит из меню (converged) |
| `act1.beloe.aktivirovat-chip.m001` | `m001-o1` | Открытый канал. Это был ты? | return | обход уходит из меню (converged) |
| `act1.beloe.aktivirovat-chip.m001` | `m001-o2` | Кто такой посредник? | return | обход уходит из меню (next-choice) |
| `act1.beloe.kto-takoy-posrednik.m001` | `m001-o1` | Ты доверяешь Сальватору? | return | обход уходит из меню (scene-advance) |
| `act1.beloe.kto-takoy-posrednik.m001` | `m001-o2` | Что может услышать кто-то ещё? | return | обход уходит из меню (scene-advance) |
| `act1.beloe.kto-takoy-posrednik.m001` | `m001-o3` | Почему он не сказал, кто нас ждёт? | return | обход уходит из меню (scene-advance) |
| `act1.beloe.kto-takoy-posrednik.m001` | `m001-o4` | Ферма. Что это за слово? | return | обход уходит из меню (scene-advance) |
| `act1.beloe.kto-takoy-posrednik.m001` | `m001-o5` | Может, уйти? | return | обход уходит из меню (scene-advance) |
| `act1.klub-yakor.intro.m001` | `m001-o4` | Кто обычно бронирует комнаты? | return | обход уходит из меню (converged) |
| `act1.klub-yakor.intro.m001` | `m001-o5` | Вы давно здесь работаете? | return | обход уходит из меню (converged) |
| `act1.klub-yakor.intro.m001` | `m001-o6` | У вас часто бывают люди без документов? | return | обход уходит из меню (converged) |
| `act1.klub-yakor.intro.m001` | `m001-o7` | Ферма. Слышали это слово? | return | обход уходит из меню (converged) |
| `act1.klub-yakor.poyti-k-drugomu-sluzhebnomu-vkhodu-i-dozhdatsya.m001` | `m001-o1` | Можно позвонить? | return | обход уходит из меню (scene-advance) |
| `act1.postavka.zanesti-ego-v-kladovku-zapechatannym.m001` | `m001-o2` | Спросить, почему на кладовой без товара стоит электронный замок. | return | обход уходит из меню (converged) |
| `act1.kladovaya-bez-okna.intro.m001` | `m001-o1` | Как мы сюда попали? | return | обход уходит из меню (next-choice) |
| `act1.kladovaya-bez-okna.intro.m001` | `m001-o2` | Что с нами делали? | return | обход уходит из меню (next-choice) |
| `act1.kladovaya-bez-okna.intro.m001` | `m001-o3` | Что мы будем делать дальше? | return | обход уходит из меню (next-choice) |
| `act1.kladovaya-bez-okna.intro.m001` | `m001-o4` | Можно посмотреть на чип? | return | обход уходит из меню (scene-advance) |
| `act1.kladovaya-bez-okna.intro.m001` | `m001-o5` | Зачем ты с нами? | return | обход уходит из меню (next-choice) |
| `act1.kladovaya-bez-okna.intro.m001` | `m001-o6` | Который час? | return | обход уходит из меню (scene-advance) |
| `act1.kladovaya-bez-okna.kak-my-syuda-popali.m001` | `m001-o1` | Что такое стабилизация? | return | обход уходит из меню (converged) |
| `act1.kladovaya-bez-okna.kak-my-syuda-popali.m001` | `m001-o2` | Вы знали друг друга до учреждения? | return | обход уходит из меню (next-choice) |
| `act1.kladovaya-bez-okna.vy-znali-drug-druga-do-uchrezhdeniya.m001` | `m001-o1` | Спросить о них по отдельности. | return | обход уходит из меню (next-choice) |
| `act1.kladovaya-bez-okna.vy-znali-drug-druga-do-uchrezhdeniya.m001` | `m001-o2` | Что на самом деле делает Сальватор? | return | обход уходит из меню (converged) |
| `act1.kladovaya-bez-okna.chto-imenno-s-nami-delali.m001` | `m001-o1` | Почему память потерял только я? | return | обход уходит из меню (converged) |
| `act1.kladovaya-bez-okna.chto-imenno-s-nami-delali.m001` | `m001-o2` | Что случилось с тобой во время того рывка? | return | обход уходит из меню (converged) |
| `act1.kladovaya-bez-okna.chto-my-budem-delat-dalshe.m001` | `m001-o1` | Что на самом деле делает Сальватор? | return | обход уходит из меню (converged) |
| `act1.kladovaya-bez-okna.chto-my-budem-delat-dalshe.m001` | `m001-o2` | Спросить о них по отдельности. | return | обход уходит из меню (next-choice) |
| `act1.kladovaya-bez-okna.sprosit-o-nikh-po-otdelnosti.m001` | `m001-o1` | Ирена, что ты не помнишь? | return | обход уходит из меню (converged) |
| `act1.kladovaya-bez-okna.sprosit-o-nikh-po-otdelnosti.m001` | `m001-o2` | Глория, что ты рисовала до всего этого? | return | обход уходит из меню (converged) |
| `act1.kladovaya-bez-okna.sprosit-o-nikh-po-otdelnosti.m001` | `m001-o3` | А что помню я? | return | обход уходит из меню (converged) |
| `act1.kladovaya-bez-okna.zachem-ty-s-nami.m001` | `m001-o3` | Уйти от ответа: А ты зачем вернулась? | return | обход уходит из меню (converged) |
| `act1.komu-nadoelo-pervym.intro.m001` | `m001-o1` | Ты снова так сделаешь, если нам будет грозить захват? | return | обход уходит из меню (scene-advance) |
| `act1.komu-nadoelo-pervym.intro.m001` | `m001-o3` | Ты боишься нас? | return | обход уходит из меню (scene-advance) |
| `act1.paltsy-ne-razzhimayutsya.intro.m001` | `m001-o3` | Использовать момент: Что с тобой сделали? | return | обход уходит из меню (scene-advance) |
| `act1.utro-kotoroe-ne-dolzhno-bylo-nachatsya.intro.m001` | `m001-o1` | Ты знал, кто мы? | return | обход уходит из меню (converged) |
| `act1.utro-kotoroe-ne-dolzhno-bylo-nachatsya.intro.m001` | `m001-o2` | Почему сказал, что брони не было? | return | обход уходит из меню (converged) |
| `act1.utro-kotoroe-ne-dolzhno-bylo-nachatsya.intro.m001` | `m001-o3` | Кто тебе платит? | return | обход уходит из меню (converged) |
| `act1.utro-kotoroe-ne-dolzhno-bylo-nachatsya.intro.m001` | `m001-o4` | Ты можешь дать нам выход? | return | обход уходит из меню (converged) |
| `act1.kvitantsiya-za-vozdukh.vstrecha-s-nikoy.m001` | `m001-o1` | Кто ты? | return | обход уходит из меню (scene-advance) |
| `act1.kvitantsiya-za-vozdukh.vstrecha-s-nikoy.m001` | `m001-o2` | Почему ты приняла нас за отказников? | return | обход уходит из меню (scene-advance) |
| `act1.kvitantsiya-za-vozdukh.vstrecha-s-nikoy.m001` | `m001-o3` | Что здесь называют нестабильными? | return | обход уходит из меню (scene-advance) |
| `act1.kvitantsiya-za-vozdukh.vstrecha-s-nikoy.m001` | `m001-o4` | Кто такие серые? | return | обход уходит из меню (scene-advance) |
| `act1.kvitantsiya-za-vozdukh.vstrecha-s-nikoy.m001` | `m001-o5` | Ты знаешь, что такое ферма? | return | обход уходит из меню (scene-advance) |
| `act1.kvitantsiya-za-vozdukh.vstrecha-s-nikoy.m001` | `m001-o6` | Ты можешь скрыть наши сигналы? | return | обход уходит из меню (scene-advance) |
| `act1.kvitantsiya-za-vozdukh.vstrecha-s-nikoy.m001` | `m001-o7` | Ты знаешь мастерские, где чинят приёмники и утюги? | return | обход уходит из меню (scene-advance) |
| `act1.kvitantsiya-za-vozdukh.vstrecha-s-nikoy.m001` | `m001-o8` | Кто здесь работает со старыми форматами записей? | return | обход уходит из меню (scene-advance) |
| `act1.kvitantsiya-za-vozdukh.vstrecha-s-nikoy.m001` | `m001-o9` | Почему ты нам помогаешь? | return | обход уходит из меню (scene-advance) |
| `act1.vopros-kotoryy-nika-ne-khochet-slyshat.intro.m001` | `m001-o2` | Сколько стоит расследование? | return | обход уходит из меню (scene-advance) |
| `act1.vopros-kotoryy-nika-ne-khochet-slyshat.ostavit-vopros.m001` | `m001-o1` | Спросить ещё раз. | return | обход уходит из меню (converged) |
| `act1.rebenok-s-dvumya-profilyami.poprosit-pogovorit-s-oboimi.m001` | `m001-o1` | Спросить, кого именно подтвердили. | return | обход уходит из меню (converged) |
| `act1.marshrut-kotoryy-nikto-ne-podtverzhdal.intro.m001` | `m001-o3` | Кто писал этот журнал? | return | обход уходит из меню (next-choice) |
| `act1.dver-za-kotoroy-zhdut.pervye-voprosy-k-agate.m001` | `m001-o1` | Кто ты? | return | обход уходит из меню (converged) |
| `act1.dver-za-kotoroy-zhdut.pervye-voprosy-k-agate.m001` | `m001-o3` | Чем ты занималась здесь? | return | обход уходит из меню (converged) |
| `act1.dver-za-kotoroy-zhdut.pervye-voprosy-k-agate.m001` | `m001-o4` | Что ты можешь сделать с нашими имплантами? | return | обход уходит из меню (converged) |
| `act1.dver-za-kotoroy-zhdut.pervye-voprosy-k-agate.m001` | `m001-o6` | Ты знаешь слово "ферма"? | return | обход уходит из меню (converged) |
| `act1.dver-za-kotoroy-zhdut.dannye-peredatchika.m001` | `m001-o1` | Идём дальше. Что в этом здании? | return | обход уходит из меню (scene-advance) |
| `act1.dver-za-kotoroy-zhdut.dannye-peredatchika.m001` | `m001-o2` | Почему ты осталась здесь, если приём окончен? | return | обход уходит из меню (scene-advance) |
| `act1.dver-za-kotoroy-zhdut.dannye-peredatchika.m001` | `m001-o3` | Что значит "ручная сверка"? | return | обход уходит из меню (scene-advance) |
| `act1.dver-za-kotoroy-zhdut.dannye-peredatchika.m001` | `m001-o4` | Можно забрать носитель? | return | обход уходит из меню (scene-advance) |
| `act1.istoriya-agaty-ne-ispoved-a-dopros.intro.m001` | `m001-o1` | Ты могла отказаться? | return | обход уходит из меню (scene-advance) |
| `act1.istoriya-agaty-ne-ispoved-a-dopros.intro.m001` | `m001-o2` | Ищешь искупления? | return | обход уходит из меню (scene-advance) |
| `act1.pochemu-za-agatoy-prishli.intro.m001` | `m001-o4` | Настоять: Почему ты в базе как активный специалист? | return | обход уходит из меню (scene-advance) |
| `act1.napadenie-cherez-okno.on-saditsya-u-steny.m001` | `m001-o3` | Ты знал, что здесь пациент? | return | обход уходит из меню (scene-advance) |
| `act1.chelovek-kotoryy-ne-boets.voprosy-k-agate.m001` | `m001-o1` | Ты не боишься, что снова начнёшь делать то же самое? | return | обход уходит из меню (scene-advance) |
| `act1.chelovek-kotoryy-ne-boets.voprosy-k-agate.m001` | `m001-o2` | Почему ты не пошла к властям и не рассказала всё? | return | обход уходит из меню (scene-advance) |
| `act1.chelovek-kotoryy-ne-boets.voprosy-k-agate.m001` | `m001-o3` | Что будет, если ты отключишь имплант человека и он пострадает? | return | обход уходит из меню (scene-advance) |
| `act1.chelovek-kotoryy-ne-boets.voprosy-k-agate.m001` | `m001-o4` | Ты можешь научить меня отключать импланты? | return | обход уходит из меню (scene-advance) |
| `act1.patsient-kotoryy-ne-khochet-byt-blagodarnym.chto-otvetit-terenu.m001` | `m001-o1` | Ты хочешь, чтобы мы помогли тебе найти сестру? | return | обход уходит из меню (scene-advance) |
| `act1.patsient-kotoryy-ne-khochet-byt-blagodarnym.chto-otvetit-terenu.m001` | `m001-o2` | Ты хочешь вернуть прежние чувства, даже если вернётся паника? | return | обход уходит из меню (scene-advance) |
| `act1.patsient-kotoryy-ne-khochet-byt-blagodarnym.chto-otvetit-terenu.m001` | `m001-o3` | Ты хочешь, чтобы Агата ушла? | return | обход уходит из меню (scene-advance) |
| `act1.patsient-kotoryy-ne-khochet-byt-blagodarnym.chto-otvetit-terenu.m001` | `m001-o4` | Идёшь с нами? | return | обход уходит из меню (scene-advance) |
| `act1.ne-baza-a-zadacha.voprosy-pered-vyborom.m001` | `m001-o1` | Что такое "Гармония"? | return | обход уходит из меню (scene-advance) |
| `act1.ne-baza-a-zadacha.voprosy-pered-vyborom.m001` | `m001-o2` | Почему узел не отключён? | return | обход уходит из меню (scene-advance) |
| `act1.ne-baza-a-zadacha.voprosy-pered-vyborom.m001` | `m001-o3` | Кто-то уже скрывает людей? | return | обход уходит из меню (scene-advance) |
| `act1.ne-baza-a-zadacha.voprosy-pered-vyborom.m001` | `m001-o4` | Можно просто уехать из города? | return | обход уходит из меню (scene-advance) |
| `act1.vkhod-ne-dlya-nikh.razvedka.m001` | `m001-o1` | Что мы будем менять? | return | обход уходит из меню (scene-advance) |
| `act1.vkhod-ne-dlya-nikh.razvedka.m001` | `m001-o2` | Кто ещё может быть внутри? | return | обход уходит из меню (scene-advance) |
| `act1.vkhod-ne-dlya-nikh.razvedka.m001` | `m001-o3` | Что случится с районом, если узел отключится? | return | обход уходит из меню (scene-advance) |
| `act1.zhenschina-za-terminalom.voprosy-k-liberti.m001` | `m001-o1` | Кто ты такая? | return | обход уходит из меню (scene-advance) |
| `act1.zhenschina-za-terminalom.voprosy-k-liberti.m001` | `m001-o2` | Почему ты удаляешь записи? | return | обход уходит из меню (scene-advance) |
| `act1.zhenschina-za-terminalom.voprosy-k-liberti.m001` | `m001-o3` | Ты работаешь на сопротивление? | return | обход уходит из меню (scene-advance) |
| `act1.zhenschina-za-terminalom.voprosy-k-liberti.m001` | `m001-o4` | Почему система восстанавливает копию? | return | обход уходит из меню (scene-advance) |
| `act1.zhenschina-za-terminalom.voprosy-k-liberti.m001` | `m001-o5` | Что ты пытаешься стереть? | return | обход уходит из меню (scene-advance) |
| `act1.zhenschina-za-terminalom.voprosy-k-liberti.m001` | `m001-o6` | Ты знаешь Сальватора? | return | обход уходит из меню (scene-advance) |
| `act1.zhenschina-za-terminalom.voprosy-k-liberti.m001` | `m001-o8` | Что за графа "доноры" в транспортных журналах? | return | обход уходит из меню (scene-advance) |
| `act1.sdelka-kotoraya-mozhet-zakonchitsya-nichem.razgovor-do-sdelki.m001` | `m001-o1` | Что ты знаешь о V.V.? | return | обход уходит из меню (converged) |
| `act1.sdelka-kotoraya-mozhet-zakonchitsya-nichem.razgovor-do-sdelki.m001` | `m001-o2` | Почему ты ищешь сестру именно здесь? | return | обход уходит из меню (converged) |
| `act1.sdelka-kotoraya-mozhet-zakonchitsya-nichem.razgovor-do-sdelki.m001` | `m001-o3` | Что будет, если ты найдёшь её, а она не захочет возвращаться? | return | обход уходит из меню (converged) |
| `act1.sdelka-kotoraya-mozhet-zakonchitsya-nichem.razgovor-do-sdelki.m001` | `m001-o4` | Как ты относишься к обязательной стабилизации? | return | обход уходит из меню (next-choice) |
| `act1.sdelka-kotoraya-mozhet-zakonchitsya-nichem.razgovor-do-sdelki.m001` | `m001-o5` | Ты вообще собираешься нам помогать? | return | обход уходит из меню (converged) |
| `act1.sdelka-kotoraya-mozhet-zakonchitsya-nichem.razgovor-do-sdelki.m001` | `m001-o6` | Контур восстановления — это то, что мы называем "фермой"? | return | обход уходит из меню (converged) |
| `act1.razgovor-na-lestnitse.voprosy-k-liberti-o-tsene.m001` | `m001-o1` | Ты считаешь, что я должен был помочь? | return | обход уходит из меню (scene-advance) |
| `act1.razgovor-na-lestnitse.voprosy-k-liberti-o-tsene.m001` | `m001-o2` | Если сестра не захочет возвращаться, ты оставишь её? | return | обход уходит из меню (scene-advance) |
| `act1.razgovor-na-lestnitse.voprosy-k-liberti-o-tsene.m001` | `m001-o3` | Ты всегда говоришь так, будто споришь сама с собой? | return | обход уходит из меню (scene-advance) |
| `act1.funktsioniruet.voprosy-k-liberti-o-sestre.m001` | `m001-o1` | Когда ты видела её в последний раз? | return | обход уходит из меню (scene-advance) |
| `act1.funktsioniruet.voprosy-k-liberti-o-sestre.m001` | `m001-o2` | Почему ты думаешь, что она не может сама выйти? | return | обход уходит из меню (scene-advance) |
| `act1.funktsioniruet.voprosy-k-liberti-o-sestre.m001` | `m001-o3` | Что значит "функционирует" — своими словами? | return | обход уходит из меню (scene-advance) |
| `act1.funktsioniruet.voprosy-k-liberti-o-sestre.m001` | `m001-o4` | Ты знаешь, чего она хотела до программы? | return | обход уходит из меню (scene-advance) |
| `act1.funktsioniruet.voprosy-k-liberti-o-sestre.m001` | `m001-o5` | Ты хочешь спасти её или вернуть прежнюю? | return | обход уходит из меню (scene-advance) |
| `act1.stroki-posle-tishiny.voprosy-posle-svyazi.m001` | `m001-o1` | Он злится, потому что мы ошиблись или потому что план сорвался? | return | обход уходит из меню (scene-advance) |
| `act1.stroki-posle-tishiny.voprosy-posle-svyazi.m001` | `m001-o2` | Почему мы должны продолжать с ним? | return | обход уходит из меню (scene-advance) |
| `act1.stroki-posle-tishiny.voprosy-posle-svyazi.m001` | `m001-o3` | Что значит "кто подписал форму"? | return | обход уходит из меню (scene-advance) |
| `act1.stroki-posle-tishiny.voprosy-posle-svyazi.m001` | `m001-o4` | Почему он не отвечает, когда он нам нужен? | return | обход уходит из меню (scene-advance) |
| `act1.schet-posle-reyda.intro.m001` | `m001-o4` | Спросить, что у нас кроме шашек. | return | обход уходит из меню (scene-advance) |
| `act1.komnata-nad-masterskoy.voprosy-rute.m001` | `m001-o1` | Почему вы помогаете Агате, если не доверяете ей? | return | обход уходит из меню (scene-advance) |
| `act1.komnata-nad-masterskoy.voprosy-rute.m001` | `m001-o2` | Вы знаете, что такое ферма? | return | обход уходит из меню (scene-advance) |
| `act1.komnata-nad-masterskoy.voprosy-rute.m001` | `m001-o3` | Почему вы не отключите импланты всем, кто просит? | return | обход уходит из меню (scene-advance) |
| `act1.komnata-nad-masterskoy.voprosy-rute.m001` | `m001-o4` | Кто ещё приходит сюда? | return | обход уходит из меню (scene-advance) |
| `act1.komnata-nad-masterskoy.voprosy-rute.m001` | `m001-o5` | Здесь чинят приёмники и утюги? | return | обход уходит из меню (scene-advance) |
| `act1.fotografii-kotorye-ne-opravdyvayut.voprosy-o-fotografiyakh.m001` | `m001-o1` | Почему ты сохранила этот снимок? | return | обход уходит из меню (scene-advance) |
| `act1.fotografii-kotorye-ne-opravdyvayut.voprosy-o-fotografiyakh.m001` | `m001-o2` | Ты хочешь снова показать ей свои работы? | return | обход уходит из меню (scene-advance) |
| `act1.fotografii-kotorye-ne-opravdyvayut.voprosy-o-fotografiyakh.m001` | `m001-o3` | Ты злишься на неё или на себя? | return | обход уходит из меню (scene-advance) |
| `act1.oshibka-v-zhurnale.voprosy-o-tom-kto-ikh-vypustil.m001` | `m001-o1` | Кто мог нас выпустить? | return | обход уходит из меню (converged) |
| `act1.oshibka-v-zhurnale.voprosy-o-tom-kto-ikh-vypustil.m001` | `m001-o2` | Сальватор мог знать? | return | обход уходит из меню (converged) |
| `act1.oshibka-v-zhurnale.voprosy-o-tom-kto-ikh-vypustil.m001` | `m001-o3` | Почему система ждёт контактов? | return | обход уходит из меню (converged) |
| `act1.oshibka-v-zhurnale.voprosy-o-tom-kto-ikh-vypustil.m001` | `m001-o4` | Что будет, если мы перестанем искать ответы? | return | обход уходит из меню (next-choice) |
| `act1.proverka-vremeni.voprosy-o-vremeni-v-zhurnale.m001` | `m001-o1` | Можно ли подделать время в журнале? | return | обход уходит из меню (scene-advance) |
| `act1.proverka-vremeni.voprosy-o-vremeni-v-zhurnale.m001` | `m001-o2` | Кто мог подготовить маршрут заранее? | return | обход уходит из меню (scene-advance) |
| `act1.proverka-vremeni.voprosy-o-vremeni-v-zhurnale.m001` | `m001-o3` | Почему они не схватили нас сразу? | return | обход уходит из меню (scene-advance) |
| `act1.proverka-vremeni.voprosy-o-vremeni-v-zhurnale.m001` | `m001-o4` | Мог ли Сальватор быть частью этого? | return | обход уходит из меню (scene-advance) |
| `act1.papka-na-stole.intro.m001` | `m001-o2` | Почему мы должны тебе верить? | return | обход уходит из меню (scene-advance) |
| `act1.tri-versii-odnogo-shlyuza.proverka-arkhiva.m001` | `m001-o1` | Что именно ты подписала? | return | обход уходит из меню (scene-advance) |
| `act1.tri-versii-odnogo-shlyuza.proverka-arkhiva.m001` | `m001-o2` | Почему список погибших появился раньше? | return | обход уходит из меню (scene-advance) |
| `act1.imya-v-zhurnale.chto-skazat-minerve.m001` | `m001-o1` | Спросить, что именно она знала о ручных правках. | return | обход уходит из меню (scene-advance) |
| `act1.salvator-ne-rad.voprosy-posle-svyazi-o-nakladnoy.m001` | `m001-o1` | Ты использовал нас как приманку? | return | обход уходит из меню (converged) |
| `act1.salvator-ne-rad.voprosy-posle-svyazi-o-nakladnoy.m001` | `m001-o2` | Ты знаешь, что произошло в К-9? | return | обход уходит из меню (converged) |
| `act1.salvator-ne-rad.voprosy-posle-svyazi-o-nakladnoy.m001` | `m001-o3` | Что случится, если отключить систему? | return | обход уходит из меню (converged) |
| `act1.salvator-ne-rad.voprosy-posle-svyazi-o-nakladnoy.m001` | `m001-o4` | Почему тебе нужна копия? | return | обход уходит из меню (converged) |

