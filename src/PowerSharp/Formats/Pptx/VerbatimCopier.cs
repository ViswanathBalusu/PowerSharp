// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Packaging.Zip;

namespace PowerSharp.Formats.Pptx;

/// <summary>
/// The source of the compressed bytes of the entries of the package a presentation was loaded from: what the PPTX reader keeps so that a save can copy
/// unchanged parts without decompressing and compressing them again (spec 06 FR-PKG-014, FR-PKG-067; spec 21 FR-PPTX-067).
/// </summary>
/// <remarks>
/// The implementation opens the entry through the public raw-entry API of chapter 06 (<see cref="ZipPackageReader.OpenRawEntry"/>, FR-PKG-067), which
/// returns the compressed bytes with the method, the CRC-32 and the sizes of the entry; it finds the entry by its item name, ignoring the case of ASCII
/// letters as part names compare. <see cref="ZipRawEntrySource"/> is the implementation of the loader.
/// </remarks>
internal interface IRawEntrySource
{
    /// <summary>Opens the compressed bytes of an entry of the source archive.</summary>
    /// <param name="itemName">The ZIP item name of the entry, without a leading slash, as the plan gives it (<see cref="EntryDecision.SourceItemName"/>).</param>
    /// <returns>The raw entry; the caller disposes it.</returns>
    RawZipEntry OpenRawEntry(string itemName);
}

/// <summary>
/// Copies the entries that the dirty-part planner keeps verbatim into the archive of a save, with their compressed bytes, method, CRC-32 and sizes as the
/// source has them (spec 21 FR-PPTX-067, section 6.6; spec 06 FR-PKG-061, FR-PKG-067).
/// </summary>
/// <remarks>
/// <para>
/// The copy is <see cref="DeterministicZipWriter.CopyRawEntry"/>: nothing is decompressed or compressed again, the CRC-32 of the source entry is verified
/// once before it is trusted (a mismatch fails the save with PS0606 before a byte of the entry is written), Zip64 fields are added only where the new
/// offset needs them, and the entry carries the timestamp of the writer's options (<c>ZipTimestamp</c>, FR-PPTX-066). The item name is the one of the
/// saved package, so a part that was renamed but not changed is copied under its new name.
/// </para>
/// <para>
/// The writer of the save walks the entries of <see cref="ZipEntryOrderer.Order"/> and calls <see cref="TryCopy"/> for each: an entry that the plan keeps is
/// copied and the call returns <see langword="true"/>; for any other the call returns <see langword="false"/> and the writer serializes the entry.
/// </para>
/// </remarks>
internal static class VerbatimCopier
{
    /// <summary>Copies an entry of the archive when the plan keeps it verbatim.</summary>
    /// <param name="zip">The archive of the save.</param>
    /// <param name="source">The compressed entries of the source package.</param>
    /// <param name="plan">The plan of the save.</param>
    /// <param name="entry">The entry, from <see cref="ZipEntryOrderer.Order"/>.</param>
    /// <returns><see langword="true"/> when the entry was copied; <see langword="false"/> when it is to be written from the model.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="zip"/>, <paramref name="source"/> or <paramref name="plan"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The entry is not planned (see <see cref="DirtyPartPlan.GetDecision"/>), or its name is a duplicate in the archive.</exception>
    /// <exception cref="InvalidOperationException">An entry of the archive is open, or the archive is finished or faulted.</exception>
    /// <exception cref="Primitives.Diagnostics.CorruptDocumentException">The CRC-32 of the source entry differs from its data (PS0606) or its data cannot be read (PS0610).</exception>
    /// <exception cref="Primitives.Diagnostics.PowerSharpException">The archive would need Zip64 and the options forbid it (PS0620).</exception>
    public static bool TryCopy(DeterministicZipWriter zip, IRawEntrySource source, DirtyPartPlan plan, ZipEntryPlan entry)
    {
        ArgumentNullException.ThrowIfNull(zip);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(plan);
        EntryDecision decision = plan.GetDecision(entry);
        if (!decision.IsVerbatim)
        {
            return false;
        }

        Copy(zip, source, decision.SourceItemName!, entry.ItemName);
        return true;
    }

    /// <summary>Copies one entry of the source archive into the archive of the save.</summary>
    /// <param name="zip">The archive of the save.</param>
    /// <param name="source">The compressed entries of the source package.</param>
    /// <param name="sourceItemName">The item name of the entry in the source archive.</param>
    /// <param name="itemName">The item name to write.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="itemName"/> is empty, not well-formed or a duplicate in the archive.</exception>
    /// <exception cref="InvalidOperationException">An entry of the archive is open, or the archive is finished or faulted.</exception>
    public static void Copy(DeterministicZipWriter zip, IRawEntrySource source, string sourceItemName, string itemName)
    {
        ArgumentNullException.ThrowIfNull(zip);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(sourceItemName);
        ArgumentNullException.ThrowIfNull(itemName);
        using RawZipEntry raw = source.OpenRawEntry(sourceItemName);
        zip.CopyRawEntry(raw, itemName);
    }
}

/// <summary>
/// The raw entries of a package that was opened as a ZIP archive: the <see cref="IRawEntrySource"/> that the PPTX loader hands to a save, over the
/// public raw-entry opener of the packaging layer (<see cref="ZipPackageReader.OpenRawEntry"/>, FR-PKG-014, FR-PKG-067).
/// </summary>
/// <remarks>
/// <para>
/// An entry is found by its item name, ignoring the case of ASCII letters as part names compare (FR-PPTX-033), so a source that spells an item in
/// another case than the canonical part name is still found. Only entries that the reader can read are listed: a folder item, an entry whose
/// name is a duplicate of an earlier one up to ASCII case, an encrypted entry and one with an unknown method have no raw bytes to give, and the planner
/// never plans them as verbatim (it asks the package layer, not this source, which entries it can copy).
/// </para>
/// <para>
/// The source does not own the reader. The raw entries it opens belong to the operation scope of the reader, so the loader keeps that operation open
/// for as long as the presentation can be saved from its source.
/// </para>
/// </remarks>
internal sealed class ZipRawEntrySource : IRawEntrySource
{
    private readonly ZipPackageReader _reader;
    private readonly Dictionary<string, ZipPackageEntry> _byName = new(AsciiCaseInsensitiveComparer.Instance);

    /// <summary>Initializes a source over an opened archive.</summary>
    /// <param name="reader">The reader of the source archive; it stays owned by the caller.</param>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/> is <see langword="null"/>.</exception>
    public ZipRawEntrySource(ZipPackageReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        _reader = reader;
        foreach (ZipPackageEntry entry in reader.Entries)
        {
            if (entry.IsReadable && !entry.IsFolder)
            {
                _byName.TryAdd(entry.Name, entry);
            }
        }
    }

    /// <inheritdoc/>
    /// <exception cref="ArgumentNullException"><paramref name="itemName"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The archive has no readable entry with the name.</exception>
    /// <exception cref="ObjectDisposedException">The reader or its operation scope was disposed or has ended.</exception>
    public RawZipEntry OpenRawEntry(string itemName)
    {
        ArgumentNullException.ThrowIfNull(itemName);
        if (!_byName.TryGetValue(itemName, out ZipPackageEntry? entry))
        {
            throw new ArgumentException("The source archive has no readable entry named " + itemName + ".", nameof(itemName));
        }

        return _reader.OpenRawEntry(entry);
    }

    /// <summary>Compares item names for equality up to the case of ASCII letters.</summary>
    private sealed class AsciiCaseInsensitiveComparer : IEqualityComparer<string>
    {
        public static readonly AsciiCaseInsensitiveComparer Instance = new();

        public bool Equals(string? x, string? y)
        {
            if (x is null || y is null)
            {
                return ReferenceEquals(x, y);
            }

            return EqualsIgnoringAsciiCase(x, y);
        }

        public int GetHashCode(string obj)
        {
            var hash = default(HashCode);
            foreach (char c in obj)
            {
                hash.Add(Fold(c));
            }

            return hash.ToHashCode();
        }

        private static bool EqualsIgnoringAsciiCase(string x, string y)
        {
            if (x.Length != y.Length)
            {
                return false;
            }

            for (int i = 0; i < x.Length; i++)
            {
                if (Fold(x[i]) != Fold(y[i]))
                {
                    return false;
                }
            }

            return true;
        }

        private static char Fold(char c)
        {
            return c is >= 'A' and <= 'Z' ? (char)(c + 32) : c;
        }
    }
}
