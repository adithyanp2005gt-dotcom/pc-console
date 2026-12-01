namespace PCConsole.Core.Interfaces;

public interface IAudioManager
{
    float GetMasterVolume();
    bool IsMuted();
    bool SetMasterVolume(float percent);
    bool SetMute(bool mute);
    (float Volume, bool IsMuted) ToggleMute();
}
