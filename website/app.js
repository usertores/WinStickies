// Makes the sample notes at the top of the page behave like the real ones.
(() => {
  const desk = document.getElementById("notes");
  if (!desk) return;

  const isEs = (document.documentElement.lang || "").toLowerCase().startsWith("es");
  const COLOR_NAMES = isEs
    ? { yellow: "Amarillo", green: "Verde", pink: "Rosa", purple: "Morado", blue: "Azul", gray: "Carbón" }
    : { yellow: "Yellow", green: "Green", pink: "Pink", purple: "Purple", blue: "Blue", gray: "Charcoal" };
  const restore = document.getElementById("restore");
  const SNAP = 14;
  const COLORS = { yellow: "#FFE66D", green: "#A1EF9B", pink: "#FFBBDD", purple: "#D8AEFF", blue: "#9EDFFF", gray: "#696969" };
  const originals = [...desk.querySelectorAll(".note")].map((n) => n.cloneNode(true));
  const notes = () => [...desk.querySelectorAll(".note")].filter((n) => n.offsetParent !== null);
  let top = 1;

  const raise = (note) => { note.style.zIndex = ++top; };
  const place = (note, x, y) => { note.style.left = `${x}px`; note.style.top = `${y}px`; };
  const clamp = (v, max) => Math.max(0, Math.min(v, Math.max(0, max)));
  const tried = (what) => desk.querySelector(`[data-try="${what}"]`)?.classList.add("done");

  // Nearest position that lines this note up with the desk edges or another note.
  function snap(note, x, y) {
    const w = note.offsetWidth, h = note.offsetHeight;
    let bestX = { d: SNAP, v: x }, bestY = { d: SNAP, v: y }, touching = false;
    const tryX = (v, isNote) => { const d = Math.abs(v - x); if (d < bestX.d) bestX = { d, v, isNote }; };
    const tryY = (v, isNote) => { const d = Math.abs(v - y); if (d < bestY.d) bestY = { d, v, isNote }; };
    tryX(0); tryX(desk.clientWidth - w); tryY(0); tryY(desk.clientHeight - h);
    for (const other of notes()) {
      if (other === note) continue;
      const l = other.offsetLeft, t = other.offsetTop, r = l + other.offsetWidth, b = t + other.offsetHeight;
      const besideIt = y < b + SNAP && y + h > t - SNAP;
      const aboveOrBelow = x < r + SNAP && x + w > l - SNAP;
      if (besideIt) { tryX(r, true); tryX(l - w, true); }
      if (aboveOrBelow) { tryY(b, true); tryY(t - h, true); tryX(l); tryX(r - w); }
      if (besideIt) { tryY(t); tryY(b - h); }
    }
    touching = Boolean(bestX.isNote || bestY.isNote);
    return { x: clamp(bestX.v, desk.clientWidth - w), y: clamp(bestY.v, desk.clientHeight - h), touching };
  }

  function roll(note) {
    closeMenu(note);
    note.classList.toggle("rolled");
    tried("roll");
  }

  const closeMenu = (note) => note.querySelector(".colors")?.remove();

  function toggleMenu(note) {
    if (note.querySelector(".colors")) return closeMenu(note);
    note.classList.remove("rolled");
    const row = document.createElement("div");
    row.className = "colors";
    for (const [name, hex] of Object.entries(COLORS)) {
      const b = document.createElement("button");
      b.type = "button";
      b.style.setProperty("--c", hex);
      b.setAttribute("aria-label", COLOR_NAMES[name] || name);
      b.addEventListener("click", () => { note.dataset.color = name; closeMenu(note); tried("color"); });
      row.append(b);
    }
    note.querySelector(".bar").after(row);
  }

  function add(from) {
    const note = from.cloneNode(true);
    note.removeAttribute("id");
    note.classList.remove("rolled", "moving");
    closeMenu(note);
    note.querySelector(".title").textContent = isEs ? "Nueva nota" : "New note";
    note.querySelector(".text").innerHTML = "<p><br></p>";
    note.querySelector(".tools")?.remove();
    note.style.width = `${Math.min(260, desk.clientWidth - 36)}px`;
    note.style.height = "170px";
    desk.append(note);
    place(note, clamp(from.offsetLeft + 28, desk.clientWidth - note.offsetWidth), clamp(from.offsetTop + 44, desk.clientHeight - 170));
    setUp(note);
    raise(note);
    note.querySelector(".text").focus();
  }

  function setUp(note) {
    const bar = note.querySelector(".bar");
    const title = note.querySelector(".title");
    const text = note.querySelector(".text");

    note.addEventListener("pointerdown", () => raise(note));

    bar.addEventListener("click", (e) => {
      const act = e.target.closest("button")?.dataset.act;
      if (act === "new") add(note);
      if (act === "menu") toggleMenu(note);
      if (act === "close") { note.remove(); restore.hidden = false; }
    });

    // Drag. Two quick taps on the bar roll the note up, for mouse and touch alike.
    let lastTap = 0;
    bar.addEventListener("pointerdown", (e) => {
      if (e.button !== 0 || e.target.closest("button")) return;
      const startX = e.clientX, startY = e.clientY, left = note.offsetLeft, topPx = note.offsetTop;
      let moved = false, touching = false;
      bar.setPointerCapture(e.pointerId);
      const move = (ev) => {
        const dx = ev.clientX - startX, dy = ev.clientY - startY;
        if (!moved && Math.hypot(dx, dy) < 4) return;
        moved = true;
        note.classList.add("moving");
        const to = snap(note, left + dx, topPx + dy);
        touching = to.touching;
        place(note, to.x, to.y);
      };
      const end = (ev) => {
        bar.removeEventListener("pointermove", move);
        bar.removeEventListener("pointerup", end);
        bar.removeEventListener("pointercancel", end);
        note.classList.remove("moving");
        if (moved) { tried("drag"); if (touching) tried("snap"); lastTap = 0; return; }
        if (ev.type !== "pointerup") return;
        if (ev.timeStamp - lastTap < 400) { roll(note); lastTap = 0; } else lastTap = ev.timeStamp;
      };
      bar.addEventListener("pointermove", move);
      bar.addEventListener("pointerup", end);
      bar.addEventListener("pointercancel", end);
    });

    // The same from the keyboard: arrows move the note, Enter rolls it up.
    title.tabIndex = 0;
    title.setAttribute("role", "button");
    title.setAttribute("aria-label", isEs
      ? `${title.textContent}. Las flechas mueven esta nota, Intro la enrolla`
      : `${title.textContent}. Arrow keys move this note, Enter rolls it up`);
    title.addEventListener("keydown", (e) => {
      const step = { ArrowLeft: [-16, 0], ArrowRight: [16, 0], ArrowUp: [0, -16], ArrowDown: [0, 16] }[e.key];
      if (step) {
        place(note, clamp(note.offsetLeft + step[0], desk.clientWidth - note.offsetWidth), clamp(note.offsetTop + step[1], desk.clientHeight - note.offsetHeight));
        raise(note); tried("drag"); e.preventDefault();
      } else if (e.key === "Enter" || e.key === " ") { roll(note); e.preventDefault(); }
    });

    text.addEventListener("click", (e) => {
      const item = e.target.closest(".tasks li");
      if (item && e.clientX - item.getBoundingClientRect().left < 22) item.classList.toggle("done");
    });
    text.addEventListener("input", (e) => format(text, e));
    text.addEventListener("paste", (e) => {
      e.preventDefault();
      document.execCommand("insertText", false, e.clipboardData.getData("text/plain"));
    });

    note.querySelector(".tools")?.addEventListener("pointerdown", (e) => e.preventDefault());
    note.querySelector(".tools")?.addEventListener("click", (e) => {
      const cmd = e.target.closest("button")?.dataset.cmd;
      if (!cmd) return;
      if (!text.contains(getSelection().anchorNode)) { text.focus(); getSelection().selectAllChildren(text); getSelection().collapseToEnd(); }
      if (cmd === "list" || cmd === "tasks") toggleList(text, cmd === "tasks"); else document.execCommand(cmd);
    });
  }

  // The line the caret is in: a direct child of the note, or a list item.
  function currentLine(text) {
    let el = getSelection().anchorNode;
    if (el?.nodeType === 3) el = el.parentElement;
    if (!el || !text.contains(el)) return null;
    const item = el.closest("li");
    if (item && text.contains(item)) return item;
    while (el !== text && el.parentElement !== text) el = el.parentElement;
    return el === text ? null : el;
  }

  function caretIn(el, atEnd) {
    const range = document.createRange();
    range.selectNodeContents(el);
    range.collapse(!atEnd);
    getSelection().removeAllRanges();
    getSelection().addRange(range);
  }

  function listFrom(line, tasks) {
    const list = document.createElement("ul");
    if (tasks) list.className = "tasks";
    const item = document.createElement("li");
    item.append(...line.childNodes);
    if (!item.textContent && !item.querySelector("br")) item.append(document.createElement("br"));
    list.append(item);
    return { list, item };
  }

  function toggleList(text, tasks) {
    const line = currentLine(text);
    if (!line) return;
    if (line.tagName === "LI") {
      line.parentElement.classList.toggle("tasks", tasks && !line.parentElement.classList.contains("tasks"));
      return;
    }
    const { list, item } = listFrom(line, tasks);
    line.replaceWith(list);
    caretIn(item, true);
  }

  // "[] ", "- " and "# " at the start of a line turn into a task, a bullet and a heading.
  function format(text, e) {
    if (!text.firstElementChild) { document.execCommand("formatBlock", false, "p"); }
    const line = currentLine(text);
    if (!line) return;

    if (e.inputType === "insertParagraph") {
      if (!line.textContent) { line.classList.remove("done"); line.removeAttribute("data-try"); }
      if (line.tagName === "H3" || (line.tagName === "DIV" && !line.textContent)) {
        const p = document.createElement("p");
        p.append(...line.childNodes);
        line.replaceWith(p);
        caretIn(p, false);
      }
      return;
    }

    const first = line.firstChild;
    if (e.inputType !== "insertText" || first?.nodeType !== 3 || line.tagName === "PRE") return;
    const match = /^(?:(?:[-*]\s)?\[([ xX]?)\]|([-*])|(#{1,3}))\s/.exec(first.data);
    if (!match) return;
    const [mark, box, bullet, hashes] = match;
    const isItem = line.tagName === "LI";
    if (isItem && (bullet || hashes)) return;
    first.data = first.data.slice(mark.length);
    if (!line.textContent && !line.querySelector("br")) line.append(document.createElement("br"));

    if (hashes) {
      const h = document.createElement("h3");
      h.append(...line.childNodes);
      line.replaceWith(h);
      caretIn(h, false);
      return;
    }
    if (!bullet) tried("write");
    if (isItem) {
      if (!line.parentElement.classList.contains("tasks")) line.parentElement.classList.add("tasks");
      caretIn(line, false);
      return;
    }
    const { list, item } = listFrom(line, !bullet);
    if (/x/i.test(box || "")) item.classList.add("done");
    line.replaceWith(list);
    caretIn(item, false);
  }

  document.execCommand("defaultParagraphSeparator", false, "p");
  desk.querySelectorAll(".note").forEach(setUp);

  restore.addEventListener("click", () => {
    desk.querySelectorAll(".note").forEach((n) => n.remove());
    originals.forEach((n) => { const copy = n.cloneNode(true); desk.insertBefore(copy, restore); setUp(copy); });
    restore.hidden = true;
  });

  // Keep moved notes reachable when the window gets smaller.
  addEventListener("resize", () => {
    for (const note of notes()) {
      if (!note.style.left) continue;
      place(note, clamp(note.offsetLeft, desk.clientWidth - note.offsetWidth), clamp(note.offsetTop, desk.clientHeight - note.offsetHeight));
    }
  });
})();
