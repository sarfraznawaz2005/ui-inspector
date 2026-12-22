# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project Overview

UIInspector is a Windows system tray application that inspects UI elements for AI coding agents. It uses UI Automation to detect elements at screen coordinates, capture screenshots, build CSS-like selectors, and export element metadata as markdown to the clipboard.

## Build & Run Commands

```bash
# Debug build
dotnet build

# Run in development
dotnet run

# Release publish (self-contained single EXE)
dotnet publish -c Release -r win-x64 /p:PublishingBinary=true

# Or use the PowerShell build script
./build.ps1 -Mode self-contained    # default, single portable EXE
./build.ps1 -Mode framework-dependent
```

Published output: `dist/UIInspector.exe`

There are no automated tests — testing is manual (pick elements across WinForms, WPF, Chromium, Electron, WebView2 apps).

## Tech Stack

- .NET 8.0 (`net8.0-windows`), C#, no external NuGet packages
- Hybrid WinForms (tray icon, dialogs) + WPF (transparent overlay window)
- Win32 P/Invoke for global hotkeys and low-level mouse/keyboard hooks
- `System.Windows.Automation` for UI element inspection
- GDI+ (`System.Drawing`) for screenshot capture
- `System.Text.Json` for settings persistence

## Architecture

The app runs as a WinForms `ApplicationContext` — its lifetime is tied to the tray icon, not a visible window. Single-instance is enforced via a named Mutex.

### Module Responsibilities

| Directory | Role |
|-----------|------|
| `Tray/` | App context (`TrayApplication`), context menu, icon generation |
| `Picker/` | Picking session: WPF overlay, highlight drawing, low-level hooks, query dialog |
| `Inspection/` | UI Automation inspection, selector building, screenshot capture, process classification |
| `Session/` | Captured element storage, persisted favorites, clipboard markdown export |
| `Search/` | Launcher-style search window over captured elements + favorites |
| `Hotkeys/` | Global hotkey registration via hidden `NativeWindow` |
| `Settings/` | JSON settings model, load/save with atomic writes |
| `Interop/` | P/Invoke declarations for Win32 APIs |

### Core Workflow

`TrayApplication` orchestrates everything. When the user triggers a pick (via hotkey or menu):

1. **ElementPicker** shows a transparent WPF overlay, installs low-level mouse/keyboard hooks, and polls cursor position (50ms interval, 5px movement threshold)
2. **AutomationInspector** inspects the element at the cursor with a 2-second timeout (runs on background thread to avoid UI hangs)
3. **ElementHighlighter** draws a rectangle on the overlay around the detected element
4. On left-click, **SelectorBuilder** walks the automation tree to build a selector path and gather parent/sibling context
5. **ScreenshotCapture** captures the element region with 8px padding and a 2px highlight border
6. **QueryDialog** optionally collects a user annotation
7. **InspectionSession** stores the `CapturedElement` (1-based indices, never reused after deletion)
8. **ClipboardExporter** auto-copies markdown if enabled

### Threading Model

- WPF overlay runs on its own `DispatcherThread` (separate from the WinForms message loop)
- UI Automation calls run on a background thread with `CancellationTokenSource` timeout
- Process type cache uses locks; screenshot sequence counter uses locks
- Session mutations assume single UI thread ownership

### Settings & Data Paths

- Settings: `%APPDATA%\UIInspector\settings.json` (atomic write: temp file + rename)
- Session: `%APPDATA%\UIInspector\session.json` (same atomic write; rewritten on every mutation, restored at startup)
- Favorites: `%APPDATA%\UIInspector\favorites.json` (same atomic write; rewritten on every mutation)
- Screenshots: configurable, default `%TEMP%\ui-inspector` (auto-cleaned after 24h, except files the session still references)
- Favorite screenshots: `<screenshot folder>\favorites\` — a subfolder because `CleanupOldScreenshots` is non-recursive, so favorites are never aged out
- Error log: `%APPDATA%\UIInspector\error.log` (truncated at 1 MB)

### Favorites

`FavoritesStore` (in `Session/`) is a second persisted element list that is **disjoint** from `InspectionSession` — favoriting an element moves it out of the session and into the store. That disjointness is the whole design: "Clear All must not delete favorites" needs no special-casing because a favorite simply is not in the session any more. The same holds for the `AutoClearBeforeCopy` path.

Consequences worth knowing before touching this code:

- Favorites carry **their own index counter**, persisted in the file. Reusing session indices would let a restored favorite collide with a freshly picked element, so the menu callbacks for favorites are deliberately separate from the captured-element ones (see `TrayMenuCallbacks`).
- `FavoritesStore.Add` **overwrites** `CapturedElement.Index`, so remove the element from the session *before* adding it (`TrayApplication.OnFavoriteClicked`).
- The screenshot is **copied** into the favorites subfolder first. If the copy fails, `ScreenshotCapture.CopyToFavorites` returns the original path and the session must not delete that file.
- `System.Windows.Rect` needs `RectJsonConverter` — the default reflection serializer emits a dozen derived properties, and `Rect.Empty` holds infinities that have no JSON number form.
- Top-level "Copy All" / "Clear All" cover captured elements only; the Favorites submenu carries its own pair. Neither clear prompts for confirmation — the tray menu is a fast tool.

### Search

The tray menu's "Search..." opens `SearchWindow` — a borderless, dark, launcher-style window over the session **and** the favorites together. It is hand-painted rather than composed from stock controls; a few things follow from that and will bite anyone editing it:

- **`ElementSearch` holds all the ranking and is UI-free**, so it can be reasoned about (and exercised) without a window. Matching is literal substring, not fuzzy — users are recalling text they typed themselves. Terms are AND-ed; the user's own `Query` heavily outweighs automation metadata.
- **`ResultsListView` is a custom `Control`, not an owner-drawn `ListBox`.** A ListBox drags in a system scrollbar that stays light-on-light against the dark window and cannot be restyled. Thumbnails are decoded once and cached (including negative results) because rows repaint on every keystroke.
- **The window is placed before its handle is created**, so it is *created* on the target monitor and `DeviceDpi` — which every metric derives from — is correct. Reordering this silently lays the window out at the wrong scale on mixed-DPI setups.
- **Placeholder text uses the native `EM_SETCUEBANNER`**, not `TextBox.PlaceholderText`. WinForms hides its placeholder on focus, and this box is focused the entire time the window is open.
- **Mouse wheel is routed via an `IMessageFilter`.** Windows sends `WM_MOUSEWHEEL` to the focused control (always the search box), so without the filter the list would not scroll at all.
- The window only *decides* — it exposes `ChosenElement` / `ChosenAction` and `TrayApplication` performs the copy or the shell open, keeping every clipboard and `Process.Start` call in one place.

### Coordinate spaces

Three sizes exist for every capture and they are all different on a scaled display. Keep them straight:

- **Physical pixels** — what UIA's `BoundingRectangle` reports to this process (it declares PerMonitorV2), what `CopyFromScreen` copies, and what real mouse input uses. Stored in `CapturedElement.BoundingRectangle`.
- **Logical units** — physical ÷ `DpiScale`; the app's own coordinate space. Exposed as `CapturedElement.LogicalBounds` and printed *first* by `ClipboardExporter`, because the physical rectangle matches nothing a reader can verify.
- **Screenshot pixels** — the padded, clipped, downscaled PNG (`ScreenshotWidth`/`Height`). Never 1:1 with either rectangle.

`ScreenshotCapture.GetDpiScaleForRect` is the single source of the scale factor, resolved **per monitor** (`GetDpiForMonitor`, not the screen DC, which only ever reports the primary display). The downscaler and the exporter must keep using the same value or the reported geometry stops matching the image. `DpiScale` is persisted with favorites and deserializes to 0 for files written before it existed — use `EffectiveDpiScale`, never divide by the raw field.

## Key Design Decisions

- **No external dependencies**: Everything uses .NET Framework libraries for single-EXE portability
- **WinForms + WPF hybrid**: WinForms for tray/dialogs, WPF for the overlay (WPF handles window transparency better)
- **DPI declared in both** `app.manifest` and `.csproj` `ApplicationHighDpiMode` — the WFAC010 warning is intentionally suppressed
- **PublishSingleFile/SelfContained** are only active during `dotnet publish` with `/p:PublishingBinary=true` to avoid conflicts when the app is running during development builds

Before starting any task, read .agent-atlas/index.json first.
