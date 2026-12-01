namespace PCConsole.Agent.Connectivity;

public record ProcessRunResult(
    int ExitCode,
    string StandardOutput,
    string StandardError
);

public interface IAdbProcessRunner
{
    string? FindAdbPath();
    Task<ProcessRunResult> RunAdbAsync(
        string adbPath,
        IReadOnlyList<string> arguments,
        TimeSpan timeout,
        CancellationToken cancellationToken = default);
}
