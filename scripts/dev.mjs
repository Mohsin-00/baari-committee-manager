// Everything for working on Baari: the database, the API with demo data and the web app. Run it with `npm run dev`.
import { spawn } from 'node:child_process';
import path from 'node:path';
import { databasePort, root, startDatabase } from './database.mjs';

const api = 'http://localhost:5080';
const apiFolder = path.join(root, 'backend', 'src', 'Baari.Api');
const running = [];
let stopping = false;

/** Starts a program that shares this terminal. */
function start(command, args, cwd, env = {}) {
  const child = spawn(command, args, { cwd, stdio: 'inherit', env: { ...env, ...process.env } });
  child.once('error', (error) => { if (error.code === 'ENOENT') console.error(`"${command}" isn't installed. The README lists what you need.`); });
  return child;
}

/** Starts a program that has to keep running. If it stops, there is no point in keeping the others. */
function keep(...what) {
  const child = start(...what);
  running.push(child);
  child.once('close', () => { process.exitCode = 1; void stop(); });
}

async function stop() {
  if (stopping) return;
  stopping = true;
  running.forEach((child) => child.kill());
  await stopDatabase();
}

const answers = async (address) => {
  try { return (await fetch(address)).ok; } catch { return false; }
};

// Built first and then started directly, so stopping it stops the API itself and not just the tool around it.
console.log('Building the API…');
const built = await new Promise((resolve) => { start('dotnet', ['build', '--nologo', '-v', 'q', '-clp:NoSummary'], apiFolder).once('close', resolve); });
if (built !== 0) process.exit(1);

const stopDatabase = await startDatabase();
process.once('exit', () => { running.forEach((child) => child.kill()); });
keep('dotnet', [path.join('bin', 'Debug', 'net10.0', 'Baari.Api.dll')], apiFolder, {
  ASPNETCORE_ENVIRONMENT: 'Development',
  ASPNETCORE_URLS: api,
  ConnectionStrings__Db: `Host=127.0.0.1;Port=${databasePort};Database=baari;Username=baari;Password=baari`,
  Storage__Path: path.join(root, '.data', 'files'),
  Seed__Demo: 'true',
});
while (!stopping && !(await answers(`${api}/healthz`))) await new Promise((resolve) => { setTimeout(resolve, 200); });

// On 127.0.0.1 both that address and localhost work. A browser keeps them apart, so you can be two people at once.
if (!stopping) {
  console.log('\nOpen http://localhost:5173. To be a second person at the same time, open http://127.0.0.1:5173 as well.\nPress Ctrl+C to stop.');
  keep(process.execPath, [path.join('node_modules', 'vite', 'bin', 'vite.js'), '--clearScreen', 'false', '--host', '127.0.0.1'], path.join(root, 'frontend'));
}
