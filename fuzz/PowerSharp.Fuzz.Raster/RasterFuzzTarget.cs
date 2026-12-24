// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Fuzz.Raster;

/// <summary>
/// The managed rasterizer (T25.15.03, TR-RAS-012, FR-RAS-381, FR-RAS-382): an input names a display list, generated or a conformance scene, the size of the picture and how the list is placed in it
/// (<see cref="RasterFuzzCase"/>). A picture above the limits of the run ends in the exception of the limit, which the oracle accepts; nothing else may throw. The digest is that of the pixels.
/// </summary>
internal sealed class RasterFuzzTarget : IFuzzTarget
{
    // A render may use the 512 MiB of the memory budget, so what a few of them leave behind would reach the limit of the process, which is for one input. The renderer allocates on several
    // threads, and many small renders leave as much behind as a large one, so all allocations since the last collection count.
    private const long MostGarbage = 64L << 20;

    private long _collectedAt = GC.GetTotalAllocatedBytes();

    /// <inheritdoc />
    public string Name => "raster";

    /// <inheritdoc />
    public FuzzInputFormat InputFormat => FuzzInputFormat.Bytes;

    /// <inheritdoc />
    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } =
    [
        .. Enumerable.Range(0, RasterFuzzCase.Scenes.Count).Select(static scene => new ReadOnlyMemory<byte>(RasterFuzzCase.Input(kind: 2, scene, 319, 179))),
        .. Enumerable.Range(0, 16).Select(static seed => new ReadOnlyMemory<byte>(RasterFuzzCase.Input(kind: 0, seed, 199, 99, placement: (byte)(seed * 2)))),
        .. Enumerable.Range(0, 5).Select(static seed => new ReadOnlyMemory<byte>(RasterFuzzCase.Input(kind: 1, seed, 0, 0))),
        RasterFuzzCase.Input(kind: 0, seed: 1, ushort.MaxValue, ushort.MaxValue),
        RasterFuzzCase.Input(kind: 0, seed: 2, 32_767, 0),
    ];

    /// <inheritdoc />
    public IReadOnlyList<string> Dictionary => [];

    /// <inheritdoc />
    public bool CheckDeterminism => true;

    /// <inheritdoc />
    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        try
        {
            RasterFuzzOutcome outcome = RasterFuzzCase.Run(input, scope);
            return new FuzzRunResult(outcome.Commands, outcome.Label, Convert.ToHexString(SHA256.HashData(outcome.Pixels)));
        }
        finally
        {
            if (GC.GetTotalAllocatedBytes() - _collectedAt > MostGarbage)
            {
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
                _collectedAt = GC.GetTotalAllocatedBytes();
            }
        }
    }
}
