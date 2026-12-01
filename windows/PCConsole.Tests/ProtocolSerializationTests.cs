using System.Text.Json;
using PCConsole.Core.Models.Protocol;
using Xunit;

namespace PCConsole.Tests;

public class ProtocolSerializationTests
{
    [Fact]
    public void ProtocolMessage_SerializesAndDeserializes_Correctly()
    {
        var original = new ProtocolMessage<HandshakePayload>
        {
            Version = "1.0",
            Type = MessageTypes.HandshakeRequest,
            Id = "test-msg-001",
            Timestamp = 1700000000000,
            Payload = new HandshakePayload("Pixel 8 Pro", "1.0.0", "USB")
        };

        var json = JsonSerializer.Serialize(original);
        Assert.NotNull(json);
        Assert.Contains("\"version\":\"1.0\"", json);
        Assert.Contains("\"type\":\"HANDSHAKE_REQUEST\"", json);
        Assert.Contains("\"clientName\":\"Pixel 8 Pro\"", json);

        var deserialized = JsonSerializer.Deserialize<ProtocolMessage<HandshakePayload>>(json);
        Assert.NotNull(deserialized);
        Assert.Equal("1.0", deserialized.Version);
        Assert.Equal(MessageTypes.HandshakeRequest, deserialized.Type);
        Assert.Equal("test-msg-001", deserialized.Id);
        Assert.Equal("Pixel 8 Pro", deserialized.Payload.ClientName);
    }
}

