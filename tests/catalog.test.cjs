const { test } = require("node:test");
const assert = require("node:assert/strict");
const { key, order, toggle, filter, readPins } = require("../src/DualSync/Web/catalog.js");
const a = {
  title: "Track 11",
  id: "a".repeat(22),
  artist: "Émile",
  album: "Iris",
  duration: 98000,
  addedAt: "2025-12-01T10:00:00Z",
};
const b = {
  title: "Track 2",
  id: "b".repeat(22),
  artist: "Ava",
  album: "Noon",
  duration: 109000,
  addedAt: "2025-12-04T10:00:00Z",
};
const p = { title: "Playlist", id: a.id, owner: "Zoë", count: 7 };

test("Track pins and playlist pins with matching IDs stay separate", () => {
  const pins = toggle(toggle([], a), p);
  assert.deepEqual(pins, [p, a]);
  assert.deepEqual(toggle(pins, a), [p]);
  assert.deepEqual(toggle(pins, p), [a]);
});
test("Storage slots restore saved pins per account and ignore invalid rows", () => {
  const storage = new Map([["account1", JSON.stringify([p, a, null, { id: "..", title: "Bad" }])]]);
  assert.deepEqual(readPins({ getItem: (k) => storage.get(k) }, "account1"), [p, a]);
  assert.deepEqual(readPins({ getItem: (k) => storage.get(k) }, "account2"), []);
  assert.throws(() => readPins({ getItem: () => "{broken" }, "account1"));
});
test("Text filtering matches accents and multiple fields", () => {
  assert.deepEqual(filter([a, b, p], "IRIS emile"), [a]);
  assert.deepEqual(filter([a, b, p], "zoe"), [p]);
  assert.deepEqual(filter([a, b, p], "   "), [a, b, p]);
});
test("Pinned first preserves relevance within each group and does not reorder the source", () => {
  const original = [p, a, b];
  assert.deepEqual(order(original, "original", false, new Set([key(b)])), [b, p, a]);
  assert.deepEqual(order(original, "original", true, [a], false), [b, a, p]);
  assert.deepEqual(original, [p, a, b]);
});
test("Natural title, artist, album and duration ordering can be reversed", () => {
  for (const field of ["title", "artist", "album", "duration"]) {
    const ascending = ["title", "artist"].includes(field) ? [b, a] : [a, b];
    assert.deepEqual(order([a, b], field, false, []), ascending);
    assert.deepEqual(order([a, b], field, true, []), [...ascending].reverse());
  }
});
test("Date, playlist owner and size sorting keep missing values last", () => {
  const q = { title: "Second", owner: "Amy", count: 12 };
  assert.deepEqual(order([p, a, b], "addedAt", true, []), [b, a, p]);
  assert.deepEqual(order([p, q], "owner", false, []), [q, p]);
  assert.deepEqual(order([p, q], "count", true, []), [q, p]);
});
