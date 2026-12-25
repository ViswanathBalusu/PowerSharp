// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Determinism;

/// <summary>
/// The results of <see cref="DeterminismVectors"/> are those of <c>golden-hash.txt</c>, bit for bit, on every platform (T04.11.01, TR-CORE-007, NFR-CORE-008). The file was
/// recorded on macOS arm64. After a change that is meant to change results, a run with <c>POWERSHARP_UPDATE_GOLDEN=1</c> writes it again; say in the change why.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Determinism)]
[Requirement("TR-CORE-007")]
[Requirement("NFR-CORE-008")]
public sealed class DeterminismVectorTests
{
    private static readonly Lazy<string> s_golden = new(static () => DeterminismVectors.CreateGolden(DeterminismVectors.Compute));

    private static string GoldenPath
    {
        get
        {
            DirectoryInfo? directory = new(AppContext.BaseDirectory);
            while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "PowerSharp.slnx")))
            {
                directory = directory.Parent;
            }

            return Path.Combine(directory?.FullName ?? throw new InvalidOperationException("PowerSharp.slnx was not found."), "tests", "PowerSharp.Primitives.Tests", "Determinism", "golden-hash.txt");
        }
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void Results_AreTheBitsOfTheGoldenFile()
    {
        if (Environment.GetEnvironmentVariable("POWERSHARP_UPDATE_GOLDEN") == "1")
        {
            File.WriteAllText(GoldenPath, s_golden.Value);
            Assert.Inconclusive("golden-hash.txt was written; run the test again without POWERSHARP_UPDATE_GOLDEN.");
        }

        string expected = File.ReadAllText(GoldenPath).ReplaceLineEndings("\n");

        Assert.AreEqual(-1, DeterminismVectors.FindFirstDifference(expected, s_golden.Value), DeterminismVectors.Report(expected, s_golden.Value, DeterminismVectors.Compute));
    }

    // One bit of one result, at the start, inside a block, at the borders of a block and at the end.
    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [DataRow(0)]
    [DataRow(DeterminismVectors.BlockSize - 1)]
    [DataRow(DeterminismVectors.BlockSize)]
    [DataRow(54_321)]
    [DataRow(DeterminismVectors.Count - 1)]
    public void PerturbedResult_IsFoundByBisection(int index)
    {
        string perturbed = DeterminismVectors.CreateGolden(Perturb);

        int found = DeterminismVectors.FindFirstDifference(s_golden.Value, perturbed);
        string report = DeterminismVectors.Report(s_golden.Value, perturbed, DeterminismVectors.Compute);

        Assert.AreEqual(index, found, report);
        Assert.Contains(string.Create(CultureInfo.InvariantCulture, $"first at input {index} "), report);
        Assert.Contains(DeterminismVectors.Compute(index).Description, report);

        DeterminismVector Perturb(int i)
        {
            DeterminismVector vector = DeterminismVectors.Compute(i);
            if (i >= index && i % 7 == index % 7)
            {
                vector.Bits[^1] ^= 1;
            }

            return vector;
        }
    }

    [TestMethod]
    public void Report_OfTheSameResults_SaysSo()
    {
        Assert.AreEqual("The results are those of the golden file.", DeterminismVectors.Report("a\nb", "a\nb", DeterminismVectors.Compute));
    }
}
