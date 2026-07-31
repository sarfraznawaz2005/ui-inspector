using System;
using System.Windows.Forms;

namespace UIInspector.Tray
{
    /// <summary>
    /// The set of actions <see cref="TrayMenuBuilder"/> wires into the tray menu.
    ///
    /// Collected into an object rather than passed as a long parameter list: with
    /// both the captured-element and favorites sections offering per-entry commands,
    /// there are sixteen of these, and positional (or even named) arguments stop
    /// being readable well before that.
    ///
    /// Every callback is optional. A null entry leaves the corresponding menu item
    /// inert rather than throwing.
    /// </summary>
    internal sealed class TrayMenuCallbacks
    {
        // =====================================================================
        // Top-level commands
        // =====================================================================

        public EventHandler? PickElement { get; init; }
        public EventHandler? PickSpot    { get; init; }
        public EventHandler? Search      { get; init; }
        public EventHandler? CopyAll     { get; init; }
        public EventHandler? ClearAll    { get; init; }
        public EventHandler? Settings    { get; init; }

        // =====================================================================
        // Captured-element submenu — each receives the element's session Index
        // =====================================================================

        public Action<int>? CopyElement    { get; init; }
        public Action<int>? EditQuery      { get; init; }
        public Action<int>? ViewScreenshot { get; init; }

        /// <summary>Promotes a captured element into the favorites list.</summary>
        public Action<int>? Favorite { get; init; }

        public Action<int>? Remove { get; init; }

        // =====================================================================
        // Favorites section
        // =====================================================================

        public EventHandler? CopyAllFavorites  { get; init; }
        public EventHandler? ClearAllFavorites { get; init; }

        // Each receives the favorite's index, which lives in its own numbering
        // space — see FavoritesStore — so these are deliberately distinct from
        // the captured-element callbacks above rather than sharing them.
        public Action<int>? CopyFavorite           { get; init; }
        public Action<int>? EditFavoriteQuery      { get; init; }
        public Action<int>? ViewFavoriteScreenshot { get; init; }
        public Action<int>? RemoveFavorite         { get; init; }
    }
}
