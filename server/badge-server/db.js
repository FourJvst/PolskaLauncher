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
      ALTER TABLE polska_badges.badge_accounts ADD COLUMN IF NOT EXISTS total_playtime_seconds bigint NOT NULL DEFAULT 0;
      ALTER TABLE polska_badges.badge_accounts ADD COLUMN IF NOT EXISTS friends_added_count bigint NOT NULL DEFAULT 0;
      ALTER TABLE polska_badges.badge_accounts ADD COLUMN IF NOT EXISTS messages_sent_count bigint NOT NULL DEFAULT 0;
      ALTER TABLE polska_badges.badge_accounts ADD COLUMN IF NOT EXISTS groups_created_count bigint NOT NULL DEFAULT 0;
      ALTER TABLE polska_badges.badge_accounts ADD COLUMN IF NOT EXISTS parties_created_count bigint NOT NULL DEFAULT 0;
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
      ALTER TABLE polska_badges.badge_sessions ADD COLUMN IF NOT EXISTS heartbeat_at timestamptz;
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
      CREATE TABLE IF NOT EXISTS polska_badges.friend_preferences (
        owner_uuid text NOT NULL REFERENCES polska_badges.badge_accounts(uuid),
        friend_uuid text NOT NULL REFERENCES polska_badges.badge_accounts(uuid),
        favorite boolean NOT NULL DEFAULT false,
        PRIMARY KEY (owner_uuid, friend_uuid),
        CHECK (owner_uuid <> friend_uuid)
      );
      CREATE TABLE IF NOT EXISTS polska_badges.chat_read_cursors (
        user_uuid text NOT NULL REFERENCES polska_badges.badge_accounts(uuid),
        conversation_uuid text NOT NULL REFERENCES polska_badges.badge_accounts(uuid),
        last_read_id bigint NOT NULL DEFAULT 0,
        PRIMARY KEY (user_uuid, conversation_uuid)
      );
      CREATE TABLE IF NOT EXISTS polska_badges.chat_groups (
        id text PRIMARY KEY,
        name text NOT NULL,
        owner_uuid text NOT NULL REFERENCES polska_badges.badge_accounts(uuid),
        created_at timestamptz NOT NULL DEFAULT clock_timestamp()
      );
      CREATE TABLE IF NOT EXISTS polska_badges.chat_group_members (
        group_id text NOT NULL REFERENCES polska_badges.chat_groups(id) ON DELETE CASCADE,
        user_uuid text NOT NULL REFERENCES polska_badges.badge_accounts(uuid),
        joined_at timestamptz NOT NULL DEFAULT clock_timestamp(),
        PRIMARY KEY (group_id, user_uuid)
      );
      CREATE TABLE IF NOT EXISTS polska_badges.group_chat_messages (
        id bigserial PRIMARY KEY,
        group_id text NOT NULL REFERENCES polska_badges.chat_groups(id) ON DELETE CASCADE,
        sender_uuid text NOT NULL REFERENCES polska_badges.badge_accounts(uuid),
        text text NOT NULL,
        created_at timestamptz NOT NULL DEFAULT clock_timestamp()
      );
      CREATE INDEX IF NOT EXISTS group_chat_messages_group_id_idx
        ON polska_badges.group_chat_messages (group_id, id);
      CREATE TABLE IF NOT EXISTS polska_badges.group_chat_read_cursors (
        group_id text NOT NULL REFERENCES polska_badges.chat_groups(id) ON DELETE CASCADE,
        user_uuid text NOT NULL REFERENCES polska_badges.badge_accounts(uuid),
        last_read_id bigint NOT NULL DEFAULT 0,
        PRIMARY KEY (group_id, user_uuid)
      );
      CREATE TABLE IF NOT EXISTS polska_badges.chat_parties (
        group_id text PRIMARY KEY REFERENCES polska_badges.chat_groups(id) ON DELETE CASCADE,
        owner_uuid text NOT NULL REFERENCES polska_badges.badge_accounts(uuid),
        join_address text NOT NULL,
        expires_at timestamptz NOT NULL
      );
      ALTER TABLE polska_badges.badge_accounts ENABLE ROW LEVEL SECURITY;
      ALTER TABLE polska_badges.badge_challenges ENABLE ROW LEVEL SECURITY;
      ALTER TABLE polska_badges.badge_sessions ENABLE ROW LEVEL SECURITY;
      ALTER TABLE polska_badges.badge_redeem_attempts ENABLE ROW LEVEL SECURITY;
      ALTER TABLE polska_badges.friend_requests ENABLE ROW LEVEL SECURITY;
      ALTER TABLE polska_badges.friendships ENABLE ROW LEVEL SECURITY;
      ALTER TABLE polska_badges.chat_messages ENABLE ROW LEVEL SECURITY;
      ALTER TABLE polska_badges.friend_preferences ENABLE ROW LEVEL SECURITY;
      ALTER TABLE polska_badges.chat_read_cursors ENABLE ROW LEVEL SECURITY;
      ALTER TABLE polska_badges.chat_groups ENABLE ROW LEVEL SECURITY;
      ALTER TABLE polska_badges.chat_group_members ENABLE ROW LEVEL SECURITY;
      ALTER TABLE polska_badges.group_chat_messages ENABLE ROW LEVEL SECURITY;
      ALTER TABLE polska_badges.group_chat_read_cursors ENABLE ROW LEVEL SECURITY;
      ALTER TABLE polska_badges.chat_parties ENABLE ROW LEVEL SECURITY;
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
    return this.transaction(async client => {
      const current = await client.query(
        `SELECT heartbeat_at FROM polska_badges.badge_sessions
         WHERE uuid = $1 AND token_hash = $2 AND expires_at > clock_timestamp() FOR UPDATE`,
        [uuid, hash]);
      if (!current.rowCount) return false;
      const heartbeatAt = current.rows[0].heartbeat_at;
      const updated = await client.query(
        `UPDATE polska_badges.badge_sessions
         SET expires_at = clock_timestamp() + interval '120 seconds',
             heartbeat_at = clock_timestamp(),
             join_address = CASE WHEN $3 THEN $4 ELSE join_address END
         WHERE uuid = $1 AND token_hash = $2 AND expires_at > clock_timestamp()
         RETURNING uuid`,
        [uuid, hash, joinAddress !== undefined, joinAddress ?? null]);
      if (!updated.rowCount) return false;
      const account = await client.query(
        `UPDATE polska_badges.badge_accounts
         SET server = $2, last_seen = clock_timestamp(),
             total_playtime_seconds = total_playtime_seconds +
               CASE WHEN $3::timestamptz IS NULL THEN 0
                    ELSE LEAST(60, GREATEST(0, FLOOR(EXTRACT(EPOCH FROM
                      (clock_timestamp() - $3::timestamptz)))))::bigint END
         WHERE uuid = $1 RETURNING uuid`,
        [uuid, server, heartbeatAt]);
      return account.rowCount > 0;
    });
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
          a.last_seen, presence.online,
          COALESCE((SELECT p.favorite FROM polska_badges.friend_preferences p
                    WHERE p.owner_uuid = $1 AND p.friend_uuid = a.uuid), false) AS favorite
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
      const created = await client.query(
        `INSERT INTO polska_badges.friendships (uuid_a, uuid_b) VALUES ($1, $2)
         ON CONFLICT DO NOTHING RETURNING uuid_a`, [a, b]);
      if (created.rowCount) {
        await client.query(
          `UPDATE polska_badges.badge_accounts SET friends_added_count = friends_added_count + 1
           WHERE uuid = ANY($1::text[])`, [[uuid, requesterUuid]]);
      }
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
    return this.transaction(async client => {
      const result = await client.query(
        'DELETE FROM polska_badges.friendships WHERE uuid_a = $1 AND uuid_b = $2',
        [a, b]);
      if (result.rowCount)
        await client.query(
          `DELETE FROM polska_badges.friend_preferences
           WHERE (owner_uuid = $1 AND friend_uuid = $2) OR (owner_uuid = $2 AND friend_uuid = $1)`,
          [uuid, friendUuid]);
      return result.rowCount ? 'removed' : 'missing';
    });
  }

  async setFriendFavorite(uuid, friendUuid, favorite) {
    const a = uuid < friendUuid ? uuid : friendUuid;
    const b = uuid < friendUuid ? friendUuid : uuid;
    const friendship = await this.pool.query(
      'SELECT 1 FROM polska_badges.friendships WHERE uuid_a = $1 AND uuid_b = $2', [a, b]);
    if (!friendship.rowCount) return 'not-friend';
    await this.pool.query(
      `INSERT INTO polska_badges.friend_preferences (owner_uuid, friend_uuid, favorite)
       VALUES ($1, $2, $3)
       ON CONFLICT (owner_uuid, friend_uuid) DO UPDATE SET favorite = EXCLUDED.favorite`,
      [uuid, friendUuid, favorite]);
    return 'updated';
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
    await this.pool.query(
      `UPDATE polska_badges.badge_accounts
       SET messages_sent_count = messages_sent_count + 1 WHERE uuid = $1`, [uuid]);
    return result.rows[0].id;
  }

  async unreadChat(uuid) {
    const result = await this.pool.query(
      `SELECT m.sender_uuid AS friend_uuid, count(*)::integer AS unread
       FROM polska_badges.chat_messages m
       LEFT JOIN polska_badges.chat_read_cursors r
         ON r.user_uuid = $1 AND r.conversation_uuid = m.sender_uuid
       WHERE m.recipient_uuid = $1 AND m.id > COALESCE(r.last_read_id, 0)
       GROUP BY m.sender_uuid`, [uuid]);
    return result.rows;
  }

  async markChatRead(uuid, friendUuid) {
    const a = uuid < friendUuid ? uuid : friendUuid;
    const b = uuid < friendUuid ? friendUuid : uuid;
    const friendship = await this.pool.query(
      'SELECT 1 FROM polska_badges.friendships WHERE uuid_a = $1 AND uuid_b = $2', [a, b]);
    if (!friendship.rowCount) return 'not-friend';
    await this.pool.query(
      `INSERT INTO polska_badges.chat_read_cursors (user_uuid, conversation_uuid, last_read_id)
       SELECT $1, $2, COALESCE(MAX(id), 0)
       FROM polska_badges.chat_messages
       WHERE recipient_uuid = $1 AND sender_uuid = $2
       ON CONFLICT (user_uuid, conversation_uuid) DO UPDATE
       SET last_read_id = GREATEST(polska_badges.chat_read_cursors.last_read_id, EXCLUDED.last_read_id)`,
      [uuid, friendUuid]);
    return 'read';
  }

  async createGroup(uuid, id, name, friendUuids) {
    return this.transaction(async client => {
      for (const friendUuid of friendUuids) {
        const a = uuid < friendUuid ? uuid : friendUuid;
        const b = uuid < friendUuid ? friendUuid : uuid;
        const friendship = await client.query(
          'SELECT 1 FROM polska_badges.friendships WHERE uuid_a = $1 AND uuid_b = $2', [a, b]);
        if (!friendship.rowCount) return 'not-friend';
      }
      await client.query(
        'INSERT INTO polska_badges.chat_groups (id, name, owner_uuid) VALUES ($1, $2, $3)',
        [id, name, uuid]);
      await client.query(
        `INSERT INTO polska_badges.chat_group_members (group_id, user_uuid)
         SELECT $1, user_uuid FROM unnest($2::text[]) AS members(user_uuid)`,
        [id, [uuid, ...friendUuids]]);
      await client.query(
        `UPDATE polska_badges.badge_accounts
         SET groups_created_count = groups_created_count + 1 WHERE uuid = $1`, [uuid]);
      return 'created';
    });
  }

  async groups(uuid) {
    const result = await this.pool.query(
      `SELECT g.id, g.name, g.owner_uuid,
          ARRAY(SELECT gm.user_uuid FROM polska_badges.chat_group_members gm
                WHERE gm.group_id = g.id ORDER BY gm.joined_at, gm.user_uuid) AS members,
          (SELECT count(*)::integer FROM polska_badges.group_chat_messages m
           WHERE m.group_id = g.id AND m.sender_uuid <> $1
             AND m.id > COALESCE(r.last_read_id, 0)) AS unread_count
       FROM polska_badges.chat_groups g
       JOIN polska_badges.chat_group_members mine ON mine.group_id = g.id AND mine.user_uuid = $1
       LEFT JOIN polska_badges.group_chat_read_cursors r ON r.group_id = g.id AND r.user_uuid = $1
       ORDER BY g.created_at DESC`, [uuid]);
    return result.rows;
  }

  async sendGroupChat(uuid, groupId, text) {
    const membership = await this.pool.query(
      'SELECT 1 FROM polska_badges.chat_group_members WHERE group_id = $1 AND user_uuid = $2',
      [groupId, uuid]);
    if (!membership.rowCount) return 'not-member';
    const result = await this.pool.query(
      `INSERT INTO polska_badges.group_chat_messages (group_id, sender_uuid, text)
       VALUES ($1, $2, $3) RETURNING id`, [groupId, uuid, text]);
    await this.pool.query(
      `UPDATE polska_badges.badge_accounts
       SET messages_sent_count = messages_sent_count + 1 WHERE uuid = $1`, [uuid]);
    return result.rows[0].id;
  }

  async pollGroupChat(uuid, groupSince) {
    const result = await this.pool.query(
      `SELECT m.id, m.group_id, m.sender_uuid AS sender, a.username, m.text,
              m.created_at AS "createdAt"
       FROM polska_badges.group_chat_messages m
       JOIN polska_badges.badge_accounts a ON a.uuid = m.sender_uuid
       WHERE m.id > $1
         AND EXISTS (SELECT 1 FROM polska_badges.chat_group_members gm
                     WHERE gm.group_id = m.group_id AND gm.user_uuid = $2)
       ORDER BY m.id LIMIT 100`, [groupSince, uuid]);
    return result.rows;
  }

  async markGroupRead(uuid, groupId) {
    const membership = await this.pool.query(
      'SELECT 1 FROM polska_badges.chat_group_members WHERE group_id = $1 AND user_uuid = $2',
      [groupId, uuid]);
    if (!membership.rowCount) return 'not-member';
    await this.pool.query(
      `INSERT INTO polska_badges.group_chat_read_cursors (group_id, user_uuid, last_read_id)
       SELECT $1, $2, COALESCE(MAX(id), 0)
       FROM polska_badges.group_chat_messages WHERE group_id = $1
       ON CONFLICT (group_id, user_uuid) DO UPDATE
       SET last_read_id = GREATEST(polska_badges.group_chat_read_cursors.last_read_id, EXCLUDED.last_read_id)`,
      [groupId, uuid]);
    return 'read';
  }

  async createParty(uuid, groupId) {
    return this.transaction(async client => {
      const membership = await client.query(
        'SELECT 1 FROM polska_badges.chat_group_members WHERE group_id = $1 AND user_uuid = $2',
        [groupId, uuid]);
      if (!membership.rowCount) return 'not-member';
      const session = await client.query(
        `SELECT join_address FROM polska_badges.badge_sessions
         WHERE uuid = $1 AND expires_at > clock_timestamp() AND join_address IS NOT NULL
         ORDER BY expires_at DESC LIMIT 1`, [uuid]);
      if (!session.rowCount) return 'no-server';
      await client.query(
        `INSERT INTO polska_badges.chat_parties (group_id, owner_uuid, join_address, expires_at)
         VALUES ($1, $2, $3, clock_timestamp() + interval '10 minutes')
         ON CONFLICT (group_id) DO UPDATE SET owner_uuid = EXCLUDED.owner_uuid,
           join_address = EXCLUDED.join_address, expires_at = EXCLUDED.expires_at`,
        [groupId, uuid, session.rows[0].join_address]);
      await client.query(
        `UPDATE polska_badges.badge_accounts
         SET parties_created_count = parties_created_count + 1 WHERE uuid = $1`, [uuid]);
      return 'created';
    });
  }

  async joinParty(uuid, groupId) {
    const result = await this.pool.query(
      `SELECT p.join_address, owner.username
       FROM polska_badges.chat_parties p
       JOIN polska_badges.chat_group_members member
         ON member.group_id = p.group_id AND member.user_uuid = $1
       JOIN polska_badges.badge_accounts owner ON owner.uuid = p.owner_uuid
       WHERE p.group_id = $2 AND p.expires_at > clock_timestamp()
         AND EXISTS (SELECT 1 FROM polska_badges.badge_sessions s
                     WHERE s.uuid = p.owner_uuid AND s.expires_at > clock_timestamp()
                       AND s.join_address = p.join_address)
         AND (p.owner_uuid = $1 OR EXISTS (
           SELECT 1 FROM polska_badges.friendships f
           WHERE f.uuid_a = LEAST($1, p.owner_uuid) AND f.uuid_b = GREATEST($1, p.owner_uuid)))`,
      [uuid, groupId]);
    return result.rows[0] ?? null;
  }

  async achievements(uuid) {
    const result = await this.pool.query(
      `SELECT total_playtime_seconds AS "playtimeSeconds",
              friends_added_count AS "friendsAdded",
              messages_sent_count AS "messagesSent",
              groups_created_count AS "groupsCreated",
              parties_created_count AS "partiesCreated"
       FROM polska_badges.badge_accounts WHERE uuid = $1`, [uuid]);
    return result.rows[0];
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
    await this.pool.query(`DELETE FROM polska_badges.group_chat_messages WHERE created_at <= clock_timestamp() - interval '30 days'`);
    await this.pool.query(`DELETE FROM polska_badges.chat_parties WHERE expires_at <= clock_timestamp()`);
  }
  async close() { await this.pool.end(); }
}

module.exports = { Database };
