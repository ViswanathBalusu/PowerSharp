// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Testing.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TST-006")]
public sealed class TestRandomTests
{
    private static int[] Draw(Random random)
    {
        int[] values = new int[16];
        for (int i = 0; i < values.Length; i++)
        {
            values[i] = random.Next();
        }

        return values;
    }

    [TestMethod]
    public void CreateWithSeed_SameSeedAndName_GivesSameSequence()
    {
        CollectionAssert.AreEqual(
            Draw(TestRandom.CreateWithSeed(12345, "A")),
            Draw(TestRandom.CreateWithSeed(12345, "A")));
    }

    [TestMethod]
    public void CreateWithSeed_DifferentSeed_GivesDifferentSequence()
    {
        CollectionAssert.AreNotEqual(
            Draw(TestRandom.CreateWithSeed(1, "A")),
            Draw(TestRandom.CreateWithSeed(2, "A")));
    }

    [TestMethod]
    public void CreateWithSeed_DifferentTestName_GivesDifferentSequence()
    {
        CollectionAssert.AreNotEqual(
            Draw(TestRandom.CreateWithSeed(7, "First")),
            Draw(TestRandom.CreateWithSeed(7, "Second")));
    }

    [TestMethod]
    public void Mix_ZeroSeed_IsTheFnv1aHashOfTheName()
    {
        // Published FNV-1a 32-bit test vectors: the mix must not depend on string.GetHashCode (randomized per process).
        Assert.AreEqual(unchecked((int)0xE40C292C), TestRandom.Mix(0, "a"));
        Assert.AreEqual(unchecked((int)0xBF9CF968), TestRandom.Mix(0, "foobar"));
        Assert.AreEqual(unchecked((int)2166136261), TestRandom.Mix(0, null));
    }

    [TestMethod]
    public void Create_SeedOverride_ReplaysTheSequenceOfThatSeed()
    {
        using var output = new StringWriter();

        Random random = TestRandom.Create("Replay", "424242", output);

        CollectionAssert.AreEqual(Draw(TestRandom.CreateWithSeed(424242, "Replay")), Draw(random));
    }

    [TestMethod]
    public void Create_SeedOverride_PrintsTheSeedAndTheTestName()
    {
        using var output = new StringWriter();

        _ = TestRandom.Create("Printed", "-17", output);

        string text = output.ToString();
        Assert.Contains("POWERSHARP_TEST_SEED=-17", text);
        Assert.Contains("'Printed'", text);
    }

    [TestMethod]
    public void Create_NoOverride_PrintsASeedThatReplaysTheSequence()
    {
        using var output = new StringWriter();

        Random random = TestRandom.Create("Fresh", null, output);

        string line = output.ToString().Trim();
        const string Marker = "POWERSHARP_TEST_SEED=";
        int start = line.IndexOf(Marker, StringComparison.Ordinal) + Marker.Length;
        int end = line.IndexOf(' ', start);
        int printed = int.Parse(line.AsSpan(start, end - start), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
        CollectionAssert.AreEqual(Draw(TestRandom.CreateWithSeed(printed, "Fresh")), Draw(random));
    }

    [TestMethod]
    public void Create_BlankOverride_IsTreatedAsUnset()
    {
        using var output = new StringWriter();

        _ = TestRandom.Create("Blank", "  ", output);

        Assert.Contains("POWERSHARP_TEST_SEED=", output.ToString());
    }

    [TestMethod]
    [DataRow("abc")]
    [DataRow("1.5")]
    [DataRow("99999999999")]
    public void Create_InvalidOverride_ThrowsWithTheVariableName(string text)
    {
        using var output = new StringWriter();

        InvalidOperationException ex = Assert.Throws<InvalidOperationException>(() => TestRandom.Create("Bad", text, output));

        Assert.Contains("POWERSHARP_TEST_SEED", ex.Message);
        Assert.Contains(text, ex.Message);
    }
}

/// <summary>
/// The environment variable is process-wide, so these tests run alone ([DoNotParallelize], FR-TST-009) and
/// restore it.
/// </summary>
[TestClass]
[DoNotParallelize]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TST-006")]
public sealed class TestRandomEnvironmentTests
{
    [TestMethod]
    public void Create_EnvironmentVariableSet_IsHonoured()
    {
        string? previous = Environment.GetEnvironmentVariable(TestRandom.SeedEnvironmentVariable);
        try
        {
            Environment.SetEnvironmentVariable(TestRandom.SeedEnvironmentVariable, "20260101");

            Random first = TestRandom.Create("EnvTest");
            Random second = TestRandom.Create("EnvTest");

            int expected = TestRandom.CreateWithSeed(20260101, "EnvTest").Next();
            Assert.AreEqual(expected, first.Next());
            Assert.AreEqual(expected, second.Next(), "the variable fixes the base seed for every call");
        }
        finally
        {
            Environment.SetEnvironmentVariable(TestRandom.SeedEnvironmentVariable, previous);
        }
    }

    [TestMethod]
    public void Create_EnvironmentVariableUnset_DrawsFreshSeeds()
    {
        string? previous = Environment.GetEnvironmentVariable(TestRandom.SeedEnvironmentVariable);
        try
        {
            Environment.SetEnvironmentVariable(TestRandom.SeedEnvironmentVariable, null);

            var firstValues = new HashSet<int>();
            for (int i = 0; i < 8; i++)
            {
                firstValues.Add(TestRandom.Create("Fresh").Next());
            }

            Assert.IsGreaterThan(1, firstValues.Count);
        }
        finally
        {
            Environment.SetEnvironmentVariable(TestRandom.SeedEnvironmentVariable, previous);
        }
    }
}
