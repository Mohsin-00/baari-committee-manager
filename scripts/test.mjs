// Every check, side by side: `npm test`. Only what fails shows its output.
import { spawn } from 'node:child_process';
import path from 'node:path';
import { databasePort, root, startDatabase } from './database.mjs';

const env = { BAARI_TEST_DB: `Host=127.0.0.1;Port=${databasePort};Username=baari;Password=baari`, ...process.env };

function check(name, command, folder) {
  const started = performance.now();
  return new Promise((resolve) => {
    const child = spawn(command, { shell: true, cwd: path.join(root, folder), env });
    let output = '';
    child.stdout.on('data', (chunk) => { output += chunk; });
    child.stderr.on('data', (chunk) => { output += chunk; });
    child.once('close', (code) => {
      console.log(`${code === 0 ? '✓' : '✗'} ${name} (${((performance.now() - started) / 1000).toFixed(1)} s)`);
      if (code !== 0) console.log(`\n${output.trim()}\n`);
      resolve(code === 0);
    });
  });
}

async function server() {
  // In Release, so it doesn't get in the way of a running `npm run dev`.
  const [stop, built] = await Promise.all([startDatabase(), check('API: builds without warnings', 'dotnet build Baari.slnx -c Release --nologo -v q', 'backend')]);
  const tests = (project) => `dotnet tests/${project}/bin/Release/net10.0/${project}.dll`;
  const passed = built && await all([
    check('API: rules of a committee', tests('Baari.Domain.Tests'), 'backend'),
    check('API: whole requests on a real PostgreSQL', tests('Baari.Api.Tests'), 'backend'),
  ]);
  await stop();
  return passed;
}

const all = async (checks) => (await Promise.all(checks)).every(Boolean);

const passed = await all([
  check('Web: types and code style', 'npm run check', 'frontend'),
  check('Web: tests', 'npm test', 'frontend'),
  server(),
]);
console.log(passed ? '\nEverything passes.' : '\nSomething failed. Its output is above.');
process.exitCode = passed ? 0 : 1;
