"use strict";

class MusicLibrary {
  constructor() {
    this.mode = "songs";
    this.rows = [];
    this.pins = [];
    this.pinSet = new Set();
    this.request = 0;
    this.query = "";
    this.detail = null;
    this.session = null;
    this.loading = false;
    this.sorts = new Map();
    this.bind();
  }

  bind() {
    const input = $("lookup");
    $("quick").onsubmit = guard(() => this.run());
    $("quickPins").onclick = () => this.tab("pins");
    for (const button of document.querySelectorAll("[data-scope]"))
      button.onclick = () => this.tab(button.dataset.scope);
    input.onfocus = () => {
      if (location.hash !== "#search") {
        if (this.detail || this.mode === "pins") this.tab("songs");
        else go("search");
      }
    };
    input.oninput = () => {
      if (this.detail || this.mode === "pins") {
        this.query = input.value.trim();
        this.draw();
        return;
      }
      this.cancel();
      if (!input.value.trim()) this.run();
      else
        this.timer = setTimeout(() => {
          if (location.hash === "#search") this.run();
        }, 450);
    };
    document.addEventListener("keydown", (e) => {
      if (
        (e.ctrlKey || e.metaKey) &&
        e.key.toLowerCase() === "k" &&
        !document.querySelector("dialog[open]")
      ) {
        e.preventDefault();
        input.focus();
        input.select();
      }
    });
    $("sortBy").onchange = () => {
      const field = $("sortBy").value;
      this.sorts.set(this.context(), { field, reverse: field === "addedAt" });
      this.draw();
    };
    $("direction").onclick = () => {
      const sort = this.sort();
      this.sorts.set(this.context(), { ...sort, reverse: !sort.reverse });
      this.draw();
    };
    $("returnToResults").onclick = () => this.back();
    $("myLists").onclick = () => this.tab("playlists", true);
    $("moreResults").onclick = () => this.load(true);
    $("queueList").onclick = () => {
      const songs = this.visibleSongs();
      queue.push(...songs);
      renderQueue();
      notify("Added " + songs.length + " songs to the queue.");
    };
    $("playList").onclick = guard(() => playCollection(this.visibleSongs()));
    $("newList").onclick = guard(() => this.editor(null));
    $("closeLists").onclick = () => $("listDialog").close();
    $("listDialog").oncancel = (e) => {
      if (this.saving) e.preventDefault();
    };
    $("listDialog").onclose = () => {
      this.dialogVersion++;
    };
    this.dialogVersion = 0;
    $("newListForm").onsubmit = guard(() => this.create());
    $("nextLists").onclick = guard(() => this.choices(this.nextChoice));
    $("enableLists").onclick = guard(async () => {
      if (state.room.role !== "idle") throw Error("Leave your room before reconnecting.");
      const result = await api("connect", { text: state.clientId, playlists: true });
      location.assign(result.url);
    });
  }

  context() {
    return this.detail ? "inside" : this.mode;
  }
  sort() {
    return this.sorts.get(this.context()) ?? { field: "original", reverse: false };
  }
  visible() {
    const { field, reverse } = this.sort();
    let rows = this.mode === "pins" && !this.detail ? this.pins : this.rows;
    if (this.detail || this.mode === "pins") rows = Catalog.filter(rows, this.query);
    return Catalog.order(
      rows,
      field,
      reverse,
      this.pinSet,
      !this.detail && this.mode !== "pins" && field === "original",
    );
  }
  visibleSongs() {
    return this.visible().filter((t) => Catalog.kind(t) === "track");
  }

  account(s) {
    show("upgradeBox", s.signedIn && (!s.readPlaylists || !s.editPlaylists));
    $("enableLists").disabled = s.room.role !== "idle";
    const identity = s.signedIn ? s.session || "active" : "";
    if (identity === this.session) return;
    if (this.session !== null) {
      queue = [];
      historyTracks = [];
      sequence = null;
      renderQueue();
    }
    this.session = identity;
    this.cancel();
    this.slot = null;
    this.pinError = null;
    this.pins = [];
    this.pinSet.clear();
    this.detail = this.prev = null;
    this.rows = [];
    this.next = null;
    this.query = "";
    this.error = "";
    $("lookup").value = "";
    if ($("listDialog").open) $("listDialog").close();
    this.draw();
    if (identity) {
      this.loadPins(identity);
      if (this.mode === "playlists") this.load();
    }
  }
  async loadPins(identity) {
    try {
      const { key } = await api("pin-key");
      if (this.session !== identity) return;
      if (!key) throw Error("Reconnect Spotify to use pins.");
      this.slot = "dualsync.pins." + key;
      this.pins = Catalog.readPins(localStorage, this.slot);
      this.pinSet = new Set(this.pins.map(Catalog.key));
    } catch (e) {
      if (this.session !== identity) return;
      this.pinError = e.message;
      this.slot = null;
    }
    this.draw();
    renderQueue();
  }
  forget() {
    if (this.slot)
      try {
        localStorage.removeItem(this.slot);
      } catch {}
  }
  isPinned(item) {
    return this.pinSet.has(Catalog.key(item));
  }
  pinButton(item) {
    const active = this.isPinned(item);
    const b = button((active ? "Unpin " : "Pin ") + item.title, "pin", () => {
      if (!this.slot) throw Error(this.pinError || "Loading your pins. Try again in a moment.");
      const next = Catalog.toggle(this.pins, item);
      try {
        localStorage.setItem(this.slot, JSON.stringify(next));
      } catch {
        throw Error("Could not save pins. Check local storage in this browser.");
      }
      this.pins = next;
      this.pinSet = new Set(next.map(Catalog.key));
      this.draw();
      renderQueue();
      notify(active ? "Removed from Pinned." : "Saved to Pinned on this laptop.");
    });
    b.className = "pinButton";
    b.setAttribute("aria-pressed", active);
    return b;
  }

  cancel() {
    this.request++;
    clearTimeout(this.timer);
    this.abort?.abort();
    this.loading = false;
  }
  tab(mode, clear = false) {
    this.cancel();
    const reset =
      clear ||
      this.detail ||
      mode === "pins" ||
      this.mode === "pins" ||
      /^(spotify:|https:\/\/open\.spotify\.com\/)/i.test($("lookup").value);
    this.rows = [];
    this.error = "";
    this.next = null;
    this.skipped = 0;
    this.total = null;
    this.detail = this.prev = null;
    if (reset) $("lookup").value = "";
    this.mode = mode;
    go("search");
    this.run();
  }
  run() {
    go("search");
    this.query = $("lookup").value.trim();
    const kind = this.query.match(
      /^(?:spotify:|https:\/\/open\.spotify\.com\/(?:intl-[a-z]{2}\/)?)(track|playlist)[:/]/i,
    )?.[1];
    if (kind) {
      this.detail = this.prev = null;
      this.mode = kind === "track" ? "songs" : "playlists";
    }
    if (this.detail || this.mode === "pins") {
      this.draw();
      return;
    }
    this.load(false);
  }

  async load(more = false) {
    this.cancel();
    if (!more) {
      this.rows = [];
      this.next = null;
      this.total = null;
      this.skipped = 0;
    }
    this.error = "";
    const inside = !!this.detail;
    const own = !inside && this.mode === "playlists" && !this.query;
    if (
      !state?.signedIn ||
      (!inside && this.mode === "songs" && !this.query) ||
      (own && !state.readPlaylists)
    ) {
      this.draw();
      return;
    }
    const version = this.request;
    this.abort = new AbortController();
    this.loading = true;
    this.draw();
    const route = inside ? "playlist-tracks" : this.mode === "songs" ? "search" : "playlists";
    const offset = more ? this.next : 0;
    try {
      const data = await api(
        route,
        { text: this.query, offset, id: this.detail?.id },
        this.abort.signal,
      );
      if (version !== this.request) return;
      this.rows.push(...data.items);
      this.next = data.next;
      this.total = data.total;
      this.skipped += data.skipped || 0;
    } catch (e) {
      if (version !== this.request) return;
      this.error = e.message;
    } finally {
      if (version === this.request) {
        this.loading = false;
        this.draw();
      }
    }
  }

  async open(list) {
    this.cancel();
    this.prev = {
      query: this.query,
      rows: this.rows,
      next: this.next,
      total: this.total,
      skipped: this.skipped,
      scroll: document.querySelector("main").scrollTop,
    };
    this.detail = list;
    this.query = "";
    $("lookup").value = "";
    document.querySelector("main").scrollTop = 0;
    await this.load();
  }
  back() {
    this.cancel();
    const previous = this.prev;
    this.detail = this.prev = null;
    if (!previous) {
      this.tab("playlists", true);
      return;
    }
    this.rows = previous.rows;
    this.query = previous.query;
    this.total = previous.total;
    this.next = previous.next;
    this.skipped = previous.skipped;
    this.error = "";
    $("lookup").value = this.query;
    this.draw();
    document.querySelector("main").scrollTop = previous.scroll;
  }
  image(list) {
    if (list.cover?.startsWith("https://i.scdn.co/image/")) {
      const art = make("img", "cover");
      art.src = list.cover;
      art.alt = "";
      art.loading = "lazy";
      return art;
    }
    const tile = make("div", "placeholder");
    tile.append(icon("playlist"));
    return tile;
  }
  playlistRow(item) {
    const row = make("div", "row playlistRow");
    const open = make("button", "local openList");
    open.title = "View " + item.title;
    open.onclick = guard(() => this.open(item));
    const count = item.count == null ? "" : " · " + item.count + (item.count === 1 ? " song" : " songs");
    open.append(this.image(item), lines(item.title, item.owner + count));
    const link = make("a", "bare spotifyLink");
    link.href = "https://open.spotify.com/playlist/" + encodeURIComponent(item.id);
    link.title = "Open in Spotify";
    link.setAttribute("aria-label", "Open " + item.title + " in Spotify");
    link.target = "_blank";
    link.rel = "noopener";
    const logo = make("img");
    logo.src = "/spotify.svg";
    logo.alt = "";
    link.append(logo);
    row.append(
      open,
      this.pinButton(item),
      link,
      button("View playlist", "right", () => this.open(item)),
    );
    return row;
  }
  songRow(item, index, queued = false) {
    const row = make("div", "row trackRow");
    row.append(songLink(item));
    if (!queued) {
      const album = make("span", "album", item.album || "");
      album.title = item.album || "";
      if (this.detail && item.addedAt)
        album.append(make("small", "", new Date(item.addedAt).toLocaleDateString()));
      row.append(album);
    }
    row.append(make("time", "", time(item.duration)), this.pinButton(item));
    row.append(button("Add to playlist", "listPlus", () => this.editor(item)));
    if (queued)
      row.append(
        button("Remove", "remove", () => {
          queue.splice(index, 1);
          renderQueue();
        }),
      );
    else
      row.append(
        button("Add to queue", "plus", () => {
          queue.push(item);
          renderQueue();
          notify("Added to queue.");
        }),
      );
    const play = button("Play " + item.title, "play", () => playTrack(item, true, queued ? index : -1));
    play.className = "playSong";
    play.disabled = state?.room.role === "guest";
    row.append(play);
    return row;
  }
  draw() {
    const signed = !!state?.signedIn,
      inside = !!this.detail,
      pins = this.mode === "pins" && !inside;
    const lists = this.mode === "playlists" && !inside;
    const own = lists && !this.query;
    const rows = this.visible();
    const hasSongs = rows.some((t) => Catalog.kind(t) === "track");
    const actions = (inside || pins) && hasSongs;
    const prompt = inside
      ? "Filter songs in this playlist"
      : pins
        ? "Filter pinned songs and playlists"
        : lists
          ? "Search playlists or paste a playlist link"
          : "Search songs, playlists or Spotify links";
    $("lookup").placeholder = prompt;
    $("lookup").setAttribute("aria-label", prompt);
    label("pinCount", String(this.pins.length));
    $("quickPins").classList.toggle("active", pins);
    for (const tab of document.querySelectorAll("[data-scope]"))
      tab.setAttribute("aria-pressed", String(this.mode === tab.dataset.scope));
    show("collection", inside);
    if (inside) {
      const pl = this.detail;
      label("listTitle", pl.title);
      label("listOwner", pl.owner);
      $("listImage").replaceChildren(this.image(pl));
      $("spotifyList").href = "https://open.spotify.com/playlist/" + encodeURIComponent(pl.id);
      $("listPin").replaceChildren(this.pinButton(pl));
    } else {
      $("listPin").replaceChildren();
      $("listImage").replaceChildren();
      label("listTitle", "");
      label("listOwner", "");
      $("spotifyList").removeAttribute("href");
    }
    show("searchHeading", !inside);
    label(
      "searchHeading",
      pins ? "Pinned" : own ? "Your playlists" : lists ? "Playlists" : this.query ? "Songs" : "Search",
    );
    show("myLists", lists && !!this.query);
    show("newList", lists && signed);
    show("playList", actions);
    show("queueList", actions);
    $("playList").disabled = state?.room.role === "guest";
    const sort = this.sort();
    const options = [
      [
        "original",
        inside ? "Playlist order" : pins ? "Recently pinned" : own ? "Library order" : "Best match",
      ],
      ["title", "Title"],
    ];
    if (!lists) options.push(["artist", "Artist"], ["album", "Album"], ["duration", "Duration"]);
    if (lists) options.push(["owner", "Creator"], ["count", "Song count"]);
    if (inside) options.push(["addedAt", "Date added"]);
    const select = $("sortBy");
    select.replaceChildren(...options.map(([id, label]) => new Option(label, id)));
    select.value = sort.field;
    $("direction").classList.toggle("reverse", sort.reverse);
    $("direction").title = sort.reverse ? "Descending · Reverse order" : "Ascending · Reverse order";
    $("direction").setAttribute("aria-label", $("direction").title);
    show("sortTools", !!this.rows.length || pins);
    const container = $("results");
    container.replaceChildren(
      ...rows.map((item, i) =>
        Catalog.kind(item) === "playlist" ? this.playlistRow(item) : this.songRow(item, i),
      ),
    );
    container.setAttribute("aria-busy", String(!!this.loading));
    show("moreResults", signed && this.next != null && !pins);
    $("moreResults").disabled = this.loading;
    label("moreResults", this.loading ? "Loading…" : this.error ? "Retry" : "Load more");
    let status = "",
      title = "",
      text = "",
      action;
    if (!signed) {
      status = "Connect your Spotify account to search your music.";
      title = "Sign in to get started";
      text = "Connect Spotify";
      action = () => go("settings");
    } else if (this.loading)
      status = inside ? "Loading songs…" : own ? "Loading your playlists…" : "Searching Spotify…";
    else if (this.error) {
      status = this.error;
      title = "Couldn’t load music";
      text = "Try again";
      action = () => this.load();
    } else if (pins && this.pinError) {
      status = this.pinError;
      title = "Couldn’t load pins";
      text = "Try again";
      action = () => this.loadPins(this.session);
    } else if (own && !state.readPlaylists) {
      status =
        "Enable playlist access in Settings to see your saved playlists. You can still search by name or paste a playlist link.";
      title = "Bring in your Spotify playlists";
      text = "Open Settings";
      action = () => go("settings");
    } else if (!inside && !lists && !pins && !this.query) {
      status =
        "Find songs by title, artist or Spotify link. Switch to Playlists to browse a collection.";
      title = "What do you want to play?";
      text = "Search Spotify";
      action = () => $("lookup").focus();
    } else if (!rows.length) {
      title =
        pins && !this.pins.length
          ? "No pins yet"
          : own
            ? "No playlists yet"
            : inside && !this.query
              ? "No playable songs"
              : "No matches";
      status =
        pins && !this.pins.length
          ? "Pin a song or playlist to keep it here on this laptop."
          : own
            ? "Create a private playlist or search for one on Spotify."
            : inside && !this.query
              ? "Add a song or choose another playlist."
              : "Try another title or artist.";
      text = inside ? "Back to results" : pins ? "Find songs" : "Search again";
      action = inside
        ? () => this.back()
        : pins
          ? () => this.tab("songs", true)
          : () => {
              $("lookup").focus();
              $("lookup").select();
            };
    } else {
      const count = rows.length;
      const name = pins ? "item" : lists ? "playlist" : "song";
      status = count + " " + name + (count === 1 ? "" : "s");
      if (this.next != null && !pins)
        status +=
          " loaded" +
          (this.total != null ? " of " + this.total : "") +
          " · Load more to include more results";
      if (pins) status += " · Saved on this laptop";
      else if (!inside && this.query) status += " for “" + this.query + "”";
    }
    if (inside && this.skipped) status += " · " + this.skipped + " unavailable or unsupported";
    label("searchText", status);
    show("emptySearch", !rows.length && !this.loading);
    if (!rows.length) {
      $("emptyIcon").replaceChildren(icon(pins ? "pin" : inside || lists ? "playlist" : "search"));
      label("emptyTitle", title);
      label("focus", text);
      $("focus").onclick = guard(action || (() => {}));
    }
  }

  async editor(song) {
    if (!state.editPlaylists || !state.readPlaylists) {
      go("settings");
      notify("Enable playlists to create private lists and add songs.");
      return;
    }
    this.adding = song;
    this.dialogVersion++;
    this.saving = false;
    $("closeLists").disabled = $("createList").disabled = false;
    label("listDialogTitle", song ? "Add to a playlist" : "New playlist");
    label(
      "listDialogText",
      song
        ? "Choose a private Spotify playlist for “" + song.title + "”."
        : "Create a private playlist on your Spotify account.",
    );
    label("createList", song ? "Create and add song" : "Create on Spotify");
    $("listName").value = "";
    $("listChooser").replaceChildren();
    label("listError", "");
    show("nextLists", false);
    $("listDialog").showModal();
    if (song) await this.choices(0);
  }
  async choices(offset) {
    const version = this.dialogVersion;
    $("nextLists").disabled = true;
    label("listError", "Loading your playlists…");
    try {
      const data = await api("playlists", { offset });
      if (version !== this.dialogVersion || this.saving) return;
      this.nextChoice = data.next;
      for (const list of data.items.filter((p) => p.editable)) {
        const choice = make("button", "local");
        choice.append(this.image(list), lines(list.title, "Private playlist"), icon("plus"));
        choice.onclick = guard(() => this.save(list));
        $("listChooser").append(choice);
      }
      show("nextLists", this.nextChoice != null);
      label(
        "listError",
        $("listChooser").childElementCount
          ? ""
          : "No private playlists on this page. You can create one above.",
      );
    } catch (e) {
      if (version === this.dialogVersion) label("listError", e.message);
    } finally {
      $("nextLists").disabled = false;
    }
  }
  async create() {
    const name = $("listName").value.trim();
    if (!name) {
      label("listError", "Enter a name for the playlist.");
      return;
    }
    await this.save(null, name);
  }
  async save(existing, name) {
    if (this.saving) return;
    const version = this.dialogVersion;
    const song = this.adding;
    this.saving = true;
    $("closeLists").disabled = $("createList").disabled = true;
    label("listError", existing ? "Adding song…" : "Creating playlist…");
    let list = existing;
    try {
      if (!list) list = await api("create-playlist", { text: name });
      if (version !== this.dialogVersion) return;
      if (song) await api("add-track", { id: list.id, text: song.id });
      if (version !== this.dialogVersion) return;
      $("listDialog").close();
      notify(song ? "Added to " + list.title + "." : "Created " + list.title + " on Spotify.");
      if (this.detail?.id === list.id) this.load();
      else if (!this.detail && this.mode === "playlists" && !this.query) this.load();
    } catch (e) {
      if (version === this.dialogVersion) {
        if (!existing && list) {
          $("listName").value = "";
          const retry = make("button", "outline compact", "Retry adding song");
          retry.onclick = guard(() => this.save(list));
          $("listChooser").prepend(retry);
        }
        label(
          "listError",
          (!existing && list ? "Playlist created. Couldn’t add the song. " : "") + e.message,
        );
      }
    } finally {
      if (version === this.dialogVersion) {
        this.saving = false;
        $("closeLists").disabled = $("createList").disabled = false;
      }
    }
  }
}
