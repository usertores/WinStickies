# Publishing WinStickies

End-to-end guide for shipping **WinStickies** to the **Microsoft Store (MSIX)**, **GitHub Releases**, **WinGet**, **Scoop**, and developer launch channels.

> **Store metadata note:** WinStickies uses `en-US` as its primary Store language, ships self-contained on `.NET 10` (`net10.0-windows10.0.19041.0`), uses `Windows.ApplicationModel.StartupTask` (`WinStickiesStartup`, disabled by default) when packaged, and keeps all note data 100% local in `%LocalAppData%\WinStickies\`.

---

## 1. Free Microsoft Store Individual Developer Account

Microsoft offers **$0 Individual Developer registration** for Windows apps published to the Microsoft Store:

1. Go to [https://storedeveloper.microsoft.com](https://storedeveloper.microsoft.com) and sign in with your personal Microsoft account (MSA).
2. Choose **Individual** developer account ($0 onboarding fee).
3. Complete identity verification with a government-issued ID + live selfie (processed via Microsoft's verification partner; usually approved within minutes).
4. Once approved, open [Microsoft Partner Center](https://partner.microsoft.com/dashboard/apps-and-games/overview) under **Apps and games**.

---

## 2. Reserve `WinStickies` & Copy App Identity

1. In Partner Center → **Apps and games** → **New product** → **MSIX or PWA app**.
2. Reserve the app name **`WinStickies`**.
3. Open **Product management → Product identity** and copy these three exact values:
   - `Package/Identity/Name` (for example: `12345YourName.WinStickies`)
   - `Package/Identity/Publisher` (for example: `CN=XXXXXXXX-XXXX-XXXX-XXXX-XXXXXXXXXXXX`)
   - `Package/Properties/PublisherDisplayName` (for example: `Your Name` or `WinStickies`)
4. Build the official **unsigned** Microsoft Store `.msix` using `scripts\Build-Msix.ps1`:

```powershell
.\scripts\Build-Msix.ps1 `
  -Version "1.0.1.0" `
  -Architecture x64 `
  -PackageName "12345YourName.WinStickies" `
  -Publisher "CN=XXXXXXXX-XXXX-XXXX-XXXX-XXXXXXXXXXXX" `
  -PublisherDisplayName "Your Display Name"
```

Optional ARM64 build (to support Snapdragon / Windows on ARM PCs in the same Store submission):

```powershell
.\scripts\Build-Msix.ps1 `
  -Version "1.0.1.0" `
  -Architecture arm64 `
  -PackageName "12345YourName.WinStickies" `
  -Publisher "CN=XXXXXXXX-XXXX-XXXX-XXXX-XXXXXXXXXXXX" `
  -PublisherDisplayName "Your Display Name" `
  -SkipEditorBuild
```

The output package is written to `artifacts\msix\WinStickies-1.0.1.0-x64.msix`.

---

## 3. Local Sideloading, WACK Testing & Store Submission

### A. Test Locally & Run WACK (Self-Signed Build)

Before submitting to Partner Center, verify install, startup task toggling, note creation, and Windows App Certification Kit (WACK) checks using a **local self-signed** build:

```powershell
.\scripts\Build-Msix.ps1 -Version "1.0.1.0" -Architecture x64 -SelfSign
```

Install the local dev certificate once (elevated PowerShell) and sideload the MSIX:

```powershell
Import-Certificate `
  -FilePath ".\artifacts\msix\WinStickies-DevCert.cer" `
  -CertStoreLocation "Cert:\LocalMachine\TrustedPeople"

Add-AppxPackage -Path ".\artifacts\msix\WinStickies-1.0.1.0-x64.msix"
```

Run **Windows App Certification Kit (WACK)**:
1. Open **Windows App Cert Kit** from the Start Menu (installed with the Windows 11 SDK).
2. Select **Validate Store App** → pick **WinStickies** (or **Validate MSIX Package** → point to the `.msix`).
3. Verify all checks pass (packaged launch, suspend/shutdown, manifest schema, visual assets, and no forbidden APIs).
4. Uninstall the dev sideload build after testing:

```powershell
Get-AppxPackage *WinStickies* | Remove-AppxPackage
```

### B. Upload the Unsigned Store `.msix` to Partner Center

1. **Always rebuild WITHOUT `-SelfSign`** using your real Partner Center `PackageName`, `Publisher`, and `PublisherDisplayName`.
2. In Partner Center → your submission → **Packages**, upload `artifacts\msix\WinStickies-<version>-x64.msix` (and `-arm64.msix` if built).
3. Microsoft automatically signs the package with the official Microsoft Store certificate during certification.

---

## 4. Partner Center Certification Notes (`runFullTrust` Justification)

Because WinStickies is a native WPF / `.NET 10` desktop utility that integrates with the Windows 11 shell, it declares `<rescap:Capability Name="runFullTrust" />`. Paste the following into **Submission options → Notes for certification**:

```text
Justification for runFullTrust restricted capability:

WinStickies is a native Windows 11 desktop sticky notes application (WPF / .NET 10) designed to float lightweight note windows alongside other desktop applications and optionally suggest notes relevant to the user's active window. It requires runFullTrust for standard Win32 desktop integration APIs that are unavailable inside an AppContainer sandbox:

1. Desktop Window Management & Magnetic Snapping: Uses Win32 DWM APIs (DwmSetWindowAttribute for Windows 11 rounded corners, Mica/Acrylic backdrop, and dark mode) and monitor/window geometry APIs (MonitorFromRect, GetMonitorInfo, SetWindowPos) to snap sticky notes magnetically to display edges and other notes across multi-monitor DPI setups.
2. Event-Driven Contextual Note Suggestions (0% idle CPU): Uses SetWinEventHook (EVENT_SYSTEM_FOREGROUND, EVENT_OBJECT_NAMECHANGE) and Windows UI Automation to detect the currently active desktop window title, process name, or browser address bar URL so users can optionally link notes to specific apps, files, or websites. All data stays 100% local in %LocalAppData%\WinStickies and is never transmitted over the network. Users can pause contextual detection or add excluded apps/domains at any time in Settings.
3. Global Keyboard Shortcuts & System Tray: Uses RegisterHotKey for user-configurable global shortcuts (e.g. Win+Alt+N to create a new note, Win+Alt+H to toggle the Hub) and a standard Windows notification-area tray icon.
4. Optional Startup Task: Uses the declared uap5:StartupTask ("WinStickiesStartup", disabled by default) so users can opt in to launching WinStickies at sign-in via Settings or Windows Task Manager.
5. Local Rich-Text Editor & Storage: Hosts a locally bundled TipTap/ProseMirror editor inside a shared WebView2 environment mapped strictly to local virtual hosts (https://appassets.local and https://attachments.local), with zero remote scripts or telemetry.

Test instructions:
- Launch WinStickies from Start Menu. The compact Hub opens in the bottom-right corner and a tray icon appears.
- Click "+ New note" (or press Win+Alt+N) to open a floating sticky note. Double-click its top bar to toggle Window Shade collapse/expand, drag near screen edges to test magnetic snapping, and test rich Markdown formatting + image paste.
- Open Settings to verify theme/backdrop switching, global hotkeys, privacy exclusions, and the "Start with Windows" StartupTask toggle.
```

---

## 5. Privacy Policy & Microsoft Store Listing Copy

### Privacy Policy URL
Enter this URL in Partner Center → **Store listings → English (United States) → Privacy policy URL**:

```text
https://winstickies.pages.dev/privacy
```

### Category & Pricing
- **Category:** Productivity
- **Subcategory:** Notes & lists (or Utilities & tools)
- **Pricing:** Free (no ads, no subscriptions, no in-app purchases)
- **Age rating:** Everyone (IARC questionnaire: no violence, no user-to-user sharing, no location/telemetry collection)

### Short Description (up to 100–200 chars)
```text
Native Windows 11 sticky notes combining macOS-style floating notes, live Markdown, Window Shade, magnetic snapping, and contextual note suggestions.
```

### Full Description (ready to paste)
```text
WinStickies brings the best of macOS Stickies and modern Windows 11 design together in one fast, private, native desktop app.

Keep lightweight notes floating right where you work—whether you're coding, researching in a browser, writing documents, or jumping between virtual desktops.

KEY FEATURES
• Floating Notes That Stay Out of Your Way: Borderless, resizable note windows with Always-on-Top pinning, smooth opacity control, and instant Window Shade (double-click any note's title bar to collapse it into a slim strip).
• Magnetic Snapping: Notes snap crisply to monitor edges, corners, work areas (respecting the taskbar), and other open notes—fully multi-monitor and Per-Monitor DPI aware.
• Live Markdown & Rich-Text Editor: Write naturally with headings (H1–H3), bold/italic/underline/strikethrough, checklists, code blocks, quotes, links, text colors, highlights, custom fonts, and paste/drag-and-drop resizable images.
• Compact Hub + Instant Search: Docked cleanly in the bottom-right corner with real note colors, quick filters (All, Open, Linked, Archived), color filtering, and instant full-text search.
• Smart Contextual Suggestions: Link any note to an app, website domain, exact URL, file path, or window title in one click. WinStickies surfaces relevant notes automatically using event-driven detection with 0% idle CPU usage—plus built-in privacy exclusions and private-browsing awareness.
• Native Windows 11 Fluent Look: Authentic Mica and Acrylic backdrops, automatic Light/Dark mode sync, 6 carefully crafted color themes, global keyboard shortcuts, virtual desktop persistence, and clean Markdown/plain-text export.
• 100% Local & Private: Zero accounts, zero cloud sync, zero telemetry, zero remote scripts. Every note and image lives locally on your PC in SQLite.
```

### What's New in This Version
```text
• First Microsoft Store release (v1.0.1).
• Native MSIX packaging with Windows StartupTask integration.
• Live Markdown editor with checklists, formatting toolbar, and resizable images.
• Event-driven contextual note linking with privacy exclusions.
• Windows 11 Mica/Acrylic backdrops, magnetic snapping, Window Shade, and global hotkeys.
```

### Product Features (Store bullet list — max 20)
1. Floating borderless sticky notes with Always-on-Top and adjustable opacity
2. Double-click Window Shade to collapse and expand notes in place
3. Magnetic snapping to screen edges, corners, and other notes (multi-monitor DPI-aware)
4. Live Markdown and rich-text editing with checklists, links, and resizable images
5. Contextual note linking to active apps, websites, files, and window titles (0% idle CPU)
6. Compact bottom-right Hub with real note colors, instant search, and quick filters
7. Native Windows 11 Fluent design with Mica/Acrylic backdrops and automatic Light/Dark theme
8. 100% local SQLite storage with zero telemetry, zero accounts, and Markdown/TXT export

### Search Keywords (max 7)
1. `sticky notes`
2. `notes`
3. `markdown`
4. `stickies`
5. `floating notes`
6. `desktop notes`
7. `productivity`

---

## 6. Distribution Beyond the Microsoft Store

### A. GitHub Releases (Automated)

Pushing a semantic version tag triggers `.github/workflows/release.yml`, which builds `src/editor-web`, runs all xUnit tests, creates the portable `.zip` + `SHA256SUMS.txt`, and publishes a GitHub Release automatically. The unsigned `.msix` is kept as a workflow artifact for Partner Center only, because Windows cannot install it until the Store signs it:

```powershell
git tag v1.0.1
git push origin v1.0.1
```

### B. WinGet (`winget-pkgs`)

1. **Microsoft Store catalog (automatic):** Once published in the Microsoft Store, users can immediately install WinStickies via its Store ID:
   ```powershell
   winget install --source msstore <YourStoreProductId>
   ```
2. **Community repository (`microsoft/winget-pkgs`) via GitHub Release:** Submit the portable `.zip` (or signed `.msix`) using `wingetcreate` or a PR to `manifests/w/WinStickies/WinStickies/1.0.1/`:

```powershell
# Fastest path using wingetcreate
winget install Microsoft.WingetCreate
wingetcreate new https://github.com/usertores/WinStickies/releases/download/v1.0.1/WinStickies-v1.0.1-win-x64-portable.zip
```

Reference YAML templates (`WinStickies.WinStickies`):

**`WinStickies.WinStickies.yaml`** (Version manifest):
```yaml
PackageIdentifier: WinStickies.WinStickies
PackageVersion: 1.0.1
DefaultLocale: en-US
ManifestType: version
ManifestVersion: 1.6.0
```

**`WinStickies.WinStickies.locale.en-US.yaml`** (Default locale manifest):
```yaml
PackageIdentifier: WinStickies.WinStickies
PackageVersion: 1.0.1
PackageLocale: en-US
Publisher: WinStickies Contributors
PublisherUrl: https://github.com/usertores/WinStickies
PublisherSupportUrl: https://github.com/usertores/WinStickies/issues
PrivacyUrl: https://winstickies.pages.dev/privacy
PackageName: WinStickies
PackageUrl: https://github.com/usertores/WinStickies
License: MIT
LicenseUrl: https://github.com/usertores/WinStickies/blob/main/LICENSE
ShortDescription: Native Windows 11 sticky notes with live Markdown, Window Shade, magnetic snapping, and contextual suggestions.
Tags:
  - sticky-notes
  - notes
  - markdown
  - productivity
  - wpf
ManifestType: defaultLocale
ManifestVersion: 1.6.0
```

**`WinStickies.WinStickies.installer.yaml`** (Installer manifest — replace `<SHA256>` from `SHA256SUMS.txt`):
```yaml
PackageIdentifier: WinStickies.WinStickies
PackageVersion: 1.0.1
InstallerType: zip
NestedInstallerType: portable
NestedInstallerFiles:
  - RelativeFilePath: WinStickies.exe
    PortableCommandAlias: winstickies
Installers:
  - Architecture: x64
    InstallerUrl: https://github.com/usertores/WinStickies/releases/download/v1.0.1/WinStickies-v1.0.1-win-x64-portable.zip
    InstallerSha256: <SHA256_FROM_RELEASE_SHA256SUMS>
ManifestType: installer
ManifestVersion: 1.6.0
```

### C. Scoop (`extras` bucket or personal bucket)

Template `bucket/winstickies.json` (replace `<SHA256>` from `SHA256SUMS.txt`):

```json
{
    "version": "1.0.1",
    "description": "Native Windows 11 sticky notes with live Markdown, Window Shade, magnetic snapping, and contextual suggestions.",
    "homepage": "https://github.com/usertores/WinStickies",
    "license": "MIT",
    "architecture": {
        "64bit": {
            "url": "https://github.com/usertores/WinStickies/releases/download/v1.0.1/WinStickies-v1.0.1-win-x64-portable.zip",
            "hash": "<SHA256_FROM_RELEASE_SHA256SUMS>"
        }
    },
    "shortcuts": [
        [
            "WinStickies.exe",
            "WinStickies"
        ]
    ],
    "checkver": {
        "github": "https://github.com/usertores/WinStickies"
    },
    "autoupdate": {
        "architecture": {
            "64bit": {
                "url": "https://github.com/usertores/WinStickies/releases/download/v$version/WinStickies-v$version-win-x64-portable.zip",
                "hash": {
                    "url": "$baseurl/SHA256SUMS.txt"
                }
            }
        }
    }
}
```

### D. Launch & Discovery Checklist

- [ ] **GitHub Release:** Tag `v1.0.1`, verify `release.yml` finishes green and attaches the portable `.zip` and `SHA256SUMS.txt`.
- [ ] **Microsoft Store:** Publish listing with 4–6 clean Windows 11 screenshots (1920×1080 showing floating notes, Window Shade, Hub with contextual suggestions, dark Mica mode, and formatting toolbar).
- [ ] **WinGet & Scoop:** Submit `winget-pkgs` PR and `scoop-extras` PR (once GitHub repo meets community popularity thresholds or via personal Scoop bucket first).
- [ ] **AlternativeTo:** Submit WinStickies as an open-source, free alternative to **Microsoft Sticky Notes**, **Stickies (Zhorn)**, **macOS Stickies**, and **Simple Sticky Notes**.
- [ ] **Product Hunt:** Schedule a Tuesday–Thursday launch with a 30-second GIF/video showing Window Shade, magnetic snapping, and 1-click contextual linking.
- [ ] **Reddit:** Share a genuine, demo-first post (short video + GitHub/Store link, highlighting 100% local privacy & 0% idle CPU) in:
  - `r/Windows11` (respecting self-promotion day/rules)
  - `r/windows`
  - `r/software`
  - `r/dotnet` (technical breakdown of `.NET 10` + `WPF` + `CsWin32` + shared `WebView2` + `SetWinEventHook`)
  - `r/opensource`
