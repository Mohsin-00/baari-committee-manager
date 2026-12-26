// The finished site in one folder, for a server without Docker: `npm run build`. The README says how to start it.
import { execSync } from 'node:child_process';
import { cp, rm } from 'node:fs/promises';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const pages = path.join(root, 'dist', 'wwwroot');
const run = (command, folder) => execSync(command, { cwd: path.join(root, folder), stdio: 'inherit' });

run('npm run build', 'frontend');
run('dotnet publish src/Baari.Api -c Release -o ../dist --nologo -v q', 'backend');
// Only the pages are cleared. Someone may keep uploaded proofs next to them.
await rm(pages, { recursive: true, force: true });
await cp(path.join(root, 'frontend', 'dist'), pages, { recursive: true });
console.log('The site is in the dist folder.');
