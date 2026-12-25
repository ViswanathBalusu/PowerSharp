// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Vba;

/// <summary>
/// The fixed bounds of what is read from a VBA project (spec 33 section 8.1, FR-VBA-180). The readers of each structure enforce them before they
/// allocate (FR-VBA-181); this is the one place that states their values and the names that a limit failure (PS0511) carries.
/// </summary>
/// <remarks>
/// The bounds of the compound file itself, <c>MaxCfbDirectoryEntries</c> and <c>MaxCfbStreamBytes</c>, are resource limits of the operation and
/// apply as well.
/// </remarks>
internal static class VbaLimits
{
    /// <summary>The most bytes the compound file of a project may have.</summary>
    internal const long MaxProjectBytes = 256L * 1024 * 1024;

    /// <summary>The most bytes one compressed stream may decompress to.</summary>
    internal const long MaxDecompressedStreamBytes = 128L * 1024 * 1024;

    /// <summary>The most decompressed bytes for each compressed byte. The densest container of the format has fewer than 700 for each.</summary>
    internal const int MaxExpansionRatio = 2000;

    /// <summary>The most modules of a project.</summary>
    internal const int MaxModules = 10_000;

    /// <summary>The most references of a project.</summary>
    internal const int MaxReferences = 10_000;

    /// <summary>The most bytes the source of one module may have once decompressed.</summary>
    internal const long MaxModuleSourceBytes = 32L * 1024 * 1024;

    /// <summary>The most bytes the streams of one designer storage may have.</summary>
    internal const long MaxDesignerStorageBytes = 64L * 1024 * 1024;

    /// <summary>The most records of the <c>dir</c> stream.</summary>
    internal const int MaxDirRecords = 1_000_000;

    /// <summary>How many <c>dir</c> records are read between two looks at the cancellation token (FR-VBA-185).</summary>
    internal const int DirRecordsPerCancellationCheck = 100_000;

    /// <summary>The most bytes of the <c>PROJECT</c> stream and of the <c>PROJECTwm</c> stream, which are read as one piece.</summary>
    internal const long MaxProjectTextStreamBytes = 16L * 1024 * 1024;

    /// <summary>The most bytes that the decompressed sources, the designer storages and the preserved entries of one project may have together.</summary>
    internal const long MaxProjectContentBytes = 256L * 1024 * 1024;

    /// <summary>The name of the limit <see cref="MaxProjectBytes"/>.</summary>
    internal const string ProjectBytesName = "MaxVbaProjectBytes";

    /// <summary>The name of the limit <see cref="MaxDecompressedStreamBytes"/> for a stream whose compressed size already shows that it is larger.</summary>
    internal const string DecompressedStreamBytesName = "MaxVbaDecompressedStreamBytes";

    /// <summary>The name of the limit <see cref="MaxModules"/>.</summary>
    internal const string ModulesName = "MaxVbaModules";

    /// <summary>The name of the limit <see cref="MaxReferences"/>.</summary>
    internal const string ReferencesName = "MaxVbaReferences";

    /// <summary>The name of the limit <see cref="MaxModuleSourceBytes"/>.</summary>
    internal const string ModuleSourceBytesName = "MaxVbaModuleSourceBytes";

    /// <summary>The name of the limit <see cref="MaxDesignerStorageBytes"/> for a designer storage.</summary>
    internal const string DesignerStorageBytesName = "MaxVbaDesignerStorageBytes";

    /// <summary>The name of the limit <see cref="MaxDesignerStorageBytes"/> for a preserved stream, which has the same bound.</summary>
    internal const string PreservedStreamBytesName = "MaxVbaPreservedStreamBytes";

    /// <summary>The name of the limit <see cref="MaxProjectTextStreamBytes"/> for the <c>PROJECT</c> stream.</summary>
    internal const string ProjectStreamBytesName = "MaxVbaProjectStreamBytes";

    /// <summary>The name of the limit <see cref="MaxProjectTextStreamBytes"/> for the <c>PROJECTwm</c> stream.</summary>
    internal const string ProjectWmStreamBytesName = "MaxVbaProjectWmStreamBytes";

    /// <summary>The name of the limit <see cref="MaxProjectContentBytes"/>.</summary>
    internal const string ProjectContentBytesName = "MaxVbaProjectContentBytes";

    /// <summary>Checks the size of the compound file of a project.</summary>
    /// <param name="length">The size in bytes.</param>
    /// <param name="scope">The operation scope.</param>
    /// <exception cref="ResourceLimitExceededException">The size is above <see cref="MaxProjectBytes"/> (PS0511).</exception>
    internal static void CheckProjectBytes(long length, OperationScope scope)
    {
        if (length > MaxProjectBytes)
        {
            scope.Diagnostics.ThrowLimitExceeded(new LimitId(ProjectBytesName), MaxProjectBytes, length);
        }
    }
}

/// <summary>
/// Adds up what one read of a project holds in memory: the decompressed sources, the designer storages and the preserved entries
/// (<see cref="VbaLimits.MaxProjectContentBytes"/>).
/// </summary>
/// <param name="scope">The operation scope.</param>
/// <param name="maxBytes">The most bytes accepted.</param>
internal sealed class VbaContentBudget(OperationScope scope, long maxBytes = VbaLimits.MaxProjectContentBytes)
{
    /// <summary>Gets the bytes that were added.</summary>
    internal long Total { get; private set; }

    /// <summary>Adds bytes that are read next or were just read.</summary>
    /// <param name="bytes">How many bytes.</param>
    /// <param name="partName">The stream or storage that they come from, for the location of the failure.</param>
    /// <exception cref="ResourceLimitExceededException">The total is above the bound (PS0511).</exception>
    internal void Add(long bytes, string partName)
    {
        Total += bytes;
        if (Total > maxBytes)
        {
            scope.Diagnostics.ThrowLimitExceeded(
                new LimitId(VbaLimits.ProjectContentBytesName),
                maxBytes,
                Total,
                new DiagnosticLocation(PartName: partName));
        }
    }
}
