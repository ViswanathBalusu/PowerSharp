// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Text.Caching;
using PowerSharp.Text.Fonts.Discovery;
using PowerSharp.Text.Unicode;

namespace PowerSharp.Text.Fonts;

/// <summary>
/// The font provider of PowerSharp (chapter 12 section 3.3, FR-LYT-047 to FR-LYT-051): it indexes the font sources of a
/// <see cref="FontOptions"/> once, when it is created, and resolves typefaces against that index.
/// </summary>
/// <remarks>
/// <para>
/// A provider is immutable and thread-safe (FR-LYT-048): its sources and rules never change after <see cref="Create"/>, so its
/// <see cref="Version"/> never changes either; a different set of sources or rules is a different provider with a different version.
/// <see cref="WithDocumentFonts"/> makes such a provider for one presentation by layering the fonts that the presentation embeds over
/// this one (FR-LYT-049), and leaves this provider as it was.
/// </para>
/// <para>
/// With <c>IncludeSystemFonts = false</c> and explicit font sources nothing of the host is read, so the provider resolves the same
/// on every host (FR-LYT-051). A host without readable system fonts reports PS1216 once, when the provider is created.
/// </para>
/// <para>
/// A provider keeps the faces that it opened, so that resolving a family again does not read its file again. <see cref="ClearCaches"/>
/// drops them; <see cref="Dispose"/> ends the provider. Both are cheap and safe to call from any thread.
/// </para>
/// <para>
/// This type finds the faces that a typeface names, by the family and style matching of section 6.5 (<c>FontMatcher</c>), and the
/// faces that cover a cluster. The substitution of missing families and the fallback chains of sections 6.6 and 6.7 are layered on it
/// by the resolver and the fallback of the following tasks. A leading <c>@</c> of the typeface selects the same family (FR-LYT-063);
/// the request keeps the typeface as written, so a caller reads the vertical semantics from it.
/// </para>
/// </remarks>
public sealed class FontProvider : IFontProvider, IDisposable
{
    private static long s_lastVersion;

    private readonly Core _core;
    private readonly FontProvider? _root;
    private readonly FontIndex _index;
    private readonly bool _isShared;
    private FontResolver? _resolver;
    private FontFallback? _fallback;
    private readonly Lazy<Dictionary<string, FontIndexEntry[]>> _families;
    private readonly Lazy<FontMatcher> _matcher;
    private readonly Lazy<FontIndexEntry[]> _byFamilyName;
    private readonly Lazy<IReadOnlyList<FontFamilyInfo>> _familyInfos;
    private volatile bool _disposed;

    private FontProvider(Core core, FontProvider? root, FontIndex index, bool isShared)
    {
        _core = core;
        _root = root;
        _index = index;
        _isShared = isShared;
        Version = Interlocked.Increment(ref s_lastVersion);
        _families = new Lazy<Dictionary<string, FontIndexEntry[]>>(GroupByFamily, LazyThreadSafetyMode.ExecutionAndPublication);
        _matcher = new Lazy<FontMatcher>(() => new FontMatcher(_index.Entries), LazyThreadSafetyMode.ExecutionAndPublication);
        _byFamilyName = new Lazy<FontIndexEntry[]>(SortByFamilyName, LazyThreadSafetyMode.ExecutionAndPublication);
        _familyInfos = new Lazy<IReadOnlyList<FontFamilyInfo>>(DescribeFamilies, LazyThreadSafetyMode.ExecutionAndPublication);
    }

    /// <inheritdoc/>
    public long Version { get; }

    /// <summary>Gets the options that the provider was created with; the rules and defaults that resolution applies.</summary>
    internal FontOptions Options => _core.Options;

    /// <summary>Gets the faces of the provider in the order in which ties are broken (chapter 12 section 6.5 step 5).</summary>
    internal FontIndex Index => _index;

    /// <summary>
    /// Creates a provider: indexes the folders, files and memory fonts of the options and, unless the options switch it off, the system
    /// fonts. Faces that cannot be used are skipped with PS1201, a scan that runs into <c>Font.MaxFilesScanned</c> ends with PS1209, and
    /// a host without readable system fonts reports PS1216 once.
    /// </summary>
    /// <param name="options">The options; <see langword="null"/> is <see cref="FontOptions.Default"/> (system fonts, built-in rules).</param>
    /// <param name="diagnostics">
    /// The sink for the diagnostics of indexing and of the faces that the provider opens later; <see langword="null"/> discards them.
    /// </param>
    /// <returns>The provider. It has system fonts only when the options ask for them; dispose it when it is no longer needed.</returns>
    public static FontProvider Create(FontOptions? options = null, IDiagnosticsSink? diagnostics = null)
    {
        return CreateCore(options, new DiagnosticsReporter(diagnostics ?? DiagnosticsSinks.Null), isShared: false);
    }

    /// <summary>
    /// Gets the system font folders of the host in scan order (chapter 12 section 6.2): the folders of the operating system and, on
    /// Linux and the other Unix systems, the directories that the fontconfig files name. The folders need not exist; a platform
    /// without readable fonts has none.
    /// </summary>
    /// <returns>The folders.</returns>
    public static IReadOnlyList<string> GetDefaultSystemFolders()
    {
        return FontFileScanner.GetSystemFolders(SystemFontEnvironment.Current);
    }

    /// <summary>
    /// Creates a provider with the faces of a presentation layered over this one (FR-LYT-049): the faces are indexed when they are
    /// registered and a face that this provider has too (the same font data) is listed once. This provider is not changed, so it can be
    /// shared by many presentations.
    /// </summary>
    /// <remarks>
    /// <para>
    /// For a family that both layers have, the document faces win unless <c>PreferInstalledOverDocument</c> of the sources is set,
    /// in which case the memory fonts, the files and folders and the system fonts win and the embedded font serves only the families
    /// that they do not have. When this provider is itself the result of <see cref="WithDocumentFonts"/>, the new faces replace the
    /// document faces of that call: the layering always starts from the provider that <see cref="Create"/> made.
    /// </para>
    /// <para>
    /// When the sources do not include document fonts (<c>IncludeDocumentFonts = false</c>) the faces are ignored, and so are none at
    /// all; the provider that <see cref="Create"/> made is returned then. The result shares the face cache of the provider that made
    /// it, and disposing it does not end that provider.
    /// </para>
    /// </remarks>
    /// <param name="faces">The faces that the presentation embeds, in the order of its font list.</param>
    /// <returns>The provider for the presentation.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="faces"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="faces"/> has a <see langword="null"/> element.</exception>
    /// <exception cref="ObjectDisposedException">This provider, or the one that it was made from, was disposed.</exception>
    public FontProvider WithDocumentFonts(IReadOnlyList<FontFace> faces)
    {
        ArgumentNullException.ThrowIfNull(faces);
        ThrowIfDisposed();
        FontProvider root = _root ?? this;
        if (faces.Count == 0 || !_core.Options.Sources.IncludeDocumentFonts)
        {
            return root;
        }

        var builder = new FontIndexBuilder(_core.Reporter);
        foreach (FontFace face in faces)
        {
            ArgumentNullException.ThrowIfNull(face, nameof(faces));
            face.OutlineCache ??= _core.Outlines;
            builder.AddFace(face, FontIndexOrigin.Document);
        }

        FontIndex layered = DocumentFontOverlay.Layer(root._index, builder.Build(), _core.Options.Sources.PreferInstalledOverDocument);
        return new FontProvider(_core, root, layered, isShared: false);
    }

    /// <summary>
    /// Drops the faces that the provider has opened and the outlines and shaping results cached for them (FR-LYT-048, FR-LYT-414), so
    /// that the next use reads them again. The result of a resolution does not change, only the memory that it takes. A provider made by
    /// <see cref="WithDocumentFonts"/> shares the caches of its base.
    /// </summary>
    public void ClearCaches()
    {
        _core.Clear();
        ClearResolutions();
    }

    private void ClearResolutions()
    {
        Volatile.Read(ref _resolver)?.ClearCache();
        Volatile.Read(ref _fallback)?.ClearCache();
    }

    /// <summary>
    /// Ends the provider: drops the faces that it opened, and every later use throws <see cref="ObjectDisposedException"/>. Disposing a
    /// provider that <see cref="WithDocumentFonts"/> made ends only that one; disposing the provider that <see cref="Create"/> made also
    /// ends the ones that were made from it. The default provider (<see cref="PowerSharpTextDefaults.FontProvider"/>) is shared and
    /// ignores disposal.
    /// </summary>
    public void Dispose()
    {
        if (_isShared)
        {
            return;
        }

        _disposed = true;
        ClearResolutions();
        if (_root is null)
        {
            _core.Disposed = true;
            _core.Clear();
        }
    }

    /// <inheritdoc/>
    public FontResolution Resolve(in FontRequest request)
    {
        ThrowIfDisposed();
        if (string.IsNullOrWhiteSpace(request.Family))
        {
            throw new ArgumentException("The request names no family.", nameof(request));
        }

        // The matcher lists the faces that the typeface names, the preferred one first (section 6.5); a face that cannot be opened any
        // more (its file vanished) leaves the next one.
        foreach (FontMatch match in _matcher.Value.Match(request.Family, request.Bold, request.Italic))
        {
            if (OpenFace(match.Entry) is { } face)
            {
                return new FontResolution(face, request, match.SyntheticBold, match.SyntheticItalic);
            }
        }

        return new FontResolution(null, request);
    }

    /// <summary>
    /// Finds a face that covers every character of a grapheme cluster: among the faces of the index that map all of them, the first
    /// family in ordinal order of the family name, and in it the face whose flags differ least from the request (the last row of the
    /// table in chapter 12 section 6.7). The characters that have no glyph of their own (the joiners, the variation selectors and the
    /// tag characters) need no mapping. Symbol fonts take part only for clusters in the private-use range U+F000 to U+F0FF, because
    /// their mapping puts ordinary letters on symbol glyphs. A face that has the characters in colors only comes last, unless the
    /// cluster is an emoji.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <returns>The face, or <see langword="null"/> when no face maps the whole cluster.</returns>
    /// <exception cref="ArgumentException">The cluster is empty.</exception>
    /// <exception cref="ObjectDisposedException">The provider was disposed.</exception>
    public FontFace? FindFallback(in FallbackRequest request)
    {
        ThrowIfDisposed();
        if (string.IsNullOrEmpty(request.Cluster))
        {
            throw new ArgumentException("The request has no cluster.", nameof(request));
        }

        var needed = new List<int>();
        bool symbol = false;
        foreach (Rune rune in request.Cluster.EnumerateRunes())
        {
            if (IsWithoutGlyph(rune.Value))
            {
                continue;
            }

            needed.Add(rune.Value);
            symbol |= rune.Value is >= 0xF000 and <= 0xF0FF;
        }

        if (needed.Count == 0)
        {
            return null;
        }

        int[] codePoints = [.. needed];
        FontIndexEntry[] sorted = _byFamilyName.Value;
        FontFace? colored = null;
        bool isEmoji = FontFallback.DetectEmoji(request.Cluster) == EmojiPresentation.Emoji;
        int start = 0;
        while (start < sorted.Length)
        {
            int end = start + 1;
            while (end < sorted.Length && string.Equals(sorted[end].FamilyName, sorted[start].FamilyName, StringComparison.Ordinal))
            {
                end++;
            }

            for (int difference = 0; difference <= 2; difference++)
            {
                for (int i = start; i < end; i++)
                {
                    FontIndexEntry entry = sorted[i];
                    if (Difference(entry, request.Bold, request.Italic) == difference
                        && (symbol || !entry.IsSymbolFont)
                        && entry.Coverage.ContainsAll(codePoints)
                        && OpenFace(entry) is { } face)
                    {
                        if (isEmoji || FontFallback.HasOutlines(face, codePoints))
                        {
                            return face;
                        }

                        colored ??= face;
                    }
                }
            }

            start = end;
        }

        return colored;
    }

    /// <inheritdoc/>
    public IReadOnlyList<FontFamilyInfo> GetFamilies()
    {
        ThrowIfDisposed();
        return _familyInfos.Value;
    }

    /// <summary>Gets the families with a face that has a <c>MATH</c> table, by name.</summary>
    internal IEnumerable<string> GetMathFamilies()
    {
        ThrowIfDisposed();
        return _byFamilyName.Value.Where(static entry => entry.HasMathTable).Select(static entry => entry.FamilyName).Distinct(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Creates a provider with a reporter and, for tests, a fake host and limits of the walk.</summary>
    internal static FontProvider CreateCore(
        FontOptions? options,
        DiagnosticsReporter reporter,
        bool isShared,
        SystemFontEnvironment? environment = null,
        DirectoryTraversalGuard? guard = null,
        Func<FileInfo, long>? measure = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(reporter);
        FontOptions effective = options ?? FontOptions.Default;
        var index = FontIndex.Create(effective.Sources, reporter, environment, guard, measure, cancellationToken);
        return new FontProvider(new Core(effective, reporter), root: null, index, isShared);
    }

    /// <summary>Opens the face of an entry, or returns the one that was opened before; <see langword="null"/> when the face cannot be read any more.</summary>
    internal FontFace? OpenFace(FontIndexEntry entry)
    {
        ThrowIfDisposed();
        FontFace? face = _core.Faces.GetOrOpen(entry);
        if (face is not null)
        {
            face.OutlineCache ??= _core.Outlines;
        }

        return face;
    }

    /// <summary>Gets the cache of the faces that the provider opened (FR-LYT-410).</summary>
    internal FaceCache Faces => _core.Faces;

    /// <summary>Gets the cache of the outlines of its faces (FR-LYT-411).</summary>
    internal OutlineCache Outlines => _core.Outlines;

    /// <summary>Gets the shaping cache that layout shapes through (FR-LYT-412).</summary>
    internal ShapingCache Shaping => _core.Shaping;

    /// <summary>Gets the resolver of the typefaces of text layout; its results are kept as long as the provider, up to a bound, because every text of a deck asks for the same few.</summary>
    internal FontResolver Resolver
    {
        get
        {
            ThrowIfDisposed();
            return Volatile.Read(ref _resolver) ?? Interlocked.CompareExchange(ref _resolver, new FontResolver(Options, Reporter), null) ?? _resolver;
        }
    }

    /// <summary>Gets the fallback of text layout; see <see cref="Resolver"/>.</summary>
    internal FontFallback Fallback
    {
        get
        {
            ThrowIfDisposed();
            return Volatile.Read(ref _fallback) ?? Interlocked.CompareExchange(ref _fallback, new FontFallback(Options, Reporter), null) ?? _fallback;
        }
    }

    /// <summary>Gets the reporter of the diagnostics of the provider; text layout reports there too.</summary>
    internal DiagnosticsReporter Reporter => _core.Reporter;

    private static int Difference(FontIndexEntry entry, bool bold, bool italic)
    {
        return (entry.IsBold == bold ? 0 : 1) + (entry.IsItalic == italic ? 0 : 1);
    }

    private static bool IsWithoutGlyph(int codePoint)
    {
        return codePoint is 0x200C or 0x200D or (>= 0xFE00 and <= 0xFE0F) or (>= 0xE0020 and <= 0xE007F) or (>= 0xE0100 and <= 0xE01EF);
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(_disposed || _core.Disposed, this);
    }

    private Dictionary<string, FontIndexEntry[]> GroupByFamily()
    {
        var groups = new Dictionary<string, List<FontIndexEntry>>(StringComparer.OrdinalIgnoreCase);
        foreach (FontIndexEntry entry in _index.Entries)
        {
            if (!groups.TryGetValue(entry.FamilyName, out List<FontIndexEntry>? list))
            {
                list = [];
                groups.Add(entry.FamilyName, list);
            }

            list.Add(entry);
        }

        var result = new Dictionary<string, FontIndexEntry[]>(groups.Count, StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<string, List<FontIndexEntry>> pair in groups)
        {
            result.Add(pair.Key, [.. pair.Value]);
        }

        return result;
    }

    private FontIndexEntry[] SortByFamilyName()
    {
        // A stable sort: the faces of one family stay in the order of the index.
        var indexed = new (FontIndexEntry Entry, int Position)[_index.Count];
        for (int i = 0; i < indexed.Length; i++)
        {
            indexed[i] = (_index.Entries[i], i);
        }

        Array.Sort(indexed, static (a, b) =>
        {
            int byName = string.CompareOrdinal(a.Entry.FamilyName, b.Entry.FamilyName);
            return byName != 0 ? byName : a.Position.CompareTo(b.Position);
        });
        var sorted = new FontIndexEntry[indexed.Length];
        for (int i = 0; i < sorted.Length; i++)
        {
            sorted[i] = indexed[i].Entry;
        }

        return sorted;
    }

    private ReadOnlyCollection<FontFamilyInfo> DescribeFamilies()
    {
        var families = new List<FontFamilyInfo>();
        foreach (KeyValuePair<string, FontIndexEntry[]> pair in _families.Value)
        {
            FontIndexEntry[] entries = pair.Value;
            var subfamilies = new SortedSet<string>(StringComparer.Ordinal);
            foreach (FontIndexEntry entry in entries)
            {
                subfamilies.Add(entry.SubfamilyName);
            }

            // Faces whose family names differ in case are one family under the spelling of the first face.
            families.Add(new FontFamilyInfo(entries[0].FamilyName, entries.Length, [.. subfamilies]));
        }

        families.Sort(static (a, b) => string.CompareOrdinal(a.Name, b.Name));
        return families.AsReadOnly();
    }

    /// <summary>What a provider and the providers that were made from it share.</summary>
    private sealed class Core
    {
        internal Core(FontOptions options, DiagnosticsReporter reporter)
        {
            Options = options;
            Reporter = reporter;
        }

        internal FontOptions Options { get; }

        internal DiagnosticsReporter Reporter { get; }

        internal FaceCache Faces { get; } = new();

        internal OutlineCache Outlines { get; } = new();

        internal ShapingCache Shaping { get; } = new();

        internal void Clear()
        {
            Faces.Clear();
            Outlines.Clear();
            Shaping.Clear();
        }

        internal bool Disposed
        {
            get => _disposed;
            set => _disposed = value;
        }

        private volatile bool _disposed;
    }
}
