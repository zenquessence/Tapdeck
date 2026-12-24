using System.Runtime.InteropServices;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace Tapdeck.Audio.Clips;

/// <summary>
/// Reads an audio file completely and returns it as interleaved stereo float samples at 48 kHz
/// (see <see cref="ClipFormat"/>). WAV is read by NAudio's own reader. MP3 and FLAC go through Windows Media Foundation.
/// </summary>
internal static class ClipDecoder
{
    /// <exception cref="ClipLoadException">The file could not be turned into audio. See <see cref="ClipLoadException.Failure"/>.</exception>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    public static float[] Decode(string? path, CancellationToken cancellationToken = default, long? maxSamples = null)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new ClipLoadException(ClipLoadFailure.FileNotFound, path, "No file is set for this sound.");
        }

        // Checked up front because Media Foundation reports a missing file in a missing folder, or a blank path,
        // as an opaque error code.
        if (!File.Exists(path))
        {
            throw new ClipLoadException(ClipLoadFailure.FileNotFound, path, "The file wasn't found.");
        }

        try
        {
            using var reader = new AudioFileReader(path);

            ISampleProvider source = StereoConverter.ToStereo(reader);
            if (source.WaveFormat.SampleRate != ClipFormat.SampleRate)
            {
                source = new WdlResamplingSampleProvider(source, ClipFormat.SampleRate);
            }

            var samples = SampleCollector.ReadAll(source, cancellationToken, maxSamples);

            if (samples.Length == 0)
            {
                throw new ClipLoadException(ClipLoadFailure.UnsupportedOrCorrupt, path, "The file contains no audio.");
            }

            return samples;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (ClipLoadException ex) when (ex.FilePath is null)
        {
            // Thrown by SampleCollector, which does not know the path.
            throw new ClipLoadException(ex.Failure, path, ex.Message, ex.InnerException);
        }
        catch (ClipLoadException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw Translate(path, ex);
        }
    }

    /// <summary>
    /// Maps the many exception types the readers and Media Foundation throw onto the four failures the app cares about.
    /// Anything unrecognised is treated as an unreadable-as-audio file, with the original exception kept as the inner exception.
    /// </summary>
    private static ClipLoadException Translate(string path, Exception ex)
    {
        switch (ex)
        {
            case OutOfMemoryException:
                return new ClipLoadException(
                    ClipLoadFailure.OutOfMemory, path, "The clip is too large to load into memory.", ex);

            case FileNotFoundException or DirectoryNotFoundException:
                return new ClipLoadException(ClipLoadFailure.FileNotFound, path, "The file wasn't found.", ex);

            case UnauthorizedAccessException:
                return Unreadable(path, ex);

            case EndOfStreamException:
                // An IOException subtype, but it means the contents ran out, not that the file could not be opened.
                return NotAudio(path, ex);

            case IOException:
                return Unreadable(path, ex);
        }

        // Media Foundation reports Win32 errors as 0x8007xxxx HRESULTs inside a COMException.
        if (ex is ExternalException)
        {
            switch (Win32Code(ex))
            {
                case 2 or 3: // ERROR_FILE_NOT_FOUND, ERROR_PATH_NOT_FOUND
                    return new ClipLoadException(ClipLoadFailure.FileNotFound, path, "The file wasn't found.", ex);

                case 5 or 32 or 33: // ERROR_ACCESS_DENIED, ERROR_SHARING_VIOLATION, ERROR_LOCK_VIOLATION
                    return Unreadable(path, ex);
            }
        }

        return NotAudio(path, ex);
    }

    private static ClipLoadException Unreadable(string path, Exception ex) => new(
        ClipLoadFailure.Unreadable,
        path,
        "The file couldn't be opened. It may be in use by another program, or Tapdeck may not have permission to read it.",
        ex);

    private static ClipLoadException NotAudio(string path, Exception ex) => new(
        ClipLoadFailure.UnsupportedOrCorrupt,
        path,
        "Tapdeck couldn't read this file as WAV, MP3 or FLAC audio. It may be damaged or in another format.",
        ex);

    /// <summary>The Win32 error code inside an HRESULT of the form 0x8007xxxx, or 0 if it is not one.</summary>
    private static int Win32Code(Exception ex)
    {
        var hresult = unchecked((uint)ex.HResult);
        return (hresult & 0xFFFF0000) == 0x80070000 ? (int)(hresult & 0xFFFF) : 0;
    }
}
