namespace PCConsole.Core.Interfaces;

public interface IAppLauncher
{
    bool LaunchApplication(string appKey, out string message);
    IReadOnlyList<string> GetAllowlistedAppKeys();
}
