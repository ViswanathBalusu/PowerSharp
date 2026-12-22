// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Packaging.Zip;

/// <summary>
/// Writes a copy of a ZIP archive in which only some items differ: every other entry keeps its compressed bytes, method, CRC-32 and sizes, in
/// the order of the central directory (FR-PKG-061; spec 21 FR-PPTX-261).
/// </summary>
public static class ZipPatcher
{
    /// <summary>Copies <paramref name="source"/> to <paramref name="output"/> with the given items replaced and added.</summary>
    /// <param name="source">The archive: readable and seekable. It is not closed.</param>
    /// <param name="output">The writable stream that receives the copy. It is not closed.</param>
    /// <param name="replaced">
    /// New content by item name, compared ignoring case. A part that the source stores in pieces is replaced by one item of its name. A name that
    /// the source does not have is ignored.
    /// </param>
    /// <param name="added">New items, written in this order after the last entry under <paramref name="addAfterPrefix"/>, or at the end when there is none.</param>
    /// <param name="addAfterPrefix">The start of an item name, such as <c>docProps/</c>, that the new items follow.</param>
    /// <param name="scope">The operation: limits, diagnostics and cancellation.</param>
    /// <remarks>Folder entries are kept. Entries that the package reader ignores (duplicate names, unusable data) are not copied; they are reported.</remarks>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="CorruptDocumentException">The archive is damaged beyond recovery, or the CRC-32 of a copied entry differs from its data.</exception>
    /// <exception cref="ResourceLimitExceededException">A limit is exceeded (PS0511).</exception>
    public static void Rewrite(
        Stream source,
        Stream output,
        IReadOnlyDictionary<string, ReadOnlyMemory<byte>> replaced,
        IReadOnlyList<KeyValuePair<string, ReadOnlyMemory<byte>>> added,
        string addAfterPrefix,
        OperationScope scope)
    {
        Rewrite(source, output, replaced, added, addAfterPrefix, new ZipWriteOptions(), null, scope);
    }

    /// <summary>Copies <paramref name="source"/> to <paramref name="output"/> with the given items replaced and added, with the options of a save.</summary>
    /// <param name="source">The archive: readable and seekable. It is not closed.</param>
    /// <param name="output">The writable stream that receives the copy. It is not closed.</param>
    /// <param name="replaced">New content by item name, as for the other overload.</param>
    /// <param name="added">
    /// New items, written in this order after the last entry under <paramref name="addAfterPrefix"/>, or at the end when there is none. An item that was
    /// already written as a replacement is not written again, so a caller that does not know whether the source has it can give it in both.
    /// </param>
    /// <param name="addAfterPrefix">The start of an item name that the new items follow.</param>
    /// <param name="options">The options of the archive; the content of copied entries is not compressed again.</param>
    /// <param name="progress">The phase that counts the bytes written, or <see langword="null"/> to begin a phase of the whole operation.</param>
    /// <param name="scope">The operation: limits, diagnostics and cancellation.</param>
    /// <exception cref="ArgumentNullException">An argument other than <paramref name="progress"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="options"/> are invalid.</exception>
    /// <exception cref="CorruptDocumentException">The archive is damaged beyond recovery, or the CRC-32 of a copied entry differs from its data.</exception>
    /// <exception cref="ResourceLimitExceededException">A limit is exceeded (PS0511).</exception>
    public static void Rewrite(
        Stream source,
        Stream output,
        IReadOnlyDictionary<string, ReadOnlyMemory<byte>> replaced,
        IReadOnlyList<KeyValuePair<string, ReadOnlyMemory<byte>>> added,
        string addAfterPrefix,
        ZipWriteOptions options,
        ProgressScope? progress,
        OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(replaced);
        ArgumentNullException.ThrowIfNull(added);
        ArgumentNullException.ThrowIfNull(addAfterPrefix);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(scope);
        var replacements = new Dictionary<string, ReadOnlyMemory<byte>>(replaced, StringComparer.OrdinalIgnoreCase);
        source.Position = 0;
        var directory = ZipDirectory.Scan(source, new ZipReadOptions { Recovery = ZipRecoveryMode.OnFailure }, scope);
        using var zip = new ZipReader(source, directory, scope);
        var validity = ZipEntryValidity.Evaluate(source, scope, directory);
        using var writer = new DeterministicZipWriter(output, options, scope, progress);
        int insertAfter = -1;
        for (int i = 0; i < directory.Entries.Length; i++)
        {
            if (directory.Entries[i].Name.StartsWith(addAfterPrefix, StringComparison.OrdinalIgnoreCase))
            {
                insertAfter = i;
            }
        }

        var written = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < directory.Entries.Length; i++)
        {
            ZipEntryInfo entry = directory.Entries[i];
            int piece = entry.Name.IndexOf("/[", StringComparison.Ordinal);
            string item = piece > 0 && entry.Name.EndsWith(".piece", StringComparison.OrdinalIgnoreCase) ? entry.Name[..piece] : entry.Name;
            if (validity.Entries[i].Disposition == ZipEntryDisposition.Folder)
            {
                using Stream folder = writer.CreateEntry(entry.Name, EntryCompression.Store);
            }
            else if (validity.Entries[i].IsReadable)
            {
                if (replacements.TryGetValue(item, out ReadOnlyMemory<byte> content))
                {
                    if (written.Add(item))
                    {
                        Add(writer, item, content);
                    }
                }
                else
                {
                    using RawZipEntry raw = zip.OpenRawEntry(entry);
                    writer.CopyRawEntry(raw);
                }
            }

            if (i == insertAfter)
            {
                AddAll(writer, added, written);
            }
        }

        if (insertAfter < 0)
        {
            AddAll(writer, added, written);
        }

        writer.Finish();
    }

    private static void AddAll(DeterministicZipWriter writer, IReadOnlyList<KeyValuePair<string, ReadOnlyMemory<byte>>> added, HashSet<string> written)
    {
        foreach ((string item, ReadOnlyMemory<byte> content) in added)
        {
            if (!written.Contains(item))
            {
                Add(writer, item, content);
            }
        }
    }

    private static void Add(DeterministicZipWriter writer, string item, ReadOnlyMemory<byte> content)
    {
        using Stream entry = writer.CreateEntry(item);
        entry.Write(content.Span);
    }
}
