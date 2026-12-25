using System.Diagnostics;
using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using NAudio.Wave;

namespace Tapdeck.Audio.Output;

internal sealed class WasapiOutputPlayerFactory : IOutputPlayerFactory
{
    public IOutputPlayer Create(string deviceId, OutputRole role) =>
        new WasapiOutputPlayer(deviceId, WasapiPlayerSettings.For(role));
}

/// <summary>
/// An <see cref="IOutputPlayer"/> on NAudio 3's <see cref="WasapiPlayer"/>, in shared mode.
/// <para>
/// Plain shared mode with the buffer length and MMCSS task given by <see cref="WasapiPlayerSettings"/> for the output's role.
/// The monitor role uses event sync, a 30 ms buffer and MMCSS "Pro Audio". The cable role carries no settings, so the
/// player is built with NAudio's stock defaults (only the device is set). Low latency (IAudioClient3) is deliberately
/// never requested on either role.
/// </para>
/// </summary>
internal sealed class WasapiOutputPlayer : IOutputPlayer
{
    private readonly string _deviceId;
    private readonly WasapiPlayerSettings _settings;
    private MMDeviceEnumerator? _enumerator;
    private MMDevice? _device;
    private WasapiPlayer? _player;
    private int _disposed;

    public WasapiOutputPlayer(string deviceId, WasapiPlayerSettings settings)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(deviceId);
        ArgumentNullException.ThrowIfNull(settings);
        _deviceId = deviceId;
        _settings = settings;
    }

    public event EventHandler<OutputPlayerStoppedEventArgs>? Stopped;

    public void Start(ISampleProvider source)
    {
        ArgumentNullException.ThrowIfNull(source);

        try
        {
            _enumerator = new MMDeviceEnumerator();
            _device = _enumerator.GetDevice(_deviceId);

            // With no latency and no MMCSS task this is exactly new WasapiPlayerBuilder().WithDevice(device).Build().
            var builder = new WasapiPlayerBuilder().WithDevice(_device);
            if (_settings.LatencyMilliseconds is { } latency)
            {
                builder = builder.WithEventSync();
                builder = builder.WithLatency(latency);
            }

            if (_settings.MmcssTaskName is { } mmcssTaskName)
            {
                builder = builder.WithMmcssThreadPriority(mmcssTaskName);
            }

            var player = builder.Build();

            _player = player;
            player.PlaybackStopped += OnPlaybackStopped;
            player.Init(source.ToWaveProvider());
            player.Play();

            // The latency NAudio reports is the one in use. LowLatencyActive is false when the driver refused low latency.
            Debug.WriteLine(
                $"Output {_deviceId}: requested {_settings.LatencyMilliseconds?.ToString() ?? "default"} ms, " +
                $"MMCSS {_settings.MmcssTaskName ?? "default"}, reported {player.LatencyMilliseconds} ms, " +
                $"low latency active: {player.LowLatencyActive}");
        }
        catch (Exception ex)
        {
            ReleaseResources();
            throw Translate(ex);
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            ReleaseResources();
        }
    }

    private void OnPlaybackStopped(object? sender, StoppedEventArgs e)
    {
        var error = e.Exception is null ? null : Translate(e.Exception);
        Stopped?.Invoke(this, new OutputPlayerStoppedEventArgs(error));
    }

    private void ReleaseResources()
    {
        var player = Interlocked.Exchange(ref _player, null);
        if (player is not null)
        {
            player.PlaybackStopped -= OnPlaybackStopped;
            TryDispose(player);
        }

        TryDispose(Interlocked.Exchange(ref _device, null));
        TryDispose(Interlocked.Exchange(ref _enumerator, null));
    }

    private static void TryDispose(IDisposable? disposable)
    {
        try
        {
            disposable?.Dispose();
        }
        catch (Exception ex) when (ex is COMException or ObjectDisposedException or InvalidOperationException)
        {
            // Disposing a device that has just been unplugged can throw. There is nothing more to release.
        }
    }

    /// <summary>
    /// Turns an NAudio or COM exception into an <see cref="OutputPlayerException"/> that says what the engine needs to know,
    /// with a message fit to show the user. The original exception is kept as the inner exception.
    /// </summary>
    internal static OutputPlayerException Translate(Exception ex)
    {
        const int ElementNotFound = unchecked((int)0x80070490); // HRESULT_FROM_WIN32(ERROR_NOT_FOUND)

        var hresult = ex is COMException ? ex.HResult : 0;

        if (ex is AudioDeviceDisconnectedException
            || hresult == AudioClientErrorCode.DeviceInvalidated
            || hresult == AudioClientErrorCode.ResourcesInvalidated)
        {
            return new OutputPlayerException(OutputFailure.DeviceRemoved, "The device was removed or turned off.", ex);
        }

        if (hresult == ElementNotFound)
        {
            return new OutputPlayerException(OutputFailure.DeviceRemoved, "The device was not found.", ex);
        }

        if (ex is AudioDeviceInUseException || hresult == AudioClientErrorCode.DeviceInUse)
        {
            return new OutputPlayerException(
                OutputFailure.DeviceInUse,
                "Another program is using the device in exclusive mode.",
                ex);
        }

        return new OutputPlayerException(OutputFailure.Other, ex.Message, ex);
    }
}
