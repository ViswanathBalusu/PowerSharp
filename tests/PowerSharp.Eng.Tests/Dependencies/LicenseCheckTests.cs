// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Eng.Dependencies;
using PowerSharp.Eng.Tests.Support;

namespace PowerSharp.Eng.Tests.Dependencies;

/// <summary>
/// T02.02.05 (FR-PLT-008, ADR-0009): the license check reads fixture nuspecs from a fixture packages folder. A package
/// is accepted when one OR branch of its SPDX expression uses only MIT, Apache-2.0, BSD-2-Clause and BSD-3-Clause, when
/// it equals the license recorded in the allow-list, and when URL-only packages carry a reviewed exception.
/// </summary>
[TestClass]
public sealed class LicenseCheckTests
{
    private const string Rejected = "(accepted: MIT, Apache-2.0, BSD-2-Clause, BSD-3-Clause)";

    private static string[] Check(NuspecFolder packages, string entryLicense, bool withException = false, bool useAssetsFolders = false)
    {
        AllowList allowList = AllowListFactory.Create([("Contoso.Lib", "runtime", ["*"], entryLicense)], exceptions: withException ? ["Contoso.Lib"] : null);
        AssetsFixture fixture = new AssetsFixture("PowerSharp.Rendering")
            .Package("Contoso.Lib", "1.0.0")
            .Direct("Contoso.Lib");
        if (useAssetsFolders)
        {
            fixture.PackageFolder(packages.Path);
        }

        RuntimeClosure closure = AssetsFileReader.Parse(fixture.ToJson(), "fixture");
        LicenseCheck check = useAssetsFolders ? new LicenseCheck(allowList) : new LicenseCheck(allowList, [packages.Path]);
        return [.. check.Check(closure).Select(static finding => finding.ToString())];
    }

    [TestMethod]
    [DataRow("MIT", "MIT")]
    [DataRow("Apache-2.0", "Apache-2.0")]
    [DataRow("BSD-3-Clause", "BSD-3-Clause")]
    [DataRow("BSD-2-Clause", "BSD-2-Clause")]
    [DataRow("MIT OR GPL-3.0-only", "MIT OR GPL-3.0-only")]
    [DataRow("(MIT OR Apache-2.0)", "MIT OR Apache-2.0")]
    [DataRow("Apache-2.0 WITH LLVM-exception", "Apache-2.0 WITH LLVM-exception")]
    [DataRow("mit", "MIT")]
    public void AcceptedExpression_HasNoFinding(string declared, string recorded)
    {
        using NuspecFolder packages = new();
        packages.AddExpression("Contoso.Lib", "1.0.0", declared);

        Expect.Sequence(Check(packages, recorded));
    }

    [TestMethod]
    public void NonMitCompatibleExpression_IsOneFinding()
    {
        using NuspecFolder packages = new();
        packages.AddExpression("Contoso.Lib", "1.0.0", "GPL-3.0-only");

        string[] findings = Check(packages, "GPL-3.0-only");

        Expect.Sequence(findings, $"PowerSharp.Rendering: Contoso.Lib 1.0.0 license 'GPL-3.0-only' is not MIT-compatible {Rejected}; chain: PowerSharp.Rendering → Contoso.Lib 1.0.0");
    }

    [TestMethod]
    public void ParenthesizedAndExpressionWithACopyleftLicense_IsOneFinding()
    {
        using NuspecFolder packages = new();
        packages.AddExpression("Contoso.Lib", "1.0.0", "(MIT AND LGPL-2.1-only)");

        string[] findings = Check(packages, "MIT AND LGPL-2.1-only");

        Expect.Sequence(findings, $"PowerSharp.Rendering: Contoso.Lib 1.0.0 license 'MIT AND LGPL-2.1-only' is not MIT-compatible {Rejected}; chain: PowerSharp.Rendering → Contoso.Lib 1.0.0");
    }

    [TestMethod]
    public void RejectedLicenseThatAlsoDiffersFromTheEntry_IsStillOneFinding()
    {
        using NuspecFolder packages = new();
        packages.AddExpression("Contoso.Lib", "1.0.0", "GPL-3.0-only");

        string[] findings = Check(packages, "MIT");

        Assert.HasCount(1, findings);
        StringAssert.Contains(findings[0], "license 'GPL-3.0-only' is not MIT-compatible", StringComparison.Ordinal);
        StringAssert.Contains(findings[0], "the allow-list entry expects 'MIT'", StringComparison.Ordinal);
    }

    [TestMethod]
    public void UrlOnlyPackage_WithoutException_IsOneFinding()
    {
        using NuspecFolder packages = new();
        packages.AddUrlOnly("Contoso.Lib", "1.0.0", "https://example.org/LICENSE");

        string[] findings = Check(packages, "LicenseRef-Contoso");

        Assert.HasCount(1, findings);
        StringAssert.Contains(findings[0], "PowerSharp.Rendering: Contoso.Lib 1.0.0 declares only a license URL, not an SPDX expression", StringComparison.Ordinal);
        StringAssert.Contains(findings[0], "licenseException (reviewer and date)", StringComparison.Ordinal);
        StringAssert.EndsWith(findings[0], "chain: PowerSharp.Rendering → Contoso.Lib 1.0.0", StringComparison.Ordinal);
    }

    [TestMethod]
    public void UrlOnlyPackage_WithAReviewedException_HasNoFinding()
    {
        using NuspecFolder packages = new();
        packages.AddUrlOnly("Contoso.Lib", "1.0.0", "https://example.org/LICENSE");

        Expect.Sequence(Check(packages, "LicenseRef-Contoso", withException: true));
    }

    [TestMethod]
    public void LicenseFilePackage_NeedsAnException()
    {
        using NuspecFolder packages = new();
        packages.AddFile("Contoso.Lib", "1.0.0", "License.txt");

        string[] without = Check(packages, "LicenseRef-Contoso");
        string[] with = Check(packages, "LicenseRef-Contoso", withException: true);

        Assert.HasCount(1, without);
        StringAssert.Contains(without[0], "declares only a license file", StringComparison.Ordinal);
        Expect.Sequence(with);
    }

    [TestMethod]
    public void PackageWithoutAnyLicense_IsOneFinding()
    {
        using NuspecFolder packages = new();
        packages.AddNoLicense("Contoso.Lib", "1.0.0");

        string[] findings = Check(packages, "MIT");

        Assert.HasCount(1, findings);
        StringAssert.Contains(findings[0], "declares no license", StringComparison.Ordinal);
    }

    [TestMethod]
    public void ExpressionThatDiffersFromTheEntry_IsOneFindingThatNamesBoth()
    {
        using NuspecFolder packages = new();
        packages.AddExpression("Contoso.Lib", "1.0.0", "Apache-2.0");

        string[] findings = Check(packages, "MIT");

        Expect.Sequence(findings, "PowerSharp.Rendering: Contoso.Lib 1.0.0 license changed: the package declares 'Apache-2.0' but the allow-list entry expects 'MIT'; review the new license and update the entry; chain: PowerSharp.Rendering → Contoso.Lib 1.0.0");
    }

    [TestMethod]
    public void MissingNuspec_IsOneFinding()
    {
        using NuspecFolder packages = new();

        string[] findings = Check(packages, "MIT");

        Assert.HasCount(1, findings);
        StringAssert.Contains(findings[0], "license cannot be checked (nuspec not found in the NuGet package folders; restore the project)", StringComparison.Ordinal);
    }

    [TestMethod]
    public void UnparsableExpression_IsOneFinding()
    {
        using NuspecFolder packages = new();
        packages.AddExpression("Contoso.Lib", "1.0.0", "MIT AND");

        string[] findings = Check(packages, "MIT");

        Assert.HasCount(1, findings);
        StringAssert.Contains(findings[0], "license expression 'MIT AND' is not valid SPDX", StringComparison.Ordinal);
    }

    [TestMethod]
    public void PackageFoldersOfTheAssetsFile_AreUsedWhenNoFolderIsGiven()
    {
        using NuspecFolder packages = new();
        packages.AddExpression("Contoso.Lib", "1.0.0", "MIT");

        Expect.Sequence(Check(packages, "MIT", useAssetsFolders: true));
    }

    [TestMethod]
    public void PackageWithoutAnEntry_IsStillCheckedForAcceptableLicense()
    {
        using NuspecFolder packages = new();
        packages.AddExpression("Contoso.Other", "2.0.0", "AGPL-3.0-only");
        AllowList allowList = AllowListFactory.Create([]);
        AssetsFixture fixture = new AssetsFixture("PowerSharp.Rendering").Package("Contoso.Other", "2.0.0").Direct("Contoso.Other");
        RuntimeClosure closure = AssetsFileReader.Parse(fixture.ToJson(), "fixture");

        IReadOnlyList<AuditFinding> findings = new LicenseCheck(allowList, [packages.Path]).Check(closure);

        Assert.HasCount(1, findings);
        StringAssert.Contains(findings[0].Message, "license 'AGPL-3.0-only' is not MIT-compatible", StringComparison.Ordinal);
    }

    [TestMethod]
    public void ReadLicense_DescribesEachKind()
    {
        using NuspecFolder packages = new();
        packages.AddExpression("A.Expr", "1.0.0", "MIT");
        packages.AddUrlOnly("B.Url", "1.0.0", "https://example.org/L");
        packages.AddFile("C.File", "1.0.0", "License.txt");
        packages.AddNoLicense("D.None", "1.0.0");
        AssetsFixture fixture = new AssetsFixture("PowerSharp")
            .Package("A.Expr", "1.0.0").Package("B.Url", "1.0.0").Package("C.File", "1.0.0").Package("D.None", "1.0.0").Package("E.Missing", "1.0.0")
            .Direct("A.Expr", "B.Url", "C.File", "D.None", "E.Missing");
        RuntimeClosure closure = AssetsFileReader.Parse(fixture.ToJson(), "fixture");
        LicenseCheck check = new(AllowListFactory.Create([]), [packages.Path]);

        string[] described = [.. closure.Packages.Select(package => check.ReadLicense(closure, package).Describe())];

        Expect.Sequence(described, "MIT", "URL only: https://example.org/L", "license file License.txt", "none declared", "nuspec not found");
    }
}
