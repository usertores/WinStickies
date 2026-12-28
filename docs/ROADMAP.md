# WinStickies — Roadmap y lista de tareas

Lista organizada del estado actual y las mejoras pendientes para pulir WinStickies al nivel de macOS Stickies + Windows Sticky Notes.

## Ya implementado
- [x] `AGENTS.md` con arquitectura, convenciones y comandos del repositorio.
- [x] Selector de color desplegable (lista con muestras de color y check) en `StickyNoteWindow`.
- [x] Botón `×` en `HubWindow` para cerrar la aplicación (y `—` para ocultar en la bandeja del sistema).
- [x] Rediseño Fluent/Windows 11 de botones, botón `+ Nueva nota`, campo de búsqueda, scrollbars y tarjetas en sus colores reales en `HubWindow` y barra de título de `StickyNoteWindow`.
- [x] Filtros rápidos en `HubWindow` (*Todas*, *Abiertas*, *Vinculadas*, *Archivadas* con restauración y filtro por color), cambio de color desde menú contextual, y confirmación al eliminar.
- [x] Barra de formato plegable (`FormatToolbarControl`) con estilos Fluent Win11 (`ComboBox` redondeados), iconos vectoriales `Path`, contraste en tema oscuro `Grafito`, fuentes del sistema dinámicas, tamaño (`Ctrl++`/`Ctrl+-`/`Ctrl+0`), `B`/`I`/`U`/`S`, `H1`/`H2`/`H3`, citas (`blockquote`), listas/checklist, código, fórmulas LaTeX (KaTeX), color de texto, resaltado, diálogo `InsertLinkDialog` e inserción de imagen desde archivo.
- [x] Menú contextual nativo en `StickyNoteWindow` (renombrar título inline, pegar sin formato, insertar enlace/imagen, colapsar/desplegar, siempre visible, *Translucent* como en macOS Stickies, duplicar, exportar `.md`/`.txt`, archivar y eliminar con confirmación).
- [x] Imágenes pegadas (`Ctrl+V`) y arrastradas (*drag & drop*) con redimensionado (`50%`/`75%`/`100%` y tirador), registro en tabla `attachments` y limpieza al borrar notas, debounce de guardado de geometría (350 ms), snapping magnético DPI-aware y persistencia por escritorio virtual (`VirtualDesktopHelper`).
- [x] Motor contextual completo: `EVENT_SYSTEM_FOREGROUND` + `EVENT_OBJECT_NAMECHANGE` (cambio de pestaña en navegadores), extracción mejorada de archivos activos (`BrowserUrlExtractor`), `PrivacyFilter` (apps/dominios excluidos y navegación privada), pausa contextual e indicador en bandeja (`TrayService`), popover `ContextLinksFlyoutControl` (vincular por App/Dominio/URL/Archivo/Título y eliminar vínculos) y píldora discreta `ContextToastWindow` cuando el Hub está oculto.
- [x] Estética nativa Windows 11 y sistema: Mica/Acrylic real (`DWMWA_SYSTEMBACKDROP_TYPE` con fallback limpio), tema Claro/Oscuro automático según Windows (`AppsUseLightTheme`), ventana Fluent de **Ajustes** (`SettingsWindow` sobre `SettingsRepository`), atajos globales configurables (`Win+Alt+N`, `Win+Alt+H`, `Win+Alt+Space`, `Win+Alt+L`, `Win+Alt+C`), arranque con Windows (`StartupRegistrationHelper`) e icono multi-resolución `app.ico`.
- [x] Marco, barra de título, menús, desplegables y tooltips nativos (dibujados por Windows), interruptores Windows 11, barras de desplazamiento finas y menú de bandeja Fluent.

---

## Pendiente (V2 / Futuro)
- [ ] **Extensión companion opcional para navegadores (V2):** Native Messaging para URL exacta, título real y favicon incluso cuando UI Automation esté limitado.
- [x] **Empaquetado instalable (MSIX / instalador):** script de instalación de usuario (`scripts/Install-WinStickies.ps1`), release portable self-contained (`v1.0.1`), bucket oficial de Scoop (`usertores/scoop-winstickies`), PR en WinGet (`microsoft/winget-pkgs#515328`) y paquete MSIX `1.0.1.0` enviado a Microsoft Store (`9P3K5HQ2S82H`).
- [ ] **Animación fluida de Window Shade:** interpolación animada de altura al colapsar/desplegar una nota adhesiva.
- [ ] **Versión 100 % nativa para macOS (`MacStickies`):** app hermana en `Swift 6 + AppKit` reutilizando `src/editor-web` (`WKWebView`) y el esquema SQLite/contextual, con distribución gratuita vía Homebrew Tap + `.dmg` (sin Mac App Store). Plan detallado de arquitectura, distribución y promoción en [`docs/MACOS_PLAN.md`](MACOS_PLAN.md).
