// РЕЗОНАНС — генератор «документа для Unity» по Акту I.
// Вход: act1.json (импортированный V9) + таблицы постановки, авторские ниже.
// Выход: Resonance_ACT_1_UNITY_V1.json — самодостаточный ASCII-JSON, который движок может
// читать как есть: текст + свет/фон/портрет/звук на каждый узел + семантика выборов + карта развязок.
// Запуск: node vn_unity_doc.cjs [--dry]
'use strict';
const fs = require('fs');
const path = require('path');
const crypto = require('crypto');

const P = require('./paths.cjs');
const PROJ = P.ASSETS;
const ACT_JSON = P.ACT_JSON;
const COND_JSON = path.join(P.DATA, 'VNConditionBindings.json');
const SOURCE_MD = P.SOURCE_MD;   // читаемый источник живёт в проекте: Source/
const OUT = P.DOC;               // и документ постановки тоже: Docs/
const DRY = process.argv.includes('--dry');

// ─────────────────────────────────────────────────────────────
// 0. СЛОВАРИ (совпадают с движком: VNEnums.cs / PortraitEmotionResolver.cs)
// ─────────────────────────────────────────────────────────────
const EMOTIONS = ['neutral', 'soft', 'angry', 'sad', 'smile', 'happy', 'surprised', 'serious',
  'thinking', 'mocking', 'worried', 'tense', 'cold', 'calm', 'tired', 'blank'];

const SLOTS = { None: 0, FarLeft: 1, Left: 2, Center: 3, Right: 4, FarRight: 5 };
// Раскладка по слотам: авторский слот персонажа имеет силу, но в одном кадре он может быть
// занят тем, кто говорит. Пустой слот отдаём первому свободному, переполнение помечаем.
const SLOT_ORDER = ['Left', 'Right', 'FarLeft', 'FarRight', 'Center'];
function assignSlots(portraits) {
  const used = new Set();
  for (const p of portraits) {
    if (!p.visible) {
      // PortraitRef.IsValid = characterId && slot != None: со слотом движок попытался бы
      // нарисовать портрет по пустому ключу и погасить остальных. Слот освобождаем.
      p.slotIfShown = p.authoredSlot || '';
      p.slot = 'None';
      p.slotBasis = 'не в кадре — слот освобождаем, иначе IsValid нарисует заглушку';
      continue;
    }
    if (p.authoredSlot && !used.has(p.authoredSlot)) { p.slot = p.authoredSlot; p.slotBasis = 'авторский слот персонажа'; used.add(p.authoredSlot); }
  }
  for (const p of portraits) {
    if (!p.visible || p.slotBasis === 'авторский слот персонажа') continue;
    const free = SLOT_ORDER.filter(s => !used.has(s))[0];
    if (free) {
      p.slot = free;
      p.slotBasis = p.authoredSlot ? 'авторский слот ' + p.authoredSlot + ' в этом кадре занят' : 'в этом кадре молчит: первый свободный слот';
      used.add(free);
    } else { p.slot = 'Center'; p.slotBasis = 'свободных слотов нет — кадр переполнен'; p.slotOverflow = true; }
  }
  return portraits;
}

const KIND_NAME = {
  1: 'SceneTitle', 2: 'BranchTitle', 3: 'Dialogue', 4: 'InnerVoice', 5: 'Remark', 6: 'ScreenText',
  7: 'Menu', 8: 'Conditional', 9: 'MiniGame', 10: 'GlossaryEntry', 11: 'Narration', 12: 'Blank', 0: 'Unknown'
};
const ROLE_NAME = { 0: 'Unknown', 1: 'Character', 2: 'Player', 3: 'InnerVoice', 4: 'Ambient', 5: 'System' };

// ─────────────────────────────────────────────────────────────
// 1. КАСТ (авторски; базовая эмоция = лицо, которое рисуем, если ремарка молчит)
// ─────────────────────────────────────────────────────────────
const CAST = {
  irena: {
    label: 'ИРЕНА', ru: 'Ирена', en: 'Irena', role: 'Character', slot: 'Left',
    defaultEmotion: 'calm', stems: ['Ирен'], art: 'por_irena_neutral', sprite: 'sprite-irena-idle-v3 (🟨 на проверке)',
    note: 'Ровный тон, шёпот и паузы вместо крика; правая кисть — отдельная линия состояний.'
  },
  gloria: {
    label: 'ГЛОРИЯ', ru: 'Глория', en: 'Gloria', role: 'Character', slot: 'Center',
    defaultEmotion: 'serious', stems: ['Глори'], art: 'por_gloria_neutral', sprite: 'sprite-gloria-idle-v5 (🟨 на проверке)',
    note: 'Сухая, деловая; юмор — оружие, а не настроение. Улыбка редкая и потому дорогая.'
  },
  agata: {
    label: 'АГАТА', ru: 'Агата', en: 'Agata', role: 'Character', slot: 'Right',
    defaultEmotion: 'cold', stems: ['Агат'], art: 'por_agata_neutral', sprite: '⬜ не начато',
    note: 'Держит дистанцию профессионала; тепло — сбой, а не норма.'
  },
  liberty: {
    label: 'ЛИБЕРТИ', ru: 'Либерти', en: 'Liberty', role: 'Character', slot: 'Left',
    defaultEmotion: 'blank', stems: ['Либерти'], art: 'por_liberty_neutral', sprite: '⬜ не начато',
    note: 'Экран — её лицо большую часть времени; прямой взгляд только в исключительные биты.'
  },
  minerva: {
    label: 'МИНЕРВА', ru: 'Минерва', en: 'Minerva', role: 'Character', slot: 'Center',
    defaultEmotion: 'serious', stems: ['Минерв'], art: 'por_minerva_neutral', sprite: '⬜ не начато',
    note: 'Бюрократическая вежливость; эмоции проступают через паузы и жесты с бумагой.'
  },
  teren: {
    label: 'ТЕРЕН', ru: 'Терен', en: 'Teren', role: 'Character', slot: 'Right',
    defaultEmotion: 'tired', stems: ['Терен'], art: 'por_teren_neutral', sprite: '⬜ не начато',
    note: 'Один разговор в Акте I; держится, а не просит.'
  },
  nika: {
    label: 'НИКА', ru: 'Ника', en: 'Nika', role: 'Character', slot: 'FarRight',
    defaultEmotion: 'worried', stems: ['Ник(?:а|у|е|ой)(?![\\u0400-\\u04FF])'], art: 'por_nika_neutral', sprite: '⬜ не начато',
    note: 'Реплики короткие; тревога в теле, не в тоне.'
  },
  ruta: {
    label: 'РУТА', ru: 'Рута', en: 'Ruta', role: 'Character', slot: 'FarLeft',
    defaultEmotion: 'tired', stems: ['Рут(?:а|ы|у|е|ой)(?![\\u0400-\\u04FF])'], art: 'por_ruta_neutral', sprite: '⬜ не начато',
    note: 'Хозяйка мастерской; гостеприимство дозированное, отказ звучит как хозяйственное решение.'
  },
  salvator: {
    label: 'САЛЬВАТОР', ru: 'Сальватор', en: 'Salvator', role: 'System', slot: 'None',
    defaultEmotion: 'neutral', stems: ['Сальватор'], art: 'por_salvator_neutral', sprite: '⬜ (голос без тела: экран)',
    note: 'Присутствует как текст на чипе/модуле: ScreenText, а не портрет. Портрет — только если решим показывать аватар.'
  },
  bartender: {
    label: 'БАРМЕН', ru: 'Бармен', en: 'Bartender', role: 'Character', slot: 'FarLeft',
    defaultEmotion: 'calm', stems: ['Бармен'], art: 'por_bartender_neutral', sprite: '⬜ не начато',
    note: 'Свой человек в «Якоре»; читает ложь по очереди говорящих.'
  },
  semen: {
    label: 'СЕМЁН', ru: 'Семён', en: 'Semen', role: 'Ambient', slot: 'Right',
    defaultEmotion: 'neutral', stems: ['Сем[ёе]н'], art: 'por_semen_neutral', sprite: '⬜ не начато',
    note: 'Грузчик из поставки; одна реплика, но портрет уже нарезан — держим в словаре.'
  }
};

// Кого нельзя показывать лицом в этом акте. Сальватор — строки на носителе, тела в кадре нет;
// запись снимается только вместе с артом «снял маску» и решением Редактора.
const VISUAL_POLICY = { salvator: 'voice-only: в Акте I нет тела, только текст на носителе' };

// Персонажи, которых нет в ACT_1, но которые физически стоят в сцене (без реплик) —
// для них нужен model, но не нужен portrait. Правится вручную по ходу чтения сцен.
const SILENT_MODELS = {
  // sceneSlug: [characterId, ...]
};

// ─────────────────────────────────────────────────────────────
// 2. ЛОКАЦИИ. Имена взяты из ART_MANIFEST_V1.md, где они есть; новые — заявка в арт.
//    bg — базовый ключ фона; variants — допустимые состояния той же локации.
// ─────────────────────────────────────────────────────────────
const LOC = {
  'belaya-komnata': { ru: 'Белая комната (палата-процедурная учреждения)', bg: 'bg_belaya-komnata', amb: 'amb_hum-ventilation', manifest: 'bg-belaya-komnata-v2 🔁' },
  'tehkoridor-uchrezhdeniya': { ru: 'Техкоридор учреждения', bg: 'bg_tehkoridor', amb: 'amb_hum-ventilation', manifest: '⬜ пересобрать' },
  'tambur-pod-kameroj': { ru: 'Тамбур под камерой', bg: 'bg_tambur', amb: 'amb_server-fans', manifest: '⬜' },
  'narisovannaya-dver': { ru: 'Камера с нарисованной дверью', bg: 'bg_narisovannaya-dver', amb: 'amb_cell-roomtone', manifest: 'bg-narisovannaya-dver-v3 🔁' },
  'gruzovoy-koridor': { ru: 'Грузовой коридор под платформой', bg: 'bg_gruzovoy-koridor', amb: 'amb_trains-distant', manifest: 'bg-gruzovoy-koridor-v2 🔁' },
  'kladovaya-klub': { ru: 'Кладовая без окна (клуб «Якорь»)', bg: 'bg_kladovaya', amb: 'amb_roomtone-small', manifest: 'bg-kladovaya-v2 🔁' },
  'kladovaya-uchrezhdeniya': { ru: 'Кладовая/подсобка учреждения (полки с расходкой)', bg: 'bg_kladovaya-shelf', amb: 'amb_drip-metal', manifest: '⬜ нет в манифесте' },
  'podtoplennyy-dvor': { ru: 'Подтопленный двор', bg: 'bg_podtoplennyy-dvor', amb: 'amb_water-still', manifest: 'bg-podtoplennyy-dvor-v1 ✅' },
  'kanal': { ru: 'Канал / служебный двор у воды', bg: 'bg_kanal', amb: 'amb_water-flow', manifest: 'bg-kanal-v1 ✅' },
  'rynok': { ru: 'Рынок: ряды, прилавки, весы', bg: 'bg_rynok', amb: 'amb_market-crowd', manifest: 'bg-rynok-v1 🟨' },
  'remontnyy-ryad': { ru: 'Ремонтный ряд (будки и автоматы)', bg: 'bg_remontnyy-ryad', amb: 'amb_street-traffic', manifest: '⬜' },
  'prospekt': { ru: 'Проспект / улица', bg: 'bg_prospekt', amb: 'amb_street-traffic', manifest: '⬜' },
  'dvory': { ru: 'Дворы', bg: 'bg_dvory', amb: 'amb_yard-distant', manifest: '⬜' },
  'prachechnaya': { ru: 'Прачечная', bg: 'bg_prachechnaya', amb: 'amb_washers', manifest: '⬜' },
  'klub-yakor-zal': { ru: 'Клуб «Якорь»: зал, стойка, эстрада', bg: 'bg_klub-yakor', amb: 'amb_club_roomtone', manifest: 'bg-klub-yakor-v2 🔁' },
  'klub-yakor-sluzhebnyj-vkhod': { ru: 'Клуб «Якорь»: служебный вход / приёмка', bg: 'bg_klub-service', amb: 'amb_loading', manifest: '⬜' },
  'postavka-pristan': { ru: 'Поставка: пристань / разгрузка', bg: 'bg_postavka', amb: 'amb_loading', manifest: '⬜' },
  'anneks-14-dvor': { ru: 'Аннакс-14: двор', bg: 'bg_anneks-14', amb: 'amb_yard-distant', manifest: 'bg-anneks-14-v1 ✅' },
  'anneks-14-koridor': { ru: 'Аннакс-14: коридор', bg: 'bg_anneks-corridor', amb: 'amb_hum-ventilation', manifest: '⬜' },
  'priemnaya-agaty': { ru: 'Приёмная Агаты', bg: 'bg_priemnaya-agaty', amb: 'amb_roomtone-small', manifest: 'bg-priemnaya-agaty-v1 🟨' },
  'proceduralnaya': { ru: 'Процедурная (кушетка, лоток, Терен)', bg: 'bg_proceduralnaya', amb: 'amb_monitor-hum', manifest: '⬜' },
  'uzel-servernyy-zal': { ru: 'Серверный зал / узел', bg: 'bg_uzel-server', amb: 'amb_server-fans', manifest: '⬜ пересобрать' },
  'uzel-teh-koridor': { ru: 'Узел: технический коридор', bg: 'bg_uzel-corridor', amb: 'amb_hum-ventilation', manifest: '⬜' },
  'lestnichnaya-kletka': { ru: 'Лестничная клетка / пожарная ниша', bg: 'bg_lestnica', amb: 'amb_stair-echo', manifest: '⬜' },
  'kollektor': { ru: 'Коллектор / под городом', bg: 'bg_kollektor', amb: 'amb_water-drip', manifest: 'bg-kollektor-v2 🔁' },
  'shakhta': { ru: 'Шахта', bg: 'bg_shakhta', amb: 'amb_machinery-deep', manifest: '⬜' },
  'arhiv-s-zhurnalami': { ru: 'Архив с журналами', bg: 'bg_arhiv', amb: 'amb_paper-room', manifest: '⬜' },
  'kabinet-salvatora': { ru: 'Кабинет Сальватора', bg: 'bg_kabinet-salvatora', amb: 'amb_roomtone-large', manifest: '⬜' },
  'masterskaya-ruty': { ru: 'Мастерская Руты', bg: 'bg_masterskaya-ruty', amb: 'amb_tools-idle', manifest: 'bg-masterskaya-ruty-v2 🔁' },
  'komnata-nad-masterskoy': { ru: 'Комната над мастерской', bg: 'bg_komnata-nad-masterskoy', amb: 'amb_roomtone-small', manifest: '⬜' },
  'lestnica-masterskoy': { ru: 'Лестница мастерской', bg: 'bg_lestnica-masterskoy', amb: 'amb_stair-echo', manifest: '⬜' },
  'shlyuz': { ru: 'Шлюз (три версии)', bg: 'bg_shlyuz', amb: 'amb_hydraulics', manifest: '⬜' },
  'tranzitnyy-zal': { ru: 'Транзитный зал', bg: 'bg_tranzitnyy-zal', amb: 'amb_transit_pa', manifest: '⬜ пересобрать' },
  'tranzitnaya-podgrotovka': { ru: 'Служебное помещение перед транзитом', bg: 'bg_tranzit-hold', amb: 'amb_hum-ventilation', manifest: '⬜ нет в манифесте' },
  'avtoklinika': { ru: 'Автоматическая клиника (стойка, экраны статусов)', bg: 'bg_avtoklinika', amb: 'amb_clinic_queue', manifest: '⬜ нет в манифесте' },
  'klinicheskaya-podsobka': { ru: 'Клиническая подсобка (диагностический экран)', bg: 'bg_klinika-podsobka', amb: 'amb_monitor-hum', manifest: '⬜ нет в манифесте' },
  'stoika-provery': { ru: 'Переход со стойкой проверки', bg: 'bg_stoika-provery', amb: 'amb_checkpoint_queue', manifest: '⬜ нет в манифесте' },
  'obshchestvennyy-terminal': { ru: 'Перекрёсток с общественным терминалом', bg: 'bg_terminal-street', amb: 'amb_street-traffic', manifest: '⬜ нет в манифесте' },
  'staryy-transporternyy-koridor': { ru: 'Старый транспортный коридор (выход из-под города)', bg: 'bg_transport-koridor', amb: 'amb_water-drip', manifest: '⬜ нет в манифесте' }
};

// 63 сцены → локация. confidence: authored = по открывающему абзацу; low = вывод, требует взгляда Редактора.
const SCENE_LOC = {
  'belaya-komnata': { loc: 'belaya-komnata' },
  'oshibka-pokhozhaya-na-shans': { loc: 'belaya-komnata', variant: 'alarm', note: 'та же палата, сирена и аварийное питание' },
  'imya-kotorogo-net': { loc: 'tehkoridor-uchrezhdeniya', note: 'техдвери + стёкла палат по ходу' },
  'koridor-ne-zhdet': { loc: 'tehkoridor-uchrezhdeniya', variant: 'dark' },
  'signal': { loc: 'narisovannaya-dver', note: 'второй ярус учреждения, затем камера', confidence: 'low' },
  'kamera-s-narisovannoy-dveryu': { loc: 'narisovannaya-dver' },
  'chto-brosit-a-komu': { loc: 'kladovaya-uchrezhdeniya' },
  'dva-okhrannika': { loc: 'kladovaya-uchrezhdeniya' },
  'razgovor-kotoryy-nikto-ne-planiroval': { loc: 'kladovaya-uchrezhdeniya', confidence: 'low', note: 'сцена продолжается сразу после кладовой' },
  'snaruzhi': { loc: 'gruzovoy-koridor' },
  'kanifol': { loc: 'remontnyy-ryad' },
  'dve-tochki-nablyudeniya': { loc: 'avtoklinika' },
  'terminal-kotoryy-khochet-pomoch': { loc: 'obshchestvennyy-terminal' },
  'chelovek-kotoryy-ne-razgovarivaet-s-ekranom': { loc: 'remontnyy-ryad', confidence: 'low', note: 'уличный автомат; при необходимости перенести на prospekt' },
  'beloe': { loc: 'prachechnaya' },
  'klub-yakor': { loc: 'klub-yakor-zal' },
  'postavka': { loc: 'klub-yakor-sluzhebnyj-vkhod' },
  'kladovaya-bez-okna': { loc: 'kladovaya-klub' },
  'komu-nadoelo-pervym': { loc: 'kladovaya-klub', variant: 'night' },
  'spor-o-noske': { loc: 'kladovaya-klub', variant: 'night' },
  'paltsy-ne-razzhimayutsya': { loc: 'kladovaya-klub', variant: 'night' },
  'utro-kotoroe-ne-dolzhno-bylo-nachatsya': { loc: 'kladovaya-klub', variant: 'morning' },
  'nalet-na-yakor': { loc: 'klub-yakor-zal', variant: 'alarm' },
  'pod-gorodom': { loc: 'kanal' },
  'kvitantsiya-za-vozdukh': { loc: 'rynok' },
  'vopros-kotoryy-nika-ne-khochet-slyshat': { loc: 'rynok', confidence: 'low', note: 'Ника из рыночного ряда; уточнить точку' },
  'rebenok-s-dvumya-profilyami': { loc: 'stoika-provery' },
  'marshrut-kotoryy-nikto-ne-podtverzhdal': { loc: 'remontnyy-ryad' },
  'dver-za-kotoroy-zhdut': { loc: 'anneks-14-dvor' },
  'istoriya-agaty-ne-ispoved-a-dopros': { loc: 'proceduralnaya' },
  'pochemu-za-agatoy-prishli': { loc: 'anneks-14-koridor', variant: 'alarm' },
  'napadenie-cherez-okno': { loc: 'priemnaya-agaty', variant: 'ruined' },
  'signal-bez-otveta': { loc: 'anneks-14-koridor' },
  'chelovek-kotoryy-ne-boets': { loc: 'anneks-14-dvor', variant: 'aftermath' },
  'patsient-kotoryy-ne-khochet-byt-blagodarnym': { loc: 'proceduralnaya' },
  'chto-znachit-pomoch': { loc: 'dvory', confidence: 'low', note: 'уход из Аннакса по коридору/дворам' },
  'ne-baza-a-zadacha': { loc: 'klinicheskaya-podsobka' },
  'vkhod-ne-dlya-nikh': { loc: 'klinicheskaya-podsobka' },
  'zhenschina-za-terminalom': { loc: 'uzel-servernyy-zal' },
  'sdelka-kotoraya-mozhet-zakonchitsya-nichem': { loc: 'uzel-servernyy-zal' },
  'okhrana-uzla': { loc: 'uzel-servernyy-zal', variant: 'alarm' },
  'tsena-ispravlennoy-zapisi': { loc: 'uzel-servernyy-zal', variant: 'ruined' },
  'razgovor-na-lestnitse': { loc: 'lestnichnaya-kletka' },
  'funktsioniruet': { loc: 'uzel-servernyy-zal', confidence: 'low', note: 'экран с карточкой Ады; если это уже техкоридор — сказать' },
  'stroki-posle-tishiny': { loc: 'uzel-teh-koridor' },
  'schet-posle-reyda': { loc: 'lestnichnaya-kletka' },
  'komnata-nad-masterskoy': { loc: 'komnata-nad-masterskoy' },
  'fotografii-kotorye-ne-opravdyvayut': { loc: 'komnata-nad-masterskoy', variant: 'morning' },
  'oshibka-v-zhurnale': { loc: 'komnata-nad-masterskoy', variant: 'morning' },
  'proverka-vremeni': { loc: 'komnata-nad-masterskoy', variant: 'morning' },
  'razgovor-bez-salvatora': { loc: 'masterskaya-ruty', confidence: 'low', note: 'та же ночь, этажом ниже' },
  'tri-korotkikh-stuka': { loc: 'masterskaya-ruty', variant: 'day' },
  'papka-na-stole': { loc: 'masterskaya-ruty', variant: 'day' },
  'tri-versii-odnogo-shlyuza': { loc: 'masterskaya-ruty', variant: 'day' },
  'nesovpadenie': { loc: 'masterskaya-ruty', variant: 'day' },
  'lestnitsa': { loc: 'lestnica-masterskoy' },
  'imya-v-zhurnale': { loc: 'masterskaya-ruty' },
  'ruki': { loc: 'masterskaya-ruty' },
  'vykhod-kotoryy-nichego-ne-stiraet': { loc: 'staryy-transporternyy-koridor' },
  'posle-vykhoda': { loc: 'staryy-transporternyy-koridor', variant: 'dark', note: 'текст прямо говорит: музыки нет' },
  'salvator-ne-rad': { loc: 'staryy-transporternyy-koridor' },
  'pravo-na-sleduyuschiy-shag': { loc: 'tranzitnaya-podgrotovka', confidence: 'low' },
  'litso-v-tranzitnom-zale': { loc: 'tranzitnyy-zal' }
};

// ─────────────────────────────────────────────────────────────
// 3. МУЗЫКА. Скупо по дизайн-правилу: тема появляется редко и потому работает.
//    none = тишина как решение (не «ещё не собрано»).
// ─────────────────────────────────────────────────────────────
const MUSIC_BY_SCENE = {
  'belaya-komnata': 'none', 'oshibka-pokhozhaya-na-shans': 'mus_failover', 'imya-kotorogo-net': 'mus_irena_thread',
  'koridor-ne-zhdet': 'none', 'signal': 'mus_chip_theme', 'kamera-s-narisovannoy-dveryu': 'mus_pressure_hold',
  'chto-brosit-a-komu': 'mus_irena_thread', 'dva-okhrannika': 'none', 'razgovor-kotoryy-nikto-ne-planiroval': 'none',
  'snaruzhi': 'mus_first_air', 'kanifol': 'mus_workshop_motif', 'dve-tochki-nablyudeniya': 'mus_city_bed',
  'terminal-kotoryy-khochet-pomoch': 'none', 'chelovek-kotoryy-ne-razgovarivaet-s-ekranom': 'mus_city_bed',
  'beloe': 'none', 'klub-yakor': 'mus_yakor_room', 'postavka': 'none', 'kladovaya-bez-okna': 'none',
  'komu-nadoelo-pervym': 'mus_storeroom_night', 'spor-o-noske': 'none', 'paltsy-ne-razzhimayutsya': 'mus_hands',
  'utro-kotoroe-ne-dolzhno-bylo-nachatsya': 'none', 'nalet-na-yakor': 'mus_raid', 'pod-gorodom': 'mus_undercity',
  'kvitantsiya-za-vozdukh': 'mus_market_bed', 'vopros-kotoryy-nika-ne-khochet-slyshat': 'none',
  'rebenok-s-dvumya-profilyami': 'mus_registry', 'marshrut-kotoryy-nikto-ne-podtverzhdal': 'none',
  'dver-za-kotoroy-zhdut': 'mus_annex_approach', 'istoriya-agaty-ne-ispoved-a-dopros': 'mus_agata',
  'pochemu-za-agatoy-prishli': 'mus_extraction', 'napadenie-cherez-okno': 'mus_raid', 'signal-bez-otveta': 'mus_chip_theme',
  'chelovek-kotoryy-ne-boets': 'none', 'patsient-kotoryy-ne-khochet-byt-blagodarnym': 'mus_teren',
  'chto-znachit-pomoch': 'none', 'ne-baza-a-zadacha': 'mus_agata', 'vkhod-ne-dlya-nikh': 'none',
  'zhenschina-za-terminalom': 'mus_liberty', 'sdelka-kotoraya-mozhet-zakonchitsya-nichem': 'mus_liberty',
  'okhrana-uzla': 'mus_raid', 'tsena-ispravlennoy-zapisi': 'none', 'razgovor-na-lestnitse': 'mus_liberty',
  'funktsioniruet': 'mus_ada', 'stroki-posle-tishiny': 'none', 'schet-posle-reyda': 'none',
  'komnata-nad-masterskoy': 'mus_gloria_mother', 'fotografii-kotorye-ne-opravdyvayut': 'mus_gloria_mother',
  'oshibka-v-zhurnale': 'none', 'proverka-vremeni': 'none', 'razgovor-bez-salvatora': 'none',
  'tri-korotkikh-stuka': 'mus_minerva', 'papka-na-stole': 'mus_minerva', 'tri-versii-odnogo-shlyuza': 'mus_minerva',
  'nesovpadenie': 'mus_minerva', 'lestnitsa': 'none', 'imya-v-zhurnale': 'none', 'ruki': 'none',
  'vykhod-kotoryy-nichego-ne-stiraet': 'mus_undercity', 'posle-vykhoda': 'none', 'salvator-ne-rad': 'mus_salvator',
  'pravo-na-sleduyuschiy-shag': 'none', 'litso-v-tranzitnom-zale': 'mus_finale_transit'
};

const MUSIC_NOTES = {
  mus_failover: 'отказ питания: низкий дроун, без ритма', mus_irena_thread: 'Ирена — тема доверия (2 ноты, струна)',
  mus_chip_theme: 'чип/Сальватор: тонкий импульсный слой', mus_pressure_hold: 'удержание двери, перкуссия по металлу',
  mus_first_air: 'первый выход на улицу: широкий, но грязный', mus_workshop_motif: 'мастерская/канифоль: тёплый шум',
  mus_city_bed: 'город: фоновый гул с мелодией на втором плане', mus_yakor_room: '«Якорь»: живой зал из-за стены',
  mus_storeroom_night: 'ночная кладовая: почти тишина с капающей водой', mus_hands: 'кисть Ирены: напряжение на одной струне',
  mus_raid: 'налёт: ритм, обрываемый на полутакт', mus_undercity: 'под городом: вода и металл',
  mus_market_bed: 'рынок: толпа как текстура, не как веселье', mus_registry: 'проверка документов: канцелярский минимализм',
  mus_annex_approach: 'подход к Аннаксу: пустота двора', mus_agata: 'Агата: ровный профессиональный пульс',
  mus_extraction: 'извлечение: приближение', mus_teren: 'Терен: одна нота виолончели',
  mus_liberty: 'Либерти: синтезатор, который звучит как усталость', mus_ada: 'Ада: детское искажённое повторы',
  mus_gloria_mother: 'Глория и мать: бытовая фотография, зерно плёнки', mus_minerva: 'Минерва: бумага и часы',
  mus_salvator: 'Сальватор: ровные строки, слишком спокойные', mus_finale_transit: 'транзитный зал: последняя тема акта'
};
// страховка от опечатки в ключах: каждая ссылка сцены должна существовать в нотациях
(function checkMusicKeys() {
  const bad = Object.entries(MUSIC_BY_SCENE).filter(([, v]) => v !== 'none' && v !== 'TBD' && !MUSIC_NOTES[v]);
  if (bad.length) throw new Error('MUSIC_BY_SCENE ссылается на отсутствующий кью: ' + bad.map(b => b[0] + '→' + b[1]).join(', '));
})();

// ─────────────────────────────────────────────────────────────
// 4. SFX: правила по тексту ремарки/реплики. Максимум 2 кью на узел.
// ─────────────────────────────────────────────────────────────
const SFX_RULES = [
  [/сирен|тревог/, 'sfx_alarm_burst', 'сирена/тревога'],
  [/замок|щёлк|щелк|задвижк|засов|защелк/, 'sfx_lock_click', 'защёлка, замок'],
  [/двер[ьы]|створк|створ[ау]|дверью|открыт.*двер|захлоп/, 'sfx_door_heavy', 'тяжёлая дверь'],
  [/стекл|монитор.*разбит|разбит.*монитор|витрин/, 'sfx_glass_break', 'стекло'],
  [/шаг[иау]|ступ[аи]|по бетону|по решётк/, 'sfx_footsteps', 'шаги'],
  [/ранец|подъёмн|взлет/, 'sfx_thruster_pass', 'подъёмный ранец'],
  [/удар|бьёт|бьют|грохот|упал|падает на бетон/, 'sfx_impact_metal', 'удар по металлу/бетону'],
  [/экран|терминал|чип|панел|интерфейс|писк|пищит|запищ/, 'sfx_interface_beep', 'интерфейс'],
  [/вода|капает|капель|стру[ияи]|кран|мокр/, 'sfx_water', 'вода'],
  [/бумаг|лист|распечатк|папк|конверт|журнал|блокнот|тетрад/, 'sfx_paper', 'бумага'],
  [/нож|шарнир|лезви|складн/, 'sfx_knife_metal', 'нож / инструмент'],
  [/вентиляц|гул|жужж|гуден/, 'sfx_hum_shift', 'сдвиг гула вентиляции'],
  [/выстрел|очередь|пул/, 'sfx_shot', 'выстрел'],
  [/вдох|выдох|дыш|стон|кашел/, 'sfx_breath', 'дыхание/стон'],
  [/считывател|сканер|прилож.*запяс|идентификатор/, 'sfx_scanner', 'сканер'],
  [/электрич|искр|оплавлен|дуга|питание/, 'sfx_power_arc', 'электричество']
];

// Состояния локации по тексту ветки (вариант фона). Порядок = приоритет.
// Вариант состояния локации (свет/погода/последствия). Границы слова обязательны:
// без них «внутрь» давало утро, «служебной» — лужи, а «сохранили» — тревогу.
const WB = '(?<![\\u0400-\\u04FF])';
const VARIANT_RULES = [
  ['alarm', new RegExp(WB + '(сирен[а-яё]*|тревог[а-яё]*(\\s+(звуч|воет|включ|сдвиг|поднят|взрыв))|красн[а-яё]*\\s+(свет|ламп))'), 'тревога: сирена или красный свет'],
  ['ruined', new RegExp(WB + '(разбит[а-яё]*\\s+(стекл|экран|монитор|витрин|пульт)|обгорев|оплавлен|вывернут|перерыт|разгром)'), 'разгром в самой комнате'],
  ['dark', new RegExp(WB + '(темнот[а-яё]*|свет\\s+(гаснет|погас|не\\s+включ)|погас[а-яё]*\\s+(свет|ламп|экран)|аварийн[а-яё]*\\s+(свет|ламп|питани)|резервн[а-яё]*\\s+питани)'), 'тьма или аварийное питание'],
  ['night', new RegExp(WB + '(ночн[а-яё]*|ночью|на\\s+ноч)'), 'ночь'],
  ['morning', new RegExp(WB + '(утр[а-яё]*|рассвет)'), 'утро'],
  ['day', new RegExp(WB + '(днём|день(?![а-яё]))'), 'день'],
  ['wet', new RegExp(WB + '(луж[а-яё]*|подтопл|мокрый\\s+пол|вода\\s+(ещё\\s+)?лежит)'), 'вода на полу'],
  ['aftermath', new RegExp(WB + '(после\\s+(боя|рейда|налёта)|пепел|пыль\\s+осела|следы\\s+крови)'), 'последствия столкновения']
];

// ─────────────────────────────────────────────────────────────
// 5. РЕМАРКА ГОВОРЯЩЕГО → ЭМОЦИЯ (порт словаря PortraitEmotionResolver, RU+EN)
// ─────────────────────────────────────────────────────────────
function compact(s) { return (s || '').replace(/[-_ ]/g, '').toLowerCase(); }
function slugOf(s) {
  // та же логия, что VNSlug: транслит кириллицы, не-буквы долой
  const MAP = { а: 'a', б: 'b', в: 'v', г: 'g', д: 'd', е: 'e', ё: 'e', ж: 'zh', з: 'z', и: 'i', й: 'i', к: 'k', л: 'l', м: 'm', н: 'n', о: 'o', п: 'p', р: 'r', с: 's', т: 't', у: 'u', ф: 'f', х: 'kh', ц: 'ts', ч: 'ch', ш: 'sh', щ: 'sch', ъ: '', ы: 'y', ь: '', э: 'e', ю: 'yu', я: 'ya' };
  let out = '';
  for (const ch of (s || '').toLowerCase()) out += MAP[ch] !== undefined ? MAP[ch] : (/[a-z0-9]/.test(ch) ? ch : '-');
  out = out.replace(/-+/g, '-').replace(/^-|-$/g, '');
  return out || 'untitled';
}
const TOKENS = [
  ['soft', ['шёпотом', 'полыпотом', 'вполголоса', 'полуголосом', 'тихо', 'тише', 'не громче', 'неромко', 'еле слышно', 'на выдохе', 'едва слышно', 'одними губами', 'whisper', 'whispering', 'quietly', 'softly']],
  ['calm', ['ровно', 'без изменения интонации', 'спокойно', 'медленно', 'размеренно', 'calmly', 'evenly']],
  ['cold', ['холодно', 'отстранённо', 'глухо', 'сухо', 'без выражения', 'ровным голосом', 'coldly', 'flatly', 'detached']],
  ['serious', ['коротко', 'чётко', 'официально', 'строго', 'серьёзно', 'по делу', 'gravely', 'sternly']],
  ['angry', ['криком', 'кричит', 'вопит', 'резко', 'рыком', 'грубо', 'жёстко', 'жестко', 'сквозь зубы', 'нестерпимо', 'срываясь', 'сорванным голосом', 'рывом', 'сдержанная злость', 'shout', 'shouting', 'angrily', 'harshly']],
  ['sad', ['плачет', 'со слезами', 'печально', 'упало', 'тихо-печально', 'crying', 'sadly', 'tearfully']],
  ['smile', ['улыбается', 'с улыбкой', 'улыбка', 'добро', 'мягко', 'smiling', 'warmly', 'gently']],
  ['happy', ['весело', 'радостно', 'оживлённо', 'cheerfully', 'joyfully']],
  ['surprised', ['удивлённо', 'изумлённо', 'с замешательством', 'surprised', 'startled', 'confused']],
  ['thinking', ['задумчиво', 'задумалась', 'подумав', 'размышляя', 'thoughtfully', 'pondering']],
  ['mocking', ['насмешливо', 'иронично', 'саркастически', 'скептически', 'с иронией', 'иренно', 'mocking', 'sarcastically', 'teasing']],
  ['worried', ['встревоженно', 'беспокойно', 'с напряжением в голосе', 'нервно', 'осекшимся', 'осекся', 'осеклась', 'спотыкаясь на слове', 'anxious', 'worried', 'nervously']],
  ['tense', ['напряжённо', 'резко', 'на взводе', 'хрипло', 'хриплым', 'на взводе', 'tensely', 'strained']],
  ['tired', ['устало', 'тяжело', 'томно', 'измученно', 'не подняв глаз', 'weary', 'tiredly']],
  ['blank', ['не глядя', 'безразлично', 'автоматически', 'как по записи', 'nonchalant', 'blankly', 'indifferently']]
];
const TOKEN_MAP = new Map();
for (const [emo, list] of TOKENS) for (const t of list) TOKEN_MAP.set(compact(slugOf(t)), emo);
// подстроковый проход идём от самых длинных токенов: «sderzhannayazlost» не должен проиграть «zlost»
const TOKEN_SUB = [...TOKEN_MAP.entries()].sort((a, b) => b[0].length - a[0].length);

// Авторские переопределения эмоций по конкретным узлам/веткам (рука сценариста, а не эвристика).
// Ключ — id узла или id ветки; value — {characterId: emotion} либо emotion (для говорящего).
const EMOTION_OVERRIDE = {
  // пример структуры; заполняется по ходам Редактора:
  // 'act1.belaya-komnata.intro': { irena: 'soft' },
};

// ─────────────────────────────────────────────────────────────
// 6. INTENT: что игрок делает, выбирая пункт.
// ─────────────────────────────────────────────────────────────
const INTENT_RULES = [
  ['povtor', /ещ[ёе] ?раз|повтор|вновь|снова спросит/i, 'переспросить то же'],
  ['vopros', /[?]|спросить|уточнить|выяснить|попросить объяс|что значит|почему|зачем|как ты|как вы|поговорить с/i, 'вопрос / завязать разговор'],
  ['otvet', /^(не знаю|знаю|потому что|правда|ложь|могу|можу|не стоит|ничего|показалось|да |нет |конечно|разумеется)|ответить|сказать, что/i, 'ответ, а не вопрос'],
  ['flirt', /шутк|пошут|подмиг|улыбн|комплимент|ласк|приблиз|задерж(ать|у) взгляд|наклон|снять перчатки|сердц/i, 'флирт / сближение'],
  ['primirenie', /извин|сглаж|налад|призна[юй]|вернуть разговор|предложить мир|снять напряжение|не злись|забудь/i, 'починить контакт'],
  ['podderzhka', /поддерж|помощ|помочь|помогу|остаться[^.]{0,24}рядом|рядом с |проводить|поделиться|уступ|придерж(ать|у)|подать руку|защит|дать ей|позволить|пространств/i, 'забота / поддержка'],
  ['davlenie', /требовать|требую|давить|давлен|напомнить о долге|напомню, кто|пригроз|угроз|заставить|заставляй|поторопить|отрез(ать|аю)|нажать|за воротник|не отсвечивай|тащи/i, 'давление'],
  ['priznanie', /рассказ(ать|ю) о себе|признат|сказать правду|правда:|не скрывать|назвать своё|назвать сальватора|своё имя|имя вслух|произнести имя|прислал тебя|нам прислал/i, 'раскрыть себя / назвать'],
  ['sokrytie', /соврать|солгать|не отвечать|не отвечу|проигнорировать|увести разговор|переве(сти|ду) тему|скрыть|не твоё дело|отмахн|без ответа/i, 'скрыть / увести'],
  ['omolchanie', /промолчат|молчать|молча |молчание|ничего не отвеч|не спорить|не спрашивать больше|не просить объяснять|в покое/i, 'молчание'],
  ['deystvie', /(встать|сесть|отойти|подойти|придержать|подать|забрать|открыть|закрыть|держать|положить|убрать|достать|отступить|оттолкнуть|рвануть|занять|поднять|опустить|починить|активировать|спустить|занести|разобрать|положить обратно|вернуть (лист|папку|чип|руку|предмет)|дойти|дождаться|переждать|уснуть|тренировк|замах|добить|оставить руку|отпустить|приложить|подхватить|переодеть|одеть|позвать|позови)/i, 'физическое действие'],
  ['popytka', /попытакт|попробу|попытк|наугад|вслепую/i, 'попытка: исход не гарантирован'],
  ['soglasie', /согласиться|согласен|принять|принимаю|кивнуть|как скаж|выполнить|идём|пошли|давай/i, 'согласиться / двинуть дальше'],
  ['otkaz', /отказ|не соглас|не пойду|не буду|не трогать|не втягивать|не сейчас|сейчас не время|не стоит/i, 'отказаться / отложить'],
  ['risk', /риск|сыграть на|поставить на|бросить жребий|ставка|проверить на себе|сыграем|даже если нас посчитают/i, 'риск'],
  ['resurs', /потрат|тратить|не трать|ни щелчка|отдать|разменя|использовать|заплат|жетон|у меня есть вещь|ценнее денег/i, 'потратить ресурс'],
  ['torg', /сделк|обмен|условие|на одну ночь|взамен|оплат|ключ за|двести|ценой|предложить[^.]{0,40}(взамен|ночь|ключ|цен|услов|двести|долг)/i, 'сделка / условия'],
  ['marshrut', /(проспект|рынок|дворы|лаз|проход|выход|обход|путь|свернуть|подняться|спуститься|выйти|вернуться|обойти|продолжить побег|продолж|водоотвод|подъёмник|техдвор|аннекс|сектор|узл|тамбур|жёлоб|коридор|лестниц|крыльц|депон|шатёр|прилавок|кабина|будк|перрон)/i, 'маршрут / куда идём'],
  ['skrytnost', /раствор|толп|отвлечь|не замет|спрят|увести|без свидетелей|медленно, зато/i, 'скрытность / отвлечение'],
  ['prikaz', /(покажи|скажи|дай |иди |встань|не ходи|садись|молчи|повтори|принеси|показывай)/i, 'приказ другому'],
  ['za-drugogo', /^(ирена|глория|агата|либерти|рута|ника|терен|минерва)[: ]/i, 'решение за персонажа'],
  ['eticheskiy', /добить|убить|доползти|оставить его и|не спасать|рискуя собой|жизн/i, 'вопрос жизни и цены'],
  ['proverka', /осмотреть|проверить|пересчитать|сверить|прочитать|сравнить|взвесить|пощупать|запросить|журнал|данные|отметк|поищи|разыск|по лицу|по имени/i, 'проверка / осмотр'],
  ['pokaz', /показать|протян|дать посмотреть|продемонстрир|посветить/i, 'показать / протянуть'],
  ['uhod', /уйти|уходим|закончить разговор|отпустить|прощай|покинуть|повернуть|вернёмся позже|разойтись|оставить вопрос/i, 'закончить сцену / уйти'],
  ['sila', /пробиться|угрож|физически|допросить|выживш|граната|резак|шашк|прикрыть техника|вывести техников|заслон|не отсвечивай|напролом/i, 'сила / силовой приём'],
  ['taktika', /отключить питание|щиток|подъёмник|под камеру|проём|мебель как укрытие|служебный вход|служебн|техдвор|без свидетелей|пластин в зазоре|оставить пластину/i, 'тактический обход'],
  ['tayming', /когда сама|когда скажу|пока не|до эскалации|немедленно|отложить|подождать|ждать, пока|ждать пока|сначала техдвор|позже|раньше|раньш/i, 'выбор момента действия'],
  ['pozitsiya', /несогласие|не даёт права|не обвинять|не вмешиваться|не разрешать|^нам нуж|сначала выясним|ты могла|понять, что означает|дать ему понять|не давать ему понять|не готов отвечать|передать сведения наружу|даже если не сможем|не платить|смысла нет/i, 'заявить принцип / позицию'],
  ['ultimatum', new RegExp('— и мы|и тогда|бери меня|отпусти(?![\\u0400-\\u04FF])|веди к архиву|чип твой', 'i'), 'ультиматум: условие в лоб'],
  ['ubezhit', /убедить|уговорить|переговор|отговор/i, 'переубеждение'],
  ['propusk', /пароль|пропуск|назвать код|предупредить посетител/i, 'проход через контроль / предупреждение'],
  ['imushchestvo', /взять|забрать|оставить листы|оставить шашку|порвать|сохранить копию|передать копию|передать сведения|отдать|две банки/i, 'распоряжение предметом или копией'],
  ['dvizhenie', /^(идти|пойти|продолжить|отстать|обернуться|пройти|не идти|двигаться)/i, 'сменить положение: куда/как идём']
];
const RELATIONSHIP_BY_INTENT = {
  flirt: { contact: 1, trust: 0 }, primirenie: { contact: 1, trust: 1 }, podderzhka: { contact: 1, trust: 1 },
  davlenie: { contact: -1, trust: -1 }, sokrytie: { contact: 0, trust: -1 }, priznanie: { contact: 0, trust: 1 },
  otkaz: { contact: -1, trust: 0 }, soglasie: { contact: 0, trust: 1 }, uhod: { contact: -1, trust: 0 },
  omolchanie: { contact: 0, trust: 0 }, risk: { contact: 0, trust: 0 }, eticheskiy: { contact: 0, trust: 0 },
  'za-drugogo': { contact: -1, trust: 0 }, prikaz: { contact: -1, trust: 0 }
};
// правда/ложь - отдельная ось: часть пунктов помечена в самом тексте («Правда: ...», «Сказать, что ...»)
const TRUTH_RE = /^(правда|чистосердечно|всё как есть)[: ]/i;
const LIE_RE = /(соврать|солгать|выдумать|ложь)/i;
// значок пункта в меню: игрок считывает намерение до чтения длинного текста.
// порядок = приоритет, если в метке несколько намерений.
const BADGES = [
  ['heart', ['flirt', 'primirenie', 'podderzhka', 'ubezhit'], 'сближение / починить контакт'],
  ['door', ['uhod'], 'закрыть разговор / уйти'],
  ['go', ['soglasie'], 'согласиться: действие / идём дальше'],
  ['halt', ['otkaz'], 'отказаться: не делать / отложить'],
  ['fist', ['sila', 'davlenie', 'ultimatum', 'prikaz'], 'давление или сила'],
  ['mask', ['omolchanie', 'sokrytie'], 'молчание / увод темы'],
  ['eye', ['skrytnost', 'taktika'], 'скрытность / обход'],
  ['walk', ['dvizhenie', 'marshrut'], 'куда идём'],
  ['clock', ['tayming'], 'выбор момента'],
  ['scale', ['eticheskiy', 'pozitsiya', 'risk'], 'принцип, цена, риск'],
  ['hand', ['deystvie', 'imushchestvo', 'proverka', 'pokaz', 'popytka'], 'руками: сделать / проверить'],
  ['coin', ['resurs', 'torg', 'propusk'], 'заплатить / обменять / пройти'],
  ['user', ['za-drugogo', 'priznanie'], 'за другого / о себе'],
  ['speech', ['vopros', 'povtor', 'otvet'], 'слово: спросить / ответить']
];
function badgeFor(intents) {
  for (const [b, list] of BADGES) for (const it of intents) if (list.indexOf(it) >= 0) return b;
  return 'dot';
}
// метка-вопрос читается игроком как «спросить», а не «сделать»: значок = speech.
// Исключение одно — сила/давление: там вопросительная форма только способ подать приказ,
// и игрок должен видеть угрозу, а не «поговорить». Вторым значком кладём смысловой ход.
const QUESTION_EXEMPT = ['sila', 'davlenie', 'ultimatum', 'prikaz'];
function badgeForOption(intents, label) {
  const isQuestion = /[?]\s*$/.test((label || '').trim());
  if (isQuestion && !intents.some(i => QUESTION_EXEMPT.indexOf(i) >= 0)) return 'speech';
  return badgeFor(intents);
}
function badgeSecondary(intents, primary) {
  for (const [b, list] of BADGES) if (b !== primary && list.some(it => intents.indexOf(it) >= 0)) return b;
  return '';
}

// ─────────────────────────────────────────────────────────────
// 7. Загрузка
// ─────────────────────────────────────────────────────────────
const act = JSON.parse(fs.readFileSync(ACT_JSON, 'utf8'));
const condBindings = JSON.parse(fs.readFileSync(COND_JSON, 'utf8')).bindings;
const condByNode = new Map(condBindings.map(b => [b.nodeId, b]));

const scenes = act.scenes;
const branchById = new Map();
const sceneById = new Map();
const nodeBranch = new Map();
const nodeById = new Map();
scenes.forEach((sc, si) => {
  sceneById.set(sc.id, { sc, si });
  (sc.branches || []).forEach((br, bi) => {
    br.__scene = sc; br.__sceneIndex = si; br.__branchIndex = bi;
    branchById.set(br.id, br);
    (br.nodes || []).forEach((nd, ni) => {
      nd.__branch = br; nd.__nodeIndex = ni;
      nodeBranch.set(nd.id, br); nodeById.set(nd.id, nd);
    });
  });
});

function nextBranch(br) {
  const sc = br.__scene;
  const i = sc.branches.indexOf(br);
  return i >= 0 && i + 1 < sc.branches.length ? sc.branches[i + 1] : null;
}
function firstBranchOfNextScene(sc) {
  const i = sc.__sceneIndex !== undefined ? sc.__sceneIndex : scenes.indexOf(sc);
  if (i < 0 || i + 1 >= scenes.length) return null;
  const n = scenes[i + 1];
  return n.branches && n.branches.length ? n.branches[0] : null;
}
function menuResume(menu) {
  return menu.resumeBranchId || (nextBranch(menu.__branch) ? nextBranch(menu.__branch).id : '');
}

// ─────────────────────────────────────────────────────────────
// 8. Обход графа (имитация VNRuntime: resume-стек, NextBranch, смена сцены)
// ─────────────────────────────────────────────────────────────
function walk(startBranch, startIndex, resumeId, stopMenuId, stopBranchId, cap) {
  cap = cap || 400;
  const visited = [];
  const stack = resumeId ? [resumeId] : [];
  let b = startBranch, i = startIndex, guard = 0;
  let end = 'cap';
  const seenState = new Set();
  while (guard++ < cap) {
    if (stopBranchId && b.id === stopBranchId) { end = 'converged'; break; }
    const key = b.id + ':' + i;
    if (seenState.has(key)) { end = 'loop'; break; }
    seenState.add(key);
    const nodes = b.nodes || [];
    if (i >= nodes.length) {
      if (stack.length) {
        const rid = stack.pop();
        const rb = branchById.get(rid);
        if (rb) { b = rb; i = 0; continue; }
      }
      const nb = nextBranch(b);
      if (nb) { b = nb; i = 0; continue; }
      const fs2 = firstBranchOfNextScene(b.__scene);
      if (fs2) { b = fs2; i = 0; end = 'scene-advance'; break; }
      end = 'act-end'; break;
    }
    const n = nodes[i];
    visited.push(n);
    if (n.kind === 7) {
      if (stopMenuId && n.id === stopMenuId) end = 'menu-reopens';
      else end = 'next-choice';
      break;
    }
    i++;
  }
  return { visited: visited.filter(x => x.id), end, branchPath: [...new Set(visited.map(x => x.__branch && x.__branch.id).filter(Boolean))] };
}

// ─────────────────────────────────────────────────────────────
// 9. производные хелперы
// ─────────────────────────────────────────────────────────────
// Имена в тексте всегда с большой буквы и всегда в падеже: брать полное имя с отсечкой по границе
// слова нельзя («Ирен(?!кириллица)» не ловит ни «Ирена», ни «Иреной»). Берём корень без хвоста.
const NAME_ROOT = {
  irena: 'Ирен', gloria: 'Глори', agata: 'Агат', liberty: 'Либерти', minerva: 'Минерв', teren: 'Терен',
  nika: 'Ник[аеиуоыэяё]', ruta: 'Рут[аеиуоыэяё]', salvator: 'Сальватор', bartender: 'Бармен', semen: 'Сем[ёе]н'
};
const PRESENCE = Object.keys(NAME_ROOT).map(id => ({ id, re: new RegExp('(?<![\\u0400-\\u04FF])' + NAME_ROOT[id]) }));
// «Ника/Рута» — короткие корни: класс букв после корня уже отсекает «никто» и «маршрут» (строчная).
function presentIn(text) {
  const hits = [];
  for (const p of PRESENCE) if (p.re.test(text)) hits.push(p.id);
  return hits;
}
// первое появление персонажа в сцене: с этого узла его можно показывать. До — нельзя,
// иначе «голос за дверью» получает лицо Агаты раньше, чем она представлена.
function firstAppearsIndex(nodes) {
  const out = {};
  for (let i = 0; i < nodes.length; i++) {
    const nd = nodes[i];
    const c = CAST_BY_LABEL[nd.speaker];
    if (c && out[c] === undefined) out[c] = i;
    for (const id of presentIn(nd.text || '')) if (out[id] === undefined) out[id] = i;
  }
  return out;
}
function emotionFromDelivery(delivery) {
  if (!delivery) return null;
  const key = compact(slugOf(delivery));
  if (!key || key === 'untitled') return null;
  if (TOKEN_MAP.has(key)) return TOKEN_MAP.get(key);
  const direct = TOKEN_MAP.get(compact(delivery));
  if (direct) return direct;
  for (const [k, v] of TOKEN_SUB) if (k.length >= 4 && key.indexOf(k) >= 0) return v;
  const norm = compact(delivery);
  if (EMOTIONS.indexOf(norm) >= 0) return norm;
  return null;
}
// ремарка говорящего бывает про разное: про носитель строки, про позу, про силу голоса, про действие.
// лицо («какой портрет») ремарка описывает только в последних двух случаях — остальные не дают права
// подставлять базовое лицо и молчать о том, что персонаж вообще не показывается в кадре.
const DELIVERY_KINDS = [
  ['thought', /внутренн|про себя|мысленн|в голове|сам себе|себе под|тихо, себе|почти себе|не вам, себе/i, 'внутренний голос: лица и озвучки нет, только текст', false],
  ['channel', /чип|связ|динамик|трубк|экран|монитор|капсул|модул|гарнитур|канал|текст на|сообщени|надпис|письм|записк|полос|табличк|проец|в микрофон/i, 'строка приходит через носитель: показываем оверлей устройства, не портрет', false],
  ['voice', /тиш|тихо|громч|громко|шёпот|шепот|вполголос|полуголос|еле слы|едва слы|слышно|хрипл|осекш|тяжело дыш|сорван|на выдох|со всей|во всё|с напором/i, 'сила голоса: влияет на микс и на портрет', true],
  ['beat', /(бер[ёе]т|хвата|клад[ёе]т|достан|отодв|провод[яю]|обнима|пожима|отводит|сжим|разжим|поправ|кива|вздох|замир|наклон|садит|сажается|отходит|отходя|отошл|поднимает|опускает|пытаясь|услышав|заметив|пряча|расписыв|запрокид|трогает|закрыв|закрыт|спуска|дёргает|дергает|сплёвыв|дочитыв|не закончив|прижимая|рука на|оглядыв|не вставая|тянет|отпускает|задерж)/i, 'физическое действие внутри реплики: нужен кадр/поза, не эмоция', false],
  ['posture', /через плечо|не оборач|не поворач|не разворач|не подним|спиной|в профиль|не глядя|глядя не|не отводя|в вашу сторону|в сторону|уже в|уже на|уже от|уже с |на ходу|не сбавляя|в проходе|у двер|сбоку|сидя|стоя|на коленях|из-за|из-под|не отрыв|одними губами|в щель|через голову|внизу|в темноте|не вам/i, 'поза, а не лицо: базовое лицо остаётся, меняется только разворот', false],
  ['addressee', /^(вам|ей|им|ему|мужчине|женщине|группе|одним словом|всем|одной )/i, 'ремарка называет адресата, а не манеру: лицо остаётся базовым', false],
  ['tempo', /быстро|медленно|не спеша|не спеш|сразу|не сразу|наспех|лениво|ровно|томно|растягив|обрыва|одним разом/i, 'темп подачи: влияет на скорость печати', true]
];
function deliveryKindOf(delivery) {
  if (!delivery) return { kind: 'none', why: 'ремарки нет', faceAllowed: false };
  const d = delivery.toLowerCase();
  const emo0 = emotionFromDelivery(delivery);
  // сначала отрицания: «Вашему плечу, не чипу» — это ровно наоборот канала, там важно тело
  const negated = /не\s+[^,.;]*(чип|микрофон|связ|канал|динамик|экран|гарнитур)/.test(d);
  if (negated) return { kind: 'presence', why: 'ремарка прямо отказывается от носителя: в кадре тело, а не оверлей', faceAllowed: !!emo0 };
  for (const [k, re, why, face] of DELIVERY_KINDS) if (re.test(d)) {
    // поза/действие/адресат сами по себе лицо не задают, но если в той же ремарке стоит
    // очевидное слово лица («сидя на полу, спокойно»), брать его безопаснее, чем базовое
    const extra = !face && emo0 && k !== 'channel' && k !== 'thought';
    return { kind: k, why, faceAllowed: face || extra };
  }
  const emo = emo0;
  return emo ? { kind: 'face', why: 'ремарка называет лицо', faceAllowed: true }
    : { kind: 'unparsed', why: 'ремарка не разобрана словарём', faceAllowed: false };
}
// emotionFromText удалена: «многоточие = tired» придумывало эмоцию там, где её не писал автор.
// Эмоция берётся только из брифа (delivery) или из авторской пометки EMOTION_OVERRIDE.
function variantFor(text) {
  for (const [name, re, why] of VARIANT_RULES) if (re.test(text)) return { variant: name, why };
  return null;
}
function sfxFor(text) {
  const out = [];
  for (const [re, cue, why] of SFX_RULES) {
    if (out.length >= 2) break;
    if (re.test(text)) out.push({ cue, why });
  }
  return out;
}
function intentsFor(label) {
  const out = [];
  for (const [intent, re, gloss] of INTENT_RULES) if (re.test(label || '')) out.push(intent);
  if (!out.length) out.push('otochenie'); // «прочее» — явно просим разметить руками
  return out;
}

// фокус = с кем говорим: последний говорящий персонаж до реплики игрока / следующий после
function computeFocus(nodes, idx) {
  const here = nodes[idx];
  const isPlayer = here.role === 2 || here.role === 3 || !here.speaker;
  if (isPlayer) {
    for (let i = idx - 1; i >= 0; i--) { const c = CAST_BY_LABEL[nodes[i].speaker]; if (c) return c; }
    for (let i = idx + 1; i < nodes.length; i++) { const c = CAST_BY_LABEL[nodes[i].speaker]; if (c) return c; }
  } else {
    for (let i = idx + 1; i < nodes.length; i++) { const c = CAST_BY_LABEL[nodes[i].speaker]; if (c && c !== CAST_BY_LABEL[here.speaker]) return c; }
    for (let i = idx - 1; i >= 0; i--) { const c = CAST_BY_LABEL[nodes[i].speaker]; if (c && c !== CAST_BY_LABEL[here.speaker]) return c; }
  }
  return null;
}
const CAST_BY_LABEL = {};
for (const id in CAST) CAST_BY_LABEL[CAST[id].label] = id;

// Говорящие, которых не воспринимают остальные в кадре (карточка СОБЕСЕДНИКА §11.2/§11.3/§4.12):
// реплику нельзя ставить как контакт с NPC — ни фокуса, ни поворота головы, ни портрета.
// Ключ — метка спикера в акте.
const SOLO_PRESENCE = {
  'РЕМ': 'только Оператор: окружающие реплику не слышат (§11.2/§11.3) — контакта с NPC не ставим'
};

// ─────────────────────────────────────────────────────────────
// 10. Условия: привязка «кто открывает»
// ─────────────────────────────────────────────────────────────
const STOP = new Set(('и а в на с по к от до из не но как что это ты вы он она они для при над под без уже ещё еще если бы ли мне мной тебя тебя вам нас вы же же ведь тот та то те').split(' '));
function words(s) {
  return (s || '').toLowerCase().replace(/[^\u0400-\u04FFa-z0-9]+/g, ' ').split(' ').filter(w => w.length >= 5 && !STOP.has(w));
}
function buildConditionLinks() {
  // для каждого условного узла: кандидаты-опции в той же сцене по пересечению слов
  const out = [];
  for (const [nodeId, binding] of condByNode) {
    const node = nodeById.get(nodeId);
    if (!node) continue;
    const raw = node.conditionRaw || binding.note || '';
    const flagMatch = /flag\("([^"]+)"\)/.exec(binding.note || '');
    const stateKey = flagMatch ? flagMatch[1] : '';
    const br = nodeBranch.get(nodeId);
    const sceneId = br.__scene.id;
    const kw = words(raw);
    const cands = [];
    for (const [oid, o] of ALL_OPTIONS) {
      if (o.sceneId !== sceneId) continue;
      const ow = new Set(words(o.label));
      let score = 0;
      for (const w of kw) if (ow.has(w)) score++;
      if (score > 0) cands.push({ optionId: oid, optionLabel: o.label, targetBranchId: o.targetBranchId, score, max: kw.length });
    }
    cands.sort((a, b) => b.score - a.score || a.optionId.localeCompare(b.optionId));
    out.push({
      nodeId, sceneId, branchId: br.id, raw,
      conditionExpr: node.conditionExpr || '',
      proposedStateKey: stateKey,
      alwaysVisible: !(node.conditionExpr || raw),
      candidates: cands.slice(0, 3).map(c => ({ ...c, confidence: c.max ? (c.score / c.max > 0.5 ? 'medium' : 'low') : 'low' })),
      needsEditor: true
    });
    for (const c of cands.slice(0, 1)) {
      if (c.score < 2) continue;
      const info = ALL_OPTIONS.get(c.optionId);
      // разблокировка не работает, пока у узла expr ="true": условие не проверяется, контент виден всегда
      if (info && info.ref && info.ref.__analysis) info.ref.__analysis.unlocks.push({ nodeId, confidence: c.confidence, active: node.conditionExpr && node.conditionExpr !== 'true', note: 'в текущем импорте узел открыт всегда (expr="true"), так что этот выбор ничего не разблокирует' });
    }
  }
  return out;
}

// ─────────────────────────────────────────────────────────────
// 11. Сборка
// ─────────────────────────────────────────────────────────────
const ALL_OPTIONS = new Map(); // optionId -> info (для условий)
const MENU_ANALYSIS = [];

function analyzeMenus() {
  for (const sc of scenes) {
    for (const br of sc.branches || []) {
      for (const nd of br.nodes || []) {
        if (nd.kind !== 7) continue;
        const resume = menuResume(nd);
        const opts = (nd.options || []).map(op => {
          const target = branchById.get(op.targetBranchId);
          ALL_OPTIONS.set(op.id, {
            optionId: op.id, label: op.label, targetBranchId: op.targetBranchId, sceneId: sc.id,
            branchId: br.id, menuNodeId: nd.id, ref: op
          });
          return { op, target };
        });
        const resumeBranch = branchById.get(resume) || null;
        // ветка возврата в ДРУГОЙ сцене = этот выбор закрывает текущую сцену: движок на pop
        // делает SetBranch + SceneChanged и по остальному тексту сцены уже не идёт
        const resumeLeavesScene = !!resumeBranch && resumeBranch.__scene !== sc;
        const sharedTail = resumeBranch && !resumeLeavesScene ? walk(resumeBranch, 0, null, null, null, 600) : { visited: [], end: resumeLeavesScene ? 'scene-exit' : 'no-resume' };
        const walks = opts.map(({ op, target }) => {
          if (!target) return { visited: [], end: 'broken-link', path: [] };
          if (target.id === resume) {
            // пункт и есть магистраль: движок не кладёт resume на стек, поток идёт по главной
            return { visited: [], end: 'mainline', path: [], isHighway: true };
          }
          if (target.id === br.id) {
            // пункт остаётся в той же ветке: EnterBranch(target,0) -> те же узлы -> то же меню снова
            return walk(target, 0, resume, nd.id, null);
          }
          return walk(target, 0, resume, null, resume);
        });
        const sets = walks.map(w => new Set(w.visited.map(v => v.id)));
        const tailSet = new Set(sharedTail.visited.map(v => v.id));
        // «последняя развилка сцены»: если после возврата на магистраль меню больше нет,
        // любой выбор здесь действительно закрывает сцену — игрок это должен видеть
        const tailHasMenu = sharedTail.visited.some(v => v.kind === 7);

        opts.forEach(({ op, target }, oi) => {
          const w = walks[oi];
          const own = sets[oi];
          // «сошёлся на ветке возврата» в другой сцене = сцена закончилась
          const effEnd = (resumeLeavesScene && (w.end === 'converged' || w.end === 'mainline')) ? 'scene-advance' : w.end;
          let exclusive = 0;
          for (const id of own) {
            if (tailSet.has(id)) continue; // хвост магистрали не «уникальный контент», он общий для всех
            let other = false;
            for (let j = 0; j < sets.length; j++) if (j !== oi && sets[j].has(id)) { other = true; break; }
            if (!other) exclusive++;
          }
          const rel = [];
          const ints = intentsFor(op.label);
          for (const it of ints) {
            const r = RELATIONSHIP_BY_INTENT[it];
            if (r) rel.push({ intent: it, ...r });
          }
          op.__analysis = {
            targetFound: !!target,
            targetTitle: target ? target.title : '',
            outcome: target ? (w.isHighway ? 'mainline' : effEnd) : 'broken-link',
            resumeLeavesScene: resumeLeavesScene,
            badge: badgeForOption(ints, op.label),
            badgeSecondary: badgeSecondary(ints, badgeForOption(ints, op.label)),
            advances: !!w.isHighway || effEnd === 'scene-advance' || effEnd === 'act-end',
            returnsToMenu: effEnd === 'menu-reopens',
            // «закрывает сцену» = после этого пункта до конца сцены больше нет ни одного выбора:
            // либо обход вышел за её край, либо хвост возврата внутри сцены без меню
            closesScene: effEnd === 'scene-advance' || effEnd === 'act-end' || (!tailHasMenu && (effEnd === 'converged' || effEnd === 'mainline')),
            lastChoiceOfScene: !tailHasMenu,
            nestedMenu: effEnd === 'next-choice',
            reachesNextScene: effEnd === 'scene-advance' || effEnd === 'act-end',
            digressionNodes: own.size,
            exclusiveNodes: exclusive,
            thin: !w.isHighway && own.size > 0 && own.size <= 4,
            cosmetic: !w.isHighway && own.size > 0 && exclusive === 0,
            empty: !w.isHighway && own.size === 0,
            intents: ints,
            intentConfidence: 'derived',
            focusCharacter: target ? partnerOfBranch(target) : null,
            relationship: rel,
            stateWrites: (function () {
              const w = [
                { key: 'chosen.' + op.id, value: 1, engine: true, note: 'FlagLedger.RecordChoice: факт выбора пункта' },
                { key: 'chosen.' + nd.id, value: oi, engine: true, note: 'FlagLedger.RecordChoice: индекс пункта в этом меню (0-based), читается как chosen("<menuId>")' }
              ];
              if (target && target.id !== resume) w.push({ key: 'menu.' + nd.id + '.resume', value: resume, engine: true, note: 'текстовый флаг: ветка возврата после отходняка (движок пишет его только когда пункт != магистраль)' });
              return w;
            })(),
            unlocks: []
          };
        });

        MENU_ANALYSIS.push({
          nodeId: nd.id, sceneId: sc.id, sceneTitle: sc.title, branchId: br.id,
          prompt: nd.menuPrompt || '', resumeBranchId: resume,
          optionCount: opts.length,
          lastChoiceOfScene: !tailHasMenu,
          resumeLeavesScene: resumeLeavesScene,
          resumeSceneId: resumeBranch ? resumeBranch.__scene.id : '',
          highwayIsOption: opts.some(o => o.target && o.target.id === resume),
          conditionalInserts: (br.nodes || []).filter(n2 => n2.kind === 8 && n2.__branch === br).length,
          afterResume: { firstMenuAhead: sharedTail.visited.find(v => v.kind === 7) ? sharedTail.visited.find(v => v.kind === 7).id : null, end: sharedTail.end },
          options: opts.map(o => o.op)
        });
      }
    }
  }
}
function partnerOfBranch(branch) {
  const ids = new Set();
  for (const n of branch.nodes || []) { const c = CAST_BY_LABEL[n.speaker]; if (c) ids.add(c); }
  for (const n of branch.nodes || []) (presentIn(n.text || '')).forEach(x => ids.add(x));
  return [...ids];
}
analyzeMenus();
const CONDITION_LINKS = buildConditionLinks();

// сценический каст + музыка + локация
function buildScene(sc) {
  const slug = sc.id.replace('act1.', '');
  const loc = SCENE_LOC[slug];
  const locData = loc && LOC[loc.loc] ? LOC[loc.loc] : null;
  const castAll = new Set();
  let nodeCount = 0;
  const texts = []; const remarks = [];
  for (const br of sc.branches || []) for (const nd of br.nodes || []) {
    nodeCount++;
    const c = CAST_BY_LABEL[nd.speaker]; if (c) castAll.add(c);
    presentIn(nd.text || '').forEach(x => castAll.add(x));
    texts.push(nd.text || '');
    // состояние локации описывают ремарки иStageDirection, а не реплики: «впереди вся ночь»
    // из диалога — это про планы героев, а не про освещение в комнате
    if (nd.kind !== 3 && nd.kind !== 4 && nd.kind !== 12) remarks.push(nd.text || '');
  }
  for (const c of (SILENT_MODELS[slug] || [])) castAll.add(c);
  const blob = texts.join(' ');
  const remarkBlob = remarks.join(' ');
  // вариант состояния локации: в ключ ассета он попадает ТОЛЬКО если его задал человек.
  // machines-derived вариант остаётся предложением (variantSuggested) — художник по нему
  // ничего не рисует, пока Редактор не подтвердит.
  const authored = loc && loc.variant ? { variant: loc.variant, why: 'авторски' } : null;
  const suggested = authored ? null : variantFor(remarkBlob);
  const variant = authored || suggested;
  sc.__variant = variant ? variant.variant : '';
  sc.__variantBasis = variant ? variant.why : '';
  sc.__variantSource = authored ? 'authorial' : (suggested ? 'derived' : 'none');
  const musicCue = MUSIC_BY_SCENE[slug] === undefined ? 'TBD' : MUSIC_BY_SCENE[slug];
  return {
    id: sc.id, title: sc.title, sourceLine: sc.sourceLine, order: sc.__idx,
    location: {
      locId: loc ? loc.loc : 'UNKNOWN',
      name: locData ? locData.ru : '—',
      backdropKey: locData ? locData.bg : 'bg_unknown',
      variant: variant ? variant.variant : '',
      variantSource: sc.__variantSource,
      variantBasis: variant ? variant.why : '',
      variantSuggested: !authored && suggested ? suggested.variant : '',
      backdropAssetKey: locData ? (locData.bg + (authored && authored.variant ? '_' + authored.variant : '')) : 'bg_unknown',
      backdropAssetNeedsEditor: !!(suggested && !authored),
      exists: locData ? fs.existsSync(PROJ + '/Resources/Rezonance/art/bg/' + locData.bg + '.png') : false,
      artStatus: locData ? locData.manifest : '',
      confidence: loc && loc.confidence ? loc.confidence : 'authored',
      note: loc && loc.note ? loc.note : '',
      ambienceKey: locData ? locData.amb : ''
    },
    sound: { music: musicCue, musicNote: MUSIC_NOTES[musicCue] || (musicCue === 'none' ? 'тишина как решение' : ''), ambience: locData ? locData.amb : '' },
    cast: [...castAll].sort().map(id => ({
      characterId: id, name: CAST[id].ru, role: CAST[id].role, defaultSlot: CAST[id].slot,
      defaultEmotion: CAST[id].defaultEmotion, portraitBase: 'por_' + id + '_<emotion>', sprite: CAST[id].sprite
    })),
    counts: { branches: (sc.branches || []).length, nodes: nodeCount },
    branches: (sc.branches || []).map(buildBranch)
  };
}

function buildBranch(br) {
  const allText = (br.nodes || []).map(n => n.text || '').join(' ');
  const speakers = [...new Set((br.nodes || []).map(n => CAST_BY_LABEL[n.speaker]).filter(Boolean))];
  const present = [...new Set([...speakers, ...presentIn(allText)])];
  const out = {
    id: br.id, title: br.title, sourceLine: br.sourceLine,
    stage: {
      cast: present.sort().map(id => ({
        characterId: id, portrait: speakers.indexOf(id) >= 0 && !VISUAL_POLICY[id], model: true,
        slot: speakers.indexOf(id) >= 0 ? CAST[id].slot : 'None',
        basis: speakers.indexOf(id) >= 0 ? 'говорящий в ветке' : 'имя в тексте ветки'
      })),
      // вариант фона не переключается внутри сцены: он унаследован от сцены
      variant: br.__scene.__variant || '', variantBasis: 'сцены: ' + (br.__scene.__variantBasis || 'без варианта')
    },
    nodes: (br.nodes || []).map(buildNode)
  };
  return out;
}

function buildNode(nd, idx) {
  const br = nd.__branch;
  const sc = br.__scene;
  const slug = sc.id.replace('act1.', '');
  const locEntry = SCENE_LOC[slug];
  const locData = locEntry && LOC[locEntry.loc] ? LOC[locEntry.loc] : null;
  const cast = (br.__stageCast = br.__stageCast || (function () {
    const allText = (br.nodes || []).map(n => n.text || '').join(' ');
    const speakers = [...new Set((br.nodes || []).map(n => CAST_BY_LABEL[n.speaker]).filter(Boolean))];
    const present = [...new Set([...speakers, ...presentIn(allText)])];
    return present.sort().map(id => ({
      id, speaking: speakers.indexOf(id) >= 0,
      slot: speakers.indexOf(id) >= 0 ? CAST[id].slot : 'None'
    }));
  })());
  // где персонаж впервые появляется В ЭТОЙ ветке: до этого узла молчащего не показываем
  const reveal = (br.__reveal = br.__reveal || firstAppearsIndex(br.nodes || []));

  const speakerChar = CAST_BY_LABEL[nd.speaker] || null;
  const isDialogue = nd.kind === 3 || nd.kind === 4;
  const solo = speakerChar ? null : (SOLO_PRESENCE[(nd.speaker || '').trim()] || null);
  // адресат по ремарке: «Вам», «не Вам, себе» — это реплика в игрока, а не в соседнего NPC
  const toPlayer = /\bвам\b|\bвас\b|в вашу сторону/i.test(nd.delivery || '') || !!solo;
  const focus = isDialogue && !toPlayer ? computeFocus(br.nodes, idx) : '';
  const flags = [];
  // реплики голосов без имени (ДЕВУШКА, ЖЕНЩИНА, МАСТЕР, ТЕХНИК…): в CAST их нет, портрета нет.
  // «Вы» — сам игрок: у новеллы от первого лица портрета игрока нет по определению, не считаем его дырой
  if (nd.speaker && !speakerChar) {
    if (/^ВЫ$|^ВЫ[ ,.]/i.test(nd.speaker)) flags.push('speaker:player');
    else flags.push('speaker:ambient-without-portrait');
    if (solo) flags.push('speaker:solo-presence');
  }

  // — портреты
  const override = EMOTION_OVERRIDE[nd.id] || EMOTION_OVERRIDE[br.id] || null;
  const dk = deliveryKindOf(nd.delivery);
  const portraits = [];
  if (nd.kind !== 12) {
    if (speakerChar) {
      const policy = VISUAL_POLICY[speakerChar];
      let emo = null, basis = '';
      if (override && override[speakerChar]) { emo = override[speakerChar]; basis = 'авторская пометка'; }
      else if (typeof override === 'string') { emo = override; basis = 'авторская пометка'; }
      else if (dk.faceAllowed) { emo = emotionFromDelivery(nd.delivery); if (emo) basis = 'бриф говорящего: «' + nd.delivery + '»'; }
      if (!emo) {
        emo = CAST[speakerChar].defaultEmotion;
        basis = dk.kind === 'none' ? 'брифа нет: базовое лицо персонажа'
          : 'бриф «' + nd.delivery + '» = ' + dk.kind + ' (' + dk.why + '), лицо не описывает: базовое';
      }
      const conf = basis.indexOf('авторская') === 0 ? 'authored' : basis.indexOf('бриф говорящего') === 0 ? 'high' : 'medium';
      const hidden = !!policy || dk.kind === 'channel' || dk.kind === 'thought';
      if (policy) { flags.push('portrait:voice-only:' + speakerChar); basis = policy + ' — портрет не выпускаем'; }
      else if (hidden) flags.push(dk.kind === 'channel' ? 'portrait:suppressed-channel' : 'portrait:suppressed-thought');
      else if (dk.kind === 'posture' || dk.kind === 'beat' || dk.kind === 'unparsed' || dk.kind === 'presence') flags.push('face-from-base:' + dk.kind);
      portraits.push({
        characterId: speakerChar, emotionId: hidden ? '' : emo, emotionBasis: basis, confidence: conf,
        slot: CAST[speakerChar].slot, authoredSlot: CAST[speakerChar].slot, assetKey: hidden ? '' : 'por_' + speakerChar + '_' + emo,
        exists: hidden ? false : fs.existsSync(PROJ + '/Resources/Rezonance/art/por/por_' + speakerChar + '_' + emo + '.png'),
        fallbackKey: hidden ? '' : 'por_' + speakerChar + '_neutral',
        focus: focus === speakerChar,
        visible: !hidden, visibleBasis: hidden ? (policy || dk.why) : ''
      });
    }
    // молчащий собеседник: держим портрет, если он в ветке, представлен и это реплика/внутренний голос
    const namedHere = presentIn(nd.text || '');
    const portraitIds = portraits.map(p => p.characterId);
    for (const c of cast) {
      if (c.id === speakerChar || portraitIds.indexOf(c.id) >= 0) continue;
      if (VISUAL_POLICY[c.id]) continue;
      const revealed = reveal[c.id] !== undefined && idx >= reveal[c.id];
      const named = namedHere.indexOf(c.id) >= 0;
      // имя в тексте этого узла — этого достаточно, чтобы персонаж был в кадре:
      // иначе ветка, начинающаяся с ремарки «Ирена ведёт Вас», проходит без Ирены
      if (!revealed && !named) continue;
      if (!revealed && named) reveal[c.id] = idx;
      if (!(isDialogue && c.speaking) && !named) continue;
      const emo = CAST[c.id].defaultEmotion;
      portraits.push({
        characterId: c.id, emotionId: emo,
        emotionBasis: named
          ? 'именован в тексте этого узла: базовое лицо'
          : 'молчащий собеседник: базовое лицо, представлен в узле ' + (reveal[c.id] + 1) + ' ветки',
        confidence: 'medium', slot: c.slot, authoredSlot: c.slot === 'None' ? '' : c.slot,
        assetKey: 'por_' + c.id + '_' + emo,
        exists: fs.existsSync(PROJ + '/Resources/Rezonance/art/por/por_' + c.id + '_' + emo + '.png'),
        fallbackKey: 'por_' + c.id + '_neutral', focus: focus === c.id, visible: true,
        visibleBasis: named ? 'назван в ремарке/реплике этого узла' : ''
      });
      if (named && !isDialogue) flags.push('face-from-base:named-in-remark');
    }
    assignSlots(portraits);
  }

  // — фон: вариант состояния — свойство сцены (авторская таблица), а не одной ремарки.
  // узловая деривация убрана: одно слово «внутрь» не имеет права переключать задник посреди разговора.
  const variant = sc.__variant || '';
  const variantBasis = sc.__variantBasis || '';
  const variantInKey = sc.__variantSource === 'authorial' ? variant : '';
  const backdropKey = (locData ? locData.bg : 'bg_unknown') + (variantInKey ? '_' + variantInKey : '');
  if (!locData) flags.push('location:unmapped');
  if (variant && !variantInKey) flags.push('backdrop:variant-suggested');

  // — звук
  const audio = [];
  const firstBranch = br.__branchIndex === 0;
  if (nd.__nodeIndex === 0 && firstBranch) {
    if (locData) audio.push({ bus: 'Ambience', cue: locData.amb, action: 'play', fade: 1.5, loop: true });
    const m = MUSIC_BY_SCENE[slug];
    if (m && m !== 'none' && m !== 'TBD') audio.push({ bus: 'Music', cue: m, action: 'play', fade: 3, loop: true });
    if (m === 'TBD') flags.push('music:unassigned');
  }
  const lastBranch = br.__branchIndex === (sc.branches || []).length - 1;
  if (nd.__nodeIndex === (br.nodes || []).length - 1 && lastBranch) {
    audio.push({ bus: 'Ambience', cue: locData ? locData.amb : '', action: 'stop', fade: 2, loop: false });
    audio.push({ bus: 'Music', cue: MUSIC_BY_SCENE[slug] || '', action: 'stop', fade: 2.5, loop: false });
  }
  if (nd.kind === 5 || nd.kind === 3 || nd.kind === 11) for (const s of sfxFor(nd.text || '')) {
    audio.push({ bus: 'Sfx', cue: s.cue, action: 'play', fade: 0, loop: false, basis: s.why });
  }

  // — условия
  let condition = null;
  const bind = condByNode.get(nd.id);
  if (nd.kind === 8 || nd.conditionExpr || nd.conditionRaw || bind) {
    const link = CONDITION_LINKS.find(l => l.nodeId === nd.id);
    const alwaysTrue = nd.conditionExpr === 'true';
    condition = {
      raw: nd.conditionRaw || (bind ? bind.raw : '') || '',
      expr: nd.conditionExpr || '',
      // два способа, которыми условная вставка сегодня не работает: нет выражения (движок
      // пропускает kind=8 всегда) и выражение ="true" (импортёр не развёл ветки).
      gate: nd.conditionExpr ? (alwaysTrue ? 'always-open' : 'real') : 'no-expr',
      alwaysPasses: !nd.conditionExpr || alwaysTrue,
      proposedStateKey: link ? link.proposedStateKey : '',
      unlockedByOptions: (link ? link.candidates : []).map(c => ({ optionId: c.optionId, label: c.optionLabel, confidence: c.confidence })),
      confidence: link && link.candidates.length && link.candidates[0].score >= 2 ? 'medium' : 'low',
      note: alwaysTrue ? 'импортёр записал условие как "true": узел печатается при любом прохождении, флаг не проверяется'
        : 'ничего не пишет этот флаг в текущих данных — связку должен утвердить Редактор'
    };
    if (condition.confidence === 'low') flags.push('condition:unnamed-state');
    if (!nd.conditionExpr) flags.push('condition:unwired');
    if (alwaysTrue) flags.push('condition:always-open');
  }

  // — меню
  let menu = null;
  if (nd.kind === 7) {
    const an = MENU_ANALYSIS.find(m => m.nodeId === nd.id);
    menu = {
      prompt: nd.menuPrompt || '',
      resumeBranchId: an ? an.resumeBranchId : '',
      resumeIsAnOption: an ? an.highwayIsOption : false,
      resumeLeavesScene: an ? !!an.resumeLeavesScene : false,
      resumeSceneId: an ? an.resumeSceneId : '',
      lastChoiceOfScene: an ? !!an.lastChoiceOfScene : false,
      conditionalInsertsHere: an ? an.conditionalInserts : 0,
      afterResume: an ? { firstMenuAhead: an.afterResume.firstMenuAhead, end: an.afterResume.end } : null,
      options: (nd.options || []).map(op => {
        const a = op.__analysis || {};
        return {
          id: op.id, label: op.label, targetBranchId: op.targetBranchId, targetTitle: a.targetTitle || '',
          outcome: a.outcome || 'broken-link', advances: !!a.advances, returnsToMenu: !!a.returnsToMenu,
          badge: a.badge || 'dot', badgeSecondary: a.badgeSecondary || '', badgeNote: 'badge = что игрок считает до чтения; secondary = второй слой смысла, если в метке их два',
          closesScene: !!a.closesScene, lastChoiceOfScene: !!a.lastChoiceOfScene, resumeLeavesScene: !!a.resumeLeavesScene,
          isQuestion: (a.intents || []).some(i => i === 'vopros' || i === 'povtor'),
          nestedMenu: !!a.nestedMenu, reachesNextScene: !!a.reachesNextScene,
          digressionNodes: a.digressionNodes || 0, exclusiveNodes: a.exclusiveNodes || 0,
          thin: !!a.thin, cosmetic: !!a.cosmetic, empty: !!a.empty,
          intents: a.intents || ['otochenie'], intentConfidence: 'derived', intentNote: 'словарь авторский, метка машинная — править руками',
          focusCharacters: a.focusCharacter || [],
          relationshipProposals: (a.relationship || []).map(r => ({ intent: r.intent, contact: r.contact, trust: r.trust, toward: a.focusCharacter || [] })),
          stateWrites: a.stateWrites || [], unlocks: (a.unlocks || []).map(u => ({ nodeId: u.nodeId, confidence: u.confidence, active: !!u.active, note: u.note || '' })),
          confidence: 'derived'
        };
      })
    };
  }

  const node = {
    id: nd.id, kindId: nd.kind, kind: KIND_NAME[nd.kind] || 'Unknown', src: nd.sourceLine,
    speaker: nd.speaker ? {
      label: nd.speaker, characterId: speakerChar || '', role: ROLE_NAME[nd.role] || 'Unknown',
      nameKey: 'name.' + slugOf(nd.speaker)
    } : null,
    text: nd.text || '',
    delivery: nd.delivery || '',
    deliveryKind: dk.kind,
    deliveryBasis: dk.why,
    stage: {
      backdropKey, backdropBasis: locData ? (locEntry.note ? 'локация: ' + locData.ru + ' · ' + locEntry.note : 'локация: ' + locData.ru) : 'не размечено',
      variant, variantBasis, confidence: locData ? (locEntry && locEntry.confidence ? locEntry.confidence : 'authored') : 'missing',
      focus: focus || '', talkingTo: isDialogue ? (solo ? 'Вы (игрок)' : toPlayer ? 'Вы (игрок)' : focus ? CAST[focus].ru : '') : '',
      talkingToBasis: isDialogue ? (solo ? 'говорящий вне кадра: ' + solo + '; адресат — только Оператор, фокуса и поворота к NPC не ставим'
        : toPlayer ? 'адресат назван в ремарке' : focus ? 'персонаж вокруг реплики' : 'не определён') : 'не реплика: адресата не указываем',
      overlay: dk.kind === 'channel' ? 'device-text' : dk.kind === 'thought' ? 'thought' : dk.kind === 'presence' ? 'none' : '',
      portraits,
      // пустой список в движке НЕ означает «погасить всех»: VNStageOverlay.Merge (строка 95)
      // подхватывает портреты только непустым массивом, поэтому кадр наследуется с предыдущего узла
      portraitMode: portraits.length ? 'set' : (nd.kind === 9 ? 'hide-all' : 'inherit'),
      portraitInheritFrom: portraits.length ? '' : (idx > 0 ? br.nodes[idx - 1].id : br.id),
      models: cast.filter(c => !c.speaking && !VISUAL_POLICY[c.id] && reveal[c.id] !== undefined && idx >= reveal[c.id]
        && !portraits.some(p => p.characterId === c.id))
        .map(c => ({ characterId: c.id, visible: true, basis: 'имя в тексте ветки, без реплик; с узла ' + (reveal[c.id] + 1) })),
      screenText: nd.kind === 6 ? nd.text : '',
      hideAllPortraits: nd.kind === 9
    },
    audio,
    timing: { holdSeconds: nd.kind === 6 ? 1.2 : 0, typingCps: 0 },
    condition, menu,
    flags: flags
  };
  if (nd.kind === 9) { node.miniGame = { id: 'mg_' + slug + '_' + String(nd.__nodeIndex + 1).padStart(2, '0'), stub: true, note: 'в тексте только маркер [Мини-игра]; содержимое не спроектировано' }; }
  return node;
}

scenes.forEach((s, i) => { s.__idx = i; });
const outScenes = scenes.map(buildScene);

// глоссарий
const glossary = (act.glossary || []).map(g => ({ id: g.id, term: g.term, definition: g.definition }));

// ─────────────────────────────────────────────────────────────
// 12. Сводки и очередь решений Редактора
// ─────────────────────────────────────────────────────────────
let nNodes = 0, nPortraits = 0, nEmotionAuthored = 0, nEmotionDerived = 0, nAudioNodes = 0, nSfx = 0, nMenus = 0, nOptions = 0, nThin = 0, nCosmetic = 0, nReopen = 0, nConditions = 0, nOtochenie = 0, nCondMarkers = 0, nCondWired = 0, nCondUnwired = 0;
const nDelivery = {}; const nBadge = {}; const nIntent = {}; const nOutcome = {}; const ambLabels = {};
let nSpokenLines = 0, nAmbientLines = 0, nLinesWithBrief = 0, nCrossResumeMenus = 0, nDeadAfterMenu = 0, nSoloLines = 0;
const unmappedLoc = []; const variantSuggested = [];
const bgKeys = new Set(), porKeys = new Set(), audioKeys = new Set();
for (const sc of outScenes) {
  if (sc.location.locId === 'UNKNOWN') unmappedLoc.push(sc.id);
  if (sc.location.backdropAssetNeedsEditor) variantSuggested.push(sc.id.replace('act1.', '') + '→' + sc.location.variantSuggested);
  bgKeys.add(sc.location.backdropAssetKey);
  for (const br of sc.branches) br.nodes.forEach((nd, nIdx) => {
    nNodes++;
    nDelivery[nd.deliveryKind] = (nDelivery[nd.deliveryKind] || 0) + 1;
    if (nd.kind === 'Dialogue' || nd.kind === 'InnerVoice') { nSpokenLines++; if (nd.deliveryKind !== 'none') nLinesWithBrief++; }
    if ((nd.flags || []).indexOf('speaker:ambient-without-portrait') >= 0) { nAmbientLines++; ambLabels[nd.speaker.label] = (ambLabels[nd.speaker.label] || 0) + 1; }
    if ((nd.flags || []).indexOf('speaker:solo-presence') >= 0) nSoloLines++;
    if (nd.stage.portraits.length) nPortraits++;
    for (const p of nd.stage.portraits) { porKeys.add(p.assetKey); if (p.confidence === 'authored' || p.confidence === 'high') nEmotionAuthored++; else nEmotionDerived++; }
    if (nd.audio.length) nAudioNodes++;
    for (const a of nd.audio) { audioKeys.add(a.bus + ':' + a.cue); if (a.bus === 'Sfx') nSfx++; }
    if (nd.condition) { nConditions++; if (nd.kindId === 8) nCondMarkers++; if (nd.condition.gate === 'real') nCondWired++; else nCondUnwired++; }
    if (nd.menu) {
      nMenus++;
      if (nd.menu.options.some(op => op.resumeLeavesScene)) nCrossResumeMenus++;
      if (nIdx < br.nodes.length - 1) nDeadAfterMenu += br.nodes.length - 1 - nIdx;
      for (const op of nd.menu.options) {
        nOptions++;
        nOutcome[op.outcome] = (nOutcome[op.outcome] || 0) + 1;
        if (op.thin) nThin++;
        if (op.cosmetic) nCosmetic++;
        if (op.returnsToMenu) nReopen++;
        if (op.badge) nBadge[op.badge] = (nBadge[op.badge] || 0) + 1;
        for (const it of op.intents) nIntent[it] = (nIntent[it] || 0) + 1;
        if (op.intents.length === 1 && op.intents[0] === 'otochenie') nOtochenie++;
      }
    }
  });
}
const missingPor = [...porKeys].filter(k => !fs.existsSync(PROJ + '/Resources/Rezonance/art/por/' + k + '.png')).sort();
const missingBg = [...bgKeys].filter(k => !fs.existsSync(PROJ + '/Resources/Rezonance/art/bg/' + k + '.png')).sort();

const editorQueue = [
  {
    q: 'Локации: ' + unmappedLoc.length + ' сцен без локации. ' + Object.keys(SCENE_LOC).length + ' из ' + scenes.length + ' размечено; 8 сцен помечены confidence=low — их надо подтвердить или исправить (поле location.note). Вариант состояния (ночь/тревога/разгром) задан руками только для ' + outScenes.filter(s => s.location.variantSource === 'authorial').length + ' сцен, ещё для ' + variantSuggested.length + ' он лишь предложение: ' + variantSuggested.slice(0, 10).join(', ') + ' — в ключ ассета он не внесён, фон идёт в базовом варианте.',
    why: 'фон = локация, а не заголовок ветки; текущий импортёр генерирует bg по слагам сцен и получает 63 разных фона вместо ~40 реальных мест'
  },
  {
    q: 'Эмоции: бриф (ремарку способа) имеют ' + nLinesWithBrief + ' реплик из ' + nSpokenLines + ' говорящих строк. Из ' + (nEmotionAuthored + nEmotionDerived) + ' ссылок на портрет лицо по ремарке или по авторской пометке — ' + nEmotionAuthored + ', на базовом лице — ' + nEmotionDerived + '. Разбивка ремарок: ' + Object.entries(nDelivery).map(([k, v]) => k + ' ' + v).join(', ') + '.',
    why: 'ремарка «текст на чипе» или «через плечо» не описывает лицо: узлы с deliveryKind=channel/thought/posture/beat требуют не портрета, а решения — оверлей устройства, поза, базовое лицо. Расобрать флаги face-from-base:* и emotion:weak-heuristic;dictionary=PortraitEmotionResolver'
  },
  { q: 'Голоса без имени: ' + nAmbientLines + ' реплик у спикеров, которых нет в CAST (' + Object.entries(ambLabels).sort((a, b) => b[1] - a[1]).slice(0, 8).map(([k, v]) => k + ' ' + v).join(', ') + '). Портрета им документ не выдаёт — на сцене висят собеседники из кадра.', why: 'или это фоновые голоса (тогда нужен только Voice-бус и плашка имени), или это повторяющиеся персонажи, которым нужен портрет и место в RESONANCE_CHARACTER_CARDS' },
  { q: 'Внекадровые говорящие (SOLO_PRESENCE): ' + nSoloLines + ' реплик поставлены как обращение к игроку — без фокуса, без поворота к NPC, без портрета и без арт-запроса. Сейчас это только РЕМ (' + (ambLabels['РЕМ'] || 0) + ' реплик).', why: 'карточка СОБЕСЕДНИКА §11.2/§11.3: окружающие его реплику не слышат, поэтому любая постановка контакта с NPC в кадре была бы объективным подтверждением присутствия; правило живёт в таблице SOLO_PRESENCE' },
  { q: 'Выборы: ' + nThin + ' опций дают ветку короче 5 узлов, ' + nCosmetic + ' опций не дают ни одного уникального узла (весь их текст виден и с других пунктов).', why: 'это список «пустых» выборов — тот же бэклог V9-1, но измеренный по графу' },
  { q: 'Выборы, которые возвращают то же самое меню: ' + nReopen + ' — в текущем импорте таких нет, каждая развилка проходится один раз. Если сценарий добавит «переспроси», движок обязан различать повтор: он и так пишет chosen.<optionId> и chosen.<menuId>=индекс, на это и надо навешивать условие.', why: 'условные вставки «если спросите ещё раз» пока нечем выразить в тексте акта' },
  { q: 'Условия: ' + nConditions + ' узлов (маркеров «Условие» — ' + nCondMarkers + '), и НИ ОДНО (реальных выражений — ' + nCondWired + ') не является условием: импортёр записал в act1.json expr="true" для всех ' + nConditions + '. Значит каждая условная вставка печатается при любом прохождении ветки, а proposedStateKey не проверяется.', why: 'в акте есть ветки «если спросили раньше» и «если не заплатили»; сейчас игрок прочитывает оба исхода подряд. Это первый кандидат на починку импорта: имена состояний надо утвердить и завести в VNConditionBindings' },
  { q: 'Музыка: ' + Object.keys(MUSIC_BY_SCENE).length + ' сцен распределены по ' + new Set(Object.values(MUSIC_BY_SCENE)).size + ' кью (включая намеренное none). Звуков в исходном тексте не было ни одного — это слой, придуманный здесь.', why: 'вопрос №5 к Редактору из отчёта по движку' },
  { q: 'Фон: документ просит ' + bgKeys.size + ' ключей, на диске есть ' + (bgKeys.size - missingBg.length) + ', нет — ' + missingBg.length + ' (старые плейсхолдеры названы по слагам сцен, их ' + scenes.length + '). Портретов: ' + porKeys.size + ' комбинаций, не хватает ' + missingPor.length + '; нарисован только neutral для 11 персонажей.', why: 'арту нужны списки — они в assetRequests: сначала 30 локаций, потом эмоции по частоте из assetRequests.portraits' },
  { q: 'INTENT у всех ' + nOptions + ' опций проставлен машиной по словарю из ' + INTENT_RULES.length + ' меток; без класса осталось ' + nOtochenie + ' (' + Math.round(100 * nOtochenie / nOptions) + '%). Ни одна метка не утверждена драматургически.', why: 'игрок видит следствие выбора; без правки руками теги — только гипотеза' },
  { q: 'Из ' + nOptions + ' опций магистралью не является ни одна (' + (nOutcome['mainline'] || 0) + '): любая уводит в отходняк и возвращается. Но ' + (nOutcome['scene-advance'] || 0) + ' из них всё-таки двигают сцену — возврат лежит за её краем; ' + (nOutcome['converged'] || 0) + ' сходятся внутри сцены, ' + (nOutcome['next-choice'] || 0) + ' приводят к другому выбору раньше возврата, ' + (nReopen || 0) + ' открывают то же меню. ' + Object.keys(nBadge).length + ' значков в BADGES — предложение, как это показать в меню.', why: 'выбор, который сходится внутри сцены, меняет только объём прочитанного до возврата — это надо либо принять как жанр, либо перестроить часть меню в настоящие развилки' },
  { q: 'Разбор графа по исходам: ' + Object.entries(nOutcome).map(([k, v]) => k + ' — ' + v).join(', ') + (nOutcome['loop'] ? '. Внутри есть loop: обход возвращается в уже прочитанную точку, игрок читает тот же текст второй раз (пример — act1.sdelka-kotoraya-mozhet-zakonchitsya-nichem.zakhvat-zalozhnitsy, пункты 4 и 5)' : '. loop в этой сборке — 0: ссылки назад (акт «Сделка», захват заложницы) движок разворачивает pop’ом стека и в новый текст не возвращается'), why: 'обратные ссылки внутри той же сцены — риск повторного чтения; правится в тексте (бэклог V9-1), в документе посчитано как есть' },
  { q: 'Сцена кончается выбором: у ' + nCrossResumeMenus + ' из ' + nMenus + ' меню ветка возврата лежит в ПЕРВОЙ ветке следующей сцены. Движок на pop стека делает SetBranch и SceneChanged, то есть после отходняка назад в эту сцену не вернуть. Этим опциям теперь проставлено resumeLeavesScene/closesScene=true.', why: 'без этого поля документ обещал бы «выбор и возврат в ту же сцену», а игрок получил бы скачок локации, музыки и кадра посреди реплики' },
  { q: 'Недосягаемый текст: ' + nDeadAfterMenu + ' узлов стоят в той же ветке ПОСЛЕ своего меню. Движок из пункта уходит в targetBranchId и в ветку меню не возвращается — эти строки не читает никто.', why: 'или узлы надо переносить в ветку возврата, или одна из опций должна вести в них; сейчас это потерянный контент внутри акта' },
];

const assetRequests = {
  backdrops: [...bgKeys].sort().map(k => ({ key: k, exists: fs.existsSync(PROJ + '/Resources/Rezonance/art/bg/' + k + '.png') })),
  portraits: [...porKeys].sort().map(k => ({ key: k, exists: fs.existsSync(PROJ + '/Resources/Rezonance/art/por/' + k + '.png') })),
  audio: [...audioKeys].sort().map(k => ({ key: k }))
};

const contractGaps = [
  'VNStageCueRow не имеет полей для intent/outcome/relationship — семантика выборов лежит в новом слое menu.options, движок его пока не читает',
  'FlagLedger пишет chosen.<optionId>; семантических ключей (irena.trust) нет — relationshipProposals требуют нового поля в VNGameState',
  'IVNEmotionResolver берёт эмоцию из брифа; авторская эмоция из этого документа должна приходить через VNStageCueRow (поле emotion ещё не введено, есть только portraits)',
  'VNSpeakerMap.defaultSlot = None у 6 персонажей — здесь слоты заданы авторски, надо перенести в ассет',
  'молчащий собеседник рисуется вторым портретом — Presentation ждёт массив portraits, но HideAllPortraits сейчас только у мини-игр',
  'раскладка по слотам (slotBasis, переполнение кадра) существует только в документе: VNStageCueRow принимает уже проставленные PortraitRef.slot, авторезолвера слотов в движке нет',
  'у 1393 узлов portraits пуст — движок трактует это как «кадр не меняется»; если Consumer прочтёт пустой список как «спрятать всех», ремарки погасят сцену. Поле portraitMode введено, чтобы это было непереводимо',
  'bg_ключи в движке сейчас равны слагам сцен; документ предлагает ключи по локациям — нужен переходный маппинг в AssetLibrary, иначе все фоны уйдут в плейсхолдер',
  'stage.focus / talkingTo / overlay / models / portraitMode в контракта нет: VNStageCues принимает только backdropKey, portraits[], audio[], hideAllPortraits. Всё остальное — постановочный слой, для него нужен либо расширенный VNStageCueRow, либо отдельный потребитель оверлея',
];

const sha = crypto.createHash('sha256').update(fs.readFileSync(SOURCE_MD)).digest('hex').slice(0, 16);
const shaAct = fs.readFileSync(PROJ + '/Reports/act1_json_fingerprint.txt', 'utf8').trim();

const meta = {
  format: 'rezonance.act1.unity/1',
  version: 'V1',
  generated: new Date().toISOString().slice(0, 16).replace('T', ' '),
  generator: 'vn_unity_doc.cjs',
  textSource: 'Resonance_ACT_1_Readable_V9.md',
  textSourceSha256_16: sha,
  importedData: 'Resources/Rezonance/data/act1.json',
  importedFingerprint: shaAct,
  engineContract: 'Assets/Rezonance/ARCHITECTURE.md (VNStageCueRow / PortraitRef / AudioCue / VNMenuOption)',
  whatThisIs: [
    'Это Акт I в формате, который ест Unity: JSON без полиморфизма, плоские массивы, ключи-строки.',
    'Это постановочный документ, а не рантайм-пакет: рантайм по-прежнему читает Resources/Rezonance/data/act1.json (5 МБ, без текста) плюс ru.csv; здесь к тем же id добавлены ремарка, фон, лицо, звук и смысл выбора. Текст узлов дублируется намеренно, чтобы документ читался сам по себе.',
    'Каждый узел несёт не только текст, но и постановку: фон, локацию, кто в кадре, какое лицо, какой звук, сколько держим.',
    'Каждая опция меню несёт следствие: продвигает ли она сцену, возвращает ли то же меню, даёт ли уникальный контент, что это за ход по-человечески (вопрос/флирт/починка контакта/давление) и что он должен изменить в отношениях.',
    'Всё, что посчитано машиной, помечено confidence и basis. Всё, что не согласовано, лежит в editorQueue и contractGaps — в сборку это не идёт без правки руками.'
  ],
  howToRead: [
    'scenes[].location / .sound / .cast — уровень сцены (включается на первом узле, гасится на последнем).',
    'scenes[].branches[].stage — перебивка внутри сцены (кто в кадре, вариант фона).',
    'Персонаж, названный по имени в тексте узла, попадает в кадр даже в ремарке и даже если в ветке у него нет ни одной реплики (emotionBasis=«именован в тексте этого узла»). Молчащий собеседник без имени в этом узле остаётся в stage.models.',
    'scenes[].branches[].nodes[] — один узел = одна строка файла; поля stage/audio/timing/condition/menu — то, что делает реплику кадром.',
    'stage.portraits пустой (portraitMode=inherit) — это НЕ «убрать всех»: движок подхватывает портреты только непустым списком (VNStageOverlay.Merge), кадр остаётся с предыдущего узла. Гасит всех только portraitMode=hide-all.',
    'forkMap.menus[] — все 111 решений целиком, со сводкой «что будет после». branchIndex — чем ветка связана с соседями. stateDependencies — что от чего зависит.',
    'editorQueue — список вопросов к Редактору по убыванию цены ошибки. assetRequests — что просить у художника и у звукооператора.'
  ],
  vocabulary: {
    emotions: EMOTIONS,
    portraitSlots: SLOTS,
    nodeKinds: KIND_NAME,
    speakerRoles: ROLE_NAME,
    audioBuses: ['Master', 'Music', 'Ambience', 'Sfx', 'Voice'],
    outcomes: { mainline: 'пункт выводит на магистраль (продвигает сцену)', converged: 'пункт сходится с другими пунктами этого же меню на ветке возврата', 'scene-advance': 'после пункта группа уходит в следующую сцену', 'menu-reopens': 'пункт возвращает то же меню (переспрос)', 'next-choice': 'пункт приводит к другому выбору раньше, чем к магистрали', 'act-end': 'конец акта', loop: 'обход вернулся в уже посещённую точку — текст читается дважды (находка уровня сценария, не документа)', 'broken-link': 'ссылка битая', cap: 'упёрлось в лимит обхода', 'no-resume': 'у меню нет ветки возврата (движок возьмёт следующую ветку)' },
    intents: Object.fromEntries(INTENT_RULES.map(r => [r[0], r[2]])),
    badges: Object.fromEntries(BADGES.map(b => [b[0], b[2]])),
    deliveryKinds: Object.fromEntries([
      ['face', 'ремарка называет лицо — берем портрет'],
      ['voice', 'сила голоса — портрет по слову ремарки, плюс микс'],
      ['tempo', 'темп подачи — влияет на скорость печати'],
      ['posture', 'поза: разворот/взгляд, лицо остаётся базовым'],
      ['addressee', 'ремарка называет, кому говорят, а не как'],
      ['presence', 'в тексте назван человек, но носитель строки это отрицает: портрет не скрываем, модель в кадре'],
      ['beat', 'действие внутри реплики: нужен кадр/модель, не эмоция'],
      ['channel', 'строка через носитель: оверлей устройства, портрет скрыт'],
      ['thought', 'внутренний голос: озвучки и лица нет'],
      ['none', 'ремарки нет: базовое лицо персонажа'],
      ['unparsed', 'словарь ремарку не разобрал: базовое лицо, требует правки']
    ]),
    confidence: { authored: 'решение человека', high: 'из брифа говорящего в тексте', medium: 'из таблицы/базового лица', low: 'эвристика, требует проверки', missing: 'не размечено вовсе' }
  },
  counts: {
    scenes: outScenes.length, branches: outScenes.reduce((a, s) => a + s.counts.branches, 0),
    nodes: nNodes, spokenLines: nPortraits, menus: nMenus, options: nOptions,
    conditions: nConditions, conditionWithExpr: nCondWired, conditionAlwaysPassing: nCondUnwired, conditionMarkers: nCondMarkers,
    outcomeByOption: nOutcome,
    spokenLinesWithBrief: nLinesWithBrief, ambientLinesWithoutPortrait: nAmbientLines,
    menusResumingIntoNextScene: nCrossResumeMenus, nodesAfterMenuInSameBranch: nDeadAfterMenu,
    locations: new Set(outScenes.map(s => s.location.locId)).size,
    backdropKeys: bgKeys.size, portraitKeys: porKeys.size, audioKeys: audioKeys.size,
    nodesWithAudio: nAudioNodes, sfxPlays: nSfx,
    emotionByBriefOrAuthor: nEmotionAuthored, emotionByDefaultOrHeuristic: nEmotionDerived,
    intentWithoutClass: nOtochenie, intentByClass: nIntent, badgeByOption: nBadge, deliveryByKind: nDelivery
  },
  editorQueue, contractGaps, assetRequests,
  artStatusNote: 'exists=true только для плейсхолдеров, сгенерированных импортёром по старым ключам. Реальные арты из ART_MANIFEST_V1.md называются иначе и в этот документ ещё не вшиты.'
};

const document = {
  meta,
  characters: CAST,
  ambientSpeakers: (function () {
    const seen = {};
    for (const sc of scenes) for (const br of sc.branches) for (const nd of br.nodes || []) {
      if (nd.speaker && !CAST_BY_LABEL[nd.speaker]) {
        const k = nd.speaker;
        seen[k] = seen[k] || { label: k, role: ROLE_NAME[nd.role], nameKey: 'name.' + slugOf(k), lines: 0, scenes: new Set() };
        seen[k].lines++; seen[k].scenes.add(sc.id.replace('act1.', ''));
      }
    }
    return Object.values(seen).map(s => ({ ...s, scenes: [...s.scenes].sort(), portrait: false,
      note: /^ВЫ$/i.test(s.label) ? 'сам игрок от первого лица: портрета игрока в новелле нет по определению, только табличка "Вы"'
        : SOLO_PRESENCE[s.label] ? SOLO_PRESENCE[s.label] + ': только табличка имени, портрета и арта нет'
        : 'амбиентный голос: только табличка имени, портрета нет' })).sort((a, b) => b.lines - a.lines);
  })(),
  locations: LOC,
  music: { cues: MUSIC_NOTES, byScene: MUSIC_BY_SCENE },
  scenes: outScenes,
  glossary,
  forkMap: {
    menus: MENU_ANALYSIS.map(m => ({
      nodeId: m.nodeId, sceneTitle: m.sceneTitle, branchId: m.branchId, prompt: m.prompt,
      resumeBranchId: m.resumeBranchId, resumeIsAnOption: m.highwayIsOption,
      conditionalInsertsHere: m.conditionalInserts, afterResume: m.afterResume,
      options: m.options.map(op => {
        const a = op.__analysis || {};
        return { id: op.id, label: op.label, targetBranchId: op.targetBranchId, targetTitle: a.targetTitle, outcome: a.outcome, advances: a.advances, returnsToMenu: a.returnsToMenu, badge: a.badge, badgeSecondary: a.badgeSecondary || '', isQuestion: (a.intents || []).some(i => i === 'vopros' || i === 'povtor'), closesScene: a.closesScene, resumeLeavesScene: !!a.resumeLeavesScene, digressionNodes: a.digressionNodes, exclusiveNodes: a.exclusiveNodes, thin: a.thin, cosmetic: a.cosmetic, intents: a.intents, unlocks: (a.unlocks || []).map(u => u.nodeId) };
      })
    })),
    branchIndex: (function () {
      const idx = [];
      for (const sc of scenes) for (const br of sc.branches || []) {
        const incoming = [];
        for (const m of MENU_ANALYSIS) for (const op of m.options) if (op.targetBranchId === br.id) incoming.push({ menu: m.nodeId, option: op.id, label: op.label });
        idx.push({
          branchId: br.id, sceneId: sc.id, title: br.title, nodes: (br.nodes || []).length,
          isOptionBranch: incoming.length > 0, isHighway: !incoming.length,
          resumeTo: menuResumeOfBranch(br), incomingCount: incoming.length,
          speakers: [...new Set((br.nodes || []).map(n => CAST_BY_LABEL[n.speaker]).filter(Boolean))],
          hasMenu: (br.nodes || []).some(n => n.kind === 7), hasMiniGame: (br.nodes || []).some(n => n.kind === 9)
        });
      }
      return idx;
    })(),
    stateDependencies: CONDITION_LINKS
  }
};

function menuResumeOfBranch(br) {
  // куда уходит поток, когда магистраль этого места заканчивается
  if (br.__branchIndex === 0 && br.__scene.branches[0] === br) {
    const m = (br.nodes || []).find(n => n.kind === 7);
    if (m) return menuResume(m);
  }
  const m2 = (br.nodes || []).find(n => n.kind === 7);
  if (m2) return menuResume(m2);
  const nb = nextBranch(br);
  return nb ? nb.id : (firstBranchOfNextScene(br.__scene) ? firstBranchOfNextScene(br.__scene).id + ' (след. сцена)' : 'конец акта');
}

// ─────────────────────────────────────────────────────────────
// 13. Запись: узлы — по строке, чтобы файл можно было грепать и дифкать
// ─────────────────────────────────────────────────────────────
function ascii(str) {
  // структурные переводы строк остаются как есть: экраним только не-ASCII внутри строк,
  // иначе JSON.parse спотыкается об «\u000a» там, где был настоящий перенос
  return str.replace(/[^\x20-\x7E\n]/g, ch => '\\u' + ch.charCodeAt(0).toString(16).padStart(4, '0'));
}
function J(x) { return ascii(JSON.stringify(x)); }

function serialize() {
  const L = [];
  L.push('{');
  L.push('  "meta": ' + ascii(JSON.stringify(meta, null, 2)) + ',');
  L.push('  "characters": ' + J(CAST) + ',');
  L.push('  "ambientSpeakers": ' + J(document.ambientSpeakers) + ',');
  L.push('  "locations": ' + J(LOC) + ',');
  L.push('  "music": ' + J(document.music) + ',');
  L.push('  "scenes": [');
  document.scenes.forEach((sc, si) => {
    const branches = sc.branches; delete sc.branches;
    L.push('    ' + J(sc).slice(0, -1) + ',"branches": [');
    branches.forEach((br, bi) => {
      const nodes = br.nodes; delete br.nodes;
      L.push('      ' + J(br).slice(0, -1) + ',"nodes": [');
      nodes.forEach((nd, ni) => {
        delete nd.__branch; delete nd.__nodeIndex;
        L.push('        ' + J(nd) + (ni < nodes.length - 1 ? ',' : ''));
      });
      br.nodes = nodes;
      L.push('      ]}' + (bi < branches.length - 1 ? ',' : ''));
    });
    sc.branches = branches;
    L.push('    ]}' + (si < document.scenes.length - 1 ? ',' : ''));
  });
  L.push('  ],');
  L.push('  "glossary": ' + J(glossary) + ',');
  L.push('  "forkMap": ' + J(document.forkMap));
  L.push('}');
  return L.join('\n');
}

// чистим служебные поля до сериализации узлов
for (const sc of document.scenes) for (const br of sc.branches || []) for (const nd of br.nodes) delete nd.__branch;

const text = serialize();
if (!DRY) fs.writeFileSync(OUT, text, 'utf8');
const stat = Buffer.byteLength(text, 'utf8');
console.log('OK ' + (DRY ? '(dry)' : OUT) + ' · ' + (stat / 1048576).toFixed(2) + ' MB · ' + text.split('\n').length + ' строк');
console.log(JSON.stringify(meta.counts, null, 1));
console.log('отсутствующих фонов: ' + missingBg.length + ' · портретов: ' + missingPor.length);
console.log('сцен без локации: ' + unmappedLoc.length + (unmappedLoc.length ? ' -> ' + unmappedLoc.join(', ') : ''));
const noMusic = scenes.map(s => s.id.replace('act1.', '')).filter(slug => MUSIC_BY_SCENE[slug] === undefined);
const noLoc = scenes.map(s => s.id.replace('act1.', '')).filter(slug => SCENE_LOC[slug] === undefined);
console.log('без музыки: ' + (noMusic.join(', ') || '—'));
console.log('без локации: ' + (noLoc.join(', ') || '—'));
const badTargets = [];
for (const m of MENU_ANALYSIS) for (const op of m.options) if (!branchById.get(op.targetBranchId)) badTargets.push(op.id);
console.log('битых ссылок опций: ' + badTargets.length + (badTargets.length ? ' -> ' + badTargets.slice(0, 5).join(', ') : ''));
const outcomeTally = {};
for (const m of MENU_ANALYSIS) for (const op of m.options) { const a = op.__analysis || {}; outcomeTally[a.outcome] = (outcomeTally[a.outcome] || 0) + 1; }
console.log('исходы опций:', JSON.stringify(outcomeTally));
const deliveryNodes = [];
for (const sc of scenes) for (const br of sc.branches) for (const nd of br.nodes || []) if (nd.delivery) deliveryNodes.push(nd);
const deliveryMatched = deliveryNodes.filter(nd => emotionFromDelivery(nd.delivery));
console.log('реплик с брифом: ' + deliveryNodes.length + ' · распознано эмоций: ' + deliveryMatched.length);
const unmatchedDeliveries = {};
for (const nd of deliveryNodes) if (!emotionFromDelivery(nd.delivery)) unmatchedDeliveries[nd.delivery] = (unmatchedDeliveries[nd.delivery] || 0) + 1;
const topUnmatched = Object.entries(unmatchedDeliveries).sort((a, b) => b[1] - a[1]).slice(0, 30);
console.log('брифов без эмоционального токена: ' + Object.keys(unmatchedDeliveries).length + ' уникальных (это норма: носитель строки не описывает лицо); топ-10: ' + topUnmatched.slice(0, 10).map(x => x[0] + '×' + x[1]).join(', '));
const condMarkers = scenes.reduce((a, sc) => a + sc.branches.reduce((x, br) => x + br.nodes.filter(n => n.kind === 8).length, 0), 0);
const gated = scenes.reduce((a, sc) => a + sc.branches.reduce((x, br) => x + br.nodes.filter(n => n.conditionExpr).length, 0), 0);
console.log(' маркеров условия: ' + condMarkers + ' · узлов под условием: ' + gated);
const intentTally = {};
const unclassifiedLabels = [];
for (const m of MENU_ANALYSIS) for (const op of m.options) {
  const a = op.__analysis || {};
  for (const it of a.intents || []) intentTally[it] = (intentTally[it] || 0) + 1;
  if ((a.intents || []).length === 1 && a.intents[0] === 'otochenie') unclassifiedLabels.push(op.label);
}
console.log('меток без класса (otochenie): ' + unclassifiedLabels.length);
console.log('intents:', JSON.stringify(intentTally));
if (!DRY) { JSON.parse(text); console.log('JSON.parse: OK'); }
