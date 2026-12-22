// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using PowerSharp.Conformance.Determinism;
using PowerSharp.Testing;

namespace PowerSharp.Conformance.Tests;

/// <summary>Tests of <see cref="DeterminismHarness"/> (T36.16.01; FR-TST-280, FR-TST-282) with subjects that are not deterministic on purpose.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TST-280")]
[Requirement("FR-TST-282")]
public sealed class DeterminismHarnessTests
{
    private static int s_calls;

    [TestMethod]
    public void Run_DeterministicSubject_ReportsNothing()
    {
        Assert.IsNull(DeterminismHarness.Run(new DeterminismSubject("same", Same), [("a", [1, 2, 3])]));
    }

    [TestMethod]
    public void Run_OutputThatChangesInTheProcess_ReportsTheByte()
    {
        string? failure = DeterminismHarness.Run(new DeterminismSubject("counter", Counting), [("a", [9, 9])]);

        StringAssert.Contains(failure, "'counter', input 'a'", StringComparison.Ordinal);
        StringAssert.Contains(failure, "second run in the same process differs from the first run at byte 2", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Run_OutputThatChangesWithTheProcess_IsCaughtByTheChild()
    {
        string? failure = DeterminismHarness.Run(new DeterminismSubject("process", ProcessStamp), [("a", [5])]);

        StringAssert.Contains(failure, "child process differs from the first run at byte 1", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Run_PackageThatDiffers_ReportsTheFirstPart()
    {
        string? failure = DeterminismHarness.Run(new DeterminismSubject("package", Package), [("a", [])]);

        StringAssert.Contains(failure, "first differing part 'b.xml' at byte 3", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Subject_OfALambda_IsRefused()
    {
        _ = Assert.ThrowsExactly<ArgumentException>(() => new DeterminismSubject("lambda", static input => input));
    }

    private static byte[] Same(byte[] input)
    {
        return input;
    }

    private static byte[] Counting(byte[] input)
    {
        return [.. input, (byte)Interlocked.Increment(ref s_calls)];
    }

    private static byte[] ProcessStamp(byte[] input)
    {
        return [.. input, .. BitConverter.GetBytes(Environment.ProcessId)];
    }

    // Two parts; the second holds the number of the call.
    private static byte[] Package(byte[] input)
    {
        using var output = new MemoryStream();
        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach ((string name, string text) in new[] { ("a.xml", "<a/>"), ("b.xml", "<b>" + Interlocked.Increment(ref s_calls) + "</b>") })
            {
                ZipArchiveEntry entry = zip.CreateEntry(name);
                entry.LastWriteTime = new DateTimeOffset(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);
                using Stream stream = entry.Open();
                stream.Write(Encoding.UTF8.GetBytes(text));
            }
        }

        return output.ToArray();
    }
}
