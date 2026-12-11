// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Eng.Dependencies;
using PowerSharp.Eng.Tests.Support;

namespace PowerSharp.Eng.Tests.Dependencies;

/// <summary>
/// T02.02.03 (FR-PLT-001, FR-PLT-002, FR-PLT-007, TR-PLT-001, TR-PLT-002): the scope rules of the allow-list applied to
/// runtime closures. The fixture assets files model the three failure classes of TR-PLT-002 against the real
/// allow-list, one finding each; the real repository snapshot produces none.
/// </summary>
[TestClass]
public sealed class DependencyAuditTests
{
    private static readonly AllowList s_realAllowList = AllowListFactory.Real();

    private static string[] Audit(AssetsFixture fixture, AllowList? allowList = null)
    {
        RuntimeClosure closure = AssetsFileReader.Parse(fixture.ToJson(), "fixture");
        return [.. new DependencyAudit(allowList ?? s_realAllowList).Audit(closure).Select(static finding => finding.ToString())];
    }

    // ----- TR-PLT-002: exactly one finding per fixture -----

    [TestMethod]
    public void ForbiddenTransitivePackage_IsOneFindingWithTheChain()
    {
        AssetsFixture fixture = new AssetsFixture("PowerSharp.Rendering")
            .Package("System.IO.Hashing", "11.0.1", ["Newtonsoft.Json"])
            .Package("Newtonsoft.Json", "13.0.3")
            .Direct("System.IO.Hashing");

        string[] findings = Audit(fixture);

        Expect.Sequence(findings, "PowerSharp.Rendering: Newtonsoft.Json 13.0.3 not allowed (not in allow-list); chain: PowerSharp.Rendering → System.IO.Hashing 11.0.1 → Newtonsoft.Json 13.0.3");
    }

    [TestMethod]
    public void ThirdPartyPackageAddedToTheCoreLibrary_IsOneFinding()
    {
        // The draft-PR scenario of T02.02.06.
        AssetsFixture fixture = new AssetsFixture("PowerSharp")
            .Package("Newtonsoft.Json", "13.0.3")
            .Direct("Newtonsoft.Json");

        string[] findings = Audit(fixture);

        Expect.Sequence(findings, "PowerSharp: Newtonsoft.Json 13.0.3 not allowed (not in allow-list); chain: PowerSharp → Newtonsoft.Json 13.0.3");
    }

    [TestMethod]
    public void PackageOutsideItsScope_IsOneFinding()
    {
        AssetsFixture fixture = new AssetsFixture("PowerSharp")
            .Package("Microsoft.Extensions.AI.Abstractions", "11.1.0")
            .Direct("Microsoft.Extensions.AI.Abstractions");

        string[] findings = Audit(fixture);

        Expect.Sequence(findings, "PowerSharp: Microsoft.Extensions.AI.Abstractions 11.1.0 not allowed (allowed only in PowerSharp.Ai, PowerSharp.Agents); chain: PowerSharp → Microsoft.Extensions.AI.Abstractions 11.1.0");
    }

    [TestMethod]
    public void BuildPackageInARuntimeClosure_IsOneFinding()
    {
        AssetsFixture fixture = new AssetsFixture("PowerSharp.Primitives")
            .Package("Microsoft.CodeAnalysis.PublicApiAnalyzers", "5.6.0")
            .Direct("Microsoft.CodeAnalysis.PublicApiAnalyzers");

        string[] findings = Audit(fixture);

        Expect.Sequence(findings, "PowerSharp.Primitives: Microsoft.CodeAnalysis.PublicApiAnalyzers 5.6.0 not allowed (build-time package in a runtime closure); chain: PowerSharp.Primitives → Microsoft.CodeAnalysis.PublicApiAnalyzers 5.6.0");
    }

    [TestMethod]
    public void BuildPackageThatLeaksThroughAProjectReference_IsOneFinding()
    {
        AssetsFixture fixture = new AssetsFixture("PowerSharp.Rendering")
            .Project("PowerSharp.Graphics", ["Microsoft.SourceLink.GitHub"])
            .Package("Microsoft.SourceLink.GitHub", "11.0.101")
            .Direct("PowerSharp.Graphics");

        string[] findings = Audit(fixture);

        Expect.Sequence(findings, "PowerSharp.Rendering: Microsoft.SourceLink.GitHub 11.0.101 not allowed (build-time package in a runtime closure); chain: PowerSharp.Rendering → PowerSharp.Graphics → Microsoft.SourceLink.GitHub 11.0.101");
    }

    [TestMethod]
    public void PrivateBuildPackage_IsNotAFinding()
    {
        AssetsFixture fixture = new AssetsFixture("PowerSharp.Primitives")
            .Package("Microsoft.CodeAnalysis.PublicApiAnalyzers", "5.6.0")
            .Package("Microsoft.NET.ILLink.Tasks", "10.0.16")
            .PrivateDirect("Microsoft.CodeAnalysis.PublicApiAnalyzers", "Microsoft.NET.ILLink.Tasks");

        Expect.Sequence(Audit(fixture));
    }

    // ----- accepted shapes -----

    [TestMethod]
    public void ScopedPackage_ReachedThroughItsNamedPackage_IsAccepted()
    {
        // PowerSharp.AgentServer -> PowerSharp.Mcp -> PowerSharp.Ai -> Microsoft.Extensions.AI.Abstractions, and Mcp -> ModelContextProtocol -> Microsoft.Extensions.Logging.Abstractions.
        AssetsFixture fixture = new AssetsFixture("PowerSharp.AgentServer")
            .Project("PowerSharp.Mcp", ["PowerSharp.Ai", "ModelContextProtocol"])
            .Project("PowerSharp.Ai", ["Microsoft.Extensions.AI.Abstractions"])
            .Package("Microsoft.Extensions.AI.Abstractions", "11.1.0")
            .Package("ModelContextProtocol", "2.4.1", ["Microsoft.Extensions.Logging.Abstractions"])
            .Package("Microsoft.Extensions.Logging.Abstractions", "10.0.14")
            .Direct("PowerSharp.Mcp");

        Expect.Sequence(Audit(fixture));
    }

    [TestMethod]
    public void ScopedPackage_InItsNamedProject_IsAccepted()
    {
        AssetsFixture fixture = new AssetsFixture("PowerSharp.Ai")
            .Package("Microsoft.Extensions.AI.Abstractions", "11.1.0")
            .Direct("Microsoft.Extensions.AI.Abstractions");

        Expect.Sequence(Audit(fixture));
    }

    [TestMethod]
    public void ScopedPackage_ThroughAnUnrelatedProject_IsStillAFinding()
    {
        // PowerSharp.Rendering references PowerSharp.Conversion, which is not one of the named projects.
        AssetsFixture fixture = new AssetsFixture("PowerSharp.Rendering")
            .Project("PowerSharp.Conversion", ["System.Formats.Cbor"])
            .Package("System.Formats.Cbor", "11.0.1")
            .Direct("PowerSharp.Conversion");

        string[] findings = Audit(fixture);

        Expect.Sequence(findings, "PowerSharp.Rendering: System.Formats.Cbor 11.0.1 not allowed (allowed only in PowerSharp.Provenance); chain: PowerSharp.Rendering → PowerSharp.Conversion → System.Formats.Cbor 11.0.1");
    }

    [TestMethod]
    public void EveryLibraryMayUseTheRuntimeEntriesOfSection21()
    {
        AssetsFixture fixture = new AssetsFixture("PowerSharp.Packaging")
            .Package("System.Security.Cryptography.Xml", "11.0.1", ["System.Security.Cryptography.Pkcs"])
            .Package("System.Security.Cryptography.Pkcs", "11.0.1", ["System.Formats.Asn1"])
            .Package("System.Formats.Asn1", "11.0.1")
            .Package("System.IO.Hashing", "11.0.1")
            .Package("System.Numerics.Tensors", "11.0.1")
            .Direct("System.Security.Cryptography.Xml", "System.IO.Hashing", "System.Numerics.Tensors");

        Expect.Sequence(Audit(fixture));
    }

    [TestMethod]
    public void WildcardScope_MatchesProjectNames()
    {
        AllowList allowList = AllowListFactory.Create([("Contoso.Codec", "runtime", ["PowerSharp.Export.*"], "MIT")]);

        AssetsFixture inScope = new AssetsFixture("PowerSharp.Export.Pdf").Package("Contoso.Codec", "1.0.0").Direct("Contoso.Codec");
        AssetsFixture outOfScope = new AssetsFixture("PowerSharp.Imaging").Package("Contoso.Codec", "1.0.0").Direct("Contoso.Codec");

        Expect.Sequence(Audit(inScope, allowList));
        Expect.Sequence(Audit(outOfScope, allowList), "PowerSharp.Imaging: Contoso.Codec 1.0.0 not allowed (allowed only in PowerSharp.Export.*); chain: PowerSharp.Imaging → Contoso.Codec 1.0.0");
    }

    [TestMethod]
    public void SeveralViolations_AreReportedInPackageOrderOnePerLine()
    {
        AssetsFixture fixture = new AssetsFixture("PowerSharp.Rendering")
            .Package("Zeta.Lib", "1.0.0")
            .Package("Alpha.Lib", "2.0.0")
            .Package("System.IO.Hashing", "11.0.1")
            .Direct("Zeta.Lib", "Alpha.Lib", "System.IO.Hashing");

        string[] findings = Audit(fixture);

        Expect.Sequence(findings, "PowerSharp.Rendering: Alpha.Lib 2.0.0 not allowed (not in allow-list); chain: PowerSharp.Rendering → Alpha.Lib 2.0.0", "PowerSharp.Rendering: Zeta.Lib 1.0.0 not allowed (not in allow-list); chain: PowerSharp.Rendering → Zeta.Lib 1.0.0");
    }

    // ----- the real repository -----

    [TestMethod]
    public void RealRepositorySnapshot_HasNoFindings()
    {
        // Every restored project under src/ and apps/ (library packages and applications). The tree may hold no
        // project yet (T01.01.01 creates them), or only some of them restored; each restored one is audited.
        LicenseCheck licenses = new(s_realAllowList);
        FrameworkReferenceAudit frameworks = new(s_realAllowList);
        DependencyAudit audit = new(s_realAllowList);
        List<string> findings = [];
        int audited = 0;

        foreach (string assetsFile in RestoredAssetsFiles())
        {
            RuntimeClosure closure = AssetsFileReader.Read(assetsFile);
            audited++;
            findings.AddRange(audit.Audit(closure).Select(static finding => finding.ToString()));
            findings.AddRange(frameworks.Audit(closure).Select(static finding => finding.ToString()));
            findings.AddRange(licenses.Check(closure).Select(static finding => finding.ToString()));
        }

        Assert.IsEmpty(findings, $"{audited} restored projects audited:{Environment.NewLine}" + string.Join(Environment.NewLine, findings));
    }

    private static IEnumerable<string> RestoredAssetsFiles()
    {
        foreach (string folder in new[] { "src", "apps" })
        {
            string root = RepoPaths.Combine(folder);
            if (!Directory.Exists(root))
            {
                continue;
            }

            foreach (string project in Directory.EnumerateFiles(root, "*.csproj", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
            {
                if (project.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal) || project.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
                {
                    continue;
                }

                string assets = Path.Combine(Path.GetDirectoryName(project)!, "obj", "project.assets.json");
                if (File.Exists(assets))
                {
                    yield return assets;
                }
            }
        }
    }
}
