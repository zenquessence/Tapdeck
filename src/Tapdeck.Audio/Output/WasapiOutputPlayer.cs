using System.Diagnostics;
using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using NAudio.Wave;

namespace Tapdeck.Audio.Output;

internal sealed class WasapiOutputPlayerFactory : IOutputPlayerFactory
{
    public IOutputPlayer Create(string deviceId) => new WasapiOutputPlayer(deviceId);
}

/// <summary>
/// An <see cref="IOutputPlayer"/> on NAudio 3's <see cref="WasapiPlayer"/>, in shared mode.
/// <para>
/// Event-driven, MMCSS "Pro Audio" thread priority, plain shared mode at <see cref="LatencyMilliseconds"/>. Low latency
/// (IAudioClient3) is deliberately not requested: it made the CABLE Input output crackle.
/// </para>
/// </summary>
internal sealed class WasapiOutputPlayer : IOutputPlayer
{
    public const int LatencyMilliseconds = 30;

    public const string MmcssTaskName = "Pro Audio";

    private readonly string _deviceId;
    private MMDeviceEnumerator? _enumerator;
    private MMDevice? _device;
    private WasapiPlayer? _player;
    private int _disposed;

    public WasapiOutputPlayer(string deviceId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(deviceId);
        _deviceId = deviceId;
    }

    public event EventHandler<OutputPlayerStoppedEventArgs>? Stopped;

    public void Start(ISampleProvider source)
    {
        ArgumentNullException.ThrowIfNull(source);

        try
        {
            _enumerator = new MMDeviceEnumerator();
            _device = _enumerator.GetDevice(_deviceId);

            var player = new WasapiPlayerBuilder()
                .WithDevice(_device)
                .WithEventSync()
                .WithLatency(LatencyMilliseconds)
                .WithMmcssThreadPriority(MmcssTaskName)
                .Build();

            _player = player;
            player.PlaybackStopped += OnPlaybackStopped;
            player.Init(source.ToWaveProvider());
            player.Play();

            // The latency NAudio reports is the one in use. LowLatencyActive is false when the driver refused low latency.
            Debug.WriteLine(
                $"Output {_deviceId}: requested {LatencyMilliseconds} ms, reported {player.LatencyMilliseconds} ms, " +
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
