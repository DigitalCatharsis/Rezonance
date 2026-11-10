#!/usr/bin/env node
// РЕЗОНАНС — прямой вызов Unity MCP через HTTP, когда коннектор Qoder не в списке инструментов чата.
// node tmp/unity_mcp.cjs <tool_name_without_prefix> '<json-args>' [timeoutSec]
// Пример: node tmp/unity_mcp.cjs read_console '{"action":"get","count":"20","format":"plain","types":["error"]}'
'use strict';
const http = require('http');

const tool = process.argv[2];
// Аргументы можно передать файлом: node tmp/unity_mcp.cjs execute_code @tmp/args.json
// Так длинный C# не ломается об экранирование оболочки.
const rawArgs = process.argv[3] && process.argv[3][0] === '@'
  ? require('fs').readFileSync(process.argv[3].slice(1), 'utf8') : process.argv[3];
const args = rawArgs ? JSON.parse(rawArgs) : {};
// execute_code с длинным телом удобнее держать в .cs: {"action":"execute","codeFile":"tmp/probe.cs"}
if (args.codeFile) { args.code = require('fs').readFileSync(args.codeFile, 'utf8'); delete args.codeFile; }
const timeoutSec = parseInt(process.argv[4] || '180', 10);
if (!tool) { console.error('usage: unity_mcp.cjs <tool> [json] [timeoutSec]'); process.exit(2); }

function rpc(method, params, sessionId, wait) {
  return new Promise((resolve, reject) => {
    const body = JSON.stringify({ jsonrpc: '2.0', ...(wait ? { id: Date.now() } : {}), method, params });
    const headers = {
      'Content-Type': 'application/json',
      'Accept': 'application/json, text/event-stream',
      'Content-Length': Buffer.byteLength(body),
    };
    if (sessionId) headers['mcp-session-id'] = sessionId;
    const req = http.request({ host: '127.0.0.1', port: 8080, path: '/mcp', method: 'POST', headers, timeout: timeoutSec * 1000 },
      (res) => {
        let text = '';
        res.on('data', (d) => { text += d; });
        res.on('end', () => {
          if (!wait) { resolve({ headers: res.headers, result: null }); return; }
          const sid = res.headers['mcp-session-id'];
          let payload = null;
          for (const line of text.split(/\r?\n/)) {
            if (!line.startsWith('data:')) continue;
            try { payload = JSON.parse(line.slice(5).trim()); } catch (e) { /* partial frame */ }
          }
          if (!payload && text.trim().length) { try { payload = JSON.parse(text); } catch (e) { /* keep raw */ } }
          resolve({ headers: res.headers, sessionId: sid, result: payload, raw: text });
        });
      });
    req.on('timeout', () => { req.destroy(new Error('timeout after ' + timeoutSec + 's')); });
    req.on('error', reject);
    req.write(body);
    req.end();
  });
}

(async () => {
  const init = await rpc('initialize', {
    protocolVersion: '2024-11-05',
    capabilities: {},
    clientInfo: { name: 'rezonance-cli', version: '1' },
  }, null, true);
  const sid = init.sessionId;
  if (!sid) throw new Error('no session id: ' + (init.raw || '').slice(0, 300));
  await rpc('notifications/initialized', {}, sid, false);
  const out = await rpc('tools/call', { name: tool, arguments: args }, sid, true);
  const res = out.result && out.result.result !== undefined ? out.result.result : out.result;
  console.log(JSON.stringify(res === null ? out.result : res, null, 1).slice(0, 40000));
})().catch((e) => { console.error('FAILED: ' + e.message); process.exit(1); });
