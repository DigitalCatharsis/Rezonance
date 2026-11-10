#!/usr/bin/env node
// РЕЗОНАНС — короткий запуск C#-зонда через Unity MCP с чистым выводом.
// node Tools/probes/ask.cjs Tools/probes/voice_live.cs [timeoutSec]
'use strict';
const { execFileSync } = require('child_process');
const fs = require('fs');
const path = require('path');

const file = process.argv[2];
if (!file) { console.error('usage: ask.cjs <probe.cs> [timeoutSec]'); process.exit(2); }
const abs = path.resolve(file).replace(/\\/g, '/');
const timeout = process.argv[3] || '180';
const argsFile = abs + '.args.json';
fs.writeFileSync(argsFile, JSON.stringify({ action: 'execute', codeFile: abs }));
let raw = '';
try {
  raw = execFileSync(process.execPath, [path.join(__dirname, 'unity_mcp.cjs'), 'execute_code', '@' + argsFile, timeout],
    { encoding: 'utf8', maxBuffer: 32 * 1024 * 1024 });
} catch (e) {
  console.error('mcp call failed: ' + (e && e.message));
  process.exit(1);
} finally {
  try { fs.unlinkSync(argsFile); } catch (e) { /* temp file */ }
}
let payload;
try { payload = JSON.parse(raw); } catch (e) { console.log(raw); process.exit(0); }
const text = payload && payload.content && payload.content[0] ? payload.content[0].text : raw;
let inner;
try { inner = JSON.parse(text); } catch (e) { console.log(text); process.exit(0); }
if (!inner.success) {
  console.log('FAILED: ' + inner.message);
  if (inner.data && inner.data.errors) console.log(inner.data.errors.join('\n'));
  process.exit(0);
}
const out = inner.data && inner.data.result !== undefined ? inner.data.result : inner.message;
console.log(typeof out === 'string' ? out : JSON.stringify(out, null, 1));
