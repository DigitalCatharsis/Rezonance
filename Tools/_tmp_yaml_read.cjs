// одноразовый читатель YAML-ассетов для отладки (не часть контура)
'use strict';
const fs = require('fs');
const P = require('./paths.cjs');
function unesc(s) {
  return s.replace(/"$/g, '').replace(/^"/, '').replace(/\\u([0-9a-fA-F]{4})/g, (m, h) => String.fromCharCode(parseInt(h, 16)));
}
function rows(file, listKey) {
  const lines = fs.readFileSync(file, 'utf8').split(/\r?\n/);
  const out = [];
  let cur = null, inList = false;
  for (const l of lines) {
    if (new RegExp('^\\s*' + listKey + ':').test(l)) { inList = true; continue; }
    if (!inList) continue;
    let m = l.match(/^\s*- (\w+): ?(.*)$/);
    if (m) { cur = {}; cur[m[1]] = unesc(m[2]); out.push(cur); continue; }
    m = l.match(/^\s*- (.*)$/);
    if (m) { cur = { _v: unesc(m[1]) }; out.push(cur); continue; }
    m = l.match(/^\s{4,}(\w+): ?(.*)$/);
    if (m && cur) { cur[m[1]] = unesc(m[2]); continue; }
    m = l.match(/^\s{4,}- (\w+): ?(.*)$/);
    if (m && cur) { (cur._sub = cur._sub || []).push(m[1] + '=' + unesc(m[2])); continue; }
    m = l.match(/^\s{4,}- (.*)$/);
    if (m && cur) { (cur._sub = cur._sub || []).push(unesc(m[1])); continue; }
    if (/^\S/.test(l) && l.trim().length) inList = false;
  }
  return out;
}
module.exports = { rows, unesc };
if (require.main === module) {
  const f = process.argv[2], k = process.argv[3];
  console.log(JSON.stringify(rows(f, k), null, 1));
}
