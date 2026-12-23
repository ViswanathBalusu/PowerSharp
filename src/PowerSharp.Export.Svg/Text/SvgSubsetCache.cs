// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Export.Svg.Text;

/// <summary>
/// The last font files that were made from a face (NFR-SVG-001). Cutting and compressing a subset takes longer than all the rest of a page, and the pages of a deck, or one page exported
/// again after an edit, often use the same characters.
/// </summary>
/// <remarks>
/// A font file depends on the face, which never changes, on the characters, on whether the layout tables are kept and on the format, and those are the key; nothing of a presentation
/// takes part. The entries live as long as the face, at most <see cref="MaxEntries"/> of at most <see cref="MaxBytes"/> together. All members may be called from any thread.
/// </remarks>
internal sealed class SvgSubsetCache
{
    /// <summary>The most files that are kept for a face.</summary>
    internal const int MaxEntries = 16;

    /// <summary>The most bytes that are kept for a face; a larger file is not kept.</summary>
    internal const int MaxBytes = 2 << 20;

    private static readonly ConditionalWeakTable<FontFace, SvgSubsetCache> s_caches = [];

    private readonly Lock _lock = new();

    // The latest used is the last.
    private readonly List<Entry> _entries = [];
    private int _bytes;
    private int _canSubset;

    /// <summary>Gets the number of files that are kept.</summary>
    internal int Count
    {
        get
        {
            lock (_lock)
            {
                return _entries.Count;
            }
        }
    }

    /// <summary>Gets the cache of a face.</summary>
    /// <param name="face">The face.</param>
    /// <returns>The cache.</returns>
    public static SvgSubsetCache For(FontFace face)
    {
        ArgumentNullException.ThrowIfNull(face);
        return s_caches.GetValue(face, static _ => new SvgSubsetCache());
    }

    /// <summary>Tells whether a subset of the face can be made; it is tried once.</summary>
    /// <param name="face">The face of this cache.</param>
    /// <param name="attempt">Makes the attempt.</param>
    /// <returns><see langword="true"/> when it can.</returns>
    public bool CanSubset(FontFace face, Func<FontFace, bool> attempt)
    {
        ArgumentNullException.ThrowIfNull(attempt);
        int known = Volatile.Read(ref _canSubset);
        if (known == 0)
        {
            known = attempt(face) ? 1 : -1;
            Volatile.Write(ref _canSubset, known);
        }

        return known > 0;
    }

    /// <summary>Gets the file with the characters of a font.</summary>
    /// <param name="font">The font of the export; its face is the one of this cache.</param>
    /// <param name="woff2">Whether the file is WOFF2, else WOFF.</param>
    /// <param name="reporter">The diagnostics.</param>
    /// <returns>The file; it must not be changed.</returns>
    public byte[] GetOrAdd(SvgFontFace font, bool woff2, DiagnosticsReporter? reporter)
    {
        ArgumentNullException.ThrowIfNull(font);
        int[] codePoints = [.. font.CodePoints];
        lock (_lock)
        {
            if (Find(codePoints, font.NeedsLayout, woff2) is { } known)
            {
                return known;
            }
        }

        // Two threads may make the same file; they get the same bytes.
        byte[] file = SvgFontEmbedder.BuildNew(font, woff2, reporter);
        if (file.Length <= MaxBytes)
        {
            lock (_lock)
            {
                if (Find(codePoints, font.NeedsLayout, woff2) is null)
                {
                    _entries.Add(new Entry(codePoints, font.NeedsLayout, woff2, file));
                    _bytes += file.Length;
                    while (_entries.Count > MaxEntries || _bytes > MaxBytes)
                    {
                        _bytes -= _entries[0].File.Length;
                        _entries.RemoveAt(0);
                    }
                }
            }
        }

        return file;
    }

    private byte[]? Find(int[] codePoints, bool needsLayout, bool woff2)
    {
        for (int i = _entries.Count - 1; i >= 0; i--)
        {
            Entry entry = _entries[i];
            if (entry.NeedsLayout == needsLayout && entry.IsWoff2 == woff2 && entry.CodePoints.AsSpan().SequenceEqual(codePoints))
            {
                _entries.RemoveAt(i);
                _entries.Add(entry);
                return entry.File;
            }
        }

        return null;
    }

    private sealed record Entry(int[] CodePoints, bool NeedsLayout, bool IsWoff2, byte[] File);
}
