using System.Buffers.Binary;
using System.IO.Compression;
using System.Media;
using System.Runtime.InteropServices;
using System.Text;

namespace Izmo.Bench;

internal sealed class IzmoSounds : IDisposable
{
    private const int EntrySize = sizeof(int) * 2;
    private const int MaximumContainerLength = 16 * 1024 * 1024;

    private readonly byte[] container;
    private readonly Dictionary<string, (int Offset, int Length)> sounds;
    private SoundPlayer? activePlayer;
    private MemoryStream? activeStream;
    private bool disposed;

    private IzmoSounds(byte[] container, Dictionary<string, (int Offset, int Length)> sounds)
    {
        this.container = container;
        this.sounds = sounds;
    }

    internal static IzmoSounds Load(string path)
    {
        using FileStream input = File.OpenRead(path);
        if (string.Equals(Path.GetExtension(path), ".knzf", StringComparison.OrdinalIgnoreCase))
        {
            return ReadContainer(input, input.Length);
        }

        using var archive = new ZipArchive(input, ZipArchiveMode.Read, leaveOpen: true);
        ZipArchiveEntry[] entries = archive.Entries
            .Where(entry => string.Equals(entry.Name, "sound.knzf", StringComparison.OrdinalIgnoreCase))
            .Take(2)
            .ToArray();
        if (entries.Length != 1)
        {
            throw new InvalidDataException("The IZMO ZIP must contain one sound.knzf file.");
        }

        ZipArchiveEntry soundEntry = entries[0];
        using Stream entryStream = soundEntry.Open();
        return ReadContainer(entryStream, soundEntry.Length);
    }

    internal static IzmoSounds LoadBuiltIn()
    {
        using Stream input = typeof(IzmoSounds).Assembly.GetManifestResourceStream("OpenIZMO.Sounds.knzf")
            ?? throw new InvalidDataException("The built-in sound pack is missing.");
        return ReadContainer(input, input.Length);
    }

    private static IzmoSounds ReadContainer(Stream input, long length)
    {
        if (length <= EntrySize + sizeof(int) || length > MaximumContainerLength)
        {
            throw new InvalidDataException("The sound.knzf file has an unexpected size.");
        }

        byte[] container = new byte[(int)length];
        input.ReadExactly(container);
        if (input.ReadByte() != -1)
        {
            throw new InvalidDataException("The sound.knzf data exceeds its declared size.");
        }

        return new IzmoSounds(container, ReadIndex(container));
    }

    internal bool Contains(string fileName) => sounds.ContainsKey(fileName);

    internal IEnumerable<string> Names => sounds.Keys;

    private byte[] CopyWave(string fileName)
    {
        var sound = GetSound(fileName);
        return container.AsSpan(sound.Offset, sound.Length).ToArray();
    }

    internal byte[] TypingWave(string preferred, IzmoSounds builtIn, string fallback) =>
        TryCopyTypingWave(preferred) ??
        (preferred != fallback ? TryCopyTypingWave(fallback) : null) ??
        builtIn.CopyWave(builtIn.Contains(fallback) ? fallback : "key.wav");

    private byte[]? TryCopyTypingWave(string fileName)
    {
        if (Contains(fileName))
        {
            try
            {
                TimeSpan duration = Duration(fileName);
                if (duration > TimeSpan.Zero && duration <= TimeSpan.FromMilliseconds(250))
                    return CopyWave(fileName);
            }
            catch (InvalidDataException) { }
        }

        return null;
    }

    internal TimeSpan Duration(string fileName)
    {
        var sound = GetSound(fileName);
        ReadOnlySpan<byte> chunks = container.AsSpan(sound.Offset + 12, sound.Length - 12);
        uint averageBytesPerSecond = 0;
        uint? dataLength = null;
        while (!chunks.IsEmpty)
        {
            if (chunks.Length < 8)
            {
                throw new InvalidDataException($"'{fileName}' has an incomplete WAV chunk header.");
            }

            uint chunkLength = BinaryPrimitives.ReadUInt32LittleEndian(chunks[4..8]);
            long paddedLength = (long)chunkLength + (chunkLength & 1);
            if (paddedLength > chunks.Length - 8)
            {
                throw new InvalidDataException($"'{fileName}' has a WAV chunk outside the file.");
            }

            if (chunks[..4].SequenceEqual("fmt "u8))
            {
                if (chunkLength < 16 || averageBytesPerSecond != 0)
                {
                    throw new InvalidDataException($"'{fileName}' has an invalid WAV format chunk.");
                }

                averageBytesPerSecond = BinaryPrimitives.ReadUInt32LittleEndian(chunks[16..20]);
                if (averageBytesPerSecond == 0)
                {
                    throw new InvalidDataException($"'{fileName}' has a zero WAV byte rate.");
                }
            }
            else if (chunks[..4].SequenceEqual("data"u8))
            {
                if (dataLength.HasValue)
                {
                    throw new InvalidDataException($"'{fileName}' has more than one WAV data chunk.");
                }

                dataLength = chunkLength;
            }

            chunks = chunks[(8 + (int)paddedLength)..];
        }

        if (averageBytesPerSecond == 0 || dataLength is not uint length)
        {
            throw new InvalidDataException($"'{fileName}' is missing a WAV format or data chunk.");
        }

        return TimeSpan.FromSeconds((double)length / averageBytesPerSecond);
    }

    internal void Play(string fileName)
    {
        var sound = GetSound(fileName);
        Stop();
        var stream = new MemoryStream(container, sound.Offset, sound.Length, writable: false);
        var player = new SoundPlayer(stream);
        try
        {
            player.Load();
            player.Play();
            activeStream = stream;
            activePlayer = player;
        }
        catch
        {
            player.Dispose();
            stream.Dispose();
            throw;
        }
    }

    internal void Stop()
    {
        try
        {
            activePlayer?.Stop();
        }
        finally
        {
            activePlayer?.Dispose();
            activeStream?.Dispose();
            activePlayer = null;
            activeStream = null;
        }
    }

    public void Dispose()
    {
        if (!disposed)
        {
            disposed = true;
            Stop();
        }
    }

    private (int Offset, int Length) GetSound(string fileName)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (!sounds.TryGetValue(fileName, out var sound))
        {
            throw new ArgumentException($"The IZMO sound archive has no '{fileName}' entry.", nameof(fileName));
        }

        return sound;
    }

    private static Dictionary<string, (int Offset, int Length)> ReadIndex(ReadOnlySpan<byte> container)
    {
        // The first WAV starts immediately after the index, so its offset is the
        // index length. The final integer points to the CRLF-delimited names.
        int indexLength = BinaryPrimitives.ReadInt32LittleEndian(container);
        int namesEnd = container.Length - sizeof(int);
        int namesStart = BinaryPrimitives.ReadInt32LittleEndian(container[namesEnd..]);
        if (indexLength < EntrySize || indexLength % EntrySize != 0 || indexLength >= namesEnd)
        {
            throw new InvalidDataException("The sound.knzf index has an invalid length.");
        }

        if (namesStart <= indexLength || namesStart >= namesEnd)
        {
            throw new InvalidDataException("The sound.knzf filename footer is outside the container.");
        }

        string footer = Encoding.ASCII.GetString(container[namesStart..namesEnd]);
        if (!footer.EndsWith("\r\n", StringComparison.Ordinal))
        {
            throw new InvalidDataException("The sound.knzf filename footer is incomplete.");
        }

        string[] names = footer[..^2].Split("\r\n", StringSplitOptions.None);
        int soundCount = indexLength / EntrySize;
        if (names.Length != soundCount)
        {
            throw new InvalidDataException($"The sound.knzf index contains {soundCount} entries but lists {names.Length} names.");
        }

        var index = new Dictionary<string, (int Offset, int Length)>(soundCount, StringComparer.OrdinalIgnoreCase);
        int nextOffset = indexLength;
        for (int i = 0; i < soundCount; i++)
        {
            int entry = i * EntrySize;
            int offset = BinaryPrimitives.ReadInt32LittleEndian(container[entry..]);
            int length = BinaryPrimitives.ReadInt32LittleEndian(container[(entry + sizeof(int))..]);
            if (offset != nextOffset || length < 12 || length > namesStart - offset)
            {
                throw new InvalidDataException($"The sound.knzf entry {i + 1} has invalid boundaries.");
            }

            ReadOnlySpan<byte> wav = container.Slice(offset, length);
            if (!wav[..4].SequenceEqual("RIFF"u8) || !wav[8..12].SequenceEqual("WAVE"u8) ||
                BinaryPrimitives.ReadUInt32LittleEndian(wav[4..8]) != (uint)(length - 8))
            {
                throw new InvalidDataException($"The sound.knzf entry {i + 1} is not a complete WAV file.");
            }

            string name = names[i];
            if (!name.EndsWith(".wav", StringComparison.OrdinalIgnoreCase) || name.Length == 4 ||
                name[..^4].Any(value => !char.IsAsciiLetterOrDigit(value)) || !index.TryAdd(name, (offset, length)))
            {
                throw new InvalidDataException($"The sound.knzf entry {i + 1} has an invalid or duplicate name.");
            }

            nextOffset = offset + length;
        }

        if (nextOffset != namesStart)
        {
            throw new InvalidDataException("The sound.knzf audio does not end at the filename footer.");
        }

        return index;
    }
}

internal sealed class IzmoTypingSounds : IDisposable
{
    private const uint AsynchronousMemoryWithNoFallback = 0x0007;
    private readonly GCHandle[] waves = new GCHandle[3];
    private bool playing;

    internal IzmoTypingSounds(byte[] ordinary, byte[] space, byte[] enter)
    {
        try
        {
            waves[(int)IzmoTypingKey.Ordinary] = GCHandle.Alloc(ordinary, GCHandleType.Pinned);
            waves[(int)IzmoTypingKey.Space] = GCHandle.Alloc(space, GCHandleType.Pinned);
            waves[(int)IzmoTypingKey.Enter] = GCHandle.Alloc(enter, GCHandleType.Pinned);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    internal void Play(IzmoTypingKey key)
    {
        // WinMM needs the WAV memory to remain pinned after asynchronous playback starts.
        if (PlaySoundW(waves[(int)key].AddrOfPinnedObject(), IntPtr.Zero, AsynchronousMemoryWithNoFallback))
            playing = true;
    }

    internal void Stop()
    {
        if (!playing) return;
        PlaySoundW(IntPtr.Zero, IntPtr.Zero, 0);
        playing = false;
    }

    public void Dispose()
    {
        Stop();
        foreach (ref GCHandle wave in waves.AsSpan())
            if (wave.IsAllocated) wave.Free();
    }

    [DllImport("winmm.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PlaySoundW(IntPtr sound, IntPtr module, uint flags);
}
