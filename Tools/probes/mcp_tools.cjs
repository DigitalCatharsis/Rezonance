#!/usr/bin/env node
// Список инструментов Unity MCP через HTTP: нужен, когда коннектор не в списке инструментов чата.
'use strict';
const http = require('http');
function rpc(method, params, sessionId, wait) {
  return new Promise((resolve, reject) => {
    const body = JSON.stringify({ jsonrpc: '2.0', ...(wait ? { id: Date.now() } : {}), method, params });
    const headers = { 'Content-Type': 'application/json', 'Accept': 'application/json, text/event-stream', 'Content-Length': Buffer.byteLength(body) };
    if (sessionId) headers['mcp-session-id'] = sessionId;
    const req = http.request({ host: '127.0.0.1', port: 8080, path: '/mcp', method: 'POST', headers, timeout: 60000 }, (res) => {
      let text = '';
      res.on('data', (d) => { text += d; });
      res.on('end', () => {
        if (!wait) { resolve({ headers: res.headers, result: null }); return; }
        let payload = null;
        for (const line of text.split(/\r?\n/)) { if (!line.startsWith('data:')) continue; try { payload = JSON.parse(line.slice(5).trim()); } catch (e) { /* partial */ } }
        if (!payload && text.trim().length) { try { payload = JSON.parse(text); } catch (e) { /* raw */ } }
        resolve({ sessionId: res.headers['mcp-session-id'], result: payload, raw: text });
      });
    });
    req.on('timeout', () => req.destroy(new Error('timeout')));
    req.on('error', reject);
    req.write(body); req.end();
  });
}
(async () => {
  const init = await rpc('initialize', { protocolVersion: '2024-11-05', capabilities: {}, clientInfo: { name: 'rezonance-cli', version: '1' } }, null, true);
  await rpc('notifications/initialized', {}, init.sessionId, false);
  const list = await rpc('tools/list', {}, init.sessionId, true);
  const tools = (list.result && list.result.result && list.result.result.tools) || [];
  const want = process.argv[2];
  for (const t of tools) {
    if (want && !t.name.toLowerCase().includes(want.toLowerCase())) continue;
    console.log(t.name + ' :: ' + String(t.description || '').split('\n')[0].slice(0, 120));
    if (want && t.inputSchema) console.log('   ' + JSON.stringify(t.inputSchema).slice(0, 1500));
  }
  console.log('всего инструментов: ' + tools.length);
})().catch((e) => { console.error('FAILED: ' + e.message); process.exit(1); });
