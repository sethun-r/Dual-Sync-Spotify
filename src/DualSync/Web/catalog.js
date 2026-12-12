"use strict";

// Stable ordering is shared by the on-screen list, Play all and Queue all.
const Catalog = (() => {
  const compare = new Intl.Collator(undefined, { numeric: true, sensitivity: "base" });
  const kind = (item) => (typeof item.duration === "number" ? "track" : "playlist");
  const key = (item) => kind(item) + ":" + item.id;
  const clean = (s) =>
    String(s ?? "")
      .normalize("NFD")
      .replace(/\p{M}/gu, "")
      .toLocaleLowerCase();
  function filter(items, query) {
    const words = clean(query).trim().split(/\s+/);
    return items.filter((item) => {
      const text = clean([item.title, item.artist, item.owner, item.album].filter(Boolean).join(" "));
      return words.every((word) => text.includes(word));
    });
  }
  function order(items, field, reversed, pins, groupPins = true) {
    const pinned = pins instanceof Set ? pins : new Set(pins.map(key));
    const dir = reversed ? -1 : 1;
    return items
      .map((item, index) => ({ item, index }))
      .sort((a, b) => {
        if (groupPins) {
          const byPin = Number(pinned.has(key(b.item))) - Number(pinned.has(key(a.item)));
          if (byPin) return byPin;
        }
        if (field === "original") return dir * (a.index - b.index);
        const x = a.item[field],
          y = b.item[field];
        if (x == null || y == null) return Number(x == null) - Number(y == null);
        if (field === "addedAt") return dir * (Date.parse(x) - Date.parse(y));
        if (typeof x === "number") return dir * (x - y);
        return dir * compare.compare(x, y);
      })
      .map(({ item }) => item);
  }
  function readPins(storage, slot) {
    const value = JSON.parse(storage.getItem(slot) || "[]");
    if (!Array.isArray(value)) throw Error("Cannot read the saved pins.");
    return value.filter(
      (item) => item && typeof item.title === "string" && /^[a-zA-Z0-9]{22}$/.test(item.id),
    );
  }
  function toggle(pins, item) {
    const rest = pins.filter((p) => key(p) !== key(item));
    return rest.length === pins.length ? [item, ...pins] : rest;
  }
  return { kind, key, filter, order, readPins, toggle };
})();
if (typeof module !== "undefined") module.exports = Catalog;
