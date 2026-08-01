# Domain: Tray

**Directory:** `Tray`
**Files:** 4
**Symbols:** 46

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
- `TrayApplication` (line 32)

**Functions:**
- `TrayApplication` (line 71)
- `UpdateElementCount` (line 128)
- `BuildMenu` (line 164)
- `OnSettingsClicked` (line 200)
- `CopySettings` (line 226)
- `OnPickElementClicked` (line 253)
- `OnPickSpotClicked` (line 448)
- `OnCopySingleClicked` (line 650)
- `OnEditQueryClicked` (line 658)
- `OnViewShotClicked` (line 675)
- `OnRemoveClicked` (line 677)
- `OnFavoriteClicked` (line 686)
- `OnCopyFavoriteClicked` (line 719)
- `OnEditFavoriteQueryClicked` (line 727)
- `OnViewFavoriteShotClicked` (line 739)
- `OnRemoveFavoriteClicked` (line 741)
- `OnCopyAllFavoritesClicked` (line 746)
- `OnClearAllFavoritesClicked` (line 759)
- `OnSearchClicked` (line 774)
- `OnClearAllClicked` (line 805)
- `OnCopyAllClicked` (line 810)
- `OnHotkeyPressed` (line 834)
- `OnSessionChanged` (line 857)
- `FindElement` (line 872)
- `PromptForQuery` (line 886)
- `OpenScreenshot` (line 909)
- `BuildElementDescription` (line 940)
- `Truncate` (line 954)
- `RunScreenshotCleanup` (line 957)
- `RefreshTooltip` (line 975)
- `DisposeCurrentMenu` (line 990)
- `OnTrayIconMouseClick` (line 1004)


### `Tray/TrayMenuBuilder.cs`

**Functions:**
- `Build` (line 47)
- `BuildFavoritesMenuItem` (line 218)
- `BuildElementMenuItem` (line 270)
- `OnExitClicked` (line 359)
- `TruncateName` (line 368)
- `TruncateQuery` (line 383)


### `Tray/TrayMenuCallbacks.cs`

**Classes:**
- `TrayMenuCallbacks` (line 17)


## Change Recipe

To add a new feature to the **Tray** domain:

1. Add the new file under `Tray/`
2. Export from the domain index if applicable
