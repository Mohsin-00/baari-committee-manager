// A real PostgreSQL for development and tests, installed by npm, so Docker isn't needed to work on the app.
// Run it alone with `npm run db`. Its files live in .data/postgres.
import { existsSync } from 'node:fs';
import net from 'node:net';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import EmbeddedPostgres from 'embedded-postgres';

export const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
export const databasePort = Number(process.env.BAARI_DB_PORT ?? 5433);

const isListening = (port) => new Promise((resolve) => {
  const socket = net.connect({ port, host: '127.0.0.1' });
  socket.once('connect', () => { socket.destroy(); resolve(true); });
  socket.once('error', () => resolve(false));
});

/** Starts the database, or uses the one already running. Resolves to a function that stops it. */
export async function startDatabase() {
  if (await isListening(databasePort)) return async () => {};

  const folder = path.join(root, '.data', 'postgres');
  const postgres = new EmbeddedPostgres({
    databaseDir: folder,
    user: 'baari',
    password: 'baari',
    port: databasePort,
    persistent: true,
    // Lets it link its own libraries on Mac and Linux, so no install script has to be allowed.
    autoRehydrateSymlinks: true,
    // Without this, Windows picks a legacy encoding that can't hold Urdu.
    initdbFlags: ['--encoding=UTF8', '--locale=C'],
    postgresFlags: ['-c', 'listen_addresses=localhost', '-c', 'max_connections=200'],
    onLog: () => {},
    onError: (message) => { if (/FATAL|PANIC/.test(String(message))) console.error(String(message).trim()); },
  });
  if (!existsSync(path.join(folder, 'PG_VERSION'))) await postgres.initialise();
  await postgres.start();
  await postgres.createDatabase('baari').catch(() => {}); // It exists after the first run.
  return () => postgres.stop();
}

if (process.argv[1] === fileURLToPath(import.meta.url)) {
  await startDatabase();
  console.log(`PostgreSQL is ready on localhost:${databasePort}. Press Ctrl+C to stop.`);
  setInterval(() => {}, 1 << 30);
}
