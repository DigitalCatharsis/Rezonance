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
// Путь к самому редактору Unity — факт машины, а не проекта. Его можно задать через VN_UNITY;
// без переменной сначала используется Unity из PATH, затем типовые каталоги Unity Hub.
function projectUnityVersion() {
  const file = path.join(PROJ, 'ProjectSettings/ProjectVersion.txt');
  if (!fs.existsSync(file)) return '';
  const text = fs.readFileSync(file, 'utf8');
  const match = text.match(/^m_EditorVersion:\s*([^\s]+)/m);
  return match ? match[1].trim() : '';
}

function editorFromCandidate(candidate) {
  if (!candidate) return '';
  const normalized = path.resolve(candidate);
  const exe = path.basename(normalized).toLowerCase() === 'unity.exe'
    ? normalized
    : path.join(normalized, 'Unity.exe');
  return fs.existsSync(exe) ? path.dirname(exe) : '';
}

function unityFromPath() {
  try {
    const result = cp.spawnSync(process.platform === 'win32' ? 'where.exe' : 'which', ['Unity.exe'], {
      encoding: 'utf8', windowsHide: true,
    });
    const first = (result.stdout || '').split(/\r?\n/).map((s) => s.trim()).find(Boolean);
    return editorFromCandidate(first);
  } catch (_) {
    return '';
  }
}

function unityCandidates(version) {
  const candidates = [];
  const envCandidates = [process.env.UNITY_EDITOR, process.env.UNITY_HOME];
  for (const value of envCandidates) if (value) candidates.push(value);
  if (process.env.ProgramFiles) candidates.push(path.join(process.env.ProgramFiles, 'Unity', 'Hub', 'Editor', version, 'Editor'));
  if (process.env['ProgramFiles(x86)']) candidates.push(path.join(process.env['ProgramFiles(x86)'], 'Unity', 'Hub', 'Editor', version, 'Editor'));
  if (process.env.LOCALAPPDATA) candidates.push(path.join(process.env.LOCALAPPDATA, 'Unity', 'Hub', 'Editor', version, 'Editor'));
  // Unity Hub is also commonly installed on a separate drive. Do not encode a user-specific drive;
  // inspect only conventional <drive>:\Editors\<version>\Editor locations.
  if (process.platform === 'win32') {
    for (let code = 65; code <= 90; code++) {
      const drive = String.fromCharCode(code) + ':\\';
      candidates.push(path.join(drive, 'Editors', version, 'Editor'));
      candidates.push(path.join(drive, 'Unity', 'Hub', 'Editor', version, 'Editor'));
    }
  }
  return candidates;
}

function resolveUnityEditor() {
  const explicit = editorFromCandidate(process.env.VN_UNITY);
  if (process.env.VN_UNITY && !explicit) {
    throw new Error('VN_UNITY указан, но Unity.exe не найден в: ' + process.env.VN_UNITY);
  }
  if (explicit) return explicit;
  const fromPath = unityFromPath();
  if (fromPath) return fromPath;
  const version = projectUnityVersion();
  for (const candidate of unityCandidates(version)) {
    const editor = editorFromCandidate(candidate);
    if (editor) return editor;
  }
  throw new Error('Unity Editor не найден. Укажите VN_UNITY как путь к папке Editor ' +
    '(например, .../Unity/Hub/Editor/<version>/Editor) и повторите запуск.');
}

const UNITY = resolveUnityEditor();
const DOTNET = path.join(UNITY, 'Data/DotNetSdk/dotnet.exe');
const SDK_DIR = path.join(UNITY, 'Data/DotNetSdk/sdk');
const UNITY_API = path.join(UNITY, 'Data/UnityReferenceAssemblies/unity-4.8-api');

function resolveReferenceHint(name, hint) {
  const original = hint ? hint.replace(/\\/g, '/') : '';
  const direct = original ? abs(original) : '';
  if (direct && fs.existsSync(direct)) return direct;
  if (original) {
    const marker = original.toLowerCase().lastIndexOf('/editor/');
    if (marker >= 0) {
      const remapped = path.join(UNITY, original.slice(marker + '/editor/'.length));
      if (fs.existsSync(remapped)) return remapped;
    }
  }
  const simple = path.join(UNITY_API, name + '.dll');
  return fs.existsSync(simple) ? simple : null;
}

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
    refs.push({ name, hint: resolveReferenceHint(name, hint) });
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
  const errors = text.split(/\r?\n/).filter((l) => /\berror CS\d+/.test(l));
  const warnings = text.split(/\r?\n/).filter((l) => /: warning CS/.test(l));
  const processFailure = res.error || res.status !== 0 || /\bOut of memory\b/i.test(text);
  const scoped = warnings.filter((l) => /Assets\/Rezonance/.test(l));
  if (errors.length || processFailure) {
    if (errors.length) {
      console.log('ОШИБКИ (' + errors.length + '):');
      for (const e of errors.slice(0, 60)) console.log('  ' + e);
    }
    if (res.error) console.log('СБОЙ ЗАПУСКА COMPILER: ' + res.error.message);
    if (res.status !== 0 && !errors.length) console.log('COMPILER EXIT CODE: ' + res.status);
    if (/\bOut of memory\b/i.test(text)) console.log('COMPILER: Out of memory');
  } else console.log('компилируется без ошибок; предупреждений ' + warnings.length + ' (своих ' + scoped.length + ')');
  if (scoped.length) for (const w of scoped.slice(0, 25)) console.log('  ! ' + w);
  if (!errors.length && !scoped.length && text.trim().length && !/Assets\/Rezonance/.test(text)) {
    const other = text.split(/\r?\n/).filter((l) => /\berror\b/i.test(l)).slice(0, 10);
    if (other.length) console.log('прочее: ' + other.join(' | '));
  }
  return { ok: errors.length === 0 && !processFailure, out, assembly: info.assembly };
}

const runtime = build(runtimeInfo, extraRuntime, null);
const editor = build(editorInfo, extraEditor, runtime && runtime.ok ? { 'Assembly-CSharp': runtime.out } : null);
console.log('итог: runtime ' + (runtime ? (runtime.ok ? 'ok' : 'FAIL') : 'skip') +
  ', editor ' + (editor ? (editor.ok ? 'ok' : 'FAIL') : 'skip'));
