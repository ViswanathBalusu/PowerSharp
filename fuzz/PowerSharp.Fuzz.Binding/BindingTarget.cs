// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Fuzz.Binding;

/// <summary>Templates and data of unknown origin (T40.37.03): a binding succeeds or fails with one of its codes, and its memory is bounded. <see cref="BindingFuzzCase"/> has the rules.</summary>
internal sealed class BindingTarget : IFuzzTarget
{
    /// <inheritdoc />
    public string Name => "template-binding";

    /// <inheritdoc />
    public FuzzInputFormat InputFormat => FuzzInputFormat.Text;

    /// <inheritdoc />
    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } = [.. BindingFuzzCase.Seeds.Select(static seed => new ReadOnlyMemory<byte>(Encoding.UTF8.GetBytes(seed)))];

    /// <inheritdoc />
    public IReadOnlyList<string> Dictionary => BindingFuzzCase.Dictionary;

    /// <inheritdoc />
    public bool CheckDeterminism => true;

    /// <inheritdoc />
    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        (string outcome, int slides) = BindingFuzzCase.Run(Encoding.UTF8.GetString(input));
        return new FuzzRunResult(slides, outcome, outcome);
    }
}
