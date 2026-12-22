using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using UIInspector.Inspection;

namespace UIInspector.Session
{
    /// <summary>
    /// Holds the list of <see cref="CapturedElement"/> objects accumulated since
    /// the last clear and exposes mutating operations that keep the list
    /// consistent (index assignment, screenshot cleanup). The list is persisted to
    /// <c>%APPDATA%\UIInspector\session.json</c>, so it survives a restart.
    ///
    /// Every mutating operation writes the file and fires <see cref="SessionChanged"/> so that
    /// subscribers (e.g. the tray application) can refresh their state.
    /// </summary>
    public class InspectionSession
    {
        // =====================================================================
        // Events
        // =====================================================================

        /// <summary>Raised after any mutation to the session (add, remove, update, clear).</summary>
        public event Action? SessionChanged;

        // =====================================================================
        // Paths
        // =====================================================================

        private static readonly string StoreFilePath =
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "UIInspector",
                "session.json");

        // =====================================================================
        // Private state
        // =====================================================================

        private readonly List<CapturedElement> _elements = new();

        /// <summary>
        /// The index value that will be assigned to the next element added.
        /// Starts at 1 and only ever increases — removed elements leave gaps,
        /// which makes index values stable references (no renumbering on delete).
        /// </summary>
        private int _nextIndex = 1;

        // =====================================================================
        // Read-only access
        // =====================================================================

        public IReadOnlyList<CapturedElement> Elements => _elements.AsReadOnly();
        public int Count => _elements.Count;

        // =====================================================================
        // Loading
        // =====================================================================

        /// <summary>
        /// Restores the session left by the previous run. Returns an empty session when
        /// the file is missing or corrupt — a bad file must never stop the application
        /// from starting.
        /// </summary>
        public static InspectionSession Load()
        {
            var session = new InspectionSession();

            if (!File.Exists(StoreFilePath))
                return session;

            try
            {
                SessionFile? file = JsonSerializer.Deserialize<SessionFile>(
                    File.ReadAllText(StoreFilePath), FavoritesStore.SerializerOptions);

                if (file?.Elements is not null)
                {
                    session._elements.AddRange(file.Elements);

                    // Never hand out an index that is already in use.
                    session._nextIndex = Math.Max(file.NextIndex, 1);
                    foreach (CapturedElement element in session._elements)
                        session._nextIndex = Math.Max(session._nextIndex, element.Index + 1);
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[InspectionSession] Could not read session, starting empty: {ex.Message}");
                session._elements.Clear();
                session._nextIndex = 1;
            }

            return session;
        }

        // =====================================================================
        // Mutating operations
        // =====================================================================

        /// <summary>
        /// Appends <paramref name="element"/> to the session, assigning it the
        /// next available index. Fires <see cref="SessionChanged"/>.
        /// </summary>
        public void Add(CapturedElement element)
        {
            element.Index = _nextIndex++;
            _elements.Add(element);
            Save();
            SessionChanged?.Invoke();
        }

        /// <summary>
        /// Removes the element whose <see cref="CapturedElement.Index"/> equals
        /// <paramref name="index"/>, deleting its screenshot file from disk.
        /// A no-op (but still fires the event) when no such element exists.
        /// </summary>
        /// <param name="deleteScreenshot">
        /// When <c>true</c> (the default), the element's screenshot file is deleted.
        /// Pass <c>false</c> when the element is being handed off rather than discarded
        /// — promoting it to a favorite, for instance, where the image is still needed.
        /// </param>
        public void Remove(int index, bool deleteScreenshot = true)
        {
            int listIndex = _elements.FindIndex(e => e.Index == index);
            if (listIndex >= 0)
            {
                CapturedElement element = _elements[listIndex];

                if (deleteScreenshot)
                    ScreenshotCapture.TryDelete(element.ScreenshotPath);

                _elements.RemoveAt(listIndex);
                Save();
            }
            else
            {
                Debug.WriteLine($"[InspectionSession] Remove: no element with index {index}.");
            }

            SessionChanged?.Invoke();
        }

        /// <summary>
        /// Updates the <see cref="CapturedElement.Query"/> text for the element
        /// identified by <paramref name="index"/>.
        /// A no-op (but still fires the event) when no such element exists.
        /// </summary>
        public void UpdateQuery(int index, string newQuery)
        {
            CapturedElement? element = _elements.Find(e => e.Index == index);
            if (element != null)
            {
                element.Query = newQuery ?? string.Empty;
                Save();
            }
            else
            {
                Debug.WriteLine($"[InspectionSession] UpdateQuery: no element with index {index}.");
            }

            SessionChanged?.Invoke();
        }

        /// <summary>
        /// Removes every element from the session and resets the index counter to 1.
        /// Favorites are untouched — they live in <see cref="FavoritesStore"/>, not here,
        /// which is precisely why "Clear All" cannot reach them.
        /// </summary>
        /// <param name="deleteScreenshots">
        /// When <c>true</c> (the default), screenshot files are deleted from disk.
        /// Pass <c>false</c> to clear the session list while leaving files on disk
        /// (used by auto-clear after copy, where the AI agent still needs the files).
        /// </param>
        public void Clear(bool deleteScreenshots = true)
        {
            if (deleteScreenshots)
            {
                foreach (CapturedElement element in _elements)
                    ScreenshotCapture.TryDelete(element.ScreenshotPath);
            }

            _elements.Clear();
            _nextIndex = 1;

            Save();
            SessionChanged?.Invoke();
        }

        // =====================================================================
        // Private helpers
        // =====================================================================

        /// <summary>
        /// Writes the session to disk atomically (temp file + rename). Saved on every
        /// mutation rather than on exit, so a crash or a Windows shutdown loses nothing.
        /// Failures are logged, not thrown.
        /// </summary>
        private void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(StoreFilePath)!);

                var file = new SessionFile { NextIndex = _nextIndex, Elements = _elements };
                string tempPath = StoreFilePath + ".tmp";

                File.WriteAllText(tempPath, JsonSerializer.Serialize(file, FavoritesStore.SerializerOptions));
                File.Move(tempPath, StoreFilePath, overwrite: true);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[InspectionSession] Failed to save session: {ex.Message}");
            }
        }

        /// <summary>The JSON document root.</summary>
        private sealed class SessionFile
        {
            public int NextIndex { get; set; } = 1;
            public List<CapturedElement> Elements { get; set; } = new();
        }
    }
}
