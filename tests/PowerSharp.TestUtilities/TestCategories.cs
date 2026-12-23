// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.ObjectModel;

namespace PowerSharp.Testing;

/// <summary>
/// The <c>TestCategory</c> values of spec 36 section 3.1 (FR-TST-003). Every test carries one of them:
/// <c>[TestCategory(TestCategories.Unit)]</c>. CI selects suites by these names, so the strings never change.
/// </summary>
public static class TestCategories
{
    /// <summary>Unit tests of one assembly (<c>tests/&lt;Assembly&gt;.Tests</c>); every PR.</summary>
    public const string Unit = "Unit";

    /// <summary>Cross-assembly tests (<c>tests/PowerSharp.Integration.Tests</c>); every PR.</summary>
    public const string Integration = "Integration";

    /// <summary>Corpus round-trip tests (<c>tests/PowerSharp.Conformance</c>); a fast subset per PR, all nightly.</summary>
    public const string RoundTrip = "RoundTrip";

    /// <summary>Schema validation tests (<c>tests/PowerSharp.Conformance</c>); a fast subset per PR, all nightly.</summary>
    public const string Schema = "Schema";

    /// <summary>Visual regression tests, in the test project of the assembly that draws; nightly.</summary>
    public const string Visual = "Visual";

    /// <summary>Parity tests between the managed and native renderers, in the test projects of the renderers; nightly.</summary>
    public const string Parity = "Parity";

    /// <summary>Determinism tests, also across runtime identifiers (<c>tests/PowerSharp.Conformance</c>); nightly.</summary>
    public const string Determinism = "Determinism";

    /// <summary>Fuzz targets and their regression inputs (<c>fuzz/PowerSharp.Fuzz</c>); smoke per PR, campaign nightly.</summary>
    public const string Fuzz = "Fuzz";

    /// <summary>Cross-checks with external tools in pinned containers (<c>tests/PowerSharp.Conformance</c>); nightly.</summary>
    public const string External = "External";

    /// <summary>Renders by the Windows reference runner (<c>tools/reference-render</c>); on demand and nightly.</summary>
    public const string ReferenceRunner = "ReferenceRunner";

    /// <summary>Agent scenarios (<c>tests/PowerSharp.Agent.Tests</c>); every PR at operation level, nightly above.</summary>
    public const string Agent = "Agent";

    /// <summary>Tests that may run longer than the 10 second limit of FR-TST-007 (any project); nightly.</summary>
    public const string Slow = "Slow";

    /// <summary>Every category above, in the order of spec 36 section 3.1.</summary>
    public static IReadOnlyList<string> All { get; } = new ReadOnlyCollection<string>(
    [
        Unit,
        Integration,
        RoundTrip,
        Schema,
        Visual,
        Parity,
        Determinism,
        Fuzz,
        External,
        ReferenceRunner,
        Agent,
        Slow,
    ]);
}
