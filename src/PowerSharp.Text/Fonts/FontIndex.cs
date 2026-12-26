// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Text.Diagnostics;
using PowerSharp.Text.Fonts.Discovery;
using PowerSharp.Text.Fonts.OpenType;

namespace PowerSharp.Text.Fonts;

/// <summary>
/// Where a face of the font index came from, in the order that breaks ties between equal matches (chapter 12 section 6.5 step 5):
/// document fonts, then memory fonts, then the files and folders of the caller, then the system folders.
/// </summary>
internal enum FontIndexOrigin
{
    /// <summary>A font embedded in the presentation (<c>p:embeddedFontLst</c>).</summary>
    Document = 0,

    /// <summary>A font that the caller holds in memory (<see cref="FontSources.MemoryFonts"/>).</summary>
    Memory = 1,

    /// <summary>A font of a folder or a file that the caller named (<see cref="FontSources.Folders"/>, <see cref="FontSources.Files"/>).</summary>
    CallerFile = 2,

    /// <summary>A font of a system font folder.</summary>
    System = 3,
}

/// <summary>What the font index knows about a face from its font, without its place: the part of an entry that the persistent index keeps (FR-LYT-045).</summary>
internal sealed class FontFaceFacts
{
    /// <summary>Gets the zero-based index of the face in its font file.</summary>
    internal required int FaceIndex { get; init; }

    /// <inheritdoc cref="FontIndexEntry.FamilyName"/>
    internal required string FamilyName { get; init; }

    /// <inheritdoc cref="FontIndexEntry.TypographicFamilyName"/>
    internal required string? TypographicFamilyName { get; init; }

    /// <inheritdoc cref="FontIndexEntry.SubfamilyName"/>
    internal required string SubfamilyName { get; init; }

    /// <inheritdoc cref="FontIndexEntry.FullName"/>
    internal required string FullName { get; init; }

    /// <inheritdoc cref="FontIndexEntry.PostScriptName"/>
    internal required string? PostScriptName { get; init; }

    /// <inheritdoc cref="FontIndexEntry.Names"/>
    internal required FontName[] Names { get; init; }

    /// <inheritdoc cref="FontIndexEntry.Weight"/>
    internal required int Weight { get; init; }

    /// <inheritdoc cref="FontIndexEntry.Stretch"/>
    internal required FontFaceStretch Stretch { get; init; }

    /// <inheritdoc cref="FontIndexEntry.Slope"/>
    internal required FontFaceStyle Slope { get; init; }

    /// <inheritdoc cref="FontIndexEntry.IsBold"/>
    internal required bool IsBold { get; init; }

    /// <inheritdoc cref="FontIndexEntry.IsItalic"/>
    internal required bool IsItalic { get; init; }

    /// <inheritdoc cref="FontIndexEntry.OutlineFormat"/>
    internal required FontOutlineFormat OutlineFormat { get; init; }

    /// <inheritdoc cref="FontIndexEntry.EmbeddingPermissions"/>
    internal required FontEmbeddingPermissions EmbeddingPermissions { get; init; }

    /// <inheritdoc cref="FontIndexEntry.IsSymbolFont"/>
    internal required bool IsSymbolFont { get; init; }

    /// <inheritdoc cref="FontIndexEntry.UnitsPerEm"/>
    internal required int UnitsPerEm { get; init; }

    /// <inheritdoc cref="FontIndexEntry.GlyphCount"/>
    internal required int GlyphCount { get; init; }

    /// <inheritdoc cref="FontIndexEntry.HasMathTable"/>
    internal required bool HasMathTable { get; init; }

    /// <inheritdoc cref="FontIndexEntry.ColorFormats"/>
    internal required ColorGlyphFormats ColorFormats { get; init; }

    /// <summary>Reads the facts of a face.</summary>
    internal static FontFaceFacts Of(FontFace face)
    {
        return new FontFaceFacts
        {
            FaceIndex = face.FaceIndex,
            FamilyName = face.FamilyName,
            TypographicFamilyName = face.TypographicFamilyName,
            SubfamilyName = face.SubfamilyName,
            FullName = face.FullName,
            PostScriptName = face.PostScriptName,
            Names = [.. face.Names],
            Weight = face.Weight,
            Stretch = face.Stretch,
            Slope = face.Slope,
            IsBold = face.IsBold,
            IsItalic = face.IsItalic,
            OutlineFormat = face.OutlineFormat,
            EmbeddingPermissions = face.EmbeddingPermissions,
            IsSymbolFont = face.IsSymbolFont,
            UnitsPerEm = face.UnitsPerEm,
            GlyphCount = face.GlyphCount,
            HasMathTable = face.HasMathTable,
            ColorFormats = face.ColorFormats,
        };
    }
}

/// <summary>
/// One face of the font index (chapter 12 section 4.2, FR-LYT-044): everything that matching needs to know about it without parsing
/// it again, and the means to open it and to compute its Unicode coverage on demand.
/// </summary>
/// <remarks>
/// <para>
/// The entry records all names, the weight, width and slope, the bold and italic flags, the outline format, the embedding permissions,
/// the location, the face index, the size and the time of the last write of the font file. A memory font has no time of last write, and
/// the size of a face is the size of the whole font data, a collection included.
/// </para>
/// <para>
/// A face of a file is not kept in memory: <see cref="OpenFace"/> opens the file again and reads the face (the tables are read by range,
/// so that a font file is never loaded as a whole just to be looked at). A face of a memory or document font is kept, as its data is
/// in memory anyway. <see cref="Coverage"/> is computed from <c>cmap</c> on the first use and then kept (FR-LYT-044), so that indexing
/// a folder of thousands of fonts reads only their names and styles, and the first fallback query pays for coverage.
/// </para>
/// <para>The entry is immutable and thread-safe.</para>
/// </remarks>
internal sealed class FontIndexEntry
{
    private readonly Func<FontFace?> _opener;
    private readonly Lazy<CoverageIndex> _coverage;

    internal FontIndexEntry(FontFaceFacts facts, FontIndexOrigin origin, string? location, long fileSize, DateTime? lastWriteTimeUtc, int sequence, Func<FontFace?> opener)
    {
        Origin = origin;
        Location = location;
        Facts = facts;
        FileSize = fileSize;
        LastWriteTimeUtc = lastWriteTimeUtc;
        Sequence = sequence;
        _opener = opener;
        _coverage = new Lazy<CoverageIndex>(ComputeCoverage, LazyThreadSafetyMode.ExecutionAndPublication);
    }

    /// <summary>Gets what the font says about the face.</summary>
    internal FontFaceFacts Facts { get; }

    /// <summary>Gets where the face came from.</summary>
    internal FontIndexOrigin Origin { get; }

    /// <summary>Gets the full path of the font file, or the name given to a font held in memory, or <see langword="null"/> when it has none.</summary>
    internal string? Location { get; }

    /// <summary>Gets the zero-based index of the face in its font file.</summary>
    internal int FaceIndex => Facts.FaceIndex;

    /// <summary>Gets the size of the font file or font data in bytes.</summary>
    internal long FileSize { get; }

    /// <summary>Gets the time of the last write of the font file in UTC, or <see langword="null"/> for a font held in memory.</summary>
    internal DateTime? LastWriteTimeUtc { get; }

    /// <summary>Gets the number of the registration: faces are numbered in the order in which they were added to the builder.</summary>
    internal int Sequence { get; }

    /// <summary>Gets the family name, name ID 1 (the GDI family).</summary>
    internal string FamilyName => Facts.FamilyName;

    /// <summary>Gets the typographic family name, name ID 16, or <see langword="null"/>.</summary>
    internal string? TypographicFamilyName => Facts.TypographicFamilyName;

    /// <summary>Gets the subfamily name, name ID 2.</summary>
    internal string SubfamilyName => Facts.SubfamilyName;

    /// <summary>Gets the full name, name ID 4.</summary>
    internal string FullName => Facts.FullName;

    /// <summary>Gets the PostScript name, name ID 6, or <see langword="null"/>.</summary>
    internal string? PostScriptName => Facts.PostScriptName;

    /// <summary>Gets every name record of the face that could be decoded.</summary>
    internal IReadOnlyList<FontName> Names => Facts.Names;

    /// <summary>Gets the weight, <c>OS/2</c> <c>usWeightClass</c>.</summary>
    internal int Weight => Facts.Weight;

    /// <summary>Gets the width, <c>OS/2</c> <c>usWidthClass</c>.</summary>
    internal FontFaceStretch Stretch => Facts.Stretch;

    /// <summary>Gets the slope: normal, italic or oblique.</summary>
    internal FontFaceStyle Slope => Facts.Slope;

    /// <summary>Gets a value indicating whether the face is bold (<c>fsSelection</c> bit 5, else <c>macStyle</c> bit 0).</summary>
    internal bool IsBold => Facts.IsBold;

    /// <summary>Gets a value indicating whether the face is italic (<c>fsSelection</c> bit 0, else <c>macStyle</c> bit 1).</summary>
    internal bool IsItalic => Facts.IsItalic;

    /// <summary>Gets the kind of outlines.</summary>
    internal FontOutlineFormat OutlineFormat => Facts.OutlineFormat;

    /// <summary>Gets the embedding permissions (<c>OS/2</c> <c>fsType</c>).</summary>
    internal FontEmbeddingPermissions EmbeddingPermissions => Facts.EmbeddingPermissions;

    /// <summary>Gets a value indicating whether the face is a symbol font.</summary>
    internal bool IsSymbolFont => Facts.IsSymbolFont;

    /// <summary>Gets the number of font units per em.</summary>
    internal int UnitsPerEm => Facts.UnitsPerEm;

    /// <summary>Gets the number of glyphs.</summary>
    internal int GlyphCount => Facts.GlyphCount;

    /// <summary>Gets a value indicating whether the face has a <c>MATH</c> table.</summary>
    internal bool HasMathTable => Facts.HasMathTable;

    /// <summary>Gets the colour glyph tables of the face.</summary>
    internal ColorGlyphFormats ColorFormats => Facts.ColorFormats;

    /// <summary>Gets the Unicode coverage of the face, computed from <c>cmap</c> on first use (FR-LYT-044); empty when the face cannot be opened any more.</summary>
    internal CoverageIndex Coverage => _coverage.Value;

    /// <summary>
    /// Gets the text of a name: the Windows record in English (United States), else any Windows record, else a Unicode record, else a
    /// Macintosh record (section 6.1.3). This is how the matcher reads name ID 21 (the WWS family), which <see cref="FontFace"/> does not expose.
    /// </summary>
    /// <param name="nameId">The name ID.</param>
    /// <returns>The text, or <see langword="null"/> when the face has no non-empty record of that ID.</returns>
    internal string? GetName(int nameId)
    {
        string? best = null;
        int bestRank = int.MaxValue;
        foreach (FontName name in Facts.Names)
        {
            if (name.NameId != nameId || string.IsNullOrWhiteSpace(name.Value))
            {
                continue;
            }

            int rank = name.PlatformId switch
            {
                3 when name.LanguageId == 0x0409 => 0,
                3 => 1,
                0 => 2,
                1 => 3,
                _ => 4,
            };
            if (rank < bestRank)
            {
                best = name.Value;
                bestRank = rank;
            }
        }

        return best;
    }

    /// <summary>Opens the face: the kept face of a memory or document font, or the face read again from its file.</summary>
    /// <returns>The face, or <see langword="null"/> when the file has changed or vanished since it was indexed (PS1201 was reported).</returns>
    internal FontFace? OpenFace()
    {
        return _opener();
    }

    private CoverageIndex ComputeCoverage()
    {
        return OpenFace() is { } face ? CoverageIndex.Create(face) : CoverageIndex.Empty;
    }
}

/// <summary>
/// The font index (chapter 12 section 4.2, FR-LYT-044, FR-LYT-046): the faces of the font sources of a provider, in the order in which
/// ties are broken, each with the facts that matching and fallback need. It is created by <see cref="Create"/> or by a
/// <see cref="FontIndexBuilder"/>, and is immutable and thread-safe afterwards.
/// </summary>
/// <remarks>
/// The order is: document fonts, memory fonts (each in the order of registration), then the faces of files and folders of the caller,
/// then those of the system folders, each in ordinal order of the path and then the face index (section 6.5 step 5).
/// </remarks>
internal sealed class FontIndex
{
    private readonly FontIndexEntry[] _entries;

    internal FontIndex(FontIndexEntry[] entries)
    {
        _entries = entries;
    }

    /// <summary>Gets the index without a face.</summary>
    internal static FontIndex Empty { get; } = new([]);

    /// <summary>Gets the faces, in tie-breaking order.</summary>
    internal IReadOnlyList<FontIndexEntry> Entries => _entries;

    /// <summary>Gets the number of faces.</summary>
    internal int Count => _entries.Length;

    /// <summary>
    /// Indexes the fonts of a set of sources: the folders, the files and (when asked) the system folders by discovery, then the memory
    /// fonts (FR-LYT-040, FR-LYT-044, FR-LYT-046). Faces that cannot be used are skipped with PS1201; a host without system fonts reports PS1216.
    /// </summary>
    /// <param name="sources">The sources.</param>
    /// <param name="reporter">The reporter of PS1201, PS1202, PS1209 and PS1216.</param>
    /// <param name="environment">The host whose system folders are scanned; <see langword="null"/> is <see cref="SystemFontEnvironment.Current"/>.</param>
    /// <param name="guard">The limits of the walk; <see langword="null"/> creates one. Tests pass a guard near a limit.</param>
    /// <param name="measure">Returns the size of a file; <see langword="null"/> reads it from the file system.</param>
    /// <param name="cancellationToken">A token that stops indexing.</param>
    /// <returns>The index.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="sources"/> or <paramref name="reporter"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    internal static FontIndex Create(
        FontSources sources,
        DiagnosticsReporter reporter,
        SystemFontEnvironment? environment = null,
        DirectoryTraversalGuard? guard = null,
        Func<FileInfo, long>? measure = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sources);
        ArgumentNullException.ThrowIfNull(reporter);
        var cache = FontIndexCache.Open(sources);
        var builder = new FontIndexBuilder(reporter, cache);
        builder.AddFiles(FontFileScanner.Scan(sources, reporter, environment, guard, measure, cancellationToken), cancellationToken);
        cache?.Save();
        for (int i = 0; i < sources.MemoryFonts.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            builder.AddMemoryFont(sources.MemoryFonts[i], "memory font " + i.ToString(CultureInfo.InvariantCulture));
        }

        return builder.Build();
    }
}

/// <summary>
/// Collects the faces of a <see cref="FontIndex"/>. Faces are indexed when they are registered: a file is opened and its faces read at
/// <see cref="AddFiles"/>, memory and document fonts at <see cref="AddMemoryFont"/>, <see cref="AddDocumentFont"/> and
/// <see cref="AddFace"/> (FR-LYT-046). Memory and document faces are deduplicated by content: a face with the same face index and the
/// same SHA-256 hash of its font data as a face already registered is not added again, whatever name it was registered under; the
/// first registration stays.
/// </summary>
/// <remarks>The builder is not thread-safe; <see cref="Build"/> hands over an immutable index and the builder may be used for another one.</remarks>
internal sealed class FontIndexBuilder
{
    private readonly DiagnosticsReporter _reporter;
    private readonly FontIndexCache? _cache;
    private readonly List<FontIndexEntry> _entries = [];
    private readonly HashSet<string> _contentKeys = new(StringComparer.Ordinal);
    private int _sequence;

    /// <summary>Initializes a builder.</summary>
    /// <param name="reporter">The reporter of PS1201 and PS1202; faces that are opened later report to it too.</param>
    /// <param name="cache">The persistent index of the font files, or <see langword="null"/> to parse every file.</param>
    /// <exception cref="ArgumentNullException"><paramref name="reporter"/> is <see langword="null"/>.</exception>
    internal FontIndexBuilder(DiagnosticsReporter reporter, FontIndexCache? cache = null)
    {
        ArgumentNullException.ThrowIfNull(reporter);
        _reporter = reporter;
        _cache = cache;
    }

    /// <summary>Gets the number of faces registered so far.</summary>
    internal int Count => _entries.Count;

    /// <summary>Indexes the faces of font files that discovery listed.</summary>
    /// <param name="files">The files.</param>
    /// <param name="cancellationToken">A token that stops indexing.</param>
    /// <returns>The number of faces added.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="files"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    internal int AddFiles(IEnumerable<FontFileEntry> files, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(files);
        int added = 0;
        foreach (FontFileEntry file in files)
        {
            cancellationToken.ThrowIfCancellationRequested();
            added += AddFile(file);
        }

        return added;
    }

    /// <summary>Indexes the faces of a font that the caller holds in memory.</summary>
    /// <param name="data">The font data (sfnt, collection, WOFF, WOFF 2.0 or EOT); it is used in place and must not change.</param>
    /// <param name="name">The name that diagnostics and the entries give the font, or <see langword="null"/>.</param>
    /// <returns>The number of faces added; fewer than the font has when some were registered before or are unusable (PS1201).</returns>
    internal int AddMemoryFont(ReadOnlyMemory<byte> data, string? name = null)
    {
        return AddData(data, name, FontIndexOrigin.Memory);
    }

    /// <summary>Indexes the faces of a font that the presentation embeds.</summary>
    /// <param name="data">The font data; it is used in place and must not change.</param>
    /// <param name="name">The name that diagnostics and the entries give the font, or <see langword="null"/>.</param>
    /// <returns>The number of faces added; fewer than the font has when some were registered before or are unusable (PS1201).</returns>
    internal int AddDocumentFont(ReadOnlyMemory<byte> data, string? name = null)
    {
        return AddData(data, name, FontIndexOrigin.Document);
    }

    /// <summary>
    /// Indexes a face that is already loaded, such as one that the document layer decoded from an embedded font. The size of the entry is
    /// the size of the font program of the face (<see cref="FontFace.GetFontProgram"/>), which for a face of a collection is the size of
    /// the standalone font that is extracted from it.
    /// </summary>
    /// <param name="face">The face.</param>
    /// <param name="origin">Where it came from; <see cref="FontIndexOrigin.Memory"/> or <see cref="FontIndexOrigin.Document"/>.</param>
    /// <returns><see langword="true"/> when the face was added; <see langword="false"/> when the same face (same index and font data) was registered before.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="face"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="origin"/> is a file origin.</exception>
    internal bool AddFace(FontFace face, FontIndexOrigin origin)
    {
        ArgumentNullException.ThrowIfNull(face);
        if (origin is not (FontIndexOrigin.Memory or FontIndexOrigin.Document))
        {
            throw new ArgumentOutOfRangeException(nameof(origin), origin, "Only memory and document faces are registered as faces.");
        }

        return Register(face, origin, face.Id.Source, face.GetFontProgram().Length);
    }

    /// <summary>Creates the index of the faces registered so far, in tie-breaking order.</summary>
    /// <returns>The index.</returns>
    internal FontIndex Build()
    {
        FontIndexEntry[] entries = [.. _entries];
        Array.Sort(entries, Compare);
        return entries.Length == 0 ? FontIndex.Empty : new FontIndex(entries);
    }

    private static int Compare(FontIndexEntry left, FontIndexEntry right)
    {
        int byOrigin = left.Origin.CompareTo(right.Origin);
        if (byOrigin != 0)
        {
            return byOrigin;
        }

        if (left.Origin is FontIndexOrigin.CallerFile or FontIndexOrigin.System)
        {
            int byPath = string.CompareOrdinal(left.Location, right.Location);
            if (byPath != 0)
            {
                return byPath;
            }

            int byFace = left.FaceIndex.CompareTo(right.FaceIndex);
            if (byFace != 0)
            {
                return byFace;
            }
        }

        return left.Sequence.CompareTo(right.Sequence);
    }

    private static string ContentKey(FontFace face)
    {
        FontFaceId id = face.Id;
        return Convert.ToHexStringLower(id.ContentHash) + "#" + id.FaceIndex.ToString(CultureInfo.InvariantCulture);
    }

    private int AddData(ReadOnlyMemory<byte> data, string? name, FontIndexOrigin origin)
    {
        IReadOnlyList<FontFace> faces;
        try
        {
            faces = FontFace.Load(TableSource.FromMemory(data, _reporter, name), null, _reporter);
        }
        catch (CorruptDocumentException)
        {
            // PS1201 was reported (the data is larger than Font.MaxFileSize).
            return 0;
        }

        int added = 0;
        foreach (FontFace face in faces)
        {
            if (Register(face, origin, name, data.Length))
            {
                added++;
            }
        }

        return added;
    }

    private bool Register(FontFace face, FontIndexOrigin origin, string? name, long size)
    {
        if (!_contentKeys.Add(ContentKey(face)))
        {
            return false;
        }

        _entries.Add(new FontIndexEntry(FontFaceFacts.Of(face), origin, name, size, null, _sequence++, () => face));
        return true;
    }

    private int AddFile(FontFileEntry file)
    {
        var hash = new FontFileHash();
        var blob = new FontFileBlob(file.Path, file.Length, hash);
        IDisposable? held = null;
        try
        {
            held = blob.Hold();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Loading reports it.
        }

        using IDisposable? _ = held;
        FontFaceFacts[] faces = GetFaces(file, blob);
        FontIndexOrigin origin = file.IsSystem ? FontIndexOrigin.System : FontIndexOrigin.CallerFile;
        DiagnosticsReporter reporter = _reporter;
        foreach (FontFaceFacts face in faces)
        {
            int faceIndex = face.FaceIndex;
            string path = file.Path;
            long length = file.Length;
            _entries.Add(new FontIndexEntry(
                face,
                origin,
                path,
                length,
                file.LastWriteTimeUtc,
                _sequence++,
                () => LoadFile(new FontFileBlob(path, length, hash), path, faceIndex, reporter) is [{ } reopened] ? reopened : null));
        }

        return faces.Length;
    }

    /// <summary>
    /// Gets the facts of the faces of a file from the persistent index or from the file. What is kept there never reports anything again, so a file is
    /// parsed with a reporter that only listens, and one that has something to report is parsed once more as without the index.
    /// </summary>
    private FontFaceFacts[] GetFaces(FontFileEntry file, FontFileBlob blob)
    {
        if (_cache is not null)
        {
            if (_cache.Find(file, blob) is { } known)
            {
                return known;
            }

            var listener = new Listener();
            FontFaceFacts[] faces = [.. LoadFile(blob, file.Path, null, new DiagnosticsReporter(listener) { EmitTelemetry = false }).Select(FontFaceFacts.Of)];
            if (faces.Length > 0 && !listener.HasReport)
            {
                _cache.Keep(file, blob, faces);
                return faces;
            }
        }

        return [.. LoadFile(blob, file.Path, null, _reporter).Select(FontFaceFacts.Of)];
    }

    /// <summary>Notes that something was reported.</summary>
    private sealed class Listener : IDiagnosticsSink
    {
        internal bool HasReport { get; private set; }

        public DiagnosticAction Report(Diagnostic diagnostic)
        {
            HasReport = true;
            return DiagnosticAction.Continue;
        }
    }

    /// <summary>
    /// Reads the faces of a font file by range, so that the file is not loaded as a whole. A file that cannot be read, or that has
    /// another size than discovery saw, is skipped with PS1201.
    /// </summary>
    private static IReadOnlyList<FontFace> LoadFile(FontFileBlob blob, string path, int? faceIndex, DiagnosticsReporter reporter)
    {
        try
        {
            return FontFace.Load(TableSource.FromBlob(blob, reporter, path), faceIndex, reporter);
        }
        catch (CorruptDocumentException)
        {
            // PS1201 was reported (the file is larger than Font.MaxFileSize).
            return [];
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            DiagnosticDescriptor unusable = DiagnosticDescriptors.FontFileOrFaceUnusable;
            if (reporter.IsEnabled(unusable))
            {
                reporter.Report(
                    unusable,
                    new DiagnosticLocation(PartName: path),
                    [new("reason", "The font file cannot be read or has changed since it was found.")],
                    deduplicationKey: "Font.Index@" + path);
            }

            return [];
        }
    }
}

/// <summary>
/// A font file as a blob (FR-LYT-003): every <see cref="OpenRead"/> opens the file again, so that the tables a face needs are read by
/// range and the file is never held in memory as a whole. The length is the one that discovery saw; a file that has another length when
/// it is opened has changed and is not read.
/// </summary>
internal sealed class FontFileBlob : IBlobSource
{
    private readonly string _path;
    private readonly FontFileHash _hash;
    private FileStream? _held;

    /// <summary>Initializes a blob over a file.</summary>
    /// <param name="path">The full path of the file.</param>
    /// <param name="length">The length of the file that was seen.</param>
    /// <param name="hash">The hash that all blobs over the file share, or <see langword="null"/> for one of its own.</param>
    internal FontFileBlob(string path, long length, FontFileHash? hash = null)
    {
        _path = path;
        _hash = hash ?? new FontFileHash();
        Length = length;
    }

    /// <inheritdoc/>
    public long Length { get; }

    /// <summary>
    /// Keeps the file open until the result is disposed, for a reader that needs many small ranges: indexing reads about ten tables of
    /// every font of the host, and opening a file costs far more than reading them. Only the thread that indexes uses the blob then.
    /// </summary>
    /// <returns>Closes the file; the blob then opens it again for every read.</returns>
    /// <exception cref="IOException">The file cannot be opened or has another length than <see cref="Length"/>.</exception>
    internal IDisposable Hold()
    {
        _held = Open();
        return new Holder(this);
    }

    /// <summary>Reads a range of the file.</summary>
    /// <param name="offset">Where the range starts.</param>
    /// <param name="buffer">Receives the whole range.</param>
    /// <exception cref="IOException">The file cannot be opened, has another length than <see cref="Length"/> or ends inside the range.</exception>
    internal void Read(long offset, Span<byte> buffer)
    {
        FileStream? held = _held;
        FileStream stream = held ?? Open();
        try
        {
            _ = stream.Seek(offset, SeekOrigin.Begin);
            stream.ReadExactly(buffer);
        }
        finally
        {
            if (held is null)
            {
                stream.Dispose();
            }
        }
    }

    /// <summary>Gets the SHA-256 hash of the file, which is computed again only when the file was written since.</summary>
    /// <exception cref="IOException">The file cannot be opened or has another length than <see cref="Length"/>.</exception>
    internal byte[] ComputeSha256()
    {
        return _hash.Get(_path, OpenRead);
    }

    /// <inheritdoc/>
    /// <exception cref="IOException">The file cannot be opened or has another length than <see cref="Length"/>.</exception>
    public Stream OpenRead()
    {
        return Open();
    }

    private FileStream Open()
    {
        var stream = new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 0, FileOptions.RandomAccess);
        if (stream.Length != Length)
        {
            stream.Dispose();
            throw new IOException("The font file has changed since it was found.");
        }

        return stream;
    }

    private sealed class Holder(FontFileBlob blob) : IDisposable
    {
        public void Dispose()
        {
            blob._held?.Dispose();
            blob._held = null;
        }
    }
}

/// <summary>
/// The SHA-256 hash of a font file, kept as long as its index entries are. A face larger than the face cache pushes the others out and is pushed out by them
/// (FR-LYT-410), so it is opened again and again: the emoji font of macOS has 192 MB, and hashing it took most of the time of an edit.
/// </summary>
internal sealed class FontFileHash
{
    private readonly Lock _gate = new();
    private byte[]? _hash;
    private DateTime _writtenUtc;

    /// <summary>Gets how often a file was read to hash it.</summary>
    internal int Computations { get; private set; }

    /// <summary>Gets the hash of a file. The write time is read before the file is opened: a file that is written in between is hashed once more, and never taken for the older one.</summary>
    internal byte[] Get(string path, Func<Stream> open)
    {
        lock (_gate)
        {
            // The time of a link is its own and not that of the font.
            DateTime writtenUtc = File.GetLastWriteTimeUtc(new FileInfo(path).LinkTarget is null ? path : DirectoryTraversalGuard.ResolveRealPath(path));
            if (_hash is null || writtenUtc != _writtenUtc)
            {
                using Stream stream = open();
                _hash = SHA256.HashData(stream);
                _writtenUtc = writtenUtc;
                Computations++;
            }

            return _hash;
        }
    }
}
