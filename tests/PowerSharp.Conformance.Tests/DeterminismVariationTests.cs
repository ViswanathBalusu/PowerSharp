// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.Arm;
using System.Runtime.Intrinsics.X86;
using System.Text;
using PowerSharp.Conformance.Determinism;
using PowerSharp.Testing;
using ArmCrc32 = System.Runtime.Intrinsics.Arm.Crc32;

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

    /// <summary>A switch that the runtime does not take would make every comparison under it an empty one.</summary>
    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void RunInChild_LeavesOutTheInstructionSets()
    {
        var child = new Dictionary<string, string[]>(StringComparer.Ordinal);
        foreach (string setting in EnvironmentVariation.InstructionSetSettings)
        {
            byte[] output = DeterminismHarness.RunInChild(new DeterminismSubject("instruction sets", InstructionSets), [("a", [])], EnvironmentVariation.Altered with { InstructionSets = setting })[0];
            child.Add(setting, Encoding.UTF8.GetString(output).Split(' '));
        }

        Assert.IsEmpty(child["EnableHWIntrinsic=0"].Intersect(["Avx", "Avx2", "Avx512F", "Vector256", "Vector512", "ArmCrc32", "ArmDp"]));
        if (RuntimeInformation.ProcessArchitecture == Architecture.Arm64)
        {
            string[] base64 = child[EnvironmentVariation.InstructionSetSettings[1]];
            Assert.Contains("AdvSimd", base64);
            Assert.IsEmpty(base64.Intersect(["ArmCrc32", "ArmDp"]));
            return;
        }

        Assert.DoesNotContain("Avx", child["EnableAVX=0"]);
        Assert.DoesNotContain("Vector256", child["EnableAVX=0"]);
        Assert.DoesNotContain("Avx2", child["EnableAVX2=0"]);
        Assert.AreEqual(Avx.IsSupported, child["EnableAVX2=0"].Contains("Avx"));
        Assert.DoesNotContain("Avx512F", child["EnableAVX512=0;EnableAVX512F=0"]);
        Assert.AreEqual(Avx2.IsSupported, child["EnableAVX512=0;EnableAVX512F=0"].Contains("Avx2"));
    }

    private static byte[] InstructionSets(byte[] input)
    {
        (string Name, bool Used)[] sets =
        [
            ("Vector128", Vector128.IsHardwareAccelerated),
            ("Vector256", Vector256.IsHardwareAccelerated),
            ("Vector512", Vector512.IsHardwareAccelerated),
            ("Avx", Avx.IsSupported),
            ("Avx2", Avx2.IsSupported),
            ("Avx512F", Avx512F.IsSupported),
            ("AdvSimd", AdvSimd.IsSupported),
            ("ArmCrc32", ArmCrc32.IsSupported),
            ("ArmDp", Dp.IsSupported),
        ];
        return Encoding.UTF8.GetBytes(string.Join(' ', sets.Where(static set => set.Used).Select(static set => set.Name)));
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
