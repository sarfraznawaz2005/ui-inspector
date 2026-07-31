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
- `OnPickSpotClicked` (line 443)
- `OnCopySingleClicked` (line 640)
- `OnEditQueryClicked` (line 648)
- `OnViewShotClicked` (line 665)
- `OnRemoveClicked` (line 667)
- `OnFavoriteClicked` (line 676)
- `OnCopyFavoriteClicked` (line 709)
- `OnEditFavoriteQueryClicked` (line 717)
- `OnViewFavoriteShotClicked` (line 729)
- `OnRemoveFavoriteClicked` (line 731)
- `OnCopyAllFavoritesClicked` (line 736)
- `OnClearAllFavoritesClicked` (line 749)
- `OnSearchClicked` (line 764)
- `OnClearAllClicked` (line 795)
- `OnCopyAllClicked` (line 800)
- `OnHotkeyPressed` (line 824)
- `OnSessionChanged` (line 847)
- `FindElement` (line 862)
- `PromptForQuery` (line 876)
- `OpenScreenshot` (line 899)
- `BuildElementDescription` (line 930)
- `Truncate` (line 944)
- `RunScreenshotCleanup` (line 947)
- `RefreshTooltip` (line 965)
- `DisposeCurrentMenu` (line 980)
- `OnTrayIconMouseClick` (line 994)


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
