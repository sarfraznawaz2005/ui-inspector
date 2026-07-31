using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;
using UIInspector.Session;

namespace UIInspector.Search
{
    /// <summary>
    /// The result rows of <see cref="SearchWindow"/>: a fully hand-painted list with
    /// screenshot thumbnails, hover and selection states, and its own slim scrollbar.
    ///
    /// Written from scratch rather than owner-drawing a <see cref="ListBox"/> because a
    /// ListBox brings a system scrollbar that renders light-on-light against a dark
    /// launcher and cannot be restyled — which is exactly the detail that makes a
    /// custom-themed window look unfinished. Painting the rows ourselves also gets us
    /// per-row thumbnails and hover feedback for less code than fighting the control.
    /// </summary>
    internal sealed class ResultsListView : Control
    {
        // =====================================================================
        // Layout constants (design pixels at 96 DPI — scaled via _scale)
        // =====================================================================

        private const int RowHeightDesign  = 62;
        private const int PadDesign        = 12;
        private const int ThumbWDesign     = 72;
        private const int ThumbHDesign     = 44;
        private const int TextGapDesign    = 14;
        private const int ScrollBarWDesign = 4;

        // =====================================================================
        // Palette
        // =====================================================================

        private static readonly Color RowHoverColor    = Color.FromArgb(0x2A, 0x2C, 0x31);
        private static readonly Color TitleColor       = Color.FromArgb(0xEC, 0xED, 0xEE);
        private static readonly Color SubtitleColor    = Color.FromArgb(0x9A, 0x9E, 0xA7);
        private static readonly Color DimColor         = Color.FromArgb(0x6E, 0x72, 0x7A);
        private static readonly Color StarColor        = Color.FromArgb(0xF5, 0xC5, 0x42);
        private static readonly Color ThumbBackColor   = Color.FromArgb(0x26, 0x28, 0x2C);
        private static readonly Color ScrollTrackColor = Color.FromArgb(0x26, 0x28, 0x2C);

        // =====================================================================
        // State
        // =====================================================================

        private readonly Color _accent;
        private readonly float _scale;

        private IReadOnlyList<SearchHit> _items = Array.Empty<SearchHit>();
        private int _selectedIndex = -1;
        private int _hoverIndex    = -1;
        private int _scrollOffset;          // in pixels

        /// <summary>
        /// Thumbnails decoded from the elements' PNGs, keyed by path. Cached because a
        /// row repaints on every keystroke, hover, and scroll — re-decoding per paint
        /// would make the list visibly stutter. A null value marks a path that failed
        /// to load, so a missing file is not retried on every frame.
        /// </summary>
        private readonly Dictionary<string, Image?> _thumbnails = new(StringComparer.OrdinalIgnoreCase);

        private readonly Font _titleFont;
        private readonly Font _subtitleFont;
        private readonly Font _badgeFont;

        // =====================================================================
        // Events
        // =====================================================================

        /// <summary>Raised when the highlighted row changes (keyboard or mouse).</summary>
        public event Action? SelectionChanged;

        /// <summary>Raised when a row is double-clicked — the mouse equivalent of Enter.</summary>
        public event Action? ItemActivated;

        // =====================================================================
        // Construction
        // =====================================================================

        public ResultsListView(Color accent, float scale, Font baseFont)
        {
            _accent = accent;
            _scale  = scale;

            _titleFont    = new Font(baseFont.FontFamily, 10f, FontStyle.Regular);
            _subtitleFont = new Font(baseFont.FontFamily, 8.75f, FontStyle.Regular);
            _badgeFont    = new Font(baseFont.FontFamily, 8f,  FontStyle.Regular);

            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.UserPaint |
                ControlStyles.ResizeRedraw,
                true);

            // The search box keeps focus for the whole session — this control is driven
            // by the window's key handling, never by tabbing into it.
            TabStop = false;
        }

        // =====================================================================
        // Public surface
        // =====================================================================

        public int RowHeight => Scale(RowHeightDesign);

        public IReadOnlyList<SearchHit> Items => _items;

        /// <summary>
        /// Replaces the results. Selection resets to the top hit, which is what the
        /// user wants after every keystroke — the best match should be one Enter away.
        /// </summary>
        public void SetItems(IReadOnlyList<SearchHit> items)
        {
            _items         = items;
            _selectedIndex = items.Count > 0 ? 0 : -1;
            _hoverIndex    = -1;
            _scrollOffset  = 0;

            Invalidate();
            SelectionChanged?.Invoke();
        }

        /// <summary>The highlighted hit, or null when there are no results.</summary>
        public SearchHit? SelectedHit =>
            _selectedIndex >= 0 && _selectedIndex < _items.Count ? _items[_selectedIndex] : null;

        /// <summary>
        /// Moves the highlight by <paramref name="delta"/> rows, wrapping at both ends
        /// so holding Down cycles rather than dead-ending.
        /// </summary>
        public void MoveSelection(int delta)
        {
            if (_items.Count == 0) return;

            int next = _selectedIndex + delta;

            if (next < 0)                next = _items.Count - 1;
            else if (next >= _items.Count) next = 0;

            SetSelectedIndex(next);
        }

        /// <summary>Scrolls by <paramref name="rows"/> without moving the highlight.</summary>
        public void ScrollByRows(int rows)
        {
            int max = Math.Max(0, _items.Count * RowHeight - Height);
            _scrollOffset = Math.Clamp(_scrollOffset + rows * RowHeight, 0, max);
            Invalidate();
        }

        // =====================================================================
        // Selection
        // =====================================================================

        private void SetSelectedIndex(int index)
        {
            if (index == _selectedIndex) return;

            _selectedIndex = index;
            EnsureVisible(index);
            Invalidate();
            SelectionChanged?.Invoke();
        }

        /// <summary>Scrolls the minimum distance needed to bring a row fully into view.</summary>
        private void EnsureVisible(int index)
        {
            if (index < 0) return;

            int rowTop    = index * RowHeight;
            int rowBottom = rowTop + RowHeight;

            if (rowTop < _scrollOffset)
                _scrollOffset = rowTop;
            else if (rowBottom > _scrollOffset + Height)
                _scrollOffset = rowBottom - Height;

            int max = Math.Max(0, _items.Count * RowHeight - Height);
            _scrollOffset = Math.Clamp(_scrollOffset, 0, max);
        }

        // =====================================================================
        // Mouse
        // =====================================================================

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);

            int index = HitTest(e.Y);
            if (index != _hoverIndex)
            {
                _hoverIndex = index;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);

            if (_hoverIndex != -1)
            {
                _hoverIndex = -1;
                Invalidate();
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);

            int index = HitTest(e.Y);
            if (index >= 0)
                SetSelectedIndex(index);
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);

            if (HitTest(e.Y) >= 0)
                ItemActivated?.Invoke();
        }

        /// <summary>
        /// Scrolls the list. Called by the window's message filter as well as by
        /// WinForms, because the search box holds focus and would otherwise swallow
        /// the wheel — see <see cref="SearchWindow"/>.
        /// </summary>
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            ScrollByRows(e.Delta > 0 ? -1 : 1);
        }

        /// <summary>Returns the row index at a client Y coordinate, or -1.</summary>
        private int HitTest(int y)
        {
            int index = (y + _scrollOffset) / RowHeight;
            return index >= 0 && index < _items.Count ? index : -1;
        }

        // =====================================================================
        // Painting
        // =====================================================================

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            using (var back = new SolidBrush(BackColor))
                g.FillRectangle(back, ClientRectangle);

            if (_items.Count == 0)
            {
                PaintEmptyState(g);
                return;
            }

            // Only paint rows intersecting the viewport.
            int first = Math.Max(0, _scrollOffset / RowHeight);
            int last  = Math.Min(_items.Count - 1, (_scrollOffset + Height) / RowHeight);

            for (int i = first; i <= last; i++)
            {
                var bounds = new Rectangle(
                    0, i * RowHeight - _scrollOffset, Width, RowHeight);

                PaintRow(g, _items[i], bounds, isSelected: i == _selectedIndex, isHover: i == _hoverIndex);
            }

            PaintScrollBar(g);
        }

        private void PaintEmptyState(Graphics g)
        {
            TextRenderer.DrawText(
                g, "No matching elements", _titleFont, ClientRectangle, DimColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }

        private void PaintRow(Graphics g, SearchHit hit, Rectangle bounds, bool isSelected, bool isHover)
        {
            CapturedElement element = hit.Entry.Element;

            int pad = Scale(PadDesign);

            // ---- Row background -------------------------------------------------
            if (isSelected)
            {
                // A tinted wash plus an accent bar: readable without the heavy
                // full-saturation fill a system listbox would use.
                using var fill = new SolidBrush(Color.FromArgb(46, _accent));
                g.FillRectangle(fill, bounds);

                using var bar = new SolidBrush(_accent);
                g.FillRectangle(bar, new Rectangle(bounds.X, bounds.Y, Scale(3), bounds.Height));
            }
            else if (isHover)
            {
                using var fill = new SolidBrush(RowHoverColor);
                g.FillRectangle(fill, bounds);
            }

            // ---- Thumbnail ------------------------------------------------------
            int thumbW = Scale(ThumbWDesign);
            int thumbH = Scale(ThumbHDesign);
            var thumbBox = new Rectangle(
                bounds.X + pad,
                bounds.Y + (bounds.Height - thumbH) / 2,
                thumbW, thumbH);

            PaintThumbnail(g, element.ScreenshotPath, thumbBox);

            // ---- Text column ----------------------------------------------------
            int textX = thumbBox.Right + Scale(TextGapDesign);
            int textW = bounds.Right - pad - textX;

            // Process name, right-aligned, so the title can never overrun it.
            if (!string.IsNullOrWhiteSpace(element.ProcessName))
            {
                Size procSize = TextRenderer.MeasureText(
                    g, element.ProcessName, _badgeFont, new Size(int.MaxValue, int.MaxValue),
                    TextFormatFlags.NoPrefix);

                var procRect = new Rectangle(
                    bounds.Right - pad - procSize.Width,
                    bounds.Y + (bounds.Height - procSize.Height) / 2,
                    procSize.Width, procSize.Height);

                TextRenderer.DrawText(g, element.ProcessName, _badgeFont, procRect, DimColor,
                    TextFormatFlags.NoPrefix);

                textW -= procSize.Width + Scale(10);
            }

            int titleY = bounds.Y + Scale(11);
            int titleX = textX;

            // ---- Favorite star --------------------------------------------------
            if (hit.Entry.IsFavorite)
            {
                var starRect = new Rectangle(titleX, titleY, Scale(16), Scale(18));
                TextRenderer.DrawText(g, "★", _titleFont, starRect, StarColor,
                    TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);

                titleX += Scale(19);
                textW  -= Scale(19);
            }

            // ---- Title: [n] ControlType "Name" -----------------------------------
            string title = $"[{element.Index}] {element.ControlType} \"{DisplayName(element.Name)}\"";

            TextRenderer.DrawText(g, title, _titleFont,
                new Rectangle(titleX, titleY, Math.Max(textW, 1), Scale(18)),
                TitleColor,
                TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);

            // ---- Subtitle: the user's own query, which is what they searched for.
            //      Falls back to the selector when the element was captured without one.
            bool  hasQuery = !string.IsNullOrWhiteSpace(element.Query);
            string subtitle = hasQuery
                ? CollapseWhitespace(element.Query)
                : (string.IsNullOrWhiteSpace(element.Selector) ? "(no query)" : element.Selector);

            TextRenderer.DrawText(g, subtitle, _subtitleFont,
                new Rectangle(textX, bounds.Y + Scale(33), Math.Max(textW, 1), Scale(18)),
                hasQuery ? SubtitleColor : DimColor,
                TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        }

        /// <summary>
        /// Draws the element's screenshot into <paramref name="box"/>, letterboxed so a
        /// wide or tall capture keeps its aspect ratio instead of being squashed.
        /// </summary>
        private void PaintThumbnail(Graphics g, string path, Rectangle box)
        {
            using (var back = new SolidBrush(ThumbBackColor))
            using (var rounded = RoundedRect(box, Scale(4)))
                g.FillPath(back, rounded);

            Image? image = GetThumbnail(path);
            if (image == null)
                return;

            double scale = Math.Min(
                (double)box.Width  / image.Width,
                (double)box.Height / image.Height);

            int w = Math.Max(1, (int)(image.Width  * scale));
            int h = Math.Max(1, (int)(image.Height * scale));

            var dest = new Rectangle(
                box.X + (box.Width  - w) / 2,
                box.Y + (box.Height - h) / 2,
                w, h);

            InterpolationMode previous = g.InterpolationMode;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(image, dest);
            g.InterpolationMode = previous;
        }

        /// <summary>
        /// Returns the decoded screenshot for a path, loading and caching on first use.
        /// The file is read into memory and copied into an independent bitmap so the PNG
        /// is not left locked on disk — the session deletes these files while the app runs.
        /// </summary>
        private Image? GetThumbnail(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return null;

            if (_thumbnails.TryGetValue(path, out Image? cached))
                return cached;

            Image? loaded = null;

            try
            {
                if (File.Exists(path))
                {
                    using var stream = new MemoryStream(File.ReadAllBytes(path));
                    using var source = Image.FromStream(stream);

                    // Downscale once, up front: rows redraw constantly and blitting a
                    // full-size capture every frame is needless work.
                    int boxW = Scale(ThumbWDesign) * 2;
                    int boxH = Scale(ThumbHDesign) * 2;

                    double factor = Math.Min(
                        Math.Min((double)boxW / source.Width, (double)boxH / source.Height), 1.0);

                    int w = Math.Max(1, (int)(source.Width  * factor));
                    int h = Math.Max(1, (int)(source.Height * factor));

                    var bitmap = new Bitmap(w, h);
                    using (var g = Graphics.FromImage(bitmap))
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.DrawImage(source, new Rectangle(0, 0, w, h));
                    }

                    loaded = bitmap;
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(
                    $"[ResultsListView] Could not load thumbnail '{path}': {ex.Message}");
            }

            // Cached even when null, so an unreadable file is not retried each paint.
            _thumbnails[path] = loaded;
            return loaded;
        }

        private void PaintScrollBar(Graphics g)
        {
            int contentH = _items.Count * RowHeight;
            if (contentH <= Height)
                return;

            int barW = Scale(ScrollBarWDesign);
            int barX = Width - barW - Scale(4);

            int thumbH = Math.Max(Scale(24), (int)((double)Height / contentH * Height));
            int travel = Height - thumbH;
            int maxOff = contentH - Height;
            int thumbY = maxOff > 0 ? (int)((double)_scrollOffset / maxOff * travel) : 0;

            using (var track = new SolidBrush(ScrollTrackColor))
            using (var path  = RoundedRect(new Rectangle(barX, 0, barW, Height), barW / 2))
                g.FillPath(track, path);

            using (var thumb = new SolidBrush(Color.FromArgb(150, _accent)))
            using (var path  = RoundedRect(new Rectangle(barX, thumbY, barW, thumbH), barW / 2))
                g.FillPath(thumb, path);
        }

        // =====================================================================
        // Helpers
        // =====================================================================

        private int Scale(int design) => Math.Max(1, (int)Math.Round(design * _scale));

        private static string DisplayName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "(unnamed)";
            return CollapseWhitespace(name);
        }

        private static string CollapseWhitespace(string text) =>
            System.Text.RegularExpressions.Regex.Replace(text.Trim(), @"\s+", " ");

        internal static GraphicsPath RoundedRect(Rectangle bounds, int radius)
        {
            var path = new GraphicsPath();

            if (radius <= 0)
            {
                path.AddRectangle(bounds);
                return path;
            }

            int d = radius * 2;

            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();

            return path;
        }

        // =====================================================================
        // Disposal
        // =====================================================================

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                foreach (Image? image in _thumbnails.Values)
                    image?.Dispose();

                _thumbnails.Clear();

                _titleFont.Dispose();
                _subtitleFont.Dispose();
                _badgeFont.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
