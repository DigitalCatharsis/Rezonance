const { execFileSync } = require('child_process');
const fs = require('fs');
const path = require('path');
// Waits until the editor finishes recompiling, then prints READY. Everything it touches sits next to it,
// so the probes travel with the project instead of assuming a working folder.
const code = path.join(__dirname, 'mcp_status.cs');
const argsFile = path.join(__dirname, 'args_status.json');
fs.writeFileSync(argsFile, JSON.stringify({ action: 'execute', codeFile: code.replace(/\\/g, '/') }));
let last = '';
for (let i = 0; i < 40; i++) {
  try {
    const out = execFileSync('node', [path.join(__dirname, 'unity_mcp.cjs'), 'execute_code', '@' + argsFile, '30'],
      { cwd: __dirname, encoding: 'utf8' });
    const m = /compiling=(\w+), playing=(\w+), update=(\w+)/.exec(out);
    last = m ? m[0] : 'unknown';
    if (m && m[1] === 'False') { console.log('READY ' + last); process.exit(0); }
  } catch (e) { last = 'err ' + String(e.message).split('\n')[0]; }
  execFileSync('sleep', ['4']);
}
console.log('TIMEOUT ' + last);
