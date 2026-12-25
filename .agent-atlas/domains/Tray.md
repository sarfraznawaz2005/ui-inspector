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
- `UpdateElementCount` (line 127)
- `BuildMenu` (line 163)
- `OnSettingsClicked` (line 199)
- `CopySettings` (line 225)
- `OnPickElementClicked` (line 252)
- `OnPickSpotClicked` (line 447)
- `OnCopySingleClicked` (line 649)
- `OnEditQueryClicked` (line 657)
- `OnViewShotClicked` (line 674)
- `OnRemoveClicked` (line 676)
- `OnFavoriteClicked` (line 685)
- `OnCopyFavoriteClicked` (line 718)
- `OnEditFavoriteQueryClicked` (line 726)
- `OnViewFavoriteShotClicked` (line 738)
- `OnRemoveFavoriteClicked` (line 740)
- `OnCopyAllFavoritesClicked` (line 745)
- `OnClearAllFavoritesClicked` (line 758)
- `OnSearchClicked` (line 773)
- `OnClearAllClicked` (line 804)
- `OnCopyAllClicked` (line 809)
- `OnHotkeyPressed` (line 833)
- `OnSessionChanged` (line 856)
- `FindElement` (line 871)
- `PromptForQuery` (line 885)
- `OpenScreenshot` (line 908)
- `BuildElementDescription` (line 939)
- `Truncate` (line 953)
- `RunScreenshotCleanup` (line 956)
- `RefreshTooltip` (line 975)
- `DisposeCurrentMenu` (line 990)
- `OnTrayIconMouseClick` (line 1004)


### `Tray/TrayMenuBuilder.cs`

**Functions:**
- `Build` (line 47)
- `BuildFavoritesMenuItem` (line 218)
- `BuildElementMenuItem` (line 272)
- `OnExitClicked` (line 373)
- `TruncateName` (line 382)
- `TruncateQuery` (line 397)


### `Tray/TrayMenuCallbacks.cs`

**Classes:**
- `TrayMenuCallbacks` (line 17)


## Change Recipe

To add a new feature to the **Tray** domain:

1. Add the new file under `Tray/`
2. Export from the domain index if applicable
