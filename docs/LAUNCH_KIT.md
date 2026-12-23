# WinStickies — Launch & Directory Copy Kit

Ready-to-paste launch copy for **AlternativeTo**, **Product Hunt**, **Reddit**, and **Hacker News**.

> **Recommended timing:**
> - **Submit right away:** **AlternativeTo** and developer communities (**`r/opensource`**, **`r/dotnet`**).
> - **Wait until Microsoft Store certification goes live (`https://apps.microsoft.com/detail/9P3K5HQ2S82H`):** **Product Hunt**, **`r/Windows11`**, **`r/windows`**, **`r/software`**, and **Hacker News (`Show HN`)** — so mainstream users get a 1-click Microsoft-signed install with zero SmartScreen warnings.

---

## 1. AlternativeTo (`https://alternativeto.net/manage/add-item/`)

- **Application Name:** `WinStickies`
- **Official Website:** `https://winstickies.pages.dev`
- **Download Page:** `https://github.com/usertores/WinStickies/releases` *(add `https://apps.microsoft.com/detail/9P3K5HQ2S82H` once Store certification finishes)*
- **Source Code Repository:** `https://github.com/usertores/WinStickies`
- **License:** `Open Source` → `MIT` (`Free`)
- **Platforms:** `Windows` (`Windows 11`)
- **Categories / Tags:** `Note-taking`, `Sticky Notes`, `Markdown Editor`, `Desktop Customization`, `Portable`
- **Alternative to:**
  1. `Microsoft Sticky Notes`
  2. `Stickies` *(Zhorn Software)*
  3. `Apple Stickies` *(macOS Stickies)*
  4. `Simple Sticky Notes`
- **Short Summary (max 140 chars):**
  ```text
  Native Windows 11 sticky notes with Window Shade roll-up, magnetic snapping, live Markdown, side-docked Hub, and zero-CPU context linking.
  ```
- **Full Description:**
  ```text
  WinStickies combines the desktop feel of macOS Stickies with the list and context workflow of Windows Sticky Notes, built natively for Windows 11 (.NET 10 + WPF + Win32).

  Key features:
  • Double-click any note's title bar to roll it up into a compact 32 px strip (Window Shade)
  • Magnetic snapping to screen edges, corners, and other notes across multi-monitor high-DPI setups
  • Automatic Source linking (0% idle CPU via SetWinEventHook) to documents, programs, and browser tabs so relevant notes resurface when you reopen them
  • Live Markdown formatting (headings, checklists, quotes, code blocks) + drag/paste resizable images
  • Always-on-top toggle, per-note Win32 opacity, and a searchable Hub that docks to the desktop edge (AppBar)
  • 100% local SQLite WAL storage — no account, no cloud lock-in, zero telemetry
  ```
- **Screenshots:** upload the four `1920×1080` captures in `docs/images/store/` (`1-notes.png`, `2-linked.png`, `3-markdown.png`, `4-list.png`).

---

## 2. Product Hunt (`https://www.producthunt.com/posts/new`)

- **Name:** `WinStickies`
- **URL:** `https://winstickies.pages.dev`
- **Tagline (max 60 chars):**
  ```text
  macOS Stickies meets Windows Sticky Notes for Windows 11
  ```
  *(56 chars — alternative: `Native Windows 11 sticky notes that roll up & link to files`, 59 chars)*
- **Topics:** `Windows`, `Productivity`, `Notes`, `Markdown`, `Open Source`
- **Pricing:** `Free`
- **Short Description (max 260 chars):**
  ```text
  Free, open-source sticky notes for the Windows 11 desktop. Double-click to roll notes up, snap them magnetically, write in live Markdown with images, dock your list to the screen edge, and link notes to files, apps or websites. 100% local, no account.
  ```
- **Gallery Media:**
  1. **30-sec demo GIF/MP4** *(dragging notes, magnetic snap, double-clicking to roll up, typing `[] ` for a checklist, and clicking a `Source:` pill)* — plus visitors can try the live interactive notes directly on `winstickies.pages.dev`.
  2. `docs/images/store/1-notes.png`
  3. `docs/images/store/2-linked.png`
  4. `docs/images/store/3-markdown.png`
  5. `docs/images/store/4-list.png`
- **First Maker Comment:**
  ```text
  Hey Product Hunt! 👋

  I built WinStickies because I always wanted two things on my Windows 11 desktop that didn't exist together:
  1. The tactile speed of macOS Stickies — floating notes you can roll up into a thin title bar with a double-click, make semi-transparent, and keep right where you left them.
  2. Contextual recall without cloud lock-in — linking a note to the Word doc, code file, or browser tab you have open so the note comes back automatically next time you open that file, while keeping 100% of your data local on your PC.

  What makes WinStickies different:
  • Window Shade + Magnetic Snapping across multi-monitor high-DPI setups
  • 0% idle CPU context linking using native Win32 event hooks (zero background polling, automatic incognito/password-manager exclusions)
  • Live Markdown editor (headings, checklists, code blocks, resizable pasted screenshots) sharing a single WebView2 environment so even a dozen open notes stay lightweight
  • Side-docked Hub using the Windows AppBar API so maximized windows respect your notes column
  • 100% local SQLite storage, no account, zero telemetry, MIT open source

  You can actually drag, roll up, snap, and type inside the sample sticky notes right on the landing page: https://winstickies.pages.dev

  Grab it from the Microsoft Store (https://apps.microsoft.com/detail/9P3K5HQ2S82H), WinGet (`winget install WinStickies.WinStickies`), Scoop, or GitHub (https://github.com/usertores/WinStickies).

  Would love your feedback and feature ideas!
  ```

---

## 3. Reddit

### A. Mainstream Windows Users (`r/Windows11`, `r/windows`, `r/software`)

> Upload `docs/images/hero-showcase.png` (or a 20-second screen recording) as an Image/Video post and add this comment, or submit as a Text post with inline screenshots:

**Title:**
```text
I built WinStickies — free, open-source sticky notes for Windows 11 with macOS-style roll-up (Window Shade), magnetic snapping, live Markdown, and local file/app linking (no account)
```

**Body:**
```markdown
I always missed two things in Microsoft Sticky Notes: double-clicking a note's title bar to roll it up out of the way (like macOS Stickies), and keeping notes 100% local without signing into a Microsoft/OneNote account.

So I built **WinStickies** natively for Windows 11:

- **Window Shade & Magnetic Snapping:** Double-click any note bar to collapse it into a 32 px strip, snap notes magnetically to monitor edges and each other (multi-monitor DPI-aware), and adjust per-note opacity down to 35%.
- **Automatic `Source:` Linking (0% idle CPU):** Start a note while working in a document, program, or webpage and WinStickies links it as the note's source. Next time you open that file or site, the note surfaces at the top of your list (with built-in exclusions for private browsing and password managers).
- **Live Markdown + Pasted Screenshots:** Headings, checklists, quotes, code blocks, and resizable images, plus 1-click `.md` export.
- **Side-Docked Hub (`AppBar`):** Closing a note only takes it off the desktop. You can search/filter all notes in the Hub or dock it to the side of your screen so maximized windows leave room for it.
- **100% Local & MIT Open Source:** Stored locally in `%LocalAppData%\WinStickies` (SQLite). No account, no cloud sync, no telemetry.

**Links:**
- **Try interactive notes in your browser & download:** https://winstickies.pages.dev
- **Microsoft Store:** https://apps.microsoft.com/detail/9P3K5HQ2S82H
- **WinGet:** `winget install WinStickies.WinStickies`
- **Scoop:** `scoop bucket add winstickies https://github.com/usertores/scoop-winstickies && scoop install winstickies/winstickies`
- **GitHub (MIT):** https://github.com/usertores/WinStickies

Feedback and bug reports are very welcome!
```

### B. Developer Breakdown (`r/dotnet`, `r/opensource`)

**Title:**
```text
WinStickies — open-source Windows 11 sticky notes built with .NET 10, WPF, CsWin32, SetWinEventHook (0% idle CPU context linking), and a single shared CoreWebView2Environment
```

**Body:**
```markdown
Sharing **WinStickies**, an MIT-licensed native Windows 11 sticky notes app I built on `.NET 10` (`net10.0-windows10.0.19041.0`) combining macOS Stickies desktop ergonomics with Windows Sticky Notes contextual workflows.

A few technical details that might be interesting to `.NET` / desktop folks:

- **Single shared `CoreWebView2Environment`:** Each note hosts a locally bundled TipTap/ProseMirror Markdown editor mapped strictly to local virtual hosts (`https://appassets.local/` and `https://attachments.local/`, zero remote requests) sharing one `CoreWebView2Environment` and pre-tinted backgrounds so notes open without white flashes or runaway memory overhead.
- **Centralized Win32 via `CsWin32`:** `DwmSetWindowAttribute` for Windows 11 Mica/Acrylic backdrops and rounded corners, `SHAppBarMessage` so the Hub can dock to a screen edge and reserve desktop work area, `WS_EX_LAYERED` per-note opacity, and `PerMonitorV2` DPI-aware magnetic snapping (`MonitorFromRect` / `rcWork`).
- **0% idle CPU context detection:** Uses `SetWinEventHook` (`EVENT_SYSTEM_FOREGROUND` + `EVENT_OBJECT_NAMECHANGE`) with debounce + targeted UI Automation for browser URLs instead of background timers/polling, backed by a local SQLite WAL database (`Microsoft.Data.Sqlite`) and 233 xUnit tests in `WinStickies.Core.Tests`.

- **Repo (MIT):** https://github.com/usertores/WinStickies
- **Interactive web demo:** https://winstickies.pages.dev
- **Scoop:** `scoop bucket add winstickies https://github.com/usertores/scoop-winstickies && scoop install winstickies/winstickies`
```

---

## 4. Hacker News (`https://news.ycombinator.com/submit`)

- **Title:**
  ```text
  Show HN: WinStickies – Native Windows 11 sticky notes with Window Shade and Markdown
  ```
- **URL:** `https://winstickies.pages.dev`
- **Opening comment (post immediately after submitting):**
  ```text
  Hi HN! I built WinStickies because I wanted macOS-style desktop sticky notes on Windows 11 (double-click title bar to roll up, magnetic snapping, adjustable opacity, live Markdown + pasted images) combined with automatic local linking to whatever file, app, or webpage you were working on when you wrote the note — without needing a Microsoft account or cloud sync.

  It's built with .NET 10, WPF, CsWin32 (SetWinEventHook for 0% idle CPU foreground detection + SHAppBarMessage for true desktop side-docking), local SQLite WAL storage, and a locally bundled TipTap editor running inside a single shared WebView2 environment.

  The landing page lets you drag, snap, roll up, and edit sample notes directly in the browser, and the full source is MIT-licensed at https://github.com/usertores/WinStickies. Happy to answer any questions about Win32/WPF quirks or take feedback!
  ```
