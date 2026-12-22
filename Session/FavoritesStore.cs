using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using UIInspector.Inspection;

namespace UIInspector.Session
{
    /// <summary>
    /// Holds the user's favorited <see cref="CapturedElement"/> objects and persists
    /// them to <c>%APPDATA%\UIInspector\favorites.json</c>.
    ///
    /// Favorites are deliberately kept outside <see cref="InspectionSession"/>: the
    /// session is the working "what I just picked" list that Clear All (and the
    /// auto-clear-before-copy setting) wipes, whereas a favorite is a long-lived
    /// bookmark that survives both of those. Because the
    /// two lists are disjoint, "Clear All must not delete favorites" needs no special
    /// casing anywhere — a favorited element simply is not in the session any more.
    ///
    /// Every mutating operation writes the file and fires <see cref="FavoritesChanged"/>.
    /// </summary>
    public sealed class FavoritesStore
    {
        // =====================================================================
        // Events
        // =====================================================================

        /// <summary>Raised after any mutation (add, remove, update, clear).</summary>
        public event Action? FavoritesChanged;

        // =====================================================================
        // Paths and serializer configuration
        // =====================================================================

        private static readonly string StoreDirectory =
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "UIInspector");

        private static readonly string StoreFilePath =
            Path.Combine(StoreDirectory, "favorites.json");

        // Shared with InspectionSession, which persists the same element type.
        internal static readonly JsonSerializerOptions SerializerOptions = new()
        {
            WriteIndented = true,
            // Be lenient when reading so a file written by a future version does
            // not cost the user their favorites.
            PropertyNameCaseInsensitive = true,
            Converters =
            {
                new RectJsonConverter(),
                // Persist ProcessType by name — a numeric ordinal would silently
                // re-point at a different member if the enum is ever reordered.
                new JsonStringEnumConverter(),
            },
        };

        // =====================================================================
        // Private state
        // =====================================================================

        private readonly List<CapturedElement> _favorites = new();

        /// <summary>
        /// Index assigned to the next favorite added. Favorites carry their own
        /// counter rather than inheriting the session index they were promoted
        /// from, so that a restored favorite can never collide with a freshly
        /// picked element. Persisted alongside the list, so it keeps climbing
        /// across restarts and an index is never reused.
        /// </summary>
        private int _nextIndex = 1;

        // =====================================================================
        // Read-only access
        // =====================================================================

        public IReadOnlyList<CapturedElement> Favorites => _favorites.AsReadOnly();
        public int Count => _favorites.Count;

        // =====================================================================
        // Loading
        // =====================================================================

        /// <summary>
        /// Reads the favorites file from disk. Returns an empty store when the file
        /// is missing, unreadable, or corrupt — a bad file must never stop the
        /// application from starting.
        /// </summary>
        public static FavoritesStore Load()
        {
            var store = new FavoritesStore();

            if (!File.Exists(StoreFilePath))
            {
                Debug.WriteLine($"[FavoritesStore] No favorites file at {StoreFilePath}. Starting empty.");
                return store;
            }

            try
            {
                string json = File.ReadAllText(StoreFilePath);
                FavoritesFile? file = JsonSerializer.Deserialize<FavoritesFile>(json, SerializerOptions);

                if (file?.Favorites is not null)
                {
                    store._favorites.AddRange(file.Favorites);

                    // Trust the persisted counter, but never let it sit below an
                    // index already in use (a hand-edited file would otherwise
                    // hand out duplicates).
                    store._nextIndex = Math.Max(file.NextIndex, 1);
                    foreach (CapturedElement element in store._favorites)
                        store._nextIndex = Math.Max(store._nextIndex, element.Index + 1);
                }

                Debug.WriteLine($"[FavoritesStore] Loaded {store._favorites.Count} favorite(s).");
            }
            catch (Exception ex)
            {
                // Corrupt JSON, permission error, partially written file — log and
                // carry on with an empty list rather than crashing at startup.
                Debug.WriteLine($"[FavoritesStore] Could not read favorites, starting empty: {ex.Message}");
                store._favorites.Clear();
                store._nextIndex = 1;
            }

            return store;
        }

        // =====================================================================
        // Mutating operations
        // =====================================================================

        /// <summary>
        /// Adds <paramref name="element"/> to the favorites, assigning it the next
        /// available favorite index.
        ///
        /// The caller is responsible for having already relocated the element's
        /// screenshot out of the auto-cleaned capture folder
        /// (see <see cref="ScreenshotCapture.CopyToFavorites"/>) and for removing it
        /// from the session — note that this method overwrites
        /// <see cref="CapturedElement.Index"/>, so remove it from the session first.
        /// </summary>
        public void Add(CapturedElement element)
        {
            element.Index = _nextIndex++;
            _favorites.Add(element);

            Save();
            FavoritesChanged?.Invoke();
        }

        /// <summary>
        /// Removes the favorite whose <see cref="CapturedElement.Index"/> equals
        /// <paramref name="index"/>, deleting its screenshot copy from disk.
        /// A no-op (but still fires the event) when no such favorite exists.
        /// </summary>
        public void Remove(int index)
        {
            int listIndex = _favorites.FindIndex(e => e.Index == index);
            if (listIndex >= 0)
            {
                ScreenshotCapture.TryDelete(_favorites[listIndex].ScreenshotPath);
                _favorites.RemoveAt(listIndex);
                Save();
            }
            else
            {
                Debug.WriteLine($"[FavoritesStore] Remove: no favorite with index {index}.");
            }

            FavoritesChanged?.Invoke();
        }

        /// <summary>
        /// Updates the <see cref="CapturedElement.Query"/> text for the favorite
        /// identified by <paramref name="index"/>.
        /// A no-op (but still fires the event) when no such favorite exists.
        /// </summary>
        public void UpdateQuery(int index, string newQuery)
        {
            CapturedElement? element = Find(index);
            if (element != null)
            {
                element.Query = newQuery ?? string.Empty;
                Save();
            }
            else
            {
                Debug.WriteLine($"[FavoritesStore] UpdateQuery: no favorite with index {index}.");
            }

            FavoritesChanged?.Invoke();
        }

        /// <summary>
        /// Removes every favorite and deletes their screenshot copies. The index
        /// counter is reset, since no favorite index remains to collide with.
        /// </summary>
        public void Clear()
        {
            foreach (CapturedElement element in _favorites)
                ScreenshotCapture.TryDelete(element.ScreenshotPath);

            _favorites.Clear();
            _nextIndex = 1;

            Save();
            FavoritesChanged?.Invoke();
        }

        // =====================================================================
        // Lookup
        // =====================================================================

        /// <summary>Returns the favorite with the given index, or null.</summary>
        public CapturedElement? Find(int index) => _favorites.Find(e => e.Index == index);

        // =====================================================================
        // Private helpers
        // =====================================================================

        /// <summary>
        /// Writes the current list to disk using the same temp-file-then-rename
        /// dance as <see cref="Settings.SettingsManager"/>, so a crash mid-write
        /// cannot leave a truncated favorites.json behind.
        /// Failures are logged, not thrown — losing a write must not take down the
        /// menu action that triggered it.
        /// </summary>
        private void Save()
        {
            try
            {
                Directory.CreateDirectory(StoreDirectory);

                var file = new FavoritesFile
                {
                    NextIndex = _nextIndex,
                    Favorites = _favorites,
                };

                string json     = JsonSerializer.Serialize(file, SerializerOptions);
                string tempPath = StoreFilePath + ".tmp";

                File.WriteAllText(tempPath, json);
                File.Move(tempPath, StoreFilePath, overwrite: true);

                Debug.WriteLine($"[FavoritesStore] Saved {_favorites.Count} favorite(s) to {StoreFilePath}.");
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[FavoritesStore] Failed to save favorites: {ex.Message}");
            }
        }

        // =====================================================================
        // On-disk shape
        // =====================================================================

        /// <summary>
        /// The JSON document root. Wrapping the list in an object (rather than
        /// serializing a bare array) leaves room for the index counter and for
        /// future fields without a format break.
        /// </summary>
        private sealed class FavoritesFile
        {
            public int NextIndex { get; set; } = 1;
            public List<CapturedElement> Favorites { get; set; } = new();
        }
    }
}
