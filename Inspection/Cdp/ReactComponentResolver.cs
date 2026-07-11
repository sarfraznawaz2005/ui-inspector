using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using UIInspector.Interop;
using WpfRect = System.Windows.Rect;

namespace UIInspector.Inspection.Cdp
{
    /// <summary>
    /// Best-effort enrichment for elements inside Chromium-family processes
    /// (Chrome/Edge/Brave tabs, Electron, WebView2): resolves the React component
    /// chain and source file backing the picked screen point, via the Chrome
    /// DevTools Protocol.
    ///
    /// This only succeeds when ALL of the following hold:
    ///   - The process is Chromium-based (see <see cref="ProcessType"/>).
    ///   - A remote-debugging port is already open on it (UIInspector cannot open
    ///     one on an already-running process — see <see cref="CdpDiscovery"/>).
    ///   - The page is a development build of React (component source locations
    ///     are stripped from production builds).
    ///
    /// Every one of those is opportunistic, so every step here is wrapped to fail
    /// silently and return <see langword="null"/> — callers fall back to the
    /// existing UI Automation + screenshot output exactly as before.
    /// </summary>
    public static class ReactComponentResolver
    {
        /// <summary>
        /// JS run inside the target page (via Runtime.callFunctionOn, with `this`
        /// bound to the resolved DOM node). Walks the React fiber tree attached to
        /// the node — the same internal structure React DevTools reads — collecting
        /// component display names and the first available dev-mode source
        /// location (`_debugSource`, present only in non-production React builds).
        /// </summary>
        private const string FiberWalkScript = @"
function() {
  try {
    var el = this;
    var key = Object.keys(el).find(function (k) {
      return k.indexOf('__reactFiber$') === 0 || k.indexOf('__reactInternalInstance$') === 0;
    });
    if (!key) return null;

    var names = [];
    var sourceFile = null;
    var node = el[key];
    var depth = 0;

    while (node && depth < 40) {
      var type = node.type;
      var name = null;

      if (typeof type === 'function') {
        name = type.displayName || type.name;
      } else if (type && typeof type === 'object') {
        name = type.displayName ||
               (type.render && (type.render.displayName || type.render.name));
      }

      if (name && /^[A-Z]/.test(name)) {
        names.unshift(name);
      }

      if (!sourceFile && node._debugSource) {
        var s = node._debugSource;
        sourceFile = s.fileName + ':' + s.lineNumber + (s.columnNumber ? (':' + s.columnNumber) : '');
      }

      node = node.return;
      depth++;
    }

    if (names.length === 0 && !sourceFile) return null;
    return JSON.stringify({ chain: names.slice(-8).join(' > '), source: sourceFile || '' });
  } catch (e) {
    return null;
  }
}";

        /// <summary>
        /// Attempts to resolve component info for the element occupying
        /// <paramref name="elementBounds"/> (screen/physical pixels) inside
        /// <paramref name="processId"/>. Returns <see langword="null"/> on any
        /// failure — no debug port, no matching tab, non-React page, production
        /// build, or geometry that doesn't check out.
        /// </summary>
        public static async Task<ComponentResolution?> TryResolveAsync(
            int processId,
            WpfRect elementBounds,
            ProcessType processType,
            IReadOnlyList<int> candidatePorts,
            CancellationToken ct)
        {
            if (!IsChromiumFamily(processType) || candidatePorts.Count == 0)
                return null;

            try
            {
                string windowTitle = GetTopLevelWindowTitle(elementBounds);

                CdpTarget? target = await CdpDiscovery
                    .FindBestTargetAsync(candidatePorts, windowTitle, ct)
                    .ConfigureAwait(false);

                if (target == null || string.IsNullOrEmpty(target.WebSocketDebuggerUrl))
                    return null;

                await using CdpWebSocketClient client =
                    await CdpWebSocketClient.ConnectAsync(target.WebSocketDebuggerUrl, ct).ConfigureAwait(false);

                await client.SendAsync("DOM.enable", null, ct).ConfigureAwait(false);
                await client.SendAsync("Runtime.enable", null, ct).ConfigureAwait(false);

                (double screenX, double screenY) = (
                    elementBounds.X + elementBounds.Width / 2.0,
                    elementBounds.Y + elementBounds.Height / 2.0);

                (double cssX, double cssY)? viewportPoint =
                    await ComputeViewportPointAsync(client, target.Id, screenX, screenY, ct).ConfigureAwait(false);

                if (viewportPoint == null)
                    return null;

                JsonElement nodeResult = await client.SendAsync(
                    "DOM.getNodeForLocation",
                    new
                    {
                        x = (int)Math.Round(viewportPoint.Value.cssX),
                        y = (int)Math.Round(viewportPoint.Value.cssY),
                        includeUserAgentShadowDOM = true
                    },
                    ct).ConfigureAwait(false);

                if (!nodeResult.TryGetProperty("backendNodeId", out JsonElement backendIdEl))
                    return null;

                JsonElement resolveResult = await client.SendAsync(
                    "DOM.resolveNode",
                    new { backendNodeId = backendIdEl.GetInt32() },
                    ct).ConfigureAwait(false);

                if (!resolveResult.TryGetProperty("object", out JsonElement objectEl) ||
                    !objectEl.TryGetProperty("objectId", out JsonElement objectIdEl))
                    return null;

                JsonElement callResult = await client.SendAsync(
                    "Runtime.callFunctionOn",
                    new
                    {
                        objectId = objectIdEl.GetString(),
                        functionDeclaration = FiberWalkScript,
                        returnByValue = true
                    },
                    ct).ConfigureAwait(false);

                if (!callResult.TryGetProperty("result", out JsonElement resultEl) ||
                    !resultEl.TryGetProperty("value", out JsonElement valueEl) ||
                    valueEl.ValueKind != JsonValueKind.String)
                    return null;

                using JsonDocument parsed = JsonDocument.Parse(valueEl.GetString()!);
                string chain  = parsed.RootElement.TryGetProperty("chain", out JsonElement c)  ? c.GetString()  ?? "" : "";
                string source = parsed.RootElement.TryGetProperty("source", out JsonElement s) ? s.GetString() ?? "" : "";

                if (string.IsNullOrEmpty(chain) && string.IsNullOrEmpty(source))
                    return null;

                return new ComponentResolution(chain, source);
            }
            catch (Exception ex)
            {
                // Opportunistic enrichment — any failure just means no extra data.
                Debug.WriteLine($"[ReactComponentResolver] Resolution failed: {ex.Message}");
                return null;
            }
        }

        private static bool IsChromiumFamily(ProcessType type) =>
            type is ProcessType.ChromiumBrowser or ProcessType.ElectronApp or ProcessType.WebView2App;

        /// <summary>
        /// Converts a screen-space point into CSS-pixel coordinates relative to the
        /// page's viewport — the coordinate space <c>DOM.getNodeForLocation</c>
        /// expects. There is no CDP call that hands back "content area origin in
        /// screen space" directly, so it is inferred: the browser window's outer
        /// bounds minus the page's own (DPR-scaled) content size leaves the height
        /// consumed by tab strip + address bar chrome (assumed flush-left, which
        /// holds for essentially every real browser/Electron/WebView2 layout). The
        /// result is sanity-checked against the viewport size; anything implausible
        /// aborts rather than risking a wrong node.
        /// </summary>
        private static async Task<(double x, double y)?> ComputeViewportPointAsync(
            CdpWebSocketClient client, string targetId, double screenX, double screenY, CancellationToken ct)
        {
            JsonElement windowResult = await client
                .SendAsync("Browser.getWindowForTarget", new { targetId }, ct)
                .ConfigureAwait(false);

            if (!windowResult.TryGetProperty("bounds", out JsonElement bounds))
                return null;

            double windowLeft   = bounds.GetProperty("left").GetDouble();
            double windowTop    = bounds.GetProperty("top").GetDouble();
            double windowWidth  = bounds.GetProperty("width").GetDouble();
            double windowHeight = bounds.GetProperty("height").GetDouble();

            JsonElement metrics = await client.SendAsync("Page.getLayoutMetrics", null, ct).ConfigureAwait(false);

            // Only cssLayoutViewport is used (deliberately no fallback to the older
            // "layoutViewport" field): the latter is documented as already being in
            // device pixels, whereas the math below expects CSS pixels and multiplies
            // by DPR itself — mixing the two would silently double-scale. Every
            // Chromium new enough to matter here has cssLayoutViewport.
            if (!metrics.TryGetProperty("cssLayoutViewport", out JsonElement layoutViewport))
                return null;

            double viewportW = layoutViewport.GetProperty("clientWidth").GetDouble();
            double viewportH = layoutViewport.GetProperty("clientHeight").GetDouble();

            JsonElement dprResult = await client.SendAsync(
                "Runtime.evaluate",
                new { expression = "window.devicePixelRatio", returnByValue = true },
                ct).ConfigureAwait(false);

            double dpr = dprResult.TryGetProperty("result", out JsonElement dprValue) &&
                         dprValue.TryGetProperty("value", out JsonElement dprNum)
                ? dprNum.GetDouble()
                : 1.0;
            if (dpr <= 0) dpr = 1.0;

            double contentWidthPhysical  = viewportW * dpr;
            double contentHeightPhysical = viewportH * dpr;
            double chromeTopPhysical     = windowHeight - contentHeightPhysical;

            // Sanity bounds: chrome (tab strip + address bar) should be a modest
            // sliver of the window, and content width should roughly fill it.
            // Outside this range our offset assumptions don't hold — bail out
            // rather than guess.
            if (chromeTopPhysical < 0 || chromeTopPhysical > windowHeight * 0.5)
                return null;
            if (Math.Abs(contentWidthPhysical - windowWidth) > windowWidth * 0.15)
                return null;

            double originScreenX = windowLeft;
            double originScreenY = windowTop + chromeTopPhysical;

            double cssX = (screenX - originScreenX) / dpr;
            double cssY = (screenY - originScreenY) / dpr;

            const double tolerance = 4; // small slack for rounding
            if (cssX < -tolerance || cssX > viewportW + tolerance ||
                cssY < -tolerance || cssY > viewportH + tolerance)
                return null;

            return (Math.Clamp(cssX, 0, viewportW), Math.Clamp(cssY, 0, viewportH));
        }

        /// <summary>
        /// Reads the title of the top-level window at <paramref name="bounds"/>'s
        /// center — used to disambiguate which browser tab was actually clicked
        /// when several are open. Best-effort; returns "" on any failure.
        /// </summary>
        private static string GetTopLevelWindowTitle(WpfRect bounds)
        {
            try
            {
                var point = new POINT
                {
                    X = (int)Math.Round(bounds.X + bounds.Width / 2.0),
                    Y = (int)Math.Round(bounds.Y + bounds.Height / 2.0)
                };

                IntPtr hwnd = NativeMethods.WindowFromPoint(point);
                if (hwnd == IntPtr.Zero)
                    return "";

                IntPtr root = NativeMethods.GetAncestor(hwnd, NativeMethods.GA_ROOT);
                if (root == IntPtr.Zero)
                    root = hwnd;

                var sb = new System.Text.StringBuilder(256);
                NativeMethods.GetWindowText(root, sb, sb.Capacity);
                return sb.ToString();
            }
            catch
            {
                return "";
            }
        }
    }
}
