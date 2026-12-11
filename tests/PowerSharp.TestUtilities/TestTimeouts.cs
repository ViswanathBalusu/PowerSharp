// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Testing;

/// <summary>
/// The test timeouts of FR-TST-007 in milliseconds. Every test runs under the default of
/// <see cref="Default"/> (<c>mstest:timeout:test</c> in <c>tests/testconfig.json</c>). MSTest cannot read a
/// category, so a test of the <see cref="TestCategories.Slow"/> category that may take longer states its own limit:
/// <code>
/// [TestMethod]
/// [TestCategory(TestCategories.Slow)]
/// [Timeout(TestTimeouts.Slow)]
/// public void Convert_LargeCorpusFile_Finishes() { ... }
/// </code>
/// </summary>
public static class TestTimeouts
{
    /// <summary>The limit of a test outside the <c>Slow</c> category: 10 seconds, set for every test project in <c>tests/testconfig.json</c>.</summary>
    public const int Default = 10_000;

    /// <summary>
    /// The limit of a <c>Slow</c> test: 4 minutes. It stays below the 5-minute hang timeout of the hang-dump
    /// extension (FR-TST-011), so a test that runs into it fails by timeout and a test that really hangs is dumped;
    /// a longer test is split.
    /// </summary>
    public const int Slow = 240_000;
}
