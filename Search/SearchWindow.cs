using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using UIInspector.Interop;
using UIInspector.Session;

namespace UIInspector.Search
{
    /// <summary>What the user chose to do with the highlighted result.</summary>
    public enum SearchAction
    {
        None,
        Copy,
        ViewScreenshot,
    }

    /// <summary>
    /// A launcher-style search window over every captured element and favorite.
    ///
    /// Opens centred near the top of the active monitor, shows everything, and narrows
    /// as the user types — the input keeps focus for the whole session and the arrow
    /// keys drive the list, so a search is always "open, type, Enter" without the hand
    /// leaving the keyboard.
    ///
    /// The window only *decides*; it performs no clipboard or shell work itself.
    /// The chosen element and action are read back by <c>TrayApplication</c>, which keeps
    /// every clipboard and Process.Start call in one place rather than scattering them
    /// across dialogs.
    ///
    /// Keyboard:
    ///   Type          — filter
    ///   Up / Down     — move the highlight (wraps)
    ///   PgUp / PgDn   — jump by five
    ///   Enter         — copy the highlighted element, close
    ///   Shift+Enter   — open its screenshot, close
    ///   Escape        — close
    /// </summary>
    public sealed class SearchWindow : Form
    {
        // =====================================================================
        // Layout constants (design pixels at 96 DPI)
        // =====================================================================

        private const int WidthDesign      = 760;
        private const int InputHDesign     = 62;
        private const int FooterHDesign    = 34;
        private const int PadDesign        = 22;
        private const int IconSizeDesign   = 18;
        private const int EmptyListHDesign = 76;
        private const int CornerDesign     = 12;

        /// <summary>Rows shown before the list starts scrolling.</summary>
        private const int MaxVisibleRows = 6;

        // =====================================================================
        // Palette
        // =====================================================================

        private static readonly Color BackColorDark  = Color.FromArgb(0x1E, 0x1F, 0x22);
        private static readonly Color BorderColor    = Color.FromArgb(0x3A, 0x3D, 0x43);
        private static readonly Color DividerColor   = Color.FromArgb(0x2A, 0x2C, 0x31);
        private static readonly Color InputTextColor = Color.FromArgb(0xEC, 0xED, 0xEE);
        private static readonly Color IconColor      = Color.FromArgb(0x8A, 0x8F, 0x98);
        private static readonly Color FooterColor    = Color.FromArgb(0x6E, 0x72, 0x7A);

        // =====================================================================
        // State
        // =====================================================================

        private readonly List<SearchEntry> _entries;
        private readonly ResultsListView   _list;
        private readonly TextBox           _input;
        private readonly Color             _accent;
        private readonly float             _scale;
        private readonly Font              _footerFont;

        private WheelFilter? _wheelFilter;

        /// <summary>The element the user acted on, or null when they closed without choosing.</summary>
        public CapturedElement? ChosenElement { get; private set; }

        /// <summary>What they asked to do with it.</summary>
        public SearchAction ChosenAction { get; private set; } = SearchAction.None;

        // =====================================================================
        // Construction
        // =====================================================================

        public SearchWindow(
            InspectionSession? session,
            FavoritesStore?    favorites,
            string?            accentColor)
        {
            _entries = ElementSearch.BuildEntries(session, favorites);
            _accent  = ParseColor(accentColor, Color.FromArgb(0x44, 0x88, 0xFF));

            FormBorderStyle = FormBorderStyle.None;
            StartPosition   = FormStartPosition.Manual;
            ShowInTaskbar   = false;
            TopMost         = true;
            MinimizeBox     = false;
            MaximizeBox     = false;
            KeyPreview      = true;
            BackColor       = BackColorDark;
            DoubleBuffered  = true;
            Font            = new Font("Segoe UI", 9F, FontStyle.Regular);

            // Manual metrics throughout — the window is hand-painted, so WinForms
            // autoscaling would fight the drawing code rather than help it.
            AutoScaleMode = AutoScaleMode.None;

            // Place the window before its handle exists so it is *created* on the
            // monitor it will live on. DeviceDpi is only meaningful once the handle
            // is bound to a monitor, and every metric below derives from it — getting
            // this order wrong lays the window out at the wrong scale on a mixed-DPI
            // setup and never corrects itself.
            Screen screen = Screen.FromPoint(Cursor.Position);
            Location = new Point(screen.WorkingArea.Left, screen.WorkingArea.Top);
            _ = Handle;

            _scale      = DeviceDpi / 96f;
            _footerFont = new Font(Font.FontFamily, 8.25f, FontStyle.Regular);

            int pad      = Scale(PadDesign);
            int width    = Scale(WidthDesign);
            int inputH   = Scale(InputHDesign);
            int iconSize = Scale(IconSizeDesign);

            // ---- Search input ---------------------------------------------------
            int inputX = pad + iconSize + Scale(14);

            _input = new TextBox
            {
                BorderStyle = BorderStyle.None,
                BackColor   = BackColorDark,
                ForeColor   = InputTextColor,
                Font        = new Font(Font.FontFamily, 13.5f, FontStyle.Regular),
                Location    = new Point(inputX, 0),          // vertically centred below
                Width       = width - inputX - pad,
            };
            _input.Top = (inputH - _input.PreferredHeight) / 2;
            _input.TextChanged += OnInputChanged;
            Controls.Add(_input);
            ApplyPlaceholder();

            // ---- Results --------------------------------------------------------
            _list = new ResultsListView(_accent, _scale, Font)
            {
                BackColor = BackColorDark,
                Location  = new Point(0, inputH + 1),
                Width     = width,
                Height    = Scale(EmptyListHDesign),
            };
            _list.SelectionChanged += Invalidate;   // footer shows the result count
            _list.ItemActivated    += () => Choose(SearchAction.Copy);
            Controls.Add(_list);

            // Populate with everything; the user narrows from here.
            _list.SetItems(ElementSearch.Filter(_entries, null));

            ResizeToFit();
            CenterOnActiveScreen();

            ActiveControl = _input;
        }

        /// <summary>
        /// Installs the placeholder shown in the empty search box.
        ///
        /// Uses the native cue banner with its "keep showing while focused" flag rather
        /// than <c>TextBox.PlaceholderText</c>: WinForms hides its placeholder the moment
        /// the control takes focus, and this box is focused from the instant the window
        /// opens, so the managed property would never once be visible.
        /// </summary>
        private void ApplyPlaceholder()
        {
            string text = _entries.Count > 0
                ? $"Search {_entries.Count} {(_entries.Count == 1 ? "entry" : "entries")} by query, name, or type…"
                : "Nothing captured yet";

            NativeMethods.SendMessage(
                _input.Handle, NativeMethods.EM_SETCUEBANNER, new IntPtr(1), text);
        }

        // =====================================================================
        // Window chrome
        // =====================================================================

        /// <summary>
        /// Adds the class-level drop shadow. A borderless window is otherwise a flat
        /// slab against the desktop, which is what makes an overlay look pasted on
        /// rather than floating above what is behind it.
        /// </summary>
        protected override CreateParams CreateParams
        {
            get
            {
                const int CS_DROPSHADOW = 0x00020000;

                CreateParams cp = base.CreateParams;
                cp.ClassStyle |= CS_DROPSHADOW;
                return cp;
            }
        }

        /// <summary>
        /// Clips the window to a rounded rectangle. Applied on every resize because the
        /// window grows and shrinks as results come and go, and a stale region would
        /// leave the old silhouette behind.
        /// </summary>
        private void ApplyRoundedRegion()
        {
            using GraphicsPath path = ResultsListView.RoundedRect(
                new Rectangle(0, 0, Width, Height), Scale(CornerDesign));

            Region?.Dispose();
            Region = new Region(path);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);

            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            int pad      = Scale(PadDesign);
            int inputH   = Scale(InputHDesign);
            int iconSize = Scale(IconSizeDesign);
            int footerH  = Scale(FooterHDesign);

            // ---- Border ---------------------------------------------------------
            using (var pen = new Pen(BorderColor, 1))
            using (GraphicsPath path = ResultsListView.RoundedRect(
                       new Rectangle(0, 0, Width - 1, Height - 1), Scale(CornerDesign)))
            {
                g.DrawPath(pen, path);
            }

            // ---- Magnifier ------------------------------------------------------
            PaintSearchIcon(g, new Rectangle(pad, (inputH - iconSize) / 2, iconSize, iconSize));

            // ---- Dividers -------------------------------------------------------
            using (var divider = new SolidBrush(DividerColor))
            {
                g.FillRectangle(divider, 1, inputH, Width - 2, 1);
                g.FillRectangle(divider, 1, _list.Bottom, Width - 2, 1);
            }

            // ---- Footer ---------------------------------------------------------
            var footerRect = new Rectangle(pad, _list.Bottom + 1, Width - pad * 2, footerH);

            TextRenderer.DrawText(
                g, "↑↓ Navigate     ↵ Copy     ⇧↵ Screenshot     Esc Close",
                _footerFont, footerRect, FooterColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

            int count = _list.Items.Count;
            TextRenderer.DrawText(
                g, count == 1 ? "1 result" : $"{count} results",
                _footerFont, footerRect, FooterColor,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }

        /// <summary>Draws a magnifying glass: a ring plus a diagonal handle.</summary>
        private void PaintSearchIcon(Graphics g, Rectangle box)
        {
            using var pen = new Pen(IconColor, Math.Max(1.6f, 1.6f * _scale))
            {
                StartCap = LineCap.Round,
                EndCap   = LineCap.Round,
            };

            int ring = (int)(box.Width * 0.70);
            g.DrawEllipse(pen, box.X, box.Y, ring, ring);

            float from = box.X + ring * 0.78f;
            g.DrawLine(pen, from, box.Y + ring * 0.78f, box.Right - 1, box.Bottom - 1);
        }

        // =====================================================================
        // Sizing
        // =====================================================================

        /// <summary>
        /// Grows or shrinks the window to match the current result count, the way a
        /// launcher collapses as a search narrows. The top edge stays put so the input
        /// box does not slide around under the user's cursor while they type.
        /// </summary>
        private void ResizeToFit()
        {
            int visibleRows = Math.Min(_list.Items.Count, MaxVisibleRows);

            int listH = visibleRows > 0
                ? visibleRows * _list.RowHeight
                : Scale(EmptyListHDesign);

            if (_list.Height != listH)
                _list.Height = listH;

            int height = Scale(InputHDesign) + 1 + listH + 1 + Scale(FooterHDesign);

            if (ClientSize.Height != height || ClientSize.Width != Scale(WidthDesign))
                ClientSize = new Size(Scale(WidthDesign), height);

            ApplyRoundedRegion();
            Invalidate();
        }

        /// <summary>
        /// Centres horizontally on the monitor under the cursor and sits the window in
        /// the upper third — where launchers live, and above where the eye rests.
        /// </summary>
        private void CenterOnActiveScreen()
        {
            Rectangle work = Screen.FromPoint(Cursor.Position).WorkingArea;

            int x = work.Left + (work.Width - Width) / 2;
            int y = work.Top  + (int)(work.Height * 0.22);

            Location = new Point(
                Math.Max(x, work.Left),
                Math.Max(y, work.Top));
        }

        // =====================================================================
        // Filtering
        // =====================================================================

        private void OnInputChanged(object? sender, EventArgs e)
        {
            _list.SetItems(ElementSearch.Filter(_entries, _input.Text));
            ResizeToFit();
        }

        // =====================================================================
        // Keyboard
        // =====================================================================

        /// <summary>
        /// Navigation keys are claimed here rather than in the text box's KeyDown so the
        /// input can keep focus permanently: the user types continuously while the arrows
        /// drive the list underneath.
        /// </summary>
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            switch (keyData)
            {
                case Keys.Escape:
                    Close();
                    return true;

                case Keys.Down:
                    _list.MoveSelection(1);
                    return true;

                case Keys.Up:
                    _list.MoveSelection(-1);
                    return true;

                case Keys.PageDown:
                    _list.MoveSelection(5);
                    return true;

                case Keys.PageUp:
                    _list.MoveSelection(-5);
                    return true;

                case Keys.Enter:
                    Choose(SearchAction.Copy);
                    return true;

                case Keys.Enter | Keys.Shift:
                    Choose(SearchAction.ViewScreenshot);
                    return true;
            }

            return base.ProcessCmdKey(ref msg, keyData);
        }

        /// <summary>
        /// Records the highlighted element and the requested action, then closes.
        /// Does nothing when the list is empty, so Enter on a search with no matches
        /// is a no-op rather than a surprise close.
        /// </summary>
        private void Choose(SearchAction action)
        {
            SearchHit? hit = _list.SelectedHit;
            if (hit == null)
                return;

            if (action == SearchAction.ViewScreenshot &&
                string.IsNullOrWhiteSpace(hit.Entry.Element.ScreenshotPath))
            {
                return;
            }

            ChosenElement = hit.Entry.Element;
            ChosenAction  = action;
            DialogResult  = DialogResult.OK;

            Close();
        }

        // =====================================================================
        // Activation
        // =====================================================================

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);

            // The tray menu owned the foreground a moment ago, so the window can open
            // inactive — claim focus explicitly, exactly as QueryDialog does.
            Activate();
            NativeMethods.SetForegroundWindow(Handle);
            _input.Focus();

            _wheelFilter = new WheelFilter(_list);
            Application.AddMessageFilter(_wheelFilter);
        }

        /// <summary>
        /// Closes when focus moves elsewhere — standard launcher behaviour, and the
        /// reason no close button is needed. Suppressed once an action has been chosen,
        /// since the window is already on its way out.
        /// </summary>
        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);

            if (ChosenAction == SearchAction.None)
                Close();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (_wheelFilter != null)
            {
                Application.RemoveMessageFilter(_wheelFilter);
                _wheelFilter = null;
            }

            base.OnFormClosed(e);
        }

        // =====================================================================
        // Mouse wheel routing
        // =====================================================================

        /// <summary>
        /// Forwards wheel input to the results list. Windows delivers WM_MOUSEWHEEL to
        /// the focused control — which is deliberately always the search box — so without
        /// this the list would not scroll under the pointer at all.
        /// </summary>
        private sealed class WheelFilter : IMessageFilter
        {
            private const int WM_MOUSEWHEEL = 0x020A;

            private readonly ResultsListView _target;

            public WheelFilter(ResultsListView target) => _target = target;

            public bool PreFilterMessage(ref Message m)
            {
                if (m.Msg != WM_MOUSEWHEEL || _target.IsDisposed || !_target.IsHandleCreated)
                    return false;

                Point client = _target.PointToClient(Cursor.Position);
                if (!_target.ClientRectangle.Contains(client))
                    return false;

                int delta = (short)((m.WParam.ToInt64() >> 16) & 0xFFFF);
                _target.ScrollByRows(delta > 0 ? -3 : 3);

                return true;   // handled — do not let the text box see it
            }
        }

        // =====================================================================
        // Helpers
        // =====================================================================

        private int Scale(int design) => Math.Max(1, (int)Math.Round(design * _scale));

        private static Color ParseColor(string? hex, Color fallback)
        {
            if (string.IsNullOrWhiteSpace(hex))
                return fallback;

            try
            {
                return ColorTranslator.FromHtml(hex.StartsWith('#') ? hex : "#" + hex);
            }
            catch
            {
                return fallback;
            }
        }

        // =====================================================================
        // Disposal
        // =====================================================================

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _footerFont.Dispose();
                _input.Font.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
