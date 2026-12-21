'use strict';
const { createServer, configuration } = require('./app');
const { Database } = require('./db');

async function main() {
  let config;
  try { config = configuration(process.env); }
  catch { throw new StartupError('Invalid badge code or migration secret configuration'); }
  if (!process.env.DATABASE_URL) throw new StartupError('DATABASE_URL is required');
  let databaseUrl;
  try { databaseUrl = new URL(process.env.DATABASE_URL); }
  catch { throw new StartupError('Invalid DATABASE_URL'); }
  if (!['postgres:', 'postgresql:'].includes(databaseUrl.protocol) ||
      [...databaseUrl.searchParams.keys()].some(key => /^ssl/i.test(key)))
    throw new StartupError('Invalid DATABASE_URL or unsupported SSL parameters');
  const port = Number(process.env.PORT || 3000);
  if (!Number.isInteger(port) || port < 1 || port > 65535) throw new StartupError('Invalid PORT');
  let Pool;
  try { ({ Pool } = require('pg')); }
  catch { throw new StartupError('PostgreSQL dependency pg is unavailable'); }
  const ssl = { rejectUnauthorized: true };
  if (process.env.DATABASE_CA_CERT) ssl.ca = process.env.DATABASE_CA_CERT.replace(/\\n/g, '\n');
  const pool = new Pool({ connectionString: process.env.DATABASE_URL, ssl });
  pool.on('error', () => console.error('Database connection error'));
  const db = new Database(pool);
  try { await db.init(); } catch (error) {
    try { await db.close(); } catch { /* Report only the sanitized initialization error. */ }
    const knownCodes = new Set([
      'UNABLE_TO_VERIFY_LEAF_SIGNATURE', 'SELF_SIGNED_CERT_IN_CHAIN',
      'CERT_HAS_EXPIRED', 'ERR_TLS_CERT_ALTNAME_INVALID',
      'ECONNREFUSED', 'ETIMEDOUT', 'ENOTFOUND', '28P01', '42501'
    ]);
    const code = knownCodes.has(error?.code) ? ` (${error.code})` : '';
    throw new StartupError(`Database initialization failed${code}`);
  }
  const server = createServer({ db, config });
  server.on('error', () => { console.error('HTTP server error'); void shutdown(1); });
  const timer = setInterval(() => {
    db.cleanup().catch(() => console.error('Database cleanup failed'));
  }, 60000);
  timer.unref();
  let closing = false;
  async function shutdown(code) {
    if (closing) return;
    closing = true;
    clearInterval(timer);
    const deadline = setTimeout(() => { server.closeAllConnections(); }, 10000);
    deadline.unref();
    await new Promise(resolve => server.close(resolve));
    clearTimeout(deadline);
    try { await db.close(); } catch { console.error('Database shutdown failed'); code = 1; }
    process.exitCode = code;
  }
  process.once('SIGINT', () => { void shutdown(0); });
  process.once('SIGTERM', () => { void shutdown(0); });
  server.listen(port, '0.0.0.0', () => console.log('Badge service listening'));
}

class StartupError extends Error {}
main().catch(error => {
  console.error(error instanceof StartupError ? `Startup failed: ${error.message}` : 'Startup failed');
  process.exitCode = 1;
});
