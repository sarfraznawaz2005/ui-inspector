# Domain: Tray

**Directory:** `Tray`
**Files:** 3
**Symbols:** 34

## Files

### `Tray/IconGenerator.cs`

**Functions:**
- `CreateIdleIcon` (line 31)
- `CreateActiveIcon` (line 43)
- `CreateBadgedIcon` (line 61)
- `CreateIcon` (line 140)
- `Rectangle` (line 158)
- `RoundedRect` (line 230)


### `Tray/TrayApplication.cs`

**Classes:**
- `TrayApplication` (line 31)

**Functions:**
- `TrayApplication` (line 68)
- `UpdateElementCount` (line 120)
- `BuildMenu` (line 156)
- `OnSettingsClicked` (line 178)
- `CopySettings` (line 204)
- `OnPickElementClicked` (line 231)
- `OnPickSpotClicked` (line 421)
- `OnCopySingleClicked` (line 618)
- `OnEditQueryClicked` (line 626)
- `OnViewShotClicked` (line 652)
- `OnRemoveClicked` (line 680)
- `OnClearAllClicked` (line 689)
- `OnCopyAllClicked` (line 694)
- `OnHotkeyPressed` (line 718)
- `OnSessionChanged` (line 741)
- `FindElement` (line 752)
- `BuildElementDescription` (line 763)
- `Truncate` (line 777)
- `RunScreenshotCleanup` (line 780)
- `RefreshTooltip` (line 798)
- `DisposeCurrentMenu` (line 813)
- `OnTrayIconMouseClick` (line 827)


### `Tray/TrayMenuBuilder.cs`

**Functions:**
- `Build` (line 52)
- `BuildElementMenuItem` (line 198)
- `OnExitClicked` (line 268)
- `TruncateName` (line 277)
- `TruncateQuery` (line 292)


## Change Recipe

To add a new feature to the **Tray** domain:

1. Add the new file under `Tray/`
2. Export from the domain index if applicable
