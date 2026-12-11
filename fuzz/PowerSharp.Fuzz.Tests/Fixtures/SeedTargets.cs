// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Operations;

namespace PowerSharp.Fuzz.Tests.Fixtures;

/// <summary>
/// A target whose behaviour is one bit: whether the input contains a byte. Everything else about an input is irrelevant to it, so a seed
/// shrinks to that byte and two seeds that both have it show the same behaviour.
/// </summary>
internal sealed class ContainsTarget(string name, byte needle, FuzzInputFormat format = FuzzInputFormat.Text) : IFuzzTarget
{
    public string Name => name;

    public FuzzInputFormat InputFormat => format;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds => [];

    public IReadOnlyList<string> Dictionary => [];

    public bool CheckDeterminism => false;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        return new FuzzRunResult(0, input.Contains(needle) ? "has" : "none");
    }
}

/// <summary>The target <see cref="PlantedBugTarget"/> after the fix: the same name, and every input passes.</summary>
internal sealed class FixedBugTarget : IFuzzTarget
{
    public string Name => "planted-bug";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Text;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds => [];

    public IReadOnlyList<string> Dictionary => [];

    public bool CheckDeterminism => false;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        return new FuzzRunResult(input.Length, "ok");
    }
}
