// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Import.Pdf.Syntax;

/// <summary>
/// A dictionary (ISO 32000-2 section 7.3.7, spec 31 FR-IMP-025): name keys with values, immutable once made.
/// </summary>
/// <remarks>
/// <para>
/// The standard says that keys of a dictionary are unique, and damaged or sloppy files repeat them; a lookup then has to use the last occurrence
/// (FR-IMP-025), which is what a reader that processes the file front to back and overwrites ends with. The constructor resolves this once: each key
/// appears once, with the value of its last occurrence, at the position of its first occurrence. That keeps the order of <see cref="Keys"/> stable and
/// close to the order of the file, and it is all that a later reader sees, so no lookup scans for "the last one".
/// </para>
/// <para>
/// An entry whose value is the null object is dropped, because section 7.3.9 makes it equivalent to an absent entry. The rule applies after the
/// duplicates are resolved, so <c>/A 1 /A null</c> is an absent <c>/A</c>. As a result <see cref="Get(PdfName)"/> never returns a <see cref="PdfNull"/>:
/// a key is present with a value that is not null, or it is absent. An entry whose value is an indirect reference is kept as the reference, even when it
/// points to nothing; resolving belongs to the object store (FR-IMP-028), so the typed accessors return <see langword="null"/> for a reference as they do for
/// any other kind that they are not asked for, apart from <see cref="GetReference(PdfName)"/>.
/// </para>
/// <para>
/// A lookup by <see cref="PdfName"/> is a reference comparison first (the names of one document are interned, FR-IMP-024) and a byte comparison when the
/// references differ, so it also works with a key from another table. Up to <see cref="IndexThreshold"/> entries are searched linearly; larger
/// dictionaries, for example the resources of a page with hundreds of images, get a hash index when they are made, so reading never changes the object.
/// </para>
/// </remarks>
internal sealed class PdfDictionary : PdfObject
{
    /// <summary>The number of entries above which a dictionary builds a hash index.</summary>
    internal const int IndexThreshold = 8;

    private readonly PdfName[] _keys;
    private readonly PdfObject[] _values;
    private readonly Dictionary<PdfName, int>? _index;
    private readonly Dictionary<PdfName, int>.AlternateLookup<ReadOnlySpan<byte>> _spanIndex;

    /// <summary>Initializes a dictionary from entries in the order of the file; duplicate keys resolve to the last occurrence and null values are dropped.</summary>
    /// <param name="entries">The entries as the parser read them, duplicates included.</param>
    /// <exception cref="ArgumentException">A key or a value is <see langword="null"/>; the PDF null is <see cref="PdfNull.Instance"/>.</exception>
    public PdfDictionary(ReadOnlySpan<KeyValuePair<PdfName, PdfObject>> entries)
    {
        int count = entries.Length;
        var keys = new PdfName[count];
        var values = new PdfObject[count];
        int used = 0;

        // The index is built while the duplicates are resolved when the input is large, so that a dictionary of n entries costs n and not n squared.
        Dictionary<PdfName, int>? index = count > IndexThreshold ? new Dictionary<PdfName, int>(count, NameComparer.Instance) : null;
        foreach (KeyValuePair<PdfName, PdfObject> entry in entries)
        {
            if (entry.Key is null || entry.Value is null)
            {
                throw new ArgumentException("A dictionary entry has a null key or a null value; the PDF null is PdfNull.Instance.", nameof(entries));
            }

            int position = -1;
            if (index is not null)
            {
                if (index.TryGetValue(entry.Key, out int found))
                {
                    position = found;
                }
            }
            else
            {
                for (int i = 0; i < used; i++)
                {
                    if (keys[i].Equals(entry.Key))
                    {
                        position = i;
                        break;
                    }
                }
            }

            if (position >= 0)
            {
                values[position] = entry.Value;
            }
            else
            {
                keys[used] = entry.Key;
                values[used] = entry.Value;
                index?.Add(entry.Key, used);
                used++;
            }
        }

        // Null values are dropped last, after the last occurrence has won.
        int kept = 0;
        for (int i = 0; i < used; i++)
        {
            if (values[i].Kind != PdfObjectKind.Null)
            {
                keys[kept] = keys[i];
                values[kept] = values[i];
                kept++;
            }
        }

        if (kept != count)
        {
            Array.Resize(ref keys, kept);
            Array.Resize(ref values, kept);
        }

        _keys = keys;
        _values = values;
        if (kept > IndexThreshold)
        {
            if (kept != used || index is null)
            {
                // Entries moved when null values were dropped, so the index is built again from the final arrays.
                index = new Dictionary<PdfName, int>(kept, NameComparer.Instance);
                for (int i = 0; i < kept; i++)
                {
                    index.Add(keys[i], i);
                }
            }

            _index = index;
            _spanIndex = index.GetAlternateLookup<ReadOnlySpan<byte>>();
        }
    }

    /// <summary>Gets the dictionary without entries.</summary>
    public static PdfDictionary Empty { get; } = new(default);

    /// <summary>Gets the number of entries.</summary>
    public int Count => _keys.Length;

    /// <summary>Gets the keys, each once, in the order of the first occurrence in the file.</summary>
    public ReadOnlySpan<PdfName> Keys => _keys;

    /// <summary>Gets the values, in the order of <see cref="Keys"/>; none is the null object.</summary>
    public ReadOnlySpan<PdfObject> Values => _values;

    /// <inheritdoc />
    public override PdfObjectKind Kind => PdfObjectKind.Dictionary;

    /// <summary>Gets the value of a key.</summary>
    /// <param name="key">The key.</param>
    /// <returns>The value of the last occurrence of the key, or <see langword="null"/> when the key is absent or its value is the null object.</returns>
    public PdfObject? this[PdfName key] => Get(key);

    /// <summary>Gets the value of a key.</summary>
    /// <param name="key">The key.</param>
    /// <returns>The value of the last occurrence of the key, or <see langword="null"/> when the key is absent or its value is the null object.</returns>
    public PdfObject? Get(PdfName key)
    {
        int position = IndexOf(key);
        return position < 0 ? null : _values[position];
    }

    /// <summary>Gets the value of a key given by its decoded bytes, for a key that is not at hand as an interned name.</summary>
    /// <param name="key">The bytes of the key, without the solidus.</param>
    /// <returns>The value, or <see langword="null"/> when the key is absent or its value is the null object.</returns>
    public PdfObject? Get(ReadOnlySpan<byte> key)
    {
        int position = IndexOf(key);
        return position < 0 ? null : _values[position];
    }

    /// <summary>Tells whether the dictionary has a key with a value that is not null.</summary>
    /// <param name="key">The key.</param>
    /// <returns><see langword="true"/> when <see cref="Get(PdfName)"/> would return a value.</returns>
    public bool ContainsKey(PdfName key)
    {
        return IndexOf(key) >= 0;
    }

    /// <summary>Tells whether the dictionary has a key given by its decoded bytes.</summary>
    /// <param name="key">The bytes of the key, without the solidus.</param>
    /// <returns><see langword="true"/> when <see cref="Get(ReadOnlySpan{byte})"/> would return a value.</returns>
    public bool ContainsKey(ReadOnlySpan<byte> key)
    {
        return IndexOf(key) >= 0;
    }

    /// <summary>Gets the value of a key when it is a boolean.</summary>
    /// <param name="key">The key.</param>
    /// <returns>The value, or <see langword="null"/> when the key is absent or its value is of another kind.</returns>
    public bool? GetBoolean(PdfName key)
    {
        return Get(key)?.AsBoolean();
    }

    /// <summary>Gets the value of a key when it is an integer.</summary>
    /// <param name="key">The key.</param>
    /// <returns>The value, or <see langword="null"/> when the key is absent or its value is of another kind, a real included.</returns>
    public long? GetInteger(PdfName key)
    {
        return Get(key)?.AsInteger();
    }

    /// <summary>Gets the value of a key when it is an integer or a real.</summary>
    /// <param name="key">The key.</param>
    /// <returns>The value, or <see langword="null"/> when the key is absent or its value is of another kind.</returns>
    public double? GetNumber(PdfName key)
    {
        return Get(key)?.AsNumber();
    }

    /// <summary>Gets the value of a key when it is a string.</summary>
    /// <param name="key">The key.</param>
    /// <returns>The value, or <see langword="null"/> when the key is absent or its value is of another kind.</returns>
    public PdfString? GetString(PdfName key)
    {
        return Get(key)?.AsString();
    }

    /// <summary>Gets the value of a key when it is a name.</summary>
    /// <param name="key">The key.</param>
    /// <returns>The value, or <see langword="null"/> when the key is absent or its value is of another kind.</returns>
    public PdfName? GetName(PdfName key)
    {
        return Get(key)?.AsName();
    }

    /// <summary>Gets the value of a key when it is an array.</summary>
    /// <param name="key">The key.</param>
    /// <returns>The value, or <see langword="null"/> when the key is absent or its value is of another kind.</returns>
    public PdfArray? GetArray(PdfName key)
    {
        return Get(key)?.AsArray();
    }

    /// <summary>Gets the value of a key when it is a dictionary; a stream is not a dictionary here.</summary>
    /// <param name="key">The key.</param>
    /// <returns>The value, or <see langword="null"/> when the key is absent or its value is of another kind.</returns>
    public PdfDictionary? GetDictionary(PdfName key)
    {
        return Get(key)?.AsDictionary();
    }

    /// <summary>Gets the value of a key when it is a stream.</summary>
    /// <param name="key">The key.</param>
    /// <returns>The value, or <see langword="null"/> when the key is absent or its value is of another kind.</returns>
    public PdfStream? GetStream(PdfName key)
    {
        return Get(key)?.AsStream();
    }

    /// <summary>Gets the value of a key when it is an indirect reference, which is not followed.</summary>
    /// <param name="key">The key.</param>
    /// <returns>The value, or <see langword="null"/> when the key is absent or its value is of another kind.</returns>
    public PdfReference? GetReference(PdfName key)
    {
        return Get(key)?.AsReference();
    }

    /// <inheritdoc />
    public override string ToString()
    {
        return "<<" + Count.ToString(System.Globalization.CultureInfo.InvariantCulture) + " entries>>";
    }

    private int IndexOf(PdfName key)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (_index is not null)
        {
            return _index.TryGetValue(key, out int found) ? found : -1;
        }

        // Interned names of one document match by reference, so the byte comparison only runs for a different name or a key of another table.
        PdfName[] keys = _keys;
        for (int i = 0; i < keys.Length; i++)
        {
            if (ReferenceEquals(keys[i], key))
            {
                return i;
            }
        }

        for (int i = 0; i < keys.Length; i++)
        {
            if (keys[i].Equals(key))
            {
                return i;
            }
        }

        return -1;
    }

    private int IndexOf(ReadOnlySpan<byte> key)
    {
        if (_index is not null)
        {
            return _spanIndex.TryGetValue(key, out int found) ? found : -1;
        }

        PdfName[] keys = _keys;
        for (int i = 0; i < keys.Length; i++)
        {
            if (keys[i].Equals(key))
            {
                return i;
            }
        }

        return -1;
    }

    // Names compare byte by byte; the span form lets a lookup start from bytes without making a name first.
    private sealed class NameComparer : IEqualityComparer<PdfName>, IAlternateEqualityComparer<ReadOnlySpan<byte>, PdfName>
    {
        public static NameComparer Instance { get; } = new();

        public bool Equals(PdfName? x, PdfName? y)
        {
            return x is null ? y is null : x.Equals(y);
        }

        public int GetHashCode(PdfName obj)
        {
            return obj.GetHashCode();
        }

        public bool Equals(ReadOnlySpan<byte> alternate, PdfName other)
        {
            return other.Equals(alternate);
        }

        public int GetHashCode(ReadOnlySpan<byte> alternate)
        {
            return PdfName.HashOf(alternate);
        }

        public PdfName Create(ReadOnlySpan<byte> alternate)
        {
            return new PdfName(alternate.ToArray());
        }
    }
}
