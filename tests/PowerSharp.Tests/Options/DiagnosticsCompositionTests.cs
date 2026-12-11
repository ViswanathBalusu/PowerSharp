// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Options;

/// <summary>
/// Tests that <see cref="LoadOptions"/> and <see cref="SaveOptions"/> compose <see cref="DiagnosticsOptions"/> as <c>Diagnostics</c>
/// (T05.01.04, FR-DIA-060, IR-DIA-002, spec 07 section 3.4).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class DiagnosticsCompositionTests
{
    [TestMethod]
    [Requirement("FR-DIA-060")]
    [Requirement("IR-DIA-002")]
    public void Diagnostics_Default_IsDiagnosticsOptionsDefault()
    {
        Assert.AreSame(DiagnosticsOptions.Default, new LoadOptions().Diagnostics);
        Assert.AreSame(DiagnosticsOptions.Default, new SaveOptions().Diagnostics);
    }

    [TestMethod]
    [Requirement("FR-DIA-060")]
    public void With_Diagnostics_CopiesAndLeavesTheOriginalUnchanged()
    {
        var sink = new CollectingDiagnosticsSink();
        DiagnosticsOptions diagnostics = DiagnosticsOptions.Strict with { Sink = sink };
        var load = new LoadOptions();
        var save = new SaveOptions { UpdateModifiedTime = true };

        LoadOptions loadCopy = load with { Diagnostics = diagnostics };
        SaveOptions saveCopy = save with { Diagnostics = diagnostics };

        Assert.AreSame(diagnostics, loadCopy.Diagnostics);
        Assert.AreSame(diagnostics, saveCopy.Diagnostics);
        Assert.AreSame(DiagnosticsOptions.Default, load.Diagnostics);
        Assert.AreSame(DiagnosticsOptions.Default, save.Diagnostics);
        Assert.IsTrue(saveCopy.UpdateModifiedTime);
        Assert.AreNotEqual(load, loadCopy);
        Assert.AreNotEqual(save, saveCopy);
    }

    [TestMethod]
    [Requirement("FR-DIA-060")]
    public void With_NestedDiagnosticsChange_KeepsTheComposedRecordImmutable()
    {
        LoadOptions original = new() { Diagnostics = DiagnosticsOptions.Default with { MaxPerCode = 3 } };

        LoadOptions changed = original with { Diagnostics = original.Diagnostics with { MaxPerCode = 4 } };

        Assert.AreEqual(3, original.Diagnostics.MaxPerCode);
        Assert.AreEqual(4, changed.Diagnostics.MaxPerCode);
    }

    [TestMethod]
    [Requirement("FR-DIA-061")]
    public void Validate_ValidDiagnostics_DoesNotThrow()
    {
        new LoadOptions { Diagnostics = DiagnosticsOptions.Strict }.Validate();
        new SaveOptions { Diagnostics = DiagnosticsOptions.Strict }.Validate();
    }

    [TestMethod]
    [Requirement("FR-DIA-061")]
    public void Validate_NullDiagnostics_ThrowsNamingTheProperty()
    {
        OptionsBase[] options = [new LoadOptions { Diagnostics = null! }, new SaveOptions { Diagnostics = null! }];

        foreach (OptionsBase candidate in options)
        {
            ArgumentException thrown = Assert.Throws<ArgumentException>(candidate.Validate);

            Assert.AreEqual("Diagnostics", thrown.ParamName, candidate.GetType().Name);
        }
    }

    [TestMethod]
    [Requirement("FR-DIA-061")]
    public void Validate_InvalidDiagnostics_ThrowsNamingDiagnosticsAndTheInnerMember()
    {
        DiagnosticsOptions invalid = DiagnosticsOptions.Default with { MaxPerCode = 0 };
        OptionsBase[] options = [new LoadOptions { Diagnostics = invalid }, new SaveOptions { Diagnostics = invalid }];

        foreach (OptionsBase candidate in options)
        {
            ArgumentException thrown = Assert.Throws<ArgumentException>(candidate.Validate);

            Assert.AreEqual("Diagnostics", thrown.ParamName, candidate.GetType().Name);
            StringAssert.Contains(thrown.Message, "MaxPerCode", StringComparison.Ordinal);
        }
    }

    [TestMethod]
    [Requirement("FR-DIA-061")]
    public void Validate_DiagnosticsOverrideForLintCode_Throws()
    {
        DiagnosticsOptions invalid = DiagnosticsOptions.Default with
        {
            SeverityOverrides = new Dictionary<DiagnosticCode, DiagnosticSeverity> { [DiagnosticCode.Parse("PSL3801")] = DiagnosticSeverity.Error },
        };

        ArgumentException thrown = Assert.Throws<ArgumentException>(new SaveOptions { Diagnostics = invalid }.Validate);

        Assert.AreEqual("Diagnostics", thrown.ParamName);
        StringAssert.Contains(thrown.Message, "PSL3801", StringComparison.Ordinal);
    }
}
