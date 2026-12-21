# WinStickies

Aplicación nativa de notas adhesivas para Windows (`.NET 10 + WPF + CsWin32 + WebView2 compartido + SQLite`), diseñada para combinar:

1. **Experiencia macOS Stickies:**
   - Notas flotantes sin bordes, redimensionables, *always on top*, opacidad ajustable y temas de color.
   - **Window Shade:** doble clic en la barra superior para colapsar la nota a una tira compacta con su título y restaurar su altura exacta.
   - **Snapping magnético:** imán a bordes de pantalla, esquinas y otras notas adhesivas (multi-monitor y DPI-aware).
   - **Editor rico + Markdown en vivo + imágenes:** formato de texto, encabezados, listas, checklists, enlaces e imágenes pegadas/arrastradas.
2. **Funciones inteligentes de Windows Sticky Notes:**
   - **Hub / cajón discreto abajo a la derecha** (y bandeja del sistema) para guardar, buscar y organizar todas las notas sin estorbar.
   - **Sugerencias contextuales por app, archivo o web:** vinculación automática con el proceso activo, archivo abierto o URL del navegador usando `SetWinEventHook` + `UI Automation`.

## Estructura del proyecto

```text
WinStickies/
├── WinStickies.sln
├── docs/ARCHITECTURE.md        # Diseño técnico, esquema SQLite y fases
├── src/
│   ├── WinStickies.Core/       # Modelos, SQLite (WAL), repositorio y motor de matching contextual
│   ├── WinStickies.Interop/    # Win32 vía CsWin32: DWM (Mica/esquinas), snapping, window shade, hooks y URL extractor
│   ├── WinStickies.App/        # WPF App: StickyNoteWindow, HubWindow (abajo-derecha), Tray y WebView2 compartido
│   └── editor-web/             # Editor local TipTap/ProseMirror (Vite + TS) compilado a Assets/editor
└── tests/
    └── WinStickies.Core.Tests/ # Tests unitarios (xUnit)
```

## Compilar y ejecutar

1. Compilar el editor local (una vez o tras cambiar el frontend):
   ```powershell
   cd src\editor-web
   npm install
   npm run build
   ```
2. Compilar y ejecutar la app WPF:
   ```powershell
   dotnet build WinStickies.sln
   dotnet run --project src\WinStickies.App
   ```
3. Ejecutar tests:
   ```powershell
   dotnet test WinStickies.sln
   ```
