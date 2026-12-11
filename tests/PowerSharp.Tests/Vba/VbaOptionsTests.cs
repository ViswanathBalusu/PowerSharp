// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Vba;

namespace PowerSharp.Tests.Vba;

/// <summary>Tests of the VBA options and the wiring into LoadOptions, SaveOptions and Presentation (T33.02.02, IR-VBA-003, FR-VBA-003, FR-VBA-103).</summary>
[TestClass]
public sealed class VbaOptionsTests
{
    // ---- Defaults ----

    [TestMethod]
    public void VbaReadOptions_Defaults_AnalyzeOnLoadIsFalse()
    {
        Assert.IsFalse(new VbaReadOptions().AnalyzeOnLoad);
        Assert.IsFalse(VbaReadOptions.Default.AnalyzeOnLoad);
    }

    [TestMethod]
    public void VbaWriteOptions_Defaults_RemoveWithWarningAndPreserveSignatures()
    {
        var options = new VbaWriteOptions();

        Assert.AreEqual(VbaRemovalPolicy.RemoveWithWarning, options.OnMacroFreeFormat);
        Assert.IsTrue(options.PreserveSignaturesWhenUnchanged);
        Assert.AreEqual(options, VbaWriteOptions.Default);
    }

    [TestMethod]
    public void LoadOptionsAndSaveOptions_Defaults_ComposeTheDefaultVbaOptions()
    {
        Assert.AreEqual(new VbaReadOptions(), new LoadOptions().Vba);
        Assert.AreEqual(new VbaWriteOptions(), new SaveOptions().Vba);
    }

    // ---- With copies ----

    [TestMethod]
    public void With_VbaReadOptions_CopiesAndLeavesTheOriginalUnchanged()
    {
        var original = new VbaReadOptions();

        VbaReadOptions copy = original with { AnalyzeOnLoad = true };

        Assert.IsTrue(copy.AnalyzeOnLoad);
        Assert.IsFalse(original.AnalyzeOnLoad);
        Assert.AreNotEqual(original, copy);
    }

    [TestMethod]
    public void With_VbaWriteOptions_CopiesAndKeepsOtherMembers()
    {
        var original = new VbaWriteOptions { PreserveSignaturesWhenUnchanged = false };

        VbaWriteOptions copy = original with { OnMacroFreeFormat = VbaRemovalPolicy.Fail };

        Assert.AreEqual(VbaRemovalPolicy.Fail, copy.OnMacroFreeFormat);
        Assert.IsFalse(copy.PreserveSignaturesWhenUnchanged);
        Assert.AreEqual(VbaRemovalPolicy.RemoveWithWarning, original.OnMacroFreeFormat);
        Assert.AreEqual(copy, original with { OnMacroFreeFormat = VbaRemovalPolicy.Fail });
    }

    [TestMethod]
    public void With_VbaOnLoadAndSaveOptions_CopiesTheComposedValue()
    {
        LoadOptions load = new LoadOptions() with { Vba = new VbaReadOptions(true) };
        SaveOptions save = new SaveOptions() with { Vba = new VbaWriteOptions { OnMacroFreeFormat = VbaRemovalPolicy.Fail } };

        Assert.IsTrue(load.Vba.AnalyzeOnLoad);
        Assert.AreEqual(VbaRemovalPolicy.Fail, save.Vba.OnMacroFreeFormat);
        Assert.IsFalse(new LoadOptions().Vba.AnalyzeOnLoad);
    }

    // ---- Validation ----

    [TestMethod]
    public void Validate_Defaults_DoNotThrow()
    {
        new VbaWriteOptions().Validate();
        new LoadOptions().Validate();
        new SaveOptions().Validate();
        new SaveOptions { Vba = new VbaWriteOptions { OnMacroFreeFormat = VbaRemovalPolicy.Fail } }.Validate();
    }

    [TestMethod]
    public void VbaWriteOptions_UndefinedPolicy_ThrowsWhenAssigned()
    {
        ArgumentException thrown = Assert.Throws<ArgumentException>(
            () => new VbaWriteOptions { OnMacroFreeFormat = (VbaRemovalPolicy)99 });

        Assert.AreEqual("OnMacroFreeFormat", thrown.ParamName);
        StringAssert.Contains(thrown.Message, "99", StringComparison.Ordinal);
    }

    [TestMethod]
    public void VbaWriteOptions_UndefinedPolicyThroughWith_Throws()
    {
        var original = new VbaWriteOptions();

        ArgumentException thrown = Assert.Throws<ArgumentException>(
            () => original with { OnMacroFreeFormat = (VbaRemovalPolicy)(-1) });

        Assert.AreEqual("OnMacroFreeFormat", thrown.ParamName);
    }

    [TestMethod]
    public void Validate_NullVbaOptions_ThrowsArgumentExceptionNamingTheProperty()
    {
        ArgumentException load = Assert.Throws<ArgumentException>(new LoadOptions { Vba = null! }.Validate);
        ArgumentException save = Assert.Throws<ArgumentException>(new SaveOptions { Vba = null! }.Validate);

        Assert.AreEqual("Vba", load.ParamName);
        Assert.AreEqual("Vba", save.ParamName);
    }

    // ---- Presentation.VbaProject ----

    [TestMethod]
    public void VbaProject_NewPresentation_IsNull()
    {
        var presentation = new Presentation();

        Assert.IsNull(presentation.VbaProject);
    }

    [TestMethod]
    public void EnsureVbaProject_OnDeckWithoutProject_CreatesDefaultProject()
    {
        var presentation = new Presentation();

        VbaProject project = presentation.EnsureVbaProject();

        Assert.AreSame(project, presentation.VbaProject);
        Assert.AreEqual("VBAProject", project.Name);
        Assert.AreEqual(1252, project.CodePage);
        Assert.HasCount(0, project.Modules);
    }

    [TestMethod]
    public void EnsureVbaProject_OnDeckWithProject_ReturnsTheExistingProject()
    {
        var presentation = new Presentation();
        VbaProject first = presentation.EnsureVbaProject();
        first.Modules.AddStandardModule("Module1");

        VbaProject second = presentation.EnsureVbaProject();

        Assert.AreSame(first, second);
        Assert.HasCount(1, second.Modules);
    }

    [TestMethod]
    public void VbaProject_AssignNull_ClearsTheProject()
    {
        var presentation = new Presentation();
        presentation.EnsureVbaProject();

        presentation.VbaProject = null;

        Assert.IsNull(presentation.VbaProject);
    }

    [TestMethod]
    public void VbaProject_AssignProject_IsExposed()
    {
        var presentation = new Presentation();
        var project = new VbaProject("Deck");

        presentation.VbaProject = project;

        Assert.AreSame(project, presentation.VbaProject);
    }

    [TestMethod]
    public void RemoveVbaProject_ReportsWhetherAProjectWasRemoved()
    {
        var presentation = new Presentation();

        Assert.IsFalse(presentation.RemoveVbaProject());

        presentation.EnsureVbaProject();

        Assert.IsTrue(presentation.RemoveVbaProject());
        Assert.IsNull(presentation.VbaProject);
        Assert.IsFalse(presentation.RemoveVbaProject());
    }
}
