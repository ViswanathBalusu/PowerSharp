// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Pptx;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Vba;

namespace PowerSharp.Tests.Vba;

/// <summary>
/// Tests of <see cref="MacroFreeSavePolicy"/> (T33.05.01; FR-VBA-100, FR-VBA-102, FR-PPTX-161, FR-PPTX-162): which targets are macro-free, that a
/// removal reports PS3306 once and a refusal raises before any output, that macro-enabled targets keep the project, and how the two options that
/// name a policy combine. The expected format lists are literals of this class, written from the lists of spec 33 FR-VBA-100 and FR-VBA-102.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-VBA-100")]
[Requirement("FR-VBA-102")]
public sealed class MacroFreeSavePolicyTests
{
    private static readonly string[] s_ps3306 = ["PS3306"];

    // ---- which formats are macro-free ----

    [TestMethod]
    [DataRow(DocumentFormat.Pptx)]
    [DataRow(DocumentFormat.Ppsx)]
    [DataRow(DocumentFormat.Potx)]
    [DataRow(DocumentFormat.Odp)]
    [DataRow(DocumentFormat.Otp)]
    [DataRow(DocumentFormat.Fodp)]
    public void IsMacroFree_TheSixFormatsOfFrVba100_IsTrue(DocumentFormat format)
    {
        Assert.IsTrue(MacroFreeSavePolicy.IsMacroFree(format));
    }

    [TestMethod]
    [DataRow(DocumentFormat.Pptm)]
    [DataRow(DocumentFormat.Ppsm)]
    [DataRow(DocumentFormat.Potm)]
    [DataRow(DocumentFormat.Ppt)]
    [DataRow(DocumentFormat.Pps)]
    [DataRow(DocumentFormat.Pot)]
    public void IsMacroFree_MacroEnabledAndBinaryFormats_IsFalse(DocumentFormat format)
    {
        Assert.IsFalse(MacroFreeSavePolicy.IsMacroFree(format));
    }

    [TestMethod]
    [DataRow(DocumentFormat.Unknown)]
    [DataRow(DocumentFormat.PptxFlatXml)]
    [DataRow(DocumentFormat.Ppt95)]
    [DataRow((DocumentFormat)99)]
    public void IsMacroFree_FormatWithoutAFixedAnswer_Throws(DocumentFormat format)
    {
        Assert.AreEqual("target", Assert.ThrowsExactly<ArgumentException>(() => MacroFreeSavePolicy.IsMacroFree(format)).ParamName);
    }

    // ---- removal with a warning ----

    [TestMethod]
    [DataRow(DocumentFormat.Pptx)]
    [DataRow(DocumentFormat.Ppsx)]
    [DataRow(DocumentFormat.Potx)]
    [DataRow(DocumentFormat.Odp)]
    [DataRow(DocumentFormat.Otp)]
    [DataRow(DocumentFormat.Fodp)]
    public void Decide_MacroFreeTargetWithRemoveWithWarning_RemovesAndReportsPs3306Once(DocumentFormat format)
    {
        using OperationScope scope = NewScope(out CollectingDiagnosticsSink sink);

        MacroFreeSaveAction action = MacroFreeSavePolicy.Decide(format, NewProject(), VbaRemovalPolicy.RemoveWithWarning, scope);

        Assert.AreEqual(MacroFreeSaveAction.Remove, action);
        CollectionAssert.AreEqual(s_ps3306, sink.Diagnostics.Select(static d => d.Code.Value).ToArray());
        Assert.AreEqual(DiagnosticSeverity.Warning, sink.Diagnostics.Single().Severity);
    }

    [TestMethod]
    public void Decide_RemovalWithAPartName_PutsTheNameInTheLocation()
    {
        using OperationScope scope = NewScope(out CollectingDiagnosticsSink sink);

        _ = MacroFreeSavePolicy.Decide(DocumentFormat.Pptx, NewProject(), VbaRemovalPolicy.RemoveWithWarning, scope, "/ppt/vbaProject.bin");

        Assert.AreEqual("/ppt/vbaProject.bin", sink.Diagnostics.Single().Location!.PartName);
    }

    [TestMethod]
    public void Decide_RemovalWithoutAPartName_HasNoPartInTheLocation()
    {
        using OperationScope scope = NewScope(out CollectingDiagnosticsSink sink);

        _ = MacroFreeSavePolicy.Decide(DocumentFormat.Odp, NewProject(), VbaRemovalPolicy.RemoveWithWarning, scope);

        Assert.IsNull(sink.Diagnostics.Single().Location?.PartName);
    }

    // ---- refusal ----

    [TestMethod]
    [DataRow(DocumentFormat.Pptx)]
    [DataRow(DocumentFormat.Ppsx)]
    [DataRow(DocumentFormat.Potx)]
    [DataRow(DocumentFormat.Odp)]
    [DataRow(DocumentFormat.Otp)]
    [DataRow(DocumentFormat.Fodp)]
    public void Decide_MacroFreeTargetWithFail_RaisesFeatureNotSupportedWithPs3306(DocumentFormat format)
    {
        using OperationScope scope = NewScope(out CollectingDiagnosticsSink sink);

        FeatureNotSupportedException exception = Assert.ThrowsExactly<FeatureNotSupportedException>(
            () => MacroFreeSavePolicy.Decide(format, NewProject(), VbaRemovalPolicy.Fail, scope));

        Assert.AreEqual("PS3306", exception.Code.Value);
        StringAssert.Contains(exception.Message, format.ToString());
        CollectionAssert.AreEqual(s_ps3306, sink.Diagnostics.Select(static d => d.Code.Value).ToArray());
    }

    // ---- macro-enabled targets keep the project ----

    [TestMethod]
    [DataRow(DocumentFormat.Pptm, VbaRemovalPolicy.RemoveWithWarning)]
    [DataRow(DocumentFormat.Pptm, VbaRemovalPolicy.Fail)]
    [DataRow(DocumentFormat.Ppsm, VbaRemovalPolicy.RemoveWithWarning)]
    [DataRow(DocumentFormat.Ppsm, VbaRemovalPolicy.Fail)]
    [DataRow(DocumentFormat.Potm, VbaRemovalPolicy.RemoveWithWarning)]
    [DataRow(DocumentFormat.Potm, VbaRemovalPolicy.Fail)]
    [DataRow(DocumentFormat.Ppt, VbaRemovalPolicy.RemoveWithWarning)]
    [DataRow(DocumentFormat.Ppt, VbaRemovalPolicy.Fail)]
    [DataRow(DocumentFormat.Pps, VbaRemovalPolicy.Fail)]
    [DataRow(DocumentFormat.Pot, VbaRemovalPolicy.Fail)]
    public void Decide_MacroEnabledTarget_KeepsTheProjectWithEitherPolicyAndReportsNothing(DocumentFormat format, VbaRemovalPolicy policy)
    {
        using OperationScope scope = NewScope(out CollectingDiagnosticsSink sink);

        MacroFreeSaveAction action = MacroFreeSavePolicy.Decide(format, NewProject(), policy, scope);

        Assert.AreEqual(MacroFreeSaveAction.Keep, action);
        Assert.IsEmpty(sink.Diagnostics);
    }

    // ---- no project ----

    [TestMethod]
    [DataRow(DocumentFormat.Pptx, VbaRemovalPolicy.Fail)]
    [DataRow(DocumentFormat.Pptm, VbaRemovalPolicy.Fail)]
    [DataRow(DocumentFormat.Odp, VbaRemovalPolicy.Fail)]
    [DataRow(DocumentFormat.Ppt, VbaRemovalPolicy.RemoveWithWarning)]
    [DataRow(DocumentFormat.Fodp, VbaRemovalPolicy.RemoveWithWarning)]
    public void Decide_WithoutAProject_HasNothingToDoAndReportsNothing(DocumentFormat format, VbaRemovalPolicy policy)
    {
        using OperationScope scope = NewScope(out CollectingDiagnosticsSink sink);

        MacroFreeSaveAction action = MacroFreeSavePolicy.Decide(format, null, policy, scope);

        Assert.AreEqual(MacroFreeSaveAction.NoProject, action);
        Assert.IsEmpty(sink.Diagnostics);
    }

    [TestMethod]
    public void Decide_BadArguments_Throw()
    {
        using OperationScope scope = NewScope(out _);

        Assert.ThrowsExactly<ArgumentNullException>(() => MacroFreeSavePolicy.Decide(DocumentFormat.Pptx, null, VbaRemovalPolicy.Fail, null!));
        Assert.ThrowsExactly<ArgumentException>(() => MacroFreeSavePolicy.Decide(DocumentFormat.PptxFlatXml, NewProject(), VbaRemovalPolicy.Fail, scope));
        Assert.ThrowsExactly<ArgumentException>(() => MacroFreeSavePolicy.Decide(DocumentFormat.Unknown, null, VbaRemovalPolicy.Fail, scope));
    }

    // ---- the two options that name a policy ----

    [TestMethod]
    [DataRow(VbaRemovalPolicy.RemoveWithWarning, MacroPolicy.DropWithWarning, VbaRemovalPolicy.RemoveWithWarning)]
    [DataRow(VbaRemovalPolicy.Fail, MacroPolicy.DropWithWarning, VbaRemovalPolicy.Fail)]
    [DataRow(VbaRemovalPolicy.RemoveWithWarning, MacroPolicy.Fail, VbaRemovalPolicy.Fail)]
    [DataRow(VbaRemovalPolicy.Fail, MacroPolicy.Fail, VbaRemovalPolicy.Fail)]
    public void Resolve_PptxFamilyTarget_FailsWhenEitherOptionFails(VbaRemovalPolicy vba, MacroPolicy macros, VbaRemovalPolicy expected)
    {
        var options = new SaveOptions { Vba = new VbaWriteOptions { OnMacroFreeFormat = vba }, Pptx = new PptxSaveOptions { Macros = macros } };

        foreach (DocumentFormat format in new[] { DocumentFormat.Pptx, DocumentFormat.Pptm, DocumentFormat.Ppsx, DocumentFormat.Ppsm, DocumentFormat.Potx, DocumentFormat.Potm, DocumentFormat.PptxFlatXml })
        {
            Assert.AreEqual(expected, MacroFreeSavePolicy.Resolve(options, format), format.ToString());
        }
    }

    [TestMethod]
    [DataRow(DocumentFormat.Odp)]
    [DataRow(DocumentFormat.Otp)]
    [DataRow(DocumentFormat.Fodp)]
    [DataRow(DocumentFormat.Ppt)]
    public void Resolve_OtherTarget_IgnoresThePptxMacrosOption(DocumentFormat format)
    {
        var options = new SaveOptions { Pptx = new PptxSaveOptions { Macros = MacroPolicy.Fail } };

        Assert.AreEqual(VbaRemovalPolicy.RemoveWithWarning, MacroFreeSavePolicy.Resolve(options, format));
        Assert.AreEqual(VbaRemovalPolicy.Fail, MacroFreeSavePolicy.Resolve(options with { Vba = new VbaWriteOptions { OnMacroFreeFormat = VbaRemovalPolicy.Fail } }, format));
    }

    [TestMethod]
    public void Resolve_DefaultOptions_RemoveWithWarning_AndANullOptionsThrows()
    {
        Assert.AreEqual(VbaRemovalPolicy.RemoveWithWarning, MacroFreeSavePolicy.Resolve(new SaveOptions(), DocumentFormat.Pptx));
        Assert.ThrowsExactly<ArgumentNullException>(() => MacroFreeSavePolicy.Resolve(null!, DocumentFormat.Pptx));
    }

    // ---- helpers ----

    private static VbaProject NewProject()
    {
        var project = new VbaProject();
        project.Modules.AddStandardModule("Module1").SourceCode = "Attribute VB_Name = \"Module1\"\r\nSub Hello()\r\nEnd Sub\r\n";
        return project;
    }

    private static OperationScope NewScope(out CollectingDiagnosticsSink sink)
    {
        sink = new CollectingDiagnosticsSink();
        return new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
    }
}
