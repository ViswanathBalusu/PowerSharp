// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using PowerSharp.Formats.Odf.Crypto;
using PowerSharp.Formats.Odf.Flat;
using PowerSharp.Formats.Odf.Manifest;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Formats.Odf.Writer;

/// <summary>
/// The paths that the ODP writer gives to the files of a package (FR-ODP-012): <c>Pictures/&lt;first 16 hex digits of SHA-256&gt;.&lt;ext&gt;</c>,
/// <c>Media/&lt;hash&gt;.&lt;ext&gt;</c>, <c>Object &lt;n&gt;/</c> and <c>ObjectReplacements/Object &lt;n&gt;</c>, numbered from 1 in document order.
/// </summary>
/// <remarks>
/// The hash is the id of the content (<see cref="BlobId"/>), so equal content gets one path and the same deck gets the same paths on every save.
/// Pictures use the extension that <see cref="FlatOdfResourceNames"/> reads from the first bytes of the content, as the flat writer does. A clash
/// of two different contents on the 16 digits is resolved by the caller with more digits.
/// </remarks>
internal static class OdfPackageNames
{
    /// <summary>The number of hexadecimal digits of the hash in a path.</summary>
    public const int HashDigits = FlatOdfResourceNames.HashDigits;

    /// <summary>Gives the path of a picture.</summary>
    /// <param name="id">The id of the content.</param>
    /// <param name="prefix">The first bytes of the content, which name the extension.</param>
    /// <param name="digits">The number of hexadecimal digits of the hash: <see cref="HashDigits"/>, or more after a clash.</param>
    /// <returns>The path, for example <c>Pictures/0123456789abcdef.png</c>.</returns>
    public static string PicturePath(BlobId id, ReadOnlySpan<byte> prefix, int digits = HashDigits)
    {
        return FlatOdfResourceNames.FilePath(FlatResourceKind.Picture, id, prefix, digits);
    }

    /// <summary>Gives the path of an embedded font.</summary>
    /// <param name="id">The id of the content.</param>
    /// <param name="prefix">The first bytes of the content, which name the extension.</param>
    /// <param name="digits">The number of hexadecimal digits of the hash.</param>
    /// <returns>The path, for example <c>Fonts/0123456789abcdef.ttf</c>.</returns>
    public static string FontPath(BlobId id, ReadOnlySpan<byte> prefix, int digits = HashDigits)
    {
        return FlatOdfResourceNames.FilePath(FlatResourceKind.Font, id, prefix, digits);
    }

    /// <summary>Gives the path of an audio or video file.</summary>
    /// <param name="id">The id of the content.</param>
    /// <param name="extension">The extension without a dot, lowercase letters and digits.</param>
    /// <param name="digits">The number of hexadecimal digits of the hash.</param>
    /// <returns>The path, for example <c>Media/0123456789abcdef.mp4</c>.</returns>
    /// <exception cref="ArgumentException"><paramref name="extension"/> is empty or has a character other than a lowercase ASCII letter or digit.</exception>
    public static string MediaPath(BlobId id, string extension, int digits = HashDigits)
    {
        ArgumentNullException.ThrowIfNull(extension);
        if (extension.Length == 0 || !IsLowerAlphanumeric(extension))
        {
            throw new ArgumentException("The extension must be lowercase ASCII letters and digits.", nameof(extension));
        }

        return "Media/" + id.ToHexPrefix(digits) + "." + extension;
    }

    /// <summary>Gives the directory of an embedded object (a chart or other subdocument), with its trailing slash.</summary>
    /// <param name="number">The number of the object in the document, from 1.</param>
    /// <returns>The directory, <c>Object 1/</c> and so on.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="number"/> is less than 1.</exception>
    public static string ObjectDirectory(int number)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(number, 1);
        return FlatOdfResourceNames.ObjectPath(number) + "/";
    }

    /// <summary>Gives the path of the replacement image of an object.</summary>
    /// <param name="number">The number of the object in the document, from 1.</param>
    /// <returns>The path, <c>ObjectReplacements/Object 1</c> and so on.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="number"/> is less than 1.</exception>
    public static string ObjectReplacementPath(int number)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(number, 1);
        return "ObjectReplacements/" + FlatOdfResourceNames.ObjectPath(number);
    }

    private static bool IsLowerAlphanumeric(string text)
    {
        foreach (char c in text)
        {
            if (c is not (>= 'a' and <= 'z') and not (>= '0' and <= '9'))
            {
                return false;
            }
        }

        return true;
    }
}

/// <summary>
/// Writes an ODP or OTP package: the ZIP archive with <c>mimetype</c>, <c>META-INF/manifest.xml</c>, the four core parts and the resources, in a
/// deterministic order and with deterministic names (OASIS ODF 1.4 Part 2 section 3; FR-ODP-010, FR-ODP-011, FR-ODP-370, FR-ODP-394).
/// </summary>
/// <remarks>
/// <para>
/// A writer is made for one package. The caller sets the four core parts (<see cref="SetPart"/>), adds the files (<see cref="AddFile"/>) and the
/// directories that the manifest lists (<see cref="AddDirectory"/>), and calls <see cref="Write"/> once. Nothing is written before all of that is
/// checked: the paths, the duplicates and the encryption data.
/// </para>
/// <para>
/// The entries are written in this order, whatever the order of the calls (FR-ODP-010):
/// </para>
/// <list type="number">
/// <item><description><c>mimetype</c>: the media type of the package without a line break, stored, with its sizes and CRC in the local header and no extra field (the deterministic ZIP writer writes the first stored entry of that name so).</description></item>
/// <item><description><c>META-INF/manifest.xml</c>.</description></item>
/// <item><description><c>content.xml</c>, <c>styles.xml</c>, <c>meta.xml</c> and <c>settings.xml</c>, with <c>office:version</c> of the written edition and the namespaces that each uses (<see cref="OdfXmlPartWriter"/>).</description></item>
/// <item><description>The files, sorted by path, ordinally (so <c>Object 1/content.xml</c> follows <c>Fonts/</c> and <c>META-INF/</c> files and precedes <c>Pictures/</c>).</description></item>
/// </list>
/// <para>
/// The manifest (FR-ODP-011) lists the root entry with the media type and <c>manifest:version</c>, the four core parts as <c>text/xml</c>, then every
/// file and directory sorted by path, each with its media type and, for an encrypted file, its <c>manifest:size</c> and
/// <c>manifest:encryption-data</c>. Files below <c>META-INF/</c> (the signature files) are written to the archive and are not listed, as the format
/// keeps them out of the manifest (the reader treats them alike). A directory is listed and gets no ZIP entry, as LibreOffice does not write folder
/// items. Compression follows the media type: already-compressed media types are stored, everything else is deflated at the default level; a file
/// that comes with encryption data holds the deflated and encrypted bytes already and is stored. The ZIP timestamps and the other header fields are
/// those of <see cref="DeterministicZipWriter"/>, which depend on the options alone.
/// </para>
/// <para>
/// Without an encryptor the writer does not encrypt: the manifest and the compression decision carry the encryption data of the files that it is
/// given (<see cref="AddFile"/>). With one (<see cref="SetEncryption"/>, FR-ODP-346) <see cref="Write"/> first encrypts every entry that the package
/// encrypts, the four core parts and the files that came without encryption data, through <see cref="OdfEntryEncryptor.EncryptAll"/> (so the keys
/// are derived in parallel where threads exist), lists them in the manifest with their sizes and encryption data, and stores their ciphertext in the
/// archive; <c>mimetype</c>, the manifest and the files below <c>META-INF/</c> stay in clear text, and the thumbnail is left out of the archive and
/// the manifest unless the options encrypt it. The ciphertext lives in the blob store of the encryptor, so the caller keeps the store until the
/// package is written. A writer belongs to one save: the archive begins the writing phase of the operation scope, so a scope takes one package, as it takes one OPC save. The writer is not thread-safe.
/// </para>
/// </remarks>
internal sealed class OdfPackageWriter
{
    private const string MimetypeName = OdfFormatDetection.MimetypeEntryName;
    private const string ManifestName = OdfFormatDetection.ManifestEntryName;
    private const string MetaInfPrefix = "META-INF/";
    private const string XmlMediaType = "text/xml";
    private const int CopyBufferLength = 64 * 1024;

    private static readonly OdfRootKind[] s_coreOrder = [OdfRootKind.Content, OdfRootKind.Styles, OdfRootKind.Meta, OdfRootKind.Settings];

    private readonly OdfVersion _version;
    private readonly string _mediaType;
    private readonly OperationScope _scope;
    private readonly ZipWriteOptions _zipOptions;
    private readonly PartSource?[] _parts = new PartSource?[s_coreOrder.Length];
    private readonly List<PackageFile> _files = [];
    private readonly HashSet<string> _paths = new(StringComparer.OrdinalIgnoreCase);
    private OdfEntryEncryptor? _encryptor;

    /// <summary>Initializes a writer for one package.</summary>
    /// <param name="version">The edition of ODF to write.</param>
    /// <param name="template">Whether the package is a presentation template (OTP) and not a presentation (ODP).</param>
    /// <param name="scope">The operation scope: limits, diagnostics, cancellation, buffers.</param>
    /// <param name="zipOptions">The options of the ZIP archive, or <see langword="null"/> for <see cref="ZipWriteOptions.Default"/> (level 6, the fixed 1980 timestamp).</param>
    /// <exception cref="ArgumentNullException"><paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="version"/> is not a member of <see cref="OdfVersion"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="zipOptions"/> is invalid.</exception>
    public OdfPackageWriter(OdfVersion version, bool template, OperationScope scope, ZipWriteOptions? zipOptions = null)
    {
        ArgumentNullException.ThrowIfNull(scope);
        _ = OdfXmlPartWriter.VersionText(version);
        _version = version;
        _mediaType = template ? OdfFormatDetection.PresentationTemplateMediaType : OdfFormatDetection.PresentationMediaType;
        _scope = scope;
        _zipOptions = zipOptions ?? ZipWriteOptions.Default;
        _zipOptions.Validate();
        _ = _paths.Add(MimetypeName);
        _ = _paths.Add(ManifestName);
        foreach (OdfRootKind kind in s_coreOrder)
        {
            _ = _paths.Add(OdfXmlPartWriter.PartName(kind));
        }
    }

    /// <summary>Gets the edition of ODF that the package is written for.</summary>
    public OdfVersion Version => _version;

    /// <summary>Gets the media type of the package: the content of <c>mimetype</c> and of the root entry of the manifest.</summary>
    public string MediaType => _mediaType;

    /// <summary>Sets one of the four core parts. A second call for the same kind replaces the first.</summary>
    /// <param name="kind">The part.</param>
    /// <param name="writeChildren">Writes the children of the root element of the part (see <see cref="OdfXmlPartWriter.Write"/>); it is called once, by <see cref="Write"/>.</param>
    /// <param name="alsoDeclare">Namespaces to declare although no element or attribute name uses them, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writeChildren"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a member of <see cref="OdfRootKind"/>.</exception>
    public void SetPart(OdfRootKind kind, Action<XmlWriter> writeChildren, IReadOnlyCollection<OdfNamespace>? alsoDeclare = null)
    {
        ArgumentNullException.ThrowIfNull(writeChildren);
        _ = OdfXmlPartWriter.PartName(kind);
        _parts[(int)kind] = new PartSource(writeChildren, alsoDeclare);
    }

    /// <summary>Adds a file of the package: a picture, media file, font, replacement image, thumbnail, preserved file or file of a subdocument.</summary>
    /// <param name="path">The path in the archive, as the manifest spells it: no leading slash, <c>/</c> as separator, no empty, <c>.</c> or <c>..</c> segment, no control character.</param>
    /// <param name="mediaType">The media type for <c>manifest:media-type</c> and the compression decision; empty when it is not known.</param>
    /// <param name="source">The content; it is read when <see cref="Write"/> runs and must stay readable until then.</param>
    /// <param name="encryption">The encryption data when <paramref name="source"/> holds the deflated and encrypted bytes of the file, or <see langword="null"/>.</param>
    /// <param name="size">The size of the file before it was deflated and encrypted, required with <paramref name="encryption"/> (<c>manifest:size</c>), otherwise ignored.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/>, <paramref name="mediaType"/> or <paramref name="source"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// The path is not valid, is reserved (<c>mimetype</c>, the manifest, a core part of the package) or repeats one, ignoring the case of ASCII
    /// letters; or <paramref name="encryption"/> is given without <paramref name="size"/>.
    /// </exception>
    public void AddFile(string path, string mediaType, IBlobSource source, OdfEncryptionData? encryption = null, long? size = null)
    {
        ArgumentNullException.ThrowIfNull(mediaType);
        ArgumentNullException.ThrowIfNull(source);
        CheckPath(path, directory: false);
        if (encryption is not null && size is null)
        {
            throw new ArgumentException("An encrypted file needs its size for manifest:size.", nameof(size));
        }

        if (!_paths.Add(path))
        {
            throw new ArgumentException("The package already has an entry named " + path + ".", nameof(path));
        }

        _files.Add(new PackageFile(path, mediaType, source, encryption, encryption is null ? null : size));
    }

    /// <summary>Adds a directory that the manifest lists, such as the directory of a chart (<c>Object 1/</c>, with its media type) or a preserved one (<c>Configurations2/</c>). No ZIP entry is written for it.</summary>
    /// <param name="path">The path with its trailing slash, under the same rules as the path of a file.</param>
    /// <param name="mediaType">The media type for <c>manifest:media-type</c>: that of the subdocument, or empty.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> or <paramref name="mediaType"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The path is not valid or repeats one.</exception>
    public void AddDirectory(string path, string mediaType)
    {
        ArgumentNullException.ThrowIfNull(mediaType);
        CheckPath(path, directory: true);
        if (!_paths.Add(path))
        {
            throw new ArgumentException("The package already has an entry named " + path + ".", nameof(path));
        }

        _files.Add(new PackageFile(path, mediaType, null, null, null));
    }

    /// <summary>Makes the writer encrypt the package with an encryptor (FR-ODP-346), or, with <see langword="null"/>, writes it as it is given again.</summary>
    /// <param name="encryptor">The encryptor of the save, which the caller disposes after the package was written, or <see langword="null"/>.</param>
    public void SetEncryption(OdfEntryEncryptor? encryptor)
    {
        _encryptor = encryptor;
    }

    /// <summary>
    /// Gives the entries of the manifest that <see cref="Write"/> writes below the root: the core parts, then files and directories by path. The
    /// entries that an encryptor (<see cref="SetEncryption"/>) encrypts carry their size and encryption data only in the manifest that
    /// <see cref="Write"/> writes, which knows the salts, the IVs and the checksums; the thumbnail that the encryptor leaves out is not listed.
    /// </summary>
    /// <returns>The entries in manifest order, without the root entry.</returns>
    public IReadOnlyList<ManifestEntry> GetManifestEntries()
    {
        return BuildManifest(null);
    }

    private List<ManifestEntry> BuildManifest(Dictionary<string, OdfEncryptedEntry>? encrypted)
    {
        var entries = new List<ManifestEntry>(s_coreOrder.Length + _files.Count);
        foreach (OdfRootKind kind in s_coreOrder)
        {
            string name = OdfXmlPartWriter.PartName(kind);
            entries.Add(encrypted is not null && encrypted.TryGetValue(name, out OdfEncryptedEntry? part)
                ? new ManifestEntry(name, XmlMediaType, Size: part.Size, Encryption: part.Data)
                : new ManifestEntry(name, XmlMediaType));
        }

        foreach (PackageFile file in Sorted())
        {
            if (file.Path.StartsWith(MetaInfPrefix, StringComparison.Ordinal) || IsOmitted(file))
            {
                continue;
            }

            entries.Add(encrypted is not null && encrypted.TryGetValue(file.Path, out OdfEncryptedEntry? entry)
                ? new ManifestEntry(file.Path, file.MediaType, Size: entry.Size, Encryption: entry.Data)
                : new ManifestEntry(file.Path, file.MediaType, Size: file.Size, Encryption: file.Encryption));
        }

        return entries;
    }

    // The thumbnail of an encrypting save is left out unless the options encrypt it (FR-ODP-346).
    private bool IsOmitted(PackageFile file)
    {
        return _encryptor is { } encryptor && file.Source is not null && encryptor.IsOmitted(file.Path);
    }

    /// <summary>Writes the package as a ZIP archive, from the current position of the stream, and finishes it. The stream need not be seekable and is neither closed nor flushed beyond the archive.</summary>
    /// <param name="output">The writable stream.</param>
    /// <exception cref="ArgumentNullException"><paramref name="output"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="output"/> is not writable.</exception>
    /// <exception cref="InvalidOperationException">A core part was not set.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">A part exceeds an XML limit, or an entry exceeds a limit of the archive (PS0511, PS0620).</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    public void Write(Stream output)
    {
        ArgumentNullException.ThrowIfNull(output);
        foreach (OdfRootKind kind in s_coreOrder)
        {
            if (_parts[(int)kind] is null)
            {
                throw new InvalidOperationException("The core part " + OdfXmlPartWriter.PartName(kind) + " was not set.");
            }
        }

        Dictionary<string, OdfEncryptedEntry>? encrypted = _encryptor is null ? null : EncryptEntries(_encryptor);
        List<ManifestEntry> manifest = BuildManifest(encrypted);
        using var zip = new DeterministicZipWriter(output, _zipOptions, _scope);
        WriteMimetype(zip);
        using (Stream entry = zip.CreateEntry(ManifestName, EntryCompression.Default, XmlMediaType))
        {
            ManifestWriter.Write(entry, _version, _mediaType, manifest, _encryptor?.EncryptedKeys);
        }

        using RentedBuffer<byte> buffer = _scope.Buffers.Rent<byte>(CopyBufferLength);
        foreach (OdfRootKind kind in s_coreOrder)
        {
            string name = OdfXmlPartWriter.PartName(kind);
            if (encrypted is not null)
            {
                WriteContent(zip, name, XmlMediaType, encrypted[name].Ciphertext, stored: true, buffer);
                continue;
            }

            PartSource part = _parts[(int)kind]!;
            using Stream entry = zip.CreateEntry(name, EntryCompression.Default, XmlMediaType);
            OdfXmlPartWriter.Write(entry, kind, _version, part.WriteChildren, _scope, part.AlsoDeclare);
        }

        foreach (PackageFile file in Sorted())
        {
            if (file.Source is null || IsOmitted(file))
            {
                continue;
            }

            if (encrypted is not null && encrypted.TryGetValue(file.Path, out OdfEncryptedEntry? entry))
            {
                WriteContent(zip, file.Path, file.MediaType, entry.Ciphertext, stored: true, buffer);
            }
            else
            {
                WriteContent(zip, file.Path, file.MediaType, file.Source, stored: file.Encryption is not null, buffer);
            }
        }

        zip.Finish();
    }

    // Encrypts the core parts and the files that came as plaintext, all in one call so that the encryptor draws the random values in the order of
    // this list (the core parts, then the files by path) and derives the keys in parallel.
    private Dictionary<string, OdfEncryptedEntry> EncryptEntries(OdfEntryEncryptor encryptor)
    {
        var inputs = new List<OdfEntryInput>(s_coreOrder.Length + _files.Count);
        var serialized = new List<byte[]>(s_coreOrder.Length);
        try
        {
            foreach (OdfRootKind kind in s_coreOrder)
            {
                PartSource part = _parts[(int)kind]!;
                using var buffer = new MemoryStream();
                OdfXmlPartWriter.Write(buffer, kind, _version, part.WriteChildren, _scope, part.AlsoDeclare);
                byte[] bytes = buffer.ToArray();
                CryptographicOperations.ZeroMemory(buffer.GetBuffer());
                serialized.Add(bytes);
                inputs.Add(new OdfEntryInput(OdfXmlPartWriter.PartName(kind), new MemorySource(bytes)));
            }

            foreach (PackageFile file in Sorted())
            {
                if (file.Source is not null && file.Encryption is null && !IsOmitted(file) && OdfEntryEncryptor.IsEncrypted(file.Path))
                {
                    inputs.Add(new OdfEntryInput(file.Path, file.Source));
                }
            }

            IReadOnlyList<OdfEncryptedEntry> entries = encryptor.EncryptAll(inputs);
            var byPath = new Dictionary<string, OdfEncryptedEntry>(entries.Count, StringComparer.Ordinal);
            foreach (OdfEncryptedEntry entry in entries)
            {
                byPath.Add(entry.Path, entry);
            }

            return byPath;
        }
        finally
        {
            // The plaintext of the core parts is the text of the presentation; it does not outlive the encryption.
            foreach (byte[] bytes in serialized)
            {
                CryptographicOperations.ZeroMemory(bytes);
            }
        }
    }

    private void WriteMimetype(DeterministicZipWriter zip)
    {
        using Stream entry = zip.CreateEntry(MimetypeName, EntryCompression.Store);
        entry.Write(Encoding.ASCII.GetBytes(_mediaType));
    }

    private static void WriteContent(DeterministicZipWriter zip, string path, string mediaType, IBlobSource content, bool stored, RentedBuffer<byte> buffer)
    {
        using Stream source = content.OpenRead();
        using Stream entry = zip.CreateEntry(
            path,
            stored ? EntryCompression.Store : EntryCompression.Default,
            mediaType.Length == 0 ? null : mediaType);
        int read;
        while ((read = source.Read(buffer.Span)) > 0)
        {
            entry.Write(buffer.Span[..read]);
        }
    }

    // The files and directories by path, ordinally: one order for the archive and the manifest (FR-ODP-010).
    private List<PackageFile> Sorted()
    {
        var sorted = new List<PackageFile>(_files);
        sorted.Sort(static (left, right) => string.CompareOrdinal(left.Path, right.Path));
        return sorted;
    }

    private static void CheckPath(string path, bool directory)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (FindPathError(path, directory) is { } error)
        {
            throw new ArgumentException(error, nameof(path));
        }
    }

    /// <summary>Says why a path cannot be one of a package; a damaged document can have such paths.</summary>
    /// <param name="path">The path.</param>
    /// <param name="directory">Whether it is the path of a directory, which ends with a slash.</param>
    /// <returns>The reason, or <see langword="null"/> when the path is valid.</returns>
    internal static string? FindPathError(string path, bool directory)
    {
        string what = directory ? "directory" : "file";
        if (path.Length == 0 || path[0] == '/' || path.Contains('\\', StringComparison.Ordinal))
        {
            return "The " + what + " path must be relative, with / as separator.";
        }

        if (directory != path.EndsWith('/'))
        {
            return directory ? "A directory path ends with a slash." : "A file path does not end with a slash.";
        }

        string trimmed = directory ? path[..^1] : path;
        if (trimmed.Length == 0)
        {
            return "The directory path has no name.";
        }

        foreach (char c in trimmed)
        {
            if (c is < ' ' or '\u007F')
            {
                return "The " + what + " path has a control character.";
            }
        }

        foreach (string segment in trimmed.Split('/'))
        {
            if (segment.Length == 0 || segment is "." or "..")
            {
                return "The " + what + " path has an empty, '.' or '..' segment.";
            }
        }

        return null;
    }

    private sealed record PartSource(Action<XmlWriter> WriteChildren, IReadOnlyCollection<OdfNamespace>? AlsoDeclare);

    private sealed record PackageFile(string Path, string MediaType, IBlobSource? Source, OdfEncryptionData? Encryption, long? Size);

    // A core part that was serialized to memory, as the input of the encryptor.
    private sealed class MemorySource(byte[] content) : IBlobSource
    {
        public long Length => content.Length;

        public Stream OpenRead()
        {
            return new MemoryStream(content, writable: false);
        }

        public bool TryGetMemory(out ReadOnlyMemory<byte> memory)
        {
            memory = content;
            return true;
        }
    }
}
