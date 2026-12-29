# WinStickies — Arquitectura Técnica

## 1. Principios de diseño
- **Nativo y ligero:** `.NET 10 + WPF` para ventanas, `CsWin32` para Win32 directo sin dependencias pesadas, `SQLite` en modo WAL para persistencia instantánea.
- **Un único entorno WebView2 compartido (`CoreWebView2Environment`):** todas las notas comparten el mismo proceso base del motor y cargan el editor desde un host virtual local (`https://appassets.local/`) sin acceso a internet.
- **0 % CPU en reposo para detección contextual:** basada en eventos Win32 (`SetWinEventHook`), nunca en polling continuo.

## 2. Capas del proyecto

### `WinStickies.Core` (lógica pura y persistencia)
- **Modelos:** `StickyNote`, `NoteContextLink`, `NoteAttachment`, `ActiveContext`.
- **SQLite (`%LocalAppData%\WinStickies\winstickies.db`):**
  - `notes`: contenido Markdown, tema, geometría (`x, y, width, height`), estado `is_collapsed` + `expanded_height`, `always_on_top`, `opacity`, tipografía, orden y archivado.
  - `context_links`: vínculos de cada nota a `App`, `Domain`, `Url`, `FilePath` o `WindowTitle`.
  - `note_placements`: posición y tamaño de cada nota para cada disposición de pantallas.
  - `attachments`: imágenes locales guardadas en `%LocalAppData%\WinStickies\attachments\` referenciadas de forma segura.
- **`ContextMatcher`:** puntúa y prioriza sugerencias según especificidad:
  1. `Url` exacta (100 pts)
  2. `FilePath` exacto (95 pts)
  3. `Domain` (70 pts)
  4. `WindowTitle` parcial (50 pts)
  5. `App` / proceso `.exe` (30 pts)

### `WinStickies.Interop` (Win32 + UI Automation)
- **`DwmHelper`:** esquinas, color del borde de 1 px, tema oscuro y Mica/Acrylic, tanto de las ventanas como de los menús (`ApplyFlyoutFrame`). El marco lo dibuja siempre Windows; WPF no pinta bordes ni esquinas propias encima.
- **`NativeWindowFrame`:** hace que una ventana sin borde se comporte como una normal: animaciones de abrir y minimizar, barra de título arrastrada por Windows (`HTCAPTION`), doble clic y clic derecho en ella.
- **`ForegroundHelper`:** pasa a primer plano una ventana propia; lo usa el menú de la bandeja.
- **`MagneticSnapEngine`:** engancha `WM_WINDOWPOSCHANGING` vía `HwndSource.AddHook` para pegar la nota con un umbral magnético (~10 px físicos escalados por DPI) contra:
  - Área útil del monitor activo (`MonitorFromRect` + `GetMonitorInfo` -> `rcWork`, respetando la barra de tareas).
  - Esquinas de pantalla.
  - Bordes externos e internos de todas las demás notas abiertas.
- **`DisplayLayoutHelper`:** enumera las pantallas conectadas (modelo, límites en píxeles físicos y DPI) y mueve una ventana en píxeles físicos sin pasar por el snapping.
- **`WindowShadeHelper`:** gestiona el doble clic en la barra superior guardando `ExpandedHeight` y reduciendo la ventana a ~30 DIPs con el título visible.
- **`ForegroundWindowWatcher`:** usa `SetWinEventHook(EVENT_SYSTEM_FOREGROUND)` y `EVENT_OBJECT_NAMECHANGE` (con debounce) para notificar cambios de ventana activa.
- **`BrowserUrlExtractor`:** usa `System.Windows.Automation` (UI Automation) para leer la barra de direcciones de Chrome, Edge, Brave, Arc y Firefox, y heurísticas de título/ventana para detectar archivos activos.

### `WinStickies.App` (interfaz WPF)
- **`DisplayChangeTracker`:** avisa un segundo después del último cambio de pantallas. La posición de cada nota se guarda por disposición de pantallas (tabla `note_placements`, clave de `DisplayArrangement`), así que al volver a conectar un monitor cada nota regresa a su sitio, aunque la app se haya cerrado entre medias. Mientras las pantallas cambian no se guarda nada, porque es Windows quien está moviendo las notas. Una nota movida en una pantalla que sigue conectada se queda donde está.
- **`SharedWebViewEnvironment`:** crea una sola vez el `CoreWebView2Environment` y mapea `Assets/editor` a `appassets.local` y `attachments/` a `attachments.local`. Excluye ambos hosts de la resolución DNS (`--host-resolver-rules`), porque el sufijo `.local` retrasa unos 2 s cada navegación.
- **`StickyNoteWindow`:** ventana sin bordes (`WindowStyle=None`), barra superior estilo macOS (color, pin, menú contextual con *Translucent*, menú de formato/vínculos, doble clic para colapsar), redimensionado suave en todos los bordes y host WebView2.
- **`HubWindow`:** ventana compacta anclada a la esquina inferior derecha (`SystemParameters.WorkArea`), plegable/desplegable desde la bandeja del sistema o atajo global, con buscador y sección de **Notas sugeridas para el contexto actual**.
- **`TrayService`:** icono en la bandeja del sistema con el mismo menú Fluent que el resto de la app: nueva nota, lista de notas, pausar detección contextual, ajustes o salir.
- **`Controls/`:** `FlyoutSurface` (superficie de menús, desplegables y tooltips sobre Acrylic), `NativeFlyout` (aloja todos los `Popup` en ventanas normales, no *layered*, para que Windows les ponga sombra y esquinas) y `SmoothScroll` (rueda suave).

### `src/editor-web` (Editor Markdown + Rich Text + Imágenes)
- Basado en **TipTap (ProseMirror)** compilado con Vite a `src/WinStickies.App/Assets/editor`.
- Bloques LaTeX (`mathBlock.ts`): se guardan como `$$ … $$` y los dibuja **KaTeX**, que solo se carga en las notas con fórmulas. Enter en una línea en blanco sale de la fórmula (dos Enter seguidos), a diferencia del bloque de código, donde las líneas en blanco cuentan y hacen falta tres.
- Puente bidireccional `window.chrome.webview.postMessage` <-> `WebMessageReceived`:
  - Carga/guardado de Markdown y tema de color.
  - Comandos de formato (negrita, cursiva, subrayado, resaltado, listas, tareas, fuente/tamaño).
  - Pegar o arrastrar imágenes -> el host C# las guarda en `attachments/` y devuelve `https://attachments.local/<id>.png`.

## 3. Hoja de ruta
- **Fase 1 (Base - Actual):** Estructura completa, SQLite, ventana adhesiva, colapsar doble clic, snapping magnético, Hub abajo-derecha y editor TipTap local.
- **Fase 2 (Formato macOS completo):** Paleta de fuentes/tamaños, estilos avanzados, drag & drop de imágenes con redimensionado, atajos de teclado globales y persistencia de escritorio virtual.
- **Fase 3 (Motor Contextual Windows):** Vinculación 1-clic con la app/web/archivo actual, sugerencias no intrusivas en el Hub, filtros de privacidad (apps excluidas) y extensión opcional de navegador.
