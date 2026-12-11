// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing.Snapshots;

namespace PowerSharp.Testing.Tests.Snapshots;

/// <summary>Tests of the update mode and of its CI guard (T36.20.03, FR-TST-302).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TST-302")]
public sealed class SnapshotModeTests
{
    private static Func<string, string?> Environment(params (string Name, string Value)[] variables)
    {
        Dictionary<string, string> map = new(StringComparer.Ordinal);
        foreach ((string name, string value) in variables)
        {
            map[name] = value;
        }

        return name => map.TryGetValue(name, out string? value) ? value : null;
    }

    [TestMethod]
    public void UpdateEnvironmentVariable_Name_IsTheDocumentedOneAndSharedWithSnapshot()
    {
        Assert.AreEqual("POWERSHARP_UPDATE_SNAPSHOTS", SnapshotMode.UpdateEnvironmentVariable);
        Assert.AreEqual("POWERSHARP_UPDATE_SNAPSHOTS", Snapshot.UpdateEnvironmentVariable);
    }

    [TestMethod]
    [DataRow(null, false)]
    [DataRow("", false)]
    [DataRow("0", false)]
    [DataRow("true", false)]
    [DataRow("yes", false)]
    [DataRow(" 1", false)]
    [DataRow("1", true)]
    public void IsUpdateRequested_Value_IsTrueOnlyForOne(string? value, bool expected)
    {
        Assert.AreEqual(expected, SnapshotMode.IsUpdateRequested(value));
    }

    [TestMethod]
    public void Resolve_NotSet_IsNotUpdateMode()
    {
        Assert.IsFalse(SnapshotMode.Resolve(Environment()));
    }

    [TestMethod]
    public void Resolve_SetToOneLocally_IsUpdateMode()
    {
        Assert.IsTrue(SnapshotMode.Resolve(Environment((SnapshotMode.UpdateEnvironmentVariable, "1"))));
    }

    [TestMethod]
    [DataRow("0")]
    [DataRow("")]
    public void Resolve_SetToOffValueLocally_IsNotUpdateMode(string value)
    {
        Assert.IsFalse(SnapshotMode.Resolve(Environment((SnapshotMode.UpdateEnvironmentVariable, value))));
    }

    [TestMethod]
    [DataRow("CI", "true")]
    [DataRow("CI", "True")]
    [DataRow("CI", "1")]
    [DataRow("GITHUB_ACTIONS", "true")]
    [DataRow("TF_BUILD", "True")]
    public void Resolve_UpdateRequestedInCi_FailsAtOnceAndSaysWhatToDo(string ciVariable, string ciValue)
    {
        Func<string, string?> environment = Environment((ciVariable, ciValue), (SnapshotMode.UpdateEnvironmentVariable, "1"));

        AssertFailedException failure = Assert.ThrowsExactly<AssertFailedException>(() => SnapshotMode.Resolve(environment));

        StringAssert.Contains(failure.Message, "POWERSHARP_UPDATE_SNAPSHOTS is set to '1'");
        StringAssert.Contains(failure.Message, "never updated in CI");
        StringAssert.Contains(failure.Message, "FR-TST-302");
        StringAssert.Contains(failure.Message, "Remove the variable from the workflow");
    }

    [TestMethod]
    public void Resolve_AnyOtherValueInCi_AlsoFails()
    {
        Func<string, string?> environment = Environment(("CI", "true"), (SnapshotMode.UpdateEnvironmentVariable, "true"));

        AssertFailedException failure = Assert.ThrowsExactly<AssertFailedException>(() => SnapshotMode.Resolve(environment));

        StringAssert.Contains(failure.Message, "set to 'true'");
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("0")]
    public void Resolve_OffValueInCi_IsAllowedAndNotUpdateMode(string value)
    {
        Func<string, string?> environment = Environment(("CI", "true"), (SnapshotMode.UpdateEnvironmentVariable, value));

        Assert.IsFalse(SnapshotMode.Resolve(environment));
    }

    [TestMethod]
    public void Resolve_CiWithoutTheVariable_IsNotUpdateMode()
    {
        Assert.IsFalse(SnapshotMode.Resolve(Environment(("CI", "true"))));
    }

    [TestMethod]
    [DataRow(null, false)]
    [DataRow("", false)]
    [DataRow("false", false)]
    [DataRow("0", false)]
    [DataRow("true", true)]
    [DataRow("TRUE", true)]
    [DataRow("1", true)]
    public void IsContinuousIntegration_CiValue_IsRecognized(string? value, bool expected)
    {
        Func<string, string?> environment = value is null ? Environment() : Environment(("CI", value));

        Assert.AreEqual(expected, SnapshotMode.IsContinuousIntegration(environment));
    }

    [TestMethod]
    public void GetCiViolation_NotCi_IsAllowedWhateverTheValue()
    {
        Assert.IsNull(SnapshotMode.GetCiViolation("1", continuousIntegration: false));
        Assert.IsNull(SnapshotMode.GetCiViolation(null, continuousIntegration: true));
        Assert.IsNotNull(SnapshotMode.GetCiViolation("1", continuousIntegration: true));
    }

    [TestMethod]
    public void Verify_UpdateModeFromTheGuard_RewritesTheGoldenFile()
    {
        using TestTempDirectory temp = new();
        string golden = temp.GetPath("Snapshots", "X.Y.txt");
        bool update = SnapshotMode.Resolve(Environment((SnapshotMode.UpdateEnvironmentVariable, "1")));

        Snapshot.Outcome outcome = Snapshot.Verify("new\r\n", golden, update);

        Assert.AreEqual(Snapshot.Outcome.Created, outcome);
        Assert.AreEqual("new\n", File.ReadAllText(golden));
    }

    [TestMethod]
    public void MatchAt_UpdateRequestedInCi_FailsEvenWhenTheOutputMatches()
    {
        using TestTempDirectory temp = new();
        string golden = temp.WriteAllText("Snapshots/X.Y.txt", "same\n");
        Func<string, string?> environment = Environment(("CI", "true"), (SnapshotMode.UpdateEnvironmentVariable, "1"));

        AssertFailedException failure = Assert.ThrowsExactly<AssertFailedException>(() => Snapshot.MatchAt("same\n", golden, environment));

        StringAssert.Contains(failure.Message, "never updated in CI");
        Assert.AreEqual("same\n", File.ReadAllText(golden));
    }

    [TestMethod]
    public void MatchAt_UpdateRequestedInCi_DoesNotRewriteAMissingGolden()
    {
        using TestTempDirectory temp = new();
        string golden = temp.GetPath("Snapshots", "Missing.txt");
        Func<string, string?> environment = Environment(("CI", "true"), (SnapshotMode.UpdateEnvironmentVariable, "1"));

        Assert.ThrowsExactly<AssertFailedException>(() => Snapshot.MatchAt("new\n", golden, environment));

        Assert.IsFalse(File.Exists(golden));
    }

    [TestMethod]
    public void MatchAt_UpdateRequestedLocally_RewritesAChangedGolden()
    {
        using TestTempDirectory temp = new();
        string golden = temp.WriteAllText("Snapshots/X.Y.txt", "old\n");

        Snapshot.MatchAt("new\n", golden, Environment((SnapshotMode.UpdateEnvironmentVariable, "1")));

        Assert.AreEqual("new\n", File.ReadAllText(golden));
    }

    [TestMethod]
    public void MatchAt_NoUpdateRequested_FailsOnAChangedGoldenAndKeepsIt()
    {
        using TestTempDirectory temp = new();
        string golden = temp.WriteAllText("Snapshots/X.Y.txt", "old\n");

        Assert.ThrowsExactly<AssertFailedException>(() => Snapshot.MatchAt("new\n", golden, Environment()));

        Assert.AreEqual("old\n", File.ReadAllText(golden));
    }
}
