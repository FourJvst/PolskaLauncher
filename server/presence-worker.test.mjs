import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import { timingSafeEqual } from "node:crypto";

const source = (await readFile(new URL("./presence-worker.js", import.meta.url), "utf8"))
  .replace('import { DurableObject } from "cloudflare:workers";',
    "class DurableObject { constructor(ctx, env) { this.ctx = ctx; this.env = env; } }");
crypto.subtle.timingSafeEqual = (a, b) => timingSafeEqual(Buffer.from(a), Buffer.from(b));
const { Presence } = await import("data:text/javascript;base64," + Buffer.from(source).toString("base64"));
const data = new Map();
let alarm = null;
const storage = {
  async get(key) {
    if (Array.isArray(key)) return new Map(key.filter(k => data.has(k)).map(k => [k, structuredClone(data.get(k))]));
    return structuredClone(data.get(key));
  },
  async put(key, value) { data.set(key, structuredClone(value)); },
  async transaction(callback) { return callback(this); },
  async delete(key) { for (const k of Array.isArray(key) ? key : [key]) data.delete(k); },
  async getAlarm() { return alarm; },
  async setAlarm(value) { alarm = value; },
  async list({ prefix, limit, startAfter }) {
    return new Map([...data].filter(([key]) => key.startsWith(prefix) && (!startAfter || key > startAfter))
      .sort(([a], [b]) => a.localeCompare(b)).slice(0, limit));
  }
};
const uncCode = "U".repeat(32);
const adminCode = "A".repeat(32);
const migrationSecret = "M".repeat(48);
const object = new Presence({ storage }, { UNC_BADGE_CODE: uncCode, ADMIN_BADGE_CODE: adminCode, MIGRATION_SECRET: migrationSecret });
const uuid = "0123456789abcdef0123456789abcdef";
const absent = "fedcba9876543210fedcba9876543210";
globalThis.fetch = async url => {
  assert.equal(new URL(url).hostname, "sessionserver.mojang.com");
  const name = new URL(url).searchParams.get("username");
  return Response.json({ id: name === "Example" ? uuid : absent, name });
};
async function post(path, value, secret) {
  const headers = { "content-type": "application/json" };
  if (secret) headers.authorization = "Bearer " + secret;
  const response = await object.fetch(new Request("https://local.test" + path, {
    method: "POST", body: JSON.stringify(value), headers
  }));
  return { status: response.status, body: await response.json() };
}
async function verify(name = "Example") {
  const challenge = await post("/challenge", { username: name });
  assert.equal(challenge.status, 200);
  const verified = await post("/verify", { ticket: challenge.body.ticket });
  assert.equal(verified.status, 200);
  assert.equal((await post("/verify", { ticket: challenge.body.ticket })).status, 401);
  return verified.body;
}
assert.equal((await post("/status", { uuid, token: "0".repeat(64), players: [uuid] })).status, 401);
assert.equal(data.has("badge:" + uuid), false);
const first = await verify();
const second = await verify();
assert.equal(data.get("badge:" + uuid), true);
for (const session of [first, second]) {
  const result = await post("/status", { uuid, token: session.token, players: [uuid, absent] });
  assert.equal(result.status, 200);
  assert.deepEqual(result.body.registered, [uuid]);
  assert.equal((await post("/heartbeat", { uuid, token: session.token })).status, 200);
}
assert.equal((await post("/status", { uuid, token: first.token, players: ["invalid"] })).status, 400);
assert.equal((await post("/end", { uuid, token: first.token })).status, 200);
assert.equal((await post("/status", { uuid, token: first.token, players: [uuid] })).status, 401);
assert.equal((await post("/status", { uuid, token: second.token, players: [uuid] })).status, 200);
assert.equal((await post("/redeem", { uuid, token: "0".repeat(64), code: uncCode })).status, 401);
assert.equal((await post("/redeem", { uuid, token: second.token, code: "short" })).status, 400);
assert.equal((await post("/redeem", { uuid, token: second.token, code: uncCode })).body.badge, "unc");
assert.equal((await post("/redeem", { uuid, token: second.token, code: adminCode })).body.badge, "admin");
assert.equal(JSON.stringify([...data]).includes(uncCode), false);
assert.equal(JSON.stringify([...data]).includes(adminCode), false);
const third = await verify("OtherPlayer");
assert.equal((await post("/redeem", { uuid: absent, token: third.token, code: uncCode })).body.badge, "unc");
let statuses = await post("/status", { uuid, token: second.token, players: [uuid, absent] });
assert.deepEqual(statuses.body.special[uuid], { unc: true, admin: true });
assert.deepEqual(statuses.body.special[absent], { unc: true, admin: false });
for (let i = 0; i < 4; i++)
  assert.equal((await post("/redeem", { uuid: absent, token: third.token, code: "X".repeat(32) })).status, 403);
assert.equal((await post("/redeem", { uuid: absent, token: third.token, code: adminCode })).status, 429);
const unsafeConfig = new Presence({ storage }, {
  UNC_BADGE_CODE: uncCode, ADMIN_BADGE_CODE: adminCode, MIGRATION_SECRET: uncCode
});
const unsafeResponse = await unsafeConfig.fetch(new Request("https://local.test/migration/freeze", {
  method: "POST", headers: { authorization: "Bearer " + uncCode }, body: "{}"
}));
assert.equal(unsafeResponse.status, 503);
assert.equal((await post("/migration/freeze", {}, "Z".repeat(48))).status, 401);
assert.equal((await post("/migration/export", {}, migrationSecret)).status, 409);
assert.equal((await post("/migration/freeze", {}, migrationSecret)).status, 200);
assert.equal((await post("/redeem", { uuid, token: second.token, code: uncCode })).status, 503);
const frozenChallenge = await post("/challenge", { username: "Example" });
assert.equal((await post("/verify", { ticket: frozenChallenge.body.ticket })).status, 503);
for (let i = 0; i < 70; i++) data.set("badge:" + i.toString(16).padStart(32, "0"), true);
let cursor = null, exported = [];
do {
  const page = await post("/migration/export", { cursor }, migrationSecret);
  assert.equal(page.status, 200);
  exported.push(...page.body.records);
  cursor = page.body.nextCursor;
} while (cursor);
assert.equal(exported.length, 72);
assert.equal(new Set(exported.map(record => record.uuid)).size, 72);
assert.deepEqual(exported.find(record => record.uuid === uuid), { uuid, unc: true, admin: true });
assert.equal((await post("/migration/unfreeze", {}, migrationSecret)).status, 200);
assert.equal((await post("/verify", { ticket: frozenChallenge.body.ticket })).status, 200);
for (const [key, value] of data) {
  if ((key.startsWith("session:") || key.startsWith("auth:")) && value.expires)
    data.set(key, { ...value, expires: 0 });
}
await object.alarm();
assert.equal(data.has("badge:" + uuid), true);
assert.deepEqual(data.get("special:" + uuid), { unc: true, admin: true });
console.log("Worker registration, protected badges, limits, authentication and persistence: passed.");
