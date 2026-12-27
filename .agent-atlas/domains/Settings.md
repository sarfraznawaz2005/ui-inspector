# Domain: Settings

**Directory:** `Settings`
**Files:** 3
**Symbols:** 22

## Files

### `Settings/AppSettings.cs`

**Classes:**
- `AppSettings` (line 10)


### `Settings/SettingsDialog.cs`

**Classes:**
- `SettingsDialog` (line 14)

**Functions:**
- `SettingsDialog` (line 36)
- `MakeFieldLabel` (line 344)
- `MakeHLine` (line 351)
- `OnHotkeyBoxKeyDown` (line 363)
- `OnBrowseClicked` (line 389)
- `OnAutoCopyChanged` (line 401)
- `OnAutoCleanChanged` (line 406)
- `OnColorButtonClicked` (line 414)
- `OnOpacityChanged` (line 430)
- `OnSaveClicked` (line 439)
- `ShowError` (line 504)
- `FormatOpacity` (line 507)
- `TryParseHexColor` (line 509)
- `ParseColorSafe` (line 528)
- `GetContrastColor` (line 531)
- `LoadAppIcon` (line 537)


### `Settings/SettingsManager.cs`

**Functions:**
- `Load` (line 46)
- `Save` (line 87)
- `SetAutoStart` (line 122)
- `GetAutoStartEnabled` (line 159)


## Change Recipe

To add a new feature to the **Settings** domain:

1. Add the new file under `Settings/`
2. Export from the domain index if applicable
