namespace Tapdeck.Audio.Devices;

/// <summary>Finds the audio output devices on the machine. A seam so the engine can be tested without hardware.</summary>
internal interface IRenderDeviceCatalog
{
    /// <summary>The output devices that are plugged in and enabled right now, sorted by name.</summary>
    IReadOnlyList<AudioDeviceInfo> GetActiveDevices();

    /// <summary>The device Windows plays to by default, or null if there is none.</summary>
    AudioDeviceInfo? GetDefaultDevice();

    /// <summary>The sample rate the device's shared-mode mixer runs at, or null if the device cannot be found.</summary>
    int? GetMixSampleRate(string deviceId);
}
