import assert from "node:assert/strict";
import { check, migrate } from "./badge-migrate.mjs";

const records = Array.from({ length: 70 }, (_, i) => ({
  uuid: i.toString(16).padStart(32, "0"), unc: i === 1, admin: i === 2
}));
const calls = [];
const imported = [];
const send = async (side, path, body) => {
  calls.push([side, path]);
  if (path === "/migration/freeze") return { frozen: true };
  if (path === "/migration/unfreeze") return { frozen: false };
  if (path === "/migration/import") {
    assert.ok(body.records.length <= 32);
    imported.push(...body.records);
    return { imported: body.records.length };
  }
  if (path === "/migration/export")
    return body.cursor === null
      ? { records: records.slice(0, 64), nextCursor: records[63].uuid }
      : { records: records.slice(64), nextCursor: null };
  throw new Error("Unexpected request");
};
await check(async (side, path, body, expectUnfrozen) => {
  if (side === "destination") {
    assert.equal(path, "/migration/import");
    assert.deepEqual(body, { records: [] });
    return { imported: 0 };
  }
  assert.equal(path, "/migration/export");
  assert.equal(expectUnfrozen, true);
  return { notFrozen: true };
});
await assert.rejects(() => check(async side => side === "destination"
  ? { imported: 0 } : { notFrozen: false }), /Quelle ist nicht im erwarteten Zustand/);
assert.equal(await migrate(send), 70);
assert.deepEqual(imported, records);
assert.equal(calls[0][1], "/migration/import");
assert.equal(calls[1][1], "/migration/freeze");
assert.equal(calls.some(([, path]) => path === "/migration/unfreeze"), false);

let unfrozen = false, importCount = 0;
const failing = async (side, path, body) => {
  if (path === "/migration/import" && ++importCount > 1) throw new Error("Failed import");
  if (path === "/migration/unfreeze") unfrozen = true;
  return send(side, path, body);
};
await assert.rejects(() => migrate(failing), /Failed import/);
assert.equal(unfrozen, true);

let frozenOnInvalidDestination = false;
await assert.rejects(() => migrate(async (_side, path) => {
  if (path === "/migration/freeze") frozenOnInvalidDestination = true;
  throw new Error("Destination unavailable");
}), /Destination unavailable/);
assert.equal(frozenOnInvalidDestination, false);
console.log("Migration batching, preservation and rollback: passed.");
