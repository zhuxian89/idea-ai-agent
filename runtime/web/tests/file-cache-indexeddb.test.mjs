import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import vm from "node:vm";
import { test } from "node:test";
import ts from "typescript";
import { IDBFactory, IDBKeyRange, IDBObjectStore } from "fake-indexeddb";

const DB_NAME = "mindfs-file-cache";
const source = ts.transpileModule(readFileSync("src/services/file.ts", "utf8"), {
  compilerOptions: { module: ts.ModuleKind.CommonJS, target: ts.ScriptTarget.ES2020 },
}).outputText + "\nexports.__MemoryFileCache = MemoryFileCache;";

function payload(path, content = path) {
  return { root: "root", path, name: path, content, encoding: "utf-8", size: content.length, truncated: false };
}

function load(indexedDB, { fetch, localStorage } = {}) {
  const exports = {};
  vm.runInNewContext(source, {
    exports, URL, URLSearchParams, AbortController, TextEncoder, console, Infinity,
    IDBKeyRange,
    window: {
      location: { pathname: "/", origin: "http://local.test" },
      indexedDB, localStorage, setTimeout, clearTimeout,
    },
    fetch: fetch || (async (url) => {
      const path = new URL(url, "http://local.test").searchParams.get("path");
      return { ok: true, status: 200, json: async () => ({ file: payload(path) }) };
    }),
    require: (name) => {
      if (name === "./base") return { appURL: (path, params) => `${path}?${params}` };
      if (name === "./e2ee") return { e2eeService: { isRequired: () => false, parseProtectedJSONResponse: (r) => r.json() } };
      throw new Error(name);
    },
  });
  return exports;
}

function request(req) {
  return new Promise((resolve, reject) => {
    req.onsuccess = () => resolve(req.result);
    req.onerror = () => reject(req.error);
  });
}

async function openV1(indexedDB, records) {
  const db = await new Promise((resolve, reject) => {
    const open = indexedDB.open(DB_NAME, 1);
    open.onupgradeneeded = () => {
      const store = open.result.createObjectStore("files", { keyPath: "key" });
      store.createIndex("touchedAt", "touchedAt", { unique: false });
    };
    open.onsuccess = () => resolve(open.result);
    open.onerror = () => reject(open.error);
  });
  const tx = db.transaction("files", "readwrite");
  for (const record of records) tx.objectStore("files").put(record);
  await new Promise((resolve) => { tx.oncomplete = resolve; });
  db.close();
}

function record(path, readMode, cursor, touchedAt) {
  return {
    type: "file", key: [ "root", path, readMode, String(cursor) ].join("::"),
    rootId: "root", path, readMode, cursor, touchedAt, file: payload(path),
  };
}

async function keys(indexedDB) {
  const db = await new Promise((resolve) => {
    const open = indexedDB.open(DB_NAME);
    open.onsuccess = () => resolve(open.result);
  });
  const stored = await request(db.transaction("files").objectStore("files").getAllKeys());
  const version = db.version;
  const indexes = [...db.transaction("files").objectStore("files").indexNames];
  db.close();
  return { stored: stored.sort(), version, indexes };
}

async function settle(check) {
  for (let i = 0; i < 100; i += 1) {
    if (await check()) return;
    await new Promise((resolve) => setTimeout(resolve, 20));
  }
  assert.fail("cache did not settle");
}

function forbidFullScan(t) {
  const original = IDBObjectStore.prototype.getAll;
  let scans = 0;
  IDBObjectStore.prototype.getAll = function (...args) { scans++; return original.apply(this, args); };
  t.after(() => {
    IDBObjectStore.prototype.getAll = original;
    assert.equal(scans, 0, "cache cleanup must not read every record");
  });
}

test("a version 1 cache database upgrades in place and keeps its records", async () => {
  const indexedDB = new IDBFactory();
  await openV1(indexedDB, [record("a.ts", "incremental", 0, 1), record("b.ts", "incremental", 0, 2)]);
  const client = load(indexedDB);
  assert.equal((await client.getCachedFile({ rootId: "root", path: "a.ts" })).content, "a.ts");
  const { stored, version, indexes } = await keys(indexedDB);
  assert.equal(version, 2);
  assert.deepEqual(stored, ["root::a.ts::incremental::0", "root::b.ts::incremental::0"]);
  assert.deepEqual(indexes.sort(), ["rootId", "rootPath", "touchedAt"]);
  // A second open after the upgrade must not fail or change the stored records.
  assert.equal((await load(indexedDB).getCachedFile({ rootId: "root", path: "b.ts" })).content, "b.ts");
});

test("invalidating one file removes only its exact path and never scans every record", async (t) => {
  forbidFullScan(t);
  const indexedDB = new IDBFactory();
  await openV1(indexedDB, [
    record("a", "incremental", 0, 1),
    record("a", "full", 0, 2),
    record("a::x", "incremental", 0, 3),
    record("b", "incremental", 0, 4),
  ]);
  const client = load(indexedDB);
  await client.getCachedFile({ rootId: "root", path: "b" });
  client.invalidateFileCache("root", "a");
  await settle(async () => (await keys(indexedDB)).stored.length === 2);
  assert.deepEqual((await keys(indexedDB)).stored, ["root::a::x::incremental::0", "root::b::incremental::0"]);
});

test("clearing a root keeps other roots", async (t) => {
  forbidFullScan(t);
  const indexedDB = new IDBFactory();
  await openV1(indexedDB, [record("a", "incremental", 0, 1), { ...record("a", "incremental", 0, 2), key: "other::a::incremental::0", rootId: "other" }]);
  const client = load(indexedDB);
  client.clearFileCacheForRoot("root");
  await settle(async () => (await keys(indexedDB)).stored.length === 1);
  assert.deepEqual((await keys(indexedDB)).stored, ["other::a::incremental::0"]);
});

test("saving a new read drops older reads of the same file and prunes only the oldest records", async (t) => {
  forbidFullScan(t);
  const indexedDB = new IDBFactory();
  const stale = Array.from({ length: 200 }, (_, i) => record(`old-${i}`, "incremental", 0, 100 + i));
  stale.push(record("same.ts", "full", 0, 1));
  await openV1(indexedDB, stale);
  const client = load(indexedDB);
  await client.fetchFile({ rootId: "root", path: "same.ts", readMode: "incremental" });
  await settle(async () => (await keys(indexedDB)).stored.length === 200);
  const { stored } = await keys(indexedDB);
  assert.ok(!stored.includes("root::same.ts::full::0"), "older read of the same file is removed");
  assert.ok(stored.includes("root::same.ts::incremental::0"), "the new read is kept");
  assert.ok(!stored.includes("root::old-0::incremental::0"), "the oldest record is evicted first");
  assert.ok(stored.includes("root::old-199::incremental::0"));
});

test("memory cache evicts the least recently used file once the budget is spent", () => {
  const { __MemoryFileCache: MemoryFileCache } = load(new IDBFactory());
  const cache = new MemoryFileCache();
  const big = (name) => payload(name, "x".repeat(3 * 1024 * 1024));
  const put = (name, file = big(name)) => cache.set(name, "root", name, file);
  put("a");
  put("b");
  cache.get("a");
  put("c");
  assert.equal(cache.get("b"), null);
  assert.ok(cache.get("a") && cache.get("c"));
  put("huge", payload("huge", "x".repeat(9 * 1024 * 1024)));
  assert.equal(cache.get("huge"), null, "a single file over the budget is not kept decoded");
  cache.delete("a");
  put("d");
  put("e");
  assert.equal(cache.get("c"), null);
  assert.ok(cache.get("d") && cache.get("e"));
});

test("concurrent reads of one path leave one complete cached variant", async () => {
  const indexedDB = new IDBFactory();
  const client = load(indexedDB);
  await Promise.all(["full", "incremental"].map(readMode => client.fetchFile({ rootId: "root", path: "same", readMode })));
  const { stored } = await keys(indexedDB);
  assert.equal(stored.length, 1);
  const readMode = stored[0].includes("::full::") ? "full" : "incremental";
  assert.equal((await load(indexedDB).getCachedFile({ rootId: "root", path: "same", readMode })).content, "same");
});

test("a v1 tab blocking the upgrade doesn't block preview and storage recovers when it closes", {timeout: 5000}, async () => {
  const indexedDB = new IDBFactory();
  await openV1(indexedDB, ["old", "changed", "new"].map(path => record(path, "incremental", 0, 1)));
  const oldTab = await request(indexedDB.open(DB_NAME, 1));
  const client = load(indexedDB);
  try {
    assert.equal((await client.fetchFile({ rootId: "root", path: "new" })).content, "new");
    client.invalidateFileCache("root", "changed");
  } finally {
    oldTab.close();
  }
  await settle(async () => (await keys(indexedDB)).version === 2);
  assert.equal((await client.getCachedFile({ rootId: "root", path: "old" })).content, "old");
  assert.deepEqual((await keys(indexedDB)).stored, ["root::old::incremental::0"]);
});

test("localStorage fallback invalidates exact siblings and skips reading unrelated bodies below the limit", async () => {
  const records = new Map();
  const reads = [];
  const localStorage = {
    get length() { return records.size; },
    key: i => [...records.keys()][i],
    getItem: key => { reads.push(key); return records.get(key) ?? null; },
    setItem: (key, value) => records.set(key, value),
    removeItem: key => records.delete(key),
  };
  const client = load(undefined, { localStorage });
  const params = { rootId: "root", path: "a" };
  await client.fetchFile({ ...params, path: "unrelated" });
  reads.length = 0;
  await client.fetchFile({ ...params, path: "a::x" });
  await client.fetchFile(params);
  await client.fetchFile({ ...params, readMode: "full" });
  assert.ok(reads.every(key => !key.includes("unrelated")));
  const cold = load(undefined, { localStorage });
  assert.equal(await cold.getCachedFile(params), null);
  assert.equal((await cold.getCachedFile({ ...params, readMode: "full" })).content, "a");
  cold.invalidateFileCache("root", "a");
  assert.equal(await cold.getCachedFile({ ...params, readMode: "full" }), null);
  assert.equal((await cold.getCachedFile({ ...params, path: "a::x" })).content, "a::x");
});
