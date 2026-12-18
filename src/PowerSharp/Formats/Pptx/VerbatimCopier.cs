// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Packaging.Zip;

namespace PowerSharp.Formats.Pptx;

/// <summary>
/// The source of the compressed bytes of the entries of the package a presentation was loaded from: what the PPTX reader keeps so that a save can copy
/// unchanged parts without decompressing and compressing them again (spec 06 FR-PKG-014, FR-PKG-067; spec 21 FR-PPTX-067).
/// </summary>
/// <remarks>
/// The implementation opens the entry through the raw-entry API of chapter 06 (<c>ZipReader.OpenRawEntry</c>), which returns the compressed bytes with
/// the method, the CRC-32 and the sizes of the entry; it finds the entry by its item name, ignoring the case of ASCII letters as part names compare.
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
