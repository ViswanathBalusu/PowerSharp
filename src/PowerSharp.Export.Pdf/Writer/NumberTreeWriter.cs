// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;

namespace PowerSharp.Export.Pdf.Writer;

/// <summary>
/// Writes number trees (<c>/PageLabels</c>, <c>/ParentTree</c>) and name trees (<c>/Dests</c>, <c>/EmbeddedFiles</c>) as indirect objects
/// (ISO 32000-2 sections 7.9.6 and 7.9.7, spec 27 FR-PDF-044): the entries are split into leaf nodes of at most <see cref="MaxEntries"/>
/// entries, the nodes into intermediate nodes of at most <see cref="MaxEntries"/> kids, and so on up to one root, so that no array has
/// more than 128 elements (64 key and value pairs); every node but the root has <c>/Limits</c>.
/// </summary>
/// <remarks>
/// <para>
/// Keys are written in ascending order, which the format requires: integer keys numerically, name-tree keys byte by byte in the form in
/// which they are written. A name-tree key is a text string: printable ASCII is written as it is and anything else as UTF-16BE with the
/// byte-order mark, as <see cref="PdfValueWriter.WriteTextString"/> writes it. The input need not be sorted; equal keys are an error.
/// </para>
/// <para>
/// The root is allocated first and the other nodes when the node above them is written, top-down and level by level, so object numbers
/// follow first reference (FR-PDF-022). A tree of up to 64 entries is a single root with <c>/Nums</c> or <c>/Names</c> and no
/// <c>/Limits</c>, which the root must not have. The writer is stateless; the caller decides where in the file the tree goes (FR-PDF-040 puts
/// the name trees after the outline).
/// </para>
/// </remarks>
internal static class NumberTreeWriter
{
    /// <summary>The most entries in a leaf node and the most kids in an intermediate node (FR-PDF-044).</summary>
    public const int MaxEntries = 64;

    /// <summary>Writes a number tree.</summary>
    /// <typeparam name="TValue">The type of the values.</typeparam>
    /// <param name="objects">The object layer; no object may be open.</param>
    /// <param name="entries">The keys and values, at least one entry, in any order.</param>
    /// <param name="writeValue">Writes one value as a PDF value, for example a reference or a dictionary.</param>
    /// <returns>The object number of the root node.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="entries"/> is empty or two entries have the same key.</exception>
    public static int WriteNumberTree<TValue>(PdfObjectWriter objects, IReadOnlyList<KeyValuePair<int, TValue>> entries, Action<PdfValueWriter, TValue> writeValue)
    {
        ArgumentNullException.ThrowIfNull(objects);
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(writeValue);

        KeyValuePair<int, TValue>[] sorted = [.. entries];
        Array.Sort(sorted, static (left, right) => left.Key.CompareTo(right.Key));
        for (int index = 1; index < sorted.Length; index++)
        {
            if (sorted[index].Key == sorted[index - 1].Key)
            {
                throw new ArgumentException("The number tree has two entries with the key " + sorted[index].Key.ToString(CultureInfo.InvariantCulture) + ".", nameof(entries));
            }
        }

        var shape = TreeShape.For(sorted.Length, nameof(entries));
        return WriteTree(
            objects,
            shape,
            (values, index) => values.WriteInteger(sorted[index].Key),
            (values, index) => writeValue(values, sorted[index].Value),
            "Nums");
    }

    /// <summary>Writes a name tree.</summary>
    /// <typeparam name="TValue">The type of the values.</typeparam>
    /// <param name="objects">The object layer; no object may be open.</param>
    /// <param name="entries">The keys and values, at least one entry, in any order; the keys are text strings.</param>
    /// <param name="writeValue">Writes one value as a PDF value, for example a reference or a dictionary.</param>
    /// <returns>The object number of the root node.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="entries"/> is empty, a key is <see langword="null"/>, or two entries have the same key.</exception>
    public static int WriteNameTree<TValue>(PdfObjectWriter objects, IReadOnlyList<KeyValuePair<string, TValue>> entries, Action<PdfValueWriter, TValue> writeValue)
    {
        ArgumentNullException.ThrowIfNull(objects);
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(writeValue);

        var sorted = new NameEntry<TValue>[entries.Count];
        for (int index = 0; index < sorted.Length; index++)
        {
            KeyValuePair<string, TValue> entry = entries[index];
            if (entry.Key is null)
            {
                throw new ArgumentException("A name-tree key is null.", nameof(entries));
            }

            sorted[index] = new NameEntry<TValue>(EncodeKey(entry.Key), entry.Value);
        }

        Array.Sort(sorted, static (left, right) => left.Key.AsSpan().SequenceCompareTo(right.Key));
        for (int index = 1; index < sorted.Length; index++)
        {
            if (sorted[index].Key.AsSpan().SequenceEqual(sorted[index - 1].Key))
            {
                throw new ArgumentException("The name tree has two entries with the same key.", nameof(entries));
            }
        }

        var shape = TreeShape.For(sorted.Length, nameof(entries));
        return WriteTree(
            objects,
            shape,
            (values, index) => values.WriteLiteralString(sorted[index].Key),
            (values, index) => writeValue(values, sorted[index].Value),
            "Names");
    }

    // Printable ASCII as it is, everything else as UTF-16BE with the byte-order mark: the bytes that WriteTextString writes.
    private static byte[] EncodeKey(string key)
    {
        bool ascii = true;
        foreach (char c in key)
        {
            if (c is < ' ' or > '~')
            {
                ascii = false;
                break;
            }
        }

        if (ascii)
        {
            byte[] plain = new byte[key.Length];
            for (int index = 0; index < plain.Length; index++)
            {
                plain[index] = (byte)key[index];
            }

            return plain;
        }

        byte[] encoded = new byte[2 + (key.Length * 2)];
        encoded[0] = 0xFE;
        encoded[1] = 0xFF;
        for (int index = 0; index < key.Length; index++)
        {
            char c = key[index];
            if (char.IsHighSurrogate(c) && index + 1 < key.Length && char.IsLowSurrogate(key[index + 1]))
            {
                Put(encoded, 2 + (index * 2), c);
                Put(encoded, 2 + ((index + 1) * 2), key[index + 1]);
                index++;
                continue;
            }

            Put(encoded, 2 + (index * 2), char.IsSurrogate(c) ? '�' : c);
        }

        return encoded;

        static void Put(byte[] destination, int at, char c)
        {
            destination[at] = (byte)(c >> 8);
            destination[at + 1] = (byte)c;
        }
    }

    // writeKey writes the key of entry i, writeValue its value; arrayKey is the leaf array's key. Limits are written from the keys of the
    // first and last entry under a node.
    private static int WriteTree(
        PdfObjectWriter objects,
        TreeShape shape,
        Action<PdfValueWriter, int> writeKey,
        Action<PdfValueWriter, int> writeValue,
        string arrayKey)
    {
        int root = objects.AllocateObjectNumber();
        int[] numbers = [root];
        for (int level = shape.Levels - 1; level >= 1; level--)
        {
            int[] kidNumbers = new int[shape.NodeCounts[level - 1]];
            for (int node = 0; node < numbers.Length; node++)
            {
                int firstKid = node * MaxEntries;
                int kidCount = Math.Min(MaxEntries, kidNumbers.Length - firstKid);
                for (int kid = firstKid; kid < firstKid + kidCount; kid++)
                {
                    kidNumbers[kid] = objects.AllocateObjectNumber();
                }

                PdfValueWriter values = objects.BeginObject(numbers[node]);
                values.BeginDictionary();
                if (level != shape.Levels - 1)
                {
                    WriteLimits(values, writeKey, shape, level, node);
                }

                values.WriteName("Kids"u8);
                values.BeginArray();
                for (int kid = firstKid; kid < firstKid + kidCount; kid++)
                {
                    values.WriteReference(kidNumbers[kid]);
                }

                values.EndArray();
                values.EndDictionary();
                objects.EndObject();
            }

            numbers = kidNumbers;
        }

        for (int leaf = 0; leaf < numbers.Length; leaf++)
        {
            int first = leaf * MaxEntries;
            int last = Math.Min(first + MaxEntries, shape.EntryCount) - 1;
            PdfValueWriter values = objects.BeginObject(numbers[leaf]);
            values.BeginDictionary();
            if (shape.Levels > 1)
            {
                WriteLimits(values, writeKey, shape, 0, leaf);
            }

            values.WriteName(arrayKey);
            values.BeginArray();
            for (int index = first; index <= last; index++)
            {
                writeKey(values, index);
                writeValue(values, index);
            }

            values.EndArray();
            values.EndDictionary();
            objects.EndObject();
        }

        return root;
    }

    private static void WriteLimits(PdfValueWriter values, Action<PdfValueWriter, int> writeKey, TreeShape shape, int level, int node)
    {
        long span = TreeShape.EntriesPerNode(level);
        long first = node * span;
        long last = Math.Min(first + span, shape.EntryCount) - 1;
        values.WriteName("Limits"u8);
        values.BeginArray();
        writeKey(values, (int)first);
        writeKey(values, (int)last);
        values.EndArray();
    }

    // The levels of a tree over n entries: level 0 holds the leaves, the last level holds the root alone.
    private readonly record struct TreeShape(int EntryCount, int[] NodeCounts)
    {
        public int Levels => NodeCounts.Length;

        public static TreeShape For(int entryCount, string parameterName)
        {
            if (entryCount == 0)
            {
                throw new ArgumentException("A tree needs at least one entry; leave the tree out instead.", parameterName);
            }

            List<int> counts = [(entryCount + MaxEntries - 1) / MaxEntries];
            while (counts[^1] > 1)
            {
                counts.Add((counts[^1] + MaxEntries - 1) / MaxEntries);
            }

            return new TreeShape(entryCount, [.. counts]);
        }

        // The entries under a full node of a level: 64 to the power of level + 1.
        public static long EntriesPerNode(int level)
        {
            long entries = MaxEntries;
            for (int step = 0; step < level; step++)
            {
                entries *= MaxEntries;
            }

            return entries;
        }
    }

    private readonly record struct NameEntry<TValue>(byte[] Key, TValue Value);
}
