using System;
using System.Drawing;
using System.Windows.Forms;
using UIInspector.Session;

namespace UIInspector.Tray
{
    /// <summary>
    /// Responsible for constructing the <see cref="ContextMenuStrip"/> that appears
    /// when the user right-clicks (or left-clicks) the system tray icon.
    ///
    /// Captured elements are listed as top-level items, each with a submenu of:
    ///   - A grayed-out query preview
    ///   - Copy / Edit Query / View Screenshot
    ///   - Favorite  (moves the entry into the Favorites section)
    ///   - Remove
    ///
    /// Favorited entries leave the captured list and appear under a "Favorites"
    /// submenu instead, which carries its own Copy All / Clear All pair. Because the
    /// two lists are disjoint, the top-level "Copy All" and "Clear All" act on the
    /// captured elements only and cannot touch a favorite.
    /// </summary>
    internal static class TrayMenuBuilder
    {
        // Maximum characters to show for an element name in the menu.
        private const int MaxNameLength = 30;

        // Prefix marking an entry in the Favorites section.
        private const string FavoriteMarker = "★ ";   // ★

        // =====================================================================
        // Public factory
        // =====================================================================

        /// <summary>
        /// Builds and returns a new <see cref="ContextMenuStrip"/>.
        /// </summary>
        /// <param name="session">
        /// The current inspection session. When non-null and non-empty, each captured
        /// element is listed with a management submenu.
        /// </param>
        /// <param name="favorites">
        /// The persisted favorites. The Favorites submenu is omitted entirely when this
        /// is null or empty, keeping the menu clean for users who never favorite anything.
        /// </param>
        /// <param name="callbacks">Actions to invoke for each menu command.</param>
        public static ContextMenuStrip Build(
            InspectionSession? session,
            FavoritesStore?    favorites,
            TrayMenuCallbacks  callbacks)
        {
            int  elementCount = session?.Count ?? 0;
            bool hasElements  = elementCount > 0;

            int  favoriteCount = favorites?.Count ?? 0;
            bool hasFavorites  = favoriteCount > 0;

            var menu = new ContextMenuStrip
            {
                RenderMode = ToolStripRenderMode.System,
            };

            // -----------------------------------------------------------------
            // "Pick Element    Ctrl+Shift+I"
            // -----------------------------------------------------------------
            Font? baseFont = SystemFonts.MenuFont ?? SystemFonts.DefaultFont;
            var pickItem = new ToolStripMenuItem("Pick Element")
            {
                ShortcutKeyDisplayString = "Ctrl+Shift+I",
                ShowShortcutKeys         = true,
                Enabled                  = true,
                Font                     = new Font(baseFont, FontStyle.Bold),
            };

            if (callbacks.PickElement is not null)
                pickItem.Click += callbacks.PickElement;

            menu.Items.Add(pickItem);

            // -----------------------------------------------------------------
            // "Pick Spot    Ctrl+Shift+S"
            // -----------------------------------------------------------------
            var pickSpotItem = new ToolStripMenuItem("Pick Spot")
            {
                ShortcutKeyDisplayString = "Ctrl+Shift+S",
                ShowShortcutKeys         = true,
                Enabled                  = true,
                Font                     = new Font(baseFont, FontStyle.Bold),
            };

            if (callbacks.PickSpot is not null)
                pickSpotItem.Click += callbacks.PickSpot;

            menu.Items.Add(pickSpotItem);

            // -----------------------------------------------------------------
            // "Search..."
            //
            // Searches captured elements and favorites together, so it stays
            // useful even when the session itself is empty.
            // -----------------------------------------------------------------
            bool hasAnything = hasElements || hasFavorites;

            var searchItem = new ToolStripMenuItem("Search...")
            {
                Enabled = hasAnything,
            };

            if (hasAnything && callbacks.Search is not null)
                searchItem.Click += callbacks.Search;

            menu.Items.Add(searchItem);

            // -----------------------------------------------------------------
            // Separator
            // -----------------------------------------------------------------
            menu.Items.Add(new ToolStripSeparator());

            // -----------------------------------------------------------------
            // Captured elements section
            // -----------------------------------------------------------------
            if (!hasElements)
            {
                var noItemsLabel = new ToolStripMenuItem("No elements captured")
                {
                    Enabled   = false,
                    ForeColor = SystemColors.GrayText,
                };
                menu.Items.Add(noItemsLabel);
            }
            else
            {
                // List every captured element with a management submenu.
                foreach (CapturedElement element in session!.Elements)
                    menu.Items.Add(BuildElementMenuItem(element, isFavorite: false, callbacks, menu));
            }

            // -----------------------------------------------------------------
            // Favorites section (hidden entirely while empty)
            // -----------------------------------------------------------------
            if (hasFavorites)
            {
                menu.Items.Add(new ToolStripSeparator());
                menu.Items.Add(BuildFavoritesMenuItem(favorites!, callbacks, menu));
            }

            // -----------------------------------------------------------------
            // Separator
            // -----------------------------------------------------------------
            menu.Items.Add(new ToolStripSeparator());

            // -----------------------------------------------------------------
            // "Copy All (n)    Ctrl+Shift+C"
            //
            // Counts captured elements only — favorites have their own Copy All.
            // -----------------------------------------------------------------
            var copyAllItem = new ToolStripMenuItem($"Copy All ({elementCount})")
            {
                ShortcutKeyDisplayString = "Ctrl+Shift+C",
                ShowShortcutKeys         = true,
                Enabled                  = hasElements,
            };

            if (hasElements && callbacks.CopyAll is not null)
                copyAllItem.Click += callbacks.CopyAll;

            menu.Items.Add(copyAllItem);

            // -----------------------------------------------------------------
            // "Clear All"
            // -----------------------------------------------------------------
            var clearAllItem = new ToolStripMenuItem("Clear All")
            {
                Enabled   = hasElements,
                ForeColor = hasElements ? Color.FromArgb(200, 0, 0) : SystemColors.GrayText,
            };

            if (hasElements && callbacks.ClearAll is not null)
                clearAllItem.Click += callbacks.ClearAll;

            menu.Items.Add(clearAllItem);

            // -----------------------------------------------------------------
            // Separator
            // -----------------------------------------------------------------
            menu.Items.Add(new ToolStripSeparator());

            // -----------------------------------------------------------------
            // "Settings"
            // -----------------------------------------------------------------
            var settingsItem = new ToolStripMenuItem("Settings");

            if (callbacks.Settings is not null)
                settingsItem.Click += callbacks.Settings;
            else
                settingsItem.Enabled = false;

            menu.Items.Add(settingsItem);

            // -----------------------------------------------------------------
            // "Exit"
            // -----------------------------------------------------------------
            var exitItem = new ToolStripMenuItem("Exit");
            exitItem.Click += OnExitClicked;
            menu.Items.Add(exitItem);

            return menu;
        }

        // =====================================================================
        // Favorites submenu builder
        // =====================================================================

        /// <summary>
        /// Builds the "Favorites (n)" top-level item: its own Copy All / Clear All
        /// pair, a separator, then one entry per favorite.
        /// </summary>
        private static ToolStripMenuItem BuildFavoritesMenuItem(
            FavoritesStore    favorites,
            TrayMenuCallbacks callbacks,
            ContextMenuStrip  menu)
        {
            var topItem = new ToolStripMenuItem($"Favorites ({favorites.Count})");

            // ------------------------------------------------------------------
            // "Copy All Favorites (n)"
            // ------------------------------------------------------------------
            var copyAllItem = new ToolStripMenuItem($"Copy All Favorites ({favorites.Count})");

            if (callbacks.CopyAllFavorites is not null)
                copyAllItem.Click += callbacks.CopyAllFavorites;

            topItem.DropDownItems.Add(copyAllItem);

            // ------------------------------------------------------------------
            // "Clear All Favorites"
            // ------------------------------------------------------------------
            var clearAllItem = new ToolStripMenuItem("Clear All Favorites")
            {
                ForeColor = Color.FromArgb(200, 0, 0),
            };

            if (callbacks.ClearAllFavorites is not null)
                clearAllItem.Click += callbacks.ClearAllFavorites;

            topItem.DropDownItems.Add(clearAllItem);

            topItem.DropDownItems.Add(new ToolStripSeparator());

            // ------------------------------------------------------------------
            // The favorites themselves
            // ------------------------------------------------------------------
            foreach (CapturedElement element in favorites.Favorites)
                topItem.DropDownItems.Add(BuildElementMenuItem(element, isFavorite: true, callbacks, menu));

            return topItem;
        }

        // =====================================================================
        // Element submenu builder
        // =====================================================================

        /// <summary>
        /// Builds a <see cref="ToolStripMenuItem"/> for a single element, with a
        /// drop-down submenu for management actions. Clicking the entry itself opens
        /// its screenshot and the edit dialog together.
        ///
        /// Shared by both lists. <paramref name="isFavorite"/> selects the favorites
        /// callbacks (which key off the separate favorites index space), drops the
        /// "Favorite" command, and relabels "Remove".
        /// </summary>
        private static ToolStripMenuItem BuildElementMenuItem(
            CapturedElement   element,
            bool              isFavorite,
            TrayMenuCallbacks callbacks,
            ContextMenuStrip  menu)
        {
            // Top-level text: "[1] Button "Submit Order"", starred for favorites.
            string displayName = TruncateName(element.Name);
            string marker      = isFavorite ? FavoriteMarker : string.Empty;
            string itemText    = $"{marker}[{element.Index}] {element.ControlType} \"{displayName}\"";

            var topItem = new ToolStripMenuItem(itemText);

            // ------------------------------------------------------------------
            // Query preview line (grayed, non-clickable)
            // ------------------------------------------------------------------
            if (!string.IsNullOrWhiteSpace(element.Query))
            {
                string preview  = TruncateQuery(element.Query);
                var    queryPreview = new ToolStripMenuItem(preview)
                {
                    Enabled   = false,
                    ForeColor = SystemColors.GrayText,
                };
                topItem.DropDownItems.Add(queryPreview);
                topItem.DropDownItems.Add(new ToolStripSeparator());
            }

            // Capture for closures, and pick the callback set for this list.
            int capturedIndex = element.Index;

            Action<int>? onCopy   = isFavorite ? callbacks.CopyFavorite           : callbacks.CopyElement;
            Action<int>? onEdit   = isFavorite ? callbacks.EditFavoriteQuery      : callbacks.EditQuery;
            Action<int>? onView   = isFavorite ? callbacks.ViewFavoriteScreenshot : callbacks.ViewScreenshot;
            Action<int>? onRemove = isFavorite ? callbacks.RemoveFavorite         : callbacks.Remove;

            // ------------------------------------------------------------------
            // "Copy"
            // ------------------------------------------------------------------
            var copyItem = new ToolStripMenuItem("Copy");
            copyItem.Click += (_, _) => onCopy?.Invoke(capturedIndex);
            topItem.DropDownItems.Add(copyItem);

            // ------------------------------------------------------------------
            // "Edit Query"
            // ------------------------------------------------------------------
            var editItem = new ToolStripMenuItem("Edit Query");
            editItem.Click += (_, _) => onEdit?.Invoke(capturedIndex);
            topItem.DropDownItems.Add(editItem);

            // ------------------------------------------------------------------
            // "View Screenshot"
            // ------------------------------------------------------------------
            bool hasShot = !string.IsNullOrWhiteSpace(element.ScreenshotPath);
            var  viewItem = new ToolStripMenuItem("View Screenshot")
            {
                Enabled = hasShot,
            };
            if (hasShot)
                viewItem.Click += (_, _) => onView?.Invoke(capturedIndex);
            topItem.DropDownItems.Add(viewItem);

            // Clicking the entry itself: screenshot plus edit dialog.
            topItem.Click += (_, _) =>
            {
                // WinForms keeps the menu open when the clicked item has a submenu.
                menu.Close();

                if (hasShot)
                    onView?.Invoke(capturedIndex);
                onEdit?.Invoke(capturedIndex);
            };

            // ------------------------------------------------------------------
            // "★ Favorite" — captured elements only; an entry already in the
            // favorites list has nowhere to be promoted to.
            // ------------------------------------------------------------------
            if (!isFavorite)
            {
                var favoriteItem = new ToolStripMenuItem($"{FavoriteMarker}Favorite");
                favoriteItem.Click += (_, _) => callbacks.Favorite?.Invoke(capturedIndex);
                topItem.DropDownItems.Add(favoriteItem);
            }

            topItem.DropDownItems.Add(new ToolStripSeparator());

            // ------------------------------------------------------------------
            // "Remove"
            // ------------------------------------------------------------------
            var removeItem = new ToolStripMenuItem(
                isFavorite ? "Remove from Favorites" : "Remove");
            removeItem.Click += (_, _) => onRemove?.Invoke(capturedIndex);
            topItem.DropDownItems.Add(removeItem);

            return topItem;
        }

        // =====================================================================
        // Event handlers
        // =====================================================================

        private static void OnExitClicked(object? sender, EventArgs e)
        {
            Application.Exit();
        }

        // =====================================================================
        // Helpers
        // =====================================================================

        private static string TruncateName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "(unnamed)";

            // Collapse any whitespace (newlines, tabs, etc.) into single spaces
            // so the menu item never wraps to multiple lines.
            string singleLine = System.Text.RegularExpressions.Regex.Replace(name.Trim(), @"\s+", " ");

            return singleLine.Length > MaxNameLength ? singleLine[..MaxNameLength] + "..." : singleLine;
        }

        /// <summary>
        /// Returns the first line of <paramref name="query"/>, truncated so it
        /// fits on a single menu item without wrapping.
        /// </summary>
        private static string TruncateQuery(string query)
        {
            const int MaxQueryPreview = 45;

            // Use only the first non-empty line.
            string first = query.Split('\n')[0].Trim();

            return first.Length > MaxQueryPreview
                ? first[..MaxQueryPreview] + "..."
                : first;
        }
    }
}
