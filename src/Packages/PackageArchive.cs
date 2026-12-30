// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Text;
using GlieseOS.Storage;

namespace GlieseOS.Packages;

/// <summary>
/// A package as it travels and as the device keeps it: one file (<c>TaskManager.pkg</c>), a
/// zip archive with the package's files at its root, as Aura's packages are. The files are
/// stored in it as they are, not compressed: the kernel has nothing to inflate them with.
/// <para>
/// An archive comes from a server or from a disk, and nothing of it is taken on its word:
/// every place and every size it gives is checked against the bytes there are before a byte
/// is read, each file against the CRC-32 the archive keeps of it, and a name is one name
/// (<see cref="FilePath.IsName"/>), with no folder in it.
/// </para>
/// </summary>
internal sealed class PackageArchive
{
    /// <summary>The most files a package holds.</summary>
    public const int MaxFiles = 32;

    // The record that ends an archive, and where its fields are.
    private const uint EndSignature = 0x06054B50;
    private const int EndSize = 22;
    private const int EndDiskOffset = 4;
    private const int EndCountOnDiskOffset = 8;
    private const int EndCountOffset = 10;
    private const int EndDirectorySizeOffset = 12;
    private const int EndDirectoryOffset = 16;

    /// <summary>The longest comment an archive ends with: the end record is looked for no further back.</summary>
    private const int MaxComment = ushort.MaxValue;

    // The entry of a file in the archive's directory.
    private const uint EntrySignature = 0x02014B50;
    private const int EntrySize = 46;
    private const int EntryFlagsOffset = 8;
    private const int EntryMethodOffset = 10;
    private const int EntryCrcOffset = 16;
    private const int EntryPackedSizeOffset = 20;
    private const int EntrySizeOffset = 24;
    private const int EntryNameLengthOffset = 28;
    private const int EntryExtraLengthOffset = 30;
    private const int EntryCommentLengthOffset = 32;
    private const int EntryFileOffset = 42;

    // What comes before a file's bytes.
    private const uint FileSignature = 0x04034B50;
    private const int FileHeaderSize = 30;
    private const int FileNameLengthOffset = 26;
    private const int FileExtraLengthOffset = 28;

    /// <summary>The bit of an entry's flags that says its file is encrypted.</summary>
    private const int EncryptedFlag = 1;

    /// <summary>The method of a file that is stored as it is.</summary>
    private const int StoredMethod = 0;

    /// <summary>What a count or a place holds when the real one is in a zip64 record, which a package has no use for.</summary>
    private const uint Zip64Marker = uint.MaxValue;

    private readonly byte[] _bytes;

    /// <summary>Where each file's bytes are in the archive, by the file's name.</summary>
    private readonly Dictionary<string, Range> _files;

    /// <summary>The names of the archive's files, in the order of its directory.</summary>
    public IReadOnlyList<string> Files { get; }

    /// <summary>The archive's size, in bytes.</summary>
    public int Size => _bytes.Length;

    private PackageArchive(byte[] bytes, Dictionary<string, Range> files, List<string> names)
    {
        _bytes = bytes;
        _files = files;
        Files = names;
    }

    /// <summary>Reads an archive's directory, and checks each of its files.</summary>
    /// <param name="bytes">The archive, which is kept: the files are read from it.</param>
    /// <exception cref="InvalidDataException">The bytes are no package the device reads: the message says why.</exception>
    public static PackageArchive Parse(byte[] bytes)
    {
        ReadOnlySpan<byte> archive = bytes;
        int end = FindEnd(archive);
        ReadOnlySpan<byte> record = archive.Slice(end, EndSize);

        int count = BinaryPrimitives.ReadUInt16LittleEndian(record[EndCountOffset..]);
        uint directorySize = BinaryPrimitives.ReadUInt32LittleEndian(record[EndDirectorySizeOffset..]);
        uint directory = BinaryPrimitives.ReadUInt32LittleEndian(record[EndDirectoryOffset..]);
        if (BinaryPrimitives.ReadUInt32LittleEndian(record[EndDiskOffset..]) != 0
            || BinaryPrimitives.ReadUInt16LittleEndian(record[EndCountOnDiskOffset..]) != count)
        {
            throw new InvalidDataException("The archive is one part of several.");
        }

        if (count == ushort.MaxValue || directorySize == Zip64Marker || directory == Zip64Marker)
        {
            throw new InvalidDataException("The archive is in the zip64 format, which a package has no use for.");
        }

        if (count == 0)
        {
            throw new InvalidDataException("The archive holds no file.");
        }

        if (count > MaxFiles)
        {
            throw new InvalidDataException($"The archive holds {count} files, and a package holds {MaxFiles} at most.");
        }

        if ((long)directory + directorySize > end)
        {
            throw new InvalidDataException("The archive's directory is not inside it.");
        }

        Dictionary<string, Range> files = [];
        List<string> names = [];
        int position = (int)directory;
        int directoryEnd = position + (int)directorySize;
        for (int i = 0; i < count; i++)
        {
            if (directoryEnd - position < EntrySize
                || BinaryPrimitives.ReadUInt32LittleEndian(archive[position..]) != EntrySignature)
            {
                throw new InvalidDataException("The archive's directory is cut short.");
            }

            ReadOnlySpan<byte> entry = archive.Slice(position, EntrySize);
            int nameLength = BinaryPrimitives.ReadUInt16LittleEndian(entry[EntryNameLengthOffset..]);
            int next = position + EntrySize + nameLength
                + BinaryPrimitives.ReadUInt16LittleEndian(entry[EntryExtraLengthOffset..])
                + BinaryPrimitives.ReadUInt16LittleEndian(entry[EntryCommentLengthOffset..]);
            if (next > directoryEnd)
            {
                throw new InvalidDataException("The archive's directory is cut short.");
            }

            string name = Encoding.UTF8.GetString(archive.Slice(position + EntrySize, nameLength));
            if (!FilePath.IsName(name))
            {
                throw new InvalidDataException($"'{name}' is not the name of a file: a package's files are at its root.");
            }

            if (!files.TryAdd(name, FileRange(archive, entry, name, (int)directory)))
            {
                throw new InvalidDataException($"The archive holds two files named '{name}'.");
            }

            names.Add(name);
            position = next;
        }

        return new PackageArchive(bytes, files, names);
    }

    /// <summary>Whether the archive holds a file of that name.</summary>
    public bool Contains(string file)
    {
        return _files.ContainsKey(file);
    }

    /// <summary>The bytes of a file, in an array of their own.</summary>
    /// <exception cref="FileNotFoundException">The archive holds no file of that name.</exception>
    public byte[] Read(string file)
    {
        if (!_files.TryGetValue(file, out Range range))
        {
            throw new FileNotFoundException($"The package holds no file named '{file}'.", file);
        }

        return _bytes[range];
    }

    /// <summary>
    /// Where the end record is: the last 22 bytes of an archive with no comment, further back
    /// with one.
    /// </summary>
    private static int FindEnd(ReadOnlySpan<byte> archive)
    {
        int last = archive.Length - EndSize;
        int first = Math.Max(0, last - MaxComment);
        for (int position = last; position >= first; position--)
        {
            if (BinaryPrimitives.ReadUInt32LittleEndian(archive[position..]) == EndSignature)
            {
                return position;
            }
        }

        throw new InvalidDataException("The file is not a zip archive.");
    }

    /// <summary>Where the bytes of a file are, from its entry in the directory, once they are checked.</summary>
    /// <param name="directory">Where the archive's directory starts: a file ends before it.</param>
    private static Range FileRange(ReadOnlySpan<byte> archive, ReadOnlySpan<byte> entry, string name, int directory)
    {
        if ((BinaryPrimitives.ReadUInt16LittleEndian(entry[EntryFlagsOffset..]) & EncryptedFlag) != 0)
        {
            throw new InvalidDataException($"'{name}' is encrypted.");
        }

        if (BinaryPrimitives.ReadUInt16LittleEndian(entry[EntryMethodOffset..]) != StoredMethod)
        {
            throw new InvalidDataException($"'{name}' is compressed, and the device reads a package whose files are stored as they are.");
        }

        uint size = BinaryPrimitives.ReadUInt32LittleEndian(entry[EntrySizeOffset..]);
        uint header = BinaryPrimitives.ReadUInt32LittleEndian(entry[EntryFileOffset..]);
        if (size != BinaryPrimitives.ReadUInt32LittleEndian(entry[EntryPackedSizeOffset..])
            || (long)header + FileHeaderSize > directory
            || BinaryPrimitives.ReadUInt32LittleEndian(archive[(int)header..]) != FileSignature)
        {
            throw new InvalidDataException($"'{name}' is not where the archive's directory says.");
        }

        // The header before a file has a name and an extra field of its own lengths.
        ReadOnlySpan<byte> fileHeader = archive.Slice((int)header, FileHeaderSize);
        long start = (long)header + FileHeaderSize
            + BinaryPrimitives.ReadUInt16LittleEndian(fileHeader[FileNameLengthOffset..])
            + BinaryPrimitives.ReadUInt16LittleEndian(fileHeader[FileExtraLengthOffset..]);
        if (start + size > directory)
        {
            throw new InvalidDataException($"'{name}' is not where the archive's directory says.");
        }

        Range range = new((int)start, (int)(start + size));
        if (Crc32.Of(archive[range]) != BinaryPrimitives.ReadUInt32LittleEndian(entry[EntryCrcOffset..]))
        {
            throw new InvalidDataException($"'{name}' is damaged: it is not the file the archive was made with.");
        }

        return range;
    }
}
