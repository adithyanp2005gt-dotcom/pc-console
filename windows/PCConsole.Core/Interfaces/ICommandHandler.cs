using PCConsole.Core.Models.Protocol;

namespace PCConsole.Core.Interfaces;

public interface ICommandHandler
{
    Task<CommandResultPayload> HandleCommandAsync(
        string commandType,
        string? payloadJson,
        string clientId,
        string deviceId,
        CancellationToken cancellationToken = default);
}
