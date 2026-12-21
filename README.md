# Siesvy

**Siesvy** is a cross-platform CSV workbench: a quiet, color-aware grid for opening, editing, inspecting, and saving comma-separated files. Its desktop shell is **PhotinoX** and the app targets **.NET 11**. The UI is built with **PhotinoX.Blazor** and Razor components hosted in the OS WebView, so it stays lightweight and does not ship a bundled Chromium runtime.

## What’s here

- CSV open/save and Save As through native OS file dialogs, launch-by-file support (`Siesvy path/to/file.csv`), and restoration of the last successfully opened file on normal startup. Windows' **Open with** menu can be registered from the app; Linux and macOS integration notes are below.
- RFC 4180-style quoted fields, escaped quotes, embedded newlines, CRLF/LF input, ragged-row padding, and UTF-8 output.
- Direct cell editing, column rename/reorder/delete, row move/delete, add row/column, multi-cell spreadsheet paste, search, sortable columns, undo/redo, and a raw-source editor.
- Four built-in themes: **Monokai Pro** (the official Monokai Pro editor palette, used on cell contents as per-column ink as well as the chrome), Spectrum, Twilight, and Paper. Hidden columns, wrapping, auto-fit width/height, row numbers, and theme are remembered per CSV.
- Per-file preferences stored beside the document as `your-file.csv.siesvy.json`. The CSV data itself stays ordinary CSV and can be opened by other tools.
- The Razor UI is split into a component, code-behind, and isolated component stylesheet. CSV parsing, editing, filtering, sorting, serialization, and native file operations run in C#; the small JavaScript module is limited to browser-only pointer capture, global shortcuts, and multi-cell clipboard events.

## Build and test

Install the **.NET 11 SDK** and the native webview dependencies for your platform, then from the repository root:

```sh
dotnet restore Siesvy.slnx
dotnet build Siesvy.slnx -c Release
dotnet test Siesvy.slnx -c Release
```

All build, intermediate, and restored package outputs are routed under `artifacts/` by `Directory.Build.props`.

PhotinoX uses the system webview: Microsoft Edge WebView2 on Windows, WKWebView on macOS, and WebKitGTK 4.1 on Linux. Linux distributions may need their WebKitGTK 4.1 development/runtime packages installed.

## Make Siesvy the CSV “Open with” app

Siesvy accepts a CSV path as its first command-line argument, which is how file managers pass double-clicked files to desktop applications. Publish the app first for your platform, then register it:

### Windows

Run the published executable once with the registration switch (or run the helper):

```powershell
.\Siesvy.exe --register-csv
# or
.\scripts\register-csv-windows.ps1 -ExecutablePath .\Siesvy.exe
```

This adds **Siesvy CSV document** to the per-user Windows `Open with` list. Windows still lets the user choose whether Siesvy should be the default handler. To remove the entry, run `Siesvy.exe --unregister-csv`.

### Linux

Install the published executable somewhere stable, then register the desktop entry for the current user:

```sh
bash scripts/register-csv-linux.sh "$HOME/.local/bin/Siesvy"
```

The helper installs a `.desktop` launcher and associates common CSV MIME types when `xdg-mime` is available.

### macOS

Bundle the published macOS apphost as `Siesvy.app/Contents/MacOS/Siesvy`, copy `packaging/macos/Info.plist` to `Siesvy.app/Contents/Info.plist`, and include the published runtime files under `Contents/Resources` or alongside the apphost as appropriate for the publish layout. The plist declares Siesvy as an alternate editor for `public.comma-separated-values-text`; macOS Launch Services will show it in **Open With** after the app bundle is registered. User choice remains with macOS.

## Sidecar format

The sidecar is JSON and is intentionally separate from the CSV:

```json
{
  "layoutVersion": 2,
  "theme": "monokai-pro",
  "hiddenColumns": [2],
  "columnWidths": { "0": 240 },
  "wrapText": false,
  "autoWidth": true,
  "autoHeight": true,
  "showRowNumbers": true,
  "rowHeight": 24
}
```

Sidecar settings are written on CSV save and are also persisted after display-setting changes while the desktop document is open. A sidecar is optional; missing settings use the defaults. The most recently opened document path is stored separately in the per-user Siesvy app-data folder; an explicit command-line CSV path takes precedence on launch.

## Keyboard shortcuts

| Action | Shortcut |
| --- | --- |
| Undo / redo | `Ctrl/⌘ Z` / `Ctrl/⌘ Shift Z` |
| Save | `Ctrl/⌘ S` |
| Open / new | `Ctrl/⌘ O` / `Ctrl/⌘ N` |
| Find | `Ctrl/⌘ F` |
| Add row below selected cell | `Ctrl/⌘ Enter` |

Use the `Source` button to inspect or directly edit the exact CSV text. Double-click a column label to rename it; use the small arrows at the header or row number to reorder.

## Tests

`Siesvy.Tests` follows the attached C# / xUnit v3 conventions and covers CSV parsing/serialization edge cases, shape normalization, row and column operations, and sidecar persistence/sanitization. Tests use AwesomeAssertions and pass xUnit's cancellation token to async file operations.
