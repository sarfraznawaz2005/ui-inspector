using System;
using System.Drawing;
using System.Windows.Forms;
using UIInspector.Interop;

namespace UIInspector.Picker
{
    /// <summary>
    /// A WinForms dialog that appears near the cursor after an element is picked
    /// and lets the user type a query / description for that element.
    ///
    /// Uses AutoScaleMode.Font for proper high-DPI scaling.
    ///
    /// Keyboard shortcuts:
    ///   Enter        — confirms and closes with DialogResult.OK
    ///   Ctrl+Enter   — inserts a newline in the text box
    ///   Escape       — skips and closes with DialogResult.Cancel
    /// </summary>
    public sealed class QueryDialog : Form
    {
        private readonly TextBox _queryTextBox;
        private readonly Button  _addButton;
        private readonly Button  _skipButton;
        private int _btnGap;          // scaled gap between textbox and buttons
        private bool _layoutReady;    // true after constructor finishes

        /// <summary>
        /// The text the user entered, or empty if they entered nothing.
        /// Captured while the dialog is closing: the text box loses focus after that,
        /// which puts the placeholder back into <see cref="TextBox.Text"/>.
        /// </summary>
        public string QueryText { get; private set; } = string.Empty;

        private const string PlaceholderText = "Describe what this element does...";

        /// <summary>Stands in for the placeholder should it ever be read as user input.</summary>
        private const string PlaceholderLeakText = "Check that!";

        public QueryDialog(string controlType, string name, string automationId, string existingQuery, bool isEdit = false)
        {
            SuspendLayout();

            Text             = isEdit ? "Edit Element Query" : "Add Element Query";
            Icon             = LoadAppIcon();
            FormBorderStyle  = FormBorderStyle.FixedDialog;
            StartPosition    = FormStartPosition.Manual;
            MaximizeBox      = false;
            MinimizeBox      = false;
            ShowInTaskbar    = false;
            TopMost          = true;

            AutoScaleMode       = AutoScaleMode.Font;
            AutoScaleDimensions = new SizeF(7F, 15F); // Segoe UI 9pt at 96 DPI
            Font                = new Font("Segoe UI", 9F, FontStyle.Regular);

            // Width at 96 DPI; height is computed from controls below.
            int designW = 560;
            ClientSize = new Size(designW, 300); // temporary, recalculated below

            int pad  = 16;
            int y    = pad;
            int fullW = designW - pad * 2;

            // ── Header: "ControlType "Name"" ──
            string headerText = BuildHeaderText(controlType, name);
            var headerLabel = new Label
            {
                Text         = headerText,
                Font         = new Font(Font.FontFamily, 10f, FontStyle.Bold),
                AutoSize     = false,
                AutoEllipsis = false,  // allow wrapping; height is adjusted after layout
                Location     = new Point(pad, y),
                Size         = new Size(fullW, 24),
                Anchor       = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
            };
            Controls.Add(headerLabel);
            y += 28;

            // ── Subtitle: "AutomationId: ..." ──
            string subtitleText = string.IsNullOrWhiteSpace(automationId)
                ? "AutomationId: (none)"
                : $"AutomationId: {automationId}";

            var subtitleLabel = new Label
            {
                Text         = subtitleText,
                ForeColor    = SystemColors.GrayText,
                AutoSize     = false,
                AutoEllipsis = true,
                Location     = new Point(pad, y),
                Size         = new Size(fullW, 20),
                Anchor       = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
            };
            Controls.Add(subtitleLabel);
            y += 28;

            // ── Text box (starts single-line height, grows as user types) ──
            int btnH     = 32;
            int singleLineH = 24;
            int maxTextBoxH = 120;  // max ~6 lines before scrollbar kicks in

            _queryTextBox = new TextBox
            {
                Multiline     = true,
                WordWrap      = true,
                ScrollBars    = ScrollBars.None,
                Location      = new Point(pad, y),
                Size          = new Size(fullW, singleLineH),
                Text          = existingQuery,
                AcceptsReturn = false,
                Anchor        = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
            };
            _queryTextBox.KeyDown += OnTextBoxKeyDown;
            _queryTextBox.TextChanged += (_, _) => AutoGrowTextBox(y, singleLineH, maxTextBoxH, pad, btnH);
            ApplyPlaceholder(_queryTextBox, PlaceholderText);
            Controls.Add(_queryTextBox);

            // ── Buttons (positioned below textbox, move as it grows) ──
            int btnW  = 100;
            int btnY  = _queryTextBox.Bottom + 12;

            _addButton = new Button
            {
                Text         = isEdit ? "Save" : "Add",
                Location     = new Point(designW - pad - btnW * 2 - 10, btnY),
                Size         = new Size(btnW, btnH),
                DialogResult = DialogResult.OK,
                Anchor       = AnchorStyles.Top | AnchorStyles.Right,
            };
            Controls.Add(_addButton);

            _skipButton = new Button
            {
                Text         = "Skip",
                Location     = new Point(designW - pad - btnW, btnY),
                Size         = new Size(btnW, btnH),
                DialogResult = DialogResult.Cancel,
                Anchor       = AnchorStyles.Top | AnchorStyles.Right,
            };
            Controls.Add(_skipButton);

            AcceptButton = _addButton;
            CancelButton = _skipButton;

            ResumeLayout(true);

            // After ResumeLayout all positions are DPI-scaled.
            // Measure how tall the header label actually needs to be for its text
            // to wrap fully, and push every control below it down if needed.
            int neededHeaderH = TextRenderer.MeasureText(
                headerLabel.Text,
                headerLabel.Font,
                new Size(headerLabel.Width, int.MaxValue),
                TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl).Height + 4;

            if (neededHeaderH > headerLabel.Height)
            {
                int delta = neededHeaderH - headerLabel.Height;
                headerLabel.Height  = neededHeaderH;
                subtitleLabel.Top  += delta;
                _queryTextBox.Top  += delta;
                _addButton.Top     += delta;
                _skipButton.Top    += delta;
            }

            // Capture the scaled gap and compute correct form height.
            _btnGap = _skipButton.Top - _queryTextBox.Bottom;
            ClientSize = new Size(ClientSize.Width, _skipButton.Bottom + _btnGap);
            _layoutReady = true;

            // If editing an existing query, trigger initial sizing now.
            if (!string.IsNullOrEmpty(existingQuery))
                AutoGrowTextBox(0, 24, 120, 16, 32);

            CenterOnScreen();
            ActiveControl = _queryTextBox;
        }

        // =====================================================================
        // Auto-grow text box
        // =====================================================================

        private void AutoGrowTextBox(int textBoxTopDesign, int minHDesign, int maxHDesign, int padDesign, int btnHDesign)
        {
            if (!_layoutReady) return;

            // Get the DPI scale factor from the actual vs design font metrics.
            float scale = CurrentAutoScaleDimensions.Height / 15F; // 15F = design baseline
            int minH = (int)(minHDesign * scale);
            int maxH = (int)(maxHDesign * scale);

            // Measure how tall the text actually needs to be.
            Size proposed = new Size(_queryTextBox.Width - 8, int.MaxValue);
            int contentH = TextRenderer.MeasureText(
                _queryTextBox.Text + " ", _queryTextBox.Font, proposed,
                TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl).Height + 8;

            int newH = Math.Clamp(contentH, minH, maxH);
            if (newH == _queryTextBox.Height) return;

            SuspendLayout();

            _queryTextBox.Height = newH;
            _queryTextBox.ScrollBars = newH >= maxH ? ScrollBars.Vertical : ScrollBars.None;

            // Reposition buttons below textbox, then size form to fit.
            int btnY = _queryTextBox.Bottom + _btnGap;
            _addButton.Top  = btnY;
            _skipButton.Top = btnY;
            ClientSize = new Size(ClientSize.Width, _skipButton.Bottom + _btnGap);

            ResumeLayout(true);
        }

        // =====================================================================
        // Positioning
        // =====================================================================

        /// <summary>
        /// Centers the dialog within the working area of the screen the cursor is
        /// currently on, so it always opens centred on the monitor the user is using.
        /// </summary>
        private void CenterOnScreen()
        {
            Screen screen = Screen.FromPoint(Cursor.Position);
            Rectangle workArea = screen.WorkingArea;

            int x = workArea.Left + (workArea.Width  - Width)  / 2;
            int y = workArea.Top  + (workArea.Height - Height) / 2;

            // Guard against a dialog larger than the work area.
            x = Math.Max(x, workArea.Left);
            y = Math.Max(y, workArea.Top);

            Location = new Point(x, y);
        }

        /// <summary>
        /// When the dialog appears the foreground belongs to whichever app the user
        /// was inspecting, so it can open inactive (taskbar flash, no keyboard focus).
        /// Pull it to the foreground and focus the input field so the user can type
        /// the query immediately. The dialog stays always-on-top (TopMost) so it is
        /// never hidden behind the inspected window.
        /// </summary>
        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);

            Activate();
            NativeMethods.SetForegroundWindow(Handle);

            _queryTextBox.Focus();
        }

        // =====================================================================
        // Keyboard
        // =====================================================================

        private void OnTextBoxKeyDown(object? sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter && e.Control)
            {
                e.SuppressKeyPress = true;
                int caret = _queryTextBox.SelectionStart;
                _queryTextBox.Text = _queryTextBox.Text.Insert(caret, Environment.NewLine);
                _queryTextBox.SelectionStart = caret + Environment.NewLine.Length;
            }
        }

        // =====================================================================
        // Placeholder helpers
        // =====================================================================

        private static readonly Color PlaceholderColor = SystemColors.GrayText;
        private static readonly Color NormalColor      = SystemColors.WindowText;

        private static void ApplyPlaceholder(TextBox box, string placeholder)
        {
            if (!string.IsNullOrEmpty(box.Text))
                return;

            box.ForeColor = PlaceholderColor;
            box.Text      = placeholder;

            box.GotFocus += (_, _) =>
            {
                if (box.ForeColor == PlaceholderColor)
                {
                    box.Text      = string.Empty;
                    box.ForeColor = NormalColor;
                }
            };

            box.LostFocus += (_, _) =>
            {
                if (string.IsNullOrEmpty(box.Text))
                {
                    box.ForeColor = PlaceholderColor;
                    box.Text      = placeholder;
                }
            };
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            string text = _queryTextBox.ForeColor == PlaceholderColor
                ? string.Empty
                : _queryTextBox.Text;

            QueryText = text.Trim() == PlaceholderText ? PlaceholderLeakText : text;
            base.OnFormClosing(e);
        }

        // =====================================================================
        // Helpers
        // =====================================================================

        private static string BuildHeaderText(string controlType, string name)
        {
            const int MaxNameLength = 50;
            string displayName = string.IsNullOrWhiteSpace(name)
                ? "(unnamed)"
                : (name.Length > MaxNameLength ? name[..MaxNameLength] + "..." : name);
            string displayType = string.IsNullOrWhiteSpace(controlType) ? "Element" : controlType;
            return $"{displayType} \"{displayName}\"";
        }

        private static Icon? LoadAppIcon()
        {
            try
            {
                var stream = System.Reflection.Assembly.GetExecutingAssembly()
                    .GetManifestResourceStream("logo.ico");
                return stream != null ? new Icon(stream) : null;
            }
            catch { return null; }
        }
    }
}
