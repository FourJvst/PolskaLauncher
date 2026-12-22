'use strict';

class Database {
  constructor(pool) { this.pool = pool; }

  async init() {
    await this.pool.query(`
      CREATE SCHEMA IF NOT EXISTS polska_badges;
      REVOKE ALL ON SCHEMA polska_badges FROM PUBLIC;
      CREATE TABLE IF NOT EXISTS polska_badges.badge_accounts (
        uuid text PRIMARY KEY, unc boolean NOT NULL DEFAULT false,
        admin boolean NOT NULL DEFAULT false,
        username text, server text, last_seen timestamptz
      );
      ALTER TABLE polska_badges.badge_accounts ADD COLUMN IF NOT EXISTS username text;
      ALTER TABLE polska_badges.badge_accounts ADD COLUMN IF NOT EXISTS server text;
      ALTER TABLE polska_badges.badge_accounts ADD COLUMN IF NOT EXISTS last_seen timestamptz;
      CREATE UNIQUE INDEX IF NOT EXISTS badge_accounts_username_lower_idx
        ON polska_badges.badge_accounts (lower(username)) WHERE username IS NOT NULL;
      CREATE TABLE IF NOT EXISTS polska_badges.badge_challenges (
        ticket_hash text PRIMARY KEY, username text NOT NULL,
        server_id text NOT NULL, expires_at timestamptz NOT NULL
      );
      CREATE TABLE IF NOT EXISTS polska_badges.badge_sessions (
        uuid text NOT NULL REFERENCES polska_badges.badge_accounts(uuid),
        token_hash text NOT NULL, expires_at timestamptz NOT NULL, join_address text,
        PRIMARY KEY (uuid, token_hash)
      );
      ALTER TABLE polska_badges.badge_sessions ADD COLUMN IF NOT EXISTS join_address text;
      CREATE INDEX IF NOT EXISTS badge_sessions_expiry_idx ON polska_badges.badge_sessions (expires_at);
      CREATE TABLE IF NOT EXISTS polska_badges.badge_redeem_attempts (
        uuid text NOT NULL, attempted_at timestamptz NOT NULL
      );
      CREATE INDEX IF NOT EXISTS badge_redeem_attempts_uuid_time_idx
        ON polska_badges.badge_redeem_attempts (uuid, attempted_at);
      CREATE INDEX IF NOT EXISTS badge_redeem_attempts_time_idx
        ON polska_badges.badge_redeem_attempts (attempted_at);
      CREATE TABLE IF NOT EXISTS polska_badges.friend_requests (
        requester_uuid text NOT NULL REFERENCES polska_badges.badge_accounts(uuid),
        target_uuid text NOT NULL REFERENCES polska_badges.badge_accounts(uuid),
        created_at timestamptz NOT NULL DEFAULT clock_timestamp(),
        PRIMARY KEY (requester_uuid, target_uuid),
        CHECK (requester_uuid <> target_uuid)
      );
      CREATE TABLE IF NOT EXISTS polska_badges.friendships (
        uuid_a text NOT NULL REFERENCES polska_badges.badge_accounts(uuid),
        uuid_b text NOT NULL REFERENCES polska_badges.badge_accounts(uuid),
        created_at timestamptz NOT NULL DEFAULT clock_timestamp(),
        PRIMARY KEY (uuid_a, uuid_b),
        CHECK (uuid_a < uuid_b)
      );
      CREATE TABLE IF NOT EXISTS polska_badges.chat_messages (
        id bigserial PRIMARY KEY,
        sender_uuid text NOT NULL REFERENCES polska_badges.badge_accounts(uuid),
        recipient_uuid text NOT NULL REFERENCES polska_badges.badge_accounts(uuid),
        text text NOT NULL,
        created_at timestamptz NOT NULL DEFAULT clock_timestamp()
      );
      CREATE INDEX IF NOT EXISTS chat_messages_recipient_id_idx
        ON polska_badges.chat_messages (recipient_uuid, id);
      CREATE INDEX IF NOT EXISTS chat_messages_sender_id_idx
        ON polska_badges.chat_messages (sender_uuid, id);
      ALTER TABLE polska_badges.badge_accounts ENABLE ROW LEVEL SECURITY;
      ALTER TABLE polska_badges.badge_challenges ENABLE ROW LEVEL SECURITY;
      ALTER TABLE polska_badges.badge_sessions ENABLE ROW LEVEL SECURITY;
      ALTER TABLE polska_badges.badge_redeem_attempts ENABLE ROW LEVEL SECURITY;
      ALTER TABLE polska_badges.friend_requests ENABLE ROW LEVEL SECURITY;
      ALTER TABLE polska_badges.friendships ENABLE ROW LEVEL SECURITY;
      ALTER TABLE polska_badges.chat_messages ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON ALL TABLES IN SCHEMA polska_badges FROM PUBLIC;
      DO $$
      DECLARE api_role text;
      BEGIN
        FOREACH api_role IN ARRAY ARRAY['anon', 'authenticated', 'service_role'] LOOP
          IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = api_role) THEN
            EXECUTE format('REVOKE ALL ON SCHEMA polska_badges FROM %I', api_role);
            EXECUTE format('REVOKE ALL ON ALL TABLES IN SCHEMA polska_badges FROM %I', api_role);
          END IF;
        END LOOP;
      END $$;
    `);
  }

  async transaction(fn) {
    const client = await this.pool.connect();
    try {
      await client.query('BEGIN');
      const result = await fn(client);
      await client.query('COMMIT');
      return result;
    } catch (error) {
      try { await client.query('ROLLBACK'); } catch { /* Connection already lost. */ }
      throw error;
    } finally { client.release(); }
  }

  async challenge(hash, username, serverId) {
    await this.pool.query(
      `INSERT INTO polska_badges.badge_challenges VALUES ($1, $2, $3, clock_timestamp() + interval '60 seconds')`,
      [hash, username, serverId]);
  }

  async consumeChallenge(hash) {
    const result = await this.pool.query(
      `DELETE FROM polska_badges.badge_challenges WHERE ticket_hash = $1 AND expires_at > clock_timestamp()
       RETURNING username, server_id`, [hash]);
    return result.rows[0];
  }

  async createSession(uuid, hash, username) {
    await this.transaction(async client => {
      await client.query(
        `INSERT INTO polska_badges.badge_accounts (uuid, username) VALUES ($1, $2)
         ON CONFLICT (uuid) DO UPDATE SET username = EXCLUDED.username`,
        [uuid, username]);
      await client.query(
        `INSERT INTO polska_badges.badge_sessions (uuid, token_hash, expires_at)
         VALUES ($1, $2, clock_timestamp() + interval '120 seconds')`,
        [uuid, hash]);
    });
  }

  async authenticated(uuid, hash) {
    const result = await this.pool.query(
      `SELECT 1 FROM polska_badges.badge_sessions WHERE uuid = $1 AND token_hash = $2 AND expires_at > clock_timestamp()`,
      [uuid, hash]);
    return result.rowCount > 0;
  }

  async heartbeat(uuid, hash, server, joinAddress) {
    const result = await this.pool.query(
      `WITH heartbeat AS (
         UPDATE polska_badges.badge_sessions
         SET expires_at = clock_timestamp() + interval '120 seconds',
             join_address = CASE WHEN $4 THEN $5 ELSE join_address END
         WHERE uuid = $1 AND token_hash = $2 AND expires_at > clock_timestamp()
         RETURNING uuid
       )
       UPDATE polska_badges.badge_accounts
       SET server = $3, last_seen = clock_timestamp()
       WHERE uuid = $1 AND EXISTS (SELECT 1 FROM heartbeat)
       RETURNING uuid`,
      [uuid, hash, server, joinAddress !== undefined, joinAddress ?? null]);
    return result.rowCount > 0;
  }

  async end(uuid, hash) {
    const result = await this.pool.query(
      `DELETE FROM polska_badges.badge_sessions WHERE uuid = $1 AND token_hash = $2 AND expires_at > clock_timestamp()`,
      [uuid, hash]);
    return result.rowCount > 0;
  }

  async status(players) {
    const result = await this.pool.query(
      `SELECT a.uuid, a.unc, a.admin,
       EXISTS (SELECT 1 FROM polska_badges.badge_sessions s WHERE s.uuid = a.uuid AND s.expires_at > clock_timestamp()) AS online
       FROM polska_badges.badge_accounts a WHERE a.uuid = ANY($1::text[])`, [players]);
    return result.rows;
  }

  async friendRequest(uuid, username) {
    return this.transaction(async client => {
      const target = await client.query(
        `SELECT uuid FROM polska_badges.badge_accounts WHERE lower(username) = lower($1)`, [username]);
      if (!target.rows[0]) return 'missing';
      const targetUuid = target.rows[0].uuid;
      if (targetUuid === uuid) return 'self';
      const a = uuid < targetUuid ? uuid : targetUuid;
      const b = uuid < targetUuid ? targetUuid : uuid;
      const friendship = await client.query(
        'SELECT 1 FROM polska_badges.friendships WHERE uuid_a = $1 AND uuid_b = $2',
        [a, b]);
      if (friendship.rowCount) return 'friends';
      await client.query(
        `INSERT INTO polska_badges.friend_requests (requester_uuid, target_uuid)
         VALUES ($1, $2) ON CONFLICT DO NOTHING`,
        [uuid, targetUuid]);
      return 'requested';
    });
  }

  async friends(uuid) {
    const [friends, requests] = await Promise.all([
      this.pool.query(
        `SELECT a.uuid, a.username, a.server,
          CASE WHEN presence.online THEN presence.join_address ELSE NULL END AS join_address,
          a.last_seen, presence.online
         FROM polska_badges.friendships f
         JOIN polska_badges.badge_accounts a ON a.uuid = CASE
           WHEN f.uuid_a = $1 THEN f.uuid_b ELSE f.uuid_a END
         CROSS JOIN LATERAL (
           SELECT EXISTS (SELECT 1 FROM polska_badges.badge_sessions s
                          WHERE s.uuid = a.uuid AND s.expires_at > clock_timestamp()) AS online,
             (SELECT s.join_address FROM polska_badges.badge_sessions s
              WHERE s.uuid = a.uuid AND s.expires_at > clock_timestamp()
                AND s.join_address IS NOT NULL
              ORDER BY s.expires_at DESC LIMIT 1) AS join_address
         ) presence
         WHERE f.uuid_a = $1 OR f.uuid_b = $1`, [uuid]),
      this.pool.query(
        `SELECT a.uuid, a.username
         FROM polska_badges.friend_requests r
         JOIN polska_badges.badge_accounts a ON a.uuid = r.requester_uuid
         WHERE r.target_uuid = $1 ORDER BY r.created_at`, [uuid])
    ]);
    return { friends: friends.rows, requests: requests.rows };
  }

  async acceptFriend(uuid, requesterUuid) {
    return this.transaction(async client => {
      const request = await client.query(
        `DELETE FROM polska_badges.friend_requests
         WHERE requester_uuid = $1 AND target_uuid = $2 RETURNING requester_uuid`,
        [requesterUuid, uuid]);
      if (!request.rowCount) return 'missing';
      const a = uuid < requesterUuid ? uuid : requesterUuid;
      const b = uuid < requesterUuid ? requesterUuid : uuid;
      await client.query(
        `INSERT INTO polska_badges.friendships (uuid_a, uuid_b) VALUES ($1, $2)
         ON CONFLICT DO NOTHING`, [a, b]);
      return 'accepted';
    });
  }

  async rejectFriend(uuid, requesterUuid) {
    const result = await this.pool.query(
      `DELETE FROM polska_badges.friend_requests
       WHERE requester_uuid = $1 AND target_uuid = $2`,
      [requesterUuid, uuid]);
    return result.rowCount ? 'rejected' : 'missing';
  }

  async removeFriend(uuid, friendUuid) {
    const a = uuid < friendUuid ? uuid : friendUuid;
    const b = uuid < friendUuid ? friendUuid : uuid;
    const result = await this.pool.query(
      'DELETE FROM polska_badges.friendships WHERE uuid_a = $1 AND uuid_b = $2',
      [a, b]);
    return result.rowCount ? 'removed' : 'missing';
  }

  async sendChat(uuid, recipientUuid, text) {
    const a = uuid < recipientUuid ? uuid : recipientUuid;
    const b = uuid < recipientUuid ? recipientUuid : uuid;
    const friendship = await this.pool.query(
      'SELECT 1 FROM polska_badges.friendships WHERE uuid_a = $1 AND uuid_b = $2',
      [a, b]);
    if (!friendship.rowCount) return 'not-friend';
    const result = await this.pool.query(
      `INSERT INTO polska_badges.chat_messages (sender_uuid, recipient_uuid, text)
       VALUES ($1, $2, $3) RETURNING id`,
      [uuid, recipientUuid, text]);
    return result.rows[0].id;
  }

  async pollChat(uuid, since) {
    const result = await this.pool.query(
      `SELECT id, sender_uuid AS sender, recipient_uuid AS recipient, text,
              created_at AS "createdAt"
       FROM polska_badges.chat_messages
       WHERE id > $1 AND (sender_uuid = $2 OR recipient_uuid = $2)
       ORDER BY id LIMIT 100`, [since, uuid]);
    return result.rows;
  }

  async redeem(uuid, badge) {
    return this.transaction(async client => {
      await client.query('SELECT pg_advisory_xact_lock(hashtextextended($1, 0))', [uuid]);
      await client.query(
        `DELETE FROM polska_badges.badge_redeem_attempts WHERE uuid = $1 AND attempted_at <= clock_timestamp() - interval '10 minutes'`, [uuid]);
      const rate = await client.query(
        `SELECT count(*)::integer AS attempts FROM polska_badges.badge_redeem_attempts WHERE uuid = $1`, [uuid]);
      if (rate.rows[0].attempts >= 5) return 'limited';
      await client.query(
        `INSERT INTO polska_badges.badge_redeem_attempts (uuid, attempted_at) VALUES ($1, clock_timestamp())`, [uuid]);
      if (!badge) return 'invalid';
      await client.query(
        `UPDATE polska_badges.badge_accounts SET unc = unc OR $2, admin = admin OR $3 WHERE uuid = $1`,
        [uuid, badge === 'unc', badge === 'admin']);
      return badge;
    });
  }

  async importAccounts(accounts) {
    await this.transaction(async client => {
      for (const account of [...accounts].sort((a, b) => a.uuid.localeCompare(b.uuid))) {
        await client.query(
          `INSERT INTO polska_badges.badge_accounts (uuid, unc, admin) VALUES ($1, $2, $3)
           ON CONFLICT (uuid) DO UPDATE SET unc = badge_accounts.unc OR EXCLUDED.unc,
             admin = badge_accounts.admin OR EXCLUDED.admin`,
          [account.uuid, account.unc, account.admin]);
      }
    });
  }

  async cleanup() {
    await this.pool.query(`DELETE FROM polska_badges.badge_challenges WHERE expires_at <= clock_timestamp()`);
    await this.pool.query(`DELETE FROM polska_badges.badge_sessions WHERE expires_at <= clock_timestamp()`);
    await this.pool.query(`DELETE FROM polska_badges.badge_redeem_attempts WHERE attempted_at <= clock_timestamp() - interval '10 minutes'`);
    await this.pool.query(`DELETE FROM polska_badges.friend_requests WHERE created_at <= clock_timestamp() - interval '30 days'`);
    await this.pool.query(`DELETE FROM polska_badges.chat_messages WHERE created_at <= clock_timestamp() - interval '30 days'`);
  }
  async close() { await this.pool.end(); }
}

module.exports = { Database };
