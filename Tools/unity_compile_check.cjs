#!/usr/bin/env node
// РЕЗОНАНС — проверка компиляции без запуска Unity.
// Берёт csproj, которые Unity сгенерировало для Assembly-CSharp и Assembly-CSharp-Editor, и прогоняет
// те же исходники через тот же Roslyn (DotNetSdk Unity) с теми же defines и ссылками. Это способ
// увидеть CS-ошибки в правках сегодня, пока мост к редактору не отвечает.
'use strict';
const fs = require('fs');
const path = require('path');
const cp = require('child_process');

const P = require('./paths.cjs');
const PROJ = process.argv[2] || P.ROOT;
// Путь к самому редактору Unity — факт машины, а не проекта; его перебивают через VN_UNITY.
const UNITY = process.env.VN_UNITY || 'E:/UnityEngine/6000.6.0f1/Editor';
const DOTNET = path.join(UNITY, 'Data/DotNetSdk/dotnet.exe');
const SDK_DIR = path.join(UNITY, 'Data/DotNetSdk/sdk');
const CSC = (() => {
  for (const v of fs.readdirSync(SDK_DIR)) {
    const p = path.join(SDK_DIR, v, 'Roslyn/bincore/csc.dll');
    if (fs.existsSync(p)) return p;
  }
  throw new Error('csc.dll not found under ' + SDK_DIR);
})();

const OUT_DIR = path.join(PROJ, 'Temp', 'vn_compile_check');
fs.mkdirSync(OUT_DIR, { recursive: true });

function readAll(file, enc) { return fs.readFileSync(file, enc || 'utf8').replace(/^\uFEFF/, ''); }

function abs(p) {
  const t = p.replace(/\\\\/g, '\\').replace(/\\/g, '/');
  return /^[A-Za-z]:\//.test(t) ? t : (path.join(PROJ, t) + '').replace(/\\/g, '/');
}

function parseCsproj(csprojPath) {
  const xml = readAll(csprojPath);
  const pick = (tag) => {
    const m = xml.match(new RegExp('<' + tag + '>([^<]*)</' + tag + '>', 'i'));
    return m ? m[1] : '';
  };
  const includes = [];
  const refRe = /<Compile\s+Include="([^"]+)"\s*\/>/g;
  let m;
  while ((m = refRe.exec(xml)) !== null) includes.push(m[1]);
  const refs = [];
  const refItemRe = /<Reference\s+Include="([^"]+)"[^>]*>([\s\S]*?)<\/Reference>|<Reference\s+Include="([^"]+)"[^>]*\/>/g;
  while ((m = refItemRe.exec(xml)) !== null) {
    const name = (m[1] || m[3] || '').split(',')[0].trim();
    const hint = m[2] ? (m[2].match(/<HintPath>([^<]+)<\/HintPath>/) || [])[1] : null;
    refs.push({ name, hint: hint ? abs(hint) : null });
  }
  return {
    assembly: pick('AssemblyName'),
    lang: pick('LangVersion') || '9.0',
    nowarn: pick('NoWarn'),
    defines: pick('DefineConstants').split(';').filter(Boolean),
    sources: includes.map(abs),
    refs,
  };
}

function q(p) { return /[ ()&]/.test(p) ? '"' + p + '"' : p; }

// Unity перегенерирует csproj при импорте; пока редактор молчит, свежие файлы в списке отсутствуют.
// Дописываем всё из Assets/Rezonance, чего нет ни в одном проекте: Editor/ -> редакторный, остальное -> рантайм.
function collectProjectFiles() {
  const root = path.join(PROJ, 'Assets', 'Rezonance');
  const found = [];
  (function walk(dir) {
    for (const e of fs.readdirSync(dir, { withFileTypes: true })) {
      const p = path.join(dir, e.name);
      if (e.isDirectory()) { if (e.name !== 'Bin' && e.name !== 'obj') walk(p); continue; }
      if (e.name.endsWith('.cs')) found.push(p.replace(/\\/g, '/'));
    }
  })(root);
  return found;
}

const runtimeInfo = parseCsproj(path.join(PROJ, 'Assembly-CSharp.csproj'));
const editorInfo = fs.existsSync(path.join(PROJ, 'Assembly-CSharp-Editor.csproj'))
  ? parseCsproj(path.join(PROJ, 'Assembly-CSharp-Editor.csproj')) : null;
const known = new Set(runtimeInfo.sources.concat(editorInfo ? editorInfo.sources : []));
const extraRuntime = [];
const extraEditor = [];
for (const f of collectProjectFiles()) {
  if (known.has(f)) continue;
  (/\/Editor\//.test(f) ? extraEditor : extraRuntime).push(f);
}
if (extraRuntime.length || extraEditor.length)
  console.log('вне списков csproj: рантайм +' + extraRuntime.length + ', редактор +' + extraEditor.length +
    ' (' + extraRuntime.concat(extraEditor).map((f) => path.basename(f)).join(', ') + ')');

function build(info, extraSources, extraRefs) {
  if (!info) { console.log('нет проекта'); return null; }
  const out = path.join(OUT_DIR, info.assembly + '.dll');
  const rsp = [];
  rsp.push('-nologo', '-noconfig', '-nostdlib+', '-target:library', '-langversion:' + info.lang, '-utf8output');
  rsp.push('-out:' + q(out));
  if (info.nowarn) rsp.push('-nowarn:' + info.nowarn.replace(/;/g, ','));
  if (info.defines.length) rsp.push('-define:' + info.defines.join(';'));
  const added = new Set();
  for (const r of info.refs) {
    if (extraRefs && extraRefs[r.name]) { rsp.push('-r:' + q(extraRefs[r.name])); added.add(extraRefs[r.name]); continue; }
    const p = r.hint ? r.hint.replace(/\\/g, '/') : null;
    if (p && fs.existsSync(p)) { rsp.push('-r:' + q(p)); added.add(p); continue; }
    if (!p) rsp.push('-r:' + r.name + '.dll');
  }
  for (const extra of (extraRefs ? Object.values(extraRefs) : [])) {
    if (!added.has(extra)) rsp.push('-r:' + q(extra));
  }
  const sources = info.sources.concat(extraSources || []);
  const existing = sources.filter((s) => fs.existsSync(s));
  const missing = sources.filter((s) => !fs.existsSync(s));
  for (const s of existing) rsp.push(q(s));
  const rspPath = path.join(OUT_DIR, info.assembly + '.rsp');
  fs.writeFileSync(rspPath, rsp.join('\n'), 'utf8');
  console.log('== ' + info.assembly + ': ' + existing.length + ' файлов, ' + missing.length + ' отсутствует');
  if (missing.length) console.log('   (пропущены: ' + missing.slice(0, 5).join(', ') + ')');
  const res = cp.spawnSync(DOTNET, [CSC, '@' + rspPath], { encoding: 'utf8', maxBuffer: 64 * 1024 * 1024 });
  const text = (res.stdout || '') + (res.stderr || '');
  fs.writeFileSync(path.join(OUT_DIR, info.assembly + '.log'), text, 'utf8');
  const errors = text.split(/\r?\n/).filter((l) => /: error CS/.test(l));
  const warnings = text.split(/\r?\n/).filter((l) => /: warning CS/.test(l));
  const scoped = warnings.filter((l) => /Assets\/Rezonance/.test(l));
  if (errors.length) { console.log('ОШИБКИ (' + errors.length + '):'); for (const e of errors.slice(0, 60)) console.log('  ' + e); }
  else console.log('компилируется без ошибок; предупреждений ' + warnings.length + ' (своих ' + scoped.length + ')');
  if (scoped.length) for (const w of scoped.slice(0, 25)) console.log('  ! ' + w);
  if (!errors.length && !scoped.length && text.trim().length && !/Assets\/Rezonance/.test(text)) {
    const other = text.split(/\r?\n/).filter((l) => /\berror\b/i.test(l)).slice(0, 10);
    if (other.length) console.log('прочее: ' + other.join(' | '));
  }
  return { ok: errors.length === 0, out, assembly: info.assembly };
}

const runtime = build(runtimeInfo, extraRuntime, null);
const editor = build(editorInfo, extraEditor, runtime && runtime.ok ? { 'Assembly-CSharp': runtime.out } : null);
console.log('итог: runtime ' + (runtime ? (runtime.ok ? 'ok' : 'FAIL') : 'skip') +
  ', editor ' + (editor ? (editor.ok ? 'ok' : 'FAIL') : 'skip'));
