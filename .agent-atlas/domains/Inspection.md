# Domain: Inspection

**Directory:** `Inspection`
**Files:** 9
**Symbols:** 53

## Files

### `Inspection/AutomationInspector.cs`

**Functions:**
- `InspectAtPoint` (line 42)
- `WpfPoint` (line 65)
- `ExtractElementInfo` (line 151)
- `GetStringProperty` (line 227)
- `GetBoolProperty` (line 240)
- `TryGetNameFromChildren` (line 258)
- `GetProcessName` (line 301)


### `Inspection/Cdp/CdpDiscovery.cs`

**Functions:**
- `FindBestTargetAsync` (line 38)
- `TryListTargetsAsync` (line 55)
- `PickBestTarget` (line 83)


### `Inspection/Cdp/CdpModels.cs`

**Classes:**
- `CdpTarget` (line 9)


### `Inspection/Cdp/CdpWebSocketClient.cs`

**Classes:**
- `CdpWebSocketClient` (line 23)

**Functions:**
- `ConnectAsync` (line 28)
- `SendAsync` (line 36)
- `ReceiveFullMessageAsync` (line 70)
- `DisposeAsync` (line 89)


### `Inspection/Cdp/ReactComponentResolver.cs`

**Functions:**
- `TryResolveAsync` (line 90)
- `ComputeViewportPointAsync` (line 122)
- `IsChromiumFamily` (line 181)
- `GetTopLevelWindowTitle` (line 266)


### `Inspection/ElementInfo.cs`

**Functions:**
- `ElementInfo` (line 14)


### `Inspection/ProcessDetector.cs`

**Functions:**
- `Detect` (line 65)
- `ClearCache` (line 96)
- `ClassifyProcess` (line 108)


### `Inspection/ScreenshotCapture.cs`

**Functions:**
- `CaptureElement` (line 91)
- `CopyToFavorites` (line 171)
- `TryDelete` (line 206)
- `CleanupOldScreenshots` (line 235)
- `CaptureFullVirtualScreen` (line 279)
- `CropAndSave` (line 297)
- `DrawingRectangle` (line 330)
- `DrawHighlightBorder` (line 354)
- `DownscaleForTokens` (line 415)
- `GetDpiScaleForRect` (line 457)
- `BuildFilename` (line 502)
- `EnsureFolder` (line 522)
- `ParseColor` (line 536)
- `SystemInformation_VirtualScreenLeft` (line 558)
- `SystemInformation_VirtualScreenTop` (line 559)
- `SystemInformation_VirtualScreenWidth` (line 560)
- `SystemInformation_VirtualScreenHeight` (line 561)


### `Inspection/SelectorBuilder.cs`

**Functions:**
- `BuildSelector` (line 34)
- `BuildFallbackSegment` (line 66)
- `GetParentInfo` (line 78)
- `GetSiblings` (line 101)
- `BuildSegment` (line 148)
- `BuildFallbackSegment` (line 170)
- `GetControlTypeName` (line 188)
- `GetChildIndex` (line 205)
- `RuntimeIdsEqual` (line 246)
- `GetStringProp` (line 254)
- `EscapeValue` (line 270)
- `TruncateName` (line 276)


## Change Recipe

To add a new feature to the **Inspection** domain:

1. Add or update tests
