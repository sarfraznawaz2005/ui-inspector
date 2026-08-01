using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace UIInspector.Session
{
    /// <summary>
    /// Builds a markdown report from elements in an <see cref="InspectionSession"/>
    /// and copies it to the system clipboard.
    /// </summary>
    public static class ClipboardExporter
    {
        // =====================================================================
        // Public API
        // =====================================================================

        /// <summary>
        /// Builds a markdown report from all elements in the session and copies
        /// it to the clipboard.
        /// </summary>
        public static int ExportToClipboard(InspectionSession session) =>
            ExportElementsToClipboard(session.Elements);

        /// <summary>
        /// Builds a markdown report from an arbitrary list of elements and copies it
        /// to the clipboard. Used for the session ("Copy All") and, with the same
        /// output format, for the favorites list ("Copy All Favorites").
        /// </summary>
        /// <returns>The number of elements written; 0 when the list was empty.</returns>
        public static int ExportElementsToClipboard(IReadOnlyList<CapturedElement> elements)
        {
            if (elements.Count == 0) return 0;

            var sb = new StringBuilder();

            string elemWord = elements.Count == 1 ? "element" : "elements";
            sb.AppendLine($"# UI Details ({elements.Count} {elemWord})");

            string processNames = string.Join(
                ", ",
                elements.Select(e => e.ProcessName).Distinct());

            sb.AppendLine(
                $"**App**: {processNames} | **Captured**: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            sb.AppendLine();

            // Number the "User Query" labels only when there is more than one
            // element, so each query lines up with its "## Element N" header.
            bool numberQueries = elements.Count > 1;
            foreach (var elem in elements)
                AppendElement(sb, elem, numberQueries);

            SetClipboardWithRetry(sb.ToString());
            return elements.Count;
        }

        /// <summary>
        /// Builds a markdown report for a single element and copies it to the clipboard.
        /// </summary>
        public static void ExportSingleToClipboard(CapturedElement element)
        {
            var sb = new StringBuilder();

            sb.AppendLine("# UI Details (1 element)");
            sb.AppendLine(
                $"**App**: {element.ProcessName} | **Captured**: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            sb.AppendLine();

            AppendElement(sb, element, numberQuery: false);

            SetClipboardWithRetry(sb.ToString());
        }

        // =====================================================================
        // Private — element formatting
        // =====================================================================

        private static void AppendElement(StringBuilder sb, CapturedElement elem, bool numberQuery)
        {
            string displayName = TruncateName(elem.Name);

            sb.AppendLine(
                $"## Element {elem.Index}: {elem.ControlType} \"{displayName}\"");

            sb.AppendLine($"- **Type**: {elem.ControlType}");
            sb.AppendLine($"- **Name**: \"{displayName}\"");
            sb.AppendLine(
                $"- **AutomationId**: {(string.IsNullOrEmpty(elem.AutomationId) ? "(none)" : elem.AutomationId)}");
            sb.AppendLine(
                $"- **ClassName**: {(string.IsNullOrEmpty(elem.ClassName) ? "(none)" : elem.ClassName)}");
            sb.AppendLine($"- **Selector**: `{elem.Selector}`");

            string enabled = elem.IsEnabled ? "true" : "false";
            string visible = elem.IsOffscreen ? "false" : "true";
            sb.AppendLine($"- **State**: Enabled={enabled}, Visible={visible}");

            sb.AppendLine($"- **Bounds**: {FormatBounds(elem)}");
            sb.AppendLine($"- **Process**: {elem.ProcessName} ({elem.ProcessType})");
            sb.AppendLine($"- **Screenshot**: `{elem.ScreenshotPath}`{FormatScreenshotSize(elem)}");

            if (!string.IsNullOrEmpty(elem.ComponentChain))
                sb.AppendLine($"- **Component**: {elem.ComponentChain}");
            if (!string.IsNullOrEmpty(elem.ComponentSource))
                sb.AppendLine($"- **Source**: {elem.ComponentSource}");

            if (!string.IsNullOrEmpty(elem.ParentDescription))
                sb.AppendLine($"- **Parent**: {elem.ParentDescription}");

            if (elem.SiblingDescriptions.Count > 0)
            {
                string sibs = string.Join(", ", elem.SiblingDescriptions.Take(5));
                sb.AppendLine(
                    $"- **Siblings**: {elem.SiblingDescriptions.Count} ({sibs})");
            }

            sb.AppendLine();

            string queryLabel = numberQuery ? $"User Query {elem.Index}" : "User Query";
            sb.AppendLine($"## {queryLabel}:");
            sb.AppendLine();

            if (!string.IsNullOrEmpty(elem.Query))
                sb.AppendLine($"Look at the screenshot saved at `{elem.ScreenshotPath}` - {elem.Query}");
            else
                sb.AppendLine($"Look at the screenshot saved at `{elem.ScreenshotPath}`");

            sb.AppendLine();
            sb.AppendLine("---");
            sb.AppendLine();
        }

        // =====================================================================
        // Private helpers
        // =====================================================================

        /// <summary>
        /// Formats the element's rectangle logical-units-first.
        ///
        /// UIA hands a per-monitor-aware process raw physical pixels, which on a scaled
        /// display match nothing the reader can check: not the app's own coordinates, not
        /// what the user sees, not the screenshot. So the logical rectangle leads and the
        /// physical one is kept in parentheses for anything that drives real input.
        /// At 100% the two are identical and only one is printed.
        /// </summary>
        private static string FormatBounds(CapturedElement elem)
        {
            var physical = elem.BoundingRectangle;

            if (physical.IsEmpty)
                return "(unknown)";

            double scale = elem.EffectiveDpiScale;
            string physicalText =
                $"x:{physical.X:F0} y:{physical.Y:F0} w:{physical.Width:F0} h:{physical.Height:F0}";

            if (Math.Abs(scale - 1.0) < 0.001)
                return physicalText;

            var logical = elem.LogicalBounds;
            return $"x:{logical.X:F0} y:{logical.Y:F0} w:{logical.Width:F0} h:{logical.Height:F0} " +
                   $"(logical @{scale * 100:F0}% scale; physical {physicalText})";
        }

        /// <summary>
        /// Appends the saved PNG's pixel size, which is smaller than both bound
        /// rectangles once padding, clipping and downscaling have been applied — without
        /// it there is no way to map a point in the image back to the screen.
        /// Omitted for captures that predate the field or failed.
        /// </summary>
        private static string FormatScreenshotSize(CapturedElement elem) =>
            elem.ScreenshotWidth > 0 && elem.ScreenshotHeight > 0
                ? $" ({elem.ScreenshotWidth}x{elem.ScreenshotHeight} px)"
                : string.Empty;

        private static void SetClipboardWithRetry(string text)
        {
            try
            {
                Clipboard.SetText(text);
            }
            catch (System.Runtime.InteropServices.ExternalException ex)
            {
                Debug.WriteLine(
                    $"[ClipboardExporter] Clipboard locked, retrying in 500 ms: {ex.Message}");
                Thread.Sleep(500);
                Clipboard.SetText(text);
            }
        }

        private static string TruncateName(string name)
        {
            const int MaxLen = 60;
            if (string.IsNullOrWhiteSpace(name)) return "(unnamed)";
            return name.Length > MaxLen ? name[..MaxLen] + "..." : name;
        }
    }
}
