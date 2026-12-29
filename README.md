<div align="center">

<img src="src/WinStickies.App/Assets/app-icon.png" alt="WinStickies icon" width="96" height="96" />

# WinStickies

**The best of macOS Stickies and Windows Sticky Notes — rebuilt natively for Windows 11.**

*Borderless floating notes, Window Shade, magnetic snapping, live Markdown, inline Hub editing, desktop AppBar docking, and automatic zero-CPU context linking — 100% local, fast, and razor-sharp on high-DPI displays.*

<p>
  <img src="https://img.shields.io/badge/Windows%2011-0078D4?style=flat-square&logo=windows11&logoColor=white" alt="Windows 11" />
  <img src="https://img.shields.io/badge/.NET%2010-512BD4?style=flat-square&logo=dotnet&logoColor=white" alt=".NET 10" />
  <img src="https://img.shields.io/badge/WPF%20%2B%20Win32-0EA5E9?style=flat-square" alt="WPF + Win32" />
  <img src="https://img.shields.io/badge/SQLite%20WAL-Local--First-059669?style=flat-square&logo=sqlite&logoColor=white" alt="Local SQLite WAL" />
  <img src="https://img.shields.io/badge/Tests-239%20passing-16A34A?style=flat-square" alt="239 unit tests passing" />
  <a href="LICENSE"><img src="https://img.shields.io/badge/License-MIT-blue?style=flat-square" alt="MIT License" /></a>
  <a href="https://winstickies.pages.dev"><img src="https://img.shields.io/badge/Website-winstickies.pages.dev-0078D4?style=flat-square" alt="WinStickies Website" /></a>
  <a href="https://github.com/usertores/WinStickies/stargazers"><img src="https://img.shields.io/github/stars/usertores/WinStickies?style=flat-square&color=F59E0B" alt="GitHub Stars" /></a>
</p>

<p>
  <a href="https://winstickies.pages.dev">Website</a> •
  <a href="#-why-winstickies">Why WinStickies</a> •
  <a href="#-visual-tour">Screenshots</a> •
  <a href="#-keyboard-shortcuts">Shortcuts</a> •
  <a href="#-installation">Installation</a> •
  <a href="#-architecture">Architecture</a> •
  <a href="#-privacy-first">Privacy</a> •
  <a href="docs/PUBLISHING.md">Publishing</a>
</p>

<br />

<img src="docs/images/hero-showcase.png" alt="WinStickies Hero Showcase — Floating sticky notes, Window Shade, Source context pills, and Fluent Hub" width="100%" />

</div>

---

## ✨ Why WinStickies?

Windows users shouldn't have to choose between the tactile speed of **macOS Stickies** and the contextual workflow of **Microsoft Sticky Notes**. **WinStickies** merges both into a single native Windows 11 app engineered for speed, clarity, and privacy:

| Capability | **WinStickies** | Windows Sticky Notes | macOS Stickies |
| :--- | :---: | :---: | :---: |
| **Window Shade** (double-click header to collapse to 32 px strip) | ✅ | ❌ | ✅ |
| **Magnetic Snapping** (monitors, corners & other notes, DPI-aware) | ✅ | ❌ | ❌ |
| **Translucent Notes & Always-on-Top** | ✅ | ⚠️ Always-on-top only | ✅ |
| **Live Markdown, Checklists, Code Blocks, LaTeX & Resizable Images** | ✅ | ⚠️ Basic | ⚠️ Rich Text |
| **Inline Hub Editing + 1-Click Pop-Out (`↗`)** | ✅ | ✅ | ❌ |
| **True Desktop Side Docking (`AppBar`)** | ✅ | ✅ | ❌ |
| **1-Click `Source:` Context Linking (Apps, Files & Browser Tabs)** | ✅ (0% idle CPU) | ✅ (OneNote) | ❌ |
| **100% Local SQLite Storage (No Account, Zero Telemetry)** | ✅ | ❌ Cloud-tied | ✅ |

---

## 🖼️ Visual Tour

### 1. Color-Coded Hub, Inline Editing & Desktop Side Docking

Keep all your notes organized in a compact, Fluent Windows 11 Hub anchored cleanly to the bottom-right corner — or **dock it directly to the desktop edge** using the native Win32 `AppBar` API so maximized windows respect its space.

- **Create & edit right inside the Hub** with live Markdown and instant `Source:` capture, or click **`↗`** to pop any note out into its own floating window.
- **Real color cards & instant filters** — search across titles and Markdown content, or filter by status (*All, Open, Linked, Archived*) and color.
- **Zero-clutter chrome** — native Mica/Acrylic backdrop, automatic Windows Light/Dark theme sync, and system tray integration.

<div align="center">
  <img src="docs/images/feature-hub-inline.png" alt="WinStickies Hub list view and inline note editor with Source pill" width="92%" />
</div>

---

### 2. Automatic `Source:` Context Linking (0% Idle CPU)

Never lose track of *where* a note came from. WinStickies listens to foreground changes via native Win32 **`SetWinEventHook`** + **UI Automation** — **zero polling, 0% CPU at idle**:

- **Automatic 1-click capture:** create a note while working in VS Code, GitHub, Figma, or a local file, and WinStickies attaches a clean `Source: [icon] Title ×` pill with the app's native high-DPI icon.
- **Jump back instantly:** click any `Source:` pill to focus the original window or reopen the linked URL/file.
- **Contextual recall:** when you return to a linked app, document, or website, matching notes surface right at the top of the Hub under *"Your notes for [App]"* (or via a subtle non-intrusive toast when the Hub is hidden).

---

### 3. Live Markdown Editor, Typography Drawer & Window Shade

Every note runs **TipTap / ProseMirror** inside a **single shared `CoreWebView2Environment`** — keeping memory usage tiny even with a dozen notes open, with zero white flash on startup.

- **8 synchronized color palettes** — Yellow, Green, Pink, Purple, Blue, Gray, Charcoal, and Graphite — matched pixel-for-pixel between WPF chrome, Hub cards, and WebView2 CSS.
- **Collapsible `Aa` format drawer** — switch system fonts, resize just the selected text or empty lines like macOS Stickies (`Ctrl + / - / 0`), align lines and set line spacing, toggle headings (`H1`–`H3`), lists, checklists, blockquotes, code blocks, LaTeX formulas, and text/highlight colors.
- **LaTeX formulas** — type `$$` and Enter, write the formula, and press Enter twice to carry on below it (or close it with `$$`). It renders offline with KaTeX; click it to edit the source.
- **Translucent notes** — right-click the title bar and choose **Translucent**, as in macOS Stickies.
- **Drag, drop & paste images** — stored locally in `%LocalAppData%\WinStickies\attachments\`, resizable directly inside the note, and bundled cleanly on `.md` export.
- **Window Shade & Magnetic Snap** — double-click any note header to roll it up into a sleek `32 px` bar, and snap notes effortlessly against monitor work areas and each other across multi-monitor setups.
- **Notes remember their monitor** — unplug a display and plug it back in, and every note returns to where you left it, even if you closed the app in between.

<div align="center">
  <img src="docs/images/feature-editor-themes.png" alt="WinStickies advanced typography drawer, dark charcoal code block note, and collapsed Window Shade" width="88%" />
</div>

---

### 4. Native Windows 11 Settings, Hotkeys & Privacy Controls

Everything is configurable through a crisp, `PerMonitorV2` DPI-aware Fluent settings window — no editing JSON files required:

- Switch between **Auto / Light / Dark** Hub themes and **Mica / Acrylic** backdrop materials.
- Tune the **magnetic snap threshold** (`4–32 px`) and customize all **global keyboard shortcuts** with real-time conflict feedback.
- Configure **privacy exclusions** (apps & domains never tracked, plus automatic private/incognito browsing detection) and toggle **Launch with Windows**.

<div align="center">
  <img src="docs/images/feature-settings.png" alt="WinStickies native Windows 11 Fluent Settings window" width="72%" />
</div>

---

## ⌨️ Keyboard Shortcuts

<table>
<tr>
<td valign="top" width="50%">

### Global Hotkeys *(customizable)*

| Shortcut | Action |
| :--- | :--- |
| <kbd>Win</kbd> + <kbd>Alt</kbd> + <kbd>N</kbd> | New sticky note |
| <kbd>Win</kbd> + <kbd>Alt</kbd> + <kbd>H</kbd> | Toggle Hub window |
| <kbd>Win</kbd> + <kbd>Alt</kbd> + <kbd>Space</kbd> | Bring all notes to front |
| <kbd>Win</kbd> + <kbd>Alt</kbd> + <kbd>L</kbd> | New note linked to active context |
| <kbd>Win</kbd> + <kbd>Alt</kbd> + <kbd>C</kbd> | Collapse / expand active note (Window Shade) |

</td>
<td valign="top" width="50%">

### Editor & Note Shortcuts

| Shortcut | Action |
| :--- | :--- |
| <kbd>Ctrl</kbd> + <kbd>B</kbd> / <kbd>I</kbd> / <kbd>U</kbd> | Bold / Italic / Underline |
| <kbd>Ctrl</kbd> + <kbd>Shift</kbd> + <kbd>S</kbd> | Strikethrough |
| <kbd>Ctrl</kbd> + <kbd>+</kbd> / <kbd>-</kbd> / <kbd>0</kbd> | Bigger / smaller / default size for the selected text, empty lines included (or what you type next) |
| <kbd>Ctrl</kbd> + <kbd>Shift</kbd> + <kbd>L</kbd> / <kbd>E</kbd> / <kbd>R</kbd> / <kbd>J</kbd> | Align left / center / right / justify |
| <kbd>Ctrl</kbd> + <kbd>1</kbd> / <kbd>2</kbd> / <kbd>5</kbd> | Single / double / 1.5 line spacing |
| <kbd>$</kbd> <kbd>$</kbd> <kbd>Enter</kbd> | Start or finish a LaTeX formula (also <kbd>Ctrl</kbd> + <kbd>Alt</kbd> + <kbd>M</kbd>) |
| <kbd>Ctrl</kbd> + <kbd>V</kbd> | Paste rich text or screenshot image |
| <kbd>Ctrl</kbd> + <kbd>Click</kbd> | Open link in default browser |
| **Double-click title bar** | Toggle Window Shade (`32 px` bar) |

</td>
</tr>
</table>

---

## 🚀 Installation

### Option 1: Download the ready-made app (Recommended)

1. Download **[WinStickies-v1.0.7-win-x64-portable.zip](https://github.com/usertores/WinStickies/releases/download/v1.0.7/WinStickies-v1.0.7-win-x64-portable.zip)** and extract it to a permanent folder.
2. Run `WinStickies.exe`. The app is not signed yet, so Windows SmartScreen may warn you: choose **More info → Run anyway**.

Nothing else to install: .NET is included and WebView2 ships with Windows 11 (64-bit).

Also on the **[Microsoft Store](https://apps.microsoft.com/detail/9P3K5HQ2S82H)**, where updates install themselves; new versions arrive there after certification.

Or install via **[Scoop](https://github.com/usertores/scoop-winstickies)** *(WinGet `WinStickies.WinStickies` [PR #515328](https://github.com/microsoft/winget-pkgs/pull/515328) pending merge)*:

```powershell
scoop bucket add winstickies https://github.com/usertores/scoop-winstickies
scoop install winstickies/winstickies
```

### Building from source: prerequisites
- **Windows 11** (64-bit)
- **[.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)** and **[Node.js 20+](https://nodejs.org/)**
- **Microsoft Edge WebView2 Runtime** *(pre-installed on Windows 11)*

### Option 2: Build and install as a standard Windows 11 app

Clone the repository and run the included user-level installer — no administrator privileges required:

```powershell
git clone https://github.com/usertores/WinStickies.git
cd WinStickies
.\scripts\Install-WinStickies.ps1
```

This builds `Release (win-x64)`, installs `WinStickies.exe` to `%LocalAppData%\Programs\WinStickies\`, creates a **Start Menu shortcut**, and registers WinStickies in **Settings → Installed Apps** with a clean uninstaller (`.\scripts\Uninstall-WinStickies.ps1` — keeps your notes safe unless you pass `-PurgeData`).

### Option 3: Run directly from source (Developers)

```powershell
# Required on a fresh clone, and whenever you modify the TipTap editor in src/editor-web
cd src\editor-web
npm install
npm run build
cd ..\..

# Build, test, and run
dotnet build WinStickies.sln
dotnet test WinStickies.sln --no-build
dotnet run --project src\WinStickies.App
```

---

## 🏗️ Architecture

WinStickies is structured into clean, decoupled layers with zero UI or Win32 dependencies in the core domain:

| Layer | Tech & Responsibility |
| :--- | :--- |
| **`src/WinStickies.Core`** | Pure .NET 10 domain models, SQLite WAL persistence (`Microsoft.Data.Sqlite`), `ContextMatcher` scoring engine, `PrivacyFilter`, and `MarkdownPreviewHelper`. |
| **`src/WinStickies.Interop`** | Centralized Win32 via **`CsWin32`** (`NativeMethods.txt`): `DwmHelper` (Mica/Acrylic & rounded corners), `AppBarDockHelper`, `MagneticSnapEngine`, `WindowShadeHelper`, `WindowOpacityHelper`, `VirtualDesktopHelper`, `ForegroundWindowWatcher`, `BrowserUrlExtractor`, and `WindowIconExtractor`. |
| **`src/WinStickies.App`** | Native WPF Fluent UI (`PerMonitorV2` DPI-aware), `SharedWebViewEnvironment`, `HubWindow`, `StickyNoteWindow`, `FormatToolbarControl`, `SettingsWindow`, `TrayService`, and Markdown export. |
| **`src/editor-web`** | Local TipTap / ProseMirror editor (TypeScript + Vite), compiled offline into `src/WinStickies.App/Assets/editor`. |
| **`tests/WinStickies.Core.Tests`** | **245 xUnit tests** covering context matching, persistence, privacy filtering, settings, and Markdown preview parsing. |

<details>
<summary><strong>📂 Project layout & runtime data paths</strong></summary>

```text
WinStickies/
├── WinStickies.sln
├── docs/
│   ├── ARCHITECTURE.md            # Detailed technical design & SQLite schema
│   ├── PUBLISHING.md              # Packaging, MSIX & Microsoft Store release guide
│   ├── ROADMAP.md                 # Feature checklist & upcoming V2 ideas
│   └── images/                    # README showcase assets
├── packaging/msix/                # AppxManifest.xml & Store visual assets
├── scripts/
│   ├── Build-Msix.ps1             # CLI MSIX packager (x64 / arm64)
│   ├── Install-WinStickies.ps1    # User-level Windows 11 installer
│   └── Uninstall-WinStickies.ps1  # Clean uninstaller
├── src/
│   ├── WinStickies.Core/          # Domain models, SQLite WAL, matching & privacy
│   ├── WinStickies.Interop/       # CsWin32, AppBar, snapping, hooks & UIA
│   ├── WinStickies.App/           # WPF Fluent UI, Hub, notes & shared WebView2
│   └── editor-web/                # Offline TipTap + Vite frontend
├── tests/
│   └── WinStickies.Core.Tests/    # 245 xUnit unit tests
└── website/                       # Static landing site & /privacy for Cloudflare Pages
```

**Runtime storage (100% local):**
- **Database:** `%LocalAppData%\WinStickies\winstickies.db` *(SQLite WAL)*
- **Attachments:** `%LocalAppData%\WinStickies\attachments\`
- **WebView2 profile:** `%LocalAppData%\WinStickies\WebView2Data\`

</details>

See [`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md) for the full technical design, [`docs/PUBLISHING.md`](docs/PUBLISHING.md) for packaging and distribution details, and [`docs/ROADMAP.md`](docs/ROADMAP.md) for planned V2 features.

---

## 🔒 Privacy-First

> [!NOTE]
> **Your notes never leave your machine.**
> - **100% offline & local:** stored in a standard SQLite database under `%LocalAppData%\WinStickies` — no Microsoft account, no cloud sync lock-in, no analytics or telemetry.
> - **Sandboxed editor:** WebView2 serves assets strictly from local virtual hosts (`https://appassets.local/` and `https://attachments.local/`). External navigations and browser accelerators are blocked, and zero remote scripts are loaded.
> - **Context privacy controls:** exclude sensitive apps or domains in Settings, pause context detection anytime from the system tray, and automatically skip private/incognito browser windows.
> - **Privacy policy:** read the full policy at [winstickies.pages.dev/privacy](https://winstickies.pages.dev/privacy).

---

## 🤝 Contributing

Contributions, bug reports, and feature ideas are welcome!

1. Fork the repository and create a feature branch.
2. Run the full build and test suite before opening a PR:
   ```powershell
   dotnet build WinStickies.sln -c Release
   dotnet test WinStickies.sln -c Release --no-build
   ```
3. Open a pull request describing what changed and why.

---

## 📄 License

WinStickies is released under the [MIT License](LICENSE). Visit [winstickies.pages.dev](https://winstickies.pages.dev) for downloads, documentation, and privacy details.

---

<div align="center">

If **WinStickies** makes your Windows 11 desktop cleaner and faster, consider giving it a **⭐ Star** on GitHub!

</div>
