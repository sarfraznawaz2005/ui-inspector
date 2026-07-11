using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace UIInspector.Inspection.Cdp
{
    /// <summary>
    /// Discovers a live Chrome DevTools Protocol endpoint for a Chromium-family
    /// process (browser tab, Electron window, WebView2 host).
    ///
    /// CDP is only reachable when the target was itself launched with a
    /// remote-debugging port open (e.g. <c>--remote-debugging-port=9222</c>);
    /// UIInspector has no way to enable this on an already-running process.
    /// Discovery therefore probes a small, user-configurable list of candidate
    /// ports (see <see cref="AppSettings.CdpDebugPorts"/>, default just 9222 —
    /// the near-universal convention) rather than attempting anything invasive
    /// like reading the target's command line.
    /// </summary>
    internal static class CdpDiscovery
    {
        private static readonly HttpClient Http = new()
        {
            Timeout = TimeSpan.FromMilliseconds(500)
        };

        /// <summary>
        /// Probes <paramref name="candidatePorts"/> and returns the best-matching
        /// "page" target whose title most resembles <paramref name="windowTitleHint"/>
        /// (the top-level window title UI Automation already gave us), or
        /// <see langword="null"/> if no debug port is reachable or no page target
        /// is found.
        /// </summary>
        public static async Task<CdpTarget?> FindBestTargetAsync(
            IReadOnlyList<int> candidatePorts, string windowTitleHint, CancellationToken ct)
        {
            foreach (int port in candidatePorts)
            {
                List<CdpTarget>? targets = await TryListTargetsAsync(port, ct).ConfigureAwait(false);
                if (targets == null || targets.Count == 0)
                    continue;

                CdpTarget? best = PickBestTarget(targets, windowTitleHint);
                if (best != null)
                    return best;
            }

            return null;
        }

        private static async Task<List<CdpTarget>?> TryListTargetsAsync(int port, CancellationToken ct)
        {
            try
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                cts.CancelAfter(TimeSpan.FromMilliseconds(500));

                string json = await Http
                    .GetStringAsync($"http://127.0.0.1:{port}/json/list", cts.Token)
                    .ConfigureAwait(false);

                return JsonSerializer.Deserialize<List<CdpTarget>>(json);
            }
            catch (Exception ex)
            {
                // Expected in the overwhelmingly common case — no debugger on this port.
                Debug.WriteLine($"[CdpDiscovery] No CDP endpoint on port {port}: {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// Picks the "page" target whose title best matches the window we actually
        /// picked from — a browser can have many tabs, so matching the UIA-reported
        /// window title disambiguates which one the user clicked in. Falls back to
        /// the first page target when no title match is found (single-window apps
        /// like Electron/WebView2 usually only expose one anyway).
        /// </summary>
        private static CdpTarget? PickBestTarget(List<CdpTarget> targets, string windowTitleHint)
        {
            List<CdpTarget> pages = targets
                .Where(t => string.Equals(t.Type, "page", StringComparison.OrdinalIgnoreCase))
                .ToList();

            if (pages.Count == 0)
                return null;

            if (!string.IsNullOrWhiteSpace(windowTitleHint))
            {
                CdpTarget? match = pages.FirstOrDefault(t =>
                    !string.IsNullOrWhiteSpace(t.Title) &&
                    (windowTitleHint.Contains(t.Title, StringComparison.OrdinalIgnoreCase) ||
                     t.Title.Contains(windowTitleHint, StringComparison.OrdinalIgnoreCase)));

                if (match != null)
                    return match;
            }

            return pages[0];
        }
    }
}
