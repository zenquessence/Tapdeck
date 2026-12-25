using NAudio.CoreAudioApi;

namespace Tapdeck.Audio.Devices;

/// <summary>Reads the output devices from Windows Core Audio.</summary>
internal sealed class WasapiRenderDeviceCatalog : IRenderDeviceCatalog
{
    public IReadOnlyList<AudioDeviceInfo> GetActiveDevices()
    {
        using var enumerator = new MMDeviceEnumerator();
        using var devices = enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active);

        var result = new List<AudioDeviceInfo>(devices.Count);
        foreach (var device in devices)
        {
            using (device)
            {
                result.Add(new AudioDeviceInfo(device.ID, device.FriendlyName));
            }
        }

        result.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
        return result;
    }

    public AudioDeviceInfo? GetDefaultDevice()
    {
        using var enumerator = new MMDeviceEnumerator();
        if (!enumerator.TryGetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia, out var device))
        {
            return null;
        }

        using (device)
        {
            return device.State == DeviceState.Active ? new AudioDeviceInfo(device.ID, device.FriendlyName) : null;
        }
    }

    public int? GetMixSampleRate(string deviceId)
    {
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            using var device = enumerator.GetDevice(deviceId);
            using var client = device.CreateAudioClient();
            return client.MixFormat.SampleRate;
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            return null; // not found, or removed between listing and now
        }
    }
}
