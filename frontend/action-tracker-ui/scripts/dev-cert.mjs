// KUmmand Center — the HTTPS certificate of the development server (https://localhost:4200).
//
// `ng serve` serves over HTTPS (angular.json → serve → development: ssl, sslCert, sslKey) with the ASP.NET Core
// development certificate this machine already trusts — the one the API on https://localhost:7135 uses. This script
// exports that certificate to .ssl/localhost.pem and .ssl/localhost.key, which the serve target reads. It runs before
// every `npm start` (the `prestart` script) and on its own as `npm run dev-cert`; it writes the files only when they
// are missing or no longer match a trusted certificate (after `dotnet dev-certs https --clean` / `--trust`).
//
// The .ssl folder holds a private key: it is git-ignored and must never be committed or copied elsewhere.
import { execFileSync } from 'node:child_process';
import { X509Certificate } from 'node:crypto';
import { existsSync, mkdirSync, readFileSync, rmSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const root = join(dirname(fileURLToPath(import.meta.url)), '..');
const dir = join(root, '.ssl');
const pem = join(dir, 'localhost.pem');
const key = join(dir, 'localhost.key');

/** Runs `dotnet dev-certs https …` and returns what it printed (also when it exits with an error). */
function devCerts(...args) {
  try {
    return execFileSync('dotnet', ['dev-certs', 'https', ...args], {
      encoding: 'utf8',
      stdio: ['ignore', 'pipe', 'pipe'],
    });
  } catch (error) {
    return `${error.stdout ?? ''}${error.stderr ?? ''}`;
  }
}

/** The SHA-1 thumbprint of the exported certificate, or null when the files are missing or unreadable. */
function exportedThumbprint() {
  if (!existsSync(pem) || !existsSync(key)) return null;
  try {
    return new X509Certificate(readFileSync(pem)).fingerprint.replace(/:/g, '').toUpperCase();
  } catch {
    return null;
  }
}

const trusted = new Set(
  [...devCerts('--check', '--trust').matchAll(/A trusted certificate was found:\s*([0-9A-Fa-f]{40})/g)].map((m) =>
    m[1].toUpperCase(),
  ),
);
if (trusted.size === 0) {
  console.error(
    'No trusted ASP.NET Core development certificate on this machine, so the development server cannot serve HTTPS.\n' +
      'Run once:  dotnet dev-certs https --trust   (needs the .NET SDK), then start again.',
  );
  process.exit(1);
}

if (!trusted.has(exportedThumbprint())) {
  mkdirSync(dir, { recursive: true });
  rmSync(pem, { force: true });
  rmSync(key, { force: true });
  devCerts('--export-path', pem, '--format', 'Pem', '--no-password');
  if (!trusted.has(exportedThumbprint())) {
    console.error('Exporting the ASP.NET Core development certificate to .ssl failed.');
    process.exit(1);
  }
  console.log('HTTPS certificate for https://localhost:4200 written to .ssl (git-ignored).');
}
