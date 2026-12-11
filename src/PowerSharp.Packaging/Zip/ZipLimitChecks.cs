// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Packaging.Zip;

/// <summary>
/// The limit checks that the ZIP layer makes before it allocates or reads anything that a value of the archive decides (FR-PKG-520,
/// FR-PKG-521, FR-PKG-527; spec 06 section 8.1, section 6.1 steps 1 and 3).
/// </summary>
/// <remarks>
/// <para>
/// The checks that come before the work are here, so that the order is in one place and can be tested: <c>MaxInputBytes</c> against the length
/// of the source before the pre-scan reads a byte (the length of a non-seekable source is its spooled length, which the loader of the
/// operation measures and checks before it hands the copy over, T05.05.02), and <c>MaxPackageEntries</c> against the entry count of the end
/// records before the directory reader allocates the table of entries. Both limits only fail: a failure reports PS0511 with the limit, the
/// configured value and the observed value, then throws <see cref="ResourceLimitExceededException"/>, and leaves nothing behind that a later
/// operation could trip over (the checks keep no state, and the budget and the buffers belong to the operation that failed).
/// </para>
/// <para>
/// The limits that apply to decompressed output (<c>MaxEntryUncompressedBytes</c>, <c>MaxTotalUncompressedBytes</c> and
/// <c>MaxCompressionRatio</c>, FR-PKG-522) are enforced on what is produced, by <see cref="DecompressionMonitorStream"/> inside
/// <see cref="ZipReader"/>, and never on the sizes that the archive declares: a declared size that lies is a size mismatch (PS0607), not a
/// limit, and a check against it would reject an honest reader of a damaged archive and pass a hostile one that declares small sizes. The
/// location of those failures names the entry (FR-PKG-527); the failures of this class happen before any entry is known and carry the byte
/// offset of the structure that was judged.
/// </para>
/// </remarks>
internal static class ZipLimitChecks
{
    /// <summary>
    /// Checks the length of the source against <c>MaxInputBytes</c> (FR-PKG-520). Call it before the first read of the source.
    /// </summary>
    /// <param name="scope">The operation scope: limits and diagnostics.</param>
    /// <param name="length">The length of the source in bytes, or the spooled length of a source that was copied.</param>
    /// <exception cref="ArgumentNullException"><paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The length is above <c>MaxInputBytes</c>, after PS0511 was reported.</exception>
    public static void CheckInputLength(OperationScope scope, long length)
    {
        ArgumentNullException.ThrowIfNull(scope);
        _ = scope.Budget.Check(LimitIds.MaxInputBytes, length);
    }

    /// <summary>
    /// Checks the entry count that the end records claim against <c>MaxPackageEntries</c> (FR-PKG-521) and returns the number of entries that
    /// the caller may allocate a table for. Call it before anything is allocated per entry.
    /// </summary>
    /// <param name="scope">The operation scope: limits and diagnostics.</param>
    /// <param name="entryCount">The entry count of the end records, already checked against the size of the central directory.</param>
    /// <param name="directoryOffset">The offset of the central directory, for the location of a failure.</param>
    /// <returns>
    /// <paramref name="entryCount"/> when it is within the limit; the limit when the limit is configured to clamp (PS0510), which none of the
    /// present actions of <c>MaxPackageEntries</c> does.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The count is above <c>MaxPackageEntries</c>, after PS0511 was reported.</exception>
    public static long CheckEntryCount(OperationScope scope, long entryCount, long directoryOffset)
    {
        ArgumentNullException.ThrowIfNull(scope);
        var location = new DiagnosticLocation(ByteOffset: directoryOffset);
        return scope.Budget.Check(LimitIds.MaxPackageEntries, entryCount, location) == LimitDecision.Clamp
            ? scope.Limits.MaxPackageEntries
            : entryCount;
    }
}
