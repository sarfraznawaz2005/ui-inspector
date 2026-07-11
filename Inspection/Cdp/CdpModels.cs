using System.Text.Json.Serialization;

namespace UIInspector.Inspection.Cdp
{
    /// <summary>
    /// A single entry from a Chrome DevTools Protocol <c>/json/list</c> response —
    /// describes one inspectable target (tab, iframe, Electron/WebView2 window).
    /// </summary>
    public sealed class CdpTarget
    {
        [JsonPropertyName("id")]
        public string Id { get; set; } = "";

        [JsonPropertyName("type")]
        public string Type { get; set; } = "";

        [JsonPropertyName("title")]
        public string Title { get; set; } = "";

        [JsonPropertyName("url")]
        public string Url { get; set; } = "";

        [JsonPropertyName("webSocketDebuggerUrl")]
        public string WebSocketDebuggerUrl { get; set; } = "";
    }

    /// <summary>
    /// Result of successfully resolving a screen point to a React component,
    /// via <see cref="ReactComponentResolver"/>.
    /// </summary>
    public sealed record ComponentResolution(string ComponentChain, string SourceFile);
}
