'use strict';
// РЕЗОНАНС — vn_act_build.cjs
//
// Сборщик акта в формат движка v2 (Docs/ACT_FORMAT_V2.md §3): одна папка на акт,
//   Assets/Rezonance/Resources/Rezonance/data/acts/index.json
//   …/acts/<dir>/act.json
//   …/acts/<dir>/scene-<NN>-<slug>.json
//
// Два входа:
//   --from-v1        Resources/…/data/act1.json + ассеты оверлея/карты говорящих/ростера
//                    + Docs/Resonance_ACT_1_UNITY_V1.json (там уже лежат фон/лицо/слот/звук/смысл выбора)
//   --from-readable  только читаемая версия (markdown): постановочных аннотаций она не знает, поэтому
//                    движок получает каркас, а всё, чего не хватает, честно остаётся пустым и попадает
//                    в отчёт валидатора.
//
// Законы, которые здесь защищаются:
//   * детерминизм: два подряд запуска — байт-в-байт один результат. Ни Date.now(), ни случайных ключей,
//     ни путей автора в теле файлов; importedAtUtc и всё, что меняется между прогонами, живёт в Reports/.
//   * никаких путей наружу (§1, §10): только ключи реестра.
//   * ничего не выдумываем: sound берём из того, что реально написано в тексте (правила-доказательства
//     ниже), fx — только из замечаний постановочного документа, stateWrites — только то, что пишет движок.
//   * id узлов не меняются при переезде (§15.7): те же `act1.<scene>.<branch>.<kind><NNN>`.
const fs = require('fs');
const path = require('path');
const crypto = require('crypto');

const P = require('./paths.cjs');

// ─────────────────────────────────────────────────────────────
// 0. CLI
// ─────────────────────────────────────────────────────────────
const argv = process.argv.slice(2);
const flag = (name) => argv.indexOf('--' + name) >= 0;
const opt = (name, dflt) => {
  const i = argv.indexOf('--' + name);
  return i >= 0 && argv[i + 1] && !argv[i + 1].startsWith('--') ? argv[i + 1] : dflt;
};

if (flag('help')) {
  console.log([
    'node Tools/vn_act_build.cjs [--act act1] [--from-v1|--from-readable] [--source <md>] [--out <dir>]',
    '                            [--no-index] [--no-report] [--quiet]',
    '',
    'Собирает акт в формат v2. Походный режим: --from-v1, если есть v1-json, иначе --from-readable.',
    '--source перебивает читаемый markdown (для --from-readable), --out — куда писать (по умолчанию',
    'Assets/Rezonance/Resources/Rezonance/data/acts).',
  ].join('\n'));
  process.exit(0);
}

const ACT_ID = opt('act', 'act1');
const MODE = flag('from-readable') ? 'readable' : (flag('from-v1') ? 'v1' : (fs.existsSync(P.ACT_JSON) ? 'v1' : 'readable'));
const OUT_ROOT = (opt('out', '') || path.join(P.UNITY_DATA, 'data/acts')).replace(/\\/g, '/');
const ACT_DIR_NAME = ACT_ID;
const ACT_DIR = OUT_ROOT + '/' + ACT_DIR_NAME;
const WRITE_INDEX = !flag('no-index');
const WRITE_REPORT = !flag('no-report');
const QUIET = flag('quiet');

// ─────────────────────────────────────────────────────────────
// 1. Помощники
// ─────────────────────────────────────────────────────────────
function die(msg) { console.error('vn_act_build: ' + msg); process.exit(1); }
function say(msg) { if (!QUIET) console.log(msg); }
function sha256(buf) { return crypto.createHash('sha256').update(buf).digest('hex'); }
function sha256File(file) { return sha256(fs.readFileSync(file)); }

// VNSlug.Of (Assets/Rezonance/Runtime/Core/VNIds.cs) — та же таблица транслита, те же правила.
const SLUG_MAP = {
  а: 'a', б: 'b', в: 'v', г: 'g', д: 'd', е: 'e', ё: 'e', ж: 'zh', з: 'z', и: 'i', й: 'y', к: 'k',
  л: 'l', м: 'm', н: 'n', о: 'o', п: 'p', р: 'r', с: 's', т: 't', у: 'u', ф: 'f', х: 'kh', ц: 'ts',
  ч: 'ch', ш: 'sh', щ: 'sch', ъ: '', ы: 'y', ь: '', э: 'e', ю: 'yu', я: 'ya',
};
function slugOf(raw) {
  if (!raw) return 'untitled';
  let out = '';
  for (const ch of String(raw).toLowerCase()) {
    if (SLUG_MAP[ch] !== undefined) out += SLUG_MAP[ch];
    else if (/[a-z0-9]/.test(ch)) out += ch;
    else out += '-';
  }
  while (out.indexOf('--') >= 0) out = out.split('--').join('-');
  out = out.replace(/^-+|-+$/g, '');
  if (!out.length) return 'untitled';
  if (out.length > 48) out = out.slice(0, 48).replace(/^-+|-+$/g, '');
  if (/[0-9]/.test(out[0])) out = 'n' + out;
  return out;
}

// VNIdFactory.Node: префикс от kind + порядковый номер в ветке, три цифры.
const KIND_PREFIX = {
  Dialogue: 'd', InnerVoice: 'iv', Remark: 'r', Narration: 'n', ScreenText: 'st',
  Menu: 'm', Conditional: 'c', MiniGame: 'mg', GlossaryEntry: 'gl', SceneTitle: 'sc',
  BranchTitle: 'br', Blank: 'b', Unknown: 'x',
};

// Читаем списки из Unity-YAML ассетов (rows:/characters:) — только то, что реально лежит в файле.
function unityList(file, key) {
  if (!fs.existsSync(file)) return [];
  const lines = fs.readFileSync(file, 'utf8').split(/\r?\n/);
  const out = [];
  let cur = null, inList = false, baseIndent = -1;
  const unesc = (s) => s.replace(/\\u([0-9a-fA-F]{4})/g, (m, h) => String.fromCharCode(parseInt(h, 16)))
    .replace(/^"|"$/g, '').replace(/""/g, '"');
  for (const line of lines) {
    if (!inList) {
      const m = line.match(/^(\s*)([-\w]+):?/);
      if (m && m[2] === key) { inList = true; baseIndent = m[1].length; }
      continue;
    }
    if (!line.trim().length) continue;
    const indent = line.match(/^\s*/)[0].length;
    if (indent <= baseIndent && /^\S/.test(line)) { inList = false; continue; }
    let m = line.match(/^\s*-\s+(\w+): ?(.*)$/);
    if (m) { cur = { [m[1]]: unesc(m[2]) }; out.push(cur); continue; }
    if (!cur) continue;
    m = line.match(/^\s{2,}(\w+): ?(.*)$/);
    if (m) { cur[m[1]] = unesc(m[2]); continue; }
    m = line.match(/^\s{4,}- ?(.*)$/);
    if (m) { (cur.__items = cur.__items || []).push(unesc(m[1])); continue; }
  }
  return out;
}

// JSON с фиксированным порядком ключей и LF: детерминизм важнее красоты.
function dump(obj) { return JSON.stringify(obj, null, 1) + '\n'; }
function writeFile(file, text) {
  fs.mkdirSync(path.dirname(file), { recursive: true });
  fs.writeFileSync(file, text, { encoding: 'utf8' });
}

// ─────────────────────────────────────────────────────────────
// 2. Словари формата (§5, §7, §8)
// ─────────────────────────────────────────────────────────────
// kind: восемь слов из спецификации. Внутренние kind движка 3/4 оба становятся Line (у движка нет
// роль различается полем speaker.role.
const KIND_WORDS = new Set(['Line', 'Remark', 'Narration', 'Menu', 'Conditional', 'MiniGame', 'ScreenText', 'End']);
const V1_KIND_TO_WORD = { 3: 'Line', 4: 'Line', 5: 'Remark', 6: 'ScreenText', 7: 'Menu', 8: 'Conditional', 9: 'MiniGame', 11: 'Narration' };
const V1_KIND_TO_ROLE = { 4: 'InnerVoice' };

// 16 эмоций резолвера (PortraitEmotionResolver.EmotionNames) — словарь закрыт (§8).
const EMOTIONS = ['neutral', 'soft', 'angry', 'sad', 'smile', 'happy', 'surprised', 'serious', 'thinking',
  'mocking', 'worried', 'tense', 'cold', 'calm', 'tired', 'blank'];
const EMOTION_SET = new Set(EMOTIONS);

const ROLES = ['Character', 'Player', 'InnerVoice', 'Ambient', 'System'];
const SLOTS = ['None', 'FarLeft', 'Left', 'Center', 'Right', 'FarRight'];
const BUSES = ['Master', 'Music', 'Ambience', 'Sfx', 'Voice'];
const FACE_MODES = ['set', 'inherit', 'hide-all', 'auto'];
const CUE_AT = ['start', 'char', 'end'];

// ─────────────────────────────────────────────────────────────
// 3. Доказательная база звука
// ─────────────────────────────────────────────────────────────
// Те же 16 правил, что и в генераторе постановочного документа (Tools/vn_unity_doc.cjs §4): кью выдаётся
// только когда его ключевое слово реально стоит в тексте узла. Совпадения не будет — куэ не будет.
const SFX_RULES = [
  { re: /сирен|тревог/, cue: 'sfx_alarm_burst', why: 'сирена/тревога' },
  { re: /замок|щёлк|щелк|задвижк|засов|защелк/, cue: 'sfx_lock_click', why: 'защёлка, замок' },
  { re: /двер[ьы]|створк|створ[ау]|дверью|открыт.*двер|захлоп/, cue: 'sfx_door_heavy', why: 'тяжёлая дверь' },
  { re: /стекл|монитор.*разбит|разбит.*монитор|витрин/, cue: 'sfx_glass_break', why: 'стекло' },
  { re: /шаг[иау]|ступ[аи]|по бетону|по решётк/, cue: 'sfx_footsteps', why: 'шаги' },
  { re: /ранец|подъёмн|взлет/, cue: 'sfx_thruster_pass', why: 'подъёмный ранец' },
  { re: /удар|бьёт|бьют|грохот|упал|падает на бетон/, cue: 'sfx_impact_metal', why: 'удар по металлу/бетону' },
  { re: /экран|терминал|чип|панел|интерфейс|писк|пищит|запищ/, cue: 'sfx_interface_beep', why: 'интерфейс' },
  { re: /вода|капает|капель|стру[ияи]|кран|мокр/, cue: 'sfx_water', why: 'вода' },
  { re: /бумаг|лист|распечатк|папк|конверт|журнал|блокнот|тетрад/, cue: 'sfx_paper', why: 'бумага' },
  { re: /нож|шарнир|лезви|складн/, cue: 'sfx_knife_metal', why: 'нож / инструмент' },
  { re: /вентиляц|гул|жужж|гуден/, cue: 'sfx_hum_shift', why: 'сдвиг гула вентиляции' },
  { re: /выстрел|очередь|пул/, cue: 'sfx_shot', why: 'выстрел' },
  { re: /вдох|выдох|дыш|стон|кашел/, cue: 'sfx_breath', why: 'дыхание/стон' },
  { re: /считывател|сканер|прилож.*запяс|идентификатор/, cue: 'sfx_scanner', why: 'сканер' },
  { re: /электрич|искр|оплавлен|дуга|питание/, cue: 'sfx_power_arc', why: 'электричество' },
];
const CUE_NOTES = {};
for (const r of SFX_RULES) CUE_NOTES[r.cue] = 'по слову в тексте узла: ' + r.why;
// Максимум два куэ на узел — то же ограничение, что у генератора документа.
function sfxFromText(text) {
  const hits = [];
  for (const r of SFX_RULES) if (r.re.test(text || '')) hits.push(r);
  return hits.slice(0, 2);
}

// ─────────────────────────────────────────────────────────────
// 4. Раскрытие говорящего: то, что можно доказать цитатой
// ─────────────────────────────────────────────────────────────
// Правило: reveal заводится только там, где акт сам называет человека описательно. Каждый пункт —
// с цитатой из читаемого файла; если момента «теперь мы знаем, кто это» в Акте I нет, after
// указывает на ближайший канонический узел, и генератор отдельно пишет об этом в отчёт (§14, список
// REVEAL-NO-MEETING). Молча такие вещи не переносятся.
const REVEAL_EVIDENCE = [
  {
    id: 'devushka', label: 'ДЕВУШКА',
    quotes: [
      'V9:2511 «Голос чуть хриплый. Вы узнаёте его сразу: он звучал в белой комнате.»',
      'V9:216 «Связь обрывается. Голос женский, незнакомый, без возраста. Вы не успеваете ничего спросить.»',
    ],
    note: '29 реплик в сцене «Канифоль»; за глаза её называют «девушка» и «незнакомка» (V9:318, V9:2671), имени акт не даёт.',
  },
  {
    id: 'vtoroy-golos', label: 'ВТОРОЙ ГОЛОС',
    quotes: ['V9:21 «ВТОРОЙ ГОЛОС: «Реагирует. Показатель выше предыдущего.»»'],
    note: '11 реплик в «Белой комнате» и «Ошибке, похожей на шанс»; ни в ростере, ни в карте говорящих канонического id нет.',
  },
];

// ─────────────────────────────────────────────────────────────
// 5. Вход: читаемый markdown (для sha и для --from-readable)
// ─────────────────────────────────────────────────────────────
const SOURCE_MD = (opt('source', '') || P.SOURCE_MD).replace(/\\/g, '/');
if (!fs.existsSync(SOURCE_MD)) die('читаемый источник не найден: ' + SOURCE_MD);
const mdText = fs.readFileSync(SOURCE_MD, 'utf8');
const sourceSha = sha256(Buffer.from(mdText, 'utf8'));
const sourceName = path.basename(SOURCE_MD);
const versionLabel = (sourceName.match(/_(V\d+)\./i) || [, ''])[1];

// ─────────────────────────────────────────────────────────────
// 6. Промежуточная модель акта (одна на оба режима)
// ─────────────────────────────────────────────────────────────
// scene: {id,title,order,location,branches:[{id,title,nodes:[…]}]}
// node:  {id,kind,speakerLabel,speakerRole,text,deliverySrc,srcLine,condition,options,stateWritesHint}

let model;
let staging = null;   // постановочный документ (только --from-v1)
if (MODE === 'v1') model = buildFromV1();
else model = buildFromReadable(mdText, ACT_ID);

function buildFromV1() {
  if (!fs.existsSync(P.ACT_JSON)) die('--from-v1: нет ' + P.ACT_JSON);
  const v1 = JSON.parse(fs.readFileSync(P.ACT_JSON, 'utf8'));
  if (v1.actId !== ACT_ID) die('--from-v1: act1.json про акт «' + v1.actId + '», а запрошен «' + ACT_ID + '»');
  const doc = fs.existsSync(P.DOC) ? JSON.parse(fs.readFileSync(P.DOC, 'utf8')) : null;
  staging = doc;
  const docNode = new Map();
  const docScene = new Map();
  const docBranch = new Map();
  if (doc) {
    for (const s of doc.scenes) {
      docScene.set(s.id, s);
      for (const b of s.branches) { docBranch.set(b.id, b); for (const n of b.nodes) docNode.set(n.id, n); }
    }
  }
  const glossary = (v1.glossary || []).map((g) => ({ id: g.id, term: g.term, definition: g.definition }));
  const scenes = [];
  let order = 0;
  for (const s of v1.scenes) {
    const ds = docScene.get(s.id);
    const branches = (s.branches || []).map((b) => ({
      id: b.id, title: b.title, nodes: (b.nodes || []).map((n) => {
        const dn = docNode.get(n.id) || null;
        return {
          id: n.id,
          kind: V1_KIND_TO_WORD[n.kind] || null,
          v1Kind: n.kind,
          speakerLabel: n.speaker || '',
          speakerRole: n.role === 0 ? '' : (ROLES[n.role] || ''),
          text: n.text || '',
          deliverySrc: n.delivery || '',
          srcLine: n.sourceLine || 0,
          conditionRaw: n.conditionRaw || '',
          conditionExpr: n.conditionExpr || '',
          options: (n.options || []).map((o) => ({
            id: o.id, label: o.label || '', targetBranchId: o.targetBranchId || '',
            returnsToMenu: !!o.resolved && !!o.returnsToMenu, resolved: !!o.resolved,
          })),
          resumeBranchId: n.resumeBranchId || '',
          doc: dn,
          docBranch: docBranch.get(b.id) || null,
          docScene: ds,
        };
      }),
    }));
    scenes.push({
      id: s.id, title: s.title, order: ++order, srcLine: s.sourceLine || 0,
      branches, doc: ds || null,
    });
  }
  return { actId: ACT_ID, scenes, glossary, fromV1: true, v1 };
}

// ─────────────────────────────────────────────────────────────
// 7. Разбор читаемой версии (то же, что делает VNMarkdownParser.cs, но без Unity)
// ─────────────────────────────────────────────────────────────
const PLAYER_LABEL = 'Вы';
const MINI_GAME_MARKERS = ['[Мини-игра]', '[мини-игра]'];

function isStructural(s) {
  return /^#{2,4} /.test(s) || /^[-*] /.test(s) || /^\*\*.*:\*\*$/.test(s) ||
    /^\*\(.*\)\*$/.test(s) || MINI_GAME_MARKERS.indexOf(s) >= 0 || /^(-{3,})$/.test(s) ||
    (s.startsWith('[') && s.endsWith(']'));
}
function stripChevrons(s) { return String(s).replace(/[«»]/g, '').trim(); }
function stripOuterChevrons(s) {
  s = String(s).trim();
  if (s.length >= 2 && s[0] === '«' && s[s.length - 1] === '»') return s.slice(1, -1).trim();
  return s;
}
function splitSpeaker(s) {
  const colon = s.indexOf(': ');
  if (colon <= 0 || colon > 60) return null;
  let head = s.slice(0, colon).trim();
  let delivery = '';
  const open = head.indexOf('(');
  if (open >= 0) {
    if (!head.endsWith(')')) return null;
    delivery = head.slice(open + 1, -1).trim();
    head = head.slice(0, open).trim();
  }
  if (head === PLAYER_LABEL) return { name: PLAYER_LABEL, delivery, payload: s.slice(colon + 2).trim() };
  if (!head.length || !/^[А-ЯA-Z]/.test(head)) return null;
  for (let i = 0; i < head.length; i++) {
    const c = head[i];
    if (c === ' ') { if (i === 0 || head[i - 1] === ' ' || i === head.length - 1) return null; continue; }
    if (c === '-') { if (i === 0 || i === head.length - 1 || head[i - 1] === '-') return null; continue; }
    if (!/[А-ЯA-Z]/.test(c)) return null;
  }
  const payload = s.slice(colon + 2).trim();
  return payload.length ? { name: head, delivery, payload } : null;
}

function buildFromReadable(text, actId) {
  const lines = text.split(/\r?\n/);
  const scenes = [];
  let scene = null, branch = null, order = 0, bOrder = 0;
  const ordinals = new Map();
  let pendingMenu = null, condMarker = null, condTakesContent = false;

  const nodeId = (kindWord, branchId) => {
    const kindName = kindWord === 'Line' ? 'Dialogue' : kindWord;
    const key = branchId + '|' + kindName;
    const n = (ordinals.get(key) || 0) + 1;
    ordinals.set(key, n);
    return branchId + '.' + KIND_PREFIX[kindName] + String(n).padStart(3, '0');
  };
  const newBranch = (sc, title, srcLine) => {
    const branchId = sc.id + '.' + slugOf(title);
    const b = { id: branchId, title, srcLine, nodes: [], __index: sc.branches.length };
    sc.branches.push(b);
    return b;
  };
  const pushNode = (kindWord, srcLine, extra) => {
    if (!scene) return;
    if (!branch) branch = newBranch(scene, '(scene intro) ' + scene.title, srcLine);
    const n = Object.assign({
      id: nodeId(kindWord, branch.id), kind: kindWord, v1Kind: 0, speakerLabel: '', speakerRole: '',
      text: '', deliverySrc: '', srcLine, conditionRaw: '', conditionExpr: '', options: [],
      resumeBranchId: '', doc: null, docBranch: null, docScene: null,
    }, extra || {});
    branch.nodes.push(n);
    if (condMarker && kindWord !== 'Conditional') {
      n.conditionRaw = condMarker.conditionRaw;
      n.conditionExpr = '';
      n.conditionFromMarker = condMarker.id;
      condTakesContent = true;
    }
    return n;
  };
  const closeMenu = () => {
    if (!pendingMenu || !scene) { pendingMenu = null; return; }
    const opts = pendingMenu.Options;
    const mNode = pushNode('Menu', pendingMenu.promptLine, {
      text: pendingMenu.prompt, speakerRole: '', kind: 'Menu',
      options: opts.map((o, i) => ({
        id: pendingMenu.branchId + '.m' + String(pendingMenu.ordinal).padStart(3, '0') + '-o' + (i + 1),
        label: o.label, targetBranchId: '', optionLine: o.line,
      })),
    });
    for (const o of mNode.options) {
      const found = scene.branches.find((b) => b.title === o.label) ||
        scene.branches.find((b) => slugOf(b.title) === slugOf(o.label));
      if (found) o.targetBranchId = found.id;
    }
    const idx = scene.branches.findIndex((b) => b.id === pendingMenu.branchId);
    const resume = scene.branches[idx + 1];
    mNode.resumeBranchId = resume ? resume.id : '';
    pendingMenu = null;
  };
  const closeConditional = () => { condMarker = null; condTakesContent = false; };

  for (let i = 0; i < lines.length; i++) {
    const raw = lines[i];
    const s = raw.trim();
    const ln = i + 1;
    if (!s.length) {
      if (condMarker && condTakesContent) closeConditional();
      continue;
    }
    if (/^(-{3,})$/.test(s)) { closeMenu(); closeConditional(); continue; }
    if (/^#### /.test(s) || /^### /.test(s)) {
      closeMenu(); closeConditional();
      const title = s.replace(/^#+ /, '').trim();
      if (!scene) die('ветка «' + title + '» раньше любой сцены (строка ' + ln + ')');
      branch = newBranch(scene, title, ln);
      continue;
    }
    if (/^## /.test(s)) {
      closeMenu(); closeConditional();
      const title = s.slice(3).trim();
      const id = actId + '.' + slugOf(title);
      scene = { id, title, order: ++order, srcLine: ln, branches: [], doc: null, __dup: false };
      scenes.push(scene);
      branch = null;
      continue;
    }
    if (/^# /.test(s)) { closeMenu(); closeConditional(); continue; }
    if (/^- /.test(s)) {
      if (pendingMenu) { pendingMenu.Options.push({ label: stripChevrons(s.slice(2)), line: ln }); continue; }
      pushNode('Narration', ln, { text: stripChevrons(s.slice(2)) });
      continue;
    }
    if (/^\*\*(.+):\*\*$/.test(s)) {
      closeMenu(); closeConditional();
      if (!branch) branch = newBranch(scene, '(scene intro) ' + scene.title, ln);
      const prompt = s.slice(2, -3).trim();
      const kindName = 'Menu';
      const key = branch.id + '|' + kindName;
      const ordinal = (ordinals.get(key) || 0) + 1;
      ordinals.set(key, ordinal);
      pendingMenu = {
        prompt, promptLine: ln, branchId: branch.id, ordinal, Options: [],
        id: branch.id + '.m' + String(ordinal).padStart(3, '0'),
      };
      continue;
    }
    if (/^\*\(.*\)\*$/.test(s)) {
      closeMenu(); closeConditional();
      const n = pushNode('Conditional', ln, { text: s.slice(2, -2).trim() });
      n.conditionRaw = s.slice(2, -2).trim();
      n.isMarker = true;
      condMarker = n;
      condTakesContent = false;
      continue;
    }
    if (MINI_GAME_MARKERS.indexOf(s) >= 0) { closeMenu(); closeConditional(); pushNode('MiniGame', ln, { text: 'Мини-игра' }); continue; }
    if (s.startsWith('[') && s.endsWith(']')) {
      closeMenu();
      pushNode('Remark', ln, { text: s.slice(1, -1).trim().replace(/`/g, '') });
      continue;
    }
    if (/^`[^`]+`$/.test(s)) { closeMenu(); pushNode('ScreenText', ln, { text: s.replace(/^`|`$/g, '') }); continue; }
    const sp = splitSpeaker(s);
    if (sp) {
      closeMenu();
      const whole = /^`[^`]+`$/.test(sp.payload);
      if (sp.name === PLAYER_LABEL && /внутренн/i.test(sp.delivery)) {
        pushNode('Line', ln, {
          text: whole ? sp.payload.replace(/^`|`$/g, '') : stripOuterChevrons(sp.payload).replace(/`/g, ''),
          speakerLabel: PLAYER_LABEL, speakerRole: 'InnerVoice', deliverySrc: sp.delivery, v1Kind: 4,
        });
      } else {
        pushNode('Line', ln, {
          text: whole ? sp.payload.replace(/^`|`$/g, '') : stripOuterChevrons(sp.payload).replace(/`/g, ''),
          speakerLabel: sp.name, speakerRole: sp.name === PLAYER_LABEL ? 'Player' : '',
          deliverySrc: sp.delivery, v1Kind: sp.name === PLAYER_LABEL ? 3 : 3,
          screenTextOnly: whole,
        });
      }
      continue;
    }
    // абзац повествования: склеиваем переносы, как Itemizer
    closeMenu();
    let buf = s.replace(/`/g, '');
    while (i + 1 < lines.length) {
      const next = lines[i + 1].trim();
      if (!next.length || isStructural(next)) break;
      buf += ' ' + next.replace(/`/g, '');
      i++;
    }
    pushNode('Narration', ln, { text: buf });
  }
  closeMenu();
  // глоссарий читаемой версии: "- Термин: определение" в хвосте после заголовка с «Глоссарий»
  const glossary = [];
  return { actId, scenes, glossary, fromV1: false };
}

// ─────────────────────────────────────────────────────────────
// 8. Реестры и обогащение
// ─────────────────────────────────────────────────────────────
const MAP_ROWS = unityList(path.join(P.DATA, 'VNSpeakerMap.asset'), 'rows');
const ROSTER_ROWS = unityList(path.join(P.DATA, 'VNCharacterRoster.asset'), 'characters');
const OVERLAY_ROWS = unityList(path.join(P.DATA, 'VNStageOverlay.asset'), 'rows');
const COND_BINDINGS = fs.existsSync(path.join(P.DATA, 'VNConditionBindings.json'))
  ? JSON.parse(fs.readFileSync(path.join(P.DATA, 'VNConditionBindings.json'), 'utf8')).bindings : [];
const condBindByNode = new Map();
for (const b of COND_BINDINGS) condBindByNode.set(b.nodeId, b);

const SLOT_BY_NUM = { 0: 'None', 1: 'FarLeft', 2: 'Left', 3: 'Center', 4: 'Right', 5: 'FarRight' };
const ROLE_BY_NUM = { 0: 'Unknown', 1: 'Character', 2: 'Player', 3: 'InnerVoice', 4: 'Ambient', 5: 'System' };

// label -> {characterId, role, slot, nameKey} из карты говорящих
const mapByLabel = new Map();
for (const r of MAP_ROWS) mapByLabel.set(decodeYaml(r.label), {
  characterId: (r.characterId || '').trim(), role: ROLE_BY_NUM[Number(r.role)] || 'Unknown',
  slot: SLOT_BY_NUM[Number(r.defaultSlot)] || 'None', nameKey: (r.nameKey || '').trim(),
});
// label -> id ростера (§11.3: по голосу и алиасам авторитет у ассета)
const rosterById = new Map();
for (const c of ROSTER_ROWS) {
  const labels = (c.labels || []).concat(c.__items || []).map(decodeYaml);
  rosterById.set(c.id, { id: c.id, labels, nameKey: c.nameKey || '', role: ROLE_BY_NUM[Number(c.role)] || 'Unknown', slot: SLOT_BY_NUM[Number(c.slot)] || 'None', instrument: Number(c.voiceInstrument) || 0, rootMidi: Number(c.rootMidi) || 0 });
}
const rosterLabelToId = new Map();
for (const [id, c] of rosterById) for (const l of c.labels) if (!rosterLabelToId.has(l)) rosterLabelToId.set(l, id);

function decodeYaml(s) {
  return String(s || '').replace(/\\u([0-9a-fA-F]{4})/g, (m, h) => String.fromCharCode(parseInt(h, 16)))
    .replace(/^"|"$/g, '');
}

// анонимные канонические id, которые вводит этот сборщик (см. REVEAL_EVIDENCE)
const ANONYMOUS = new Map();
for (const r of REVEAL_EVIDENCE) ANONYMOUS.set(r.label, r.id);

function resolveVoice(label) {
  if (!label) return '';
  const docChar = staging && staging.characters ? findByDocLabel(label) : null;
  if (rosterLabelToId.has(label)) return rosterLabelToId.get(label);        // ассет побеждает (§11.3)
  if (ANONYMOUS.has(label)) return ANONYMOUS.get(label);
  const m = mapByLabel.get(label);
  if (m && m.characterId) return m.characterId;
  if (docChar) return docChar.id;
  return '';
}
function findByDocLabel(label) {
  if (!staging) return null;
  for (const [id, c] of Object.entries(staging.characters)) {
    if ((c.label || '').toUpperCase() === label.toUpperCase()) return { id, ...c };
  }
  return null;
}

// ── локации и фоны ──
const locations = new Map();      // locId -> registry entry
const backdropToLoc = new Map();  // backdropKey -> locId
function registerLocation(id, backdropKey, ambience) {
  if (!id || !backdropKey) return id;
  if (!locations.has(id)) locations.set(id, { id, backdropKey, ambience: ambience ? [ambience] : [], defaultFx: [] });
  if (!backdropToLoc.has(backdropKey)) backdropToLoc.set(backdropKey, id);
  return id;
}
if (staging) {
  for (const [locId, l] of Object.entries(staging.locations)) {
    const dotted = 'loc.' + locId;
    registerLocation(dotted, l.bg, l.amb);
    l.__locId = dotted;
  }
}

// ── аудио-куэ ──
const audioCues = new Map();
function registerCue(id, bus, note, loop) {
  if (!id) return;
  if (!audioCues.has(id)) {
    audioCues.set(id, {
      id, bus, resource: resourceKeyOf(id, bus),
      loop: loop === undefined ? (bus === 'Music' || bus === 'Ambience') : !!loop,
      note: note || '',
    });
  } else if (note && !audioCues.get(id).note) audioCues.get(id).note = note;
}
function resourceKeyOf(id, bus) {
  const dir = bus === 'Sfx' ? 'sfx' : bus === 'Music' ? 'music' : bus === 'Ambience' ? 'ambience' : 'voice';
  const bare = id.replace(/^(sfx|amb|mus|vo|vr)_/, '');
  return dir + '/' + bare.replace(/_/g, '-');
}
if (staging) {
  for (const [cue, note] of Object.entries(staging.music.cues || {})) registerCue(cue, 'Music', note, true);
  for (const l of Object.values(staging.locations)) registerCue(l.amb, 'Ambience', 'эмбиент локации «' + l.ru + '»', true);
}

// ── мини-игры: живой id берём из оверлея (его читает движок и он лежит в сейвах) ──
const miniGames = new Map();
for (const row of OVERLAY_ROWS) {
  if (!row.miniGameId) continue;
  miniGames.set(row.miniGameId, { id: row.miniGameId, kind: 'placeholder', titleKey: 'mg.' + row.miniGameId + '.title' });
}

// ─────────────────────────────────────────────────────────────
// 9. Сборка узлов
// ─────────────────────────────────────────────────────────────
const problems = [];
const revealNoMeeting = [];
const usedChars = new Map();
const stats = {
  nodes: 0, lines: 0, withFace: 0, inheritFace: 0, hideAllFace: 0, backdropExplicit: 0, backdropInherit: 0,
  sfxCues: 0, silentNodes: 0, silentSpoken: 0, fx: 0, conditions: 0, unboundConditions: 0,
  voiceEmpty: 0, stateWrites: 0,
};

function buildNode(n, scene) {
  const dn = n.doc;
  const st = (dn && dn.stage) || {};
  const out = { id: n.id, kind: n.kind };

  // — speaker (голос/метка/reveal) —
  if (n.kind === 'Line') {
    const label = (dn && dn.speaker && dn.speaker.label) || n.speakerLabel || '';
    const voice = resolveVoice(label);
    const nameKey = (dn && dn.speaker && dn.speaker.nameKey) ||
      (mapByLabel.get(label) && mapByLabel.get(label).nameKey) || 'name.' + slugOf(label);
    let role = (dn && dn.speaker && dn.speaker.role) || n.speakerRole || '';
    if (!role) role = voice === 'player' ? 'Player' : (rosterById.has(voice) ? rosterById.get(voice).role : 'Ambient');
    if (n.v1Kind === 4) role = 'InnerVoice';
    if (!ROLES.includes(role)) role = 'Ambient';
    out.speaker = { voice, labelKey: nameKey, labelRaw: label, reveal: 'auto', role };
    if (voice) usedChars.set(voice, (usedChars.get(voice) || 0) + 1);
    else stats.voiceEmpty++;
  }

  out.text = n.text || '';

  // — delivery: 16-словарь (§8). Русская авторская пометка в формат v2 не влезает — см. отчёт. —
  const emoFromBrief = dn && (st.portraits || []).length &&
    /бриф говорящего/.test((st.portraits[0].emotionBasis || ''));
  const authored = dn && /авторская пометка/.test((st.portraits[0] || {}).emotionBasis || '');
  if (emoFromBrief || authored) {
    const e = (st.portraits[0].emotionId || '').trim();
    if (e && EMOTION_SET.has(e)) out.delivery = e;
  }

  // — face —
  const visible = (st.portraits || []).filter((p) => p.visible !== false);
  const mode = st.portraitMode || 'inherit';
  if (mode === 'hide-all') {
    out.face = { emotion: '', slot: '', mode: 'hide-all', portrait: '' };
    stats.hideAllFace++;
  } else if (visible.length) {
    const p = visible.find((x) => x.focus) || visible[0];
    const emotion = (p.emotionId || '').trim();
    out.face = {
      emotion: EMOTION_SET.has(emotion) ? emotion : '',
      slot: SLOTS.includes(p.slot) ? p.slot : '',
      mode: FACE_MODES.includes(mode) ? mode : 'set',
      portrait: p.assetKey || p.fallbackKey || '',
    };
    stats.withFace++;
  } else {
    out.face = { emotion: '', slot: 'auto', mode: 'inherit', portrait: '' };
    stats.inheritFace++;
  }

  // — backdrop —
  const sceneBack = sceneDocBackdrop(n);
  const back = st.backdropKey || '';
  if (!back || back === sceneBack) { out.backdrop = 'inherit'; stats.backdropInherit++; }
  else {
    out.backdrop = back;
    stats.backdropExplicit++;
    // вариант состояния локации — тоже локация реестра (§10: только ключи)
    const base = staging ? findLocationByBackdrop(back) : null;
    if (base) {
      const variant = st.variant || '';
      registerLocation(variant ? 'loc.' + base.locId + '-' + variant : 'loc.' + back.replace(/^bg_/, ''),
        back, (staging.locations[base.locId] || {}).amb || '');
    } else {
      problems.push('фон ' + back + ' узла ' + n.id + ' не выведен ни из одной локации — ключ в реестр не внесён');
    }
  }

  // — fx: только из замечаний постановочного документа. В Акте I таких замечаний нет ни одного —
  //    проверено счётчиками слов «помех/глитч/виньет/зерно/дрож/ряб/строб» по всему DOC: 0.
  out.fx = [];

  // — sfx[] с at —
  const cues = [];
  if (dn) {
    const proven = new Set(sfxFromText(out.text).map((r) => r.cue));
    for (const a of dn.audio || []) {
      if (!a.cue) continue;
      if (a.bus === 'Sfx') {
        // звук из текста: куэ остаётся, только если его ключевое слово реально стоит в узле
        if (!proven.has(a.cue)) { stats.sfxDropped = (stats.sfxDropped || 0) + 1; continue; }
        cues.push({ at: 'start', cue: a.cue });
        registerCue(a.cue, 'Sfx', CUE_NOTES[a.cue] || '', false);
      } else if (a.bus === 'Ambience' || a.bus === 'Music') {
        cues.push({ at: 'start', cue: a.cue, stop: a.action === 'stop' });
        registerCue(a.cue, a.bus, '', a.action !== 'stop');
      }
    }
  } else {
    for (const r of sfxFromText(out.text)) { cues.push({ at: 'start', cue: r.cue }); registerCue(r.cue, 'Sfx', CUE_NOTES[r.cue], false); }
  }
  if (cues.length) out.sfx = cues; else stats.silentNodes++;
  if (!cues.length && n.kind === 'Line') stats.silentSpoken++;
  stats.sfxCues += cues.length;

  // — type/hold/screenText —
  const holdSeconds = (dn && dn.timing && dn.timing.holdSeconds) || 0;
  if (n.kind === 'ScreenText' || holdSeconds) out.hold = holdSeconds || 0;
  if (st.screenText) out.screenText = st.screenText;

  // — stateWrites: только то, что пишет движок (VNRuntime: seen.<node>, chosen.<option>, menu.<id>.resume,
  //    minigame.<id>) —
  const writes = ['seen.' + n.id];
  if (dn && n.kind === 'MiniGame') {
    const mgId = overlayMiniGameId(n);
    if (mgId) writes.push('minigame.' + mgId);
  }
  out.stateWrites = writes;
  stats.stateWrites += writes.length;

  // — condition —
  const hasCond = !!(n.conditionRaw || n.conditionFromMarker || (dn && dn.condition) || (dn && dn.kind === 'Conditional'));
  if (hasCond || n.kind === 'Conditional') {
    const raw = (dn && dn.condition && dn.condition.raw) || n.conditionRaw || (n.isMarker ? n.text : '');
    const bind = condBindByNode.get(n.id);
    const expr = bind && bind.expression ? bind.expression : '';
    out.condition = { expr, raw: raw || '', binding: n.id };
    stats.conditions++;
    if (!expr) stats.unboundConditions++;
    if (!raw && bind) out.condition.raw = bind.raw || bind.note || '';
  }

  // — goto / options —
  if (n.kind === 'Menu') {
    out.goto = { branch: '', menu: '', resume: n.resumeBranchId || ((dn && dn.menu && dn.menu.resumeBranchId) || '') };
    const docOpts = (dn && dn.menu && dn.menu.options) || [];
    out.options = (n.options || []).map((o) => {
      const d = docOpts.find((x) => x.id === o.id) || docOpts.find((x) => (x.label || '').trim() === (o.label || '').trim());
      const target = (d && d.targetBranchId) || o.targetBranchId || '';
      const oo = { id: o.id, label: o.label, goto: { branch: target, menu: '', resume: '' } };
      const engineWrites = d ? (d.stateWrites || []).filter((w) => w.engine).map((w) => w.key) : ['chosen.' + o.id];
      if (engineWrites.length) oo.stateWrites = engineWrites;
      if (d && d.returnsToMenu) oo.returnsToMenu = true;
      return oo;
    });
  }

  return out;
}

function sceneDocBackdrop(n) {
  const ds = n.docScene;
  if (!ds || !ds.location) return '';
  return ds.location.backdropAssetKey || ds.location.backdropKey || '';
}
function findLocationByBackdrop(backdropKey) {
  if (!staging) return null;
  for (const [locId, l] of Object.entries(staging.locations)) {
    if (l.bg === backdropKey) return { locId, ...l };
    if ((l.bg + '_') && new RegExp('^' + l.bg.replace(/[.*+?^${}()|[\]\\]/g, '\\$&') + '_').test(backdropKey)) return { locId, ...l };
  }
  return null;
}
function overlayMiniGameId(n) {
  const row = OVERLAY_ROWS.find((r) => (r.match === '0' || Number(r.match) === 0) && decodeYaml(r.matchId) === n.id && r.miniGameId);
  return row ? row.miniGameId : '';
}

// сцена
function buildScene(s) {
  const file = 'scene-' + String(s.order).padStart(2, '0') + '-' + s.id.split('.').slice(1).join('.') + '.json';
  const locId = sceneLocationId(s);
  const opening = s.doc && s.doc.location ? [] : [];
  const out = {
    id: s.id, title: s.title, location: locId, openingFx: opening,
    branches: s.branches.map((b) => ({
      id: b.id, title: b.title,
      nodes: b.nodes.map((n) => { const o = buildNode(n, s); stats.nodes++; if (o.kind === 'Line') stats.lines++; return o; }),
    })),
  };
  return { file, json: out };
}
function sceneLocationId(s) {
  if (!s.doc || !s.doc.location || !s.doc.location.locId) return '';
  const locId = s.doc.location.locId;
  const bg = s.doc.location.backdropAssetKey || s.doc.location.backdropKey;
  const variant = s.doc.location.variantSource === 'authorial' ? (s.doc.location.variant || '') : '';
  const id = variant ? 'loc.' + locId + '-' + variant : 'loc.' + locId;
  registerLocation(id, bg, (staging.locations[locId] || {}).amb || '');
  if (variant) {
    // базовая локация тоже должна быть в реестре: она же ссылка на эмбиент
    registerLocation('loc.' + locId, (staging.locations[locId] || {}).bg, (staging.locations[locId] || {}).amb);
  }
  return id;
}

const builtScenes = model.scenes.map(buildScene);

// ─────────────────────────────────────────────────────────────
// 10. Персонажи акта (состав, §11) + reveal (§6)
// ─────────────────────────────────────────────────────────────
const characters = [];
function pushCharacter(id, o) { if (!characters.some((c) => c.id === id)) characters.push(Object.assign({ id }, o)); }

const docChars = staging ? staging.characters : {};
for (const [id, c] of Object.entries(docChars)) {
  const r = rosterById.get(id);
  const labels = unique([c.label, r ? (r.labels[0] || '') : '', ...((r && r.labels) || [])].filter(Boolean));
  pushCharacter(id, {
    nameKey: (r && r.nameKey) || (mapByLabel.get(c.label) || {}).nameKey || 'name.' + slugOf(c.label),
    voiceKey: r ? id : id,
    labels,
    slot: r ? r.slot : (c.slot || 'None'),
    faceRule: 'por_{id}_{emotion}',
  });
}
for (const [id, r] of rosterById) {
  if (characters.some((c) => c.id === id)) continue;
  pushCharacter(id, {
    nameKey: r.nameKey || 'name.' + id, voiceKey: id, labels: r.labels,
    slot: r.slot, faceRule: 'por_{id}_{emotion}',
  });
}
// метки без канонического id (§11.2: «в файле есть, в ассете нет» — движок играет дефолтами из файла)
for (const [label, id] of ANONYMOUS) {
  if (characters.some((c) => c.id === id)) continue;
  pushCharacter(id, {
    nameKey: (mapByLabel.get(label) || {}).nameKey || 'name.' + slugOf(label),
    voiceKey: '', labels: [label], slot: 'None', faceRule: 'por_{id}_{emotion}',
  });
}

// reveal-записи (§6)
function firstNodeOf(predicate) {
  for (const s of model.scenes) for (const b of s.branches) for (const n of b.nodes) if (predicate(n)) return n;
  return null;
}
function attachReveal(charId, beforeLabel, afterId, match, note) {
  const c = characters.find((x) => x.id === charId);
  if (!c) return;
  if (!c.labels.includes(beforeLabel)) c.labels.push(beforeLabel);
  c.reveal = {
    before: { label: beforeLabel, face: 'silhouette', voiceHint: true },
    after: { match: match || 'nodeReached', id: afterId },
  };
  revealNoMeeting.push({
    character: charId, label: beforeLabel, beforeFace: 'silhouette',
    after: afterId, match: match || 'nodeReached', note,
  });
}

// (1) Оператор: метка за стеклом при каноническом голосе из ростера.
{
  const labels = ((rosterById.get('operator') || {}).labels || []).slice();
  const debut = firstNodeOf((n) => labels.includes((n.doc && n.doc.speaker && n.doc.speaker.label) || n.speakerLabel));
  const mostFrequent = labels.map((l) => ({ l, n: model.scenes.reduce((a, s) => a + s.branches.reduce((b, br) => b + br.nodes.filter((x) => (((x.doc && x.doc.speaker && x.doc.speaker.label) || x.speakerLabel) === l) ? 1 : 0), 0), 0) }))
    .sort((a, b) => b.n - a.n)[0];
  if (debut && mostFrequent) {
    attachReveal('operator', mostFrequent.l, debut.id, 'nodeReached',
      'Плашка «' + mostFrequent.l + '» ( aliases ростера: ' + labels.join(', ') + '). Канонической плашки «ОПЕРАТОР» в Акте I нет: ' +
      'слово встречается только в чужих репликах (V9:2886, V9:7118, V9:8415) — после первого узла за стеклом nothing не меняется.');
  }
}
// (2)–(3) анонимные голоса из REVEAL_EVIDENCE
for (const ev of REVEAL_EVIDENCE) {
  const nodes = [];
  for (const s of model.scenes) for (const b of s.branches) for (const n of b.nodes) {
    const l = (n.doc && n.doc.speaker && n.doc.speaker.label) || n.speakerLabel;
    if (l === ev.label) nodes.push(n);
  }
  if (!nodes.length) continue;
  let anchor = nodes[0];
  let note = ev.note + ' Момент встречи в Акте I отсутствует: after указывает на ближайший канонический узел.';
  if (ev.id === 'devushka') {
    const recognition = model.scenes.flatMap((s) => s.branches).flatMap((b) => b.nodes)
      .find((n) => /он звучал в белой комнате/.test(n.text || ''));
    if (recognition) {
      anchor = recognition;
      note = ev.note + ' after = узел признания ' + recognition.srcLine + ' («Голос чуть хриплый. Вы узнаёте его сразу: он звучал в белой комнате.») — ' +
        'единственная идентификация, которую даёт акт; имени она не даёт.';
    }
  }
  attachReveal(ev.id, ev.label, anchor.id, 'nodeReached', note);
}

// ─────────────────────────────────────────────────────────────
// 11. act.json, файлы сцен, index.json
// ─────────────────────────────────────────────────────────────
stats.characterCount = characters.length;
stats.revealCount = revealNoMeeting.length;
stats.audioCueCount = audioCues.size;
stats.locationCount = locations.size;

const actJson = {
  format: 2,
  id: ACT_ID,
  title: 'Акт ' + (ACT_ID === 'act1' ? 'I' : ACT_ID),
  titleKey: ACT_ID + '.title',
  engine: { minFormat: 2, optional: MODE === 'v1' ? ['reveal', 'textMarkup', 'lineSfx'] : ['reveal', 'textMarkup', 'lineSfx'] },
  source: { name: sourceName, versionLabel: versionLabel || 'V1', sha256: sourceSha },
  glossary: model.glossary.map((g) => ({ id: g.id, term: g.term, definition: g.definition, termKey: 'gl.' + slugOf(g.term) })),
  locations: [...locations.values()].sort((a, b) => a.id < b.id ? -1 : 1),
  effects: [],
  audioCues: [...audioCues.values()].sort((a, b) => a.id < b.id ? -1 : 1),
  miniGames: [...miniGames.values()].sort((a, b) => a.id < b.id ? -1 : 1),
  characters,
  scenes: builtScenes.map((s) => ({ id: s.json.id, title: s.json.title, file: s.file })),
};

// файлы
for (const s of builtScenes) writeFile(ACT_DIR + '/' + s.file, dump(s.json));
writeFile(ACT_DIR + '/act.json', dump(actJson));

// contentSha: байты act.json + байты сцен в спискевом порядке. Ни одна строка не ссылается на сам хэш.
function contentShaOf(dir) {
  const h = crypto.createHash('sha256');
  const actBytes = fs.readFileSync(dir + '/act.json');
  const act = JSON.parse(actBytes.toString('utf8'));
  h.update('act.json\0'); h.update(actBytes);
  for (const s of act.scenes) { h.update(s.file + '\0'); h.update(fs.readFileSync(dir + '/' + s.file)); }
  return h.digest('hex');
}
const contentSha = contentShaOf(ACT_DIR);

let index = { format: 2, startAct: ACT_ID, acts: [] };
const indexFile = OUT_ROOT + '/index.json';
if (WRITE_INDEX) {
  if (fs.existsSync(indexFile)) {
    try { const prev = JSON.parse(fs.readFileSync(indexFile, 'utf8')); if (prev && Array.isArray(prev.acts)) index = { format: 2, startAct: prev.startAct || ACT_ID, acts: prev.acts }; }
    catch (e) { problems.push('index.json не читается (' + e.message + ') — пересобран с нуля'); }
  }
  const entry = {
    id: ACT_ID, dir: ACT_DIR_NAME, title: index.entries && index.entries.title ? '' : actTitle(ACT_ID),
    order: numericOrder(ACT_ID), enabled: true, contentSha, scenes: builtScenes.length,
  };
  const keep = index.acts.find((a) => a.id === ACT_ID);
  if (keep) { entry.order = keep.order !== undefined ? keep.order : entry.order; entry.enabled = keep.enabled !== undefined ? keep.enabled : true; entry.title = keep.title || entry.title; }
  index.acts = index.acts.filter((a) => a.id !== ACT_ID).concat([entry]);
  index.acts.sort((a, b) => (a.order - b.order) || (a.id < b.id ? -1 : 1));
  writeFile(indexFile, dump(index));
}
function actTitle(id) {
  if (id === 'act1') return 'Акт I — Белая комната';
  const s = model.scenes[0];
  return 'Акт ' + id + (s ? ' — ' + s.title : '');
}
function numericOrder(id) {
  const m = id.match(/^act(\d+(?:\.\d+)?)/);
  if (!m) return 999;
  const n = Number(m[1]);
  return n === 1 ? 1 : n;
}

// ─────────────────────────────────────────────────────────────
// 12. Отчёт сборки (время и всё неточное — здесь, не в контенте)
// ─────────────────────────────────────────────────────────────
if (WRITE_REPORT) {
  const lines = [];
  const push = (s) => lines.push(s);
  push('# REZONANCE — сборка акта в формат v2');
  push('');
  push('- прогон (UTC): ' + new Date().toISOString());
  push('- режим: --from-' + (MODE === 'v1' ? 'v1' : 'readable') + ' · акт: ' + ACT_ID);
  push('- источник текста: ' + sourceName + ' · sha256 ' + sourceSha);
  push('- результат: ' + OUT_ROOT.replace(P.ROOT + '/', '') + '/' + ACT_DIR_NAME + ' (' + builtScenes.length + ' файлов сцен, ' +
    (fs.statSync(ACT_DIR + '/act.json').size / 1024).toFixed(1) + ' KiB act.json)');
  push('- contentSha: ' + contentSha);
  push('');
  push('## Счётчики');
  for (const k of ['nodes', 'lines', 'withFace', 'inheritFace', 'hideAllFace', 'backdropExplicit', 'backdropInherit',
    'sfxCues', 'sfxDropped', 'silentNodes', 'silentSpoken', 'fx', 'conditions', 'unboundConditions', 'voiceEmpty',
    'characterCount', 'revealCount', 'audioCueCount', 'locationCount'])
    push('- ' + k + ': ' + (stats[k] || 0));
  push('');
  push('## REVEAL-NO-MEETING — раскрытия без момента встречи в этом акте');
  push('');
  for (const r of revealNoMeeting) {
    push('- `' + r.character + '` (плашка «' + r.label + '», before.face = ' + r.beforeFace + ') → after ' + r.match + ' `' + r.after + '`');
    push('  ' + r.note);
  }
  if (!revealNoMeeting.length) push('- пусто');
  push('');
  push('## Основания reveal-записей (цитаты читаемого файла)');
  for (const ev of REVEAL_EVIDENCE) { push('- ' + ev.id + ' / ' + ev.label + ':'); for (const q of ev.quotes) push('  - ' + q); }
  push('- operator: алиасы из `VNCharacterRoster.asset` (labels id `operator`) + `' +
    (staging ? 'V9:2886, V9:7118, V9:8415 — слово «оператор» только в чужих репликах' : 'нет постановочного документа') + '`');
  push('');
  if (problems.length) { push('## Замечания сборки'); for (const p of problems) push('- ' + p); push(''); }
  push('*Сгенерировано `Tools/vn_act_build.cjs`. В акте нет ни пути наружу, ни даты прогона.*');
  writeFile(path.join(P.REPORTS, 'act_build.md'), lines.join('\r\n') + '\r\n');
}

say('vn_act_build: режим ' + MODE + ', акт ' + ACT_ID);
say('  файлов сцен: ' + builtScenes.length + ' · узлов: ' + stats.nodes + ' · реплик: ' + stats.lines);
say('  face: set ' + stats.withFace + ' · inherit ' + stats.inheritFace + ' · hide-all ' + stats.hideAllFace);
say('  backdrop: явных ' + stats.backdropExplicit + ' · inherit ' + stats.backdropInherit);
say('  sfx[] куэ: ' + stats.sfxCues + ' (отброшено без слова в тексте: ' + (stats.sfxDropped || 0) + ') · fx: ' + stats.fx);
say('  условий: ' + stats.conditions + ' · без expr: ' + stats.unboundConditions);
say('  персонажей: ' + characters.length + ' · reveal: ' + revealNoMeeting.length + ' · audioCues: ' + audioCues.size + ' · locations: ' + locations.size);
say('  contentSha: ' + contentSha);
say('  каталог: ' + ACT_DIR);
if (WRITE_REPORT) say('  отчёт: ' + path.join(P.REPORTS, 'act_build.md'));

function unique(arr) { const seen = new Set(), out = []; for (const a of arr) if (a && !seen.has(a)) { seen.add(a); out.push(a); } return out; }
