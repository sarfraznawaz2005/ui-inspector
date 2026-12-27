using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Automation;
using System.Windows.Forms;
using UIInspector.Hotkeys;
using UIInspector.Inspection;
using UIInspector.Inspection.Cdp;
using UIInspector.Picker;
using UIInspector.Search;
using UIInspector.Session;
using UIInspector.Settings;

namespace UIInspector.Tray
{
    /// <summary>
    /// Central application context for UI Inspector.
    ///
    /// Extends <see cref="ApplicationContext"/> so that the application's lifetime
    /// is tied to the tray icon rather than to any visible window.
    /// Responsible for:
    ///   - Creating and showing the <see cref="NotifyIcon"/>
    ///   - Owning the <see cref="InspectionSession"/> and the <see cref="ElementPicker"/>
    ///   - Orchestrating the full pick flow (pick → screenshot → query → session.Add)
    ///   - Regenerating the context menu whenever the session changes
    ///   - Responding to left-click (show menu) and right-click (automatic via WinForms)
    ///   - Disposing all resources on exit
    /// </summary>
    public sealed class TrayApplication : ApplicationContext
    {
        // =====================================================================
        // Fields
        // =====================================================================

        private readonly NotifyIcon       _notifyIcon;
        private readonly AppSettings      _settings;

        // Session, favorites, and pickers — owned by TrayApplication for the
        // process lifetime.
        private readonly InspectionSession _session;
        private readonly FavoritesStore    _favorites;
        private readonly ElementPicker     _picker;
        private readonly SpotPicker        _spotPicker;

        // Global hotkey manager — receives WM_HOTKEY and fires HotkeyPressed.
        private readonly GlobalHotkeyManager _hotkeyManager;

        // The base logo icon (shown when no elements are captured) and the
        // generated badge icon (base logo + count pill, regenerated on each
        // count change). Both are disposed when the application exits.
        private readonly Icon _baseIcon;
        private Icon? _badgeIcon;

        // Track how many elements are currently captured.
        // Kept as a field so RefreshTooltip/UpdateElementCount can use it cheaply.
        private int _capturedElementCount = 0;

        // Guard against re-entrant pick calls (user double-clicks the menu item).
        private volatile bool _pickInProgress = false;

        // =====================================================================
        // Constructor
        // =====================================================================

        /// <summary>
        /// Initialises the tray icon, session, picker, and wires all event handlers.
        /// </summary>
        public TrayApplication()
        {
            // Load user settings (or defaults if first run).
            _settings = SettingsManager.Load();

            // Load the base logo icon from the embedded resource.
            var asm = System.Reflection.Assembly.GetExecutingAssembly();
            using (var stream = asm.GetManifestResourceStream("logo.ico"))
                _baseIcon = new Icon(stream!);

            // Restore the session and subscribe to changes so the menu stays current.
            _session = InspectionSession.Load();
            _session.SessionChanged += OnSessionChanged;

            _favorites = FavoritesStore.Load();
            _favorites.FavoritesChanged += OnSessionChanged;

            // Create pickers (reusable across multiple pick sessions).
            _picker     = new ElementPicker();
            _spotPicker = new SpotPicker();

            // Run screenshot auto-cleanup on startup if the user has opted in.
            if (_settings.AutoCleanScreenshots)
                RunScreenshotCleanup();

            // Build the NotifyIcon.
            _notifyIcon = new NotifyIcon
            {
                Icon             = _baseIcon,
                Text             = "UI Inspector",
                Visible          = true,
                ContextMenuStrip = BuildMenu(),
            };

            // Left-click should also show the context menu.
            _notifyIcon.MouseClick += OnTrayIconMouseClick;

            // Set up global hotkeys.
            _hotkeyManager = new GlobalHotkeyManager();
            _hotkeyManager.Register(1, _settings.PickHotkey);
            _hotkeyManager.Register(2, _settings.CopyHotkey);
            _hotkeyManager.Register(3, _settings.SpotHotkey);
            _hotkeyManager.HotkeyPressed += OnHotkeyPressed;

            // Show the badge and tooltip for any restored elements.
            UpdateElementCount(_session.Count);
        }

        // =====================================================================
        // Public methods
        // =====================================================================

        /// <summary>
        /// Updates the captured-element count displayed in the tray menu and tooltip,
        /// and optionally switches between the idle and active icons.
        /// </summary>
        public void UpdateElementCount(int count)
        {
            _capturedElementCount = count;

            // Show the base logo when empty; otherwise overlay a count pill on
            // top of the same logo. Regenerate the badge each time the count
            // changes and dispose the previous one to avoid leaking GDI handles.
            Icon? oldBadge = _badgeIcon;

            if (count > 0)
            {
                _badgeIcon = IconGenerator.CreateBadgedIcon(_baseIcon, count);
                _notifyIcon.Icon = _badgeIcon;
            }
            else
            {
                _badgeIcon = null;
                _notifyIcon.Icon = _baseIcon;
            }

            oldBadge?.Dispose();

            // Rebuild the menu so counts and enabled-states are current.
            DisposeCurrentMenu();
            _notifyIcon.ContextMenuStrip = BuildMenu();

            RefreshTooltip();
        }

        // =====================================================================
        // Private — menu construction
        // =====================================================================

        /// <summary>
        /// Builds a fresh <see cref="ContextMenuStrip"/> from the current session state.
        /// </summary>
        private ContextMenuStrip BuildMenu() =>
            TrayMenuBuilder.Build(
                session:   _session,
                favorites: _favorites,
                callbacks: new TrayMenuCallbacks
                {
                    PickElement = OnPickElementClicked,
                    PickSpot    = OnPickSpotClicked,
                    Search      = OnSearchClicked,
                    CopyAll     = OnCopyAllClicked,
                    ClearAll    = OnClearAllClicked,
                    Settings    = OnSettingsClicked,

                    CopyElement    = OnCopySingleClicked,
                    EditQuery      = OnEditQueryClicked,
                    ViewScreenshot = OnViewShotClicked,
                    Favorite       = OnFavoriteClicked,
                    Remove         = OnRemoveClicked,

                    CopyAllFavorites       = OnCopyAllFavoritesClicked,
                    ClearAllFavorites      = OnClearAllFavoritesClicked,
                    CopyFavorite           = OnCopyFavoriteClicked,
                    EditFavoriteQuery      = OnEditFavoriteQueryClicked,
                    ViewFavoriteScreenshot = OnViewFavoriteShotClicked,
                    RemoveFavorite         = OnRemoveFavoriteClicked,
                });

        // =====================================================================
        // Private — settings dialog
        // =====================================================================

        /// <summary>
        /// Opens the Settings dialog.  When the user saves, re-reads the settings
        /// from disk into the in-memory <see cref="_settings"/> object and
        /// re-registers the (possibly changed) global hotkeys.
        /// </summary>
        private void OnSettingsClicked(object? sender, EventArgs e)
        {
            using var dialog = new SettingsDialog(_settings);

            if (dialog.ShowDialog() == DialogResult.OK)
            {
                // The dialog has already written to disk via SettingsManager.Save.
                // Re-read so our in-memory state reflects the new values.
                AppSettings newSettings = SettingsManager.Load();
                CopySettings(newSettings, _settings);

                // Re-register hotkeys — combos may have changed.
                _hotkeyManager.UnregisterAll();
                _hotkeyManager.Register(1, _settings.PickHotkey);
                _hotkeyManager.Register(2, _settings.CopyHotkey);
                _hotkeyManager.Register(3, _settings.SpotHotkey);

                Debug.WriteLine("[TrayApplication] Settings reloaded after dialog save.");
            }
        }

        /// <summary>
        /// Copies every property from <paramref name="source"/> into
        /// <paramref name="destination"/>, allowing the readonly <see cref="_settings"/>
        /// field to stay in place while its contents are refreshed.
        /// </summary>
        private static void CopySettings(AppSettings source, AppSettings destination)
        {
            destination.PickHotkey           = source.PickHotkey;
            destination.SpotHotkey           = source.SpotHotkey;
            destination.CopyHotkey           = source.CopyHotkey;
            destination.AutoCopy             = source.AutoCopy;
            destination.AutoClearBeforeCopy  = source.AutoClearBeforeCopy;
            destination.ScreenshotFolder     = source.ScreenshotFolder;
            destination.AutoCleanScreenshots = source.AutoCleanScreenshots;
            destination.CleanAfterHours      = source.CleanAfterHours;
            destination.DeleteScreenshotsOnClear = source.DeleteScreenshotsOnClear;
            destination.StartWithWindows     = source.StartWithWindows;
            destination.HighlightColor       = source.HighlightColor;
            destination.HighlightOpacity     = source.HighlightOpacity;
        }

        // =====================================================================
        // Private — pick flow
        // =====================================================================

        /// <summary>
        /// Entry point for the pick flow.  Called from the tray menu and from the
        /// hot-key handler (future).
        ///
        /// The method is <c>async void</c> because it is a fire-and-forget event
        /// handler; all exceptions are caught internally so they do not crash the
        /// application.
        /// </summary>
        private async void OnPickElementClicked(object? sender, EventArgs e)
        {
            if (_pickInProgress)
            {
                Debug.WriteLine("[TrayApplication] Pick already in progress — ignoring.");
                return;
            }

            _pickInProgress = true;

            try
            {
                // ----------------------------------------------------------
                // Step 1: Enter pick mode — returns the clicked element or null
                // ----------------------------------------------------------
                ElementInfo? elementInfo = await _picker.PickAsync(_settings);

                if (elementInfo == null)
                {
                    // User cancelled (Escape or right-click).
                    Debug.WriteLine("[TrayApplication] Pick cancelled.");
                    return;
                }

                // ----------------------------------------------------------
                // Steps 2-4: Selector / parent / siblings.
                // Each is an unbounded UIA tree walk, so run it through a timeout
                // guard — on a slow or unresponsive target these must never wedge
                // the UI thread between the click and the query dialog.
                // ----------------------------------------------------------
                AutomationElement raw = elementInfo.RawElement;

                string selector = await AutomationInspector.RunWithTimeout(
                    () => SelectorBuilder.BuildSelector(raw),
                    fallback: string.Empty,
                    timeout: TimeSpan.FromSeconds(2),
                    label: "BuildSelector");

                ElementInfo? parentInfo = await AutomationInspector.RunWithTimeout(
                    () => SelectorBuilder.GetParentInfo(raw),
                    fallback: (ElementInfo?)null,
                    timeout: TimeSpan.FromSeconds(2),
                    label: "GetParentInfo");

                List<ElementInfo> siblings = await AutomationInspector.RunWithTimeout(
                    () => SelectorBuilder.GetSiblings(raw),
                    fallback: new List<ElementInfo>(),
                    timeout: TimeSpan.FromSeconds(2),
                    label: "GetSiblings");

                // ----------------------------------------------------------
                // Step 5: Detect process type
                // ----------------------------------------------------------
                ProcessType processType = ProcessDetector.Detect(elementInfo.ProcessId);

                // Best-effort: for Chromium/Electron/WebView2 targets, try to resolve
                // the backing React component (name chain + source file) via CDP.
                // Kicked off now (not awaited) so it runs in the background while the
                // screenshot is captured and the query dialog is open — by the time
                // the user finishes typing, the result is usually already in hand.
                // Silently yields null when no debug port is open, the page isn't a
                // React dev build, or anything else about the opportunistic path fails.
                using var cdpCts = new CancellationTokenSource(TimeSpan.FromMilliseconds(1500));
                Task<ComponentResolution?> componentTask = ReactComponentResolver.TryResolveAsync(
                    elementInfo.ProcessId, elementInfo.BoundingRectangle, processType,
                    _settings.CdpDebugPorts, cdpCts.Token);

                // ----------------------------------------------------------
                // Step 6: Capture screenshot
                // ----------------------------------------------------------
                CaptureResult shot = default;
                try
                {
                    shot = ScreenshotCapture.CaptureElement(
                        elementInfo.BoundingRectangle,
                        _settings.ScreenshotFolder,
                        _settings.HighlightColor);
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[TrayApplication] CaptureElement failed: {ex.Message}");
                }

                string screenshotPath = shot.Path ?? string.Empty;

                // ----------------------------------------------------------
                // Step 7: Build CapturedElement (without query yet)
                // ----------------------------------------------------------
                string parentDescription = BuildElementDescription(parentInfo);

                var siblingDescriptions = new List<string>();
                foreach (ElementInfo sib in siblings)
                    siblingDescriptions.Add(BuildElementDescription(sib));

                var captured = new CapturedElement
                {
                    ControlType         = elementInfo.ControlType,
                    Name                = elementInfo.Name,
                    AutomationId        = elementInfo.AutomationId,
                    ClassName           = elementInfo.ClassName,
                    Selector            = selector,
                    IsEnabled           = elementInfo.IsEnabled,
                    IsOffscreen         = elementInfo.IsOffscreen,
                    BoundingRectangle   = elementInfo.BoundingRectangle,
                    DpiScale            = ScreenshotCapture.GetDpiScaleForRect(elementInfo.BoundingRectangle),
                    ProcessName         = elementInfo.ProcessName,
                    ProcessType         = processType,
                    ScreenshotPath      = screenshotPath,
                    ScreenshotWidth     = shot.Width,
                    ScreenshotHeight    = shot.Height,
                    ParentDescription   = parentDescription,
                    SiblingDescriptions = siblingDescriptions,
                    CapturedAt          = DateTime.UtcNow,
                };

                // ----------------------------------------------------------
                // Step 8: Show QueryDialog to get user annotation
                //         Must run on the WinForms UI thread.
                // ----------------------------------------------------------
                string query = string.Empty;

                using var dialog = new QueryDialog(
                    elementInfo.ControlType,
                    elementInfo.Name,
                    elementInfo.AutomationId,
                    existingQuery: string.Empty);

                DialogResult result = dialog.ShowDialog();

                if (result != DialogResult.OK)
                {
                    // User clicked Skip or closed via X — discard the element.
                    // Clean up the screenshot since we won't be keeping it.
                    if (!string.IsNullOrEmpty(screenshotPath))
                    {
                        try { System.IO.File.Delete(screenshotPath); }
                        catch { /* best effort */ }
                    }
                    Debug.WriteLine("[TrayApplication] Query dialog skipped/closed — element discarded.");
                    return;
                }

                captured.Query = dialog.QueryText;

                // By now the query dialog has already absorbed most (often all) of
                // the CDP round trip; this await just picks up whatever finished.
                ComponentResolution? component = await componentTask;
                if (component != null)
                {
                    captured.ComponentChain  = component.ComponentChain;
                    captured.ComponentSource = component.SourceFile;
                }

                // ----------------------------------------------------------
                // Step 9: Add to session (fires SessionChanged → rebuilds menu)
                // ----------------------------------------------------------
                _session.Add(captured);

                Debug.WriteLine(
                    $"[TrayApplication] Added element [{captured.Index}] " +
                    $"{captured.ControlType} \"{captured.Name}\"");

                // Auto-copy to clipboard if enabled.
                if (_settings.AutoCopy)
                {
                    ClipboardExporter.ExportToClipboard(_session);
                    Debug.WriteLine("[TrayApplication] Auto-copied to clipboard.");

                    if (_settings.AutoClearBeforeCopy)
                    {
                        _session.Clear(deleteScreenshots: false);
                        Debug.WriteLine("[TrayApplication] Auto-cleared session after copy (screenshots retained).");
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[TrayApplication] Unhandled error in pick flow: {ex}");
                MessageBox.Show(
                    $"An error occurred while picking an element:\n\n{ex.Message}",
                    "UI Inspector — Error",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
            finally
            {
                _pickInProgress = false;
            }
        }

        /// <summary>
        /// Entry point for the spot-pick flow.  The user draws a rectangular
        /// region; we capture a screenshot of that region and attempt to detect
        /// the UI element at its centre.
        /// </summary>
        private async void OnPickSpotClicked(object? sender, EventArgs e)
        {
            if (_pickInProgress)
            {
                Debug.WriteLine("[TrayApplication] Pick already in progress — ignoring.");
                return;
            }

            _pickInProgress = true;

            try
            {
                // ----------------------------------------------------------
                // Step 1: Enter spot-pick mode — user draws a rectangle
                // ----------------------------------------------------------
                SpotResult? spotResult = await _spotPicker.PickAsync(_settings);

                if (spotResult == null)
                {
                    Debug.WriteLine("[TrayApplication] Spot pick cancelled.");
                    return;
                }

                ElementInfo? elementInfo = spotResult.DetectedElement;

                // ----------------------------------------------------------
                // Steps 2-4: Selector / parent / siblings
                //            (only possible when a UIA element was detected)
                // ----------------------------------------------------------
                string selector = string.Empty;
                ElementInfo? parentInfo = null;
                List<ElementInfo> siblings = new();

                if (elementInfo != null)
                {
                    // Same timeout guard as the element-pick flow — unbounded UIA
                    // tree walks must never stall the path to the query dialog.
                    AutomationElement raw = elementInfo.RawElement;

                    selector = await AutomationInspector.RunWithTimeout(
                        () => SelectorBuilder.BuildSelector(raw),
                        fallback: string.Empty,
                        timeout: TimeSpan.FromSeconds(2),
                        label: "Spot BuildSelector");

                    parentInfo = await AutomationInspector.RunWithTimeout(
                        () => SelectorBuilder.GetParentInfo(raw),
                        fallback: (ElementInfo?)null,
                        timeout: TimeSpan.FromSeconds(2),
                        label: "Spot GetParentInfo");

                    siblings = await AutomationInspector.RunWithTimeout(
                        () => SelectorBuilder.GetSiblings(raw),
                        fallback: new List<ElementInfo>(),
                        timeout: TimeSpan.FromSeconds(2),
                        label: "Spot GetSiblings");
                }

                // ----------------------------------------------------------
                // Step 5: Process type
                // ----------------------------------------------------------
                ProcessType processType = elementInfo != null
                    ? ProcessDetector.Detect(elementInfo.ProcessId)
                    : ProcessType.Unknown;

                // Best-effort CDP component resolution (see element-pick flow for
                // the full rationale) — kicked off now, consumed just before the
                // element is added to the session, once the query dialog has given
                // it time to finish in the background.
                using var cdpCts = new CancellationTokenSource(TimeSpan.FromMilliseconds(1500));
                Task<ComponentResolution?> componentTask = elementInfo != null
                    ? ReactComponentResolver.TryResolveAsync(
                        elementInfo.ProcessId, spotResult.DrawnBounds, processType,
                        _settings.CdpDebugPorts, cdpCts.Token)
                    : Task.FromResult<ComponentResolution?>(null);

                // ----------------------------------------------------------
                // Step 6: Capture screenshot of the drawn region
                // ----------------------------------------------------------
                CaptureResult shot = default;
                try
                {
                    shot = spotResult.FrozenBitmap != null
                        ? ScreenshotCapture.CropAndSave(
                            spotResult.FrozenBitmap,
                            spotResult.DrawnBounds,
                            _settings.ScreenshotFolder,
                            _settings.HighlightColor)
                        : ScreenshotCapture.CaptureElement(
                            spotResult.DrawnBounds,
                            _settings.ScreenshotFolder,
                            _settings.HighlightColor);
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[TrayApplication] Spot CaptureElement failed: {ex.Message}");
                }
                finally
                {
                    spotResult.FrozenBitmap?.Dispose();
                }

                string screenshotPath = shot.Path ?? string.Empty;

                // ----------------------------------------------------------
                // Step 7: Build CapturedElement
                // ----------------------------------------------------------
                string parentDescription = BuildElementDescription(parentInfo);
                var siblingDescriptions  = new List<string>();
                foreach (ElementInfo sib in siblings)
                    siblingDescriptions.Add(BuildElementDescription(sib));

                var captured = new CapturedElement
                {
                    ControlType         = elementInfo?.ControlType  ?? "Region",
                    Name                = elementInfo?.Name         ?? string.Empty,
                    AutomationId        = elementInfo?.AutomationId ?? string.Empty,
                    ClassName           = elementInfo?.ClassName    ?? string.Empty,
                    Selector            = selector,
                    IsEnabled           = elementInfo?.IsEnabled    ?? false,
                    IsOffscreen         = elementInfo?.IsOffscreen  ?? false,
                    BoundingRectangle   = spotResult.DrawnBounds,
                    DpiScale            = ScreenshotCapture.GetDpiScaleForRect(spotResult.DrawnBounds),
                    ProcessName         = elementInfo?.ProcessName  ?? string.Empty,
                    ProcessType         = processType,
                    ScreenshotPath      = screenshotPath,
                    ScreenshotWidth     = shot.Width,
                    ScreenshotHeight    = shot.Height,
                    ParentDescription   = parentDescription,
                    SiblingDescriptions = siblingDescriptions,
                    CapturedAt          = DateTime.UtcNow,
                };

                // ----------------------------------------------------------
                // Step 8: Query dialog
                // ----------------------------------------------------------
                using var dialog = new QueryDialog(
                    captured.ControlType,
                    captured.Name,
                    captured.AutomationId,
                    existingQuery: string.Empty);

                if (dialog.ShowDialog() != DialogResult.OK)
                {
                    if (!string.IsNullOrEmpty(screenshotPath))
                    {
                        try { System.IO.File.Delete(screenshotPath); }
                        catch { /* best effort */ }
                    }
                    Debug.WriteLine("[TrayApplication] Spot query dialog skipped — element discarded.");
                    return;
                }

                captured.Query = dialog.QueryText;

                ComponentResolution? component = await componentTask;
                if (component != null)
                {
                    captured.ComponentChain  = component.ComponentChain;
                    captured.ComponentSource = component.SourceFile;
                }

                // ----------------------------------------------------------
                // Step 9: Add to session
                // ----------------------------------------------------------
                _session.Add(captured);

                Debug.WriteLine(
                    $"[TrayApplication] Added spot [{captured.Index}] " +
                    $"{captured.ControlType} \"{captured.Name}\"");

                if (_settings.AutoCopy)
                {
                    ClipboardExporter.ExportToClipboard(_session);
                    Debug.WriteLine("[TrayApplication] Auto-copied to clipboard.");

                    if (_settings.AutoClearBeforeCopy)
                    {
                        _session.Clear(deleteScreenshots: false);
                        Debug.WriteLine("[TrayApplication] Auto-cleared session after copy (screenshots retained).");
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[TrayApplication] Unhandled error in spot pick flow: {ex}");
                MessageBox.Show(
                    $"An error occurred while picking a spot:\n\n{ex.Message}",
                    "UI Inspector — Error",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
            finally
            {
                _pickInProgress = false;
            }
        }

        // =====================================================================
        // Private — element submenu callbacks
        // =====================================================================

        private void OnCopySingleClicked(int index)
        {
            CapturedElement? element = FindElement(index);
            if (element == null) return;

            ClipboardExporter.ExportSingleToClipboard(element);
        }

        private void OnEditQueryClicked(int index)
        {
            CapturedElement? element = FindElement(index);
            if (element == null) return;

            if (PromptForQuery(element, out string newQuery))
            {
                _session.UpdateQuery(index, newQuery);

                if (_settings.AutoCopy)
                {
                    ClipboardExporter.ExportToClipboard(_session);
                    Debug.WriteLine("[TrayApplication] Auto-copied to clipboard after query edit.");
                }
            }
        }

        private void OnViewShotClicked(int index) => OpenScreenshot(FindElement(index));

        private void OnRemoveClicked(int index)
        {
            _session.Remove(index, deleteScreenshot: _settings.DeleteScreenshotsOnClear);
        }

        /// <summary>
        /// Promotes a captured element into the persisted favorites list, so that it
        /// survives "Clear All" and the auto-clear-before-copy setting.
        /// </summary>
        private void OnFavoriteClicked(int index)
        {
            CapturedElement? element = FindElement(index);
            if (element == null) return;

            // Give the favorite its own copy of the screenshot first: the session's
            // copy sits in the folder that startup cleanup prunes by age, which would
            // eventually leave the favorite pointing at a deleted file.
            string originalPath = element.ScreenshotPath;
            string favoritePath = ScreenshotCapture.CopyToFavorites(
                originalPath, _settings.ScreenshotFolder);

            // When the copy failed, CopyToFavorites hands back the original path — the
            // favorite then shares that file, so it must not be deleted underneath it.
            bool ownsCopy = !string.Equals(favoritePath, originalPath, StringComparison.OrdinalIgnoreCase);

            // Remove from the session before handing over: FavoritesStore.Add reassigns
            // Index from the favorites counter, after which the session could no longer
            // find this element by its old index.
            _session.Remove(index, deleteScreenshot: ownsCopy);

            element.ScreenshotPath = favoritePath;
            _favorites.Add(element);

            Debug.WriteLine(
                $"[TrayApplication] Favorited [{element.Index}] " +
                $"{element.ControlType} \"{element.Name}\"");
        }

        // =====================================================================
        // Private — favorites submenu callbacks
        // =====================================================================

        private void OnCopyFavoriteClicked(int index)
        {
            CapturedElement? element = _favorites.Find(index);
            if (element == null) return;

            ClipboardExporter.ExportSingleToClipboard(element);
        }

        private void OnEditFavoriteQueryClicked(int index)
        {
            CapturedElement? element = _favorites.Find(index);
            if (element == null) return;

            if (PromptForQuery(element, out string newQuery))
                _favorites.UpdateQuery(index, newQuery);

            // No auto-copy here: editing a bookmark is not the same gesture as
            // capturing something, so it should not overwrite the clipboard.
        }

        private void OnViewFavoriteShotClicked(int index) => OpenScreenshot(_favorites.Find(index));

        private void OnRemoveFavoriteClicked(int index)
        {
            _favorites.Remove(index);
        }

        private void OnCopyAllFavoritesClicked(object? sender, EventArgs e)
        {
            if (_favorites.Count == 0)
                return;

            ClipboardExporter.ExportElementsToClipboard(_favorites.Favorites);
        }

        /// <summary>
        /// Clears the favorites list. Deliberately unconfirmed, matching "Clear All" —
        /// the menu is a fast tool and a prompt on every clear is friction the user
        /// does not want.
        /// </summary>
        private void OnClearAllFavoritesClicked(object? sender, EventArgs e)
        {
            _favorites.Clear();
        }

        // =====================================================================
        // Private — search
        // =====================================================================

        /// <summary>
        /// Opens the launcher-style search window over the session and the favorites.
        ///
        /// The window itself only decides; the clipboard and shell work stay here
        /// alongside every other copy/open path in the app.
        /// </summary>
        private void OnSearchClicked(object? sender, EventArgs e)
        {
            if (_session.Count == 0 && _favorites.Count == 0)
                return;

            using var window = new SearchWindow(_session, _favorites, _settings.HighlightColor);

            if (window.ShowDialog() != DialogResult.OK || window.ChosenElement == null)
                return;

            switch (window.ChosenAction)
            {
                case SearchAction.Copy:
                    ClipboardExporter.ExportSingleToClipboard(window.ChosenElement);
                    _notifyIcon.ShowBalloonTip(
                        1500,
                        "UI Inspector",
                        $"Copied {window.ChosenElement.ControlType} \"{window.ChosenElement.Name}\" to clipboard.",
                        ToolTipIcon.Info);
                    break;

                case SearchAction.ViewScreenshot:
                    OpenScreenshot(window.ChosenElement);
                    break;
            }
        }

        // =====================================================================
        // Private — session-level callbacks
        // =====================================================================

        private void OnClearAllClicked(object? sender, EventArgs e)
        {
            _session.Clear(deleteScreenshots: _settings.DeleteScreenshotsOnClear);
        }

        private void OnCopyAllClicked(object? sender, EventArgs e)
        {
            if (_session.Count == 0)
            {
                _notifyIcon.ShowBalloonTip(
                    2000,
                    "UI Inspector",
                    "Nothing to copy — pick some elements first.",
                    ToolTipIcon.Info);
                return;
            }

            ClipboardExporter.ExportToClipboard(_session);
        }

        // =====================================================================
        // Private — global hotkey handler
        // =====================================================================

        /// <summary>
        /// Dispatches global hotkey activations to the appropriate actions.
        /// ID 1 = PickHotkey → pick element flow.
        /// ID 2 = CopyHotkey → copy all to clipboard.
        /// </summary>
        private void OnHotkeyPressed(int id)
        {
            switch (id)
            {
                case 1:
                    OnPickElementClicked(null, EventArgs.Empty);
                    break;
                case 2:
                    OnCopyAllClicked(null, EventArgs.Empty);
                    break;
                case 3:
                    OnPickSpotClicked(null, EventArgs.Empty);
                    break;
                default:
                    Debug.WriteLine($"[TrayApplication] Unknown hotkey id={id}");
                    break;
            }
        }

        // =====================================================================
        // Private — session event handler
        // =====================================================================

        private void OnSessionChanged()
        {
            // Called from within session and favorites mutations alike; all we need
            // to do is update the count and let UpdateElementCount rebuild the menu.
            //
            // The count deliberately tracks the session only. The tray badge answers
            // "how much is waiting to be copied", and favorites — a standing library
            // rather than a pending capture — would make it permanently non-zero.
            UpdateElementCount(_session.Count);
        }

        // =====================================================================
        // Private — helpers
        // =====================================================================

        private CapturedElement? FindElement(int index)
        {
            foreach (CapturedElement e in _session.Elements)
                if (e.Index == index) return e;
            return null;
        }

        /// <summary>
        /// Shows the query dialog pre-filled with the element's current annotation.
        /// Returns <c>true</c> (with the new text in <paramref name="newQuery"/>) when
        /// the user confirmed; <c>false</c> when they cancelled.
        /// Shared by the captured-element and favorite edit paths — the dialog is
        /// identical, only where the result gets stored differs.
        /// </summary>
        private static bool PromptForQuery(CapturedElement element, out string newQuery)
        {
            using var dialog = new QueryDialog(
                element.ControlType,
                element.Name,
                element.AutomationId,
                existingQuery: element.Query,
                isEdit: true);

            if (dialog.ShowDialog() == DialogResult.OK)
            {
                newQuery = dialog.QueryText;
                return true;
            }

            newQuery = element.Query;
            return false;
        }

        /// <summary>
        /// Opens an element's screenshot in the user's default image viewer.
        /// Shared by the captured-element and favorite view paths.
        /// </summary>
        private static void OpenScreenshot(CapturedElement? element)
        {
            if (element == null || string.IsNullOrWhiteSpace(element.ScreenshotPath))
                return;

            // Only open files with a .png extension to prevent shell-execute abuse.
            if (!element.ScreenshotPath.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                return;

            try
            {
                Process.Start(new ProcessStartInfo(element.ScreenshotPath)
                {
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[TrayApplication] Could not open screenshot: {ex.Message}");
                MessageBox.Show(
                    $"Could not open screenshot:\n{element.ScreenshotPath}\n\n{ex.Message}",
                    "UI Inspector",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }
        }

        /// <summary>
        /// Builds a one-line description string from an <see cref="ElementInfo"/>
        /// suitable for use as a sibling/parent description in the session.
        /// </summary>
        private static string BuildElementDescription(ElementInfo? info)
        {
            if (info == null)
                return string.Empty;

            string name = string.IsNullOrWhiteSpace(info.Name)
                ? "(unnamed)"
                : info.Name;

            return string.IsNullOrWhiteSpace(info.AutomationId)
                ? $"{info.ControlType} \"{Truncate(name, 40)}\""
                : $"{info.ControlType} \"{Truncate(name, 40)}\" [{info.AutomationId}]";
        }

        private static string Truncate(string s, int maxLen) =>
            s.Length <= maxLen ? s : s[..maxLen] + "...";

        private void RunScreenshotCleanup()
        {
            try
            {
                ScreenshotCapture.CleanupOldScreenshots(
                    _settings.ScreenshotFolder,
                    _settings.CleanAfterHours,
                    _session.Elements.Select(e => e.ScreenshotPath));
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[TrayApplication] Screenshot cleanup failed: {ex.Message}");
            }
        }

        /// <summary>
        /// Updates the tray icon tooltip to reflect the current element count.
        /// Windows truncates NotifyIcon.Text at 63 characters, so keep it short.
        /// </summary>
        private void RefreshTooltip()
        {
            _notifyIcon.Text = _capturedElementCount > 0
                ? $"UI Inspector — {_capturedElementCount} element{(_capturedElementCount == 1 ? "" : "s")} captured"
                : "UI Inspector — click to pick elements";

            // Clamp to 63 chars (WinForms throws ArgumentException otherwise).
            if (_notifyIcon.Text.Length > 63)
                _notifyIcon.Text = _notifyIcon.Text[..63];
        }

        /// <summary>
        /// Disposes the existing <see cref="ContextMenuStrip"/> if one is attached,
        /// to avoid a resource leak each time the menu is rebuilt.
        /// </summary>
        private void DisposeCurrentMenu()
        {
            var old = _notifyIcon.ContextMenuStrip;
            _notifyIcon.ContextMenuStrip = null;
            old?.Dispose();
        }

        // =====================================================================
        // Event handlers
        // =====================================================================

        /// <summary>
        /// Shows the context menu when the user left-clicks the tray icon.
        /// </summary>
        private void OnTrayIconMouseClick(object? sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                try
                {
                    var method = typeof(NotifyIcon).GetMethod(
                        "ShowContextMenu",
                        System.Reflection.BindingFlags.Instance |
                        System.Reflection.BindingFlags.NonPublic);

                    method?.Invoke(_notifyIcon, null);
                }
                catch
                {
                    _notifyIcon.ContextMenuStrip?.Show(Cursor.Position);
                }
            }
        }

        // =====================================================================
        // Disposal
        // =====================================================================

        /// <summary>
        /// Hides and disposes the tray icon and all associated resources.
        /// Called automatically by <see cref="ApplicationContext"/> on exit.
        /// </summary>
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _session.SessionChanged     -= OnSessionChanged;
                _favorites.FavoritesChanged -= OnSessionChanged;

                _hotkeyManager.HotkeyPressed -= OnHotkeyPressed;
                _hotkeyManager.UnregisterAll();
                _hotkeyManager.Dispose();

                DisposeCurrentMenu();

                _notifyIcon.Visible = false;
                _notifyIcon.Dispose();

                _picker.Dispose();

                _baseIcon.Dispose();
                _badgeIcon?.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
