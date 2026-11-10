#!/usr/bin/env node
// Independent structural scan of the READABLE source, used to verify the Unity importer's report.
// Counts structures and lists the hard cases (ambiguous menu targets, duplicate branch titles,
// empty branches, inline backticks, nested quotes). Read-only: writes one JSON + prints a summary.
const fs = require('fs');

const path = require('path');
const P = require('./paths.cjs');
const src = process.argv[2] || P.SOURCE_MD;
const out = process.argv[3] || path.join(P.AUDIT, 'vn_scan_report.json');
const raw = fs.readFileSync(src, 'utf8').replace(/^\uFEFF/, '');
const lines = raw.split(/\r?\n/);

const norm = (s) => (s || '')
  .replace(/[«»"“”'„‟]/g, '')
  .replace(/\s+/g, ' ')
  .trim()
  .replace(/[.…:;!,—-]+$/g, '')
  .toLowerCase();

const scenes = [];
let scene = null;
let branch = null;
let lastMenu = null;
const problems = {
  menuOptionUnresolved: [],
  duplicateBranchTitles: [],
  emptyBranches: [],
  branchesOutsideScene: [],
  menuWithoutOptions: [],
  listOutsideMenu: [],
  fourLevel: [],
  speakerUnknownShape: [],
};
const counters = {
  scenes: 0, branches: 0, menus: 0, menuOptions: 0, conditionals: 0, miniGames: 0,
  backtickLines: 0, backtickInline: 0, dialogue: 0, playerLines: 0, innerVoice: 0,
  remarks: 0, narration: 0, blank: 0, glossary: 0, separators: 0, other: 0,
};
const speakers = {};
const consumed = new Set();
const speakerRawVariants = {};
const glossaryTerms = [];
const inlineBacktickSamples = [];

function openScene(title, ln) {
  scene = { title, line: ln, branches: [], menuCount: 0 };
  scenes.push(scene);
  counters.scenes++;
  branch = null;
}
function openBranch(title, ln) {
  if (!scene) { problems.branchesOutsideScene.push({ line: ln, title }); }
  branch = { title, line: ln, nodes: 0, afterMenu: lastMenu };
  counters.branches++;
  if (scene) {
    const dup = scene.branches.find((b) => norm(b.title) === norm(title));
    if (dup) problems.duplicateBranchTitles.push({ scene: scene.title, title, lines: [dup.line, ln] });
    scene.branches.push(branch);
  }
}

for (let i = 0; i < lines.length; i++) {
  if (consumed.has(i)) continue;
  const ln = i + 1;
  const line = lines[i];
  const t = line.trim();

  if (/^####/.test(t)) { problems.fourLevel.push({ line: ln, text: t.slice(0, 60) }); counters.other++; continue; }
  if (/^### /.test(t)) { openBranch(t.slice(4).trim(), ln); continue; }
  if (/^## /.test(t)) { openScene(t.slice(3).trim(), ln); continue; }
  if (/^---+$/.test(t)) { counters.separators++; continue; }
  if (t === '') { counters.blank++; continue; }

  if (/^\*\*Что делаете Вы:\*\*|^\*\*Ваш .*:\*\*|^\*\*[А-ЯЁA-Z].*:\*\*$/.test(t) && !/:«/.test(t)) {
    lastMenu = { line: ln, prompt: t.replace(/\*\*/g, ''), options: [], sceneTitle: scene && scene.title };
    counters.menus++;
    if (scene) scene.menuCount++;
    // options: skip blanks, then consume consecutive "- " lines (blank-separated groups allowed)
    let j = i + 1;
    while (j < lines.length) {
      const nt = lines[j].trim();
      if (nt === '') { j++; continue; }
      if (!/^- /.test(nt)) break;
      const label = nt.slice(2).trim();
      lastMenu.options.push({ line: j + 1, label });
      counters.menuOptions++;
      consumed.add(j);
      j++;
    }
    if (lastMenu.options.length === 0) problems.menuWithoutOptions.push({ line: ln, prompt: lastMenu.prompt });
    i = j - 1;
    continue;
  }

  if (/^- /.test(t)) { problems.listOutsideMenu.push({ line: ln, text: t.slice(0, 60) }); counters.other++; continue; }

  if (/^\*\(Если /.test(t)) { counters.conditionals++; if (branch) branch.nodes++; continue; }
  if (/^\[Мини-игра\]$/.test(t)) { counters.miniGames++; if (branch) branch.nodes++; continue; }

  const m = t.match(/^([А-ЯЁ][А-ЯЁ0-9 _-]*)(\s*\(([^)]*)\))?:\s*«(.*)»$/);
  if (m) {
    const who = m[1].trim();
    if (m[1] !== who) speakerRawVariants[m[1]] = (speakerRawVariants[m[1]] || 0) + 1;
    speakers[who] = (speakers[who] || 0) + 1;
    counters.dialogue++;
    if (branch) branch.nodes++;
    continue;
  }
  const mp = t.match(/^Вы\s*\(([^)]*)\):\s*«(.*)»$/);
  if (mp) { counters.innerVoice++; if (branch) branch.nodes++; continue; }
  const mp2 = /^Вы:\s*«(.*)»$/.test(t);
  if (mp2) { counters.playerLines++; if (branch) branch.nodes++; continue; }

  if (/^\[.*\]$/.test(t)) {
    counters.remarks++;
    if (t.includes('`')) { counters.backtickInline++; if (inlineBacktickSamples.length < 5) inlineBacktickSamples.push({ line: ln, text: t.slice(0, 90) }); }
    if (branch) branch.nodes++;
    continue;
  }
  if (/^`[^`]*`$/.test(t)) { counters.backtickLines++; if (branch) branch.nodes++; continue; }
  if (/`/.test(t)) { counters.backtickInline++; if (inlineBacktickSamples.length < 5) inlineBacktickSamples.push({ line: ln, text: t.slice(0, 90) }); }
  if (/^\*\*[^*]+\*\* — /.test(t)) { counters.glossary++; glossaryTerms.push({ line: ln, term: t.match(/^\*\*([^*]+)\*\*/)[1] }); if (branch) branch.nodes++; continue; }
  if (/^[А-ЯЁ][А-ЯЁ0-9 _-]*:/.test(t)) { problems.speakerUnknownShape.push({ line: ln, text: t.slice(0, 70) }); counters.other++; continue; }

  counters.narration++;
  if (branch) branch.nodes++;
}

// menu option -> branch resolution, restricted to the branches that follow the menu in the same scene
const scenesByName = scenes;
const resolution = [];
for (const sc of scenesByName) {
  for (const b of sc.branches) {
    if (!b.afterMenu) continue;
    if (b.afterMenu._resolved === undefined) b.afterMenu._resolved = [];
    b.afterMenu._resolved.push(b);
  }
}
for (const sc of scenesByName) {
  for (const b of sc.branches) {
    const menu = b.afterMenu;
    if (!menu || menu._done) continue;
    menu._done = true;
    const pool = (menu._resolved || []).filter((x) => x.line > menu.line);
    for (const opt of menu.options) {
      const hit = pool.find((x) => norm(x.title) === norm(opt.label));
      if (!hit) problems.menuOptionUnresolved.push({ scene: sc.title, menuLine: menu.line, option: opt.label, optionLine: opt.line, pool: pool.map((p) => p.title) });
    }
    // continuation = branch right after the last option-matched branch
    const matched = pool.filter((x) => menu.options.some((o) => norm(o.label) === norm(x.title)));
    if (matched.length) {
      const lastIdx = Math.max(...matched.map((x) => sc.branches.indexOf(x)));
      const cont = sc.branches[lastIdx + 1];
      if (!cont) problems.emptyBranches.push({ kind: 'no_continuation_after_menu', scene: sc.title, menuLine: menu.line });
      else resolution.push({ scene: sc.title, menuLine: menu.line, continuation: cont.title });
    } else {
      problems.emptyBranches.push({ kind: 'menu_without_any_matched_branch', scene: sc.title, menuLine: menu.line, prompt: menu.prompt });
    }
  }
}
for (const sc of scenesByName) {
  for (const b of sc.branches) if (b.nodes === 0) problems.emptyBranches.push({ kind: 'empty_branch', scene: sc.title, branch: b.title, line: b.line });
}

const top = Object.entries(speakers).sort((a, b) => b[1] - a[1]);
const report = { src, counters, speakersTotal: Object.keys(speakers).length, topSpeakers: top.slice(0, 25), glossaryCount: glossaryTerms.length, menuContinuationsFound: resolution.length, problems };
fs.writeFileSync(out, JSON.stringify(report, null, 2), 'utf8');
console.log(JSON.stringify({ counters, speakersTotal: Object.keys(speakers).length, glossaryCount: glossaryTerms.length, menuContinuationsFound: resolution.length }, null, 2));
console.log('--- problems:');
for (const [k, v] of Object.entries(problems)) console.log(k, '=', v.length);
console.log('--- top speakers:', top.slice(0, 12).map((s) => s[0] + ':' + s[1]).join(', '));
console.log('--- all labels:', Object.keys(speakers).sort().join(' | '));
console.log('--- raw variants needing trim:', JSON.stringify(speakerRawVariants));
console.log('--- unresolved sample:', JSON.stringify(problems.menuOptionUnresolved.slice(0, 8), null, 1));
console.log('--- dup titles sample:', JSON.stringify(problems.duplicateBranchTitles.slice(0, 8), null, 1));
console.log('--- no-continuation menus:', problems.emptyBranches.filter((e) => e.kind === 'no_continuation_after_menu').length);
console.log('--- menus w/o matched branch:', problems.emptyBranches.filter((e) => e.kind === 'menu_without_any_matched_branch').length);
console.log('--- options per menu distribution:', JSON.stringify(scenes.reduce((a, s) => { for (const b of s.branches) { /* noop */ } return a; }, {})));
