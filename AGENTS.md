# AGENTS.md — WinStickies

Guía operativa para cualquier agente o desarrollador que trabaje en este repositorio.

## Resumen del producto
**WinStickies** es una aplicación nativa de notas adhesivas para Windows 11 que combina:
- **Comportamiento tipo macOS Stickies:** ventanas sin bordes, redimensionables, *always on top*, modo translúcido, **Window Shade** (doble clic en la barra superior para colapsar/restaurar), **snapping magnético** a bordes/esquinas de monitor y otras notas, y editor Markdown en vivo con imágenes.
- **Funciones tipo Windows Sticky Notes:** **Hub** compacto en la esquina inferior derecha con todas las notas en sus colores reales, búsqueda, cierre rápido y **sugerencias contextuales** vinculadas a apps, archivos o webs activas.

## Stack y arquitectura
- **Runtime:** `.NET 10` (`net10.0` para Core/Tests, `net10.0-windows` para Interop/App).
- **UI:** `WPF` con diseño nativo Windows 11 (Fluent), `PerMonitorV2` DPI-aware.
- **Win32 / Contexto:** `Microsoft.Windows.CsWin32` (`NativeMethods.txt`) + `System.Windows.Automation` (UI Automation).
- **Editor enriquecido:** `TipTap` / `ProseMirror` (Vite + TypeScript) empaquetado localmente en `src/WinStickies.App/Assets/editor` y montado en un **único `CoreWebView2Environment` compartido**.
- **Persistencia:** `Microsoft.Data.Sqlite` en modo WAL (`%LocalAppData%\WinStickies\winstickies.db`) + imágenes en `%LocalAppData%\WinStickies\attachments\`.

### Capas
| Proyecto / Carpeta | Responsabilidad |
| :--- | :--- |
| `src/WinStickies.Core` | Modelos de dominio (`StickyNote`, `NoteContextLink`, `NoteAttachment`, `ActiveContext`, `AppSettings`), persistencia SQLite (`DatabaseInitializer`, `NoteRepository`, `AttachmentRepository`, `SettingsRepository`), `ContextMatcher`, `DisplayArrangement`, `PrivacyFilter` y `MarkdownPreviewHelper`. Sin dependencias de UI ni Win32. |
| `src/WinStickies.Interop` | Todo P/Invoke Win32 (vía `CsWin32`), `DwmHelper` (Mica/Acrylic, tema claro/oscuro y marco nativo), `NativeWindowFrame` (barra de título nativa), `MagneticSnapEngine`, `DisplayLayoutHelper`, `WindowShadeHelper`, `VirtualDesktopHelper`, `GlobalHotkeyService`, `StartupRegistrationHelper`, `ForegroundWindowWatcher` y `BrowserUrlExtractor`. |
| `src/WinStickies.App` | Aplicación WPF: `App`, `Assets/app.ico`, `Styles/FluentControls.xaml`, `Controls/` (`FlyoutSurface`, `NativeFlyout`, `SmoothScroll`), `Services/` (`NoteThemePalette`, `NoteCardItem`, `AppSettingsService`, `NoteExportHelper`, `SharedWebViewEnvironment`, `NoteWindowManager`, `DisplayChangeTracker`, `TrayService`), `Views/` (`StickyNoteWindow`, `FormatToolbarControl`, `ContextLinksFlyoutControl`, `ContextToastWindow`, `InsertLinkDialog`, `HubWindow`, `SettingsWindow`). |
| `src/editor-web` | Frontend TypeScript del editor TipTap (Markdown vivo, `H1`–`H3`, citas, bloques de código y de LaTeX (`$$`, KaTeX local en `mathBlock.ts`), enlaces, pegar sin formato, `Ctrl++`/`Ctrl+-` por selección o línea, alineación e interlineado, imágenes arrastrables y redimensionables, color de texto y resaltado). Al modificarlo hay que recompilar con `npm run build` para actualizar `src/WinStickies.App/Assets/editor`. |
| `website/` | Web estática (`https://winstickies.pages.dev/`) en inglés y español (`/`, `/es/`, `/privacy`, `/es/privacidad`, `404.html`), desplegada en Cloudflare Pages (`winstickies`). |
| `tests/WinStickies.Core.Tests` | Tests unitarios `xUnit`: `ContextMatcherTests`, `PersistenceTests`, `NotePlacementTests`, `AppSettingsTests` y `PrivacyAndContextTests`. |

Documentación adicional:
- [`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md) — diseño técnico detallado y esquema SQLite.
- [`docs/ROADMAP.md`](docs/ROADMAP.md) — lista viva de tareas pendientes y mejoras planificadas.

## Comandos habituales
Ejecutar desde `C:\Dog\WinStickies`:

```powershell
# Compilar editor local (solo si se toca src/editor-web)
cd src\editor-web
npm install
npm run build
cd ..\..

# Compilar solución completa
dotnet build WinStickies.sln

# Ejecutar tests unitarios
dotnet test WinStickies.sln --no-build

# Arrancar la aplicación
dotnet run --project src\WinStickies.App

# Desplegar la web en Cloudflare Pages (tras commit y push a main)
npx --yes wrangler pages deploy website --project-name=winstickies --branch=main --commit-dirty=false
```

## Convenciones obligatorias
1. **Un solo `CoreWebView2Environment`:** toda instancia de `WebView2` debe inicializarse mediante `SharedWebViewEnvironment`. Nunca crear entornos separados por nota.
2. **Temas de color sincronizados:** los 8 temas (`yellow`, `blue`, `green`, `pink`, `purple`, `silver`, `charcoal`, `gray`) viven en `NoteThemePalette.cs` y deben coincidir con los selectores `html[data-theme="..."]` en `src/editor-web/src/styles.css`. Tanto `StickyNoteWindow` como las tarjetas del `HubWindow` deben usar `NoteThemePalette` (nunca hardcodear blanco ni colores sueltos).
3. **Estética nativa Windows 11:** no dejar controles WPF con apariencia clásica gris/cuadrada. Reutilizar estilos en `src/WinStickies.App/Styles/FluentControls.xaml` y usar iconos vectoriales `Path` (evitar emojis de color inconsistentes en barras de título/botones).
   - El marco, las esquinas y la sombra de ventanas y menús los pone Windows (`NativeWindowFrame`, `DwmHelper`, `FlyoutSurface`); no dibujar bordes, `CornerRadius` ni `DropShadowEffect` en la raíz de una ventana o de un `Popup`.
   - Botones de la barra de título con `CaptionMinimizeButtonStyle` / `CaptionCloseButtonStyle`, a ras de la esquina y **sin tooltip**. Los tooltips son solo para botones de icono cuya función no es evidente; nunca repiten un texto visible.
   - Cursor de flecha en toda la app; la mano, solo en enlaces web. Las opciones sí/no usan `FluentToggleSwitchStyle`.
   - No mover texto con `RenderTransform` en las animaciones: WPF lo deja borroso un instante. Usar solo opacidad.
4. **Win32 centralizado:** cualquier API nativa nueva se declara en `src/WinStickies.Interop/NativeMethods.txt` y se encapsula en `WinStickies.Interop`. No añadir `DllImport` ad-hoc en vistas WPF.
5. **Detección contextual con 0 % CPU en reposo:** basada en eventos (`SetWinEventHook`), con debounce y manejo seguro de excepciones; nunca sustituir por bucles de polling continuo.
6. **Multi-monitor y DPI:** `MagneticSnapEngine` y `HubWindow.DockBottomRight` deben respetar `rcWork` / `SystemParameters.WorkArea` y `PerMonitorV2`.
7. **Seguridad y privacidad del editor:** el editor WebView2 carga únicamente desde hosts virtuales locales (`https://appassets.local/` y `https://attachments.local/`). No cargar scripts remotos.
8. **Estado de notas y datos locales:** no borrar ni romper compatibilidad de columnas en SQLite (`is_collapsed`, `expanded_height`, `context_links`, etc.). Cualquier cambio de esquema debe ser aditivo/migrable.
9. **Publicación automática al terminar cambios:** tras verificar cualquier cambio en la app o en `website/`, hacer directamente `git commit` (en inglés, siguiendo el estilo del repo) y `git push origin main` sin esperar confirmación adicional. Si además se modificó `website/`, desplegar en Cloudflare Pages (`npx --yes wrangler pages deploy website --project-name=winstickies --branch=main --commit-dirty=false`), y si cambió `website/styles.css` o `website/app.js`, subir el parámetro `?v=N` en todas las páginas HTML de `website/` que lo referencien (`index.html`, `es/index.html`, `privacy.html`, `es/privacidad.html`, `404.html`).
10. **Todo cambio en la app sale con su versión, en todas partes:** no dar por terminado un cambio de la app hasta completar la lista, sin que haga falta pedirlo:
    - Subir la versión en `WinStickies.App.csproj`, `scripts/Install-WinStickies.ps1` y `scripts/Build-Msix.ps1`; commit, push y etiqueta `vX.Y.Z` (GitHub compila el release).
    - **Microsoft Store:** el release lanza `store.yml`, que compila y envía el MSIX a certificación. Comprobar que termina en verde. Mientras falten sus credenciales, enviarlo desde Partner Center con el navegador (pasos en [`docs/PUBLISHING.md`](docs/PUBLISHING.md), 3C).
    - Instalar en el MSI y en el ThinkPad, y comprobar la versión en los dos.
    - Enlaces y versión en `README.md` y `website/` (con su despliegue), manifiesto de Scoop (`usertores/scoop-winstickies`) y de WinGet (`microsoft/winget-pkgs`).

## Rutas en tiempo de ejecución
- Base de datos: `%LocalAppData%\WinStickies\winstickies.db`
- Adjuntos/imágenes: `%LocalAppData%\WinStickies\attachments\`
- Datos de WebView2: `%LocalAppData%\WinStickies\WebView2Data\`

## Verificación antes de dar por terminado un cambio
- `dotnet build WinStickies.sln` sin errores ni advertencias nuevas.
- `dotnet test WinStickies.sln --no-build` con todos los tests en verde.
- Si se modificó `src/editor-web`, comprobar que `npm run build` regeneró `src/WinStickies.App/Assets/editor/`.
- Al añadir lógica pura (parsers, matching, persistencia, helpers de resumen), añadir test en `tests/WinStickies.Core.Tests`.
- Si solo se modificó `website/`, omitir `dotnet build`/`dotnet test`, comprobar la web en varios anchos móviles (desde 280–430 px) y escritorio en EN/ES (sin solapamientos ni overflow horizontal), y tras el deploy confirmar en vivo que `https://winstickies.pages.dev/` sirve el `?v=N` nuevo.
