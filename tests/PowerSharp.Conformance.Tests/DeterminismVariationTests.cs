// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Conformance.Determinism;
using PowerSharp.Testing;

namespace PowerSharp.Conformance.Tests;

/// <summary>The self-test of <see cref="EnvironmentVariation"/> (T36.16.02; FR-TST-281): a child reports what it sees.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TST-281")]
public sealed class DeterminismVariationTests
{
    [TestMethod]
    public void RunInChild_AppliesEveryVariation()
    {
        EnvironmentVariation variation = EnvironmentVariation.Altered;

        byte[] output = DeterminismHarness.RunInChild(new DeterminismSubject("environment", Report), [("a", [])], variation)[0];

        string[] seen = Encoding.UTF8.GetString(output).Split('\n');
        Assert.AreEqual("tr-TR", seen[0]);

        // Chatham is 12:45 ahead of UTC in the southern winter.
        Assert.AreEqual("765", seen[1]);
        Assert.AreEqual("varied directory", seen[2]);
        Assert.AreEqual((Environment.ProcessorCount + 7).ToString(CultureInfo.InvariantCulture), seen[3]);
        Assert.AreEqual("4", seen[4]);
        Assert.AreEqual("Pacific/Chatham", seen[5]);
        Assert.AreEqual(1, EnvironmentVariation.CurrentMaxDegreeOfParallelism, "The variation is applied in the child only.");
    }

    private static byte[] Report(byte[] input)
    {
        ThreadPool.GetMinThreads(out int workers, out _);
        TimeSpan offset = TimeZoneInfo.Local.GetUtcOffset(new DateTime(2026, 7, 1, 0, 0, 0, DateTimeKind.Utc));
        return Encoding.UTF8.GetBytes(string.Join(
            '\n',
            CultureInfo.CurrentCulture.Name,
            ((int)offset.TotalMinutes).ToString(CultureInfo.InvariantCulture),
            Path.GetFileName(Environment.CurrentDirectory),
            workers.ToString(CultureInfo.InvariantCulture),
            EnvironmentVariation.CurrentMaxDegreeOfParallelism.ToString(CultureInfo.InvariantCulture),
            Environment.GetEnvironmentVariable("TZ")));
    }
}
