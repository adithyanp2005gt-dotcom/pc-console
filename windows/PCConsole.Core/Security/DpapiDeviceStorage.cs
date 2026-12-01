using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PCConsole.Core.Interfaces;

namespace PCConsole.Core.Security;

public class DpapiDeviceStorage : IDeviceStorage
{
    private readonly string _storageFilePath;
    private readonly SemaphoreSlim _lock = new(1, 1);

    public DpapiDeviceStorage(string? customFilePath = null)
    {
        if (!string.IsNullOrWhiteSpace(customFilePath))
        {
            _storageFilePath = customFilePath;
        }
        else
        {
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var folder = Path.Combine(appData, "PCConsole");
            Directory.CreateDirectory(folder);
            _storageFilePath = Path.Combine(folder, "paired_devices.dat");
        }
    }

    private record StoredDeviceDto(
        string DeviceId,
        string DeviceName,
        string SecretKeyBase64,
        DateTimeOffset PairedAt,
        DateTimeOffset? LastAuthenticatedAt,
        bool IsRevoked
    );

    public async Task<PairedDevice?> GetDeviceAsync(string deviceId, CancellationToken cancellationToken = default)
    {
        var devices = await LoadAllInternalAsync(cancellationToken);
        return devices.FirstOrDefault(d => string.Equals(d.DeviceId, deviceId, StringComparison.OrdinalIgnoreCase));
    }

    public async Task<IReadOnlyList<PairedDevice>> GetAllDevicesAsync(CancellationToken cancellationToken = default)
    {
        return await LoadAllInternalAsync(cancellationToken);
    }

    public async Task SaveDeviceAsync(PairedDevice device, CancellationToken cancellationToken = default)
    {
        await _lock.WaitAsync(cancellationToken);
        try
        {
            var list = (await LoadAllInternalWithoutLockAsync(cancellationToken)).ToList();
            list.RemoveAll(d => string.Equals(d.DeviceId, device.DeviceId, StringComparison.OrdinalIgnoreCase));
            list.Add(device);
            await SaveAllInternalWithoutLockAsync(list, cancellationToken);
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task RevokeDeviceAsync(string deviceId, CancellationToken cancellationToken = default)
    {
        await _lock.WaitAsync(cancellationToken);
        try
        {
            var list = (await LoadAllInternalWithoutLockAsync(cancellationToken)).ToList();
            var existing = list.FirstOrDefault(d => string.Equals(d.DeviceId, deviceId, StringComparison.OrdinalIgnoreCase));
            if (existing != null)
            {
                list.Remove(existing);
                list.Add(existing with { IsRevoked = true });
                await SaveAllInternalWithoutLockAsync(list, cancellationToken);
            }
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task DeleteDeviceAsync(string deviceId, CancellationToken cancellationToken = default)
    {
        await _lock.WaitAsync(cancellationToken);
        try
        {
            var list = (await LoadAllInternalWithoutLockAsync(cancellationToken)).ToList();
            int removed = list.RemoveAll(d => string.Equals(d.DeviceId, deviceId, StringComparison.OrdinalIgnoreCase));
            if (removed > 0)
            {
                await SaveAllInternalWithoutLockAsync(list, cancellationToken);
            }
        }
        finally
        {
            _lock.Release();
        }
    }

    private async Task<IReadOnlyList<PairedDevice>> LoadAllInternalAsync(CancellationToken cancellationToken)
    {
        await _lock.WaitAsync(cancellationToken);
        try
        {
            return await LoadAllInternalWithoutLockAsync(cancellationToken);
        }
        finally
        {
            _lock.Release();
        }
    }

    private async Task<IReadOnlyList<PairedDevice>> LoadAllInternalWithoutLockAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(_storageFilePath))
        {
            return Array.Empty<PairedDevice>();
        }

        try
        {
            var encryptedBytes = await File.ReadAllBytesAsync(_storageFilePath, cancellationToken);
            if (encryptedBytes.Length == 0) return Array.Empty<PairedDevice>();

            byte[] decryptedBytes;
            if (OperatingSystem.IsWindows())
            {
                decryptedBytes = ProtectedData.Unprotect(encryptedBytes, null, DataProtectionScope.CurrentUser);
            }
            else
            {
                decryptedBytes = encryptedBytes;
            }

            var json = Encoding.UTF8.GetString(decryptedBytes);
            var dtos = JsonSerializer.Deserialize<List<StoredDeviceDto>>(json);
            if (dtos == null) return Array.Empty<PairedDevice>();

            return dtos.Select(dto => new PairedDevice(
                dto.DeviceId,
                dto.DeviceName,
                Convert.FromBase64String(dto.SecretKeyBase64),
                dto.PairedAt,
                dto.LastAuthenticatedAt,
                dto.IsRevoked
            )).ToList();
        }
        catch (Exception)
        {
            // Corrupt file or DPAPI decryption failed (e.g. key changed)
            return Array.Empty<PairedDevice>();
        }
    }

    private async Task SaveAllInternalWithoutLockAsync(List<PairedDevice> devices, CancellationToken cancellationToken)
    {
        var dtos = devices.Select(d => new StoredDeviceDto(
            d.DeviceId,
            d.DeviceName,
            Convert.ToBase64String(d.SecretKey),
            d.PairedAt,
            d.LastAuthenticatedAt,
            d.IsRevoked
        )).ToList();

        var json = JsonSerializer.Serialize(dtos);
        var plainBytes = Encoding.UTF8.GetBytes(json);

        byte[] bytesToWrite;
        if (OperatingSystem.IsWindows())
        {
            bytesToWrite = ProtectedData.Protect(plainBytes, null, DataProtectionScope.CurrentUser);
        }
        else
        {
            bytesToWrite = plainBytes;
        }

        var directory = Path.GetDirectoryName(_storageFilePath);
        if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var tempPath = _storageFilePath + ".tmp";
        await File.WriteAllBytesAsync(tempPath, bytesToWrite, cancellationToken);
        File.Move(tempPath, _storageFilePath, overwrite: true);
    }
}
