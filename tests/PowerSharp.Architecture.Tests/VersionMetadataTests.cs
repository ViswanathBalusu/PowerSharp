// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Architecture.Tests.Compliance;
using PowerSharp.Testing;

namespace PowerSharp.Architecture.Tests;

/// <summary>
/// Every shipped assembly carries <c>AssemblyInformationalVersionAttribute</c> with the SemVer 2.0.0 version and the source revision, and none
/// exposes a version constant (FR-CMP-006, T37.02.01). The tests read the compiled assemblies of the projects under src/ that the test project
/// builds (see PowerSharp.Architecture.Tests.csproj) and prove on emitted fixture assemblies that each check catches a violation.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CMP-006")]
[Requirement("TR-CMP-004")]
public sealed class VersionMetadataTests
{
    private const string Sha = "0123456789abcdef0123456789abcdef01234567";

    private static void AssertNone(IReadOnlyList<string> violations)
    {
        Assert.IsEmpty(violations, Environment.NewLine + string.Join(Environment.NewLine, violations));
    }

    private static FixtureAssembly Fixture(string? informationalVersion, Version? assemblyVersion = null)
    {
        FixtureAssembly fixture = new("Fixture.Versioned");
        fixture.WithAssemblyVersion(assemblyVersion ?? new Version(1, 0, 0, 0));
        if (informationalVersion is not null)
        {
            fixture.WithInformationalVersion(informationalVersion);
        }

        return fixture;
    }

    // ------------------------------------------------------------------ the repository

    [TestMethod]
    public void InformationalVersion_EveryShippedAssembly_IsSemVerWithTheSourceRevision()
    {
        Assert.IsNotEmpty(ShippedAssemblies.All, "No compiled assembly was found; see layering-assemblies.txt.");

        IReadOnlyList<string> violations = [.. ShippedAssemblies.All.SelectMany(facts => ComplianceScans.CheckInformationalVersion(facts, ShippedAssemblies.SourceRevisionAvailable))];

        AssertNone(violations);
    }

    [TestMethod]
    public void VersionConstants_EveryShippedAssembly_AreNotExposed()
    {
        Assert.IsNotEmpty(ShippedAssemblies.All, "No compiled assembly was found; see layering-assemblies.txt.");

        IReadOnlyList<string> violations = [.. ShippedAssemblies.All.SelectMany(ComplianceScans.CheckNoVersionConstants)];

        AssertNone(violations);
    }

    // ------------------------------------------------------------------ the checks catch violations

    [TestMethod]
    public void CheckInformationalVersion_ValidVersions_Pass()
    {
        Assert.IsEmpty(ComplianceScans.CheckInformationalVersion(Fixture("1.2.3+" + Sha).Build(), revisionExpected: true));
        Assert.IsEmpty(ComplianceScans.CheckInformationalVersion(Fixture("0.1.0-dev+abcdef0", new Version(0, 0, 0, 0)).Build(), revisionExpected: true));
        Assert.IsEmpty(ComplianceScans.CheckInformationalVersion(Fixture("0.1.0-ci.17+" + Sha, new Version(0, 0, 0, 0)).Build(), revisionExpected: true));
        Assert.IsEmpty(ComplianceScans.CheckInformationalVersion(Fixture("2.0.0-preview.4.alpha-1+" + Sha, new Version(2, 0, 0, 0)).Build(), revisionExpected: true));
    }

    [TestMethod]
    public void CheckInformationalVersion_NoRevisionAndNoCheckout_Passes()
    {
        IReadOnlyList<string> violations = ComplianceScans.CheckInformationalVersion(Fixture("1.2.3-dev").Build(), revisionExpected: false);

        AssertNone(violations);
    }

    [TestMethod]
    public void CheckInformationalVersion_NoAttribute_Fails()
    {
        IReadOnlyList<string> violations = ComplianceScans.CheckInformationalVersion(Fixture(null).Build(), revisionExpected: false);

        Assert.HasCount(1, violations);
        StringAssert.Contains(violations[0], "no AssemblyInformationalVersionAttribute", StringComparison.Ordinal);
    }

    [TestMethod]
    public void CheckInformationalVersion_MissingRevisionInACheckout_Fails()
    {
        IReadOnlyList<string> violations = ComplianceScans.CheckInformationalVersion(Fixture("1.2.3-dev").Build(), revisionExpected: true);

        Assert.HasCount(1, violations);
        StringAssert.Contains(violations[0], "without the source revision", StringComparison.Ordinal);
    }

    [TestMethod]
    [DataRow("1.2")]
    [DataRow("1.2.3.4")]
    [DataRow("01.2.3")]
    [DataRow("1.2.3-")]
    [DataRow("1.2.3-01")]
    [DataRow("v1.2.3")]
    [DataRow("1.2.3 beta")]
    [DataRow("")]
    public void CheckInformationalVersion_NotSemVer_Fails(string value)
    {
        IReadOnlyList<string> violations = ComplianceScans.CheckInformationalVersion(Fixture(value).Build(), revisionExpected: false);

        Assert.HasCount(1, violations);
        StringAssert.Contains(violations[0], "not a SemVer 2.0.0 version", StringComparison.Ordinal);
    }

    [TestMethod]
    [DataRow("1.2.3+local")]
    [DataRow("1.2.3+ABCDEF0")]
    [DataRow("1.2.3+abc")]
    public void CheckInformationalVersion_MetadataIsNotACommitHash_Fails(string value)
    {
        IReadOnlyList<string> violations = ComplianceScans.CheckInformationalVersion(Fixture(value).Build(), revisionExpected: false);

        Assert.HasCount(1, violations);
        StringAssert.Contains(violations[0], "source revision", StringComparison.Ordinal);
    }

    [TestMethod]
    public void CheckInformationalVersion_MajorDiffersFromTheAssemblyVersion_Fails()
    {
        IReadOnlyList<string> violations = ComplianceScans.CheckInformationalVersion(Fixture("2.0.0+" + Sha, new Version(1, 0, 0, 0)).Build(), revisionExpected: true);

        Assert.HasCount(1, violations);
        StringAssert.Contains(violations[0], "major parts must agree", StringComparison.Ordinal);
    }

    [TestMethod]
    [DataRow("Version")]
    [DataRow("InformationalVersion")]
    [DataRow("CurrentVersion")]
    [DataRow("BuildRevision")]
    [DataRow("PRODUCT_VERSION")]
    [DataRow("Version2")]
    public void CheckNoVersionConstants_PublicConstantWithAVersionName_Fails(string name)
    {
        ComplianceFacts facts = new FixtureAssembly("Fixture.Constants")
            .WithType("Fixture.Constants.BuildInfo")
            .WithConstant("Fixture.Constants.BuildInfo", name, "1.2.3")
            .Build();

        IReadOnlyList<string> violations = ComplianceScans.CheckNoVersionConstants(facts);

        Assert.HasCount(1, violations);
        StringAssert.Contains(violations[0], "Fixture.Constants.BuildInfo." + name, StringComparison.Ordinal);
    }

    [TestMethod]
    public void CheckNoVersionConstants_ConstantsThatAreNotPublicVersions_Pass()
    {
        ComplianceFacts facts = new FixtureAssembly("Fixture.Constants")
            .WithType("Fixture.Constants.Limits")
            .WithConstant("Fixture.Constants.Limits", "MaxDepth", "8")
            .WithConstant("Fixture.Constants.Limits", "Versioned", "yes")
            .WithConstant("Fixture.Constants.Limits", "Version", "1.2.3", isPublic: false)
            .WithType("Fixture.Constants.Hidden", isPublic: false)
            .WithConstant("Fixture.Constants.Hidden", "Version", "1.2.3")
            .Build();

        IReadOnlyList<string> violations = ComplianceScans.CheckNoVersionConstants(facts);

        AssertNone(violations);
    }

    // ------------------------------------------------------------------ when a revision can be expected

    [TestMethod]
    public void HasCommit_SourceArchiveAndFreshRepository_AreWithoutRevision()
    {
        using TempFolder archive = new();
        Assert.IsFalse(GitCheckout.HasCommit(archive.Path), "no .git at all");

        using TempFolder fresh = new();
        fresh.Write(".git/HEAD", "ref: refs/heads/main\n");
        Assert.IsFalse(GitCheckout.HasCommit(fresh.Path), "git init without a commit");
    }

    [TestMethod]
    public void HasCommit_CheckoutsWithACommit_AreRecognized()
    {
        using TempFolder loose = new();
        loose.Write(".git/HEAD", "ref: refs/heads/main\n");
        loose.Write(".git/refs/heads/main", Sha + "\n");
        Assert.IsTrue(GitCheckout.HasCommit(loose.Path), "loose ref");

        using TempFolder packed = new();
        packed.Write(".git/HEAD", "ref: refs/heads/main\n");
        packed.Write(".git/packed-refs", "# pack-refs with: peeled fully-peeled sorted\n" + Sha + " refs/heads/main\n");
        Assert.IsTrue(GitCheckout.HasCommit(packed.Path), "packed ref");

        using TempFolder detached = new();
        detached.Write(".git/HEAD", Sha + "\n");
        Assert.IsTrue(GitCheckout.HasCommit(detached.Path), "detached HEAD");

        using TempFolder worktree = new();
        worktree.Write("main/.git/refs/heads/topic", Sha + "\n");
        worktree.Write("main/.git/worktrees/w/HEAD", "ref: refs/heads/topic\n");
        worktree.Write("main/.git/worktrees/w/commondir", "../..\n");
        worktree.Write("w/.git", "gitdir: " + System.IO.Path.Combine(worktree.Path, "main", ".git", "worktrees", "w") + "\n");
        Assert.IsTrue(GitCheckout.HasCommit(System.IO.Path.Combine(worktree.Path, "w")), "linked worktree");
    }

    [TestMethod]
    public void CheckNoVersionConstants_TheFacadeIsNotExempt()
    {
        ComplianceFacts facts = new FixtureAssembly(ComplianceScans.FacadeAssembly)
            .WithType("PowerSharp.Compat.AsposeSlides.BuildVersionInfo")
            .WithConstant("PowerSharp.Compat.AsposeSlides.BuildVersionInfo", "Version", "1.2.3")
            .Build();

        IReadOnlyList<string> violations = ComplianceScans.CheckNoVersionConstants(facts);

        Assert.HasCount(1, violations);
    }
}
