# Domain: Picker

**Directory:** `Picker`
**Files:** 5
**Symbols:** 60

## Files

### `Picker/ElementHighlighter.cs`

**Classes:**
- `ElementHighlighter` (line 20)

**Functions:**
- `ElementHighlighter` (line 39)
- `Highlight` (line 57)
- `Clear` (line 104)
- `CreateRectangle` (line 117)
- `ApplyColors` (line 134)
- `ParseColor` (line 151)


### `Picker/ElementPicker.cs`

**Classes:**
- `ElementPicker` (line 34)

**Functions:**
- `ElementPicker` (line 84)
- `Dispose` (line 86)
- `PickAsync` (line 105)
- `EnsureWpfDispatcher` (line 119)
- `EnsureWpfDispatcher` (line 168)
- `OnPollTimerTick` (line 203)
- `InstallHooks` (line 264)
- `MouseHookCallback` (line 298)
- `if` (line 310)
- `KeyboardHookCallback` (line 324)
- `CleanupSession` (line 347)


### `Picker/OverlayWindow.xaml.cs`

**Functions:**
- `OverlayWindow` (line 24)
- `ShowOverlay` (line 45)
- `HideOverlay` (line 57)
- `SetFrozenBackground` (line 67)
- `SetInteractive` (line 98)
- `SetCatchMouse` (line 120)
- `OnSourceInitialized` (line 136)
- `OnLoaded` (line 158)
- `ApplyVirtualScreenBounds` (line 175)


### `Picker/QueryDialog.cs`

**Classes:**
- `QueryDialog` (line 19)

**Functions:**
- `QueryDialog` (line 32)
- `Size` (line 146)
- `AutoGrowTextBox` (line 176)
- `CenterOnScreen` (line 216)
- `OnTextBoxKeyDown` (line 252)
- `ApplyPlaceholder` (line 270)
- `BuildHeaderText` (line 311)
- `LoadAppIcon` (line 321)


### `Picker/SpotPicker.cs`

**Classes:**
- `SpotResult` (line 24)
- `SpotPicker` (line 53)

**Functions:**
- `SpotPicker` (line 92)
- `Dispose` (line 94)
- `PickAsync` (line 104)
- `EnsureWpfDispatcher` (line 120)
- `EnsureWpfDispatcher` (line 171)
- `InstallHooks` (line 197)
- `MouseHookCallback` (line 227)
- `if` (line 240)
- `if` (line 247)
- `if` (line 253)
- `OnLeftDown` (line 264)
- `OnMove` (line 272)
- `Cancel` (line 278)
- `OnLeftUp` (line 284)
- `KeyboardHookCallback` (line 345)
- `UpdateSelectionRect` (line 365)
- `HideSelectionRect` (line 412)
- `CleanupSession` (line 426)
- `SetCrosshairCursor` (line 476)
- `RestoreSystemCursors` (line 493)
- `CreateSelectionRect` (line 510)


## Change Recipe

To add a new feature to the **Picker** domain:

1. Add the new file under `Picker/`
2. Export from the domain index if applicable
