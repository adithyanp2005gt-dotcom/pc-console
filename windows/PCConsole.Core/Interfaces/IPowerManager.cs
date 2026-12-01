namespace PCConsole.Core.Interfaces;

public record CommandResult(bool Success, string Message, object? Data = null);

public interface IPowerManager
{
    Task<CommandResult> ExecutePowerActionAsync(string action, bool confirmed, CancellationToken cancellationToken = default);
    CommandResult LockWorkstation();
}
