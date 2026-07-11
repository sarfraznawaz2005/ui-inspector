# Domain: Inspection

**Directory:** `Inspection`
**Files:** 9
**Symbols:** 52

## Files

### `Inspection/AutomationInspector.cs`

**Functions:**
- `InspectAtPoint` (line 42)
- `WpfPoint` (line 62)
- `ExtractElementInfo` (line 137)
- `GetStringProperty` (line 213)
- `GetBoolProperty` (line 226)
- `TryGetNameFromChildren` (line 244)
- `GetProcessName` (line 287)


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
- `CaptureElement` (line 70)
- `CleanupOldScreenshots` (line 144)
- `CaptureFullVirtualScreen` (line 180)
- `CropAndSave` (line 198)
- `DrawingRectangle` (line 231)
- `DrawHighlightBorder` (line 255)
- `SaveDownscaled` (line 293)
- `DownscaleForTokens` (line 314)
- `GetDpiScale` (line 350)
- `BuildFilename` (line 367)
- `EnsureFolder` (line 387)
- `ParseColor` (line 401)
- `SystemInformation_VirtualScreenLeft` (line 423)
- `SystemInformation_VirtualScreenTop` (line 424)
- `SystemInformation_VirtualScreenWidth` (line 425)
- `SystemInformation_VirtualScreenHeight` (line 426)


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
