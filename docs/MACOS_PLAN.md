# Plan Maestro de Expansión a macOS (`MacStickies`)

Plan completo de producto, arquitectura nativa, distribución **a coste 0 €** (sin cuenta Apple Developer de $99/año ni Mac App Store), integración web/Git y estrategia agresiva de posicionamiento en comunidades de fans de Mac.

---

## 1. Por qué en Mac hay un hueco enorme (aunque macOS ya traiga `Stickies.app`)

Apple incluye dos apps de notas en macOS y **ninguna de las dos resuelve lo que hace WinStickies**:

| Función | `Stickies.app` (nativa de Apple) | `Apple Notes` / `Quick Note` (`Fn+Q`) | Competidores de pago (*Tot* $20, *SideNotes* $20, *Glassnote*) | Nuestra versión Mac (`MacStickies`) |
| :--- | :--- | :--- | :--- | :--- |
| **Markdown en vivo (`###`, código, `- [ ]`)** | ❌ No (solo RTF de los años 90) | ⚠️ Muy limitado (sin Markdown real) | ✅ Sí | ✅ **Sí (TipTap + botones visuales)** |
| **Modo Oscuro real y *Vibrancy* translúcido** | ❌ No (amarillo chillón de Mac OS 9) | ❌ Ventana pesada opaca | ⚠️ Parcial | ✅ **`NSVisualEffectView` nativo** |
| **Cerrar nota sin borrarla (Hub / Archivo)** | ❌ Cerrar = pedir guardar o borrar | ✅ Sí, pero mezclada con miles de notas | ✅ Sí | ✅ **Hub en Menu Bar + lateral** |
| **Vínculo contextual automático (`Source:`)** | ❌ No existe | ⚠️ Solo enlaces sueltos en Safari | ❌ No existe | ✅ **Apps, archivos abiertos (`AXDocument`) y URLs (0 % CPU)** |
| **Window Shade (doble clic para plegar)** | ✅ Sí (`Cmd+M`) | ❌ No | ❌ No | ✅ **Sí (doble clic + `Cmd+M` animado)** |
| **Imantación magnética entre notas + bordes** | ❌ No imanta notas entre sí | ❌ No | ⚠️ Solo barra lateral | ✅ **Snapping Retina multi-monitor** |
| **Carpeta `.md` local (Obsidian / iCloud Drive)** | ❌ Base cerrada `.rtfd` | ❌ Base cerrada SQLite/iCloud | ⚠️ Limitado | ✅ **SQLite local + modo carpeta `.md` opcional** |
| **Precio y licencia** | Gratis (abandonada) | Gratis (atada a iCloud) | **15 € – 25 € o suscripción** | **Gratis, 100 % local y MIT Open Source** |

---

## 2. Nombre, Marca y Estructura en GitHub

### ¿Mismo nombre o nombre nuevo? → **`MacStickies`**
1. **No usar `WinStickies` en Mac:** el usuario purista de Apple (*"Mac sheep"*) rechaza por instinto cualquier `.app` en su carpeta `/Applications` que empiece por **`Win`**. Huele a port de Windows antes siquiera de abrirla.
2. **`MacStickies` está 100 % libre en GitHub:** comprobado contra la API de GitHub (`0` repositorios existentes con el nombre `MacStickies`), evitando cualquier colisión de SEO como la que tuvimos en Windows.
3. **Estrategia de "Apps Hermanas" (`WinStickies` ↔ `MacStickies`):**
   - **Nombre de la app en Mac:** `MacStickies.app` (Bundle ID: `dev.winstickies.macstickies` o `com.usertores.macstickies`).
   - **Repositorios en GitHub:** crear un repositorio hermano **`usertores/MacStickies`** (además de `usertores/homebrew-tap`).
     - *¿Por qué un repo propio para Mac?* Porque los mayores escaparates de Mac en GitHub (`jaywcjlove/awesome-mac` con +120k ⭐ y `serhii-londar/open-source-mac-os-apps` con +42k ⭐) muestran el **lenguaje principal del repo**. Cuando un usuario de `r/macapps` entra a `usertores/MacStickies` y ve la etiqueta **`Swift`** al 85 % + `TypeScript`, sabe al instante que es **nativa de verdad**, no Electron ni un port extraño.
     - Ambos `README.md` se enlazan arriba del todo (*"Looking for Windows 11? → WinStickies"* / *"Looking for macOS? → MacStickies"*), transfiriéndose autoridad SEO y estrellas.

---

## 3. Cómo hacerla 100 % Nativa reutilizando lo que ya está hecho

Para conquistar al público de Mac **no sirve Electron, ni Tauri a secas sin UI nativa, ni Avalonia/MAUI**: notan enseguida cuando los menús, las sombras, el *scroll* o las transiciones no son de AppKit, y penalizan los binarios de +100 MB.

La gran ventaja es que **la parte más compleja ya está escrita y se reutiliza**, mientras que la carcasa nativa de macOS en **Swift 6 + AppKit/SwiftUI** es ligera y directa:

### A. Qué se reutiliza sin reescribir (ya hecho)
1. **`src/editor-web` (100 % reutilizable):**
   - Todo el editor TipTap/ProseMirror (Markdown vivo, `H1`–`H3`, checklists, bloques de código, resaltado, imágenes redimensionables, atajos, temas sincronizados) funciona idéntico dentro del **`WKWebView`** nativo de macOS (que viene integrado en el sistema y añade **0 MB** al tamaño de la app).
   - **Único ajuste en `src/editor-web` (~10 líneas):** abstraer el puente de mensajes para que detecte automáticamente si corre en Windows o en Mac:
     - Windows: `window.chrome.webview.postMessage(payload)`
     - macOS: `window.webkit.messageHandlers.bridge.postMessage(payload)`
   - Los hosts virtuales locales (`appassets.local` y `attachments.local`) se montan en macOS con **`WKURLSchemeHandler`** (`appassets://` y `attachments://`), 100 % offline y compartiendo un único `WKProcessPool` / `WKWebsiteDataStore` para gastar el mínimo de RAM.
2. **Diseño de datos SQLite WAL y reglas de negocio (`WinStickies.Core`):**
   - El esquema SQLite (`notes`, `context_links`, `attachments`, `settings`) se mantiene **100 % compatible** en `~/Library/Application Support/MacStickies/macstickies.db`.
   - La lógica pura (`ContextMatcher` con pesos `100/95/70/50/30`, `PrivacyFilter`, `MarkdownPreviewHelper` y paleta de 6 temas) son ~1.500 líneas limpias sin dependencias que se portan 1:1 a Swift nativo usando `SQLite3` del sistema (o `GRDB.swift`).
   - **Resultado:** binario Universal (`arm64` Apple Silicon + `x86_64` Intel) de **~5 MB** (frente a 85 MB en Windows), arranque instantáneo y consumo mínimo de batería.

### B. Equivalencias exactas `Win32 / WPF` → `AppKit / SwiftUI` nativo

| Componente en Windows (`WinStickies`) | Equivalente 100 % nativo en macOS (`MacStickies`) |
| :--- | :--- |
| `StickyNoteWindow` (WPF borderless) | **`NSPanel` / `NSWindow`** con `.titled`, `.fullSizeContentView`, `titlebarAppearsTransparent = true`, sombras nativas de macOS, `level = .floating` (*Always on Top*) y `alphaValue` (opacidad). |
| `DwmHelper` (Mica / Acrylic) | **`NSVisualEffectView`** con materiales reales de macOS (`.hudWindow`, `.popover`, `.underWindowBackground`) y *Vibrancy* dinámico Claro/Oscuro que deja intuir el fondo de pantalla. |
| `WindowShadeHelper` (doble clic barra) | Doble clic en barra superior **+ atajo clásico `⌘M`** con animación fluida Core Animation (`window.setFrame(..., animate: true)`). |
| `MagneticSnapEngine` (`rcWork` + DPI) | Delegado `NSWindowDelegate` sobre **`NSScreen.visibleFrame`** (respeta solos la **Menu Bar**, el **Notch** de los MacBook y el **Dock** en cualquier borde, en puntos Retina). |
| `HubWindow` + `TrayService` | **`NSStatusItem` en la Menu Bar** (icono monocromo **SF Symbols** `note.text`) que despliega un **`NSPopover`** nativo o panel acoplado lateral, con modo **"Solo Menu Bar (ocultar icono del Dock)"** (`NSApp.setActivationPolicy(.accessory)`). |
| `ForegroundWindowWatcher` (`SetWinEventHook`, 0 % CPU) | **`NSWorkspace.didActivateApplicationNotification`** + **`AXObserver`** (`kAXFocusedWindowChangedNotification` / `kAXTitleChangedNotification`). **0 % CPU en reposo**. |
| `BrowserUrlExtractor` (UI Automation) | **Atributo nativo `kAXDocumentAttribute`** (en macOS, apps como Preview, Xcode, Finder, Pages, Word o TextEdit exponen directamente la ruta exacta `file:///...` del archivo abierto, mejor aún que en Windows) + ScriptingBridge/Accessibility para la URL de **Safari, Arc, Chrome, Brave y Zen/Firefox** (ignorando ventanas privadas y gestores de contraseñas como 1Password/Bitwarden/Keychain). |
| `VirtualDesktopHelper` | **`NSWindow.CollectionBehavior`**: botón por nota para *"Mostrar en todos los Spaces (escritorios)"* (`.canJoinAllSpaces`) o *"Fijar solo en este Space"*. |
| `GlobalHotkeyService` + `StartupTask` | `Carbon` `RegisterEventHotKey` (p. ej. `⌃⌥⌘N` nueva nota, `⌃⌥⌘H` abrir Hub) + **`SMAppService.mainApp`** para arranque nativo al iniciar sesión. |

---

## 4. Funciones "Caramelo" para enamorar a los Fanáticos de Mac

Pequeños añadidos muy baratos de programar en AppKit que en comunidades de Apple marcan la diferencia entre *"otra app más"* y *"la mejor utilidad del año"*:

1. **Importador en 1 clic de la `Stickies.app` original de Apple:**
   - Al abrir `MacStickies` por primera vez, detectar si existen notas en `~/Library/Containers/com.apple.Stickies/Data/Library/Stickies/` y ofrecer **"Importar tus notas actuales de Apple Stickies"** convirtiendo su RTF a Markdown y manteniendo sus colores y coordenadas en pantalla. Cero pereza para migrar.
2. **Modo "Carpeta de archivos `.md`" (compatible con Obsidian e iCloud Drive):**
   - Permitir opcionalmente en Ajustes elegir una carpeta en disco (por ejemplo `~/Library/Mobile Documents/com~apple~CloudDocs/MacStickies/` o una subcarpeta dentro de un **Vault de Obsidian**) donde cada nota se refleje como un `.md` real con *frontmatter* YAML (`color`, `pinned`, `source`).
   - **Efecto colateral brutal:** ganas sincronización gratuita entre Macs vía iCloud Drive/Syncthing sin mantener servidores y te metes en el bolsillo a toda la comunidad de **Obsidian**.
3. **Continuity Camera ("Importar foto o escaneo desde el iPhone"):**
   - Implementando `NSServicesMenuRequestor` en AppKit (~20 líneas de Swift), macOS habilita gratis en el clic derecho de cualquier nota **"Hacer foto / Escanear documento / Añadir boceto desde iPhone o iPad"**. Es puro ADN Apple.
4. **Menu Bar-only + Quick Drop (arrastrar al icono del reloj):**
   - Arrastrar cualquier texto, enlace, imagen o archivo encima del icono de `MacStickies` en la Menu Bar crea al instante una nota vinculada a ese archivo/URL.
5. **macOS Services, Apple Shortcuts (`AppIntents`) y Extensión oficial para Raycast:**
   - Seleccionar texto en cualquier app → clic derecho → *Servicios → "Nueva nota en MacStickies vinculada a esta fuente"*.
   - Acciones nativas para la app **Atajos (Shortcuts)** de Apple y un comando gratuito en la **Raycast Store** (en Mac, Raycast es religión).
6. **Barra de menús nativa impecable y atajos Mac reales:**
   - `⌘N` nueva nota, `⌘F` buscar, `⌘M` plegar (*Window Shade*), `⌘,` Ajustes (ventana de ajustes con pestañas estilo macOS `NSToolbar`), `⌥⌘T` ocultar/mostrar barra de formato, `⌃⌘Space` selector de emojis nativo.

---

## 5. Distribución 100 % Gratuita (Sin pagar los $99/año de Apple Developer ni Mac App Store)

### El obstáculo real: Gatekeeper en macOS Sequoia / Tahoe sin pagar a Apple
Sin cuenta de pago de Apple ($99/año) no hay certificado `Developer ID` ni *Notarization*. Si un usuario descarga un `.dmg` normal desde Safari, macOS le añade el flag `com.apple.quarantine` y **Gatekeeper bloquea la apertura** obligando a ir a *Ajustes del Sistema → Privacidad y Seguridad → Abrir de todos modos*. Además, el repo oficial `Homebrew/homebrew-cask` ya no acepta paquetes nuevos sin notarizar.

### Cómo superarlo gratis y con experiencia de 1 clic

1. **Compilación gratuita en GitHub Actions (`macos-15` runner, gratis en repos públicos) + Firma Ad-Hoc (`codesign --sign -`):**
   - Aunque no pagues a Apple, firmar el bundle con firma *ad-hoc* (`codesign --force --deep --sign - MacStickies.app`) es **100 % gratis**, obligatorio para que los chips Apple Silicon (`M1`–`M4`) ejecuten código nativo sin errores y necesario para que macOS recuerde el permiso de Accesibilidad.
2. **Canal principal (0 avisos de Gatekeeper): Tu propio Homebrew Tap (`usertores/homebrew-tap`):**
   - Igual que creamos `usertores/scoop-winstickies` en Windows, en Mac creas el repo `usertores/homebrew-tap` con `Casks/macstickies.rb` incluyendo un bloque `postflight` que limpia automáticamente el flag de cuarentena al instalar:
     ```ruby
     postflight do
       system_command "/usr/bin/xattr",
                      args: ["-dr", "com.apple.quarantine", "#{appdir}/MacStickies.app"],
                      sudo: false
     end
     ```
   - **Instalación para el usuario en 1 comando:**
     ```bash
     brew install --cask usertores/tap/macstickies
     ```
   - Se instala en `/Applications/MacStickies.app` y **abre a la primera sin un solo aviso de Gatekeeper**.
3. **Descarga directa `.dmg` en GitHub Releases + Actualizaciones con `Sparkle 2`:**
   - Para quien prefiera descargar el `.dmg` desde la web: incluir en la sección *Install* de la web una nota honesta de 2 líneas (igual que hicimos con SmartScreen en Windows): *"MacStickies is free and open source, so we don't pay Apple $99/year for a commercial certificate. Install via Homebrew for zero prompts, or click 'Open Anyway' once in System Settings → Privacy & Security."* (En el mundo open-source de Mac todo el mundo conoce este flujo por apps famosas como *Pearcleaner*, *Ice* o *MiddleClick*).
   - `Sparkle 2` firma las actualizaciones con tu propia clave criptográfica **EdDSA (Ed25519)** gratuita (no necesita certificado de Apple), así que una vez instalada, la app **se actualiza sola en 1 clic desde dentro** sin volver a pasar por Gatekeeper.
4. **Otros gestores gratuitos sin coste de cuenta Apple:**
   - **MacPorts (`Portfile`)** y **Nix (`nixpkgs` / `nix-darwin`)**: compilan o instalan localmente sin cuarentena de navegador.
   - **Raycast Store (`raycast/extensions`)**: publicar una extensión companion oficial (*"MacStickies — Create & Search Sticky Notes"*) es 100 % gratis, pasa revisión de Raycast (no pide cuenta Apple de $99) y pone tu marca delante de cientos de miles de usuarios de Mac dentro de su propio launcher.

*(Nota: si en el futuro la app recibe $100 en GitHub Sponsors / Ko-fi de los propios usuarios de Mac, se puede autofinanciar la notarización sin poner un euro de tu bolsillo).*

---

## 6. Web, SEO y Presencia Unificada

1. **Web interactiva adaptada por sistema operativo (`winstickies.pages.dev` + `macstickies.pages.dev`):**
   - El escritorio interactivo actual en `website/app.js` **ya funciona en Safari y Chrome de Mac**.
   - Añadir un selector limpio arriba **`Windows 11` | `macOS`** (que detecte automáticamente el sistema del visitante por `navigator.userAgent` para mostrarle su versión por defecto):
     - En **macOS**: cambia los atajos a `⌘` / `⌥`, muestra capturas reales de macOS con *Vibrancy* + Menu Bar, cambia la tabla comparativa a **`MacStickies` vs `Apple Stickies` vs `Apple Quick Note`**, y destaca arriba el botón de copiar `brew install --cask usertores/tap/macstickies` junto al `.dmg` Universal (`Apple Silicon & Intel`).
   - Desplegar también el proyecto gemelo gratuito **`macstickies.pages.dev`** en Cloudflare Pages (con su propio `sitemap.xml`, `IndexNow`, Google Search Console y grafo `Schema.org` `SoftwareApplication` con `"operatingSystem": "macOS 14.0+"` en inglés y español).
2. **Keywords SEO de alta intención y baja competencia gratuita en Google:**
   - `"markdown sticky notes mac"` / `"macos stickies markdown"`
   - `"apple stickies alternative"` / `"macos stickies dark mode"`
   - `"free sidenotes alternative mac"` / `"open source sticky notes macos"`
   - `"menu bar sticky notes mac"` / `"floating markdown notes obsidian mac"`

---

## 7. Plan de Promoción y Posicionamiento ("Dónde viven los locos del Mac")

Los usuarios de Mac son muchísimo más activos recomendando, coleccionando y votando utilidades de escritorio que los de Windows. Este es el mapa completo de ataque:

### A. Subreddits clave (ordenados por impacto y ángulo exacto para cada tribu)

| Subreddit | Tamaño / Perfil | Ángulo ganador del post |
| :--- | :--- | :--- |
| **`r/macapps`** | ~250k+ (El templo mundial de utilidades Mac) | `[Free / Open Source]` *"Apple hasn't updated Stickies.app in 20 years, so I built a 5 MB native Swift replacement with live Markdown, Dark Mode vibrancy, Menu Bar hub, and file/URL context linking"*. Vídeo de 20 s obligatorio. Destacar: **Native Swift/AppKit (not Electron), MIT, 0% idle CPU, no subscription**. |
| **`r/AppleNotesGang`** | Comunidad fanática específica de **Notas de Apple** | No atacar a Apple Notes: presentarla como **el compañero ligero de escritorio que `Stickies.app` y `Quick Note (Fn+Q)` deberían haber sido** para notas rápidas flotantes con bloques de código, checklists y vínculo al PDF/web que tienes abierto sin ensuciar tus carpetas de Apple Notes. |
| **`r/ObsidianMD`** | ~260k+ (Obsesos del Markdown local) | Si activamos el modo carpeta `.md`: *"Native macOS floating sticky notes backed directly by a folder inside your Obsidian Vault"*. Resuelve una de las mayores quejas de Obsidian (tener que abrir toda la app para una nota rápida flotante). |
| **`r/PKMS` y `r/NoteTaking`** | ~150k+ combinados | Enfoque *Local-first & Contextual Recall*: cómo una nota reaparece automáticamente cuando vuelves a abrir un PDF académico, documento o URL sin subir nada a la nube ni usar IA invasiva. |
| **`r/macos` y `r/mac`** | +3 millones combinados | Vídeo corto enseñando *Window Shade* con doble clic, notas semitransparentes encajándose magnéticamente y el importador en 1 clic desde la `Stickies.app` clásica. |
| **`r/raycastapp` y `r/Alfred`** | ~60k+ *power users* puros | Presentar la integración con Raycast / URL schemes (`macstickies://new`) para capturar notas flotantes sin tocar el ratón. |
| **`r/macsetups`** | ~350k+ (Estética de escritorio) | Captura minimalista de un escritorio Mac oscuro con 2 notas translúcidas alineadas al milímetro con código y checklist. |
| **`r/swift` y `r/macosprogramming`** | Desarrolladores Apple | Desglose técnico: `NSPanel` flotante + `NSVisualEffectView` + `AXObserver` (0 % CPU) + `WKURLSchemeHandler` compartido. |
| **`r/opensource` y `r/SideProject`** | Comunidad general FOSS | Historia de las dos apps hermanas nativas (`WinStickies` en `.NET 10/WPF` + `MacStickies` en `Swift/AppKit`) compartiendo el mismo motor Markdown y formato SQLite. |

> *(Nota sobre un subreddit solo de `Stickies.app`: los subforos diminutos de sticky notes están muertos; toda la conversación real sobre `Stickies.app` y alternativas ocurre a diario dentro de **`r/macapps`**, **`r/AppleNotesGang`** y **`r/macos`**).*

### B. Listas "Awesome" de GitHub (Tráfico eterno + Backlinks de altísima autoridad)
Abrir Pull Requests en cuanto esté la `v1.0.0` publicada:
1. **`jaywcjlove/awesome-mac`** (+120.000 ⭐) → sección *Notes*, marcando los iconos de *Open-Source* y *Freeware*.
2. **`serhii-londar/open-source-mac-os-apps`** (+42.000 ⭐) → sección *Notes* con el tag `[Swift]`.
3. **`milanaryal/awesome-macos`**, **`open-saas-directory/awesome-native-macosx-apps`** y **`Axorax/awesome-free-apps`**.

### C. Directorios y Blogs especializados en Apps Indie de Mac ("Webs de ese palo")
1. **`MacMenuBar.com`:** el directorio n.º 1 del mundo dedicado exclusivamente a apps que viven en la Menu Bar de macOS. Envío gratuito y tráfico súper cualificado.
2. **`Thriftmac.com`:** directorio curado solo de **apps gratuitas y open-source para Mac** (muy consultado por usuarios hartos de suscripciones y de Setapp).
3. **`AppAddict.app` (blog de Lou Plummer):** uno de los reseñadores más respetados de utilidades gratuitas de Mac (suele descubrir apps en `r/macapps` y escribir reseñas completas que posicionan genial en Google).
4. **`OpenAlternative.co` y `AlternativeTo.net`:** dar de alta `MacStickies` como alternativa gratuita/open-source a **Apple Stickies**, **SideNotes**, **Tot**, **Floaters**, **Unclutter** y **Glassnote**.
5. **`MacUpdate.com` y `Softpedia Mac`:** directorios clásicos de altísima autoridad de dominio (`DR 85+`) que empujan el nombre de marca al top de Google en pocos días.
6. **`MacNative.io`, `IndieGoodies`, `DevHunt.org` y `Open-Launch.com`:** escaparates modernos de lanzamientos indie nativos y open-source.
7. **`Raycast Store` (`raycast.com/store`):** directorio gratuito integrado en el propio Mac de los usuarios.

### D. Foros Apple, Hacker News y Newsletters
1. **Hacker News (`Show HN`):** en Hacker News casi todo el público usa Mac. Un `Show HN: MacStickies – Open-source native Swift replacement for macOS Stickies with Markdown and file/URL linking` con instalación `brew install` tiene aún más potencial viral en portada de HN que la versión de Windows.
2. **Foros de `MacRumors` (subforo *Mac Apps and Mac App Store*):** hilo oficial de presentación con capturas y roadmap; Google indexa `forums.macrumors.com` casi al instante.
3. **Product Hunt (lanzamiento dedicado para Mac):** con vídeo corto de 30 s en escritorio macOS.
4. **Radares y newsletters indie/open-source:** enviar nota corta a **Brett Terpstra** (`brettterpstra.com`, referente histórico de herramientas Markdown en Mac), **MacStories** (*Indie App Spotlight*), **Console.dev** (selecciona 3 herramientas open-source gratuitas cada jueves) y **Changelog News**.

---

## 8. Fases de Ejecución Recomendadas (Orden para ir rápido)

1. **Fase 1 — Base compartida del editor (medio día):**
   - Añadir en `src/editor-web` el adaptador dual `WebView2` / `WKWebView` (`window.chrome.webview` vs `window.webkit.messageHandlers`) y soporte para `appassets://` + `attachments://`.
2. **Fase 2 — App nativa `MacStickies` MVP en Swift 6 + AppKit (3–5 días):**
   - `SQLite` compatible con el esquema actual + port directo de `ContextMatcher` y `PrivacyFilter`.
   - `NSPanel` flotante con `NSVisualEffectView` (*Vibrancy* en los 6 colores Claro/Oscuro), *Window Shade* (`⌘M` + doble clic), opacidad, *Always on Top*, `NSScreen` magnetic snapping y `WKWebView` compartido.
   - `NSStatusItem` en la Menu Bar con `NSPopover` (Hub con búsqueda, filtros y edición rápida).
3. **Fase 3 — Motor contextual macOS + Extras "Mac Sheep" (2–3 días):**
   - `NSWorkspace` + `AXObserver` (0 % CPU) + lectura de `kAXDocumentAttribute` (archivos abiertos) y URLs de Safari/Arc/Chrome/Brave.
   - Importador en 1 clic desde `Stickies.app`, modo carpeta `.md` (Obsidian/iCloud Drive), *Continuity Camera* y menú *Services*.
4. **Fase 4 — Empaquetado a 0 € y Web (1 día):**
   - GitHub Actions en `usertores/MacStickies` compilando `.dmg` Universal (`arm64` + `x86_64`) con firma *ad-hoc* + `Sparkle 2` EdDSA.
   - Publicación del Homebrew Tap `usertores/homebrew-tap` (`postflight` sin Gatekeeper).
   - Selector `Windows 11 | macOS` en `winstickies.pages.dev` y despliegue de `macstickies.pages.dev`.
5. **Fase 5 — Oleada de lanzamiento Mac:**
   - Día 1: PRs a `awesome-mac`, `open-source-mac-os-apps`, alta en `MacMenuBar`, `Thriftmac`, `AlternativeTo`, `OpenAlternative` y `MacRumors`.
   - Día 2–3: Post con vídeo nativo en `r/macapps` + `r/AppleNotesGang` + `r/ObsidianMD`.
   - Día 4: `Show HN` en Hacker News y lanzamiento en Product Hunt / DevHunt + extensión en Raycast Store.
