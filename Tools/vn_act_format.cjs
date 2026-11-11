// REZONANCE — единственный словарь формата движка v2.
//
// Зачем он отдельным файлом: спецификация (Docs/ACT_FORMAT_V2.md §5, §7, §8) закрытыми списками
// держит kind, эмоции, слоты, режимы лица, артикуляции и теги разметки. До появления этого модуля
// эти списки жили внутри генератора, и валидатору пришлось бы переписывать их второй раз — а две
// копии всегда расходятся тихо и ровно тогда, когда проверка должна была поймать поломку. Теперь
// и генератор (`vn_act_build.cjs`), и валидатор (`vn_act_validate.cjs`) берут слова отсюда, и
// расхождение между «что можно писать» и «что проверяется» стало структурно невозможным.
//
// Правка здесь = правка формата: поднимать значение можно только вместе с §14 спеки.
'use strict';

// §5: восемь слов kind. Внутренние kind движка 3 и 4 оба становятся Line — роль различается полем
// speaker.role, а не номером.
const KIND_WORDS = ['Line', 'Remark', 'Narration', 'Menu', 'Conditional', 'MiniGame', 'ScreenText', 'End'];

// §8: словарь эмоций закрыт приказом Редактора (16 значений, PortraitEmotionResolver.EmotionNames).
// Файл не имеет права придумывать новый ключ: неизвестная эмоция = E-EMOTION-UNKNOWN.
const EMOTIONS = ['neutral', 'soft', 'angry', 'sad', 'smile', 'happy', 'surprised', 'serious', 'thinking',
  'mocking', 'worried', 'tense', 'cold', 'calm', 'tired', 'blank'];

const ROLES = ['Character', 'Player', 'InnerVoice', 'Ambient', 'System', 'Unknown'];
const SLOTS = ['None', 'FarLeft', 'Left', 'Center', 'Right', 'FarRight'];
const BUSES = ['Master', 'Music', 'Ambience', 'Sfx', 'Voice'];

// §8: face.mode. auto = движок сам решает по slot из characters[].
const FACE_MODES = ['set', 'inherit', 'hide-all', 'auto'];

// §4: куда в строке цепляется звук.
const CUE_AT = ['start', 'char', 'end'];

// §4: backdrop принимает только inherit либо id локации из реестра.
const BACKDROP_INHERIT = 'inherit';

// §6: чем может быть лицо того, кого игрок ещё не опознал.
const REVEAL_BEFORE_FACE = ['silhouette', 'none', 'placeholder'];
const REVEAL_MATCH = ['nodeReached', 'flagSeen', 'chosen', 'sceneSeen'];

// §7: белый список разметки. Всё, чего нет здесь, — E-MARKUP-UNKNOWN.
// max: предельное значение числового параметра, budget — суммарный бюджет на строку (секунды).
const MARKUP = {
  '[[': { close: ']]', note: 'ремарка/шёпот' },
  '<c': { hex: true, note: 'цвет, только #rrggbb' },
  '<b': { note: 'жирное' },
  '<i': { note: 'курсив' },
  '<u': { note: 'подчёркивание' },
  '<s': { note: 'зачёркивание' },
  '<size': { range: [50, 250], note: 'кегль' },
  '<mono': { note: 'экранные буквы' },
  '<shake': { range: [0.05, 2.0], note: 'секунд' },
  '<glitch': { range: [1, 8], note: 'разрывов' },
  '<pause': { max: 5, budget: 5, note: 'секунды суммарно на строку' },
  '<sfx': { ref: 'cue', note: 'звук на этом символе' },
  '<ruby': { note: 'одно слово' },
};

// §7 п.2: `<pause>` разрешено писать в миллисекундах.
const PAUSE_BUDGET_SECONDS = 5;

// §17 п.5: сайдкар обязан оставаться читаемым.
const STAGE_SIZE_LIMIT_KIB = 200;
const STAGE_FORMAT = 'rezonance.stage/1';

// Поля, которые формат вообще знает (E-FORMAT на неизвестное, §2 п.3).
// Ключи — уровень схемы, значения — разрешённые имена.
const FIELDS = {
  index: ['format', 'startAct', 'acts'],
  indexAct: ['id', 'dir', 'title', 'order', 'enabled', 'contentSha', 'scenes'],
  act: ['format', 'id', 'title', 'titleKey', 'engine', 'source', 'glossary', 'locations', 'effects',
    'audioCues', 'miniGames', 'characters', 'states', 'scenes'],
  engine: ['minFormat', 'optional'],
  source: ['name', 'versionLabel', 'sha256'],
  glossary: ['id', 'term', 'definition', 'termKey'],
  location: ['id', 'backdropKey', 'ambience', 'defaultFx'],
  effect: ['id', 'kind', 'intensity', 'note'],
  audioCue: ['id', 'bus', 'resource', 'loop', 'defaultVolume', 'note'],
  miniGame: ['id', 'kind', 'titleKey'],
  character: ['id', 'nameKey', 'voiceKey', 'labels', 'slot', 'faceRule', 'reveal'],
  reveal: ['before', 'after'],
  revealBefore: ['label', 'face', 'voiceHint'],
  revealAfter: ['match', 'id'],
  state: ['id', 'kind', 'values', 'default', 'tiers', 'note'],
  tier: ['name', 'min'],
  sceneList: ['id', 'title', 'file'],
  scene: ['id', 'title', 'location', 'openingFx', 'branches'],
  branch: ['id', 'title', 'nodes'],
  node: ['id', 'kind', 'speaker', 'text', 'delivery', 'face', 'backdrop', 'fx', 'sfx', 'type', 'hold',
    'screenText', 'stateWrites', 'condition', 'goto', 'options', 'minigame'],
  speaker: ['voice', 'labelKey', 'labelRaw', 'reveal', 'role'],
  face: ['emotion', 'slot', 'mode', 'portrait'],
  sfx: ['at', 'index', 'cue', 'volume'],
  type: ['speed', 'instantIfSet'],
  condition: ['expr', 'raw', 'binding'],
  goto: ['branch', 'menu', 'resume'],
  // Пункт меню: flow - одна из четырёх дорог (advance | return | submenu | back), marker - срезанная
  // авторская скобка, badge - значок из закрытого словаря vn_choice_semantics. returnsToMenu остаётся
  // для файлов, собранных до скобок, backToParent - то же для «назад».
  option: ['id', 'label', 'branch', 'outcome', 'writes', 'flow', 'marker', 'badge', 'returnsToMenu',
    'backToParent'],
};

// §17: форма сайдкара. Неизвестная секция или поле = E-STAGE-FORMAT.
const STAGE_FIELDS = {
  root: ['format', 'act', 'skeleton', 'states', 'effects', 'scenes', 'branches', 'lines', 'choices', 'conditions', 'reveal'],
  state: FIELDS.state,
  tier: FIELDS.tier,
  // Реестр эффектов акт получает только из сайдкара: ни текст, ни постановочный документ fx не
  // выводят (§9), а ссылка на необъявленный fx была бы выдумкой (§10).
  effect: FIELDS.effect,
  scene: ['id', 'location', 'openingFx', 'note'],
  branch: ['id', 'backdrop', 'face', 'fx', 'note'],
  line: ['id', 'from', 'to', 'face', 'backdrop', 'fx', 'sfx', 'markup', 'delivery', 'screenText',
    'stateWrites', 'hold', 'note'],
  // badge/flow перекрывают срез строки: сайдкар - это решение автора, а скобка в тексте только намёк.
  // marker в сайдкаре не нужен: он живёт в читаемом тексте, и выдумывать его здесь незачем.
  choice: ['id', 'outcome', 'writes', 'note', 'badge', 'flow'],
  condition: ['id', 'expr', 'why'],
  reveal: ['id', 'before', 'after', 'note'],
  face: ['emotion', 'slot', 'mode', 'portrait'],
  sfx: ['at', 'index', 'cue', 'volume'],
};

const set = (arr) => new Set(arr);

module.exports = {
  KIND_WORDS, EMOTIONS, ROLES, SLOTS, BUSES, FACE_MODES, CUE_AT, BACKDROP_INHERIT,
  REVEAL_BEFORE_FACE, REVEAL_MATCH, MARKUP, PAUSE_BUDGET_SECONDS,
  STAGE_SIZE_LIMIT_KIB, STAGE_FORMAT, FIELDS, STAGE_FIELDS,
  KIND_SET: set(KIND_WORDS), EMOTION_SET: set(EMOTIONS), ROLE_SET: set(ROLES), SLOT_SET: set(SLOTS),
  BUS_SET: set(BUSES), FACE_MODE_SET: set(FACE_MODES), CUE_AT_SET: set(CUE_AT),
};
