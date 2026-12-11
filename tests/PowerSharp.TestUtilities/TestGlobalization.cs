// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Testing;

/// <summary>
/// Tells a test which globalization mode the run uses (FR-TST-008). Test projects run with
/// <c>InvariantGlobalization</c> on; the configuration <c>InvariantGlobalizationOff</c> (see
/// <c>tests/Directory.Build.props</c>) runs them with it off, so that the culture matrix of chapter 04 meets the
/// real ICU or NLS culture data.
/// </summary>
public static class TestGlobalization
{
    private const string InvariantSwitch = "System.Globalization.Invariant";

    /// <summary>Gets a value indicating whether the runtime of this test run uses invariant globalization (culture data is not available).</summary>
    public static bool IsInvariant { get; } = ReadInvariantSwitch();

    /// <summary>
    /// Marks a culture-matrix test as inconclusive when the run is invariant, because it needs culture data.
    /// Call it first; the test then only does its work in the <c>InvariantGlobalizationOff</c> configuration.
    /// </summary>
    /// <exception cref="AssertInconclusiveException">The run uses invariant globalization.</exception>
    public static void RequireCultureData()
    {
        if (IsInvariant)
        {
            Assert.Inconclusive("The test needs culture data; run it with the InvariantGlobalizationOff configuration.");
        }
    }

    private static bool ReadInvariantSwitch()
    {
        return AppContext.TryGetSwitch(InvariantSwitch, out bool enabled) && enabled;
    }
}
