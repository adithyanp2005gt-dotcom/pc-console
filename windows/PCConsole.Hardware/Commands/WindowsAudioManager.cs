using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using PCConsole.Core.Interfaces;

namespace PCConsole.Hardware.Commands;

public class WindowsAudioManager : IAudioManager
{
    private readonly ILogger<WindowsAudioManager> _logger;

    public WindowsAudioManager(ILogger<WindowsAudioManager> logger)
    {
        _logger = logger;
    }

    public float GetMasterVolume()
    {
        try
        {
            var volume = GetAudioEndpointVolume();
            if (volume == null) return 0f;

            int hr = volume.GetMasterVolumeLevelScalar(out float level);
            Marshal.ReleaseComObject(volume);

            if (hr >= 0)
            {
                return Math.Clamp(level * 100f, 0f, 100f);
            }
            return 0f;
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Failed to read audio master volume.");
            return 0f;
        }
    }

    public bool IsMuted()
    {
        try
        {
            var volume = GetAudioEndpointVolume();
            if (volume == null) return false;

            int hr = volume.GetMute(out bool isMuted);
            Marshal.ReleaseComObject(volume);

            return hr >= 0 && isMuted;
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Failed to read audio mute state.");
            return false;
        }
    }

    public bool SetMasterVolume(float percent)
    {
        try
        {
            var volume = GetAudioEndpointVolume();
            if (volume == null) return false;

            float scalar = Math.Clamp(percent / 100f, 0f, 1f);
            var ctx = Guid.Empty;
            int hr = volume.SetMasterVolumeLevelScalar(scalar, ref ctx);
            Marshal.ReleaseComObject(volume);

            return hr >= 0;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to set master volume to {Percent}%", percent);
            return false;
        }
    }

    public bool SetMute(bool mute)
    {
        try
        {
            var volume = GetAudioEndpointVolume();
            if (volume == null) return false;

            var ctx = Guid.Empty;
            int hr = volume.SetMute(mute, ref ctx);
            Marshal.ReleaseComObject(volume);

            return hr >= 0;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to set mute state to {Mute}", mute);
            return false;
        }
    }

    public (float Volume, bool IsMuted) ToggleMute()
    {
        bool currentMute = IsMuted();
        SetMute(!currentMute);
        return (GetMasterVolume(), !currentMute);
    }

    private static IAudioEndpointVolume? GetAudioEndpointVolume()
    {
        try
        {
            var clsid = new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E");
            var type = Type.GetTypeFromCLSID(clsid);
            if (type == null) return null;

            var enumerator = (IMMDeviceEnumerator?)Activator.CreateInstance(type);
            if (enumerator == null) return null;

            // Try eMultimedia (1) then eConsole (0) for eRender (0)
            int hr = enumerator.GetDefaultAudioEndpoint(0, 1, out var device);
            if (hr < 0 || device == null)
            {
                hr = enumerator.GetDefaultAudioEndpoint(0, 0, out device);
            }
            Marshal.ReleaseComObject(enumerator);

            if (hr < 0 || device == null) return null;

            var iid = new Guid("5CDF2C82-841E-4546-9722-0CF74078229A");
            // CLSCTX_INPROC_SERVER = 1
            hr = device.Activate(ref iid, 1, IntPtr.Zero, out var interfacePointer);
            Marshal.ReleaseComObject(device);

            if (hr < 0 || interfacePointer == null) return null;

            return (IAudioEndpointVolume)interfacePointer;
        }
        catch
        {
            return null;
        }
    }

    #region COM Interop Definitions

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig]
        int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);
        [PreserveSig]
        int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice endpoint);
        [PreserveSig]
        int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string pwstrId, out IMMDevice endpoint);
        [PreserveSig]
        int RegisterEndpointNotificationCallback(IntPtr client);
        [PreserveSig]
        int UnregisterEndpointNotificationCallback(IntPtr client);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig]
        int Activate(ref Guid id, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object interfacePointer);
        [PreserveSig]
        int OpenPropertyStore(uint stgmAccess, out IntPtr ppProperties);
        [PreserveSig]
        int GetId([MarshalAs(UnmanagedType.LPWStr)] out string ppstrId);
        [PreserveSig]
        int GetState(out uint pdwState);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioEndpointVolume
    {
        [PreserveSig]
        int RegisterControlChangeNotify(IntPtr pNotify);
        [PreserveSig]
        int UnregisterControlChangeNotify(IntPtr pNotify);
        [PreserveSig]
        int GetChannelCount(out uint pnChannelCount);
        [PreserveSig]
        int SetMasterVolumeLevel(float fLevelDB, ref Guid pguidEventContext);
        [PreserveSig]
        int SetMasterVolumeLevelScalar(float fLevel, ref Guid pguidEventContext);
        [PreserveSig]
        int GetMasterVolumeLevel(out float pfLevelDB);
        [PreserveSig]
        int GetMasterVolumeLevelScalar(out float pfLevel);
        [PreserveSig]
        int SetMute([MarshalAs(UnmanagedType.Bool)] bool bMute, ref Guid pguidEventContext);
        [PreserveSig]
        int GetMute([MarshalAs(UnmanagedType.Bool)] out bool pbMute);
        [PreserveSig]
        int GetVolumeStepInfo(out uint pnStep, out uint pnStepCount);
        [PreserveSig]
        int VolumeStepUp(ref Guid pguidEventContext);
        [PreserveSig]
        int VolumeStepDown(ref Guid pguidEventContext);
        [PreserveSig]
        int QueryHardwareSupport(out uint pdwHardwareSupportMask);
        [PreserveSig]
        int GetVolumeRange(out float pflVolumeMindB, out float pflVolumeMaxdB, out float pflVolumeIncrementdB);
    }

    #endregion
}
