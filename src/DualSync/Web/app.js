"use strict";
const $ = (id) => document.getElementById(id);
const paths = {
  pin: "M15 3l6 6-3 1-5 5-1 5-8-8 5-1 5-5zM8 16l-5 5",
  playlist: "M3 5h16M3 10h9M3 15h6M17 17V9l4 1M17 17c0 4-6 5-6 1s6-5 6-1",
  listPlus: "M3 5h15M3 10h10M3 15h6M17 12v9m-4.5-4.5h9",
  left: "M14 5l-7 7 7 7",
  right: "M10 5l7 7-7 7",
  sort: "M3 5h18M3 12h12M3 19h6",
  arrow: "M12 20V4M5 11l7-7 7 7",
  radio:
    "M12 14a2 2 0 1 0 0-4 2 2 0 1 0 0 4M7.8 7.8a6 6 0 0 0 0 8.4m8.4 0a6 6 0 0 0 0-8.4M5 5a10 10 0 0 0 0 14m14 0a10 10 0 0 0 0-14",
  search: "M17 10a7 7 0 1 1-14 0 7 7 0 1 1 14 0m-2 5 6 6",
  queue: "M3 5h18M3 12h10M3 19h10M17 10l5 5-5 5Z",
  gear: "M9 4l.8-2h4.4l.8 2 2.4 1.4 2.1-.2 2.1 3.7-1.4 1.7v2.8l1.4 1.7-2.1 3.7-2.1-.2L15 20l-.8 2H9.8L9 20l-2.4-1.4-2.1.2-2.1-3.7 1.4-1.7v-2.8L2.4 8.9l2.1-3.7 2.1.2L9 4zM15.4 12a3.4 3.4 0 1 1-6.8 0 3.4 3.4 0 1 1 6.8 0",
  laptop: "M4 16V5h16v11zM2 19h20",
  exit: "M10 3H4v18h6m-1-9h12m-5-5 5 5-5 5",
  plus: "M5 12h14M12 5v14",
  copy: "M8 8h12v13H8zM4 16H3V3h12v1",
  pulse: "M2 12h4l3-9 5 18 3-9h5",
  note: "M9 17V5l11-2v12M9 17c0 4-7 5-7 1s7-5 7-1m11-2c0 4-7 5-7 1s7-5 7-1M9 9l11-2",
  play: "M6 3.6v16.8L20 12Z",
  pause: "M6 4h4v16H6zM14 4h4v16h-4z",
  prev: "M4 5h2v14H4zM19 5 8 12l11 7z",
  next: "M18 5h2v14h-2zM5 5l11 7-11 7z",
  sync: "M3 11a9 9 0 0 1 15-5l2 2m0-5v5h-5m6 5a9 9 0 0 1-15 5l-2-2m0 5v-5h5",
  remove: "M5 5l14 14M5 19 19 5",
};
function icon(name) {
  const ns = "http://www.w3.org/2000/svg",
    el = document.createElement("i");
  const svg = document.createElementNS(ns, "svg"),
    path = document.createElementNS(ns, "path");
  const fill = ["play", "prev", "next", "pause"].includes(name);
  for (const [k, v] of Object.entries({
    viewBox: "0 0 24 24",
    fill: fill ? "currentColor" : "none",
    stroke: "currentColor",
    "stroke-linecap": "round",
    "stroke-linejoin": "round",
    "stroke-width": fill ? 1 : 1.8,
    "aria-hidden": "true",
  }))
    svg.setAttribute(k, v);
  path.setAttribute("d", paths[name]);
  svg.append(path);
  el.append(svg);
  return el;
}
document.querySelectorAll("[data-icon]").forEach((el) => el.replaceWith(icon(el.dataset.icon)));
document.querySelectorAll("[data-page]").forEach((el) => {
  el.title = el.textContent.trim();
  el.setAttribute("aria-label", el.title);
});
function make(tag, cls = "", label = "") {
  const el = document.createElement(tag);
  el.className = cls;
  el.textContent = label;
  return el;
}
function button(title, graphic, fn) {
  const b = make("button");
  b.title = title;
  b.setAttribute("aria-label", title);
  b.append(icon(graphic));
  b.onclick = guard(fn);
  return b;
}
function show(id, yes) {
  if ($(id)) $(id).hidden = !yes;
}
function label(id, value) {
  $(id).textContent = value;
}
function go(page) {
  location.hash = page;
}
function navigate() {
  let page = location.hash.slice(1);
  if (!["room", "queue", "search", "settings"].includes(page)) page = "room";
  document.querySelectorAll("section").forEach((el) => (el.hidden = el.id !== page));
  document
    .querySelectorAll("[data-page]")
    .forEach((a) => a.classList.toggle("on", a.dataset.page === page));
  document.querySelector("main").scrollTop = 0;
  if (page === "search" && library.mode === "songs" && !library.detail && !library.rows.length)
    $("lookup").focus();
}
const key = document.querySelector("meta[name=key]").content;
let state,
  lastTick = 0,
  seeking = false,
  historyTracks = [],
  queue = [],
  sequence = null,
  lastRole,
  toastTimer,
  wifi = [],
  confirmAction;
let liveStamp = 0,
  deviceSignature = "",
  seatSignature = "",
  trackSignature = "",
  requestId = 0,
  busy = false;
const time = (ms) => Math.floor(ms / 60000) + ":" + String(Math.floor(ms / 1000) % 60).padStart(2, "0");
function notify(text) {
  clearTimeout(toastTimer);
  const toast = $("toast");
  if ($("modal").open) $("modal").append(toast);
  else document.body.append(toast);
  toast.textContent = text;
  show("toast", true);
  toastTimer = setTimeout(() => show("toast", false), 4500);
}
function guard(fn) {
  return async function (event) {
    event?.preventDefault();
    try {
      await fn(event);
    } catch (e) {
      notify(e.message);
    }
  };
}
async function api(endpoint, body, signal) {
  const options = {
    signal,
    method: body === undefined ? "GET" : "POST",
    headers: { "X-DualSync": key },
    cache: "no-store",
  };
  if (body !== undefined) {
    options.headers["Content-Type"] = "application/json";
    options.body = JSON.stringify(body);
  }
  const response = await fetch("/api/" + endpoint, options);
  if (response.status === 403) throw Error("Dual Sync restarted. Reload this window.");
  const text = await response.text();
  let data;
  try {
    data = text ? JSON.parse(text) : null;
  } catch {
    throw Error("Unable to complete that action.");
  }
  if (!response.ok) throw Error(data?.error || "Unable to complete that action.");
  return data;
}
async function tick() {
  const id = ++requestId,
    model = await api("state");
  if (id < liveStamp) return;
  liveStamp = id;
  state = model;
  lastTick = performance.now();
  render(model);
}
async function reloadWifi() {
  wifi = await api("wifi");
  const keep = $("adapters").value;
  $("adapters").replaceChildren(...wifi.map((w) => new Option(w.name + " · " + w.ip, w.ip)));
  if (!wifi.length) $("adapters").add(new Option("No Wi-Fi connection", ""));
  if (wifi.some((w) => w.ip === keep)) $("adapters").value = keep;
  label("network", wifi.length ? "Wi-Fi connected" : "Wi-Fi unavailable");
}
function address() {
  if (!$("adapters").value) throw Error("Connect to Wi-Fi, then refresh in Settings.");
  return $("adapters").value;
}
function playerRequired() {
  if (!state?.selected) {
    go("settings");
    notify(
      state?.signedIn ? "Select this computer as your player." : "Connect your Spotify account first.",
    );
    return true;
  }
  return false;
}
function lines(title, sub) {
  const div = make("div", "cut");
  div.append(make("b", "", title), make("small", "", sub));
  return div;
}
function device(name, detail, status, kind) {
  const row = make("div", "local");
  row.append(icon("laptop"), lines(name, detail), make("span", "state " + kind, status));
  return row;
}
const signedMs = (ms) => (ms > 0 ? "+" : "") + ms + " ms";
let trimKey, savingTrim = false;
function previewTrim(value) {
  $("trim").value = value;
  label("trimValue", signedMs(value));
  $("trim").setAttribute("aria-valuetext", signedMs(value));
  $("saveTrim").disabled = savingTrim || value === state.timing.trimMs;
  $("resetTrim").disabled = savingTrim || value === 0;
}
function renderTiming(s) {
  const host = s.room.role === "host",
    guest = s.room.role === "guest";
  show("playerTiming", !!s.selected);
  show("guestTiming", !!s.selected && !host);
  show("adjustLink", guest);
  if (!s.selected) {
    trimKey = null;
    return;
  }
  const { startMs, trimMs } = s.timing;
  label("startEstimate", startMs == null ? "Learning startup time" : "Estimated startup · " + startMs + " ms");
  label(
    "startHint",
    startMs == null
      ? "Play a song from Dual Sync to measure this player."
      : guest
        ? "Guest timing adjustment · " + signedMs(trimMs)
        : "Dual Sync gives slower players a head start on the next song.",
  );
  // Background state polls must not move a slider someone is still adjusting.
  const key = JSON.stringify([s.session, s.selected.id, trimMs, host]);
  if (trimKey !== key) {
    trimKey = key;
    previewTrim(trimMs);
  }
}
function songLink(t) {
  const link = make("a", "local");
  link.href = "https://open.spotify.com/track/" + encodeURIComponent(t.id);
  link.target = "_blank";
  link.rel = "noopener";
  link.title = "Open " + t.title + " in Spotify";
  if (t.cover && t.cover.startsWith("https://i.scdn.co/image/")) {
    const art = make("img", "cover");
    art.alt = "";
    art.loading = "lazy";
    art.src = t.cover;
    link.append(art);
  } else {
    const art = make("div", "placeholder");
    art.append(icon("note"));
    link.append(art);
  }
  link.append(lines(t.title, t.artist));
  return link;
}
function render(s) {
  const r = s.room,
    host = r.role === "host",
    idle = r.role === "idle",
    guest = r.role === "guest";
  library.account(s);
  if (r.role !== lastRole) {
    lastRole = r.role;
    if (!host) sequence = null;
    library.draw();
    renderQueue();
  }
  label("machine", s.computer);
  label("identity", s.selected?.name || (s.signedIn ? "Select player" : "Connect Spotify"));
  label("connection", s.signedIn ? "Connected" : "Disconnected");
  if (!s.signedIn && s.clientId && !$("clientId").value) $("clientId").value = s.clientId;
  show("login", !s.signedIn);
  show("signed", s.signedIn);
  const devices = JSON.stringify([s.outputs, s.selected]);
  if (devices !== deviceSignature) {
    deviceSignature = devices;
    $("players").replaceChildren(
      ...s.outputs.map((p) => new Option(p.name + (p.active ? " · Active" : ""), p.id)),
    );
    if (s.selected) $("players").value = s.selected.id;
    if (!s.outputs.length) $("players").add(new Option("No computers found", ""));
  }
  $("select").disabled = !idle || !s.outputs.length;
  $("players").disabled = !idle;
  $("follow").checked = s.autoSync;
  renderTiming(s);
  const issue = s.problem || r.notice;
  show("warning", !!issue);
  $("warning").querySelector("span").textContent = issue || "";
  show("dismiss", !!s.problem);
  label("role", idle ? "Wi-Fi listening" : host ? "Hosting on Wi-Fi" : "Guest on Wi-Fi");
  label("title", idle ? "Listen together" : host ? "Your room" : r.ended ? "Room ended" : r.ready ? "Connected" : "Connecting…");
  label(
    "description",
    idle
      ? "One song, multiple laptops. Each plays through its own Spotify account."
      : host
        ? "Share this code with the laptops joining your room."
        : r.ready
          ? "Playback follows the host. Use Spotify on this laptop to adjust volume."
          : r.ended ? "Leave this room to start or join another one." : "Waiting for the host at " + r.address + ".",
  );
  show("invite", host);
  show("idleBtns", idle);
  show("liveBtns", !idle);
  show("pick", host);
  if (host) {
    $("copyCode").querySelector("span").textContent = r.code.match(/.{1,4}/g).join("-");
    label("ip", "Host IP " + r.address);
  }
  label("leave", host ? "End room" : "Leave room");
  label("delay", r.delay);
  $("delay").parentElement.classList.toggle("slow", r.delay === 500);
  label(
    "timingText",
    r.delay === 500
      ? "Using extra time because Wi-Fi is slow, unstable or still being measured."
      : "Uses 500 ms if a laptop’s ping exceeds 30 ms or Wi-Fi becomes unstable.",
  );
  const stamp = JSON.stringify([r.peers, r.role, s.computer, s.selected]);
  if (stamp !== seatSignature) {
    seatSignature = stamp;
    label("peerCount", String(r.peers.length + 1));
    $("seats").replaceChildren(
      device(
        s.computer,
        host ? "This laptop · Host" : guest ? "This laptop · Guest" : "This laptop",
        s.selected ? "Ready" : "Setup needed",
        s.selected ? "ok" : "",
      ),
    );
    for (const p of r.peers) {
      const row = device(
        p.name,
        p.ip + (p.ping === null ? "" : " · " + p.ping + " ms"),
        p.status,
        p.ready && p.status === "Connected" ? "ok" : "warn",
      );
      if (host && p.ready && p.advanceMs != null) {
        const detail = p.advanceMs === 0
          ? "Next Play · Same time as host"
          : "Next Play · " + Math.abs(p.advanceMs) + " ms " + (p.advanceMs > 0 ? "earlier" : "later");
        row.querySelector(".cut").append(make("small", "advance", detail));
      }
      $("seats").append(row);
    }
    const note = $("peerNote");
    note.replaceChildren();
    if (!s.selected) {
      const link = make("button", "", s.signedIn ? "Select this player" : "Connect Spotify");
      link.onclick = () => go("settings");
      note.append(link, document.createTextNode(" to get started."));
    } else
      note.textContent = idle
        ? "Start a room or join another laptop on your Wi-Fi."
        : host && !r.peers.length
          ? "Waiting for other laptops to join over Wi-Fi."
          : guest
            ? "Playback controls are on the host."
            : "Play times are compared with the host for the next song.";
  }
  const current = JSON.stringify([s.current, s.running, host, guest]);
  if (current !== trackSignature) {
    trackSignature = current;
    const t = s.current;
    if (t) $("playing").replaceChildren(songLink(t));
    else {
      const tile = make("div", "placeholder");
      tile.append(icon("note"));
      $("playing").replaceChildren(tile, lines("No song selected", "Spotify"));
    }
    label("length", time(t?.duration || 0));
    $("seek").max = Math.max(1, t?.duration || 1);
    const kind = s.running ? "pause" : "play";
    $("play").replaceChildren(icon(kind));
    $("play").title = s.running ? "Pause" : "Play";
    $("play").setAttribute("aria-label", $("play").title);
    renderQueue();
  }
  $("seek").disabled = !host || !s.current;
  $("resync").disabled = !host || !r.peers.length || !s.current || !r.ready;
  $("play").disabled = guest || busy || (host && !r.ready);
  progress();
}
function progress() {
  if (!state || seeking || !$("seek")) return;
  const position = Math.max(
    0,
    Math.min(
      state.current?.duration || 0,
      state.position + (state.running ? performance.now() - lastTick : 0),
    ),
  );
  $("seek").value = position;
  $("seek").style.setProperty("--pos", (100 * position) / Number($("seek").max) + "%");
  label("elapsed", time(position));
  advance(position);
}
function renderQueue() {
  $("qCount").textContent = queue.length || "";
  show("emptyQueue", !queue.length);
  show("clear", !!queue.length);
  if (!sequence?.songs.has(queue[0])) sequence = null;
  label(
    "queueHint",
    sequence
      ? "Play all is on. Keep this window open to advance through the selected songs."
      : "Use Next to play a queued song. The queue clears when you close this window.",
  );
  $("queueRows").replaceChildren(...queue.map((item, index) => library.songRow(item, index, true)));
  $("next").disabled = !queue.length || state?.room.role !== "host";
  $("back").disabled = state?.room.role !== "host" || (!historyTracks.length && !state?.current);
}

// Only advance the songs selected by Play all. Separate queue entries (including
// duplicate track IDs) keep their manual behavior even if the list is edited.
async function playCollection(songs) {
  if (!songs.length || playerRequired()) return;
  if (state.room.role === "idle") {
    confirmBox(
      "Start a room?",
      "Start a Wi-Fi room and play " + songs.length + " songs in the order shown.",
      "Start and play",
      async () => {
        await start();
        await playCollection(songs);
      },
    );
    return;
  }
  const [first, ...rest] = songs;
  if (!(await playTrack(first))) return;
  const entries = rest.map((song) => ({ ...song }));
  queue = entries.concat(queue);
  sequence = { id: first.id, songs: new Set(entries), observed: false, started: performance.now() };
  renderQueue();
  notify("Playing " + songs.length + (songs.length === 1 ? " song." : " songs in the order shown."));
}

function advance(position) {
  if (
    !sequence ||
    busy ||
    state.room.role !== "host" ||
    !state.room.ready ||
    state.pending ||
    !queue.length
  )
    return;
  const lostTrack =
    state.current?.id !== sequence.id &&
    (sequence.observed || performance.now() - sequence.started > 15000);
  if (state.problem || lostTrack) {
    sequence = null;
    renderQueue();
    return;
  }
  if (state.current?.id !== sequence.id || !state.running) return;
  sequence.observed = true;
  if (position < state.current.duration - state.room.delay || performance.now() - lastTick > 15000)
    return;
  playTrack(queue[0], true, 0).catch((e) => {
    sequence = null;
    renderQueue();
    notify(e.message);
  });
}
async function command(text, id = state.current?.id, position = 0) {
  if (busy) throw Error("A playback command is already scheduled.");
  if (state.room.role !== "host") throw Error("Start a room first to control playback.");
  busy = true;
  try {
    const result = await api("command", { text, id, position });
    if (text === "sync") notify("Sent the host position to connected laptops.");
    await new Promise((resolve) => setTimeout(resolve, result.countdown + 200));
    await tick();
  } finally {
    busy = false;
    $("play").disabled = state.room.role === "guest" || !state.room.ready;
  }
}
async function playTrack(t, remember = true, removeIndex = -1) {
  if (playerRequired()) return false;
  if (state.room.role === "idle") {
    confirmBox(
      "Start a room?",
      "Start a Wi-Fi room on this laptop and play " + t.title + " through Spotify.",
      "Start and play",
      async () => {
        await start();
        await playTrack(t, remember, removeIndex);
      },
    );
    return false;
  }
  const old = state.current;
  await command("play", t.id);
  if (removeIndex >= 0 && sequence?.songs.has(t)) {
    sequence.id = t.id;
    sequence.observed = false;
    sequence.started = performance.now();
    sequence.songs.delete(t);
  } else sequence = null;
  if (removeIndex >= 0 && queue[removeIndex] === t) queue.splice(removeIndex, 1);
  if (remember && old && old.id !== t.id) historyTracks.push(old);
  renderQueue();
  return true;
}
async function start() {
  if (playerRequired()) return;
  await reloadWifi();
  await api("room", { text: "host", ip: address() });
  await tick();
  go("room");
}
function confirmBox(title, hint, action, fn) {
  label("modalTitle", title);
  label("modalHint", hint);
  label("confirm", action);
  confirmAction = fn;
  show("offers", false);
  show("pair", false);
  show("confirmBtns", true);
  $("modal").showModal();
}
async function scan() {
  $("offers").replaceChildren();
  label("modalHint", "Looking for rooms on this Wi-Fi…");
  const rooms = await api("find", { ip: address() });
  label(
    "modalHint",
    rooms.length
      ? "Select a host and enter its room code."
      : "No room found. You can enter the host IP and room code manually.",
  );
  for (const offer of rooms) {
    const b = make("button", "", offer.name + " · " + offer.ip);
    b.onclick = () => {
      $("address").value = offer.ip;
      $("pin").focus();
    };
    $("offers").append(b);
  }
  if (rooms.length === 1) $("address").value = rooms[0].ip;
}
$("join").onclick = guard(async () => {
  if (playerRequired()) return;
  await reloadWifi();
  address();
  $("pair").reset();
  label("modalTitle", "Join a room");
  show("offers", true);
  show("pair", true);
  show("confirmBtns", false);
  $("modal").showModal();
  await scan();
});
$("pair").onsubmit = guard(async () => {
  await api("room", {
    text: "guest",
    ip: address(),
    host: $("address").value.trim(),
    code: $("pin").value.trim(),
  });
  $("modal").close();
  $("pin").value = "";
  go("room");
  await tick();
});
$("scan").onclick = guard(scan);
$("close").onclick = $("cancel").onclick = () => $("modal").close();
$("confirm").onclick = guard(async () => {
  $("modal").close();
  await confirmAction();
});
$("host").onclick = guard(start);
$("leave").onclick = () =>
  confirmBox(
    $("leave").textContent + "?",
    "Spotify will keep playing independently.",
    $("leave").textContent,
    async () => {
      await api("leave", {});
      await tick();
    },
  );
$("play").onclick = guard(async () => {
  if (playerRequired()) return;
  if (state.room.role === "idle") return start();
  if (!state.current) {
    if (queue.length) await playTrack(queue[0], true, 0);
    else go("search");
    return;
  }
  await command(state.running ? "pause" : "resume");
});
$("next").onclick = guard(async () => {
  if (queue.length) await playTrack(queue[0], true, 0);
});
$("back").onclick = guard(async () => {
  if (!historyTracks.length) return command("seek", state.current.id, 0);
  const t = historyTracks.at(-1);
  const old = state.current;
  if (await playTrack(t, false)) {
    historyTracks.pop();
    if (old) queue.unshift(old);
    renderQueue();
  }
});
$("seek").oninput = () => {
  seeking = true;
  label("elapsed", time($("seek").valueAsNumber));
  $("seek").style.setProperty("--pos", (100 * $("seek").valueAsNumber) / Number($("seek").max) + "%");
};
$("seek").onchange = guard(async () => {
  try {
    await command("seek", state.current?.id, $("seek").valueAsNumber);
  } finally {
    seeking = false;
  }
});
$("seek").onblur = () => {
  seeking = false;
};
$("resync").onclick = guard(() => command("sync"));
$("profile").onclick = () => go("settings");
$("pick").onclick = () => go("search");
$("clear").onclick = () => {
  queue = [];
  renderQueue();
};
$("login").onsubmit = guard(async () => {
  const res = await api("connect", {
    text: $("clientId").value.trim(),
    playlists: $("includeLists").checked,
  });
  location.assign(res.url);
});
$("refresh").onclick = guard(async () => {
  await api("refresh", {});
  await tick();
  notify(state.outputs.length ? "Players updated." : "Open Spotify and play a song briefly.");
});
$("select").onclick = guard(async () => {
  await api("player", { text: $("players").value });
  await tick();
  go("room");
  notify("Spotify player selected.");
});
$("disconnect").onclick = () =>
  confirmBox(
    "Disconnect Spotify?",
    "This leaves the room and clears the saved sign-in, timing and this account’s pins on this laptop.",
    "Disconnect",
    async () => {
      await api("disconnect", {});
      queue = [];
      historyTracks = [];
      library.forget();
      $("lookup").value = "";
      renderQueue();
      await tick();
    },
  );
$("reload").onclick = guard(reloadWifi);
$("adjustLink").onclick = () =>
  window.addEventListener("hashchange", () => $("trim").focus(), { once: true });
$("trim").oninput = () => previewTrim($("trim").valueAsNumber);
$("resetTrim").onclick = () => previewTrim(0);
$("guestTiming").onsubmit = guard(async () => {
  if (savingTrim) return;
  savingTrim = $("trim").disabled = true;
  const position = $("trim").valueAsNumber;
  previewTrim(position);
  try {
    const result = await api("trim", { position });
    await tick();
    notify(result?.saved
      ? "Timing saved. Press Resync on the host or play the next song."
      : "Timing applied for this session. Could not save it on this computer.");
  } finally {
    savingTrim = $("trim").disabled = false;
    previewTrim($("trim").valueAsNumber);
  }
});
$("follow").onchange = guard(async () => {
  await api("auto", { text: $("follow").checked ? "on" : "off" });
  await tick();
});
$("copyCode").onclick = guard(async () => {
  await navigator.clipboard.writeText(state.room.code);
  notify("Room code copied.");
});
$("redirect").onclick = guard(async () => {
  await navigator.clipboard.writeText(state.callback);
  notify("Redirect URI copied.");
});
$("quit").onclick = () =>
  confirmBox(
    "Quit Dual Sync?",
    "This will leave the room and stop synchronization on this computer.",
    "Quit",
    async () => {
      await api("quit", {});
      window.close();
      document.body.textContent = "Dual Sync has stopped. You can close this window.";
    },
  );
$("dismiss").onclick = guard(async () => {
  await api("dismiss", {});
  await tick();
});
[
  4, 7, 10, 5, 8, 15, 11, 17, 28, 16, 9, 14, 24, 36, 23, 14, 19, 39, 31, 15, 24, 29, 13, 8, 16, 26, 20,
  11, 7, 11, 5, 7, 4,
].forEach((height) => {
  const b = make("b");
  b.style.height = height + "px";
  $("wave").append(b);
});
const library = new MusicLibrary();
window.onhashchange = navigate;
navigate();
guard(reloadWifi)();
(async function poll() {
  if (!$("warning")) return;
  try {
    await tick();
  } catch (e) {
    if (!$("warning")) return;
    show("warning", true);
    $("warning").querySelector("span").textContent =
      e.message === "Failed to fetch" ? "Connection lost. Reopen Dual Sync to reconnect." : e.message;
  }
  setTimeout(poll, document.hidden ? 12000 : 900);
})();
setInterval(progress, 200);
