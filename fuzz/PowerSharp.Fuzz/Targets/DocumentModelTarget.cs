// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Fuzz.DocumentModel;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// The operation sequences of the document model (T07.24.04, TR-DOM-015): the input picks typed-API calls and agent operations, and a broken invariant or an unexpected
/// exception is a finding. The campaign gives the target its time box.
/// </summary>
internal sealed class DocumentModelTarget : IFuzzTarget
{
    /// <inheritdoc />
    public string Name => "document-model";

    /// <inheritdoc />
    public FuzzInputFormat InputFormat => FuzzInputFormat.Bytes;

    /// <inheritdoc />
    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } = [.. DocumentModelSequences.Seeds.Select(static seed => (ReadOnlyMemory<byte>)seed)];

    /// <inheritdoc />
    public IReadOnlyList<string> Dictionary { get; } = [];

    /// <inheritdoc />
    public bool CheckDeterminism => false;

    /// <inheritdoc />
    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        return new FuzzRunResult(DocumentModelSequences.Run(input), "ran");
    }
}
