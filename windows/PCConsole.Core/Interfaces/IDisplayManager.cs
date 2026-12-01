namespace PCConsole.Core.Interfaces;

public interface IDisplayManager
{
    (bool Supported, int Brightness, string? Error) GetBrightness();
    (bool Success, string Message) SetBrightness(int brightnessPercent);
}
