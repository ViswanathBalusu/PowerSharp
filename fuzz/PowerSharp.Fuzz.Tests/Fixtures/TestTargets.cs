// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Fuzz.Tests.Fixtures;

/// <summary>
/// A target that records every input and the scope it ran in. Its behaviour depends on the input (the element count is the input length,
/// the outcome the class of the first byte), so the engine's corpus grows as it would with a parser.
/// </summary>
internal sealed class RecordingTarget(string name = "recording", params string[] seeds) : IFuzzTarget
{
    private readonly List<byte[]> _inputs = [];
    private readonly List<ResourceLimits> _limits = [];

    public string Name => name;

    public FuzzInputFormat InputFormat => FuzzInputFormat.Text;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } = [.. seeds.Select(static seed => new ReadOnlyMemory<byte>(Encoding.UTF8.GetBytes(seed)))];

    public IReadOnlyList<string> Dictionary { get; } = ["(", ")", "abc", "123"];

    public bool CheckDeterminism => false;

    public IReadOnlyList<byte[]> Inputs => _inputs;

    public IReadOnlyList<ResourceLimits> Limits => _limits;

    public int ScopesClosedDuringRun { get; private set; }

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        _inputs.Add(input.ToArray());
        _limits.Add(scope.Limits);
        if (scope.IsClosed)
        {
            ScopesClosedDuringRun++;
        }

        string outcome = input.IsEmpty ? "empty" : char.IsAsciiDigit((char)input[0]) ? "digit" : char.IsAsciiLetter((char)input[0]) ? "letter" : "other";
        return new FuzzRunResult(input.Length, outcome);
    }
}

/// <summary>A target with a planted bug: an input that contains <c>BUG</c> throws an exception the oracle does not accept.</summary>
internal sealed class PlantedBugTarget : IFuzzTarget
{
    public string Name => "planted-bug";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Text;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } = [Encoding.UTF8.GetBytes("hello")];

    public IReadOnlyList<string> Dictionary { get; } = ["BUG", "x"];

    public bool CheckDeterminism => false;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        if (input.IndexOf("BUG"u8) >= 0)
        {
            Fail();
        }

        return new FuzzRunResult(input.Length, "ok");
    }

    private static void Fail()
    {
        throw new InvalidOperationException("planted bug");
    }
}

/// <summary>A target that rejects every input with a <c>PowerSharpException</c> (a limit): an accepted failure.</summary>
internal sealed class RejectingTarget : IFuzzTarget
{
    public string Name => "rejecting";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Bytes;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } = [new byte[] { 1, 2, 3 }];

    public IReadOnlyList<string> Dictionary => [];

    public bool CheckDeterminism => false;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        throw new ResourceLimitExceededException(LimitIds.MaxSlides, 1, 2);
    }
}

/// <summary>A target whose digest changes on every run, which the determinism check of FR-TST-213 must catch.</summary>
internal sealed class NondeterministicTarget : IFuzzTarget
{
    private int _runs;

    public string Name => "nondeterministic";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Bytes;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } = [new byte[] { 7 }];

    public IReadOnlyList<string> Dictionary => [];

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        _runs++;
        return new FuzzRunResult(input.Length, "ok", _runs.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }
}

/// <summary>A target that fails a debug assertion and swallows the exception that unwinds it, as a careless <c>catch</c> in a library would.</summary>
internal sealed class AssertingTarget : IFuzzTarget
{
    public string Name => "asserting";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Bytes;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } = [new byte[] { 1 }];

    public IReadOnlyList<string> Dictionary => [];

    public bool CheckDeterminism => false;

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The fixture swallows the exception on purpose.")]
    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        try
        {
            Debug.Assert(input.IsEmpty, "planted assertion");
        }
        catch (Exception)
        {
            // Swallowed: the engine must still report the assertion.
        }

        return new FuzzRunResult(input.Length, "ok");
    }
}
