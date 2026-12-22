'use strict';
const test = require('node:test');
const assert = require('node:assert/strict');
const { createServer, configuration, hash } = require('./app');
const { Database } = require('./db');

const uuid = '0123456789abcdef0123456789abcdef';
const other = 'fedcba9876543210fedcba9876543210';
const unc = 'u'.repeat(32);
const admin = 'a'.repeat(32);
const secret = 's'.repeat(40);

class FakeDb {
  constructor() {
    this.challenges = new Map(); this.accounts = new Map(); this.sessions = new Map();
    this.attempts = new Map(); this.importCalls = 0;
  }
  async challenge(ticket, username, server_id) { this.challenges.set(ticket, { username, server_id }); }
  async consumeChallenge(ticket) { const result = this.challenges.get(ticket); this.challenges.delete(ticket); return result; }
  async createSession(id, token, username) {
    if (!this.accounts.has(id)) this.accounts.set(id, {
      uuid: id, username, unc: false, admin: false, friendsAdded: 0, messagesSent: 0,
      groupsCreated: 0, partiesCreated: 0, playtimeSeconds: 0
    });
    else this.accounts.get(id).username = username;
    this.sessions.set(id + token, { joinAddress: null });
  }
  async authenticated(id, token) { return this.sessions.has(id + token); }
  async heartbeat(id, token, server, joinAddress) {
    if (!await this.authenticated(id, token)) return false;
    this.accounts.get(id).server = server;
    if (joinAddress !== undefined) this.sessions.get(id + token).joinAddress = joinAddress;
    return true;
  }
  async end(id, token) { return this.sessions.delete(id + token); }
  async status(ids) {
    return [...this.accounts.values()].filter(a => ids.includes(a.uuid)).map(a => ({
      ...a, online: [...this.sessions.keys()].some(key => key.startsWith(a.uuid))
    }));
  }
  async redeem(id, badge) {
    const count = this.attempts.get(id) || 0;
    if (count >= 5) return 'limited';
    this.attempts.set(id, count + 1);
    if (!badge) return 'invalid';
    this.accounts.get(id)[badge] = true;
    return badge;
  }
  async importAccounts(records) {
    this.importCalls++;
    for (const record of records) {
      const current = this.accounts.get(record.uuid) || { uuid: record.uuid, unc: false, admin: false };
      current.unc ||= record.unc; current.admin ||= record.admin;
      this.accounts.set(record.uuid, current);
    }
  }
    async friendRequest(id, username) {
      const target = [...this.accounts.values()].find(a => a.username?.toLowerCase() === username.toLowerCase());
      if (!target) return 'missing';
      if (target.uuid === id) return 'self';
      if (this.friendships?.has(id + target.uuid) || this.friendships?.has(target.uuid + id)) return 'friends';
      this.requests ||= new Map();
      this.requests.set(id + target.uuid, true);
      return 'requested';
    }
    async friends(id) {
      const friends = [];
      for (const pair of this.friendships || []) {
        const [a, b] = pair.split(':');
        const friend = a === id ? b : b === id ? a : null;
        if (friend) {
          const activeSessions = [...this.sessions.entries()].filter(([key]) => key.startsWith(friend));
          const online = activeSessions.length > 0;
          const account = this.accounts.get(friend);
          const joinAddress = activeSessions.find(([, session]) => session.joinAddress)?.[1].joinAddress ?? null;
          friends.push({
            ...account, join_address: joinAddress, online,
            favorite: this.favorites?.get(id + ':' + friend) || false
          });
        }
      }
      const requests = [...(this.requests || [])].filter(([key]) => key.endsWith(id))
        .map(([key]) => ({ ...this.accounts.get(key.slice(0, -id.length)) }));
      return { friends, requests };
    }
    async acceptFriend(id, requester) {
      if (!this.requests?.delete(requester + id)) return 'missing';
      this.friendships ||= new Set();
      const pair = [id, requester].sort().join(':');
      if (!this.friendships.has(pair)) {
        this.friendships.add(pair);
        for (const accountId of [id, requester]) {
          const account = this.accounts.get(accountId);
          if (account) account.friendsAdded = (account.friendsAdded || 0) + 1;
        }
      }
      return 'accepted';
    }
    async rejectFriend(id, requester) {
      return this.requests?.delete(requester + id) ? 'rejected' : 'missing';
    }
    async removeFriend(id, friend) {
      const removed = this.friendships?.delete([id, friend].sort().join(':'));
      this.favorites?.delete(id + ':' + friend);
      this.favorites?.delete(friend + ':' + id);
      return removed ? 'removed' : 'missing';
    }
    async setFriendFavorite(id, friend, favorite) {
      if (!this.friendships?.has([id, friend].sort().join(':'))) return 'not-friend';
      this.favorites ||= new Map();
      this.favorites.set(id + ':' + friend, favorite);
      return 'updated';
    }
    async sendChat(id, recipient, text) {
      if (!this.friendships?.has([id, recipient].sort().join(':'))) return 'not-friend';
      this.messages ||= [];
      this.messages.push({ id: String(this.messages.length + 1), sender: id, recipient, text });
      const account = this.accounts.get(id);
      account.messagesSent = (account.messagesSent || 0) + 1;
      return String(this.messages.length);
    }
    async pollChat(id, since) {
      return (this.messages || []).filter(m =>
        Number(m.id) > since && (m.sender === id || m.recipient === id));
    }
    async unreadChat(id) {
      const counts = new Map();
      for (const message of this.messages || []) {
        const cursor = this.readCursors?.get(id + ':' + message.sender) || 0;
        if (message.recipient === id && Number(message.id) > cursor)
          counts.set(message.sender, (counts.get(message.sender) || 0) + 1);
      }
      return [...counts].map(([friend_uuid, unread]) => ({ friend_uuid, unread }));
    }
    async markChatRead(id, friend) {
      if (!this.friendships?.has([id, friend].sort().join(':'))) return 'not-friend';
      this.readCursors ||= new Map();
      const last = Math.max(0, ...(this.messages || [])
        .filter(message => message.recipient === id && message.sender === friend)
        .map(message => Number(message.id)));
      this.readCursors.set(id + ':' + friend, last);
      return 'read';
    }
    async createGroup(id, groupId, name, friendUuids) {
      if (friendUuids.some(friend => !this.friendships?.has([id, friend].sort().join(':'))))
        return 'not-friend';
      this.chatGroups ||= new Map();
      this.chatGroups.set(groupId, { id: groupId, name, owner_uuid: id, members: new Set([id, ...friendUuids]) });
      const account = this.accounts.get(id);
      account.groupsCreated = (account.groupsCreated || 0) + 1;
      return 'created';
    }
    async groups(id) {
      return [...(this.chatGroups || new Map()).values()].filter(group => group.members.has(id)).map(group => ({
        id: group.id, name: group.name, owner_uuid: group.owner_uuid,
        members: [...group.members],
        unread_count: (this.groupMessages || []).filter(message =>
          message.group_id === group.id && message.sender !== id &&
          Number(message.id) > (this.groupReadCursors?.get(group.id + ':' + id) || 0)).length
      }));
    }
    async sendGroupChat(id, groupId, text) {
      const group = this.chatGroups?.get(groupId);
      if (!group?.members.has(id)) return 'not-member';
      this.groupMessages ||= [];
      const idValue = String(this.groupMessages.length + 1);
      this.groupMessages.push({ id: idValue, group_id: groupId, sender: id, text });
      const account = this.accounts.get(id);
      account.messagesSent = (account.messagesSent || 0) + 1;
      return idValue;
    }
    async pollGroupChat(id, since) {
      return (this.groupMessages || []).filter(message =>
        Number(message.id) > since && this.chatGroups?.get(message.group_id)?.members.has(id));
    }
    async markGroupRead(id, groupId) {
      const group = this.chatGroups?.get(groupId);
      if (!group?.members.has(id)) return 'not-member';
      this.groupReadCursors ||= new Map();
      const last = Math.max(0, ...(this.groupMessages || [])
        .filter(message => message.group_id === groupId).map(message => Number(message.id)));
      this.groupReadCursors.set(groupId + ':' + id, last);
      return 'read';
    }
    async createParty(id, groupId) {
      const group = this.chatGroups?.get(groupId);
      if (!group?.members.has(id)) return 'not-member';
      const session = [...this.sessions.entries()].find(([key, value]) =>
        key.startsWith(id) && value.joinAddress);
      if (!session) return 'no-server';
      this.parties ||= new Map();
      this.parties.set(groupId, { owner: id, joinAddress: session[1].joinAddress });
      const account = this.accounts.get(id);
      account.partiesCreated = (account.partiesCreated || 0) + 1;
      return 'created';
    }
    async joinParty(id, groupId) {
      const group = this.chatGroups?.get(groupId);
      const party = this.parties?.get(groupId);
      if (!group?.members.has(id) || !party) return null;
      if (party.owner !== id && !this.friendships?.has([party.owner, id].sort().join(':'))) return null;
      const ownerOnline = [...this.sessions.entries()].some(([key, session]) =>
        key.startsWith(party.owner) && session.joinAddress === party.joinAddress);
      return ownerOnline
        ? { join_address: party.joinAddress, username: this.accounts.get(party.owner).username }
        : null;
    }
    async achievements(id) {
      const account = this.accounts.get(id);
      return {
        playtimeSeconds: account.playtimeSeconds || 0,
        friendsAdded: account.friendsAdded || 0,
        messagesSent: account.messagesSent || 0,
        groupsCreated: account.groupsCreated || 0,
        partiesCreated: account.partiesCreated || 0
      };
    }
  }

async function setup(t, options = {}) {
  const db = new FakeDb();
  const calls = [];
  const config = configuration({ UNC_BADGE_CODE: unc, ADMIN_BADGE_CODE: admin, ...options.env });
  const server = createServer({ db, config, logger: { error() {} }, fetchImpl: async (url, opts) => {
    calls.push({ url: String(url), opts });
    return options.response || { status: 200, ok: true, json: async () => ({ id: uuid, name: 'Test_User' }) };
  } });
  await new Promise(resolve => server.listen(0, '127.0.0.1', resolve));
  t.after(() => new Promise(resolve => { server.closeAllConnections(); server.close(resolve); }));
  const base = `http://127.0.0.1:${server.address().port}`;
  async function post(path, body, headers = {}) {
    const response = await fetch(base + path, { method: 'POST', headers: { 'content-type': 'application/json', ...headers }, body: typeof body === 'string' ? body : JSON.stringify(body) });
    return { status: response.status, body: await response.json() };
  }
  async function login() {
    const challenge = await post('/challenge', { username: 'Test_User' });
    const verify = await post('/verify', { ticket: challenge.body.ticket });
    return { challenge: challenge.body, verify };
  }
  return { db, calls, post, login, base };
}

test('challenge is single use under concurrency; sessions are independent', async t => {
  const { db, calls, post, login } = await setup(t);
  const first = await login();
  assert.equal(first.verify.status, 200);
  assert.match(first.challenge.serverId, /^[a-f0-9]{40}$/);
  assert.equal(db.challenges.has(first.challenge.ticket), false);
  assert.equal(db.sessions.has(uuid + first.verify.body.token), false);
  assert.equal(db.sessions.has(uuid + hash(first.verify.body.token)), true);
  assert.equal(calls.length, 1);
  assert.match(calls[0].url, /^https:\/\/sessionserver\.mojang\.com\/session\/minecraft\/hasJoined\?/);
  assert.equal(calls[0].opts.method, undefined);
  const next = await post('/challenge', { username: 'Test_User' });
  const results = await Promise.all(Array.from({ length: 8 }, () => post('/verify', { ticket: next.body.ticket })));
  assert.equal(results.filter(r => r.status === 200).length, 1);
  assert.equal(results.filter(r => r.status === 401).length, 7);
  const second = results.find(r => r.status === 200).body;
  const a = { uuid, token: first.verify.body.token };
  const b = { uuid, token: second.token };
  assert.equal((await post('/end', a)).status, 200);
  assert.equal((await post('/heartbeat', b)).status, 200);
  assert.equal((await post('/heartbeat', { ...b, joinAddress: ' server.example ' })).status, 400);
  assert.deepEqual((await post('/status', { ...b, players: [uuid, other] })).body,
    { online: [uuid], registered: [uuid], special: {} });
  assert.equal((await post('/heartbeat', a)).status, 401);
});

test('invalid upstream responses consume challenge and return safe errors', async t => {
  const { post, login } = await setup(t, { response: { status: 204, ok: true } });
  const { challenge, verify } = await login();
  assert.equal(verify.status, 401);
  assert.equal((await post('/verify', { ticket: challenge.ticket })).status, 401);
});

test('redeem rate is per UUID, limits concurrent attempts, and badges are additive', async t => {
  const { db, post, login } = await setup(t);
  const { verify } = await login();
  const auth = { uuid, token: verify.body.token };
  assert.equal((await post('/redeem', { ...auth, code: unc })).body.badge, 'unc');
  assert.equal((await post('/redeem', { ...auth, code: admin })).body.badge, 'admin');
  const results = await Promise.all(Array.from({ length: 10 }, () => post('/redeem', { ...auth, code: 'x'.repeat(32) })));
  assert.equal(results.filter(r => r.status === 403).length, 3);
  assert.equal(results.filter(r => r.status === 429).length, 7);
  assert.equal(db.attempts.get(uuid), 5);
  const status = await post('/status', { ...auth, players: [uuid] });
  assert.deepEqual(status.body.special, { [uuid]: { unc: true, admin: true } });
  assert.equal((await post('/redeem', { ...auth, code: 'bad' })).status, 400);
});

test('friends and private chat are authenticated and friendship-gated', async t => {
  const { db, post, login } = await setup(t);
  const { verify } = await login();
  const auth = { uuid, token: verify.body.token };
  db.accounts.set(other, { uuid: other, username: 'Other_User', unc: false, admin: false });
  const otherToken = '0'.repeat(64);
  await db.createSession(other, hash(otherToken), 'Other_User');
  assert.equal((await post('/friends/request', { ...auth, username: 'Other_User' })).status, 200);
  assert.equal((await post('/friends/accept', { uuid: other, token: otherToken, requester: uuid })).status, 200);
  await db.heartbeat(other, hash(otherToken), 'Private server', 'play.example.net:25565');
  const onlineFriends = await post('/friends/list', auth);
  assert.equal(onlineFriends.body.friends[0].online, true);
  assert.equal(onlineFriends.body.friends[0].join_address, 'play.example.net:25565');
  assert.equal((await post('/chat/send', { ...auth, recipient: other, text: 'Hallo' })).status, 200);
  assert.deepEqual((await post('/chat/poll', { uuid: other, token: otherToken, since: 0 })).body.messages,
    [{ id: '1', sender: uuid, recipient: other, text: 'Hallo' }]);
  await db.end(other, hash(otherToken));
  const offlineFriends = await post('/friends/list', auth);
  assert.equal(offlineFriends.body.friends[0].online, false);
  assert.equal(offlineFriends.body.friends[0].join_address, null);
  assert.equal((await post('/friends/remove', { ...auth, friend: other })).status, 200);
  assert.equal((await post('/chat/send', { ...auth, recipient: other, text: 'Nicht mehr' })).status, 403);
});

test('friend favorites and unread message cursors are authenticated', async t => {
  const { db, post, login } = await setup(t);
  const { verify } = await login();
  const auth = { uuid, token: verify.body.token };
  db.accounts.set(other, { uuid: other, username: 'Other_User', unc: false, admin: false });
  const otherToken = '0'.repeat(64);
  await db.createSession(other, hash(otherToken), 'Other_User');
  await post('/friends/request', { ...auth, username: 'Other_User' });
  await post('/friends/accept', { uuid: other, token: otherToken, requester: uuid });

  assert.equal((await post('/friends/favorite', { ...auth, friend: other, favorite: true })).status, 200);
  assert.equal((await post('/friends/list', auth)).body.friends[0].favorite, true);
  assert.equal((await post('/friends/favorite', { ...auth, friend: other, favorite: 'yes' })).status, 400);
  assert.equal((await post('/chat/send', { uuid: other, token: otherToken, recipient: uuid, text: 'Hey' })).status, 200);
  assert.deepEqual((await post('/chat/unread', auth)).body.unread,
    [{ friend_uuid: other, unread: 1 }]);
  assert.equal((await post('/chat/read', { ...auth, friend: other })).status, 200);
  assert.deepEqual((await post('/chat/unread', auth)).body.unread, []);
});

test('group chats and parties require group membership and an active shared server', async t => {
  const { db, post, login } = await setup(t);
  const { verify } = await login();
  const auth = { uuid, token: verify.body.token };
  const third = '11111111111111111111111111111111';
  const outsider = '22222222222222222222222222222222';
  for (const [id, username, token] of [
    [other, 'Other_User', '0'.repeat(64)],
    [third, 'Third_User', '1'.repeat(64)],
    [outsider, 'Outside_User', '2'.repeat(64)]
  ]) {
    db.accounts.set(id, { uuid: id, username, unc: false, admin: false });
    await db.createSession(id, hash(token), username);
  }
  db.friendships = new Set([[uuid, other].sort().join(':'), [uuid, third].sort().join(':')]);
  const groupResponse = await post('/groups/create', { ...auth, name: 'Team', members: [other, third] });
  assert.equal(groupResponse.status, 200);
  const group = groupResponse.body.id;
  assert.equal((await post('/groups/create', { ...auth, name: 'Bad', members: [outsider] })).status, 403);
  assert.equal((await post('/groups/chat/send', {
    uuid: outsider, token: '2'.repeat(64), group, text: 'intrude'
  })).status, 403);

  const otherAuth = { uuid: other, token: '0'.repeat(64) };
  assert.equal((await post('/groups/chat/send', { ...otherAuth, group, text: 'Hallo Team' })).status, 200);
  assert.equal((await post('/groups/list', auth)).body.groups[0].unread_count, 1);
  assert.equal((await post('/groups/chat/read', { ...auth, group })).status, 200);
  assert.equal((await post('/groups/list', auth)).body.groups[0].unread_count, 0);

  await db.heartbeat(uuid, hash(auth.token), 'Gemeinsamer Server', 'play.example.net:25565');
  assert.equal((await post('/party/create', { ...auth, group })).status, 200);
  assert.deepEqual((await post('/party/join', { ...otherAuth, group })).body,
    { joinAddress: 'play.example.net:25565', owner: 'Test_User' });
  assert.equal((await post('/party/join', {
    uuid: outsider, token: '2'.repeat(64), group
  })).status, 404);
  assert.equal((await post('/achievements', auth)).body.metrics.groupsCreated, 1);
  assert.equal((await post('/achievements', auth)).body.metrics.partiesCreated, 1);
});

test('migration is disabled by default, authenticated, bounded, and additive', async t => {
  const disabled = await setup(t);
  assert.equal((await disabled.post('/migration/import', { records: [] })).status, 404);
  const reused = await setup(t, { env: { MIGRATION_SECRET: unc } });
  assert.equal((await reused.post('/migration/import', { records: [] }, { authorization: `Bearer ${unc}` })).status, 404);
  const { db, post } = await setup(t, { env: { MIGRATION_SECRET: secret } });
  const headers = { authorization: `Bearer ${secret}` };
  assert.equal((await post('/migration/import', { records: [] })).status, 401);
  assert.equal((await post('/migration/import', { records: [] }, { authorization: 'Bearer wrong' })).status, 401);
  assert.deepEqual((await post('/migration/import', { records: [] }, headers)).body, { imported: 0 });
  assert.equal(db.importCalls, 0);
  const first = { uuid: other, unc: true, admin: false };
  assert.deepEqual((await post('/migration/import', { records: [first] }, headers)).body, { imported: 1 });
  await post('/migration/import', { records: [first] }, headers);
  await post('/migration/import', { records: [{ uuid: other, unc: false, admin: true }] }, headers);
  assert.deepEqual(db.accounts.get(other), { uuid: other, unc: true, admin: true });
  assert.equal((await post('/migration/import', { records: [{ ...first, unc: 1 }] }, headers)).status, 400);
  assert.equal((await post('/migration/import', { records: [first, first] }, headers)).status, 400);
  const many = Array.from({ length: 33 }, (_, i) => ({
    uuid: i.toString(16).padStart(32, '0'), unc: false, admin: false
  }));
  assert.equal((await post('/migration/import', { records: many.slice(0, 32) }, headers)).body.imported, 32);
  assert.equal((await post('/migration/import', { records: many }, headers)).status, 400);
  const adminReused = await setup(t, { env: { MIGRATION_SECRET: admin } });
  assert.equal((await adminReused.post('/migration/import', { records: [] }, { authorization: `Bearer ${admin}` })).status, 404);
});

test('validates inputs and limits body to 4096 bytes', async t => {
  const { post, base } = await setup(t);
  assert.deepEqual(await (await fetch(base)).json(), { service: 'PolskaLauncher Presence', status: 'running' });
  assert.equal((await post('/challenge', { username: 'bad name' })).status, 400);
  assert.equal((await post('/verify', { ticket: 'bad' })).status, 400);
  assert.equal((await post('/status', { uuid, token: '0'.repeat(64), players: [] })).status, 401);
  assert.equal((await post('/challenge', '{"username":"' + 'x'.repeat(4096) + '"}')).status, 400);
  assert.equal((await post('/challenge', 'null')).status, 400);
  assert.throws(() => configuration({ UNC_BADGE_CODE: unc, ADMIN_BADGE_CODE: unc }));
  assert.throws(() => configuration({ UNC_BADGE_CODE: unc, ADMIN_BADGE_CODE: admin, MIGRATION_SECRET: 'short' }));
});

test('database transactions commit and rollback with parameterized additive import', async () => {
  const statements = [];
  let fail = false, released = 0;
  const client = {
    async query(sql, params) {
      statements.push({ sql, params });
      if (fail && sql.startsWith('INSERT')) throw new Error('test failure');
      return { rowCount: 1, rows: [] };
    },
    release() { released++; }
  };
  const db = new Database({ connect: async () => client });
  await db.importAccounts([{ uuid, unc: true, admin: false }]);
  assert.deepEqual(statements.map(s => s.sql.trim().split(/\s+/)[0]), ['BEGIN', 'INSERT', 'COMMIT']);
  assert.deepEqual(statements[1].params, [uuid, true, false]);
  assert.match(statements[1].sql, /badge_accounts\.unc OR EXCLUDED\.unc/);
  statements.length = 0; fail = true;
  await assert.rejects(db.importAccounts([{ uuid, unc: true, admin: false }]));
  assert.equal(statements.at(-1).sql, 'ROLLBACK');
  assert.equal(released, 2);
});

test('database redeem serializes by UUID and enforces a rolling ten-minute window', async () => {
  const statements = [];
  let attempts = 4;
  const client = {
    async query(sql, params) {
      statements.push({ sql, params });
      if (sql.includes('count(*)')) return { rows: [{ attempts }] };
      return { rows: [], rowCount: 1 };
    },
    release() {}
  };
  const db = new Database({ connect: async () => client });
  assert.equal(await db.redeem(uuid, 'unc'), 'unc');
  assert.match(statements[1].sql, /pg_advisory_xact_lock/);
  assert.match(statements[2].sql, /interval '10 minutes'/);
  assert.deepEqual(statements[1].params, [uuid]);
  assert.match(statements[4].sql, /INSERT INTO polska_badges\.badge_redeem_attempts/);
  assert.deepEqual(statements[5].params, [uuid, true, false]);
  statements.length = 0; attempts = 5;
  assert.equal(await db.redeem(uuid, 'admin'), 'limited');
  assert.equal(statements.some(s => s.sql.includes('INSERT INTO polska_badges.badge_redeem_attempts')), false);
  assert.equal(statements.some(s => s.sql.includes('UPDATE polska_badges.badge_accounts')), false);
});

test('database consumes only live challenges in one parameterized statement', async () => {
  const statements = [];
  const db = new Database({ query: async (sql, params) => {
    statements.push({ sql, params });
    return { rows: [{ username: 'Test_User', server_id: 'a'.repeat(40) }] };
  } });
  const ticketHash = hash('b'.repeat(64));
  assert.equal((await db.consumeChallenge(ticketHash)).username, 'Test_User');
  assert.equal(statements.length, 1);
  assert.match(statements[0].sql, /DELETE FROM polska_badges\.badge_challenges[\s\S]*expires_at > clock_timestamp\(\)[\s\S]*RETURNING/);
  assert.deepEqual(statements[0].params, [ticketHash]);
});
