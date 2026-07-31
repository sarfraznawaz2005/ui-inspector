using System;
using System.Collections.Generic;
using System.Linq;
using UIInspector.Session;

namespace UIInspector.Search
{
    /// <summary>
    /// One searchable row: a captured element plus which list it came from.
    /// The search spans both lists, so results have to remember their origin —
    /// both to badge favorites in the UI and because the two lists number their
    /// entries independently (see <see cref="FavoritesStore"/>).
    /// </summary>
    public sealed class SearchEntry
    {
        public CapturedElement Element    { get; }
        public bool            IsFavorite { get; }

        public SearchEntry(CapturedElement element, bool isFavorite)
        {
            Element    = element;
            IsFavorite = isFavorite;
        }
    }

    /// <summary>A <see cref="SearchEntry"/> that matched, with its relevance score.</summary>
    public sealed class SearchHit
    {
        public SearchEntry Entry { get; }
        public int         Score { get; }

        public SearchHit(SearchEntry entry, int score)
        {
            Entry = entry;
            Score = score;
        }
    }

    /// <summary>
    /// Ranked substring search across captured elements and favorites.
    ///
    /// Deliberately free of any UI or Windows Forms dependency so the ranking can be
    /// reasoned about (and exercised) on its own.
    ///
    /// Matching rules:
    ///   - The needle is split on whitespace; <em>every</em> term must match somewhere,
    ///     which makes typing more words narrow the list rather than widen it.
    ///   - Matching is case-insensitive substring, not fuzzy. Users are recalling text
    ///     they typed themselves, so literal matching is predictable and never surprises
    ///     them with a "clever" match they did not ask for.
    ///   - The user's own query text is weighted far above the automation metadata,
    ///     since that is the field people actually remember writing.
    /// </summary>
    public static class ElementSearch
    {
        // =====================================================================
        // Field weights
        // =====================================================================

        // The annotation the user typed — the primary thing being searched for.
        private const int WeightQuery = 100;

        // Element identity, in descending order of how memorable it is.
        private const int WeightName         = 60;
        private const int WeightControlType  = 30;
        private const int WeightAutomationId = 30;
        private const int WeightComponent    = 25;
        private const int WeightProcess      = 20;
        private const int WeightSelector     = 10;

        /// <summary>Awarded when a field starts with the term — a strong signal of intent.</summary>
        private const int BonusPrefix = 25;

        /// <summary>Awarded when the term starts a word inside the field.</summary>
        private const int BonusWordStart = 10;

        // =====================================================================
        // Public API
        // =====================================================================

        /// <summary>
        /// Flattens the session and the favorites into one searchable list.
        /// Captured elements come first, matching their top-to-bottom order in the
        /// tray menu, so an empty search box shows the menu in list form.
        /// </summary>
        public static List<SearchEntry> BuildEntries(
            InspectionSession? session,
            FavoritesStore?    favorites)
        {
            var entries = new List<SearchEntry>();

            if (session != null)
                foreach (CapturedElement element in session.Elements)
                    entries.Add(new SearchEntry(element, isFavorite: false));

            if (favorites != null)
                foreach (CapturedElement element in favorites.Favorites)
                    entries.Add(new SearchEntry(element, isFavorite: true));

            return entries;
        }

        /// <summary>
        /// Returns the entries matching <paramref name="needle"/>, best first.
        ///
        /// An empty or whitespace-only needle returns every entry in its natural
        /// order — the launcher opens showing everything, then narrows as the user types.
        /// </summary>
        public static List<SearchHit> Filter(IReadOnlyList<SearchEntry> entries, string? needle)
        {
            string[] terms = (needle ?? string.Empty)
                .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

            if (terms.Length == 0)
                return entries.Select(e => new SearchHit(e, 0)).ToList();

            var hits = new List<SearchHit>();

            foreach (SearchEntry entry in entries)
            {
                int total = 0;

                foreach (string term in terms)
                {
                    int best = ScoreTerm(entry.Element, term);

                    // Every term must land somewhere, or this entry is not a match.
                    if (best == 0)
                    {
                        total = 0;
                        break;
                    }

                    total += best;
                }

                if (total > 0)
                    hits.Add(new SearchHit(entry, total));
            }

            // OrderByDescending is a stable sort, so entries of equal relevance keep
            // their natural order instead of shuffling as the user types.
            return hits.OrderByDescending(h => h.Score).ToList();
        }

        // =====================================================================
        // Scoring
        // =====================================================================

        /// <summary>
        /// Returns the best score this term achieves against any field of
        /// <paramref name="element"/>, or 0 when it matches none of them.
        /// </summary>
        private static int ScoreTerm(CapturedElement element, string term)
        {
            int best = 0;

            best = Math.Max(best, ScoreField(element.Query,           term, WeightQuery));
            best = Math.Max(best, ScoreField(element.Name,            term, WeightName));
            best = Math.Max(best, ScoreField(element.ControlType,     term, WeightControlType));
            best = Math.Max(best, ScoreField(element.AutomationId,    term, WeightAutomationId));
            best = Math.Max(best, ScoreField(element.ComponentChain,  term, WeightComponent));
            best = Math.Max(best, ScoreField(element.ComponentSource, term, WeightComponent));
            best = Math.Max(best, ScoreField(element.ProcessName,     term, WeightProcess));
            best = Math.Max(best, ScoreField(element.Selector,        term, WeightSelector));

            return best;
        }

        /// <summary>
        /// Scores one field: <paramref name="weight"/> for a match anywhere, plus a
        /// bonus when the match sits at the start of the field or of a word within it.
        /// Returns 0 when the field does not contain the term.
        /// </summary>
        private static int ScoreField(string field, string term, int weight)
        {
            if (string.IsNullOrEmpty(field))
                return 0;

            int at = field.IndexOf(term, StringComparison.OrdinalIgnoreCase);
            if (at < 0)
                return 0;

            if (at == 0)
                return weight + BonusPrefix;

            // A match right after a separator reads as a word match rather than a
            // coincidental substring ("save" in "Save File" beats "save" in "unsaved").
            char before = field[at - 1];
            if (char.IsWhiteSpace(before) || before is '.' or '-' or '_' or '/' or '>' or ':' or '"')
                return weight + BonusWordStart;

            return weight;
        }
    }
}
