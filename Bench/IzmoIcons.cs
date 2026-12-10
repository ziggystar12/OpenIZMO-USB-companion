using System;
using System.Buffers.Binary;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Izmo.Bench;

internal static class IzmoIcons
{
    private static readonly IconResources HelloKittyIcons = new(
        "Hello Kitty.exe", 1_001_624, "AF4308D1BCDE5AB27EB2AB5EA571E34062DA05360D07B78C60A8CFC9D28756BF",
        0xE852C, [(0xE1CF0, 2216), (0xE2598, 3752)], 0xE6D32, 0x1126, 0);

    private static readonly IconResources StewieIcons = new(
        "Family Guy IZMO.exe", 909_824, "03BA6A35C4AE2771C9B703335AFAA940160CEC2CB68B6481581AD3BBF96CA389",
        0xD3A68, [(0xCC270, 2216)], 0xD01AA, 0x3226, 2);

    internal static (Icon Program, Icon Tray) Load(string archivePath, IzmoCharacter character)
    {
        IconResources resources = character switch
        {
            IzmoCharacter.HelloKitty => HelloKittyIcons,
            IzmoCharacter.Stewie => StewieIcons,
            _ => throw new ArgumentOutOfRangeException(nameof(character))
        };
        byte[] image = ReadExecutable(archivePath, resources);
        using var iconStream = new MemoryStream(ReadProgramIcon(image, resources), writable: false);
        using var original = new Icon(iconStream);
        var program = (Icon)original.Clone();
        try
        {
            return (program, ReadTrayIcon(image, resources));
        }
        catch
        {
            program.Dispose();
            throw;
        }
    }

    private static byte[] ReadExecutable(string archivePath, IconResources resources)
    {
        using ZipArchive archive = ZipFile.OpenRead(archivePath);
        ZipArchiveEntry? executable = null;
        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            if (!string.Equals(entry.FullName, resources.ExecutableName, StringComparison.OrdinalIgnoreCase))
                continue;
            if (executable is not null)
                throw new InvalidDataException("The original archive contains duplicate executables.");
            executable = entry;
        }

        if (executable is null || executable.Length != resources.ExecutableLength)
            throw new InvalidDataException($"The ZIP does not contain the expected {resources.ExecutableName}.");

        byte[] image = new byte[resources.ExecutableLength];
        using Stream input = executable.Open();
        input.ReadExactly(image);
        if (input.ReadByte() != -1 || Convert.ToHexString(SHA256.HashData(image)) != resources.ExecutableHash)
            throw new InvalidDataException($"The {resources.ExecutableName} version does not match the original icon resources.");
        return image;
    }

    private static byte[] ReadProgramIcon(byte[] image, IconResources resources)
    {
        const int iconHeaderLength = 6;
        const int groupEntryLength = 14;
        const int iconEntryLength = 16;
        int imageCount = resources.MainIconImages.Length;
        int dataOffset = iconHeaderLength + imageCount * iconEntryLength;
        ReadOnlySpan<byte> group = image.AsSpan(resources.MainIconGroupOffset, iconHeaderLength + imageCount * groupEntryLength);
        var icon = new byte[dataOffset + resources.MainIconImages.Sum(frame => frame.Length)];
        group[..iconHeaderLength].CopyTo(icon);
        for (int index = 0; index < imageCount; index++)
        {
            // ICO directory entries use file offsets in place of resource IDs.
            int entryOffset = iconHeaderLength + index * iconEntryLength;
            group.Slice(iconHeaderLength + index * groupEntryLength, 12).CopyTo(icon.AsSpan(entryOffset));
            BinaryPrimitives.WriteUInt32LittleEndian(icon.AsSpan(entryOffset + 12), (uint)dataOffset);
            var (offset, length) = resources.MainIconImages[index];
            image.AsSpan(offset, length).CopyTo(icon.AsSpan(dataOffset));
            dataOffset += length;
        }

        return icon;
    }

    private static Icon ReadTrayIcon(byte[] image, IconResources resources)
    {
        // Form1.TrayIcon1 uses ImageList1. The DFM stores a native image-list stream.
        byte[] trayImages = image.AsSpan(resources.TrayOffset, resources.TrayLength).ToArray();
        IntPtr stream = SHCreateMemStream(trayImages, (uint)trayImages.Length);
        if (stream == IntPtr.Zero)
            throw new InvalidDataException("Windows could not open the original tray icon stream.");

        try
        {
            IntPtr images = ImageList_Read(stream);
            if (images == IntPtr.Zero)
                throw new InvalidDataException("Windows could not decode the original tray icon stream.");

            try
            {
                IntPtr handle = ImageList_GetIcon(images, resources.TrayIconIndex, 1);
                if (handle == IntPtr.Zero)
                    throw new InvalidDataException("The original tray icon was missing from its image list.");

                try
                {
                    using Icon icon = Icon.FromHandle(handle);
                    return (Icon)icon.Clone();
                }
                finally
                {
                    DestroyIcon(handle);
                }
            }
            finally
            {
                ImageList_Destroy(images);
            }
        }
        finally
        {
            Marshal.Release(stream);
        }
    }

    [DllImport("shlwapi.dll", ExactSpelling = true)]
    private static extern IntPtr SHCreateMemStream(byte[] initialData, uint size);

    [DllImport("comctl32.dll", ExactSpelling = true)]
    private static extern IntPtr ImageList_Read(IntPtr stream);

    [DllImport("comctl32.dll", ExactSpelling = true)]
    private static extern IntPtr ImageList_GetIcon(IntPtr imageList, int index, uint drawingFlags);

    [DllImport("comctl32.dll", ExactSpelling = true)]
    private static extern bool ImageList_Destroy(IntPtr imageList);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern bool DestroyIcon(IntPtr icon);

    private sealed record IconResources(
        string ExecutableName,
        int ExecutableLength,
        string ExecutableHash,
        int MainIconGroupOffset,
        (int Offset, int Length)[] MainIconImages,
        int TrayOffset,
        int TrayLength,
        int TrayIconIndex);
}
