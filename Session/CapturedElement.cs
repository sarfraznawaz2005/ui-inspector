using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;
using UIInspector.Inspection;
using WpfRect = System.Windows.Rect;

namespace UIInspector.Session
{
    /// <summary>
    /// A snapshot of a single UI element captured during an inspection session.
    ///
    /// All data is plain CLR properties so the object is easy to serialize,
    /// compare, and display in the tray menu.
    /// </summary>
    public class CapturedElement
    {
        // =====================================================================
        // Identity
        // =====================================================================

        /// <summary>1-based position in the session list (assigned by InspectionSession).</summary>
        public int Index { get; set; }

        // =====================================================================
        // UIA properties
        // =====================================================================

        public string ControlType  { get; set; } = "";
        public string Name         { get; set; } = "";
        public string AutomationId { get; set; } = "";
        public string ClassName    { get; set; } = "";

        // =====================================================================
        // Selector
        // =====================================================================

        /// <summary>CSS-like selector path built by SelectorBuilder.</summary>
        public string Selector { get; set; } = "";

        // =====================================================================
        // State flags
        // =====================================================================

        public bool IsEnabled   { get; set; }
        public bool IsOffscreen { get; set; }

        // =====================================================================
        // Geometry
        // =====================================================================

        /// <summary>
        /// The element's rectangle in screen coordinates, in <em>physical pixels</em> —
        /// UIA reports raw device pixels to a per-monitor-aware process like this one.
        /// Divide by <see cref="DpiScale"/> for the logical units the target app lays out
        /// in (and that the user perceives).
        /// </summary>
        public WpfRect BoundingRectangle { get; set; }

        /// <summary>
        /// Scale factor of the monitor the element was captured on (1.0 = 100%,
        /// 2.5 = 250%). Persisted so a restored favorite keeps reporting the geometry it
        /// was captured with even if the display has since been rescaled.
        ///
        /// Favorites written before this field existed deserialize to 0 — treat any
        /// non-positive value as "unknown" and fall back to 1.0 rather than dividing by it.
        /// </summary>
        public double DpiScale { get; set; } = 1.0;

        /// <summary>
        /// Effective scale, guarding against the 0 that older favorites deserialize to.
        /// </summary>
        [JsonIgnore]
        public double EffectiveDpiScale => DpiScale > 0 ? DpiScale : 1.0;

        /// <summary>
        /// <see cref="BoundingRectangle"/> converted to logical units. This is what
        /// matches the app's own coordinate space; the physical rectangle does not
        /// on any display scaled above 100%.
        /// </summary>
        [JsonIgnore]
        public WpfRect LogicalBounds
        {
            get
            {
                if (BoundingRectangle.IsEmpty) return WpfRect.Empty;

                double s = EffectiveDpiScale;
                return new WpfRect(
                    BoundingRectangle.X      / s,
                    BoundingRectangle.Y      / s,
                    BoundingRectangle.Width  / s,
                    BoundingRectangle.Height / s);
            }
        }

        // =====================================================================
        // Process
        // =====================================================================

        public string      ProcessName { get; set; } = "";
        public ProcessType ProcessType { get; set; }

        // =====================================================================
        // Source component (Chromium-family targets only — best effort)
        // =====================================================================

        /// <summary>
        /// React component ancestry (e.g. "App > Layout > Button") resolved via
        /// the Chrome DevTools Protocol, when a debug port was reachable and the
        /// page is a React dev build. Empty when unavailable — this is opportunistic
        /// enrichment, not a guaranteed field. See <see cref="Inspection.Cdp.ReactComponentResolver"/>.
        /// </summary>
        public string ComponentChain { get; set; } = "";

        /// <summary>Source file/line backing the resolved component, e.g. "src/Button.tsx:42:10". Empty when unavailable.</summary>
        public string ComponentSource { get; set; } = "";

        // =====================================================================
        // Screenshot
        // =====================================================================

        /// <summary>Absolute path to the PNG file captured for this element.</summary>
        public string ScreenshotPath { get; set; } = "";

        /// <summary>
        /// Pixel size of the saved PNG. It matches neither the physical nor the logical
        /// bounds: the capture is padded, clipped to the virtual screen, and then
        /// downscaled by whichever of the DPI factor and the long-edge cap bites harder.
        /// Exported so a reader can scale a point in the image back to screen coordinates
        /// instead of guessing. 0 when the capture failed or predates this field.
        /// </summary>
        public int ScreenshotWidth  { get; set; }
        public int ScreenshotHeight { get; set; }

        // =====================================================================
        // User-supplied annotation
        // =====================================================================

        /// <summary>
        /// Free-text query or description entered by the user in QueryDialog.
        /// Empty string when the user skipped the dialog.
        /// </summary>
        public string Query { get; set; } = "";

        // =====================================================================
        // Context from the automation tree
        // =====================================================================

        /// <summary>A single-line description of the element's immediate parent.</summary>
        public string ParentDescription { get; set; } = "";

        /// <summary>Single-line descriptions of the element's siblings (up to 10).</summary>
        public List<string> SiblingDescriptions { get; set; } = new();

        // =====================================================================
        // Timing
        // =====================================================================

        /// <summary>UTC timestamp when this element was added to the session.</summary>
        public DateTime CapturedAt { get; set; }
    }
}
