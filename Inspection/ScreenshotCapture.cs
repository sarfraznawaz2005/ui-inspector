using System;
using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.IO;
using System.Threading;
using UIInspector.Interop;
using DrawingColor     = System.Drawing.Color;
using DrawingGraphics  = System.Drawing.Graphics;
using DrawingBitmap    = System.Drawing.Bitmap;
using DrawingPen       = System.Drawing.Pen;
using DrawingRectangle = System.Drawing.Rectangle;
using WpfRect          = System.Windows.Rect;

namespace UIInspector.Inspection
{
    /// <summary>
    /// A saved screenshot: where it landed on disk and how large the file actually is.
    ///
    /// The pixel size is not derivable from the element's bounds — the image is padded,
    /// clipped to the virtual screen, and then downscaled (see <see cref="ScreenshotCapture.DownscaleForTokens"/>) —
    /// so it is carried alongside the path for anything that needs to relate a point in
    /// the image back to a screen coordinate.
    /// </summary>
    /// <param name="Path">Absolute path of the saved PNG.</param>
    /// <param name="Width">Width in pixels of the saved file.</param>
    /// <param name="Height">Height in pixels of the saved file.</param>
    public readonly record struct CaptureResult(string Path, int Width, int Height);

    /// <summary>
    /// Captures a screenshot of a UI element's bounding rectangle and saves it as a PNG.
    ///
    /// Design notes:
    ///   - Uses GDI+ (System.Drawing) to copy pixels from the screen — no extra dependencies.
    ///   - Adds 8 px padding around the element rect so surrounding context is visible.
    ///   - Draws a 2 px colored border inside the padded image at the boundary of the element.
    ///   - Filenames are guaranteed unique within a process run via a static sequence counter.
    /// </summary>
    public static class ScreenshotCapture
    {
        // =====================================================================
        // Constants
        // =====================================================================

        private const int PaddingPx     = 8;
        private const int BorderWidthPx = 2;
        private const int MinSizePx     = 10;

        /// <summary>
        /// Longest edge (in pixels) that a saved screenshot may have. Anything larger
        /// is downscaled before saving. Vision models bill by pixel area, not file
        /// bytes, so capping resolution is what actually reduces the token cost of the
        /// image — a crop captured on a HiDPI display is normalized back toward 1×.
        /// </summary>
        private const int MaxLongEdgePx = 1400;

        /// <summary>
        /// Name of the subfolder (inside the configured screenshot folder) that holds
        /// screenshots belonging to favorited elements. Kept out of the main folder so
        /// <see cref="CleanupOldScreenshots"/> — which does not recurse — leaves them alone.
        /// </summary>
        public const string FavoritesSubfolder = "favorites";

        // =====================================================================
        // Sequence counter
        // =====================================================================

        /// <summary>
        /// Monotonically increasing counter used to disambiguate files captured
        /// within the same second. Reset to 0 at each new timestamp prefix.
        /// </summary>
        private static int         _seqCounter;
        private static string      _lastTimestampPrefix = string.Empty;
        private static readonly object _seqLock = new();

        // =====================================================================
        // Public API
        // =====================================================================

        /// <summary>
        /// Captures the area of the screen described by <paramref name="bounds"/>,
        /// draws a highlight border, saves the image as a PNG, and returns the
        /// absolute path of the saved file.
        /// </summary>
        /// <param name="bounds">The element's bounding rectangle in screen coordinates.</param>
        /// <param name="screenshotFolder">Directory where the PNG file will be written.</param>
        /// <param name="highlightColor">
        /// Optional HTML hex color string for the border (e.g. "#4488FF").
        /// Defaults to "#4488FF" when null or invalid.
        /// </param>
        /// <returns>The saved PNG's path and pixel size.</returns>
        public static CaptureResult CaptureElement(
            WpfRect bounds,
            string  screenshotFolder,
            string? highlightColor = null)
        {
            // ------------------------------------------------------------------
            // 1. Resolve the capture rectangle (padded, clipped to virtual screen)
            // ------------------------------------------------------------------
            int screenLeft   = SystemInformation_VirtualScreenLeft();
            int screenTop    = SystemInformation_VirtualScreenTop();
            int screenWidth  = SystemInformation_VirtualScreenWidth();
            int screenRight  = screenLeft + screenWidth;
            int screenHeight = SystemInformation_VirtualScreenHeight();
            int screenBottom = screenTop  + screenHeight;

            // Raw element rect (as integer pixels).
            int elemLeft   = (int)Math.Round(bounds.Left);
            int elemTop    = (int)Math.Round(bounds.Top);
            int elemWidth  = Math.Max((int)Math.Round(bounds.Width),  MinSizePx);
            int elemHeight = Math.Max((int)Math.Round(bounds.Height), MinSizePx);

            // Padded capture rect.
            int captureLeft   = elemLeft - PaddingPx;
            int captureTop    = elemTop  - PaddingPx;
            int captureRight  = elemLeft + elemWidth  + PaddingPx;
            int captureBottom = elemTop  + elemHeight + PaddingPx;

            // Clip to virtual screen.
            captureLeft   = Math.Max(captureLeft,   screenLeft);
            captureTop    = Math.Max(captureTop,    screenTop);
            captureRight  = Math.Min(captureRight,  screenRight);
            captureBottom = Math.Min(captureBottom, screenBottom);

            int captureWidth  = Math.Max(captureRight  - captureLeft, MinSizePx);
            int captureHeight = Math.Max(captureBottom - captureTop,  MinSizePx);

            // ------------------------------------------------------------------
            // 2. Capture from screen using GDI+
            // ------------------------------------------------------------------
            using var bitmap = new DrawingBitmap(captureWidth, captureHeight);
            using (DrawingGraphics g = DrawingGraphics.FromImage(bitmap))
            {
                g.CopyFromScreen(captureLeft, captureTop, 0, 0,
                    new System.Drawing.Size(captureWidth, captureHeight));
            }

            // ------------------------------------------------------------------
            // 3. Draw the 2 px highlight border around the element area
            //    within the captured image coordinate space.
            // ------------------------------------------------------------------
            DrawHighlightBorder(bitmap, captureWidth, captureHeight,
                elemLeft - captureLeft, elemTop - captureTop,
                elemWidth, elemHeight, highlightColor);

            // ------------------------------------------------------------------
            // 4. Save as PNG
            // ------------------------------------------------------------------
            EnsureFolder(screenshotFolder);

            string filename = BuildFilename();
            string fullPath = Path.Combine(screenshotFolder, filename);

            var savedSize = SaveDownscaled(bitmap, fullPath, GetDpiScaleForRect(bounds));

            Debug.WriteLine($"[ScreenshotCapture] Saved {fullPath}");
            return new CaptureResult(Path.GetFullPath(fullPath), savedSize.Width, savedSize.Height);
        }

        /// <summary>
        /// Copies a captured screenshot into the <see cref="FavoritesSubfolder"/> of
        /// <paramref name="screenshotFolder"/> and returns the absolute path of the copy.
        ///
        /// Favorites outlive the run that produced them, so their images cannot stay in
        /// the capture folder that <see cref="CleanupOldScreenshots"/> prunes on startup.
        /// The subfolder is safe because that routine is deliberately non-recursive.
        ///
        /// Returns <paramref name="sourcePath"/> unchanged when there is nothing to copy
        /// or the copy fails — the caller then keeps pointing at the original file rather
        /// than at nothing.
        /// </summary>
        public static string CopyToFavorites(string sourcePath, string screenshotFolder)
        {
            if (string.IsNullOrWhiteSpace(sourcePath) || !File.Exists(sourcePath))
                return sourcePath;

            try
            {
                string folder = Path.Combine(screenshotFolder, FavoritesSubfolder);
                EnsureFolder(folder);

                string stem = Path.GetFileNameWithoutExtension(sourcePath);
                string ext  = Path.GetExtension(sourcePath);
                string dest = Path.Combine(folder, stem + ext);

                // BuildFilename restarts its sequence counter every run, so an
                // older favorite may already own this name — suffix until free.
                for (int n = 2; File.Exists(dest) && n < 1000; n++)
                    dest = Path.Combine(folder, $"{stem}-{n}{ext}");

                File.Copy(sourcePath, dest, overwrite: false);

                Debug.WriteLine($"[ScreenshotCapture] Preserved favorite screenshot: {dest}");
                return Path.GetFullPath(dest);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[ScreenshotCapture] Could not preserve '{sourcePath}': {ex.Message}");
                return sourcePath;
            }
        }

        /// <summary>
        /// Best-effort deletion of a screenshot file. Logs but never propagates
        /// exceptions — cleanup failing must not abort the operation that asked for it.
        /// </summary>
        public static void TryDelete(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return;

            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                    Debug.WriteLine($"[ScreenshotCapture] Deleted screenshot: {path}");
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[ScreenshotCapture] Could not delete '{path}': {ex.Message}");
            }
        }

        /// <summary>
        /// Deletes PNG files in <paramref name="folder"/> that are older than
        /// <paramref name="maxAgeHours"/> hours.
        ///
        /// Intentionally non-recursive: <see cref="FavoritesSubfolder"/> lives beneath
        /// <paramref name="folder"/> and its contents must never be aged out.
        /// </summary>
        /// <param name="folder">The folder to clean.</param>
        /// <param name="maxAgeHours">Age threshold in hours.</param>
        /// <param name="inUsePaths">Screenshots still referenced by the session; never deleted.</param>
        public static void CleanupOldScreenshots(
            string folder, int maxAgeHours, IEnumerable<string> inUsePaths)
        {
            if (!Directory.Exists(folder))
                return;

            DateTime cutoff = DateTime.UtcNow.AddHours(-maxAgeHours);

            // Compared by file name: a path spelled differently must not cost the user an image.
            var inUse = new HashSet<string>(
                inUsePaths.Select(p => Path.GetFileName(p)), StringComparer.OrdinalIgnoreCase);

            try
            {
                foreach (string file in Directory.EnumerateFiles(folder, "elem-*.png"))
                {
                    if (inUse.Contains(Path.GetFileName(file)))
                        continue;

                    try
                    {
                        DateTime lastWrite = File.GetLastWriteTimeUtc(file);
                        if (lastWrite < cutoff)
                        {
                            File.Delete(file);
                            Debug.WriteLine($"[ScreenshotCapture] Deleted old screenshot: {file}");
                        }
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine($"[ScreenshotCapture] Could not delete {file}: {ex.Message}");
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[ScreenshotCapture] CleanupOldScreenshots failed: {ex.Message}");
            }
        }

        /// <summary>
        /// Captures the full virtual screen (all monitors) and returns the bitmap.
        /// The caller is responsible for disposing the returned bitmap.
        /// </summary>
        public static DrawingBitmap CaptureFullVirtualScreen()
        {
            int left   = SystemInformation_VirtualScreenLeft();
            int top    = SystemInformation_VirtualScreenTop();
            int width  = SystemInformation_VirtualScreenWidth();
            int height = SystemInformation_VirtualScreenHeight();

            var bitmap = new DrawingBitmap(width, height);
            using (var g = DrawingGraphics.FromImage(bitmap))
                g.CopyFromScreen(left, top, 0, 0, new System.Drawing.Size(width, height));

            return bitmap;
        }

        /// <summary>
        /// Crops <paramref name="bounds"/> from a pre-captured <paramref name="source"/> bitmap,
        /// draws the highlight border, saves the result as a PNG, and returns its path and size.
        /// </summary>
        public static CaptureResult CropAndSave(
            DrawingBitmap source,
            WpfRect        bounds,
            string         screenshotFolder,
            string?        highlightColor = null)
        {
            int screenLeft   = SystemInformation_VirtualScreenLeft();
            int screenTop    = SystemInformation_VirtualScreenTop();
            int screenWidth  = SystemInformation_VirtualScreenWidth();
            int screenRight  = screenLeft + screenWidth;
            int screenHeight = SystemInformation_VirtualScreenHeight();
            int screenBottom = screenTop  + screenHeight;

            int elemLeft   = (int)Math.Round(bounds.Left);
            int elemTop    = (int)Math.Round(bounds.Top);
            int elemWidth  = Math.Max((int)Math.Round(bounds.Width),  MinSizePx);
            int elemHeight = Math.Max((int)Math.Round(bounds.Height), MinSizePx);

            int captureLeft   = Math.Max(elemLeft - PaddingPx, screenLeft);
            int captureTop    = Math.Max(elemTop  - PaddingPx, screenTop);
            int captureRight  = Math.Min(elemLeft + elemWidth  + PaddingPx, screenRight);
            int captureBottom = Math.Min(elemTop  + elemHeight + PaddingPx, screenBottom);

            int captureWidth  = captureRight  - captureLeft;
            int captureHeight = captureBottom - captureTop;

            // Convert screen-coordinate crop rect to bitmap-local coords.
            int bmpX = Math.Clamp(captureLeft - screenLeft, 0, source.Width  - 1);
            int bmpY = Math.Clamp(captureTop  - screenTop,  0, source.Height - 1);
            captureWidth  = Math.Clamp(captureWidth,  1, source.Width  - bmpX);
            captureHeight = Math.Clamp(captureHeight, 1, source.Height - bmpY);

            using var bitmap = source.Clone(
                new DrawingRectangle(bmpX, bmpY, captureWidth, captureHeight),
                source.PixelFormat);

            DrawHighlightBorder(bitmap, captureWidth, captureHeight,
                elemLeft - captureLeft, elemTop - captureTop,
                elemWidth, elemHeight, highlightColor);

            EnsureFolder(screenshotFolder);
            string filename = BuildFilename();
            string fullPath = Path.Combine(screenshotFolder, filename);
            var savedSize = SaveDownscaled(bitmap, fullPath, GetDpiScaleForRect(bounds));
            Debug.WriteLine($"[ScreenshotCapture] Saved {fullPath}");
            return new CaptureResult(Path.GetFullPath(fullPath), savedSize.Width, savedSize.Height);
        }

        // =====================================================================
        // Private helpers
        // =====================================================================

        /// <summary>
        /// Draws a 2 px highlight border inside <paramref name="bitmap"/> at the
        /// element's local position.  Shared by <see cref="CaptureElement"/> and
        /// <see cref="CropAndSave"/>.
        /// </summary>
        private static void DrawHighlightBorder(
            DrawingBitmap bitmap,
            int           captureWidth,
            int           captureHeight,
            int           localElemLeft,
            int           localElemTop,
            int           elemWidth,
            int           elemHeight,
            string?       highlightColor)
        {
            DrawingColor borderColor = ParseColor(highlightColor, DrawingColor.FromArgb(0x44, 0x88, 0xFF));

            int borderLeft   = Math.Max(localElemLeft, 0);
            int borderTop    = Math.Max(localElemTop,  0);
            int borderRight  = Math.Min(localElemLeft + elemWidth  - 1, captureWidth  - 1);
            int borderBottom = Math.Min(localElemTop  + elemHeight - 1, captureHeight - 1);
            int borderWidth  = Math.Max(borderRight  - borderLeft + 1, 1);
            int borderHeight = Math.Max(borderBottom - borderTop  + 1, 1);

            using var g   = DrawingGraphics.FromImage(bitmap);
            using var pen = new DrawingPen(borderColor, BorderWidthPx);
            int inset = BorderWidthPx / 2;
            g.DrawRectangle(pen, new DrawingRectangle(
                borderLeft   + inset,
                borderTop    + inset,
                Math.Max(borderWidth  - BorderWidthPx, 1),
                Math.Max(borderHeight - BorderWidthPx, 1)));
        }

        /// <summary>
        /// Saves <paramref name="bitmap"/> as a PNG at <paramref name="fullPath"/>,
        /// downscaling it first when it exceeds <see cref="MaxLongEdgePx"/> or was
        /// captured on a HiDPI (>1×) display. Vision models charge by pixel area, so
        /// shrinking oversized / HiDPI crops directly cuts the token cost of the image
        /// while keeping UI text legible. Runs in-process (no external tools) and takes
        /// only a few milliseconds — comfortably inside the window the user spends in
        /// the query dialog.
        /// </summary>
        private static System.Drawing.Size SaveDownscaled(
            DrawingBitmap bitmap, string fullPath, double dpiScale)
        {
            DrawingBitmap toSave = DownscaleForTokens(bitmap, dpiScale);
            try
            {
                toSave.Save(fullPath, System.Drawing.Imaging.ImageFormat.Png);
                return new System.Drawing.Size(toSave.Width, toSave.Height);
            }
            finally
            {
                if (!ReferenceEquals(toSave, bitmap))
                    toSave.Dispose();
            }
        }

        /// <summary>
        /// Returns a downscaled copy of <paramref name="source"/> when it is larger
        /// than <see cref="MaxLongEdgePx"/> on its longest edge, or when the display is
        /// scaled above 100% (so a HiDPI capture is normalized back toward 1×). Takes
        /// the more aggressive of the two factors and never upscales. When no scaling is
        /// needed the original bitmap is returned unchanged (caller checks by reference).
        /// </summary>
        private static DrawingBitmap DownscaleForTokens(DrawingBitmap source, double dpiScale)
        {
            int longEdge = Math.Max(source.Width, source.Height);

            double dpiFactor  = dpiScale > 1.0 ? 1.0 / dpiScale : 1.0;
            double edgeFactor = longEdge > MaxLongEdgePx ? (double)MaxLongEdgePx / longEdge : 1.0;
            double scale      = Math.Min(dpiFactor, edgeFactor);

            if (scale >= 0.999)
                return source; // already small enough — save as-is

            int newW = Math.Max((int)Math.Round(source.Width  * scale), MinSizePx);
            int newH = Math.Max((int)Math.Round(source.Height * scale), MinSizePx);

            var dest = new DrawingBitmap(newW, newH);
            dest.SetResolution(96, 96);
            using (var g = DrawingGraphics.FromImage(dest))
            {
                g.InterpolationMode  = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode    = PixelOffsetMode.HighQuality;
                g.SmoothingMode      = SmoothingMode.HighQuality;
                g.CompositingQuality = CompositingQuality.HighQuality;
                g.DrawImage(source, new DrawingRectangle(0, 0, newW, newH));
            }

            Debug.WriteLine($"[ScreenshotCapture] Downscaled {source.Width}x{source.Height} " +
                            $"-> {newW}x{newH} (dpi {dpiScale:0.##}x, scale {scale:0.###})");
            return dest;
        }

        /// <summary>
        /// Returns the scale factor (1.0 = 100%, 1.5 = 150%, …) of the monitor that
        /// contains <paramref name="bounds"/>, falling back to the primary display and
        /// finally to 1.0.
        ///
        /// Two callers depend on this and must agree: the downscaler, which normalizes a
        /// HiDPI capture back toward 1× so identical UI does not cost extra tokens, and
        /// the exporter, which converts the element's physical-pixel rectangle into the
        /// logical units the target app actually lays out in. Resolving per-monitor (not
        /// from the screen DC, which always reports the *primary* display) is what keeps
        /// both correct when the element sits on a differently scaled monitor.
        /// </summary>
        public static double GetDpiScaleForRect(WpfRect bounds)
        {
            try
            {
                if (!bounds.IsEmpty)
                {
                    var center = new POINT
                    {
                        X = (int)Math.Round(bounds.Left + bounds.Width  / 2),
                        Y = (int)Math.Round(bounds.Top  + bounds.Height / 2),
                    };

                    IntPtr monitor = NativeMethods.MonitorFromPoint(
                        center, NativeMethods.MONITOR_DEFAULTTONEAREST);

                    if (monitor != IntPtr.Zero &&
                        NativeMethods.GetDpiForMonitor(
                            monitor, NativeMethods.MDT_EFFECTIVE_DPI, out uint dpiX, out _) == 0 &&
                        dpiX > 0)
                    {
                        return dpiX / 96.0;
                    }
                }
            }
            catch (Exception ex)
            {
                // shcore.dll missing / entry point unavailable — fall through to the DC.
                Debug.WriteLine($"[ScreenshotCapture] GetDpiForMonitor failed: {ex.Message}");
            }

            try
            {
                using var g = DrawingGraphics.FromHwnd(IntPtr.Zero);
                return g.DpiX / 96.0;
            }
            catch
            {
                return 1.0;
            }
        }

        /// <summary>
        /// Builds a filename of the form <c>elem-{yyyyMMdd-HHmmss}-{seq:D3}.png</c>.
        /// The sequence counter resets when the timestamp prefix changes (i.e. new second).
        /// </summary>
        private static string BuildFilename()
        {
            string ts = DateTime.Now.ToString("yyyyMMdd-HHmmss");
            int seq;

            lock (_seqLock)
            {
                if (ts != _lastTimestampPrefix)
                {
                    _lastTimestampPrefix = ts;
                    _seqCounter = 0;
                }

                seq = ++_seqCounter;
            }

            return $"elem-{ts}-{seq:D3}.png";
        }

        /// <summary>Creates the folder if it does not already exist.</summary>
        private static void EnsureFolder(string folder)
        {
            if (!Directory.Exists(folder))
            {
                Directory.CreateDirectory(folder);
                Debug.WriteLine($"[ScreenshotCapture] Created screenshot folder: {folder}");
            }
        }

        /// <summary>
        /// Parses an HTML hex color string such as "#4488FF" or "4488FF".
        /// Returns <paramref name="fallback"/> when the string is null, empty,
        /// or otherwise unparseable.
        /// </summary>
        private static DrawingColor ParseColor(string? hex, DrawingColor fallback)
        {
            if (string.IsNullOrWhiteSpace(hex))
                return fallback;

            try
            {
                // System.Drawing.ColorTranslator understands "#RRGGBB" and "RRGGBB".
                return System.Drawing.ColorTranslator.FromHtml(
                    hex.StartsWith('#') ? hex : "#" + hex);
            }
            catch
            {
                return fallback;
            }
        }

        // ------------------------------------------------------------------
        // Virtual-screen helpers — thin wrappers around SystemInformation so
        // they can be tested or swapped without PInvoke.
        // ------------------------------------------------------------------

        private static int SystemInformation_VirtualScreenLeft()   => System.Windows.Forms.SystemInformation.VirtualScreen.Left;
        private static int SystemInformation_VirtualScreenTop()    => System.Windows.Forms.SystemInformation.VirtualScreen.Top;
        private static int SystemInformation_VirtualScreenWidth()  => System.Windows.Forms.SystemInformation.VirtualScreen.Width;
        private static int SystemInformation_VirtualScreenHeight() => System.Windows.Forms.SystemInformation.VirtualScreen.Height;
    }
}
