#!/usr/bin/env node
// Independent re-implementation of the importer's menu resolution ladder (VNMarkdownParser.FindTarget),
// run against the READABLE markdown outside Unity. Purpose: predict what the importer resolves, list the
// options it cannot resolve and how close the nearest branch title is, so the Menu Binder window has a worklist.
// Read-only. Writes one markdown report and one JSON worklist.
const fs = require('fs');
const path = require('path');

const P = require('./paths.cjs');
const src = process.argv[2] || P.SOURCE_MD;
const outMd = process.argv[3] || path.join(P.AUDIT, 'структура_меню_V9.md');
const outJson = process.argv[4] || path.join(P.AUDIT, 'структура_меню_V9.json');

// ------------------------------------------------------------------ mirrors of the C# helpers

const SLUG_MAP = {
  'а': 'a', 'б': 'b', 'в': 'v', 'г': 'g', 'д': 'd', 'е': 'e', 'ё': 'e', 'ж': 'zh', 'з': 'z', 'и': 'i',
  'й': 'y', 'к': 'k', 'л': 'l', 'м': 'm', 'н': 'n', 'о': 'o', 'п': 'p', 'р': 'r', 'с': 's', 'т': 't',
  'у': 'u', 'ф': 'f', 'х': 'kh', 'ц': 'ts', 'ч': 'ch', 'ш': 'sh', 'щ': 'sch', 'ъ': '', 'ы': 'y', 'ь': '',
  'э': 'e', 'ю': 'yu', 'я': 'ya'
};

function slug(raw) {
  if (!raw) return 'untitled';
  let out = '';
  for (const ch of raw.toLowerCase()) {
    if (SLUG_MAP[ch] !== undefined) out += SLUG_MAP[ch];
    else if (/[a-z0-9]/.test(ch)) out += ch;
    else out += '-';
  }
  out = out.replace(/-{2,}/g, '-').replace(/^-|-$/g, '');
  if (!out.length) return 'untitled';
  if (out.length > 48) out = out.slice(0, 48).replace(/-$/, '');
  if (/^[0-9]/.test(out)) out = 'n' + out;
  return out;
}

function normPhrase(s) {
  if (!s) return '';
  let out = '';
  for (const ch of s.toLowerCase()) {
    if (/[a-z0-9а-яё]/i.test(ch) && (/[a-z0-9]/i.test(ch) || /[\u0430-\u044f\u0451]/.test(ch))) {
      out += ch;
    } else if (ch === ' ' && out.length && out[out.length - 1] !== ' ') out += ' ';
  }
  return out.trim();
}

function stripChevrons(s) {
  return (s || '').replace(/«/g, '').replace(/»/g, '').trim();
}

function levenshtein(a, b) {
  let prev = Array.from({ length: b.length + 1 }, (_, j) => j);
  for (let i = 1; i <= a.length; i++) {
    const cur = [i];
    for (let j = 1; j <= b.length; j++) {
      const cost = a[i - 1] === b[j - 1] ? 0 : 1;
      cur[j] = Math.min(prev[j] + 1, cur[j - 1] + 1, prev[j - 1] + cost);
    }
    prev = cur;
  }
  return prev[b.length];
}

function similarity(a, b) {
  if (a === b) return 1;
  const max = Math.max(a.length, b.length);
  return max === 0 ? 1 : 1 - levenshtein(a, b) / max;
}

// ------------------------------------------------------------------ tokenizer (parser rules, structural lines only)

const lines = fs.readFileSync(src, 'utf8').replace(/^\uFEFF/, '').split(/\r?\n/);
const scenes = [];
let scene = null;
let openMenu = null;
const counters = { sceneHeadings: 0, branchHeadings: 0, menus: 0, options: 0, conditionals: 0, miniGames: 0 };

for (let i = 0; i < lines.length; i++) {
  const rawLine = lines[i];
  const s = rawLine.trim();
  const lineNo = i + 1;
  if (!s.length) continue;

  if (s.startsWith('#### ') || s.startsWith('### ')) {
    if (openMenu) { counters.menus++; openMenu = null; }
    if (!scene) { scene = { title: s.slice(s.indexOf(' ') + 1).trim(), line: lineNo, branches: [], menus: [] }; scenes.push(scene); }
    const title = s.replace(/^#+\s*/, '').trim();
    scene.branches.push({ title, line: lineNo, slug: slug(title) });
    counters.branchHeadings++;
    continue;
  }
  if (s.startsWith('## ')) {
    if (openMenu) { counters.menus++; openMenu = null; }
    scene = { title: s.slice(3).trim(), line: lineNo, branches: [], menus: [] };
    scenes.push(scene);
    counters.sceneHeadings++;
    continue;
  }
  if (s.startsWith('- ') && openMenu) {
    openMenu.options.push({ label: stripChevrons(s.slice(2).trim()), line: lineNo });
    counters.options++;
    continue;
  }
  if (s.startsWith('- ')) {
    if (scene) scene.looseLists = (scene.looseLists || 0) + 1;
    continue;
  }
  if (s.length > 5 && s.startsWith('**') && s.endsWith(':**') && s.indexOf('*', 2) === s.length - 2) {
    if (openMenu) counters.menus++;
    openMenu = { prompt: s.slice(2, -3).trim(), line: lineNo, options: [], scene };
    if (scene) scene.menus.push(openMenu);
    counters.menus += 0;
    continue;
  }
  if (s.startsWith('*(') && s.endsWith(')*') && s.length > 3) { counters.conditionals++; continue; }
  if (s.startsWith('[Мини-игра]') || /мини-игра/i.test(s.slice(0, 24))) counters.miniGames++;
  if (openMenu) { counters.menus++; openMenu = null; }
}
if (openMenu) counters.menus++;

// ------------------------------------------------------------------ ladder, exactly as FindTarget

function findTarget(sc, label) {
  for (const b of sc.branches) if (b.title === label) return { branch: b, mode: 'exact' };
  const n = normPhrase(label);
  if (!n.length) return { branch: null, mode: 'unresolved' };
  for (const b of sc.branches) if (normPhrase(b.title) === n) return { branch: b, mode: 'normalized' };
  const ls = slug(label);
  for (const b of sc.branches) if (b.slug === ls) return { branch: b, mode: 'slug' };
  let best = 0, bestBranch = null, bestContains = -1, containsBranch = null, containsHits = 0;
  for (const b of sc.branches) {
    const c = normPhrase(b.title);
    if (!c.length) continue;
    const score = similarity(n, c);
    if (c.indexOf(n) >= 0 || n.indexOf(c) >= 0) {
      containsHits++;
      if (score > bestContains) { bestContains = score; containsBranch = b; }
    }
    if (score > best) { best = score; bestBranch = b; }
  }
  if (containsBranch) return { branch: containsBranch, mode: containsHits > 1 ? 'contains:' + containsHits : 'contains', hits: containsHits };
  if (bestBranch && best >= 0.72) return { branch: bestBranch, mode: 'fuzzy:' + best.toFixed(2), best, bestBranch };
  return { branch: null, mode: 'unresolved', best, bestBranch };
}

const stats = { exact: 0, normalized: 0, slug: 0, contains: 0, fuzzy: 0, manual: 0, unresolved: 0 };
const unresolved = [];
const bindingMisses = [];
const menusWithoutBranch = [];
const hubMenus = [];
const ambiguous = [];
const branchUsage = new Map();

// ------------------------------------------------------------------ authored rows, as LabelTarget
// --bindings путь/к/VNMenuBindings.json: строки по формулировке (optionLabel -> targetTitle),
// применяются только когда лесенка заголовков не нашла цели — ровно как в VNMarkdownParser.
const BINDINGS_PATH = (() => {
  const i = process.argv.indexOf('--bindings');
  return i > 0 && process.argv[i + 1] ? process.argv[i + 1] : null;
})();
const bindingRows = BINDINGS_PATH
  ? (JSON.parse(fs.readFileSync(BINDINGS_PATH, 'utf8')).bindings || []).filter((b) => b && b.optionLabel)
  : [];

function byTitle(sc, want, wholeAct) {
  const pool = wholeAct ? scenes.reduce((a, s) => a.concat(s.branches), []) : (sc ? sc.branches : []);
  return pool.filter((b) => normPhrase(b.title) === want);
}

function labelTarget(sc, label, wantOverride) {
  const n = normPhrase(label);
  if (!n.length) return null;
  const row = bindingRows.find((b) => !!b.overrideLadder === wantOverride && normPhrase(b.optionLabel) === n && (b.targetBranchId || b.targetTitle));
  if (!row) return null;
  const want = normPhrase(row.targetTitle || '');
  if (!want.length) return { branch: null, mode: 'manual-id-only', row };
  const local = byTitle(sc, want, false);
  if (local.length === 1) return { branch: local[0], mode: (wantOverride ? 'manual-override-label' : 'manual-label'), row };
  if (local.length > 1) return { branch: null, mode: 'manual-ambiguous', row, count: local.length };
  const all = byTitle(null, want, true);
  if (all.length === 1) return { branch: all[0], mode: (wantOverride ? 'manual-override-label-cross-scene' : 'manual-label-cross-scene'), row };
  return { branch: null, mode: all.length ? 'manual-ambiguous' : 'manual-missing', row, count: all.length };
}

function noteBindingMiss(sc, opt, m) {
  if (!m || m.mode === 'manual-id-only') return;
  bindingMisses.push({
    scene: sc.title, line: opt.line, option: opt.label, mode: m.mode, count: m.count || 0,
    wanted: (m.row && m.row.targetTitle) || ''
  });
}

// ------------------------------------------------------------------ рискованные выборы лестницы
// Импортёр берёт первый подходящий заголовок в порядке документа; если пункт подходит сразу нескольким
// веткам, адрес зависит от порядка строк в markdown, а не от смысла. Про нечёткое совпадение то же
// самое, но по разрыву похожести: меньше 0,12 до второй ветки — выбор надо посмотреть глазами.
const weakChoices = [];

function classifyWeak(sc, opt, r) {
  const n = normPhrase(opt.label);
  if (!n.length || !r.branch) return;
  const base = { scene: sc.title, line: opt.line, option: opt.label, mode: r.mode, chosen: r.branch.title, chosenLine: r.branch.line };
  if (r.mode.indexOf('contains') === 0) {
    const hits = sc.branches.filter((b) => {
      const c = normPhrase(b.title);
      return c.length && b !== r.branch && (c.indexOf(n) >= 0 || n.indexOf(c) >= 0);
    });
    if (hits.length) weakChoices.push(Object.assign(base, { others: hits.map((b) => b.title + ' L' + b.line) }));
    return;
  }
  if (r.mode.indexOf('fuzzy') === 0) {
    const winner = similarity(n, normPhrase(r.branch.title));
    const scored = sc.branches
      .filter((b) => b !== r.branch)
      .map((b) => ({ title: b.title, line: b.line, s: similarity(n, normPhrase(b.title)) }))
      .sort((a, b) => b.s - a.s);
    if (scored.length && (winner - scored[0].s) < 0.12)
      weakChoices.push(Object.assign(base, { others: [scored[0].title + ' L' + scored[0].line + ' · ' + scored[0].s.toFixed(2)] }));
  }
}

for (const sc of scenes) {
  for (const menu of sc.menus) {
    let resolvedAny = 0;
    let maxIndex = -1;
    const targets = [];
    menu.options.forEach((opt, idx) => {
      let r = labelTarget(sc, opt.label, true);
      if (r && !r.branch) { noteBindingMiss(sc, opt, r); r = null; }
      if (!r) r = findTarget(sc, opt.label);
      if (!r.branch) {
        const m = labelTarget(sc, opt.label, false);
        if (m && m.branch) r = m;
        else { if (m) noteBindingMiss(sc, opt, m); r = { branch: null, mode: 'unresolved' }; }
      }
      if (r.branch) {
        resolvedAny++;
        if (r.mode === 'exact') stats.exact++;
        else if (r.mode === 'normalized') stats.normalized++;
        else if (r.mode === 'slug') stats.slug++;
        else if (r.mode.indexOf('contains') === 0) stats.contains++;
        else if (r.mode.indexOf('manual') === 0) stats.manual++;
        else stats.fuzzy++;
        const pos = sc.branches.indexOf(r.branch);
        if (pos > maxIndex) maxIndex = pos;
        targets.push({ label: opt.label, line: opt.line, branch: r.branch.title, branchLine: r.branch.line, mode: r.mode });
        branchUsage.set(r.branch, (branchUsage.get(r.branch) || 0) + 1);
        classifyWeak(sc, opt, r);
        // more than one option of the same menu pointing at the same branch is a real ambiguity
      } else {
        stats.unresolved++;
        const near = sc.branches
          .map((b) => ({ title: b.title, line: b.line, score: similarity(normPhrase(opt.label), normPhrase(b.title)) }))
          .sort((a, b) => b.score - a.score)
          .slice(0, 3);
        unresolved.push({
          scene: sc.title, sceneLine: sc.line, menuLine: menu.line, prompt: menu.prompt,
          option: opt.label, optionLine: opt.line, bestScore: near.length ? +near[0].score.toFixed(2) : 0, nearest: near
        });
      }
    });
    if (menu.options.length && resolvedAny === 0) menusWithoutBranch.push({ scene: sc.title, menuLine: menu.line, prompt: menu.prompt, options: menu.options.length });
    const distinct = new Set(targets.map((t) => t.branch));
    if (menu.options.length >= 4 && distinct.size === 1) hubMenus.push({ scene: sc.title, menuLine: menu.line, prompt: menu.prompt, options: menu.options.length, target: [...distinct][0] });
    targets.forEach((t) => {
      const same = targets.filter((x) => x.branch === t.branch);
      if (same.length > 1 && !ambiguous.includes(t.branch + '@' + menu.line)) ambiguous.push(t.branch + '@' + menu.line);
    });
    menu.resume = maxIndex >= 0
      ? (maxIndex + 1 < sc.branches.length ? sc.branches[maxIndex + 1].title : '(следующая сцена)')
      : '(ветка сразу после меню)';
    menu.resumeLine = maxIndex >= 0 && maxIndex + 1 < sc.branches.length ? sc.branches[maxIndex + 1].line : null;
    menu.targets = targets;
  }
}

// ------------------------------------------------------------------ достижимость веток
// Обход ровно по правилам VNRuntime: внутри ветки без меню — переход к следующей ветке сцены (в конце
// сцены — к первой ветке следующей); меню отдаёт ветку по пункту, а после развилки возвращает resume.
// Ветка, в которую не ведёт ни пункт, ни продолжение, игрок не увидит никогда.
const branchNodes = [];
const nodeOf = new Map();
scenes.forEach((sc, si) => sc.branches.forEach((b, bi) => {
  nodeOf.set(si + '#' + bi, branchNodes.length);
  branchNodes.push({ si, bi, scene: sc.title, title: b.title, line: b.line });
}));

function branchAt(si, line) {
  const list = scenes[si].branches;
  let idx = -1;
  for (let bi = 0; bi < list.length; bi++) if (list[bi].line <= line) idx = bi;
  return idx;
}

function firstNodeOfSceneFrom(si) {
  for (let k = si + 1; k < scenes.length; k++) if (nodeOf.has(k + '#0')) return nodeOf.get(k + '#0');
  return null;
}

// есть ли в ветке рассказ после меню (тогда меню не блокирует линейный ход)
function hasNarrationAfter(sc, menu) {
  let end = menu.line;
  if (menu.options && menu.options.length) end = Math.max(end, menu.options[menu.options.length - 1].line);
  for (let i = end; i < lines.length; i++) {
    const s = lines[i].trim();
    if (!s.length) continue;
    if (/^#{1,4} /.test(s)) return false;
    if (/^-{3,}$/.test(s) || s === '* * *' || s === '***') continue;
    if (/^[-*]\s/.test(s)) continue;
    if (/^\*\(/.test(s)) continue;
    return true;
  }
  return false;
}

const edges = branchNodes.map(() => new Set());
const menusAfterMenu = [];
for (let si = 0; si < scenes.length; si++) {
  const sc = scenes[si];
  for (let bi = 0; bi < sc.branches.length; bi++) {
    const from = nodeOf.get(si + '#' + bi);
    const nextInScene = nodeOf.get(si + '#' + (bi + 1));
    const linear = nextInScene !== undefined ? nextInScene : firstNodeOfSceneFrom(si);
    const here = sc.menus.filter((m) => branchAt(si, m.line) === bi);
    if (!here.length) { if (linear !== null && linear !== undefined) edges[from].add(linear); continue; }
    for (const m of here) {
      for (const t of (m.targets || [])) {
        const ti = sc.branches.findIndex((b) => b.line === t.branchLine);
        if (ti >= 0) edges[from].add(nodeOf.get(si + '#' + ti));
      }
      const ri = m.resumeLine != null ? sc.branches.findIndex((b) => b.line === m.resumeLine) : -1;
      if (ri >= 0) edges[from].add(nodeOf.get(si + '#' + ri));
      else if (m.resumeLine == null && m.resume === '(следующая сцена)') { const nx = firstNodeOfSceneFrom(si); if (nx !== null) edges[from].add(nx); }
      if (hasNarrationAfter(sc, m)) { if (linear !== null && linear !== undefined) edges[from].add(linear); menusAfterMenu.push(m.line); }
    }
  }
}

const visited = new Uint8Array(branchNodes.length);
const queue = branchNodes.length ? [0] : [];
while (queue.length) {
  const n = queue.shift();
  if (visited[n]) continue;
  visited[n] = 1;
  for (const e of edges[n]) if (!visited[e]) queue.push(e);
}
const unreachable = [];
for (let i = 0; i < branchNodes.length; i++) {
  if (visited[i]) continue;
  const node = branchNodes[i];
  let best = null;
  for (const sc of scenes) for (const m of sc.menus) for (const opt of m.options) {
    const s = similarity(normPhrase(node.title), normPhrase(opt.label));
    if (!best || s > best.score) best = { score: s, option: opt.label, line: opt.line, scene: sc.title, menuLine: m.line };
  }
  unreachable.push({ scene: node.scene, line: node.line, branch: node.title, si: node.si, bi: node.bi, bestOption: best });
}

// ------------------------------------------------------------------ structural extras

const emptyBranches = [];
for (const sc of scenes) {
  for (let b = 0; b < sc.branches.length; b++) {
    const branch = sc.branches[b];
    const next = sc.branches[b + 1];
    const end = next ? next.line : (scenes[scenes.indexOf(sc) + 1] ? scenes[scenes.indexOf(sc) + 1].line : lines.length + 1);
    if (end - branch.line <= 2) emptyBranches.push({ scene: sc.title, branch: branch.title, line: branch.line });
  }
}
const neverTargeted = [];
for (const sc of scenes) for (const b of sc.branches) if (!branchUsage.has(b)) neverTargeted.push({ scene: sc.title, branch: b.title, line: b.line });
const titlesSeen = new Map();
for (const sc of scenes) for (const b of sc.branches) {
  const key = sc.title + '||' + normPhrase(b.title);
  if (titlesSeen.has(key)) titlesSeen.get(key).push(b.line); else titlesSeen.set(key, [b.line]);
}
const duplicateTitles = [...titlesSeen.entries()].filter(([, arr]) => arr.length > 1).map(([k, arr]) => ({ scene: k.split('||')[0], title: k.split('||')[1], lines: arr }));

// ------------------------------------------------------------------ report

const total = stats.exact + stats.normalized + stats.slug + stats.contains + stats.fuzzy + stats.manual + stats.unresolved;
const md = [];
const P = (x) => md.push(x);
P('# РЕЗОНАНС — структура меню и веток (V9)');
P('');
P('Автономная перепроверка правила «пункт меню → ветка», которое применяет импортёр Unity. Скрипт `vn_menu_audit.cjs`');
P('повторяет лестницу поиска `VNMarkdownParser.FindTarget` один в один: точное совпадение заголовка → нормализованная');
P('фраза → slug → вхождение подстроки → Левенштейн ≥ 0,72. Область поиска — только ветки своей сцены, как у импортёра.');
P('');
P('- источник: `' + src + '`');
P('- сцен: ' + counters.sceneHeadings + ', веток: ' + counters.branchHeadings + ', меню: ' + counters.menus + ', пунктов: ' + total);
P('- условий вида `*(Если …:)*`: ' + counters.conditionals);
P('');
P('## 1. Как разводятся пункты меню');
P('');
P('| способ | пунктов | доля |');
P('| --- | ---: | ---: |');
const rows = [
  ['точное совпадение заголовка', stats.exact],
  ['совпадение после нормализации (кавычки, пунктуация, регистр)', stats.normalized],
  ['совпадение ascii-slug', stats.slug],
  ['заголовок внутри пункта (или наоборот)', stats.contains],
  ['нечёткое совпадение (Левенштейн ≥ 0,72)', stats.fuzzy],
  ['авторский биндинг по формулировке (VNMenuBindings.json)', stats.manual],
  ['НЕ найдено — нужен ручной биндинг', stats.unresolved]
];
for (const [name, n] of rows) P('| ' + name + ' | ' + n + ' | ' + (total ? (100 * n / total).toFixed(1) : '0') + '% |');
P('');
P(BINDINGS_PATH
  ? 'Лестница применена поверх файла `' + BINDINGS_PATH + '`: строки, где заголовок ветки не совпал с пунктом, берутся из авторского биндинга.'
  : 'Ручных записей в `VNMenuBindings.json` на этом прогоне не учитывалось — это список того, что импортёр угадывает сам.');
P('');

P('## 2. Пункты без ветки (' + unresolved.length + ')');
P('');
P('Каждый пункт — строка акта, к которой не подошёл ни один заголовок ветки этой сцены. Ниже ближайший кандидат и');
P('похожесть: если она высока, правится заголовком ветки в markdown; если низка — правится сам пункт или связь');
P('записывается вручную через Rezonance → Menu Binder.');
P('');
P('| строка пункта | сцена | пункт | ближайшая ветка (строка, похожесть) |');
P('| ---: | --- | --- | --- |');
for (const u of unresolved) {
  const near = u.nearest.map((c) => '«' + c.title + '» L' + c.line + ' · ' + c.score.toFixed(2)).join(' / ');
  P('| ' + u.optionLine + ' | ' + u.scene + ' | ' + u.option.replace(/\|/g, '\\|') + ' | ' + near + ' |');
}
P('');

P('## 3. Меню, где не разрешился ни один пункт (' + menusWithoutBranch.length + ')');
P('');
for (const m of menusWithoutBranch) P('- L' + m.menuLine + ' «' + m.prompt + '» (сцена «' + m.scene + '», пунктов ' + m.options + ')');
P('');

P('## 4. Ветки, в которые не ведёт ни один пункт (' + neverTargeted.length + ')');
P('');
P('Это не обязательно ошибка: линейные ветки идут одна за другой. Список нужен как карта — если ветка была создана под');
P('выбор и осталась недостижимой, её надо либо прицепить к меню, либо снять.');
P('');
P('| строка | сцена | ветка |');
P('| ---: | --- | --- |');
for (const b of neverTargeted.slice(0, 400)) P('| ' + b.line + ' | ' + b.scene + ' | ' + b.branch + ' |');
if (neverTargeted.length > 400) P('| … | … | ещё ' + (neverTargeted.length - 400) + ' |');
P('');

P('## 5. Дубли заголовков веток внутри одной сцены (' + duplicateTitles.length + ')');
P('');
P('Два одинаковых заголовка в одной сцене дают один и тот же id со суффиксом `-2`: выбор импортёра становится');
P('зависимым от порядка строк, а правка одного заголовка молча меняет адрес ветки.');
P('');
for (const d of duplicateTitles) P('- «' + d.title + '» в сцене «' + d.scene + '» на строках ' + d.lines.join(', '));
if (!duplicateTitles.length) P('- нет');
P('');

P('## 6. Пустые и почти пустые ветки (' + emptyBranches.length + ')');
P('');
for (const b of emptyBranches.slice(0, 120)) P('- L' + b.line + ' «' + b.branch + '» (сцена «' + b.scene + '»)');
if (emptyBranches.length > 120) P('- … и ещё ' + (emptyBranches.length - 120));
P('');

if (BINDINGS_PATH) {
  P('## 7. Авторские строки, которые не сработали (' + bindingMisses.length + ')');
  P('');
  P('Строка биндинга найдена по тексту пункта, но её цель не читается: заголовок ветки отсутствует или повторяется.');
  P('Импортёр в этом случае оставляет пункт неразрешённым и пишет MENU_BINDING_STALE / MENU_BINDING_AMBIGUOUS.');
  P('');
  for (const b of bindingMisses)
    P('- L' + b.line + ' «' + b.option + '» (сцена «' + b.scene + '») -> «' + (b.wanted || '') + '»: ' + b.mode +
      (b.count ? ' (' + b.count + ' совпадений)' : ''));
  if (!bindingMisses.length) P('- нет');
  P('');
}

P('## 8. Ветки, недостижимые ни одним путём (' + unreachable.length + ')');
P('');
P('Обход по правилам движка: линейное продолжение ветки, пункт меню и возврат после развилки. Если ветка не');
P('встретилась ни в одном из этих рёбер, игрок её не увидит — её надо либо прицепить, либо убрать из акта.');
P('Правее — самый похожий пункт меню во всём акте: он подсказывает, для какого выбора ветка писалась.');
P('');
P('| строка | сцена | ветка | самый похожий пункт (строка, похожесть) |');
P('| ---: | --- | --- | --- |');
for (const u of unreachable) {
  const b = u.bestOption;
  P('| ' + u.line + ' | ' + u.scene + ' | ' + u.branch + ' | ' +
    (b ? '«' + b.option + '» L' + b.line + ' · ' + b.score.toFixed(2) + ' (сцена «' + b.scene + '»)' : '—') + ' |');
}
if (!unreachable.length) P('| — | — | все ветки достижимы | — |');
P('');
P('- достигнуто веток: ' + [...visited].filter((v) => v).length + ' из ' + branchNodes.length);
P('');

P('## 9. Спорные совпадения лесенки (' + weakChoices.length + ')');
P('');
P('Пункт подошёл не одной ветке: по вхождению подстроки импортёр берёт самый близкий по написанию заголовок и');
P('помечает совпадение как contains:N, по нечёткому совпадению — разрыв похожести меньше 0,12. Такой адрес стоит');
P('закрепить строкой в VNMenuBindings.json (при полной уверенности — с флагом Force this target).');
P('');
P('| строка пункта | сцена | пункт | выбранная ветка | другая подходящая ветка |');
P('| ---: | --- | --- | --- | --- |');
for (const w of weakChoices)
  P('| ' + w.line + ' | ' + w.scene + ' | ' + w.option.replace(/\|/g, '\\|') + ' | ' + w.chosen + ' L' + w.chosenLine +
    ' (' + w.mode + ') | ' + w.others.join(' / ') + ' |');
if (!weakChoices.length) P('| — | — | нет | — | — |');
P('');

P('## 10. Рассказ, написанный сразу после меню (' + menusAfterMenu.length + ')');
P('');
P('Движок на пункте меню останавливается и ждёт выбора: всё, что стоит в той же ветке после самого меню, игрок не');
P('увидит никогда. Такой текст надо перенести либо перед меню, либо внутрь ветки, куда он относится по смыслу.');
P('Разделительные линии «---» и заголовки веток рассказом не считаются.');
P('');
P('| строка меню | сцена | что стоит после меню |');
P('| ---: | --- | --- |');
for (const ln of menusAfterMenu) {
  let owner = '—', text = '—';
  for (const sc of scenes) {
    const m = sc.menus.find((x) => x.line === ln);
    if (m) owner = sc.title;
  }
  for (let i = ln; i < lines.length; i++) {
    const t = lines[i].trim();
    if (!t.length || /^#{1,4} /.test(t) || /^-{3,}$/.test(t) || /^[-*]\s/.test(t) || /^\*\(/.test(t)) continue;
    text = t.slice(0, 120);
    break;
  }
  P('| ' + ln + ' | ' + owner + ' | ' + text.replace(/\|/g, '\\|') + ' |');
}
if (!menusAfterMenu.length) P('| — | после меню нигде ничего не стоит | — |');
P('');

fs.mkdirSync(path.dirname(outMd), { recursive: true });
fs.writeFileSync(outMd, md.join('\r\n'), 'utf8');
fs.writeFileSync(outJson, JSON.stringify({
  src, counters, stats, unresolved, bindingMisses, weakChoices,
  unreachable: unreachable.map((u) => ({ scene: u.scene, line: u.line, branch: u.branch, bestOption: u.bestOption })),
  menusWithNarrationAfterMenu: menusAfterMenu,
  menusWithoutBranch, neverTargeted, emptyBranches, duplicateTitles,
  hubMenus, ambiguous,
  menus: scenes.map((sc) => ({
    scene: sc.title, line: sc.line,
    menus: sc.menus.map((m) => ({
      prompt: m.prompt, line: m.line, options: m.options, resume: m.resume, resumeLine: m.resumeLine
    }))
  }))
}, null, 1), 'utf8');

console.log('menus=' + counters.menus + ' options=' + total + ' resolved=' + (total - stats.unresolved) +
  ' unresolved=' + stats.unresolved + ' (exact ' + stats.exact + ', normalized ' + stats.normalized +
  ', slug ' + stats.slug + ', contains ' + stats.contains + ', fuzzy ' + stats.fuzzy + ', manual ' + stats.manual + ')');
console.log('menus without any resolved option=' + menusWithoutBranch.length +
  ', branches with no incoming option=' + neverTargeted.length +
  ', duplicate titles=' + duplicateTitles.length + ', empty branches=' + emptyBranches.length);
console.log('unreachable branches=' + unreachable.length + ', weak ladder choices=' + weakChoices.length +
  ', menus with narration after them=' + menusAfterMenu.length);
console.log('report=' + outMd + ' json=' + outJson);
