import { DurableObject } from "cloudflare:workers";

const CHALLENGE_MS = 60_000;
const PRESENCE_MS = 120_000;
const CLEANUP_MS = 60_000;
const USERNAME = /^[a-zA-Z0-9_]{1,16}$/;
const UUID = /^[a-f0-9]{32}$/;
const TOKEN = /^[a-f0-9]{64}$/;
const BADGE_CODE = /^[a-zA-Z0-9_-]{32,128}$/;
const REDEEM_WINDOW_MS = 10 * 60_000;
const REDEEM_LIMIT = 5;

function json(data, status = 200) {
  return Response.json(data, {
    status,
    headers: { "Cache-Control": "no-store" },
  });
}

function randomHex(bytes) {
  return Array.from(crypto.getRandomValues(new Uint8Array(bytes)),
    byte => byte.toString(16).padStart(2, "0")).join("");
}

async function digest(value) {
  const hash = await crypto.subtle.digest("SHA-256", new TextEncoder().encode(value));
  return Array.from(new Uint8Array(hash),
    byte => byte.toString(16).padStart(2, "0")).join("");
}

async function readJson(request) {
  if (!request.body) return null;
  const reader = request.body.getReader();
  const chunks = [];
  let length = 0;
  for (;;) {
    const { value, done } = await reader.read();
    if (done) break;
    length += value.length;
    if (length > 4096) {
      await reader.cancel();
      return null;
    }
    chunks.push(value);
  }
  const bytes = new Uint8Array(length);
  let offset = 0;
  for (const chunk of chunks) {
    bytes.set(chunk, offset);
    offset += chunk.length;
  }
  try {
    return JSON.parse(new TextDecoder().decode(bytes));
  } catch (error) {
    if (error instanceof SyntaxError) return null;
    throw error;
  }
}

export default {
  async fetch(request, env) {
    const url = new URL(request.url);
    if (request.method === "GET" && url.pathname === "/") {
      return json({ service: "PolskaLauncher Presence", status: "running" });
    }
    if (request.method !== "POST" ||
        !["/challenge", "/verify", "/heartbeat", "/status", "/end", "/redeem",
          "/migration/freeze", "/migration/unfreeze", "/migration/export"].includes(url.pathname)) {
      return json({ error: "Not found" }, 404);
    }
    if (!env.PRESENCE) return json({ error: "PRESENCE binding is missing" }, 503);
    return env.PRESENCE.getByName("presence").fetch(request);
  },
};

export class Presence extends DurableObject {
  async fetch(request) {
    const path = new URL(request.url).pathname;
    const data = await readJson(request);
    if (!data || typeof data !== "object" || Array.isArray(data)) {
      return json({ error: "Invalid JSON" }, 400);
    }
    const storage = this.ctx.storage;

    if (path.startsWith("/migration/")) {
      const expected = this.env.MIGRATION_SECRET;
      const supplied = request.headers.get("Authorization");
      if (typeof expected !== "string" || !BADGE_CODE.test(expected))
        return json({ error: "Migration is not configured" }, 503);
      if (!supplied?.startsWith("Bearer ") || !BADGE_CODE.test(supplied.slice(7)))
        return json({ error: "Invalid migration credentials" }, 401);
      const encoder = new TextEncoder();
      const [expectedHash, suppliedHash] = await Promise.all(
        [expected, supplied.slice(7)].map(value => crypto.subtle.digest("SHA-256", encoder.encode(value))));
      for (const badgeCode of [this.env.UNC_BADGE_CODE, this.env.ADMIN_BADGE_CODE]) {
        if (typeof badgeCode === "string") {
          const badgeHash = await crypto.subtle.digest("SHA-256", encoder.encode(badgeCode));
          if (crypto.subtle.timingSafeEqual(expectedHash, badgeHash))
            return json({ error: "Migration secret must differ from badge codes" }, 503);
        }
      }
      if (!crypto.subtle.timingSafeEqual(expectedHash, suppliedHash))
        return json({ error: "Invalid migration credentials" }, 401);
      if (path === "/migration/freeze" || path === "/migration/unfreeze") {
        await storage.put("migration:frozen", path.endsWith("/freeze"));
        return json({ frozen: path.endsWith("/freeze") });
      }
      if (await storage.get("migration:frozen") !== true)
        return json({ error: "Freeze registrations before exporting" }, 409);
      if (data.cursor != null && (typeof data.cursor !== "string" || !UUID.test(data.cursor)))
        return json({ error: "Invalid cursor" }, 400);
      const options = { prefix: "badge:", limit: 64 };
      if (data.cursor) options.startAfter = "badge:" + data.cursor;
      const badges = await storage.list(options);
      if ([...badges].some(([key, value]) => value !== true || !UUID.test(key.slice(6))))
        return json({ error: "Invalid stored badge record" }, 500);
      const ids = [...badges.keys()].map(key => key.slice(6));
      const special = ids.length ? await storage.get(ids.map(id => "special:" + id)) : new Map();
      const records = ids.map(uuid => {
        const item = special.get("special:" + uuid);
        return { uuid, unc: item?.unc === true, admin: item?.admin === true };
      });
      const keys = [...badges.keys()];
      return json({ records, nextCursor: keys.length === 64 ? keys[keys.length - 1].slice(6) : null });
    }

    if (path === "/challenge") {
      if (typeof data.username !== "string" || !USERNAME.test(data.username)) {
        return json({ error: "Invalid username" }, 400);
      }
      const ticket = randomHex(32);
      const serverId = randomHex(20);
      await storage.put("challenge:" + ticket, {
        username: data.username,
        serverId,
        expires: Date.now() + CHALLENGE_MS,
      });
      await this.scheduleCleanup();
      return json({ ticket, serverId, expiresInSeconds: CHALLENGE_MS / 1000 });
    }

    if (path === "/verify") {
      if (await storage.get("migration:frozen") === true)
        return json({ error: "Registrations temporarily unavailable" }, 503);
      if (typeof data.ticket !== "string" || !TOKEN.test(data.ticket)) {
        return json({ error: "Invalid ticket" }, 400);
      }
      const key = "challenge:" + data.ticket;
      const challenge = await storage.get(key);
      if (!challenge || challenge.expires <= Date.now()) {
        return json({ error: "Challenge expired or already used" }, 401);
      }
      await storage.delete(key);
      const url = new URL("https://sessionserver.mojang.com/session/minecraft/hasJoined");
      url.searchParams.set("username", challenge.username);
      url.searchParams.set("serverId", challenge.serverId);
      let response;
      try {
        response = await fetch(url, { signal: AbortSignal.timeout(10_000) });
      } catch (error) {
        console.error("Minecraft session server unavailable", error);
        return json({ error: "Minecraft session server unavailable; start a new challenge" }, 503);
      }
      if (response.status === 204) {
        return json({ error: "Minecraft account verification failed; start a new challenge" }, 401);
      }
      if (!response.ok) {
        console.error("Minecraft session server returned", response.status);
        return json({ error: "Minecraft session server unavailable; start a new challenge" }, 503);
      }
      const profile = await response.json();
      if (typeof profile.id !== "string" || !UUID.test(profile.id) ||
          typeof profile.name !== "string" ||
          profile.name.toLowerCase() !== challenge.username.toLowerCase()) {
        return json({ error: "Invalid Minecraft session response" }, 502);
      }
      const token = randomHex(32);
      const tokenHash = await digest(token);
      const session = {
        tokenHash,
        expires: Date.now() + PRESENCE_MS,
      };
      const registered = await storage.transaction(async txn => {
        if (await txn.get("migration:frozen") === true) return false;
        await txn.put("badge:" + profile.id, true);
        await txn.put("auth:" + profile.id + ":" + tokenHash, session);
        await txn.put("session:" + profile.id, session);
        return true;
      });
      if (!registered) return json({ error: "Registrations temporarily unavailable" }, 503);
      await this.scheduleCleanup();
      return json({ uuid: profile.id, token, expiresInSeconds: PRESENCE_MS / 1000 });
    }

    if (typeof data.uuid !== "string" || !UUID.test(data.uuid) ||
        typeof data.token !== "string" || !TOKEN.test(data.token)) {
      return json({ error: "Invalid credentials" }, 401);
    }
    const tokenHash = await digest(data.token);
    const sessionKey = "auth:" + data.uuid + ":" + tokenHash;
    const session = await storage.get(sessionKey);
    if (!session || session.expires <= Date.now() || session.tokenHash !== tokenHash) {
      return json({ error: "Session expired or invalid" }, 401);
    }

    if (path === "/heartbeat") {
      session.expires = Date.now() + PRESENCE_MS;
      await storage.put(sessionKey, session);
      await storage.put("session:" + data.uuid, session);
      await this.scheduleCleanup();
      return json({ expiresInSeconds: PRESENCE_MS / 1000 });
    }
    if (path === "/end") {
      await storage.delete(sessionKey);
      const latest = await storage.get("session:" + data.uuid);
      if (latest?.tokenHash === tokenHash) await storage.delete("session:" + data.uuid);
      return json({ ended: true });
    }
    if (path === "/redeem") {
      if (typeof data.code !== "string" || !BADGE_CODE.test(data.code))
        return json({ error: "Invalid code format" }, 400);
      const unc = this.env.UNC_BADGE_CODE;
      const admin = this.env.ADMIN_BADGE_CODE;
      if (typeof unc !== "string" || !BADGE_CODE.test(unc) ||
          typeof admin !== "string" || !BADGE_CODE.test(admin))
        return json({ error: "Badge codes are not configured" }, 503);
      const encode = value => new TextEncoder().encode(value);
      const [inputHash, uncHash, adminHash] = await Promise.all(
        [data.code, unc, admin].map(value => crypto.subtle.digest("SHA-256", encode(value))));
      if (crypto.subtle.timingSafeEqual(uncHash, adminHash))
        return json({ error: "Badge codes must be different" }, 503);
      const isUnc = crypto.subtle.timingSafeEqual(inputHash, uncHash);
      const isAdmin = crypto.subtle.timingSafeEqual(inputHash, adminHash);
      const result = await storage.transaction(async txn => {
        if (await txn.get("migration:frozen") === true) return "frozen";
        const key = "redeem-rate:" + data.uuid;
        const now = Date.now();
        let rate = await txn.get(key);
        if (!rate || rate.expires <= now) rate = { attempts: 0, expires: now + REDEEM_WINDOW_MS };
        if (rate.attempts >= REDEEM_LIMIT) return "limited";
        rate.attempts++;
        await txn.put(key, rate);
        if (!isUnc && !isAdmin) return "invalid";
        const badgeKey = "special:" + data.uuid;
        const current = await txn.get(badgeKey) || {};
        if (isUnc) current.unc = true;
        if (isAdmin) current.admin = true;
        await txn.put(badgeKey, current);
        return isUnc ? "unc" : "admin";
      });
      await this.scheduleCleanup();
      if (result === "frozen") return json({ error: "Registrations temporarily unavailable" }, 503);
      if (result === "limited") return json({ error: "Too many attempts" }, 429);
      if (result === "invalid") return json({ error: "Invalid code" }, 403);
      return json({ badge: result });
    }
    if (path === "/status") {
      if (!Array.isArray(data.players) || data.players.length > 64 ||
          data.players.some(id => typeof id !== "string" || !UUID.test(id))) {
        return json({ error: "Invalid player UUIDs" }, 400);
      }
      const entries = await storage.get(data.players.map(id => "session:" + id));
      const badges = await storage.get(data.players.map(id => "badge:" + id));
      const specialEntries = await storage.get(data.players.map(id => "special:" + id));
      const now = Date.now();
      const online = data.players.filter(id => entries.get("session:" + id)?.expires > now);
      const registered = data.players.filter(id => badges.get("badge:" + id) === true);
      const special = {};
      for (const id of registered) {
        const item = specialEntries.get("special:" + id);
        if (item?.unc === true || item?.admin === true)
          special[id] = { unc: item.unc === true, admin: item.admin === true };
      }
      return json({ online, registered, special });
    }
    return json({ error: "Not found" }, 404);
  }

  async scheduleCleanup() {
    if (await this.ctx.storage.getAlarm() === null) {
      await this.ctx.storage.setAlarm(Date.now() + CLEANUP_MS);
    }
  }

  async alarm() {
    const storage = this.ctx.storage;
    const now = Date.now();
    let remaining = false;
    for (const prefix of ["challenge:", "session:", "auth:", "redeem-rate:"]) {
      const entries = await storage.list({ prefix, limit: 1000 });
      const expired = [];
      for (const [key, value] of entries) {
        if (value.expires <= now) expired.push(key);
        else remaining = true;
      }
      if (expired.length) await storage.delete(expired);
      if (entries.size === 1000) remaining = true;
    }
    if (remaining) await storage.setAlarm(now + CLEANUP_MS);
  }
}

export class MyDurableObject extends DurableObject {
  async sayHello() {
    return this.ctx.storage.sql.exec("SELECT 'Hello, World!' as greeting").one().greeting;
  }
}
