import { execFileSync, spawn } from 'node:child_process';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const apiDir = path.resolve(__dirname, '../../../backend/EMS.API');
const apiProject = path.join(apiDir, 'EMS.API.csproj');
const apiDll = path.join(apiDir, 'bin', 'Debug', 'net10.0', 'EMS.API.dll');
const tempDbPath = path.join(os.tmpdir(), `workforcehub-e2e-${process.pid}-${Date.now()}.db`);

const env = {
  ...process.env,
  DOTNET_CLI_TELEMETRY_OPTOUT: '1',
  ASPNETCORE_ENVIRONMENT: 'Development',
  ASPNETCORE_URLS: 'http://localhost:5299',
  ConnectionStrings__DefaultConnection: `Data Source=${tempDbPath}`,
  'Cors__AllowedOrigins__0': 'http://localhost:4201',
  RateLimiting__AuthPermitLimit: '100'
};

if (!fs.existsSync(apiDll)) {
  execFileSync('dotnet', ['build', '--no-restore', apiProject], {
    cwd: apiDir,
    env,
    stdio: 'inherit'
  });
}

const child = spawn('dotnet', [apiDll], {
  cwd: apiDir,
  env,
  stdio: 'inherit'
});

function cleanup() {
  if (!child.killed) {
    child.kill();
  }
  for (const suffix of ['', '-shm', '-wal', '-journal']) {
    const candidate = `${tempDbPath}${suffix}`;
    if (fs.existsSync(candidate)) {
      try {
        fs.unlinkSync(candidate);
      } catch {
        // Ignore transient SQLite file lock on shutdown
      }
    }
  }
}

process.on('SIGINT', () => {
  cleanup();
  process.exit(0);
});

process.on('SIGTERM', () => {
  cleanup();
  process.exit(0);
});

child.on('exit', (code) => {
  cleanup();
  process.exit(code ?? 0);
});
