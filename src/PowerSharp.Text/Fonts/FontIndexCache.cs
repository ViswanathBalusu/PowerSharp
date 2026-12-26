// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Primitives.IO;
using PowerSharp.Text.Fonts.Discovery;

namespace PowerSharp.Text.Fonts;

/// <summary>
/// Keeps what the font index knows about the faces of font files in a file of <see cref="FontSources.IndexCacheDirectory"/>, so that the next start
/// does not parse the fonts again (FR-LYT-045). Without that option nothing is read or written.
/// </summary>
/// <remarks>
/// <para>
/// Discovery lists the folders as always; only the parsing of a file is saved. A record counts when the path, the size, the time of the last write and
/// the SHA-256 hash of the first 64 KiB are those of the file. The hash is computed on every start: the directory of a font, which is at its start, has a
/// checksum of each table, so that a font that was replaced by one of the same size and time is noticed too. A file whose parsing reported something is not
/// kept, so that it reports the same again.
/// </para>
/// <para>
/// The file is data of unknown origin. It ends with a hash of its content and is used as a whole or not at all: a file that is too large, was written by
/// another version of the library or has a value that a font cannot have is ignored and written anew. Each set of sources has a file of its own. A
/// directory that cannot be read or written leaves the index in memory; nothing is thrown or reported.
/// </para>
/// </remarks>
internal sealed class FontIndexCache
{
    /// <summary>The extension of the index files.</summary>
    internal const string FileExtension = ".psfontindex";

    /// <summary>How much of the start of a font file is hashed.</summary>
    internal const int HashedBytes = 64 * 1024;

    /// <summary>The largest index file that is read or written: 20,000 files of a few KB, the most that discovery finds, are below it.</summary>
    internal const int MaxIndexBytes = 64 * 1024 * 1024;

    private const int FormatVersion = 1;

    // The least bytes of a file, a face and a name, which bound the numbers of them before memory is taken.
    private const int MinFileBytes = 4 + 8 + 8 + SHA256.HashSizeInBytes + 4;
    private const int MinFaceBytes = 16 * 4;
    private const int MinNameBytes = 6 * 4;

    private const FontEmbeddingPermissions AllPermissions = FontEmbeddingPermissions.Restricted | FontEmbeddingPermissions.PreviewAndPrint | FontEmbeddingPermissions.Editable
        | FontEmbeddingPermissions.NoSubsetting | FontEmbeddingPermissions.BitmapOnly;

    private const ColorGlyphFormats AllColorFormats = ColorGlyphFormats.ColrV0 | ColorGlyphFormats.ColrV1 | ColorGlyphFormats.Svg | ColorGlyphFormats.Sbix | ColorGlyphFormats.Cbdt;

    private static readonly string s_library = typeof(FontIndexCache).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? string.Empty;

    private readonly string _path;
    private readonly Dictionary<string, FileRecord> _known;
    private readonly List<FileRecord> _kept = [];
    private readonly byte[] _start = new byte[HashedBytes];
    private int _found;

    private FontIndexCache(string path, Dictionary<string, FileRecord> known)
    {
        _path = path;
        _known = known;
    }

    private sealed record FileRecord(string Path, long Length, long LastWriteTicks, byte[] StartHash, FontFaceFacts[] Faces);

    /// <summary>Gets the number of files whose record was used.</summary>
    internal int Found => _found;

    /// <summary>Opens the index of a set of sources.</summary>
    /// <param name="sources">The sources.</param>
    /// <returns>The index, which is empty when there is no usable file; <see langword="null"/> when the sources name no directory or an impossible one.</returns>
    internal static FontIndexCache? Open(FontSources sources)
    {
        if (sources.IndexCacheDirectory is not { } directory)
        {
            return null;
        }

        try
        {
            string path = Path.Combine(Path.GetFullPath(directory), GetFileName(sources));
            return new FontIndexCache(path, Read(path) ?? []);
        }
        catch (Exception exception) when (IsFileFailure(exception))
        {
            return null;
        }
    }

    /// <summary>Gets the name of the index file of a set of sources: a hash of its folders, its files and whether it has the system fonts.</summary>
    internal static string GetFileName(FontSources sources)
    {
        var key = new StringBuilder(sources.IncludeSystemFonts ? "system\n" : "\n");
        foreach (string folder in sources.Folders)
        {
            key.Append("folder ").Append(GetFullPath(folder)).Append('\n');
        }

        foreach (string file in sources.Files)
        {
            key.Append("file ").Append(GetFullPath(file)).Append('\n');
        }

        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(key.ToString()));
        return "fonts-" + Convert.ToHexStringLower(hash.AsSpan(0, 8)) + FileExtension;
    }

    /// <summary>Gets the faces of a file that has not changed since it was indexed.</summary>
    /// <param name="file">The file, as discovery sees it now.</param>
    /// <param name="blob">Reads the file.</param>
    /// <returns>The faces, or <see langword="null"/> when the file has to be parsed.</returns>
    internal FontFaceFacts[]? Find(FontFileEntry file, FontFileBlob blob)
    {
        if (!_known.TryGetValue(file.Path, out FileRecord? record)
            || record.Length != file.Length
            || record.LastWriteTicks != file.LastWriteTimeUtc.Ticks
            || HashStart(file, blob) is not { } hash
            || !hash.AsSpan().SequenceEqual(record.StartHash))
        {
            return null;
        }

        _found++;
        _kept.Add(record);
        return record.Faces;
    }

    /// <summary>Keeps the faces of a file that was parsed without a diagnostic.</summary>
    /// <param name="file">The file.</param>
    /// <param name="blob">Reads the file.</param>
    /// <param name="faces">Its faces.</param>
    internal void Keep(FontFileEntry file, FontFileBlob blob, FontFaceFacts[] faces)
    {
        if (HashStart(file, blob) is { } hash)
        {
            _kept.Add(new FileRecord(file.Path, file.Length, file.LastWriteTimeUtc.Ticks, hash, faces));
        }
    }

    /// <summary>Writes the index when it changed: with the files that were found or kept, and without those that are gone.</summary>
    internal void Save()
    {
        if (_found == _kept.Count && _found == _known.Count)
        {
            return;
        }

        byte[]? content = Write(_kept);
        if (content is null)
        {
            return;
        }

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            AtomicFileWriter.Write(_path, stream => stream.Write(content), CancellationToken.None);
        }
        catch (Exception exception) when (IsFileFailure(exception))
        {
            // The next start parses the fonts again.
        }
    }

    private static string GetFullPath(string path)
    {
        try
        {
            return Path.GetFullPath(path);
        }
        catch (Exception exception) when (IsFileFailure(exception))
        {
            return path;
        }
    }

    private static bool IsFileFailure(Exception exception)
    {
        return exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException;
    }

    private byte[]? HashStart(FontFileEntry file, FontFileBlob blob)
    {
        Span<byte> start = _start.AsSpan(0, (int)Math.Min(HashedBytes, file.Length));
        try
        {
            blob.Read(0, start);
            return SHA256.HashData(start);
        }
        catch (Exception exception) when (IsFileFailure(exception))
        {
            return null;
        }
    }

    // ------------------------------------------------------------------ the file

    private static Dictionary<string, FileRecord>? Read(string path)
    {
        if (!File.Exists(path))
        {
            return null;
        }

        byte[] content;
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, bufferSize: 0))
        {
            if (stream.Length is <= SHA256.HashSizeInBytes or > MaxIndexBytes)
            {
                return null;
            }

            content = new byte[(int)stream.Length];
            stream.ReadExactly(content);
        }

        return Parse(content);
    }

    /// <summary>Reads the content of an index file; <see langword="null"/> when anything in it is not as this version writes it.</summary>
    private static Dictionary<string, FileRecord>? Parse(ReadOnlySpan<byte> content)
    {
        ReadOnlySpan<byte> body = content[..^SHA256.HashSizeInBytes];
        Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
        SHA256.HashData(body, hash);
        if (!hash.SequenceEqual(content[body.Length..]))
        {
            return null;
        }

        var reader = new Reader(body);
        if (!reader.ReadBytes(Magic.Length).SequenceEqual(Magic) || reader.ReadInt32() != FormatVersion || reader.ReadString() != s_library)
        {
            return null;
        }

        int count = reader.ReadCount(MinFileBytes);
        var files = new Dictionary<string, FileRecord>(count, StringComparer.Ordinal);
        for (int i = 0; i < count; i++)
        {
            string? path = reader.ReadString();
            long length = reader.ReadInt64();
            long ticks = reader.ReadInt64();
            byte[] startHash = reader.ReadBytes(SHA256.HashSizeInBytes).ToArray();
            var faces = new FontFaceFacts[reader.ReadCount(MinFaceBytes)];
            for (int j = 0; j < faces.Length && !reader.IsFaulted; j++)
            {
                faces[j] = ReadFace(ref reader)!;
            }

            if (reader.IsFaulted || path is null || length < 0 || faces.Length == 0 || !files.TryAdd(path, new FileRecord(path, length, ticks, startHash, faces)))
            {
                return null;
            }
        }

        return reader.IsAtEnd ? files : null;
    }

    private static FontFaceFacts? ReadFace(ref Reader reader)
    {
        int faceIndex = reader.ReadInt32();
        string? family = reader.ReadString();
        string? typographicFamily = reader.ReadString();
        string? subfamily = reader.ReadString();
        string? fullName = reader.ReadString();
        string? postScriptName = reader.ReadString();
        int weight = reader.ReadInt32();
        var stretch = (FontFaceStretch)reader.ReadInt32();
        var slope = (FontFaceStyle)reader.ReadInt32();
        int flags = reader.ReadInt32();
        var outlines = (FontOutlineFormat)reader.ReadInt32();
        var permissions = (FontEmbeddingPermissions)reader.ReadInt32();
        int unitsPerEm = reader.ReadInt32();
        int glyphs = reader.ReadInt32();
        var colors = (ColorGlyphFormats)reader.ReadInt32();
        var names = new FontName[reader.ReadCount(MinNameBytes)];
        for (int i = 0; i < names.Length && !reader.IsFaulted; i++)
        {
            int nameId = reader.ReadInt32();
            int platform = reader.ReadInt32();
            int encoding = reader.ReadInt32();
            int language = reader.ReadInt32();
            string? tag = reader.ReadString();
            string? value = reader.ReadString();
            if (value is null || (nameId | platform | encoding | language) is < 0 or > ushort.MaxValue)
            {
                reader.Fail();
                return null;
            }

            names[i] = new FontName(nameId, platform, encoding, language, tag, value);
        }

        if (family is null || subfamily is null || fullName is null
            || faceIndex < 0
            || weight is < 0 or > ushort.MaxValue
            || !Enum.IsDefined(stretch)
            || !Enum.IsDefined(slope)
            || flags is < 0 or > 15
            || !Enum.IsDefined(outlines)
            || (permissions & ~AllPermissions) != 0
            || unitsPerEm is < 1 or > ushort.MaxValue
            || glyphs is < 0 or > ushort.MaxValue
            || (colors & ~AllColorFormats) != 0)
        {
            reader.Fail();
            return null;
        }

        return new FontFaceFacts
        {
            FaceIndex = faceIndex,
            FamilyName = family,
            TypographicFamilyName = typographicFamily,
            SubfamilyName = subfamily,
            FullName = fullName,
            PostScriptName = postScriptName,
            Names = names,
            Weight = weight,
            Stretch = stretch,
            Slope = slope,
            IsBold = (flags & 1) != 0,
            IsItalic = (flags & 2) != 0,
            IsSymbolFont = (flags & 4) != 0,
            HasMathTable = (flags & 8) != 0,
            OutlineFormat = outlines,
            EmbeddingPermissions = permissions,
            UnitsPerEm = unitsPerEm,
            GlyphCount = glyphs,
            ColorFormats = colors,
        };
    }

    /// <summary>Writes the content of an index file; <see langword="null"/> when it gets larger than one that is read.</summary>
    private static byte[]? Write(List<FileRecord> files)
    {
        var output = new ArrayBufferWriter<byte>(64 * 1024);
        output.Write(Magic);
        WriteInt32(output, FormatVersion);
        WriteString(output, s_library);
        WriteInt32(output, files.Count);
        foreach (FileRecord file in files)
        {
            WriteString(output, file.Path);
            WriteInt64(output, file.Length);
            WriteInt64(output, file.LastWriteTicks);
            output.Write(file.StartHash);
            WriteInt32(output, file.Faces.Length);
            foreach (FontFaceFacts face in file.Faces)
            {
                WriteFace(output, face);
            }

            if (output.WrittenCount > MaxIndexBytes - SHA256.HashSizeInBytes)
            {
                return null;
            }
        }

        return [.. output.WrittenSpan, .. SHA256.HashData(output.WrittenSpan)];
    }

    private static void WriteFace(ArrayBufferWriter<byte> output, FontFaceFacts face)
    {
        WriteInt32(output, face.FaceIndex);
        WriteString(output, face.FamilyName);
        WriteString(output, face.TypographicFamilyName);
        WriteString(output, face.SubfamilyName);
        WriteString(output, face.FullName);
        WriteString(output, face.PostScriptName);
        WriteInt32(output, face.Weight);
        WriteInt32(output, (int)face.Stretch);
        WriteInt32(output, (int)face.Slope);
        WriteInt32(output, (face.IsBold ? 1 : 0) | (face.IsItalic ? 2 : 0) | (face.IsSymbolFont ? 4 : 0) | (face.HasMathTable ? 8 : 0));
        WriteInt32(output, (int)face.OutlineFormat);
        WriteInt32(output, (int)face.EmbeddingPermissions);
        WriteInt32(output, face.UnitsPerEm);
        WriteInt32(output, face.GlyphCount);
        WriteInt32(output, (int)face.ColorFormats);
        WriteInt32(output, face.Names.Length);
        foreach (FontName name in face.Names)
        {
            WriteInt32(output, name.NameId);
            WriteInt32(output, name.PlatformId);
            WriteInt32(output, name.EncodingId);
            WriteInt32(output, name.LanguageId);
            WriteString(output, name.LanguageTag);
            WriteString(output, name.Value);
        }
    }

    private static ReadOnlySpan<byte> Magic => "PSFONTIX"u8;

    private static void WriteInt32(ArrayBufferWriter<byte> output, int value)
    {
        BinaryPrimitives.WriteInt32LittleEndian(output.GetSpan(sizeof(int)), value);
        output.Advance(sizeof(int));
    }

    private static void WriteInt64(ArrayBufferWriter<byte> output, long value)
    {
        BinaryPrimitives.WriteInt64LittleEndian(output.GetSpan(sizeof(long)), value);
        output.Advance(sizeof(long));
    }

    // The code units as they are: the names of a font can have lone surrogates, which UTF-8 would lose.
    private static void WriteString(ArrayBufferWriter<byte> output, string? value)
    {
        WriteInt32(output, value?.Length ?? -1);
        if (value is not null)
        {
            Span<byte> bytes = output.GetSpan(Math.Max(1, value.Length * sizeof(char)));
            for (int i = 0; i < value.Length; i++)
            {
                BinaryPrimitives.WriteUInt16LittleEndian(bytes[(i * sizeof(char))..], value[i]);
            }

            output.Advance(value.Length * sizeof(char));
        }
    }

    /// <summary>Reads values; one that is not there sets <see cref="IsFaulted"/> and gives zeros from then on.</summary>
    private ref struct Reader(ReadOnlySpan<byte> data)
    {
        private ReadOnlySpan<byte> _rest = data;

        internal bool IsFaulted { get; private set; }

        internal readonly bool IsAtEnd => _rest.IsEmpty && !IsFaulted;

        internal void Fail()
        {
            IsFaulted = true;
            _rest = default;
        }

        internal ReadOnlySpan<byte> ReadBytes(int count)
        {
            if (count > _rest.Length)
            {
                Fail();
                return default;
            }

            ReadOnlySpan<byte> bytes = _rest[..count];
            _rest = _rest[count..];
            return bytes;
        }

        internal int ReadInt32()
        {
            ReadOnlySpan<byte> bytes = ReadBytes(sizeof(int));
            return bytes.IsEmpty ? 0 : BinaryPrimitives.ReadInt32LittleEndian(bytes);
        }

        internal long ReadInt64()
        {
            ReadOnlySpan<byte> bytes = ReadBytes(sizeof(long));
            return bytes.IsEmpty ? 0 : BinaryPrimitives.ReadInt64LittleEndian(bytes);
        }

        /// <summary>Reads a number of things that take at least some bytes each, so that it cannot be larger than what the rest can hold.</summary>
        internal int ReadCount(int minBytes)
        {
            int count = ReadInt32();
            if (count < 0 || count > _rest.Length / minBytes)
            {
                Fail();
                return 0;
            }

            return count;
        }

        internal string? ReadString()
        {
            int length = ReadInt32();
            if (length == -1)
            {
                return null;
            }

            if (length < 0 || length > _rest.Length / sizeof(char))
            {
                Fail();
                return null;
            }

            return string.Create(length, ReadBytes(length * sizeof(char)), static (text, bytes) =>
            {
                for (int i = 0; i < text.Length; i++)
                {
                    text[i] = (char)BinaryPrimitives.ReadUInt16LittleEndian(bytes[(i * sizeof(char))..]);
                }
            });
        }
    }
}
