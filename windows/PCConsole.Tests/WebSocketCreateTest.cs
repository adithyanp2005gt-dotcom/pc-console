using System.Net.WebSockets;
using Xunit;

namespace PCConsole.Tests;

public class WebSocketCreateTest
{
    [Fact]
    public void TestCreateFromStreamSignature()
    {
        using var ms = new MemoryStream();
        using var ws = WebSocket.CreateFromStream(ms, isServer: true, subProtocol: null, keepAliveInterval: TimeSpan.FromSeconds(10));
        Assert.NotNull(ws);
        Assert.Equal(WebSocketState.Open, ws.State);
    }
}
