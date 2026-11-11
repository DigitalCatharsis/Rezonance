// REZONANCE - does Resonance_ACT_1_UNITY_V1.json obey the contract the engine code actually implements?
//   node vn_doc_conformance.cjs                       -> whole act
//   node vn_doc_conformance.cjs act1.signal ...       -> additionally dump raw samples for these scene ids
// Read-only. Vocabulary (node kinds, slots, buses, emotions, speaker roles) is parsed out of the engine
// sources on every run, and the character ids come from the live VNSpeakerMap.asset - so a green run means
// "the engine can read this file", not "my generator agrees with itself".
const fs = require('fs');
const path = require('path');

const P = require('./paths.cjs');
const DOC = P.DOC;
const PROJECT = P.ROOT;
const CORE = path.join(PROJECT, 'Assets/Rezonance/Runtime/Core');
const MAP = path.join(PROJECT, 'Assets/Rezonance/Data/VNSpeakerMap.asset');

function enumNames(file, name) {
  const src = fs.readFileSync(path.join(CORE, file), 'utf8');
  const body = src.match(new RegExp('enum\\s+' + name + '\\b[^{]*\\{([\\s\\S]*?)\\n\\s*\\}'));
  if (!body) throw new Error('enum ' + name + ' not found in ' + file);
  const list = body[1].split('\n')
    .map(l => (l.match(/^\s*([A-Za-z_][\w]*)\s*=\s*(\d+)/) || l.match(/^\s*([A-Za-z_][\w]*)\s*,?\s*$/) || [])[1])
    .filter(Boolean);
  return list;
}
const asSet = (l) => new Set(l);

const KIND_LIST = enumNames('VNEnums.cs', 'VNNodeKind');        // explicit 0..12, array index == kindId
const KINDS = asSet(KIND_LIST);
const SLOTS = asSet(enumNames('VNEnums.cs', 'PortraitSlot'));
const BUSES = asSet(enumNames('VNEnums.cs', 'VNAudioBus'));
const ROLES = asSet(enumNames('VNEnums.cs', 'VNSpeakerRole'));

// emotions the portrait resolver will accept before it silently falls back to "neutral"
const resolver = fs.readFileSync(path.join(PROJECT, 'Assets/Rezonance/Runtime/Presentation/PortraitEmotionResolver.cs'), 'utf8');
const block = resolver.match(/EmotionNames\s*=\s*\{([\s\S]*?)\n\s*\}/);
const EMOTIONS = new Set(block ? block[1].split(',').map(s => s.trim().replace(/^"|"$/g, '')).filter(Boolean) : ['neutral']);

// character ids the live speaker map can resolve
let engineChars = null;
if (fs.existsSync(MAP)) {
  engineChars = new Set();
  for (const m of fs.readFileSync(MAP, 'utf8').matchAll(/^\s*characterId:\s*(\S+)\s*$/gm)) engineChars.add(m[1]);
} else console.log('no VNSpeakerMap.asset at ' + MAP + ' - character check skipped');

// Choice vocabulary, straight out of the module the runtime and the importer both call: tone badges,
// corner marks and the flow keys the author's brackets answer to. Read from the .cs, never from memory.
const SEM = fs.readFileSync(path.join(CORE, 'VNChoiceSemantics.cs'), 'utf8');
const unesc = (s) => s.replace(/\\u([0-9a-fA-F]{4})/g, (m, h) => String.fromCharCode(parseInt(h, 16)));
function constArray(name) {
  const m = SEM.match(new RegExp('string\\[\\]\\s+' + name + '\\s*=\\s*\\{([\\s\\S]*?)\\};'));
  if (!m) throw new Error('array ' + name + ' not found in VNChoiceSemantics.cs');
  return [...m[1].matchAll(/"([a-z_]+)"/g)].map(x => x[1]);
}
const TONE = asSet(constArray('ToneBadges'));
const MARKS = asSet(constArray('CornerMarks'));
const mwBlock = SEM.match(/string\[\]\[\]\s+MarkerWords\s*=\s*new string\[\]\[\][\s\S]*?\{([\s\S]*?)\n\s*\};/);
if (!mwBlock) throw new Error('MarkerWords table not found in VNChoiceSemantics.cs');
const FLOWS = new Set();
const bracketLegend = [];
for (const row of mwBlock[1].split('\n')) {
  const cells = [...row.matchAll(/"([^"]+)"/g)].map(x => unesc(x[1]));
  if (cells.length < 2) continue;
  FLOWS.add(cells[0]);
  bracketLegend.push(cells.slice(1).join('|') + '->' + cells[0]);
}

const TARGETS = process.argv.slice(2);
if (!fs.existsSync(DOC)) { console.error('missing ' + DOC); process.exit(1); }
const doc = JSON.parse(fs.readFileSync(DOC, 'utf8'));

const r = { nodeFields: {}, stageFields: {}, audioFields: {}, optionFields: {}, speakerFields: {},
  emotions: {}, slots: {}, buses: {}, actions: {}, roles: {}, portraitModes: {}, kinds: {}, flows: {}, corners: {} };
const bad = { kind: [], kindId: {}, slot: [], emotion: [], char: [], bus: [], role: [], audio: [], action: [],
  badge: [], badge2: [], flow: [], marker: [], corner: [], cornerFlow: [] };
let unknownBrackets = 0;
const bump = (m, k) => m[k] = (m[k] || 0) + 1;
const samples = {};

for (const scene of doc.scenes) {
  const t = TARGETS.indexOf(scene.id) >= 0;
  if (t) samples[scene.id] = {};
  for (const br of scene.branches) for (const n of br.nodes) {
    for (const f of Object.keys(n)) bump(r.nodeFields, f);
    bump(r.kinds, n.kind);
    if (!KINDS.has(n.kind)) bad.kind.push(n.id + ' kind=' + n.kind);
    if (KIND_LIST[n.kindId] !== n.kind) bump(bad.kindId, n.kind + '/' + n.kindId);
    if (n.speaker && typeof n.speaker === 'object') {
      for (const f of Object.keys(n.speaker)) bump(r.speakerFields, f);
      bump(r.roles, n.speaker.role ?? '(none)');
      if (n.speaker.role && !ROLES.has(n.speaker.role)) bad.role.push(n.id + ' role=' + n.speaker.role);
    }
    if (n.timing) bump(r.kinds, 'timing.hold:' + n.timing.holdSeconds);
    if (n.condition) bump(r.kinds, 'condition:' + Object.keys(n.condition).join('+'));
    const st = n.stage;
    if (st) {
      for (const f of Object.keys(st)) bump(r.stageFields, f);
      bump(r.portraitModes, st.portraitMode || '(none)');
      for (const p of st.portraits || []) {
        const emo = p.emotionId ?? p.emotion;
        bump(r.emotions, emo ?? '(none)');
        bump(r.slots, String(p.slot));
        if (!SLOTS.has(String(p.slot))) bad.slot.push(n.id + ' slot=' + p.slot);
        if (emo && !EMOTIONS.has(emo)) bad.emotion.push(n.id + ' emotion=' + emo);
        const ch = p.characterId ?? p.character;
        if (ch && p.hide !== true && engineChars && !engineChars.has(ch)) bad.char.push(n.id + ' char=' + ch);
      }
      if (t) {
        const s = samples[scene.id];
        if (st.portraitMode === 'hide-all' && !s.hideAll) s.hideAll = JSON.parse(JSON.stringify(st));
        if ((st.portraits || []).some(p => String(p.slot) === 'None') && !s.slotNone) s.slotNone = { id: n.id, portraits: st.portraits };
        if (n.kind === 'MiniGame' && !s.miniGame) s.miniGame = JSON.parse(JSON.stringify({ id: n.id, stage: st, miniGame: n.miniGame, text: n.text }));
      }
    }
    for (const a of n.audio || []) {
      for (const f of Object.keys(a)) bump(r.audioFields, f);
      bump(r.buses, String(a.bus));
      bump(r.actions, String(a.action));
      if (!BUSES.has(String(a.bus))) bad.bus.push(n.id + ' bus=' + a.bus);
      if (!a.cue) bad.audio.push(n.id + ' empty audio cue');
      if (a.action !== 'play' && a.action !== 'stop') bad.action.push(n.id + ' action=' + a.action);
    }
    if (n.menu) for (const o of n.menu.options || []) {
      for (const f of Object.keys(o)) bump(r.optionFields, f);
      if (t && !samples[scene.id].menuShape) samples[scene.id].menuShape = { menu: n.id, resumeBranchId: n.menu.resumeBranchId, option0: o };
      // Словарь выборов: документ не имеет права обещать значок или поток, которых движок не знает.
      if (o.badge !== undefined && !TONE.has(o.badge)) bad.badge.push(n.id + ' badge=' + o.badge);
      if (o.badgeSecondary && !TONE.has(o.badgeSecondary)) bad.badge2.push(n.id + ' secondary=' + o.badgeSecondary);
      if (o.flow !== undefined) {
        bump(r.flows, o.flow);
        if (!FLOWS.has(o.flow)) bad.flow.push(n.id + ' flow=' + o.flow);
      }
      if (o.marker) {
        if (!FLOWS.has(o.marker)) bad.marker.push(n.id + ' marker=' + o.marker);
        if (o.flow && o.marker !== o.flow) bad.marker.push(n.id + ' ' + o.marker + '!=' + o.flow);
      }
      if (o.corner !== undefined) {
        bump(r.corners, o.corner || '(чисто)');
        if (o.corner && !MARKS.has(o.corner)) bad.corner.push(n.id + ' corner=' + o.corner);
        const want = o.flow === 'advance' || !o.flow ? '' : o.flow;
        if (o.flow && o.corner !== want) bad.cornerFlow.push(n.id + ' ' + o.flow + '/' + (o.corner || '(пусто)'));
      }
      if (o.markerUnknown) unknownBrackets++;
    }
  }
}

const scenes = doc.scenes.length;
const nodes = doc.scenes.reduce((a, s) => a + s.branches.reduce((b, br) => b + br.nodes.length, 0), 0);
const head = (o, n = 8) => Object.entries(o).sort((a, b) => b[1] - a[1]).slice(0, n).map(k => k[0] + ':' + k[1]).join(' ');

console.log('формат ' + doc.meta.format + ' · сцены ' + scenes + ' · узлы ' + nodes);
console.log('поля узла:  ' + Object.keys(r.nodeFields).join(' '));
console.log('поля stage: ' + Object.keys(r.stageFields).join(' '));
console.log('поля опции: ' + Object.keys(r.optionFields).join(' '));
console.log('поля audio: ' + Object.keys(r.audioFields).join(' ') +
  '   (движок: bus, cueId, fadeSeconds, loop, stop - импортеру нужны соответствия)');
console.log('speaker:    ' + Object.keys(r.speakerFields).join(' '));
console.log('режимы лиц: ' + head(r.portraitModes));
console.log('эмоции:     ' + head(r.emotions, 20));
console.log('слоты:      ' + head(r.slots));
console.log('шины:       ' + head(r.buses) + ' | действия: ' + head(r.actions));
console.log('роли:       ' + head(r.roles));
console.log('потоки:     ' + head(r.flows) + ' | угловые метки: ' + head(r.corners));
console.log('kind/условия/тайминги: ' + head(r.kinds, 20));
console.log('');
// Вердикт считается, а не печатается: раньше строка всегда говорила «НЕ СООТВЕТСТВУЕТ», и зелёный
// прогон читался как красные цифры.
const badTotal = bad.kind.length + bad.slot.length + bad.emotion.length + bad.char.length +
  bad.bus.length + bad.role.length + bad.audio.length + bad.action.length +
  bad.badge.length + bad.badge2.length + bad.flow.length + bad.marker.length + bad.corner.length +
  bad.cornerFlow.length + Object.keys(bad.kindId).length;
console.log(badTotal === 0
  ? 'СООТВЕТСТВУЕТ КОНТРАКТУ ДВИЖКА: нарушений 0 (словари взяты из .cs, не из памяти генератора)'
  : 'НЕ СООТВЕТСТВУЕТ КОНТРАКТУ ДВИЖКА: ' + badTotal + ' нарушений');
process.exitCode = badTotal === 0 ? 0 : 1;
const line = (label, arr, obj) => console.log('  ' + label.padEnd(28) + (obj ? (Object.keys(obj).length ? JSON.stringify(obj) : '0') : (arr.length || 0) + (arr.length ? ' · ' + arr.slice(0, 4).join(', ') : '')));
line('kind не в VNNodeKind ......', bad.kind);
line('kindId != kind ............', null, bad.kindId);
line('слот вне PortraitSlot .....', bad.slot);
line('эмоция вне резолвера ......', bad.emotion);
line('персонаж вне VNSpeakerMap .', bad.char);
line('шина вне VNAudioBus .......', bad.bus);
line('роль вне VNSpeakerRole ....', bad.role);
line('audio без cue .............', bad.audio);
line('audio action вне play|stop', bad.action);
line('badge вне ToneBadges ......', bad.badge);
line('secondary вне ToneBadges ..', bad.badge2);
line('flow вне MarkerWords ......', bad.flow);
line('marker != flow ............', bad.marker);
line('corner вне CornerMarks ....', bad.corner);
line('corner != потоку .........', bad.cornerFlow);
console.log('\nдвижок объявляет ' + TONE.size + ' значков (' + [...TONE].join(' ') + '),');
console.log('углов ' + MARKS.size + ' (' + [...MARKS].join(' ') + '), потоков ' + FLOWS.size + ' (' + bracketLegend.join(', ') + ');');
console.log('скобок вне словаря в документе: ' + unknownBrackets + ' (импортёр на них пишет CHOICE_MARKER_UNKNOWN).');
console.log('\nсправка: резолвер принимает ' + EMOTIONS.size + ' эмоций (' + [...EMOTIONS].join(' ') + '),');
console.log('карта говорящих решает ' + (engineChars ? engineChars.size : '?') + ' id; эмоция вне списка = лицо всё равно выйдет, но ключ файла другой.');
if (TARGETS.length) console.log('\nобразцы: ' + JSON.stringify(samples, null, 1).slice(0, 6000));
