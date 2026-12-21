import { pathToFileURL } from "node:url";

const source = "https://polskalauncher-presence.fourjusttwitch.workers.dev";
const codePattern = /^[a-zA-Z0-9_-]{32,128}$/;
const uuidPattern = /^[a-f0-9]{32}$/;

export async function check(send) {
  const destination = await send("destination", "/migration/import", { records: [] });
  if (destination.imported !== 0) throw new Error("Zielprüfung fehlgeschlagen.");
  const sourceState = await send("source", "/migration/export", { cursor: null }, true);
  if (sourceState.notFrozen !== true) throw new Error("Quelle ist nicht im erwarteten Zustand.");
}

export async function migrate(send) {
  const check = await send("destination", "/migration/import", { records: [] });
  if (check.imported !== 0) throw new Error("Zielprüfung fehlgeschlagen.");

  let attemptedFreeze = false;
  try {
    attemptedFreeze = true;
    const frozen = await send("source", "/migration/freeze", {});
    if (frozen.frozen !== true) throw new Error("Quelle wurde nicht gesperrt.");
    let cursor = null;
    let imported = 0;
    const cursors = new Set();
    do {
      const page = await send("source", "/migration/export", { cursor });
      if (!Array.isArray(page.records) || page.records.length > 64 ||
          page.records.some(record => !record || !uuidPattern.test(record.uuid) ||
            typeof record.unc !== "boolean" || typeof record.admin !== "boolean") ||
          (page.nextCursor !== null && (typeof page.nextCursor !== "string" ||
            !uuidPattern.test(page.nextCursor) || cursors.has(page.nextCursor))))
        throw new Error("Quelle lieferte ungültige Migrationsdaten.");
      for (let i = 0; i < page.records.length; i += 32) {
        const records = page.records.slice(i, i + 32);
        const result = await send("destination", "/migration/import", { records });
        if (result.imported !== records.length) throw new Error("Ziel bestätigte nicht alle Einträge.");
        imported += records.length;
      }
      cursor = page.nextCursor;
      if (cursor) cursors.add(cursor);
    } while (cursor);
    return imported;
  } catch (error) {
    if (attemptedFreeze) {
      try {
        const result = await send("source", "/migration/unfreeze", {});
        if (result.frozen !== false) throw new Error("Ungültige Antwort.");
      } catch {
        throw new Error("Migration fehlgeschlagen; Quelle konnte nicht automatisch entsperrt werden. Bitte Quelle manuell entsperren.");
      }
    }
    throw error;
  }
}

function destinationUrl(value) {
  const url = new URL(value);
  if (url.protocol !== "https:" || !/^[a-z0-9][a-z0-9-]*\.onrender\.com$/.test(url.hostname) ||
      url.username || url.password || url.port || url.pathname !== "/" || url.search || url.hash)
    throw new Error("Ungültige Render-Adresse. Erwartet wird https://NAME.onrender.com.");
  return url.origin;
}

async function main() {
  const secret = process.env.MIGRATION_SECRET;
  if (!secret || !codePattern.test(secret))
    throw new Error("MIGRATION_SECRET fehlt oder hat ein ungültiges Format.");
  const target = destinationUrl(process.argv[2] || "");
  const send = async (side, path, body, expectUnfrozen = false) => {
    const response = await fetch((side === "source" ? source : target) + path, {
      method: "POST",
      headers: { "content-type": "application/json", authorization: "Bearer " + secret },
      body: JSON.stringify(body),
      redirect: "error",
      signal: AbortSignal.timeout(90_000)
    });
    if (expectUnfrozen && response.status === 409) {
      const result = await response.json();
      if (result.error === "Freeze registrations before exporting") return { notFrozen: true };
    }
    if (expectUnfrozen && response.ok)
      throw new Error("Quelle ist bereits gesperrt; Prüfung abgebrochen.");
    if (!response.ok) throw new Error(`${side === "source" ? "Quelle" : "Ziel"}: HTTP ${response.status}.`);
    return await response.json();
  };
  if (process.argv[3] === "--check" && process.argv.length === 4) {
    await check(send);
    console.log("Quelle und Ziel erreichbar; Schlüssel geprüft. Keine Daten übertragen oder gesperrt.");
    return;
  }
  if (process.argv[3] === "--unfreeze") {
    const result = await send("source", "/migration/unfreeze", {});
    if (result.frozen !== false) throw new Error("Quelle wurde nicht entsperrt.");
    console.log("Quelle wieder entsperrt.");
    return;
  }
  if (process.argv.length !== 3) throw new Error("Ungültige Argumente.");
  const count = await migrate(send);
  console.log(`${count} Badge-Zuordnungen übernommen. Die alte Registrierung bleibt bis zum Abschluss der Umstellung gesperrt.`);
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href)
  main().catch(error => {
    console.error("Migration:", error.message);
    process.exitCode = 1;
  });
