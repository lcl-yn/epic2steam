using System.Net.WebSockets;
using System.Text;
using System.Text.Json;

namespace Epic2Steam;

/// <summary>
/// 通过 Steam 本机调试端口，在客户端界面里执行脚本。
/// </summary>
internal static class SteamCdpClient
{
    public static async Task<JsonElement?> EvaluateAsync(string expression, CancellationToken cancellationToken)
    {
        var debuggerUrl = await FindSharedContextUrlAsync(cancellationToken);
        if (debuggerUrl == null)
        {
            return null;
        }

        using var socket = new ClientWebSocket();
        await socket.ConnectAsync(new Uri(debuggerUrl), cancellationToken);

        var request = JsonSerializer.Serialize(new
        {
            id = 1,
            method = "Runtime.evaluate",
            @params = new
            {
                expression,
                returnByValue = true,
                awaitPromise = true
            }
        });
        var payload = Encoding.UTF8.GetBytes(request);
        await socket.SendAsync(payload, WebSocketMessageType.Text, true, cancellationToken);

        var buffer = new byte[64 * 1024];
        using var message = new MemoryStream();
        while (true)
        {
            var result = await socket.ReceiveAsync(buffer, cancellationToken);
            message.Write(buffer, 0, result.Count);
            if (!result.EndOfMessage)
            {
                continue;
            }

            using var document = JsonDocument.Parse(message.ToArray());
            if (document.RootElement.TryGetProperty("id", out var id) && id.GetInt32() == 1)
            {
                if (document.RootElement.TryGetProperty("result", out var outer)
                    && outer.TryGetProperty("result", out var inner)
                    && inner.TryGetProperty("value", out var value))
                {
                    return value.Clone();
                }

                return null;
            }

            message.SetLength(0);
        }
    }

    public static async Task<bool> IsAvailableAsync(CancellationToken cancellationToken)
    {
        return await FindSharedContextUrlAsync(cancellationToken) != null;
    }

    private static async Task<string?> FindSharedContextUrlAsync(CancellationToken cancellationToken)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(2) };
        foreach (var port in DiscoverPorts())
        {
            try
            {
                var json = await http.GetStringAsync($"http://127.0.0.1:{port}/json", cancellationToken);
                using var document = JsonDocument.Parse(json);
                foreach (var target in document.RootElement.EnumerateArray())
                {
                    if (target.TryGetProperty("title", out var title)
                        && title.GetString() == "SharedJSContext"
                        && target.TryGetProperty("webSocketDebuggerUrl", out var url))
                    {
                        return url.GetString();
                    }
                }
            }
            catch
            {
                // 这个端口上没有 Steam 调试接口，继续试下一个。
            }
        }

        return null;
    }

    private static IEnumerable<int> DiscoverPorts()
    {
        yield return 8080;
        for (var port = 8081; port <= 8090; port++)
        {
            yield return port;
        }
    }
}
