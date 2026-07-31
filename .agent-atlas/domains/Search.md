# Domain: Search

**Directory:** `Search`
**Files:** 3
**Symbols:** 48

## Files

### `Search/ElementSearch.cs`

**Classes:**
- `SearchEntry` (line 14)
- `SearchHit` (line 27)

**Functions:**
- `SearchEntry` (line 19)
- `SearchHit` (line 32)
- `BuildEntries` (line 86)
- `Filter` (line 109)
- `ScoreTerm` (line 154)
- `ScoreField` (line 175)


### `Search/ResultsListView.cs`

**Classes:**
- `ResultsListView` (line 21)

**Functions:**
- `ResultsListView` (line 84)
- `SetItems` (line 117)
- `MoveSelection` (line 136)
- `if` (line 143)
- `ScrollByRows` (line 149)
- `SetSelectedIndex` (line 160)
- `EnsureVisible` (line 171)
- `if` (line 180)
- `HitTest` (line 243)
- `PaintEmptyState` (line 282)
- `PaintRow` (line 289)
- `if` (line 306)
- `Rectangle` (line 362)
- `CollapseWhitespace` (line 370)
- `Rectangle` (line 374)
- `PaintThumbnail` (line 383)
- `GetThumbnail` (line 416)
- `PaintScrollBar` (line 465)
- `Scale` (line 492)
- `DisplayName` (line 494)
- `CollapseWhitespace` (line 497)
- `CollapseWhitespace` (line 500)
- `RoundedRect` (line 503)


### `Search/SearchWindow.cs`

**Classes:**
- `SearchWindow` (line 40)
- `WheelFilter` (line 458)

**Functions:**
- `SearchWindow` (line 91)
- `ApplyPlaceholder` (line 177)
- `ApplyRoundedRegion` (line 213)
- `Rectangle` (line 216)
- `Rectangle` (line 237)
- `PaintSearchIcon` (line 268)
- `ResizeToFit` (line 292)
- `CenterOnActiveScreen` (line 316)
- `OnInputChanged` (line 332)
- `Choose` (line 388)
- `WheelFilter` (line 464)
- `PreFilterMessage` (line 466)
- `Scale` (line 486)
- `ParseColor` (line 488)


## Change Recipe

To add a new feature to the **Search** domain:

1. Add the new file under `Search/`
2. Export from the domain index if applicable
