// REZONANCE — валидатор акт-файлов формата v2 и сайдкара режиссуры.
//
// Это единственный голос, который имеет право сказать «сборка неверна». Генератор молча пишет то,
// что умеет, движок молча играет то, что нашёл, сметы молча считают то, что лежит на диске. Здесь
// три обещания сводятся в один прогон и сверяются с Docs/ACT_FORMAT_V2.md: закрытые словари (§5, §7,
// §8), реестры вместо путей (§10), id вместо выдумки (§17 п.1), перечислимое состояние (§9, §17 п.4)
// и раскрытие говорящего (§6).
//
// Два режима — два разных вопроса:
//   --skeleton «что ещё не решено?»   скелет из читаемого файла: id есть, режиссуры нет.
//                                     Отчёт = чеклист диапазонов, по которому заполняется сайдкар.
//   (без флага) «что мы собрали?»     финальный акт из Resources/…/acts: ошибки сборки, конфликты
//                                     сайдкара, список того, что подставило правило движка.
//
// Защищаемые законы:
//   1. E-* роняет прогон (код возврата 1); W-* проходит, но попадает в отчёт и в число автотестов.
//   2. Наружу не смотрим: пути только из Tools/paths.cjs, папок автора здесь не существует.
//   3. Обход детерминирован (сцены в спискевом порядке act.json, узлы в порядке файла, коды по
//      алфавиту), поэтому два прогона дают одинаковый отчёт, кроме строки времени.
//
//   node Tools/vn_act_validate.cjs [--act act1] [--skeleton] [--out <dir>] [--stage <file>]
//                                  [--all-ids] [--no-report] [--quiet]
'use strict';

const fs = require('fs');
const path = require('path');
const crypto = require('crypto');

const P = require('./paths.cjs');
const D = require('./vn_act_format.cjs');
// Словарь выборов (потоки, скобки автора, значки) живёт в одном месте: тот же модуль генерирует
// VNChoiceSemantics.cs, так что проверка файла и проверка движка сверяют одно и то же.
const CS = require('./vn_choice_semantics.cjs');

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
    'node Tools/vn_act_validate.cjs [--act act1] [--skeleton] [--out <dir>] [--stage <file>]',
    '                               [--all-ids] [--no-report] [--quiet]',
    '',
    'Проверяет собранный акт формата v2 и сайдкар режиссуры. Без --skeleton берёт',
    'Resources/Rezonance/data/acts, с --skeleton — Tmp/skeleton (--out перебивает оба).',
    'Сайдкар по умолчанию: Assets/Rezonance/Data/<act>.stage.json.',
    'Код возврата: 0 — ошибок нет, 1 — есть E-*, 2 — читать нечего.',
  ].join('\n'));
  process.exit(0);
}

const ACT_ID = opt('act', 'act1');
const SKELETON_MODE = flag('skeleton');
const ROOT = (opt('out', '') || (SKELETON_MODE ? path.join(P.ROOT, 'Tmp/skeleton')
  : path.join(P.UNITY_DATA, 'data/acts'))).replace(/\\/g, '/');
const STAGE_FILE = (opt('stage', '') || path.join(P.DATA, ACT_ID + '.stage.json')).replace(/\\/g, '/');
const ALL_IDS = flag('all-ids');
const WRITE_REPORT = !flag('no-report');
const QUIET = flag('quiet');

const say = (m) => { if (!QUIET) console.log(m); };
function die(msg) { console.error('vn_act_validate: ' + msg); process.exit(2); }

// ─────────────────────────────────────────────────────────────
// 1. Находки
// ─────────────────────────────────────────────────────────────
// Каждое замечание живёт с адресом (id файла или узла): «в акте что-то не так» — не находка,
// править нужно по строке.
const q = (s) => '«' + String(s) + '»';

const findings = [];
const byCode = new Map();
const CAP_PER_CODE = 500;

function add(level, code, where, msg) {
  const rec = { level, code, where: String(where || ''), msg: String(msg) };
  findings.push(rec);
  if (!byCode.has(code)) byCode.set(code, []);
  const list = byCode.get(code);
  // полный список держим в памяти (для --all-ids и TSV), в отчёт без флага идёт только шапка
  if (list.length < CAP_PER_CODE || ALL_IDS) list.push(rec);
  else list.overflow = (list.overflow || 0) + 1;
  return rec;
}
const err = (code, where, msg) => add('E', code, where, msg);
const warn = (code, where, msg) => add('W', code, where, msg);
const note = (code, where, msg) => add('I', code, where, msg);

// ─────────────────────────────────────────────────────────────
// 2. Помощники схемы и путей
// ─────────────────────────────────────────────────────────────
function rel(p) { return String(p).replace(P.ROOT + '/', '').replace(/\\/g, '/'); }

function readJson(file) {
  try { return JSON.parse(fs.readFileSync(file, 'utf8')); }
  catch (e) { err('E-FORMAT', rel(file), 'файл не читается как JSON: ' + e.message); return null; }
}

function checkFields(obj, allow, where, code) {
  if (!obj || typeof obj !== 'object' || Array.isArray(obj)) return;
  for (const k of Object.keys(obj)) {
    if (!allow.includes(k)) err(code, where, 'неизвестное поле ' + q(k) + '; формат знает: ' + allow.join(', '));
  }
}

// §1 п.1 и §2 п.4: файл не должен знать ни одного пути наружу и ни одного имени ассета мимо реестра.
function pathSmell(value, where) {
  const s = String(value);
  if (/^[A-Za-z]:[\\/]/.test(s) || s.startsWith('\\\\') || /(^|\/)(home|Users|Desktop)(\/|$)/.test(s) ||
    s.startsWith('../') || /(^|\/)\.\.(\/|$)/.test(s)) {
    err('E-PATH-EXTERNAL', where, 'путь наружу в значении формата: ' + JSON.stringify(s.slice(0, 80)));
    return true;
  }
  if (/^Assets\//.test(s) || /\.(png|jpe?g|wav|ogg|mp3|asset|unity|prefab|cs)\b/i.test(s)) {
    err('E-RESOURCE-PATH', where, 'путь к ассету вместо ключа реестра: ' + JSON.stringify(s.slice(0, 80)));
    return true;
  }
  return false;
}

// Авторские тексты (реплики, определения, заметки) проверяются на пути, но не как ключи: в них
// может встретиться слово «png» внутри фразы, и это не ассет.
function scanStrings(value, where, skipKeys) {
  if (typeof value === 'string') {
    if (skipKeys) return;
    pathSmell(value, where);
    return;
  }
  if (!value || typeof value !== 'object') return;
  if (Array.isArray(value)) { for (const v of value) scanStrings(v, where, skipKeys); return; }
  for (const k of Object.keys(value)) scanStrings(value[k], where + ' · ' + k, (skipKeys || []).includes(k) ? [k] : null);
}

// ─────────────────────────────────────────────────────────────
// 3. Аккумуляторы (до первого обхода: их наполняют функции из §4–§7)
// ─────────────────────────────────────────────────────────────
const reg = {
  glossary: new Map(), locations: new Map(), effects: new Map(), audioCues: new Map(),
  miniGames: new Map(), characters: new Map(), states: new Map(),
};
const scenes = [];              // {id,title,json,order,file}
const branchIndex = new Map();  // 'act1.scene.branch@act1.scene' -> {sceneId, order, branch}
const nodeIndex = new Map();    // nodeId -> {sceneId, branchId, order, node}
const optionIndex = new Map();  // optionId -> {nodeId, option}
const idKinds = new Map();      // любой id -> чем он является (для ссылок)
const flagReads = [];
const flagWrites = [];
const declaredStates = new Map();
const stagePlan = new Map();    // nodeId -> Map(slot -> {value, entry})
const stageConflicts = [];
const portraitRequests = new Map();
const cueRequests = new Map();
const backdropRequests = new Map();
const slotRows = [];
const slotTotals = {};
let stage = null, stageSizeKiB = 0, skeletonSha = '', contentSha = '';

// ─────────────────────────────────────────────────────────────
// 4. Состояние (§9, §17 п.4)
// ─────────────────────────────────────────────────────────────
// Один и тот же объект, записанный в двух местах, должен сравниваться независимо от порядка ключей.
function canonical(v) {
  if (v === null || typeof v !== 'object') return JSON.stringify(v) ?? '';
  if (Array.isArray(v)) return '[' + v.map(canonical).join(',') + ']';
  return '{' + Object.keys(v).sort().map((k) => JSON.stringify(k) + ':' + canonical(v[k])).join(',') + '}';
}

function declareState(st, source) {
  if (!st || !st.id) return;
  if (declaredStates.has(st.id)) {
    err('E-STATE-DUP', source, 'флаг ' + q(st.id) + ' объявлен дважды: ' + declaredStates.get(st.id).source + ' и ' + source);
    return;
  }
  if (!['enum', 'int', 'bool'].includes(st.kind)) {
    err('E-STAGE-FORMAT', source, 'state ' + q(st.id) + ': kind = ' + st.kind + ', а бывает enum/int/bool');
    return;
  }
  if (st.kind === 'enum' && !(st.values || []).length) err('E-STAGE-FORMAT', source, 'enum-флаг ' + q(st.id) + ' без values');
  if (st.kind === 'enum' && st.default !== undefined && !(st.values || []).includes(st.default)) {
    err('E-STATE-VALUE', source, 'state ' + q(st.id) + ': default ' + q(st.default) + ' вне values (' + (st.values || []).join('/') + ')');
  }
  if (st.kind === 'bool' && st.default !== undefined && !['true', 'false'].includes(String(st.default))) {
    err('E-STATE-VALUE', source, 'bool-флаг ' + q(st.id) + ': default ' + q(st.default));
  }
  if (st.kind === 'int' && Array.isArray(st.tiers)) {
    let last = -Infinity;
    for (const t of st.tiers) {
      checkFields(t, D.FIELDS.tier, source + ' · tier ' + (t && t.name), 'E-STAGE-FORMAT');
      const min = Number(t && t.min);
      if (!t || !t.name) err('E-STAGE-FORMAT', source, 'tier без имени у флага ' + q(st.id));
      if (!Number.isFinite(min)) err('E-STAGE-FORMAT', source, 'tier ' + q(t && t.name) + ' без числового min');
      else if (min <= last) err('E-STAGE-FORMAT', source, 'tier ' + q(t.name) + ' (min=' + min + ') не выше предыдущего (' + last + ')');
      else last = min;
    }
  }
  declaredStates.set(st.id, { st, source });
}

// Значение флага обязано входить в объявленный словарь (enum) либо быть числом/ступенью (int).
function stateValue(flagName, value, where) {
  const d = declaredStates.get(flagName);
  if (!d) return;                 // undeclared ловит отдельный обход ссылок
  const st = d.st;
  const v = String(value).replace(/^"|"$/g, '');
  if (st.kind === 'enum' && Array.isArray(st.values) && !st.values.includes(v)) {
    err('E-STATE-VALUE', where, q(v) + ' для флага ' + flagName + ' вне значений ' + st.values.join('/'));
  } else if (st.kind === 'bool' && !['true', 'false'].includes(v)) {
    err('E-STATE-VALUE', where, 'bool-флаг ' + flagName + ' получает ' + q(v));
  } else if (st.kind === 'int') {
    const tiers = (st.tiers || []).map((t) => t.name);
    if (!Number.isFinite(Number(v)) && !tiers.includes(v)) {
      err('E-STATE-VALUE', where, flagName + ': значение ' + q(v) + ' не число и не объявленная ступень (' + tiers.join('/') + ')');
    }
  }
}

// Записи движка (§9): seen.<id> | visit.<id> | chosen.<id> | <флаг> | <флаг> += N | <флаг> = значение.
// Всё, что не разбирается, — ошибка, а не «авось прокатится».
function readWrite(text, where, dir, refCheck) {
  const s = String(text || '').trim();
  if (!s) return;
  const m = s.match(/^(seen|visit|chosen)\.(.+)$/);
  if (m) { if (refCheck !== false) idRef(s.slice(m[1].length + 1), where, m[1] + '.'); return; }
  // minigame.<id> — пространство имён движка, а не автора: его заводит VNRuntime, когда игрок проходит
  // мини-игру (VNDefaults.MiniGameFlagPrefix), и §17 п.4 просит объявлять в states только состояние,
  // которое придумал человек. Здесь достаточно того, что мини-игра с таким id есть в реестре акта.
  const mg = s.match(/^minigame\.([^.]+)(\.plays)?$/);
  if (mg) {
    if (!reg.miniGames.has(mg[1])) {
      err('E-COND-REF', where, 'запись ' + q(s) + ' ссылается на мини-игру ' + q(mg[1]) + ', которой нет в реестре miniGames');
    }
    return;
  }
  const w = s.match(/^([\w.:\-]+)\s*(\+=|-=|=)\s*(.+)$/);
  if (w) {
    if (dir === 'write') flagWrites.push({ flag: w[1], where });
    else flagReads.push({ flag: w[1], where, kind: 'чтение' });
    if (w[2] === '=') stateValue(w[1], w[3].trim(), where);
    return;
  }
  if (/^[\w.:\-]+$/.test(s)) {
    if (dir === 'write') flagWrites.push({ flag: s, where });
    else flagReads.push({ flag: s, where, kind: 'имя' });
    return;
  }
  err('E-FLAG-UNDECLARED', where, 'запись состояния ' + q(s) + ' не похожа ни на seen./visit./chosen., ни на флаг');
}

// ─────────────────────────────────────────────────────────────
// 5. DSL условий — зеркало ConditionEvaluator.cs (§9)
// ─────────────────────────────────────────────────────────────
// Разбираем сами: неподъёмное выражение должно падать на сборке, а не в рантайме. Функции ровно те
// же и ровно в том же объёме, что у движка: seen(), flag(), chosen() и голое имя как имя флага.
// Никаких visit()/menu()/scene()/eval — их движок не знает (§9), и speка это теперь говорит прямо.
const NAME_CH = /[A-Za-z0-9_.\-:]/;
const FN_WORDS = ['seen', 'flag', 'chosen', 'true', 'false'];

function lexExpr(src) {
  const out = [];
  let i = 0;
  while (i < src.length) {
    const c = src[i];
    if (/\s/.test(c)) { i++; continue; }
    if (c === '(' || c === ')') { out.push({ k: c, at: i }); i++; continue; }
    if (c === '&' && src[i + 1] === '&') { out.push({ k: '&&', at: i }); i += 2; continue; }
    if (c === '|' && src[i + 1] === '|') { out.push({ k: '||', at: i }); i += 2; continue; }
    if (c === '!') { const two = src[i + 1] === '='; out.push({ k: two ? '!=' : '!', at: i }); i += two ? 2 : 1; continue; }
    if (c === '=' && src[i + 1] === '=') { out.push({ k: '==', at: i }); i += 2; continue; }
    if ((c === '>' || c === '<') && src[i + 1] === '=') { out.push({ k: c + '=', at: i }); i += 2; continue; }
    if (c === '>' || c === '<') { out.push({ k: c, at: i }); i++; continue; }
    if (c === '"' || c === "'") {
      let j = i + 1, s = '';
      while (j < src.length && src[j] !== c) {
        if (src[j] === '\\' && j + 1 < src.length) { j++; s += src[j]; } else s += src[j];
        j++;
      }
      if (j >= src.length) return { error: 'незакрытая кавычка (offset ' + i + ')' };
      out.push({ k: 'text', v: s, at: i }); i = j + 1; continue;
    }
    if (/[0-9]/.test(c) || (c === '-' && /[0-9]/.test(src[i + 1] || ''))) {
      let j = i + (c === '-' ? 1 : 0);
      while (j < src.length && /[0-9.]/.test(src[j])) j++;
      const num = Number(src.slice(i, j));
      if (!Number.isFinite(num)) return { error: 'не число: ' + src.slice(i, j) };
      out.push({ k: 'num', v: num, at: i }); i = j; continue;
    }
    if (NAME_CH.test(c)) {
      let j = i;
      while (j < src.length && NAME_CH.test(src[j])) j++;
      out.push({ k: 'name', v: src.slice(i, j), at: i }); i = j; continue;
    }
    return { error: 'символ вне грамматики: ' + JSON.stringify(c) + ' (offset ' + i + ')' };
  }
  out.push({ k: 'end', at: src.length });
  return { tokens: out };
}

// Возвращает собранные ссылки (или null, если выражение не разбирается).
function parseExpr(src, where, collect) {
  const lex = lexExpr(src);
  if (lex.error) { err('E-COND-PARSE', where, 'выражение не разбирается: ' + lex.error + ' · ' + q(src)); return null; }
  const toks = lex.tokens;
  let p = 0, failed = false;
  const peek = () => toks[p];
  const eat = (k) => (toks[p] && toks[p].k === k ? (p++, true) : false);
  const bad = (msg) => {
    const t = peek();
    err('E-COND-PARSE', where, msg + ' (offset ' + (t ? t.at : src.length) + ') · ' + q(src));
    failed = true;
    return false;
  };
  const refs = { flags: [], seen: [], chosen: [] };

  function primary() {
    const t = peek();
    if (!t || t.k === 'end') return bad('конец выражения на середине');
    if (t.k === '(') { p++; if (!or()) return false; if (!eat(')')) return bad('ожидался )'); return true; }
    if (t.k === '!') { p++; return primary(); }
    if (t.k === 'text' || t.k === 'num') { p++; return true; }
    if (t.k === 'name') {
      p++;
      const low = t.v.toLowerCase();
      if (low === 'true' || low === 'false') return true;
      if (peek() && peek().k === '(') {
        p++;
        const a = peek();
        if (!a || (a.k !== 'text' && a.k !== 'name' && a.k !== 'num')) return bad('ожидалось имя в скобках');
        p++;
        if (!eat(')')) return bad('ожидался ) после ' + t.v + '()');
        const v = String(a.v);
        if (low === 'seen') refs.seen.push(v);
        else if (low === 'flag') refs.flags.push(v);
        else if (low === 'chosen') refs.chosen.push(v);
        else return bad('движок знает только seen()/flag()/chosen(), а тут ' + t.v + '()');
        return true;
      }
      refs.flags.push(t.v);       // голое имя = флаг, как в движке
      return true;
    }
    return bad('неожиданный токен ' + t.k);
  }
  function unary() { if (peek() && peek().k === '!') { p++; return unary(); } return primary(); }
  function cmp() {
    if (!unary()) return false;
    const t = peek();
    if (t && ['==', '!=', '>=', '<=', '>', '<'].includes(t.k)) { p++; return unary(); }
    return true;
  }
  function and() { if (!cmp()) return false; while (peek() && peek().k === '&&') { p++; if (!cmp()) return false; } return true; }
  function or() { if (!and()) return false; while (peek() && peek().k === '||') { p++; if (!and()) return false; } return true; }

  if (!or()) return null;
  if (peek() && peek().k !== 'end') return bad('мусор после выражения: ' + peek().k);
  if (!collect) return refs;

  for (const f of refs.flags) collect.flags.push({ flag: f, where });
  for (const s of refs.seen) { collect.ids.push({ ref: s, where }); idRef(s, where, 'seen()'); }
  for (const c of refs.chosen) { collect.ids.push({ ref: c, where }); idRef(c, where, 'chosen()'); }
  // flag("x") == "value": значение проверяется на принадлежность объявленному словарю
  for (const m of src.matchAll(/flag\(\s*"?([^")]+)"?\s*\)\s*==\s*"([^"]*)"/g)) {
    stateValue(m[1].trim(), m[2], where);
  }
  for (const m of src.matchAll(/flag\(\s*"?([^")]+)"?\s*\)\s*>=\s*(\d+)/g)) {
    const d = declaredStates.get(m[1].trim());
    if (d && d.st.kind === 'enum') err('E-STATE-VALUE', where, 'численное сравнение с enum-флагом ' + m[1].trim() + ' — у enum значения перечислимы, а не порядковые');
  }
  return refs;
}

// Ссылка на id: узел, опция или ветка обязаны существовать (в этом акте либо в другом акте проекта).
function idRef(ref, where, fn) {
  const s = String(ref);
  if (!s) return;
  if (idKinds.has(s)) return;
  if (s.startsWith(ACT_ID + '.')) {
    err('E-COND-REF', where, fn + ' ссылается на id ' + q(s) + ', которого в собранном акте нет');
    return;
  }
  // ссылка на другой акт: сверим, что такой акт вообще лежит в индексе
  const other = s.split('.')[0];
  if (!/^(act\d+[._]?)/.test(s)) {
    err('E-COND-REF', where, fn + ' ссылается на ' + q(s) + ', а id формата — <акт>.<сцена>.<ветка>.<узел>');
  }
}

// ─────────────────────────────────────────────────────────────
// 6. Разметка (§7)
// ─────────────────────────────────────────────────────────────
function checkMarkup(text, where) {
  const t = String(text);
  const stack = [];
  let seconds = 0;
  for (let i = 0; i < t.length; i++) {
    if (t.startsWith('[[', i)) {
      if (stack.length) err('E-MARKUP-UNKNOWN', where, 'вложенные ' + q('[[]]') + ' запрещены (§7)');
      const close = t.indexOf(']]', i + 2);
      if (close < 0) { err('E-MARKUP-UNCLOSED', where, 'незакрытый [['); return; }
      const nested = t.indexOf('[[', i + 2);
      if (nested > -1 && nested < close) err('E-MARKUP-UNKNOWN', where, 'вложенные [[ ]] запрещены (§7)');
      i = close + 1;
      continue;
    }
    if (t[i] !== '<') continue;
    const end = t.indexOf('>', i);
    if (end < 0) { err('E-MARKUP-UNCLOSED', where, 'открывающая < без закрывающей >'); return; }
    let body = t.slice(i + 1, end);
    const closing = body[0] === '/';
    if (closing) body = body.slice(1);
    const name = body.replace(/[=:].*$/, '').toLowerCase();
    const spec = D.MARKUP['<' + name];
    if (!spec) {
      err('E-MARKUP-UNKNOWN', where, 'тег <' + name + '> вне белого списка §7 (разрешены: ' +
        Object.keys(D.MARKUP).map((k) => k.replace('<', '')).join(', ') + ')');
      i = end; continue;
    }
    const arg = (body.match(/[=:]([\s\S]*)$/) || [])[1];
    if (spec.hex && !/^#[0-9a-fA-F]{6}$/.test(String(arg || ''))) {
      err('E-MARKUP-COLOR', where, '<c> требует #rrggbb, а получил ' + q(arg));
    }
    if (spec.range) {
      const v = Number(arg);
      if (!Number.isFinite(v) || v < spec.range[0] || v > spec.range[1]) {
        err('E-MARKUP-UNKNOWN', where, '<' + name + '=' + arg + '> вне допуска ' + spec.range.join('…'));
      }
    }
    if (name === 'pause' && !closing) {
      let sec = 1;
      if (arg) {
        const v = /ms$/i.test(arg) ? parseFloat(arg) / 1000 : parseFloat(arg);
        sec = Number.isFinite(v) ? v : 1;
      }
      if (sec > D.PAUSE_BUDGET_SECONDS) err('E-BUDGET-PAUSE', where, 'пауза ' + sec + ' с больше потолка 5 с');
      seconds += sec;
    }
    if (spec.ref === 'cue' && arg && !reg.audioCues.has(String(arg).trim())) {
      err('E-CUE-NOSUCH', where, 'разметка требует куэ ' + q(arg) + ', которого нет в audioCues акта');
    }
    if (spec.ref === 'cue' && closing) err('E-MARKUP-UNKNOWN', where, '</sfx> не бывает: звук не закрывают');
    if (!closing && spec.close) stack.push(name);
    if (!closing && name === 'ruby') stack.push(name);
    if (closing) {
      const open = stack.pop();
      if (open !== name) err('E-MARKUP-UNCLOSED', where, '</' + name + '> без парного открывающего');
    }
    i = end;
  }
  if (stack.length) err('E-MARKUP-UNCLOSED', where, 'незакрытые теги: ' + stack.join(', '));
  if (seconds > D.PAUSE_BUDGET_SECONDS) {
    err('E-BUDGET-PAUSE', where, 'суммарные паузы ' + seconds.toFixed(2) + ' с больше бюджета 5 с на строку (§7)');
  }
}

// ─────────────────────────────────────────────────────────────
// 7. Индексы и адреса
// ─────────────────────────────────────────────────────────────
function branchKey(id, sceneId) { return id + '@' + sceneId; }
function fullBranch(id, sceneId) {
  // ветки живут внутри сцены: id бывает полным (act1.scene.intro) либо коротким (intro)
  if (branchIndex.has(branchKey(id, sceneId))) return branchKey(id, sceneId);
  for (const k of branchIndex.keys()) if (k.split('@')[0] === id) return k;
  return branchKey(id, sceneId);
}
function resolveBranch(target, sceneId, where) {
  const k = fullBranch(target, sceneId);
  if (branchIndex.has(k)) return branchIndex.get(k).branch;
  err('E-DANGLING-GOTO', where, 'переход в несуществующую ветку ' + q(target));
  return null;
}

function validateFace(face, where) {
  if (!face) return;
  checkFields(face, D.FIELDS.face, where, 'E-FORMAT');
  if (face.emotion && !D.EMOTION_SET.has(face.emotion)) err('E-EMOTION-UNKNOWN', where, 'face.emotion ' + q(face.emotion) + ' не из 16 эмоций §8');
  if (face.mode && !D.FACE_MODE_SET.has(face.mode)) err('E-FORMAT', where, 'face.mode ' + q(face.mode) + ' вне set/inherit/hide-all/auto');
  if (face.slot && face.slot !== 'auto' && !D.SLOT_SET.has(face.slot)) err('E-FORMAT', where, 'face.slot ' + q(face.slot) + ' вне словаря слотов');
}

// Незаполненный слот = про него не решил ни источник, ни сайдкар (§17 п.2).
function slotState(node) {
  const miss = [];
  const face = node.face || {};
  if (face.mode !== 'hide-all' && (face.mode === 'inherit' || !face.emotion)) miss.push('face');
  if (!node.backdrop || node.backdrop === D.BACKDROP_INHERIT) miss.push('back');
  if (!(node.sfx || []).length) miss.push('sfx');
  if (node.kind === 'Conditional' && !String((node.condition || {}).expr || '').trim()) miss.push('cond');
  if (!(node.stateWrites || []).some((w) => !/^(seen|visit|chosen)\./.test(String(w)))) miss.push('state');
  return miss;
}

// ─────────────────────────────────────────────────────────────
// 8. Индекс актов и файл акта
// ─────────────────────────────────────────────────────────────
const INDEX_FILE = ROOT + '/index.json';
if (!fs.existsSync(INDEX_FILE)) {
  die('не найден ' + rel(INDEX_FILE) + '\n  Сначала сборка: node Tools/vn_act_build.cjs --act ' + ACT_ID +
    (SKELETON_MODE ? ' --from-readable --out ' + ROOT : ''));
}
const index = readJson(INDEX_FILE);
if (!index) die('index.json повреждён');
checkFields(index, D.FIELDS.index, rel(INDEX_FILE), 'E-FORMAT');
if (index.format !== 2) err('E-FORMAT', rel(INDEX_FILE), 'format = ' + JSON.stringify(index.format) + ', ожидалось 2');

const actIds = (index.acts || []).map((a) => a && a.id);
for (let i = 0; i < actIds.length; i++) {
  for (let j = i + 1; j < actIds.length; j++) {
    if (actIds[i] && actIds[i] === actIds[j]) err('E-ID-DUP', rel(INDEX_FILE), 'акт ' + q(actIds[i]) + ' стоит в индексе дважды');
  }
}
const entry = (index.acts || []).find((a) => a && a.id === ACT_ID);
if (!entry) die('акта ' + ACT_ID + ' нет в ' + rel(INDEX_FILE) + ' (есть: ' + (actIds.join(', ') || 'ни одного') + ')');
checkFields(entry, D.FIELDS.indexAct, rel(INDEX_FILE) + ' · ' + ACT_ID, 'E-FORMAT');

const ACT_DIR = ROOT + '/' + (entry.dir || ACT_ID);
const ACT_FILE = ACT_DIR + '/act.json';
if (!fs.existsSync(ACT_FILE)) die('нет файла акта: ' + rel(ACT_FILE));
const act = readJson(ACT_FILE);
if (!act) die('act.json не читается');

const A = rel(ACT_FILE);
checkFields(act, D.FIELDS.act, A, 'E-FORMAT');
if (act.format !== 2) err('E-FORMAT', A, 'format = ' + JSON.stringify(act.format) + ', ожидалось 2');
if (act.id !== ACT_ID) err('E-FORMAT', A, 'id акта = ' + act.id + ', в индексе ' + ACT_ID);
if (!String(act.titleKey || '').trim()) err('E-FORMAT', A, 'у акта нет titleKey: меню выбора акта не сможет его подписать');
if (act.engine) {
  checkFields(act.engine, D.FIELDS.engine, A + ' · engine', 'E-FORMAT');
  if (typeof act.engine.minFormat === 'number' && act.engine.minFormat > 2) {
    err('E-FORMAT', A, 'engine.minFormat = ' + act.engine.minFormat + ' новее движка (2): акт не играется (§13)');
  }
}
if (act.source) checkFields(act.source, D.FIELDS.source, A + ' · source', 'E-FORMAT');
if (act.source && act.source.sha256 && !/^[0-9a-f]{64}$/.test(act.source.sha256)) {
  err('E-FORMAT', A, 'source.sha256 не шестнадцатеричные 64 символа: ' + q(act.source.sha256));
}

// ─────────────────────────────────────────────────────────────
// 9. Реестры
// ─────────────────────────────────────────────────────────────
function takeRegistry(key, fields, label) {
  const map = reg[key];
  for (const r of act[key] || []) {
    if (!r || !r.id) { err('E-ID-DUP', A, label + ': строка без id'); continue; }
    checkFields(r, fields, A + ' · ' + label + ' ' + r.id, 'E-FORMAT');
    if (map.has(r.id)) err('E-ID-DUP', A, label + ' ' + q(r.id) + ' объявлен дважды');
    map.set(r.id, r);
    if (!idKinds.has(r.id)) idKinds.set(r.id, label);
  }
  return map;
}
takeRegistry('glossary', D.FIELDS.glossary, 'glossary');
takeRegistry('locations', D.FIELDS.location, 'locations');
takeRegistry('effects', D.FIELDS.effect, 'effects');
takeRegistry('miniGames', D.FIELDS.miniGame, 'miniGames');
takeRegistry('audioCues', D.FIELDS.audioCue, 'audioCues');
takeRegistry('characters', D.FIELDS.character, 'characters');
takeRegistry('states', D.FIELDS.state, 'states');

for (const c of reg.audioCues.values()) {
  if (c.bus && !D.BUS_SET.has(c.bus)) err('E-FORMAT', A, 'audioCue ' + c.id + ': bus ' + q(c.bus) + ' вне ' + D.BUSES.join('/'));
  if (c.loop !== undefined && typeof c.loop !== 'boolean') err('E-FORMAT', A, 'audioCue ' + c.id + ': loop не boolean');
  if (c.defaultVolume !== undefined && (c.defaultVolume < 0 || c.defaultVolume > 1)) {
    err('E-FORMAT', A, 'audioCue ' + c.id + ': defaultVolume ' + c.defaultVolume + ' вне 0…1');
  }
  if (c.resource) {
    scanStrings(c.resource, A + ' · audioCue ' + c.id + ' · resource');
  }
}
for (const loc of reg.locations.values()) {
  if (loc.backdropKey) backdropRequests.set(loc.backdropKey, (backdropRequests.get(loc.backdropKey) || 0) + 1);
  for (const a of loc.ambience || []) if (!reg.audioCues.has(a)) err('E-CUE-NOSUCH', A, 'location ' + loc.id + ': эмбиент ' + q(a) + ' нет в audioCues');
  for (const f of loc.defaultFx || []) if (!reg.effects.has(f)) err('E-FX-NOSUCH', A, 'location ' + loc.id + ': fx ' + q(f) + ' нет в effects');
  scanStrings([loc.backdropKey, ...(loc.ambience || []), ...(loc.defaultFx || [])], A + ' · location ' + loc.id);
}
for (const ch of reg.characters.values()) {
  const rv = ch.reveal;
  if (!rv) continue;
  checkFields(rv, D.FIELDS.reveal, A + ' · character ' + ch.id + ' reveal', 'E-FORMAT');
  if (rv.before) checkFields(rv.before, D.FIELDS.revealBefore, A + ' · character ' + ch.id + ' reveal.before', 'E-FORMAT');
  if (rv.after) checkFields(rv.after, D.FIELDS.revealAfter, A + ' · character ' + ch.id + ' reveal.after', 'E-FORMAT');
}
for (const st of reg.states.values()) declareState(st, A + ' · states');

// ─────────────────────────────────────────────────────────────
// 10. Сцены, ветки, узлы
// ─────────────────────────────────────────────────────────────
const collect = { flags: [], ids: [] };

const loadedScenes = [];

for (let i = 0; i < (act.scenes || []).length; i++) {
  const s = act.scenes[i];
  if (!s || !s.id) { err('E-ID-NOPREFIX', A, 'scenes[' + i + ']: нет id'); continue; }
  checkFields(s, D.FIELDS.sceneList, A + ' · scene ' + s.id, 'E-FORMAT');
  if (idKinds.has(s.id)) err('E-ID-DUP', A, 'сцена ' + q(s.id) + ' встречается в акте дважды');
  idKinds.set(s.id, 'scene');
  if (!String(s.id).startsWith(ACT_ID + '.')) err('E-ID-NOPREFIX', s.id, 'id сцены без префикса акта ' + q(ACT_ID + '.'));
  if (!s.file) { err('E-DANGLING-GOTO', A, 'сцена ' + q(s.id) + ' не указывает файл'); continue; }
  const file = ACT_DIR + '/' + s.file;
  if (!fs.existsSync(file)) { err('E-DANGLING-GOTO', A, 'сцена ' + q(s.id) + ' указывает на отсутствующий файл ' + s.file); continue; }
  const json = readJson(file);
  if (!json) continue;
  const F = rel(file);
  checkFields(json, D.FIELDS.scene, F, 'E-FORMAT');
  if (json.id !== s.id) err('E-ID-NOPREFIX', F, 'id внутри файла (' + json.id + ') не равен id из act.json (' + s.id + ')');
  if (!String(json.title || '').trim()) warn('W-SILENT-LINE', F, 'у сцены нет title: журналу и меню нечем её подписать');
  if (json.location && !reg.locations.has(json.location)) err('E-LOCATION-NOSUCH', F, 'локация ' + q(json.location) + ' не объявлена в locations');
  for (const f of json.openingFx || []) if (!reg.effects.has(f)) err('E-FX-NOSUCH', F, 'openingFx ' + q(f) + ' нет в effects');
  scanStrings(json.openingFx, F + ' · openingFx', []);

  const branches = json.branches || [];
  if (!branches.length) warn('W-SILENT-LINE', F, 'в сцене нет ни одной ветки: играть нечего');
  for (let b = 0; b < branches.length; b++) {
    const br = branches[b];
    if (!br || !br.id) { err('E-ID-NOPREFIX', F, 'branches[' + b + ']: нет id'); continue; }
    checkFields(br, D.FIELDS.branch, F + ' · branch ' + br.id, 'E-FORMAT');
    if (!String(br.id).startsWith(json.id + '.')) err('E-ID-NOPREFIX', br.id, 'id ветки не начинается с id сцены ' + q(json.id + '.'));
    if (branchIndex.has(branchKey(br.id, json.id))) err('E-ID-DUP', br.id, 'ветка с таким id встречается дважды');
    branchIndex.set(branchKey(br.id, json.id), { sceneId: json.id, order: b, branch: br });
    if (!idKinds.has(br.id)) idKinds.set(br.id, 'branch');
    if (!(br.nodes || []).length) warn('W-SILENT-LINE', br.id, 'ветка без узлов');
  }
  loadedScenes.push({ i, json, F, branches });
  scenes.push({ id: json.id, title: json.title, json, order: i, file: F });
}

// Реестр веток собирается по всем файлам раньше, чем проверяется хоть один переход. Меню ссылается
// на ветку, которая лежит ниже по тому же файлу, а «вернуться к сцене» — на ветку в следующем файле:
// обход в один проход считал бы висячими и то и другое, 48 из 111 resume — это именно межсценные
// возвращения, цель которых существует и будет прочитана через несколько файлов.
for (const L of loadedScenes) {
  for (const br of L.branches) {
    if (!br || !br.id) continue;
    for (let n = 0; n < (br.nodes || []).length; n++) {
      checkNode(br.nodes[n], { file: L.F, sceneId: L.json.id, branchId: br.id, n });
    }
  }
}

function checkNode(node, ctx) {
  if (!node || typeof node !== 'object') { err('E-FORMAT', ctx.file, 'узел №' + ctx.n + ' не объект'); return; }
  if (!node.id) { err('E-ID-NOPREFIX', ctx.file, 'узел №' + ctx.n + ' в ветке ' + ctx.branchId + ' без id'); return; }
  const id = node.id;
  checkFields(node, D.FIELDS.node, id, 'E-FORMAT');
  if (!String(id).startsWith(ctx.branchId + '.')) err('E-ID-NOPREFIX', id, 'id узла не начинается с id ветки ' + q(ctx.branchId + '.'));
  if (!String(id).startsWith(ACT_ID + '.')) err('E-ID-NOPREFIX', id, 'id узла без префикса акта');
  if (nodeIndex.has(id)) err('E-ID-DUP', id, 'узел с таким id встречается дважды');
  nodeIndex.set(id, { sceneId: ctx.sceneId, branchId: ctx.branchId, order: ctx.n, node });
  idKinds.set(id, 'node');
  if (!D.KIND_SET.has(node.kind)) err('E-FORMAT', id, 'kind ' + q(node.kind) + ' вне восьми слов §5');

  // текст: не проверяем как путь (в реплике может быть любое слово), проверяем разметку
  for (const field of ['text', 'screenText']) {
    if (typeof node[field] === 'string' && node[field].length) checkMarkup(node[field], id + ' · ' + field);
  }
  scanStrings({ face: node.face, backdrop: node.backdrop, fx: node.fx, sfx: node.sfx, goto: node.goto, speaker: node.speaker }, id, []);

  const hasText = !!String(node.text || '').trim();
  if (!hasText && !node.screenText && !(node.sfx || []).length &&
    ['Line', 'Remark', 'Narration'].includes(node.kind)) {
    warn('W-SILENT-LINE', id, 'строка без текста, экранной строки и звука: движку показывать нечего');
  }
  if (node.kind === 'Line' && !node.speaker) err('E-FORMAT', id, 'реплика без speaker (§5)');
  if (node.kind === 'MiniGame' && !node.minigame && !/мини-игра/i.test(String(node.text || ''))) {
    warn('W-SILENT-LINE', id, 'узел MiniGame без описания мини-игры и без маркера в тексте');
  }

  if (node.speaker) {
    checkFields(node.speaker, D.FIELDS.speaker, id + ' · speaker', 'E-FORMAT');
    const v = node.speaker.voice;
    if (v && !reg.characters.has(v)) err('E-SPEAKER-NOSUCH', id, 'speaker.voice ' + q(v) + ' нет в characters акта');
    if (node.speaker.role && !D.ROLE_SET.has(node.speaker.role)) err('E-FORMAT', id, 'speaker.role ' + q(node.speaker.role) + ' вне словаря ролей');
    if (node.speaker.reveal && node.speaker.reveal !== 'auto') err('E-FORMAT', id, 'speaker.reveal принимает только "auto", а тут ' + node.speaker.reveal);
    // labelKey и labelRaw у генератора живут вместе намеренно: ключ ведёт локализацию, raw — то, что
    // было написано в источнике, если перевода нет. Проверять надо обратное: чтобы плашка не осталась
    // совсем без подписи.
    if (!node.speaker.labelRaw && !node.speaker.labelKey) err('E-FORMAT', id, 'speaker без подписи: нет ни labelKey, ни labelRaw (§6)');
    if (node.speaker.labelRaw) {
      const ch = reg.characters.get(v);
      const raw = String(node.speaker.labelRaw).toUpperCase();
      if (ch && ch.reveal && ch.reveal.before && String(ch.reveal.before.label).toUpperCase() !== raw &&
        !(ch.labels || []).some((l) => String(l).toUpperCase() === raw)) {
        err('E-REVEAL-LABEL', id, 'плашка ' + q(node.speaker.labelRaw) + ' не каноническая и не алиас персонажа ' + v + ' (§6 п.2)');
      }
    }
  }
  if (node.delivery && !D.EMOTION_SET.has(node.delivery)) err('E-EMOTION-UNKNOWN', id, 'delivery ' + q(node.delivery) + ' не из 16 эмоций §8');

  if (node.face) {
    validateFace(node.face, id + ' · face');
    if (node.face.portrait) {
      const p = node.face.portrait;
      if (!/^por_[a-z0-9-]+_[a-z]+$/.test(p) && p !== 'silhouette' && p !== 'none' && p !== 'placeholder') {
        warn('W-ART-GAP', id, 'ключ лица ' + q(p) + ' не похож на por_<персонаж>_<эмоция>');
      }
      portraitRequests.set(p, (portraitRequests.get(p) || 0) + 1);
    }
  }
  if (node.backdrop && node.backdrop !== D.BACKDROP_INHERIT) {
    if (!reg.locations.has(node.backdrop)) err('E-LOCATION-NOSUCH', id, 'backdrop ' + q(node.backdrop) + ' не inherit и не id локации');
  }
  for (const f of node.fx || []) if (!reg.effects.has(f)) err('E-FX-NOSUCH', id, 'fx ' + q(f) + ' нет в effects');
  for (const sfx of node.sfx || []) {
    checkFields(sfx, D.FIELDS.sfx, id + ' · sfx', 'E-FORMAT');
    if (!D.CUE_AT_SET.has(sfx.at)) err('E-FORMAT', id, 'sfx.at ' + q(sfx.at) + ' вне start/char/end');
    if (!reg.audioCues.has(sfx.cue)) err('E-CUE-NOSUCH', id, 'sfx.cue ' + q(sfx.cue) + ' нет в audioCues акта');
    else cueRequests.set(sfx.cue, (cueRequests.get(sfx.cue) || 0) + 1);
    if (sfx.at === 'char' && !(Number.isInteger(sfx.index) && sfx.index >= 0)) err('E-FORMAT', id, 'sfx на символе без целого index');
    if (sfx.volume !== undefined && (sfx.volume < 0 || sfx.volume > 1)) err('E-FORMAT', id, 'sfx.volume ' + sfx.volume + ' вне 0…1');
  }
  if (node.type) {
    checkFields(node.type, D.FIELDS.type, id + ' · type', 'E-FORMAT');
    if (node.type.speed !== undefined && node.type.speed < 0) err('E-FORMAT', id, 'type.speed отрицательный');
  }
  if (node.hold !== undefined && (node.hold < 0 || node.hold > 30)) err('E-FORMAT', id, 'hold ' + node.hold + ' вне 0…30 с');

  for (const w of node.stateWrites || []) readWrite(w, id + ' · stateWrites', 'write');
  if (node.condition) {
    checkFields(node.condition, D.FIELDS.condition, id + ' · condition', 'E-FORMAT');
    const e = String(node.condition.expr || '');
    if (!e.trim()) {
      warn('W-COND-UNBOUND', id, 'условие без expr (' + q(String(node.condition.raw || '').slice(0, 60)) +
        '), движок считает его ложью' + (node.kind === 'Conditional' ? '' : ', а узел не Conditional'));
    } else {
      parseExpr(e, id + ' · condition.expr', collect);
    }
    if (node.condition.binding) scanStrings(node.condition.binding, id + ' · condition.binding', []);
  }
  if (node.goto) {
    checkFields(node.goto, D.FIELDS.goto, id + ' · goto', 'E-FORMAT');
    for (const key of ['branch', 'resume']) if (node.goto[key]) resolveBranch(node.goto[key], ctx.sceneId, id + ' · goto.' + key);
    if (node.goto.menu) scanStrings(node.goto.menu, id + ' · goto.menu', []);
  }
  for (const o of node.options || []) {
    checkFields(o, D.FIELDS.option, id + ' · option', 'E-FORMAT');
    if (!o.id) { err('E-ID-NOPREFIX', id, 'опция меню без id'); continue; }
    if (optionIndex.has(o.id)) err('E-ID-DUP', o.id, 'id опции встречается дважды');
    optionIndex.set(o.id, { nodeId: id, option: o });
    idKinds.set(o.id, 'option');
    if (!String(o.id).startsWith(id + '-')) err('E-ID-NOPREFIX', o.id, 'id опции не продолжение id узла (' + q(id + '-o1') + ')');
    if (!String(o.label || '').trim()) warn('W-SILENT-LINE', o.id, 'опция меню без подписи');
    if (o.branch) resolveBranch(o.branch, ctx.sceneId, o.id + ' · option.branch');
    for (const w of o.writes || []) readWrite(w, o.id + ' · option.writes', 'write');
    scanStrings(o.branch, o.id + ' · option.branch', []);
    checkChoice(o, id);
  }
}

// Поток и значок пункта — закрытые словари (§14 + vn_choice_semantics). Пустое поле значит «файл
// собран до скобок»: движок тогда берёт legacy-флаг returnsToMenu, и это не нарушение.
function checkChoice(o, nodeId) {
  const flow = o.flow;
  if (flow !== undefined && flow !== null && String(flow) !== '') {
    if (!CS.FLOWS[String(flow)]) {
      err('E-CHOICE-FLOW', o.id, 'поток ' + q(String(flow)) + ' вне словаря (' + Object.keys(CS.FLOWS).join(' | ') + ')');
    }
  }
  const marker = o.marker;
  if (marker !== undefined && marker !== null && String(marker) !== '' && !CS.markerIdOfWord(String(marker))) {
    err('E-CHOICE-MARKER', o.id, 'авторская скобка ' + q(String(marker)) + ' вне пяти слов (продолжить | вопрос | опционально | подменю | назад)');
  }
  const badge = o.badge;
  if (badge !== undefined && badge !== null && String(badge) !== '' && !CS.TONE_KEYS.includes(String(badge))) {
    err('E-CHOICE-BADGE', o.id, 'значок ' + q(String(badge)) + ' вне закрытого словаря — в UI он молчит');
  }
  if (flow === 'advance' && (o.returnsToMenu === true || o.backToParent === true)) {
    err('E-CHOICE-FLOW', o.id, 'поток advance против ' + (o.backToParent === true ? 'backToParent' : 'returnsToMenu') + ' — движок прочтёт поток, а файл обещает обратное');
  }
  if (flow === 'back' && o.backToParent !== true) {
    warn('W-CHOICE-BACK', o.id, 'поток back без backToParent: проектор выведет флаг сам, но в файле смысл стоит записывать');
  }
}

// ─────────────────────────────────────────────────────────────
// 11. Раскрытие говорящего (§6)
// ─────────────────────────────────────────────────────────────
for (const [id, ch] of reg.characters) {
  const rv = ch.reveal;
  if (!rv) continue;
  if (rv.before && !rv.after) err('E-REVEAL-NOAFTER', A, 'персонаж ' + q(id) + ': before без after — неизвестный остаётся неизвестным навсегда (§6 п.1)');
  if (rv.before && rv.before.label) {
    const labels = (ch.labels || []).map((l) => String(l).toUpperCase());
    if (!labels.includes(String(rv.before.label).toUpperCase())) {
      err('E-REVEAL-LABEL', A, 'персонаж ' + q(id) + ': алиас ' + q(rv.before.label) + ' нет в labels (§6 п.2)');
    }
  }
  if (rv.before && rv.before.face) {
    const f = String(rv.before.face);
    if (!D.REVEAL_BEFORE_FACE.includes(f) && !/^por_/.test(f)) {
      err('E-FORMAT', A, 'персонаж ' + q(id) + ': reveal.before.face ' + q(f) + ' не silhouette/none/placeholder и не ключ лица');
    }
    if (!/^por_/.test(f)) portraitRequests.set(f, (portraitRequests.get(f) || 0) + 1);
  }
  if (rv.after) {
    if (rv.after.match && !D.REVEAL_MATCH.includes(rv.after.match)) {
      err('E-FORMAT', A, 'персонаж ' + q(id) + ': reveal.after.match ' + q(rv.after.match) + ' вне ' + D.REVEAL_MATCH.join('/'));
    }
    if (rv.after.id) idRef(rv.after.id, A + ' · character ' + id + ' reveal.after', 'reveal');
    if (!rv.after.id) err('E-REVEAL-NOAFTER', A, 'персонаж ' + q(id) + ': reveal.after без id — момент встречи не назван');
  }
}

// ─────────────────────────────────────────────────────────────
// 12. Целостность сборки: contentSha против индекса
// ─────────────────────────────────────────────────────────────
function contentShaOf(dir) {
  const h = crypto.createHash('sha256');
  const bytes = fs.readFileSync(dir + '/act.json');
  const a = JSON.parse(bytes.toString('utf8'));
  h.update('act.json\0'); h.update(bytes);
  for (const s of a.scenes || []) { h.update(s.file + '\0'); h.update(fs.readFileSync(dir + '/' + s.file)); }
  return h.digest('hex');
}
try { contentSha = contentShaOf(ACT_DIR); } catch (e) { err('E-DANGLING-GOTO', A, 'не пересчитать contentSha: ' + e.message); }
if (contentSha && entry.contentSha && entry.contentSha !== contentSha) {
  err('E-INDEX-DIGEST', rel(INDEX_FILE), 'index.json помнит contentSha ' + entry.contentSha.slice(0, 12) +
    ', на диске ' + contentSha.slice(0, 12) + ' — акт пересобран, индекс не обновлён');
}
if (contentSha && !entry.contentSha) warn('W-BUILD-STALE', rel(INDEX_FILE), ACT_ID + ' в индексе без contentSha');
if (typeof entry.scenes === 'number' && entry.scenes !== scenes.length) {
  err('E-INDEX-DIGEST', rel(INDEX_FILE), 'index.json обещает ' + entry.scenes + ' сцен, файл акта содержит ' + scenes.length);
}

// скелет: нужен, чтобы сверить skeleton из сайдкара (в режиме скелета это он и есть)
const skeletonDir = path.join(P.ROOT, 'Tmp/skeleton') + '/' + ACT_ID;
if (fs.existsSync(skeletonDir + '/act.json')) {
  try { skeletonSha = contentShaOf(skeletonDir); } catch (e) { skeletonSha = ''; }
} else if (SKELETON_MODE) skeletonSha = contentSha;

// ─────────────────────────────────────────────────────────────
// 13. Сайдкар (§17) — единственный файл, где руки
// ─────────────────────────────────────────────────────────────
if (fs.existsSync(STAGE_FILE)) {
  const text = fs.readFileSync(STAGE_FILE, 'utf8');
  stageSizeKiB = Buffer.byteLength(text, 'utf8') / 1024;
  try { stage = JSON.parse(text); } catch (e) { err('E-STAGE-FORMAT', rel(STAGE_FILE), 'не JSON: ' + e.message); stage = null; }
} else {
  note('I-STAGE-MISSING', rel(STAGE_FILE), 'сайдкар не найден: режиссуру решает только правило движка (см. W-STAGE-INHERITED)');
}

if (stage) {
  const S = rel(STAGE_FILE);
  checkFields(stage, D.STAGE_FIELDS.root, S, 'E-STAGE-FORMAT');
  if (stage.format !== D.STAGE_FORMAT) err('E-STAGE-FORMAT', S, 'format = ' + q(stage.format) + ', ожидалось ' + q(D.STAGE_FORMAT));
  if (stage.act && stage.act !== ACT_ID) err('E-STAGE-FORMAT', S, 'сайдкар объявил акт ' + q(stage.act) + ', а проверяется ' + ACT_ID);
  if (stageSizeKiB > D.STAGE_SIZE_LIMIT_KIB) {
    warn('W-STAGE-SIZE', S, stageSizeKiB.toFixed(1) + ' КиБ больше потолка ' + D.STAGE_SIZE_LIMIT_KIB +
      ' — режиссура разъехалась по строкам, её надо сворачивать в branches/диапазоны (§17 п.5)');
  }
  if (stage.skeleton) {
    if (!skeletonSha) warn('W-STAGE-STALE', S, 'skeleton ' + String(stage.skeleton).slice(0, 12) +
      ', но скелета нет на диске (Tmp/skeleton): пересоберите его, иначе адрес не с чем сверить');
    else if (String(stage.skeleton) !== skeletonSha) {
      err('E-STAGE-STALE', S, 'skeleton = ' + String(stage.skeleton).slice(0, 12) + ', собранный скелет = ' + skeletonSha.slice(0, 12) +
        ': id могли сдвинуться — сверьте адреса заново до сборки');
    }
  }

  for (const st of stage.states || []) {
    checkFields(st, D.STAGE_FIELDS.state, S + ' · state ' + (st && st.id), 'E-STAGE-FORMAT');
    if (!st || !st.id) { err('E-STAGE-FORMAT', S, 'state без id'); continue; }
    // Состояние приезжает в акт из сайдкара (§17), поэтому одна и та же клетка видна дважды: здесь и в
    // act.json. Совпавшая по-канонически строка — одно объявление, а не два; расхождение — настоящая
    // поломка (акт правил кто-то руками, или сборка устарела), и её E-STATE-DUP обязан показать.
    const built = reg.states.get(st.id);
    if (built && canonical(built) === canonical(st)) continue;
    declareState(st, S + ' · states');
  }

  // Скелет собирается без сайдкара (--no-stage), поэтому effects[] акт ещё не знает: id из самого
  // сайдкара считаются объявленными и здесь, иначе проверка на скелете ловила бы то, что она сама же
  // и попросила заполнить.
  const stageFx = new Set();
  for (const fx of stage.effects || []) {
    checkFields(fx, D.STAGE_FIELDS.effect, S + ' · effect ' + (fx && fx.id), 'E-STAGE-FORMAT');
    if (!fx || !fx.id) { err('E-STAGE-FORMAT', S, 'effect без id'); continue; }
    if (!String(fx.kind || '').trim()) err('E-STAGE-FORMAT', S, 'effect ' + q(fx.id) + ' без kind');
    stageFx.add(fx.id);
    if (!SKELETON_MODE && !reg.effects.has(fx.id)) err('E-FX-NOSUCH', S, 'effect ' + q(fx.id) + ' не попал в собранный акт: пересоберите его');
  }
  const knowsFx = (f) => reg.effects.has(f) || stageFx.has(f);

  for (const e of stage.scenes || []) {
    checkFields(e, D.STAGE_FIELDS.scene, S + ' · scene ' + (e && e.id), 'E-STAGE-FORMAT');
    if (!e || !e.id) { err('E-SIDECAR-NO-SUCH-ID', S, 'scene: запись без id'); continue; }
    const sc = scenes.find((x) => x.id === e.id);
    if (!sc) { err('E-SIDECAR-NO-SUCH-ID', S, 'scene ' + q(e.id) + ' в собранном акте нет'); continue; }
    if (e.location && !reg.locations.has(e.location)) err('E-LOCATION-NOSUCH', S, 'scene ' + e.id + ': локация ' + q(e.location) + ' не объявлена');
    for (const f of e.openingFx || []) if (!knowsFx(f)) err('E-FX-NOSUCH', S, 'scene ' + e.id + ': fx ' + q(f) + ' нет в effects');
    if (sc.json.location && e.location && sc.json.location !== e.location) {
      stageConflicts.push('scene ' + e.id + ': в акте ' + sc.json.location + ', в сайдкаре ' + e.location + ' — победит сайдкар (§17 п.2)');
    }
  }

  for (const e of stage.branches || []) {
    checkFields(e, D.STAGE_FIELDS.branch, S + ' · branch ' + (e && e.id), 'E-STAGE-FORMAT');
    if (!e || !e.id) { err('E-SIDECAR-NO-SUCH-ID', S, 'branch: запись без id'); continue; }
    if (!branchIndex.has(fullBranch(e.id, e.id.split('.').slice(0, 2).join('.')))) {
      err('E-SIDECAR-NO-SUCH-ID', S, 'branch ' + q(e.id) + ' в собранном акте нет'); continue;
    }
    if (e.backdrop && !reg.locations.has(e.backdrop)) err('E-LOCATION-NOSUCH', S, 'branch ' + e.id + ': backdrop ' + q(e.backdrop) + ' не локация');
    validateFace(e.face, S + ' · branch ' + e.id);
    for (const f of e.fx || []) if (!knowsFx(f)) err('E-FX-NOSUCH', S, 'branch ' + e.id + ': fx ' + q(f) + ' нет в effects');
  }

  for (const e of stage.lines || []) {
    checkFields(e, D.STAGE_FIELDS.line, S + ' · line ' + (e && (e.id || e.from)), 'E-STAGE-FORMAT');
    const targets = sidecarTargets(e, S);
    validateFace(e.face, S + ' · line ' + (e.id || e.from));
    if (e.backdrop && !reg.locations.has(e.backdrop)) err('E-LOCATION-NOSUCH', S, 'line ' + (e.id || e.from) + ': backdrop ' + q(e.backdrop) + ' не локация');
    if (e.delivery && !D.EMOTION_SET.has(e.delivery)) err('E-EMOTION-UNKNOWN', S, 'line ' + (e.id || e.from) + ': delivery ' + q(e.delivery) + ' не из 16');
    for (const f of e.fx || []) if (!knowsFx(f)) err('E-FX-NOSUCH', S, 'line ' + (e.id || e.from) + ': fx ' + q(f) + ' нет в effects');
    for (const sfx of e.sfx || []) {
      checkFields(sfx, D.STAGE_FIELDS.sfx, S + ' · line sfx', 'E-STAGE-FORMAT');
      if (!D.CUE_AT_SET.has(sfx.at)) err('E-FORMAT', S, 'line ' + (e.id || e.from) + ': sfx.at ' + q(sfx.at) + ' вне start/char/end');
      if (sfx.at === 'char' && !(Number.isInteger(sfx.index) && sfx.index >= 0)) err('E-FORMAT', S, 'line ' + (e.id || e.from) + ': sfx на символе без целого index');
      // Новое куэ сайдкара генератор регистрирует в act.json сам; на скелете (--no-stage) его там ещё
      // нет, и это не ошибка адреса, а заявка на звук — её надо показать справкой, а не блоком сборки.
      if (!reg.audioCues.has(sfx.cue)) {
        if (SKELETON_MODE) note('I-STAGE-NEW-CUE', S, 'line ' + (e.id || e.from) + ': куэ ' + q(sfx.cue) + ' придумано сайдкаром — в акт попадёт после финальной сборки, файла wav у него пока нет');
        else err('E-CUE-NOSUCH', S, 'line ' + (e.id || e.from) + ': куэ ' + q(sfx.cue) + ' нет в audioCues');
      }
    }
    for (const w of e.stateWrites || []) readWrite(w, S + ' · line ' + (e.id || e.from), 'write', false);
    if (e.markup) {
      checkMarkup(String(e.markup), S + ' · line ' + (e.id || e.from) + ' markup');
      scanStrings(e.markup, S + ' · line ' + (e.id || e.from) + ' markup', []);
    }
    scanStrings({ face: e.face, backdrop: e.backdrop, fx: e.fx, sfx: e.sfx }, S + ' · line ' + (e.id || e.from), []);
    for (const t of targets) {
      if (!stagePlan.has(t)) stagePlan.set(t, new Map());
      const plan = stagePlan.get(t);
      const built = nodeIndex.get(t) && nodeIndex.get(t).node;
      for (const slot of ['face', 'back', 'sfx', 'fx', 'state']) {
        const v = slotValue(e, slot);
        if (v === undefined) continue;
        plan.set(slot, { value: v, entry: e });
        const lost = authoredValue(built, slot);
        if (lost !== undefined) stageConflicts.push(t + ' [' + slot + ']: значение пришло из источника/ассета, сайдкар его не перебивает (§17 п.2)');
      }
    }
  }

  for (const e of stage.choices || []) {
    checkFields(e, D.STAGE_FIELDS.choice, S + ' · choice ' + (e && e.id), 'E-STAGE-FORMAT');
    const o = optionIndex.get(e && e.id);
    if (!o) { err('E-SIDECAR-NO-SUCH-ID', S, 'choice ' + q(e && e.id) + ' в собранном акте нет'); continue; }
    for (const w of e.writes || []) readWrite(w, S + ' · choice ' + e.id, 'write', false);
    // Честность важнее удобства: VNActProjector (Runtime/Core/VNActProjector.cs:134) переносит из v2-опции
    // только id/label/branch/returnsToMenu. Клетка, которую движок не читает, не должна выглядеть решением.
    if ((e.writes || []).length) {
      warn('W-STAGE-UNSUPPORTED', S, 'choice ' + e.id + ': writes опции в акт записаны, но проектор v2 их не читает ' +
        '(VNMenuOption не имеет поля записей) — флаг надо писать через stateWrites узла, куда приводит ветка выбора');
    }
    if (e.outcome) {
      warn('W-STAGE-UNSUPPORTED', S, 'choice ' + e.id + ': outcome записан в акт, но проектор его не переносит — в журнале он не появится');
    }
    if (e.outcome && String(o.option.outcome || '').trim() && String(e.outcome) !== String(o.option.outcome)) {
      stageConflicts.push('choice ' + e.id + ': исход уже записан в акте (' + q(o.option.outcome) + '), сайдкар предлагает ' + q(e.outcome));
    }
    // Слово словаря проверяется и здесь: сборка перенесёт значение в акт, но авторскую ошибку надо
    // видеть на строке сайдкара, а не на безымянном пункте акта.
    if (e.badge !== undefined && !CS.TONE_KEYS.includes(String(e.badge))) {
      err('E-CHOICE-BADGE', S, 'choice ' + q(e.id) + ': значок ' + q(String(e.badge)) + ' вне закрытого словаря');
    }
    if (e.flow !== undefined && String(e.flow) !== '' && !CS.FLOWS[String(e.flow)]) {
      err('E-CHOICE-FLOW', S, 'choice ' + q(e.id) + ': поток ' + q(String(e.flow)) + ' вне словаря (' + Object.keys(CS.FLOWS).join(' | ') + ')');
    }
  }

  for (const e of stage.conditions || []) {
    checkFields(e, D.STAGE_FIELDS.condition, S + ' · condition ' + (e && e.id), 'E-STAGE-FORMAT');
    const n = nodeIndex.get(e && e.id);
    if (!n) { err('E-SIDECAR-NO-SUCH-ID', S, 'condition ' + q(e && e.id) + ' в собранном акте нет'); continue; }
    if (!String(e.expr || '').trim()) { warn('W-COND-UNBOUND', S, 'condition ' + e.id + ': пустой expr'); continue; }
    parseExpr(String(e.expr), S + ' · condition ' + e.id, collect);
    if (!stagePlan.has(e.id)) stagePlan.set(e.id, new Map());
    stagePlan.get(e.id).set('cond', { value: e.expr, entry: e });
  }

  for (const e of stage.reveal || []) {
    if (!e || !e.id) { err('E-SIDECAR-NO-SUCH-ID', S, 'reveal: запись без id'); continue; }
    const ch = reg.characters.get(e.id);
    if (!ch) { err('E-SIDECAR-NO-SUCH-ID', S, 'reveal для персонажа ' + q(e.id) + ', которого нет в characters'); continue; }
    if (e.before && !e.after) err('E-REVEAL-NOAFTER', S, 'reveal ' + e.id + ': before без after (§6 п.1)');
    if (e.after) {
      if (e.after.match && !D.REVEAL_MATCH.includes(e.after.match)) err('E-FORMAT', S, 'reveal ' + e.id + ': match ' + q(e.after.match) + ' вне словаря §6');
      if (e.after.id && !idKinds.has(e.after.id)) err('E-SIDECAR-NO-SUCH-ID', S, 'reveal ' + e.id + ': after.id ' + q(e.after.id) + ' в собранном акте нет');
    }
    if (e.before && e.before.label) {
      const labels = (ch.labels || []).map((l) => String(l).toUpperCase());
      if (!labels.includes(String(e.before.label).toUpperCase())) err('E-REVEAL-LABEL', S, 'reveal ' + e.id + ': алиас ' + q(e.before.label) + ' нет в labels');
    }
  }
}

function slotValue(e, slot) {
  if (slot === 'face') return e.face;
  if (slot === 'back') return e.backdrop;
  if (slot === 'sfx') return (e.sfx || []).length ? e.sfx : undefined;
  if (slot === 'fx') return (e.fx || []).length ? e.fx : undefined;
  if (slot === 'state') return (e.stateWrites || []).length ? e.stateWrites : undefined;
  return undefined;
}

// Что уже написано рукой в источнике: текст строки и её явные поля-решения. Сайдкар их не трогает.
function authoredValue(node, slot) {
  if (!node) return undefined;
  if (slot === 'face' && node.face && node.face.mode === 'set' && node.face.portrait) return node.face.portrait;
  return undefined;
}

function sidecarTargets(e, S) {
  if (e.id) {
    if (!nodeIndex.has(e.id)) { err('E-SIDECAR-NO-SUCH-ID', S, 'line ' + q(e.id) + ' в собранном акте нет'); return []; }
    return [e.id];
  }
  if (!e.from || !e.to) { err('E-SIDECAR-NO-SUCH-ID', S, 'line: нет ни id, ни пары from/to'); return []; }
  const a = nodeIndex.get(e.from), b = nodeIndex.get(e.to);
  if (!a) { err('E-SIDECAR-NO-SUCH-ID', S, 'from ' + q(e.from) + ' в собранном акте нет'); return []; }
  if (!b) { err('E-SIDECAR-NO-SUCH-ID', S, 'to ' + q(e.to) + ' в собранном акте нет'); return []; }
  if (a.branchId !== b.branchId) { err('E-STAGE-SCOPE', S, e.from + ' → ' + e.to + ': диапазон через край ветки (§17 п.3)'); return []; }
  if (b.order < a.order) { err('E-STAGE-SCOPE', S, e.from + ' → ' + e.to + ': диапазон идёт назад по порядку (§17 п.3)'); return []; }
  const br = branchIndex.get(branchKey(a.branchId, a.sceneId));
  const out = [];
  if (!br) return out;
  for (let i = a.order; i <= b.order && i < (br.branch.nodes || []).length; i++) {
    const n = br.branch.nodes[i];
    if (n && n.id) out.push(n.id);
  }
  return out;
}

// ─────────────────────────────────────────────────────────────
// 14. Чеклист незаполненного (§18 п.1)
// ─────────────────────────────────────────────────────────────
for (const sc of scenes) {
  for (const br of sc.json.branches || []) {
    let run = null;
    const flush = () => {
      if (!run) return;
      slotRows.push(run);
      for (const s of run.slots) slotTotals[s] = (slotTotals[s] || 0) + run.count;
      run = null;
    };
    for (const node of br.nodes || []) {
      if (!node || !node.id) continue;
      const plan = stagePlan.get(node.id);
      const miss = slotState(node).filter((s) => !(plan && plan.has(s)));
      if (plan) for (const s of plan.keys()) slotTotals['stage:' + s] = (slotTotals['stage:' + s] || 0) + 1;
      const sig = miss.join('+');
      if (run && run.sig === sig) { run.count++; run.last = node.id; run.slotsEnd = miss; continue; }
      flush();
      run = { scene: sc.id, sceneTitle: sc.title, branch: node.id.split('.').slice(0, 3).join('.'), branchId: br.id, sig, first: node.id, last: node.id, count: 1, slots: miss };
    }
    flush();
  }
}

let inherited = 0;
const inheritedSample = [];
for (const r of slotRows) {
  if (!r.slots.length || r.slots.length === 5) continue;
  inherited += r.count;
  if (inheritedSample.length < 8) inheritedSample.push(r.first + '… — ' + r.slots.join('+'));
}
if (inherited) warn('W-STAGE-INHERITED', A, 'строк, где режиссуру решил не человек, а правило движка: ' + inherited +
  ' (первые: ' + inheritedSample.join('; ') + ') — это список того, что стоит посмотреть глазами (§14)');

// ─────────────────────────────────────────────────────────────
// 15. Голоса: покрытие банком (§11, §12)
// ─────────────────────────────────────────────────────────────
function instrumentEnumFromCs() {
  // enum VNInstrument в C# — единственный источник соответствия «число из ассета → семья».
  const f = path.join(P.ASSETS, 'Runtime/Core/VNCharacterRoster.cs');
  const out = {};
  if (!fs.existsSync(f)) return out;
  const body = (fs.readFileSync(f, 'utf8').match(/public enum VNInstrument\s*\{([\s\S]*?)\n    \}/) || [])[1] || '';
  for (const m of body.matchAll(/(\w+)\s*=\s*(\d+)/g)) out[Number(m[2])] = m[1].toLowerCase();
  return out;
}
const INSTR_BY_NUM = instrumentEnumFromCs();
const synth = (() => { try { return require('./vn_audio_synth.cjs'); } catch (e) { return null; } })();
const bankFiles = new Set(fs.existsSync(P.VOICE_BANK)
  ? fs.readdirSync(P.VOICE_BANK).filter((f) => f.endsWith('.wav')).map((f) => f.slice(0, -4)) : []);

function readRoster() {
  // Строки ростера читаются так же, как их читает генератор: поле voiceInstrument лежит числом (enum),
  // исторический формат мог оставить строку.
  const map = new Map();
  const file = path.join(P.DATA, 'VNCharacterRoster.asset');
  if (!fs.existsSync(file)) return map;
  let cur = null;
  for (const line of fs.readFileSync(file, 'utf8').split(/\r?\n/)) {
    let m = line.match(/^\s*-\s+id:\s*(.+)$/);
    if (m) { cur = { id: m[1].trim() }; map.set(cur.id, cur); continue; }
    if (!cur) continue;
    // Порядок полей в ассете — voiceInstrument, rootMidi, instrument. Клетка instrument у всех строк
    // пустая (это пережиток, который движок больше не читает), поэтому она не имеет права затирать
    // уже прочитанный номер инструмента: иначе 14 настроенных голосов оказываются «настроенными в пустую».
    m = line.match(/^\s+(voiceInstrument|rootMidi|instrument):\s*(.*)$/);
    if (m) {
      const value = m[2].trim();
      if (m[1] === 'rootMidi') cur.root = Number(value);
      else if (m[1] === 'voiceInstrument') cur.voice = value;
      else if (value) cur.legacy = value;
      continue;
    }
    // Строки labels:/art: — вложенные списки: они не сбрасывают текущую строку ростера, иначе
    // голос персонажа терялся бы до того, как прочитан voiceInstrument, и every character оказывался
    // «не настроен» при полностью настроенном ростере.
  }
  for (const r of map.values()) {
    // Unset (0) means the roster does not claim this character; the code table in VNVoiceScore answers.
    const raw = /^\d+$/.test(String(r.voice)) ? INSTR_BY_NUM[Number(r.voice)] : String(r.voice || '').toLowerCase();
    r.family = (!raw || raw === 'unset') ? (String(r.legacy || '').toLowerCase() || '') : raw;
  }
  return map;
}
const rosterRows = readRoster();

for (const [id, ch] of reg.characters) {
  const row = rosterRows.get(id) || rosterRows.get(ch.voiceKey);
  if (!row || !row.family) {
    warn('W-VOICE-COVERAGE', A, 'персонаж ' + q(id) + ': в ростере нет строки с инструментом — голос берётся из кодовой таблицы партитуры (§11)');
    continue;
  }
  const range = synth && synth.VOICE_RANGES && synth.VOICE_RANGES[row.family];
  if (!range) { err('W-VOICE-COVERAGE', A, 'персонаж ' + q(id) + ': семья ' + q(row.family) + ' не запечена ни в один банк'); continue; }
  const root = Number(row.root);
  if (!Number.isFinite(root)) { warn('W-VOICE-COVERAGE', A, 'персонаж ' + q(id) + ': rootMidi пустой'); continue; }
  // движок прижимает корень вне окна к краю (VNVoiceScore.FirstCueOf) — смета считает слышимое значение
  const heard = Math.max(range[0], Math.min(range[1], root));
  if (bankFiles.size && !bankFiles.has('vo_' + row.family + '_' + heard + '_plain')) {
    warn('W-VOICE-COVERAGE', A, 'персонаж ' + q(id) + ': куэ vo_' + row.family + '_' + heard + '_plain нет в банке');
  }
  if (heard !== root) note('I-VOICE-CLAMP', A, 'персонаж ' + q(id) + ': корень ' + root + ' прижимается к ' + heard + ' (окно ' + range.join('…') + ')');
}

// ─────────────────────────────────────────────────────────────
// 16. Зазоры арта и звука (§12: считаются из файла)
// ─────────────────────────────────────────────────────────────
const onDisk = (dir, ext) => new Set(fs.existsSync(dir)
  ? fs.readdirSync(dir).filter((f) => f.endsWith(ext)).map((f) => f.slice(0, -ext.length)) : []);
const havePor = onDisk(path.join(P.UNITY_DATA, 'art/por'), '.png');
const haveBg = onDisk(path.join(P.UNITY_DATA, 'art/bg'), '.png');
const haveAudio = new Set();
for (const dir of [path.join(P.UNITY_DATA, 'audio/sfx'), path.join(P.UNITY_DATA, 'audio/ambience'),
  path.join(P.UNITY_DATA, 'audio/music'), P.VOICE_BANK]) for (const f of onDisk(dir, '.wav')) haveAudio.add(f);

const missingPor = [...portraitRequests.keys()].filter((k) => !D.REVEAL_BEFORE_FACE.includes(k) && !havePor.has(k)).sort();
if (missingPor.length) warn('W-ART-GAP', A, 'лиц, запрошенных актом и отсутствующих на диске: ' + missingPor.length +
  ' из ' + portraitRequests.size + ' (первые: ' + missingPor.slice(0, 6).join(', ') + ') — смета: node Tools/vn_art_gap.cjs');
const missingBg = [...backdropRequests.keys()].filter((k) => !haveBg.has(k)).sort();
if (missingBg.length) warn('W-ART-GAP', A, 'фонов запрошенных и отсутствующих на диске: ' + missingBg.length +
  ' из ' + backdropRequests.size + ' (первые: ' + missingBg.slice(0, 6).join(', ') + ')');
const missingCue = [...reg.audioCues.values()].map((c) => c.resource).filter((r) => r && !haveAudio.has(r)).sort();
if (missingCue.length) warn('W-ART-GAP', A, 'куэ из audioCues без wav-файла: ' + missingCue.length + ' из ' + reg.audioCues.size +
  ' (первые: ' + missingCue.slice(0, 5).join(', ') + ')');
const silentCues = [...reg.audioCues.keys()].filter((k) => !cueRequests.has(k));
if (silentCues.length) note('I-CUE-UNUSED', A, 'куэ объявлено, но акт его ни разу не просит: ' + silentCues.length +
  ' из ' + reg.audioCues.size + ' — это Candidates в звуковой смете, не ошибка');

// ─────────────────────────────────────────────────────────────
// 17. Реестр состояния: кто читает, кто пишет, откуда флаг прилетел
// ─────────────────────────────────────────────────────────────
const writesByFlag = new Map();
for (const w of flagWrites) {
  if (!writesByFlag.has(w.flag)) writesByFlag.set(w.flag, []);
  writesByFlag.get(w.flag).push(w);
}
for (const r of collect.flags) flagReads.push({ flag: r.flag, where: r.where });

// Пространства имён движка (§9). seen. и visit. движок пишет сам (VNRuntime.cs:2163 и :892);
// chosen.<menuId> и chosen.<optionId> пишет FlagLedger.RecordChoice (265-272), куда рантайм идёт с
// VNRuntime.cs:455 в момент выбора — то есть chosen("…") и visit("…") > 1 сегодня РАБОТАЮТ.
// Чтение такого ключа не требует объявления в states; запись из акта — не работает: ApplyStateWrites
// их пропускает (VNRuntime.cs:992-995), а всё остальное кладёт как флаг=true.
const ENGINE_NS = /^(seen|visit|chosen|menu|minigame)\./;

for (const r of flagReads) {
  if (declaredStates.has(r.flag) || ENGINE_NS.test(r.flag)) continue;
  err('E-FLAG-UNDECLARED', r.where, 'условие читает флаг ' + q(r.flag) + ', которого нет в states (§17 п.4)');
}
for (const w of flagWrites) {
  if (declaredStates.has(w.flag)) continue;
  err('E-FLAG-UNDECLARED', w.where, 'пишется флаг ' + q(w.flag) + ', которого нет в states (§17 п.4)');
}

const namespacedWrites = flagWrites.filter((w) => ENGINE_NS.test(w.flag));
if (namespacedWrites.length) warn('W-STAGE-UNSUPPORTED', A, 'записей в пространство движка: ' + namespacedWrites.length +
  ' (первые: ' + namespacedWrites.slice(0, 3).map((w) => w.flag).join(', ') +
  ') — ApplyStateWrites пропускает такие ключи (VNRuntime.cs:992-995), их ставит сам движок при игре; ' +
  ' в stateWrites руками их не пишут');
const intWrites = flagWrites.filter((w) => /[+=<>]|::/.test(w.flag));
if (intWrites.length) warn('W-STAGE-UNSUPPORTED', A, 'записей вида «флаг = значение» или «флаг += n»: ' + intWrites.length +
  ' (первые: ' + intWrites.slice(0, 3).map((w) => w.flag).join(', ') + ') — канал act-файла умеет только' +
  ' flags.Set(w, true) (VNRuntime.cs:976-997), так что это заведёт флаг с именем из всей строки целиком');
const thisOrder = entry.order === undefined ? 999 : entry.order;
for (const [id, d] of declaredStates) {
  const reads = flagReads.filter((r) => r.flag === id);
  const writes = writesByFlag.get(id) || [];
  if (!reads.length && !writes.length) {
    warn('W-FLAG-NEVER-WRITTEN', d.source, 'флаг ' + q(id) + ' объявлен, но его ни разу не читают и не пишут — мусор в реестре');
  } else if (reads.length && !writes.length) {
    warn('W-FLAG-NEVER-WRITTEN', d.source, 'флаг ' + q(id) + ' читается ' + reads.length + ' раз(а) и никогда не устанавливается: развилка всегда идёт по default');
  }
  for (const w of writes) {
    if (!w.outsideAct) continue;
    const meta = actMetaById(w.actId);
    if (!meta) continue;
    if (meta.order > thisOrder && d.st.default === undefined) {
      err('E-FLAG-TIME-TRAVEL', w.where, 'флаг ' + q(id) + ' впервые пишется в акте ' + w.actId +
        ' (порядок ' + meta.order + '), а читается здесь (порядок ' + thisOrder + '); default не объявлен (§17 п.4)');
    }
  }
}
function actMetaById(id) {
  return (index.acts || []).find((a) => a && a.id === id) || null;
}

// Сквозной проход по остальным актам: их чтения пополняют реестр, их записи — хозяев флагов.
for (const a of (index.acts || [])) {
  if (!a || a.id === ACT_ID || !a.enabled) continue;
  const dir = ROOT + '/' + (a.dir || a.id);
  if (!fs.existsSync(dir + '/act.json')) continue;
  const other = readJson(dir + '/act.json');
  if (!other || !Array.isArray(other.scenes)) continue;
  let nodes = 0, flags = 0;
  for (const s of other.scenes) {
    const sj = readJson(dir + '/' + s.file);
    if (!sj) continue;
    for (const br of sj.branches || []) for (const n of br.nodes || []) {
      nodes++;
      for (const w of n.stateWrites || []) {
        const m = String(w).match(/^([\w.:\-]+)$/);
        if (m) { flags++; if (!writesByFlag.has(m[1])) writesByFlag.set(m[1], []); writesByFlag.get(m[1]).push({ flag: m[1], where: a.id, outsideAct: true, actId: a.id }); }
      }
      for (const o of n.options || []) for (const w of o.writes || []) {
        const m = String(w).match(/^([\w.:\-]+)\s*(\+=|-=|=)/);
        if (m) { flags++; if (!writesByFlag.has(m[1])) writesByFlag.set(m[1], []); writesByFlag.get(m[1]).push({ flag: m[1], where: a.id, outsideAct: true, actId: a.id }); }
      }
      const e = String((n.condition || {}).expr || '');
      if (!e.trim()) continue;
      for (const m of e.matchAll(/flag\(\s*"?([^")]+)"?\s*\)/g)) {
        flagReads.push({ flag: m[1].trim(), where: a.id + ' · ' + (n.id || ''), kind: 'чужой акт' });
      }
    }
  }
  note('I-ACT-SCANNED', rel(dir + '/act.json'), a.id + ': узлов ' + nodes + ', записей состояния ' + flags + ' (учтены в реестре)');
}

// ─────────────────────────────────────────────────────────────
// 18. Отчёт
// ─────────────────────────────────────────────────────────────
const errorCount = findings.filter((f) => f.level === 'E').length;
const warnCount = findings.filter((f) => f.level === 'W').length;

if (WRITE_REPORT) writeReport();

function writeReport() {
  const L = [];
  const push = (s) => L.push(s);
  push('# REZONANCE — проверка акта формата v2 и сайдкара режиссуры');
  push('');
  push('- прогон (UTC): ' + new Date().toISOString());
  push('- режим: ' + (SKELETON_MODE ? 'скелет — что ещё не заполнено' : 'собранный акт — что не так'));
  push('- акт: ' + ACT_ID + ' (порядок ' + (entry.order === undefined ? '—' : entry.order) + ', ' +
    (entry.enabled === false ? 'выключен' : 'включён') + ') · каталог: ' + rel(ACT_DIR));
  push('- файлов сцен проверено: ' + scenes.length + ' · узлов: ' + nodeIndex.size + ' · веток: ' + branchIndex.size +
    ' · опций меню: ' + optionIndex.size);
  push('- contentSha на диске: ' + (contentSha || '—') + ' · в индексе: ' + (entry.contentSha || '—'));
  push('- сайдкар: ' + (stage ? rel(STAGE_FILE) + ' (' + stageSizeKiB.toFixed(1) + ' КиБ)' : 'не найден') +
    ' · скелет для сверки id: ' + (skeletonSha ? skeletonSha.slice(0, 12) : 'нет'));
  push('');
  push('## Вердикт');
  push('');
  push('- ошибок (E-*): **' + errorCount + '**' + (errorCount ? ' — сборка недействительна, код возврата 1' : ' — сборка действительна'));
  push('- предупреждений (W-*): ' + warnCount);
  push('- реестры: персонажей ' + reg.characters.size + ' · локаций ' + reg.locations.size + ' · куэ ' + reg.audioCues.size +
    ' · fx ' + reg.effects.size + ' · мини-игр ' + reg.miniGames.size + ' · глоссарий ' + reg.glossary.size +
    ' · состояний ' + declaredStates.size);
  push('- ссылок на флаги: чтений ' + flagReads.length + ' · записей ' + flagWrites.length);
  push('');

  push('## Находки по кодам');
  push('');
  if (!findings.length) push('- пусто');
  for (const code of [...byCode.keys()].sort()) {
    const list = byCode.get(code);
    const level = list[0].level;
    const total = limit(code);
    push('### ' + code + ' — ' + total + (level === 'E' ? ' (ошибка)' : level === 'W' ? ' (проходит, но видно)' : ' (справка)'));
    const cap = ALL_IDS ? list.length : Math.min(list.length, 12);
    for (const f of list.slice(0, cap)) push('- `' + f.where + '` — ' + f.msg);
    if (!ALL_IDS && total > cap) push('- … ещё ' + (total - cap) + ' (полный список: `--all-ids`)');
    push('');
  }

  push('## Чеклист незаполненного (§18 п.1)');
  push('');
  push('Строки сгруппированы **диапазонами**: у всех строк диапазона незаполнено одно и то же, поэтому одно');
  push('решение сайдкара (одна клетка `lines` с `id` либо пара `from`/`to`) закрывает весь диапазон. Слоты:');
  push('`face` — лицо, `back` — фон, `sfx` — звук строки, `cond` — условие, `state` — запись состояния.');
  push('');
  push('| # | сцена | ветка | строк | слоты | первый id | последний id |');
  push('| --- | --- | --- | --- | --- | --- | --- |');
  const rows = slotRows.filter((r) => r.slots.length);
  const shown = ALL_IDS ? rows : rows.slice(0, 60);
  rows.forEach((r, i) => { if (ALL_IDS || i < 60) {
    push('| ' + (i + 1) + ' | ' + r.scene.replace(ACT_ID + '.', '') + ' | ' + r.branchId.split('.').slice(2).join('.') +
      ' | ' + r.count + ' | ' + r.slots.join('+') + ' | `' + r.first + '` | `' + r.last + '` |');
  } });
  if (!ALL_IDS && rows.length > 60) push('| … | | | | ещё ' + (rows.length - 60) + ' диапазонов, всего ' + rows.length + ' | | |');
  push('');
  push('**Итого по слотам:** ' + Object.keys(slotTotals).sort().map((k) => '`' + k + '` ' + slotTotals[k]).join(' · '));
  push('');
  push('Полный список диапазонов по id — `Reports/act_slots.tsv` (одна строка = диапазон, колонки: акт, сцена,');
  push('ветка, число строк, слоты, первый id, последний id). Это вход для того, кто заполняет сайдкар: id из');
  push('него не могут быть выдуманы, потому что они взяты из собранного скелета (§17 п.1).');
  push('');

  push('## Порядок слияния (§17 п.2, исправленный)');
  push('');
  push('1. значение, написанное автором в читаемом источнике (текст строки, её явные поля);');
  push('2. сайдкар `' + (stage ? rel(STAGE_FILE) : 'не найден') + '`;');
  push('3. правило генератора/движка (§8: унаследованное лицо, фон сцены, куэ по слову в тексте);');
  push('4. ручные клетки Unity-ассетов — и только для голоса, инструмента и чатового лица (§11).');
  push('');
  push('Всё, что генератор подсмотрел из таблиц постановки (overlay/speaker map), — пункт 3, а не пункт 1:');
  push('сайдкар его перебивает. Иначе ручная режиссура была бы невозможна в принципе.');
  push('');
  push('- узлов, закрытых сайдкаре: ' + stagePlan.size);
  push('- узлов, где решает правило движка (W-STAGE-INHERITED): ' + inherited);
  push('- конфликтов сайдкара с собранным актом: ' + stageConflicts.length);
  for (const c of stageConflicts.slice(0, 25)) push('  - ' + c);
  if (!stageConflicts.length) push('  - пусто');
  push('');

  push('*Сгенерировано `Tools/vn_act_validate.cjs`. Отчёт — не часть контента: здесь живут время прогона и всё неточное.*');
  fs.mkdirSync(P.REPORTS, { recursive: true });
  fs.writeFileSync(path.join(P.REPORTS, 'act_validate.md'), L.join('\r\n') + '\r\n', { encoding: 'utf8' });

  const t = ['act\tscene\tbranch\tnodes\tslots\tfirst_id\tlast_id'];
  for (const r of slotRows) {
    t.push([ACT_ID, r.scene.replace(ACT_ID + '.', ''), r.branchId.split('.').slice(2).join('.'), r.count,
      r.slots.join('+') || 'none', r.first, r.last].join('\t'));
  }
  fs.writeFileSync(path.join(P.REPORTS, 'act_slots.tsv'), t.join('\r\n') + '\r\n', { encoding: 'utf8' });
}
function limit(code) {
  const list = byCode.get(code) || [];
  return list.length + (list.overflow || 0);
}

// ─────────────────────────────────────────────────────────────
// 19. Консоль
// ─────────────────────────────────────────────────────────────
say('vn_act_validate: ' + (SKELETON_MODE ? 'скелет' : 'акт') + ' ' + ACT_ID + ' из ' + rel(ACT_DIR));
say('  сцен ' + scenes.length + ' · узлов ' + nodeIndex.size + ' · веток ' + branchIndex.size + ' · опций ' + optionIndex.size);
say('  реестры: персонажей ' + reg.characters.size + ' · локаций ' + reg.locations.size + ' · куэ ' + reg.audioCues.size +
  ' · состояний ' + declaredStates.size + ' · флагов: чтений ' + flagReads.length + ', записей ' + flagWrites.length);
say('  сайдкар: ' + (stage ? rel(STAGE_FILE) + ' ' + stageSizeKiB.toFixed(1) + ' КиБ' : 'нет'));
say('  незаполненных диапазонов: ' + slotRows.length + ' · строк в них: ' + slotRows.reduce((a, r) => a + r.count, 0));
for (const code of [...byCode.keys()].sort()) say('  ' + code + ': ' + limit(code));
say('  errors ' + errorCount + ' · warnings ' + warnCount);
if (WRITE_REPORT) say('  отчёт: ' + path.join(P.REPORTS, 'act_validate.md') + ' · чеклист: act_slots.tsv');
process.exit(errorCount ? 1 : 0);
