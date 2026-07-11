using System;
using System.Collections.Generic;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace UIInspector.Inspection.Cdp
{
    /// <summary>
    /// Minimal Chrome DevTools Protocol client: a JSON-RPC request/response
    /// exchange over a raw <see cref="ClientWebSocket"/>. No external dependency —
    /// <see cref="ClientWebSocket"/> and <see cref="System.Text.Json"/> are both BCL.
    ///
    /// Commands are sent strictly one at a time and awaited before the next is
    /// sent, so a single read loop can simply discard any message whose "id"
    /// doesn't match the outstanding request (unsolicited CDP events have no
    /// "id" at all and are skipped the same way). This keeps the client simple;
    /// UIInspector's use of it is a short, sequential command chain, never
    /// concurrent overlapping requests.
    /// </summary>
    internal sealed class CdpWebSocketClient : IAsyncDisposable
    {
        private readonly ClientWebSocket _socket = new();
        private int _idCounter;

        public static async Task<CdpWebSocketClient> ConnectAsync(string webSocketDebuggerUrl, CancellationToken ct)
        {
            var client = new CdpWebSocketClient();
            await client._socket.ConnectAsync(new Uri(webSocketDebuggerUrl), ct).ConfigureAwait(false);
            return client;
        }

        /// <summary>Sends a CDP command and returns its "result" payload.</summary>
        public async Task<JsonElement> SendAsync(string method, object? @params, CancellationToken ct)
        {
            int id = Interlocked.Increment(ref _idCounter);

            // A concretely-typed Dictionary<string, object?> — rather than an
            // anonymous type cast to `object` — so each value is serialized by its
            // own runtime type regardless of how System.Text.Json's root-level
            // `object` handling behaves.
            var payload = new Dictionary<string, object?> { ["id"] = id, ["method"] = method };
            if (@params != null)
                payload["params"] = @params;

            byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(payload);
            await _socket.SendAsync(bytes, WebSocketMessageType.Text, true, ct).ConfigureAwait(false);

            while (true)
            {
                string message = await ReceiveFullMessageAsync(ct).ConfigureAwait(false);

                using JsonDocument doc = JsonDocument.Parse(message);
                JsonElement root = doc.RootElement;

                if (!root.TryGetProperty("id", out JsonElement idProp) || idProp.GetInt32() != id)
                    continue; // unsolicited event or a stray response — skip.

                if (root.TryGetProperty("error", out JsonElement errorProp))
                    throw new InvalidOperationException($"CDP '{method}' failed: {errorProp}");

                return root.TryGetProperty("result", out JsonElement resultProp)
                    ? resultProp.Clone() // Clone so it survives the JsonDocument's disposal.
                    : default;
            }
        }

        private async Task<string> ReceiveFullMessageAsync(CancellationToken ct)
        {
            var buffer = new byte[16 * 1024];
            using var stream = new System.IO.MemoryStream();

            WebSocketReceiveResult result;
            do
            {
                result = await _socket.ReceiveAsync(buffer, ct).ConfigureAwait(false);

                if (result.MessageType == WebSocketMessageType.Close)
                    throw new InvalidOperationException("CDP WebSocket closed unexpectedly.");

                stream.Write(buffer, 0, result.Count);
            } while (!result.EndOfMessage);

            return Encoding.UTF8.GetString(stream.ToArray());
        }

        public async ValueTask DisposeAsync()
        {
            try
            {
                if (_socket.State == WebSocketState.Open)
                {
                    using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));
                    await _socket.CloseAsync(WebSocketCloseStatus.NormalClosure, null, cts.Token)
                        .ConfigureAwait(false);
                }
            }
            catch
            {
                // Best-effort close — the socket is going away regardless.
            }
            finally
            {
                _socket.Dispose();
            }
        }
    }
}
