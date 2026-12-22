'use strict';
const http = require('node:http');
const crypto = require('node:crypto');

const USERNAME = /^[a-zA-Z0-9_]{1,16}$/;
const UUID = /^[a-f0-9]{32}$/;
const TOKEN = /^[a-f0-9]{64}$/;
const CODE = /^[a-zA-Z0-9_-]{32,128}$/;
const hash = value => crypto.createHash('sha256').update(value, 'utf8').digest('hex');
const equal = (a, b) => crypto.timingSafeEqual(Buffer.from(hash(a), 'hex'), Buffer.from(hash(b), 'hex'));
const valid = (value, pattern) => typeof value === 'string' && pattern.test(value);

function configuration(env) {
  const { UNC_BADGE_CODE: unc, ADMIN_BADGE_CODE: admin, MIGRATION_SECRET: migration } = env;
  if (!valid(unc, CODE) || !valid(admin, CODE) || equal(unc, admin))
    throw new Error('Badge codes must be different and match the required format');
  if (migration !== undefined && (typeof migration !== 'string' || migration.length < 32 || migration.length > 512 || /[^\x21-\x7e]/.test(migration)))
    throw new Error('Migration secret must contain 32–512 non-space ASCII characters');
  return { unc, admin, migration: migration && !equal(migration, unc) && !equal(migration, admin) ? migration : undefined };
}

function send(res, status, data) {
  if (res.destroyed || res.writableEnded) return;
  res.writeHead(status, { 'Content-Type': 'application/json; charset=utf-8', 'Cache-Control': 'no-store' });
  res.end(JSON.stringify(data));
}

function readJson(req) {
  return new Promise((resolve, reject) => {
    let length = 0;
    const chunks = [];
    req.on('data', chunk => {
      length += chunk.length;
      if (length <= 4096) chunks.push(chunk);
      else {
        req.oversized = true;
        chunks.length = 0;
        resolve(null);
      }
    });
    req.on('error', reject);
    req.on('end', () => {
      if (length > 4096) return resolve(null);
      try {
        const result = JSON.parse(Buffer.concat(chunks).toString('utf8'));
        resolve(result && typeof result === 'object' && !Array.isArray(result) ? result : null);
      } catch { resolve(null); }
    });
  });
}

function createServer({ db, config, fetchImpl = globalThis.fetch, logger = console }) {
  const postPaths = new Set(['/challenge', '/verify', '/heartbeat', '/status', '/end', '/redeem',
    '/friends/list', '/friends/request', '/friends/accept', '/friends/reject', '/friends/remove',
    '/friends/favorite', '/chat/send', '/chat/poll', '/chat/unread', '/chat/read',
    '/groups/create', '/groups/list', '/groups/chat/send', '/groups/chat/poll', '/groups/chat/read',
    '/party/create', '/party/join', '/achievements', '/migration/import']);
  const server = http.createServer(async (req, res) => {
    try {
      const path = new URL(req.url, 'http://localhost').pathname;
      if (req.method === 'GET' && path === '/') return send(res, 200, { service: 'ZERO CLIENT Presence', status: 'running' });
      if (req.method !== 'POST' || !postPaths.has(path) || (path === '/migration/import' && !config.migration))
        return send(res, 404, { error: 'Not found' });
      if (path === '/migration/import') {
        const auth = req.headers.authorization;
        if (typeof auth !== 'string' || !auth.startsWith('Bearer ') || !equal(auth.slice(7), config.migration))
          return send(res, 401, { error: 'Unauthorized' });
      }
      const data = await readJson(req);
      if (!data) {
        if (req.oversized) res.setHeader('Connection', 'close');
        return send(res, 400, { error: 'Invalid JSON' });
      }
      if (path === '/migration/import') {
        if (!Array.isArray(data.records) || data.records.length > 32 ||
            data.records.some(a => !a || typeof a !== 'object' || Array.isArray(a) ||
              !valid(a.uuid, UUID) || typeof a.unc !== 'boolean' || typeof a.admin !== 'boolean' ||
              Object.keys(a).some(k => !['uuid', 'unc', 'admin'].includes(k))) ||
            new Set(data.records.map(a => a.uuid)).size !== data.records.length)
          return send(res, 400, { error: 'Invalid import batch' });
        if (data.records.length) await db.importAccounts(data.records);
        return send(res, 200, { imported: data.records.length });
      }
      if (path === '/challenge') {
        if (!valid(data.username, USERNAME)) return send(res, 400, { error: 'Invalid username' });
        const ticket = crypto.randomBytes(32).toString('hex');
        const serverId = crypto.randomBytes(20).toString('hex');
        await db.challenge(hash(ticket), data.username, serverId);
        return send(res, 200, { ticket, serverId, expiresInSeconds: 60 });
      }
      if (path === '/verify') {
        if (!valid(data.ticket, TOKEN)) return send(res, 400, { error: 'Invalid ticket' });
        const challenge = await db.consumeChallenge(hash(data.ticket));
        if (!challenge) return send(res, 401, { error: 'Challenge expired or already used' });
        const url = new URL('https://sessionserver.mojang.com/session/minecraft/hasJoined');
        url.searchParams.set('username', challenge.username);
        url.searchParams.set('serverId', challenge.server_id);
        let response, profile;
        try {
          response = await fetchImpl(url, { signal: AbortSignal.timeout(10000), redirect: 'error' });
          if (response.status === 204) return send(res, 401, { error: 'Minecraft account verification failed; start a new challenge' });
          if (!response.ok) return send(res, 503, { error: 'Minecraft session server unavailable; start a new challenge' });
          profile = await response.json();
        } catch {
          return send(res, 503, { error: 'Minecraft session server unavailable; start a new challenge' });
        }
        if (!profile || !valid(profile.id, UUID) || typeof profile.name !== 'string' ||
            profile.name.toLowerCase() !== challenge.username.toLowerCase())
          return send(res, 502, { error: 'Invalid Minecraft session response' });
        const token = crypto.randomBytes(32).toString('hex');
        await db.createSession(profile.id, hash(token), profile.name);
        return send(res, 200, { uuid: profile.id, token, expiresInSeconds: 120 });
      }
      if (!valid(data.uuid, UUID) || !valid(data.token, TOKEN))
        return send(res, 401, { error: 'Invalid credentials' });
      const tokenHash = hash(data.token);
      if (path === '/heartbeat' || path === '/end') {
        let server;
        let joinAddress;
        if (path === '/heartbeat') {
          if (data.server !== undefined && data.server !== null &&
              (typeof data.server !== 'string' ||
              data.server.length > 70 || data.server !== data.server.trim() ||
              /[\u0000-\u001f\u007f]/.test(data.server)))
            return send(res, 400, { error: 'Invalid server name' });
          if (data.joinAddress !== undefined && data.joinAddress !== null &&
              (typeof data.joinAddress !== 'string' ||
              data.joinAddress.length > 70 || data.joinAddress !== data.joinAddress.trim() ||
              /[\u0000-\u001f\u007f]/.test(data.joinAddress)))
            return send(res, 400, { error: 'Invalid join address' });
          server = data.server || null;
          joinAddress = data.joinAddress === undefined ? undefined : data.joinAddress || null;
        }
        const success = path === '/heartbeat'
          ? await db.heartbeat(data.uuid, tokenHash, server, joinAddress)
          : await db.end(data.uuid, tokenHash);
        if (!success) return send(res, 401, { error: 'Session expired or invalid' });
        return send(res, 200, path === '/heartbeat' ? { expiresInSeconds: 120 } : { ended: true });
      }
      if (!await db.authenticated(data.uuid, tokenHash))
        return send(res, 401, { error: 'Session expired or invalid' });
      if (path === '/redeem') {
        if (!valid(data.code, CODE)) return send(res, 400, { error: 'Invalid code format' });
        const isUnc = equal(data.code, config.unc);
        const isAdmin = equal(data.code, config.admin);
        const result = await db.redeem(data.uuid, isUnc ? 'unc' : isAdmin ? 'admin' : null);
        if (result === 'limited') return send(res, 429, { error: 'Too many attempts' });
        if (result === 'invalid') return send(res, 403, { error: 'Invalid code' });
        return send(res, 200, { badge: result });
      }
      if (path === '/friends/list') {
        return send(res, 200, await db.friends(data.uuid));
      }
      if (path === '/friends/request') {
        if (!valid(data.username, USERNAME)) return send(res, 400, { error: 'Invalid username' });
        const result = await db.friendRequest(data.uuid, data.username);
        if (result === 'missing') return send(res, 404, { error: 'Player not found' });
        if (result === 'self') return send(res, 400, { error: 'Cannot add yourself' });
        return send(res, 200, { state: result });
      }
      if (path === '/friends/accept' || path === '/friends/reject') {
        if (!valid(data.requester, UUID)) return send(res, 400, { error: 'Invalid requester UUID' });
        const result = path === '/friends/accept'
          ? await db.acceptFriend(data.uuid, data.requester)
          : await db.rejectFriend(data.uuid, data.requester);
        if (result === 'missing') return send(res, 404, { error: 'Friend request not found' });
        return send(res, 200, { state: result });
      }
      if (path === '/friends/remove') {
        if (!valid(data.friend, UUID)) return send(res, 400, { error: 'Invalid friend UUID' });
        const result = await db.removeFriend(data.uuid, data.friend);
        if (result === 'missing') return send(res, 404, { error: 'Friend not found' });
        return send(res, 200, { state: result });
      }
      if (path === '/friends/favorite') {
        if (!valid(data.friend, UUID) || typeof data.favorite !== 'boolean')
          return send(res, 400, { error: 'Invalid friend preference' });
        const result = await db.setFriendFavorite(data.uuid, data.friend, data.favorite);
        if (result === 'not-friend') return send(res, 403, { error: 'Player is not a friend' });
        return send(res, 200, { state: result });
      }
      if (path === '/chat/send') {
        if (!valid(data.recipient, UUID) || typeof data.text !== 'string' ||
            data.text.length < 1 || data.text.length > 500 ||
            data.text.includes('\0') || data.text !== data.text.trim())
          return send(res, 400, { error: 'Invalid chat message' });
        const result = await db.sendChat(data.uuid, data.recipient, data.text);
        if (result === 'not-friend') return send(res, 403, { error: 'Recipient is not a friend' });
        return send(res, 200, { id: String(result) });
      }
      if (path === '/chat/unread')
        return send(res, 200, { unread: await db.unreadChat(data.uuid) });
      if (path === '/chat/read') {
        if (!valid(data.friend, UUID)) return send(res, 400, { error: 'Invalid friend UUID' });
        const result = await db.markChatRead(data.uuid, data.friend);
        if (result === 'not-friend') return send(res, 403, { error: 'Player is not a friend' });
        return send(res, 200, { state: result });
      }
      if (path === '/chat/poll') {
        if (!Number.isSafeInteger(data.since) || data.since < 0)
          return send(res, 400, { error: 'Invalid message cursor' });
        return send(res, 200, { messages: await db.pollChat(data.uuid, data.since) });
      }
      if (path === '/groups/create') {
        if (typeof data.name !== 'string' || data.name !== data.name.trim() ||
            data.name.length < 1 || data.name.length > 32 || /[\u0000-\u001f\u007f]/.test(data.name) ||
            !Array.isArray(data.members) || data.members.length < 1 || data.members.length > 8 ||
            data.members.some(id => !valid(id, UUID) || id === data.uuid) ||
            new Set(data.members).size !== data.members.length)
          return send(res, 400, { error: 'Invalid group details' });
        const id = crypto.randomBytes(16).toString('hex');
        const result = await db.createGroup(data.uuid, id, data.name, data.members);
        if (result === 'not-friend') return send(res, 403, { error: 'All group members must be friends' });
        return send(res, 200, { id, name: data.name });
      }
      if (path === '/groups/list')
        return send(res, 200, { groups: await db.groups(data.uuid) });
      if (path === '/groups/chat/send') {
        if (!valid(data.group, UUID) || typeof data.text !== 'string' ||
            data.text.length < 1 || data.text.length > 500 ||
            data.text.includes('\0') || data.text !== data.text.trim())
          return send(res, 400, { error: 'Invalid group chat message' });
        const result = await db.sendGroupChat(data.uuid, data.group, data.text);
        if (result === 'not-member') return send(res, 403, { error: 'Not a group member' });
        return send(res, 200, { id: String(result) });
      }
      if (path === '/groups/chat/poll') {
        if (!Number.isSafeInteger(data.since) || data.since < 0)
          return send(res, 400, { error: 'Invalid group message cursor' });
        return send(res, 200, { messages: await db.pollGroupChat(data.uuid, data.since) });
      }
      if (path === '/groups/chat/read') {
        if (!valid(data.group, UUID)) return send(res, 400, { error: 'Invalid group ID' });
        const result = await db.markGroupRead(data.uuid, data.group);
        if (result === 'not-member') return send(res, 403, { error: 'Not a group member' });
        return send(res, 200, { state: result });
      }
      if (path === '/party/create') {
        if (!valid(data.group, UUID)) return send(res, 400, { error: 'Invalid group ID' });
        const result = await db.createParty(data.uuid, data.group);
        if (result === 'not-member') return send(res, 403, { error: 'Not a group member' });
        if (result === 'no-server') return send(res, 409, { error: 'Join a multiplayer server before creating a party' });
        return send(res, 200, { state: result });
      }
      if (path === '/party/join') {
        if (!valid(data.group, UUID)) return send(res, 400, { error: 'Invalid group ID' });
        const party = await db.joinParty(data.uuid, data.group);
        if (!party) return send(res, 404, { error: 'Party is unavailable or not shared with this account' });
        return send(res, 200, { joinAddress: party.join_address, owner: party.username });
      }
      if (path === '/achievements')
        return send(res, 200, { metrics: await db.achievements(data.uuid) });
      if (!Array.isArray(data.players) || data.players.length > 64 || data.players.some(id => !valid(id, UUID)))
        return send(res, 400, { error: 'Invalid player UUIDs' });
      const rows = await db.status(data.players);
      const byId = new Map(rows.map(row => [row.uuid, row]));
      const registered = data.players.filter(id => byId.has(id));
      const online = data.players.filter(id => byId.get(id)?.online);
      const special = {};
      for (const id of registered) {
        const row = byId.get(id);
        if (row.unc || row.admin) special[id] = { unc: row.unc, admin: row.admin };
      }
      return send(res, 200, { online, registered, special });
    } catch {
      logger.error('Request failed due to an internal or database error');
      return send(res, 500, { error: 'Internal service error' });
    }
  });
  server.requestTimeout = 15000;
  server.headersTimeout = 10000;
  return server;
}

module.exports = { createServer, configuration, hash };
