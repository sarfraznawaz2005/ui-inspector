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
- `SettingsDialog` (line 35)
- `MakeFieldLabel` (line 333)
- `MakeHLine` (line 340)
- `OnHotkeyBoxKeyDown` (line 352)
- `OnBrowseClicked` (line 378)
- `OnAutoCopyChanged` (line 390)
- `OnAutoCleanChanged` (line 395)
- `OnColorButtonClicked` (line 403)
- `OnOpacityChanged` (line 419)
- `OnSaveClicked` (line 428)
- `ShowError` (line 492)
- `FormatOpacity` (line 495)
- `TryParseHexColor` (line 497)
- `ParseColorSafe` (line 516)
- `GetContrastColor` (line 519)
- `LoadAppIcon` (line 525)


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
