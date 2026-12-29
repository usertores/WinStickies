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

WinStickies is reserved as Store ID `9P3K5HQ2S82H` (https://apps.microsoft.com/detail/9P3K5HQ2S82H), with `-PackageName RafaTorres.WinStickies`, `-Publisher "CN=8DB85C5E-C562-4AAC-8A03-7414E47E7499"` and `-PublisherDisplayName "Rafa Torres"`.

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

On a PC where `%LocalAppData%\WinStickies` doesn't exist yet, the packaged app stores its data in `%LocalAppData%\Packages\RafaTorres.WinStickies_0mr4yb00z4a8e\LocalCache\Local\WinStickies`, and Windows deletes it on uninstall. Where the folder exists, the packaged app uses it. Back it up before testing.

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

### C. Automatic Updates from GitHub

Every `vX.Y.Z` tag runs [`store.yml`](../.github/workflows/store.yml), which builds the MSIX with the Store identity and sends it to certification with the [Microsoft Store CLI](https://learn.microsoft.com/windows/apps/publish/msstore-dev-cli/github-actions). It needs this one-time setup:

1. In Partner Center → **Account settings → Tenants**, create (or associate) a Microsoft Entra tenant. It is free.
2. In **User management → Microsoft Entra applications**, add an application with the **Manager** role and create a key for it.
3. Save four repository secrets (`gh secret set <name>`): `AZURE_AD_TENANT_ID`, `AZURE_AD_APPLICATION_CLIENT_ID`, `AZURE_AD_APPLICATION_SECRET` and `SELLER_ID` (**Account settings → Identifiers**).

To send a version again: `gh workflow run store.yml -f version=X.Y.Z`. Once a submission is created this way, don't edit it in Partner Center: delete it there and send it again.

**Until those secrets exist**, `store.yml` stops at "Check credentials" and the version has to be sent from Partner Center:

1. Build the MSIX with the Store identity (the `-PackageName`, `-Publisher` and `-PublisherDisplayName` values in `store.yml`), or download it from the workflow run.
2. In the [WinStickies overview](https://partner.microsoft.com/dashboard/products/9P3K5HQ2S82H/overview), choose **Start update**, then **Packages**: upload the new MSIX and save. The previous one is removed by itself.
3. In **Store listings → English (United States)**, update *What's new in this version* and anything the release changed.
4. Choose **Submit for certification**. It takes from a few hours to three business days, and is published as soon as it passes.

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

### Short Description
```text
Sticky notes that stay on your desktop. Roll them up, snap them together, and link one to a document so it comes back when you open it.
```

### Full Description (ready to paste)
```text
WinStickies puts sticky notes on your Windows 11 desktop and keeps them where you leave them.

ON THE DESKTOP
• Double-click a note's title bar to roll it up, and again to open it.
• Notes snap to the edges of the screen and to each other.
• Keep a note above other windows, or make it see-through so you can read what's behind it.
• Eight colors.

LINKED TO WHAT YOU'RE WORKING ON
Start a note while a document, program or web page is open and WinStickies saves it as the note's source. When you open it again, the note is at the top of your list, or a small notice offers it. You can turn this off or exclude the programs and sites you choose. Private browser windows are ignored.

WRITING
• Headings, lists, checklists, quotes and code format themselves as you type Markdown. There are buttons for all of them too.
• Paste a screenshot and drag it to the size you want.
• Save any note as a Markdown file, with its images.

ALL YOUR NOTES IN ONE LIST
Closing a note only takes it off the desktop. Search your notes, filter them by color, edit them in the list, archive them, or dock the list to the side of the screen.

WHERE YOUR NOTES ARE
On your PC. There is no account and no sync, so if you want your notes on your phone, this isn't the right app. Uninstalling the app also deletes its notes, so save the ones you want to keep as Markdown files first.

WinStickies is free and open source: https://github.com/usertores/WinStickies
```

### What's New in This Version
Text sent with 1.0.7. Rewrite it for each version with what changed since the last one in the Store:

```text
• LaTeX formulas: type $$ and Enter to start one, and press Enter twice to leave it.
• Edit notes directly in the list.
• Two more colors, Gray and Charcoal.
• Text alignment, line spacing, and text size for just the words you select.
• A single Translucent switch replaces the opacity slider.
• Title bars, menus and window frames are now the ones Windows 11 draws.
```

### Product Features (Store bullet list, max 20)
1. Roll a note up to its title bar with a double-click
2. Notes snap to screen edges and to each other
3. Link a note to a document, program or website
4. Markdown formatting while you type
5. Checklists, code blocks and images
6. Always on top and translucent notes
7. Searchable list that docks to the side of the screen
8. Notes stored on your PC, with no account
9. Light and dark themes
10. Global keyboard shortcuts you can change

### Screenshots
`docs/images/store/` has four 1920×1080 PNG files made from the real app. The Store requires at least 1366×768.

### Search Keywords (max 7)
1. `sticky notes`
2. `notes`
3. `markdown`
4. `stickies`
5. `checklist`
6. `desktop notes`
7. `productivity`

### Spanish Store Listing (`es-ES`, ready to paste)
- **Privacy Policy URL:** `https://winstickies.pages.dev/es/privacidad`
- **Short Description:**
  ```text
  Notas adhesivas y post-its para el escritorio de Windows 11. Enróllalas, pégalas entre sí y vincúlalas a documentos, apps o webs.
  ```
- **Full Description:**
  ```text
  WinStickies deja tus notas adhesivas y post-its en el escritorio de Windows 11 exactamente donde los pones.

  EN EL ESCRITORIO
  • Haz doble clic en la barra superior de una nota para enrollarla, y otra vez para abrirla.
  • Las notas se pegan magnéticamente a los bordes de la pantalla y entre sí.
  • Mantén una nota encima de otras ventanas o hazla translúcida para ver lo que hay detrás.
  • Ocho colores.

  VINCULADAS A LO QUE ESTÁS HACIENDO
  Crea una nota mientras tienes abierto un documento, programa o página web y WinStickies lo guarda como origen. Cuando vuelvas a abrirlo, la nota aparecerá la primera en tu lista o en un aviso discreto. Puedes desactivarlo o excluir las apps y webs que quieras. Las ventanas privadas del navegador se ignoran.

  ESCRITURA Y FORMATO
  • Títulos, listas, casillas de tareas, citas, bloques de código y fórmulas LaTeX se formatean solos al escribir en Markdown. También hay botones para todo.
  • Pega una captura de pantalla y arrástrala para cambiar su tamaño.
  • Exporta cualquier nota como archivo Markdown con sus imágenes.

  TODAS TUS NOTAS EN UNA LISTA
  Cerrar una nota solo la quita del escritorio. Busca en tus notas, fíltralas por color, edítalas directamente en la lista, archívalas o acopla la lista a un lateral de la pantalla.

  DÓNDE ESTÁN TUS NOTAS
  En tu PC. No hay cuenta ni sincronización en la nube, así que si necesitas tus notas en el móvil esta no es tu app. Desinstalar la app borra sus notas, así que exporta primero en Markdown las que quieras conservar.

  WinStickies es gratis y de código abierto: https://github.com/usertores/WinStickies
  ```
- **Search Keywords (max 7):**
  1. `notas adhesivas`
  2. `post-its`
  3. `notas`
  4. `sticky notes`
  5. `markdown`
  6. `notas escritorio`
  7. `productividad`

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
   winget install --source msstore 9P3K5HQ2S82H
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
    InstallerSha256: FA37C3982381BE28BB364D16A6032304C2825D0076420E558B20D34E3328A85A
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
            "hash": "fa37c3982381be28bb364d16a6032304c2825d0076420e558b20d34e3328a85a"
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

### D. Website (`website/`)

Plain HTML, CSS and JavaScript with no build step. The folder holds only files that are published. It is a Cloudflare Pages project with direct upload, so pushing to GitHub does **not** update it. Deploy from the repository root:

```powershell
# Preview with the real headers and routes
npx wrangler pages dev website

npx wrangler pages deploy website --project-name winstickies --branch main
```

- `/assets/*` is cached for a year: give a changed image a new file name. After editing `styles.css` or `app.js`, raise the `?v=` number in the three HTML files.
- The version, size and download link of each release appear in `index.html` (button, install steps and JSON-LD).
- `/privacy` is the policy given to the Store and linked from the app, so keep that address. Update it whenever the app reads, stores or sends something new.

### E. Launch & Discovery Checklist

Ready-to-paste copy for every directory and community launch lives in [`docs/LAUNCH_KIT.md`](LAUNCH_KIT.md).

- [x] **GitHub Release:** Tag `v1.0.1`, verify `release.yml` finishes green and attaches `WinStickies-v1.0.1-win-x64-portable.zip` and `SHA256SUMS.txt`.
- [x] **Official Website & Search Indexing:** Live at `https://winstickies.pages.dev` (`/`, `/es/`, `/privacy`, `/es/privacidad`) with `WebSite` + `SoftwareApplication` Schema.org graph, verified in Google Search Console (`sitemap.xml` submitted) and pushed via IndexNow.
- [x] **Microsoft Store Submission (`9P3K5HQ2S82H`):** App name `WinStickies` reserved (`RafaTorres.WinStickies`), unsigned `WinStickies-1.0.1.0-x64.msix` built and submitted in Partner Center with four `1920×1080` captures (`docs/images/store/`).
  - [x] Listing live at https://apps.microsoft.com/detail/9P3K5HQ2S82H, linked from the website and `README.md`.
  - [x] `1.0.7` published in the Microsoft Store (submission 2).
- [x] **Scoop (Official Bucket):** Published at [`usertores/scoop-winstickies`](https://github.com/usertores/scoop-winstickies) (`scoop bucket add winstickies https://github.com/usertores/scoop-winstickies && scoop install winstickies/winstickies`). *(Submit to `ScoopInstaller/Extras` once the GitHub repo reaches its 75-star threshold.)*
- [x] **WinGet (`microsoft/winget-pkgs`):** Submitted `WinStickies.WinStickies` `1.0.7` in [microsoft/winget-pkgs#515328](https://github.com/microsoft/winget-pkgs/pull/515328) — Microsoft CLA signed and all 10 validation checks passed (awaiting moderator merge). Also installable directly via `winget install --source msstore 9P3K5HQ2S82H`.
- [ ] **AlternativeTo:** Submit WinStickies using the copy in [`docs/LAUNCH_KIT.md`](LAUNCH_KIT.md#1-alternativeto-httpsalternativetonetmanageadd-item).
- [ ] **Product Hunt:** Launch Tuesday–Thursday once the Microsoft Store link is live, using the copy in [`docs/LAUNCH_KIT.md`](LAUNCH_KIT.md#2-product-hunt-httpswwwproducthuntcompostsnew).
- [ ] **Reddit & Hacker News (`Show HN`):** Share using the templates in [`docs/LAUNCH_KIT.md`](LAUNCH_KIT.md#3-reddit) (`r/opensource` & `r/dotnet` anytime; `r/Windows11`, `r/windows`, `r/software` & `Show HN` once the Microsoft Store listing is live).
