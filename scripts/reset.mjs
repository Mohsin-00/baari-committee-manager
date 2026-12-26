// Empties the local database, so the next start fills it with fresh demo data: `npm run reset`.
// Only the local development database on this computer is touched.
import { rm } from 'node:fs/promises';
import path from 'node:path';
import pg from 'pg';
import { databasePort, root, startDatabase } from './database.mjs';

const stop = await startDatabase();
const client = new pg.Client({ host: '127.0.0.1', port: databasePort, user: 'baari', password: 'baari', database: 'postgres' });
await client.connect();
await client.query('DROP DATABASE IF EXISTS baari WITH (FORCE)');
await client.query('CREATE DATABASE baari');
await client.end();
await stop();
await rm(path.join(root, '.data', 'files'), { recursive: true, force: true });
console.log('The local database is empty. Start `npm run dev` again to fill it with demo data.');
