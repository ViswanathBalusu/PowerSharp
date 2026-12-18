// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Architecture.Tests.Compliance;
using PowerSharp.Testing;

namespace PowerSharp.Architecture.Tests;

/// <summary>
/// PowerSharp is MIT licensed and has no license-key, activation, evaluation-limit or metering code, and no library contacts a license service
/// (FR-CMP-004, FR-CMP-005, TR-CMP-004, T37.02.03). Only the Aspose.Slides compatibility facade, <see cref="ComplianceScans.FacadeAssembly"/>, may
/// carry the no-op shims of FR-CMP-067. The tests read the compiled assemblies of the projects under src/ that the test project builds (see
/// PowerSharp.Architecture.Tests.csproj) and prove on emitted fixture assemblies that each check catches a violation.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CMP-004")]
[Requirement("FR-CMP-005")]
[Requirement("TR-CMP-004")]
public sealed class NoLicensingTests
{
    private const string Fixtures = "Fixture.Licensing";

    private static void AssertNone(IReadOnlyList<string> violations)
    {
        Assert.IsEmpty(violations, Environment.NewLine + string.Join(Environment.NewLine, violations));
    }

    private static IReadOnlyList<string> CheckAll(ComplianceFacts facts)
    {
        return
        [
            .. ComplianceScans.CheckNoLicensingTypes(facts),
            .. ComplianceScans.CheckNoLicenseServiceAccess(facts),
            .. ComplianceScans.CheckNoVersionConstants(facts),
        ];
    }

    // ------------------------------------------------------------------ the repository

    [TestMethod]
    public void Types_ShippedAssemblies_DefineNoLicensingActivationOrMeteringCode()
    {
        Assert.IsNotEmpty(ShippedAssemblies.All, "No compiled assembly was found; see layering-assemblies.txt.");

        IReadOnlyList<string> violations = [.. ShippedAssemblies.All.SelectMany(ComplianceScans.CheckNoLicensingTypes)];

        AssertNone(violations);
    }

    [TestMethod]
    public void Services_ShippedAssemblies_AreNeverContacted()
    {
        Assert.IsNotEmpty(ShippedAssemblies.All, "No compiled assembly was found; see layering-assemblies.txt.");

        IReadOnlyList<string> violations = [.. ShippedAssemblies.All.SelectMany(ComplianceScans.CheckNoLicenseServiceAccess)];

        AssertNone(violations);
    }

    [TestMethod]
    public void VersionConstants_ShippedAssembliesOtherThanTheFacade_AreNotExposed()
    {
        Assert.IsNotEmpty(ShippedAssemblies.All, "No compiled assembly was found; see layering-assemblies.txt.");

        IReadOnlyList<string> violations = [.. ShippedAssemblies.All.Where(static facts => facts.AssemblyName != ComplianceScans.FacadeAssembly).SelectMany(ComplianceScans.CheckNoVersionConstants)];

        AssertNone(violations);
    }

    // ------------------------------------------------------------------ the checks catch violations

    [TestMethod]
    public void CheckAll_CleanAssembly_Passes()
    {
        ComplianceFacts facts = new FixtureAssembly(Fixtures)
            .WithType("Fixture.Licensing.SlideDeck")
            .WithMethod("Fixture.Licensing.SlideDeck", "Save")
            .WithConstant("Fixture.Licensing.SlideDeck", "MaxSlides", "100")
            .Build();

        IReadOnlyList<string> violations = CheckAll(facts);

        AssertNone(violations);
    }

    [TestMethod]
    [DataRow("Fixture.Licensing.License")]
    [DataRow("Fixture.Licensing.ILicense")]
    [DataRow("Fixture.Licensing.LicenseManager")]
    [DataRow("Fixture.Licensing.LicenceKey")]
    [DataRow("Fixture.Licensing.LicensedFeatureSet")]
    [DataRow("Fixture.Licensing.IMetered")]
    [DataRow("Fixture.Licensing.Metered")]
    [DataRow("Fixture.Licensing.UsageMetering")]
    [DataRow("Fixture.Licensing.Activation")]
    [DataRow("Fixture.Licensing.ProductActivator")]
    public void CheckNoLicensingTypes_TypeAboutLicensingActivationOrMetering_Fails(string type)
    {
        ComplianceFacts facts = new FixtureAssembly(Fixtures).WithType(type, isPublic: false).Build();

        IReadOnlyList<string> violations = ComplianceScans.CheckNoLicensingTypes(facts);

        Assert.HasCount(1, violations);
        StringAssert.Contains(violations[0], "defines the type " + type, StringComparison.Ordinal);
    }

    [TestMethod]
    [DataRow("SetLicense")]
    [DataRow("SetMeteredKey")]
    [DataRow("ActivateProduct")]
    public void CheckNoLicensingTypes_MemberAboutLicensingActivationOrMetering_Fails(string method)
    {
        ComplianceFacts facts = new FixtureAssembly(Fixtures)
            .WithType("Fixture.Licensing.Settings")
            .WithMethod("Fixture.Licensing.Settings", method)
            .Build();

        IReadOnlyList<string> violations = ComplianceScans.CheckNoLicensingTypes(facts);

        Assert.HasCount(1, violations);
        StringAssert.Contains(violations[0], "Fixture.Licensing.Settings." + method, StringComparison.Ordinal);
    }

    [TestMethod]
    public void CheckNoLicensingTypes_TheSvgActivateEvent_IsNotLicensingCode()
    {
        ComplianceFacts facts = new FixtureAssembly("PowerSharp.Export.Svg")
            .WithType("PowerSharp.Export.Svg.SvgEvent")
            .WithConstant("PowerSharp.Export.Svg.SvgEvent", "OnActivate", "onactivate")
            .Build();

        IReadOnlyList<string> violations = CheckAll(facts);

        AssertNone(violations);
    }

    [TestMethod]
    public void CheckNoLicensingTypes_AnotherMemberCalledOnActivate_StillFails()
    {
        ComplianceFacts facts = new FixtureAssembly(Fixtures)
            .WithType("Fixture.Licensing.SvgEvent")
            .WithConstant("Fixture.Licensing.SvgEvent", "OnActivate", "onactivate")
            .Build();

        IReadOnlyList<string> violations = ComplianceScans.CheckNoLicensingTypes(facts);

        Assert.HasCount(1, violations);
        StringAssert.Contains(violations[0], "Fixture.Licensing.SvgEvent.OnActivate", StringComparison.Ordinal);
    }

    [TestMethod]
    [DataRow("Fixture.Licensing.Relicensing")]
    [DataRow("Fixture.Licensing.Meter")]
    [DataRow("Fixture.Licensing.PowerSharpTelemetry")]
    [DataRow("Fixture.Licensing.ActivityFeed")]
    public void CheckNoLicensingTypes_NamesThatOnlyResembleTheWords_Pass(string type)
    {
        ComplianceFacts facts = new FixtureAssembly(Fixtures).WithType(type).Build();

        IReadOnlyList<string> violations = ComplianceScans.CheckNoLicensingTypes(facts);

        AssertNone(violations);
    }

    [TestMethod]
    public void CheckNoLicensingTypes_TheFacade_MayCarryTheShims()
    {
        ComplianceFacts facts = new FixtureAssembly(ComplianceScans.FacadeAssembly)
            .WithType("PowerSharp.Compat.AsposeSlides.License")
            .WithMethod("PowerSharp.Compat.AsposeSlides.License", "SetLicense")
            .WithType("PowerSharp.Compat.AsposeSlides.Metered")
            .WithMethod("PowerSharp.Compat.AsposeSlides.Metered", "SetMeteredKey")
            .WithString("https://license.example.com/activate")
            .WithCall(typeof(HttpClient).GetConstructor(Type.EmptyTypes)!)
            .Build();

        IReadOnlyList<string> violations = [.. ComplianceScans.CheckNoLicensingTypes(facts), .. ComplianceScans.CheckNoLicenseServiceAccess(facts)];

        AssertNone(violations);
    }

    [TestMethod]
    public void CheckNoLicensingTypes_AnotherAssemblyWithTheFacadeShims_Fails()
    {
        ComplianceFacts facts = new FixtureAssembly("PowerSharp.Conversion")
            .WithType("PowerSharp.Conversion.License")
            .WithMethod("PowerSharp.Conversion.License", "SetLicense")
            .Build();

        IReadOnlyList<string> violations = ComplianceScans.CheckNoLicensingTypes(facts);

        Assert.HasCount(2, violations);
    }

    [TestMethod]
    [DataRow("https://license.example.com/check")]
    [DataRow("https://licensing.vendor.io/v1/validate")]
    [DataRow("https://example.com/api/activate")]
    [DataRow("https://example.com/api/product-activation/start")]
    [DataRow("https://api.example.com/metering/report")]
    [DataRow("Call HTTPS://EXAMPLE.COM/Activate?key=1 now")]
    public void CheckNoLicenseServiceAccess_UrlOfALicenseService_Fails(string text)
    {
        ComplianceFacts facts = new FixtureAssembly(Fixtures).WithString(text).Build();

        IReadOnlyList<string> violations = ComplianceScans.CheckNoLicenseServiceAccess(facts);

        Assert.HasCount(1, violations);
        StringAssert.Contains(violations[0], "names a license, activation or metering service", StringComparison.Ordinal);
    }

    [TestMethod]
    [DataRow("https://opensource.org/licenses/MIT")]
    [DataRow("https://licenses.nuget.org/MIT")]
    [DataRow("https://creativecommons.org/licenses/by/4.0/")]
    [DataRow("https://schemas.openxmlformats.org/package/2006/relationships")]
    [DataRow("activate the slide")]
    public void CheckNoLicenseServiceAccess_OtherUrlsAndText_Pass(string text)
    {
        ComplianceFacts facts = new FixtureAssembly(Fixtures).WithString(text).Build();

        IReadOnlyList<string> violations = ComplianceScans.CheckNoLicenseServiceAccess(facts);

        AssertNone(violations);
    }

    [TestMethod]
    public void CheckNoLicenseServiceAccess_NetworkApiTogetherWithLicensingCode_Fails()
    {
        ComplianceFacts facts = new FixtureAssembly(Fixtures)
            .WithType("Fixture.Licensing.LicenseChecker")
            .WithCall(typeof(HttpClient).GetConstructor(Type.EmptyTypes)!)
            .Build();

        IReadOnlyList<string> violations = ComplianceScans.CheckNoLicenseServiceAccess(facts);

        Assert.HasCount(1, violations);
        StringAssert.Contains(violations[0], "System.Net.Http.HttpClient", StringComparison.Ordinal);
    }

    [TestMethod]
    public void CheckNoLicenseServiceAccess_NetworkApiAndLicenseUrl_FailsOncePerFinding()
    {
        ComplianceFacts facts = new FixtureAssembly(Fixtures)
            .WithCall(typeof(HttpClient).GetConstructor(Type.EmptyTypes)!)
            .WithString("https://license.example.com/activate")
            .Build();

        IReadOnlyList<string> violations = ComplianceScans.CheckNoLicenseServiceAccess(facts);

        Assert.HasCount(2, violations);
    }

    [TestMethod]
    public void CheckNoLicenseServiceAccess_NetworkApiWithoutLicensingCode_IsLeftToTheSecurityTests()
    {
        ComplianceFacts facts = new FixtureAssembly(Fixtures)
            .WithCall(typeof(HttpClient).GetConstructor(Type.EmptyTypes)!)
            .WithString("https://example.com/slides.pptx")
            .Build();

        IReadOnlyList<string> violations = ComplianceScans.CheckNoLicenseServiceAccess(facts);

        AssertNone(violations);
    }

    [TestMethod]
    public void CheckAll_FixtureThatViolatesEveryRule_FailsOnEachOne()
    {
        ComplianceFacts facts = new FixtureAssembly("Fixture.Violating")
            .WithType("Fixture.Violating.LicenseManager")
            .WithMethod("Fixture.Violating.LicenseManager", "Validate")
            .WithType("Fixture.Violating.BuildInfo")
            .WithConstant("Fixture.Violating.BuildInfo", "Version", "1.2.3")
            .WithCall(typeof(HttpClient).GetConstructor(Type.EmptyTypes)!)
            .WithString("https://license.example.com/activate")
            .Build();

        IReadOnlyList<string> violations = CheckAll(facts);

        Assert.IsTrue(violations.Any(static message => message.Contains("defines the type Fixture.Violating.LicenseManager", StringComparison.Ordinal)), string.Join(Environment.NewLine, violations));
        Assert.IsTrue(violations.Any(static message => message.Contains("names a license, activation or metering service", StringComparison.Ordinal)), string.Join(Environment.NewLine, violations));
        Assert.IsTrue(violations.Any(static message => message.Contains("can reach a license service", StringComparison.Ordinal)), string.Join(Environment.NewLine, violations));
        Assert.IsTrue(violations.Any(static message => message.Contains("exposes the constant Fixture.Violating.BuildInfo.Version", StringComparison.Ordinal)), string.Join(Environment.NewLine, violations));
    }
}
