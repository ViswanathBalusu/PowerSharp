// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Tests.Diagnostics;
using PowerSharp.Vba;
using PowerSharp.Vba.Risk;

namespace PowerSharp.Tests.Docs;

/// <summary>Compiles and runs the code of <c>docs/guide/vba.md</c> (T33.10.06, TR-VBA-009) and checks that the page is in step with it and with the diagnostics.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-VBA-009")]
public sealed partial class VbaGuideSnippetTests
{
    [TestMethod]
    public void GuideProgram_Runs()
    {
        using var presentation = Presentation.Create();
        VbaProject project = presentation.EnsureVbaProject();
        VbaStandardModule module = project.Modules.AddStandardModule("Exports");
        module.SourceCode += "Public Sub WriteTitles()\r\n    Open \"titles.txt\" For Output As #1\r\n    Close #1\r\nEnd Sub\r\n";
        VbaClassModule customer = project.Modules.AddClassModule("Customer");
        VbaRegisteredReference automation = project.References.AddRegistered("stdole", "*\\G{00020430-0000-0000-C000-000000000046}#2.0#0#C:\\Windows\\system32\\stdole2.tlb#OLE Automation");
        IReadOnlyList<VbaMacro> macros = MacroEnumerator.Enumerate(project);
        byte[] binary = project.ToBinary();
        var copy = VbaProject.FromBinary(binary);
        using var clean = new MemoryStream();
        presentation.Save(clean, DocumentFormat.Pptx);
        var strict = new SaveOptions { Vba = new VbaWriteOptions { OnMacroFreeFormat = VbaRemovalPolicy.Fail } };
        var report = MacroRiskReport.Analyze(project);
        foreach (MacroFinding finding in report.Findings)
        {
            Console.WriteLine($"{finding.RuleId} {finding.Severity} {finding.ModuleName}, line {finding.Line}");
        }

        bool startsAlone = report.Summary.AutoExecWithCapability;
        string json = report.ToJson();

        Assert.AreEqual("WriteTitles", macros.Single().Name);
        Assert.AreEqual(VbaModuleKind.Class, customer.Kind);
        Assert.AreEqual(2u, automation.MajorVersion);
        Assert.AreEqual(module.SourceCode, copy.Modules.Find("Exports")?.SourceCode);
        Assert.IsNotNull(presentation.VbaProject);
        using var written = Presentation.Load(clean.ToArray());
        Assert.IsNull(written.VbaProject);
        using var refused = new MemoryStream();
        Assert.ThrowsExactly<FeatureNotSupportedException>(() => presentation.Save(refused, DocumentFormat.Pptx, strict));
        Assert.AreEqual(0L, refused.Length);
        Assert.IsNotEmpty(report.Findings);
        Assert.IsFalse(startsAlone);
        Assert.Contains("WriteTitles", module.SourceCode);
        Assert.StartsWith("{", json);
    }

    [TestMethod]
    public void GuideCode_IsTheCodeThatThisTestCompiles()
    {
        var compiled = File.ReadAllLines(RepositoryFiles.Path("tests/PowerSharp.Tests/Docs/VbaGuideSnippetTests.cs")).Select(static line => line.Trim()).ToHashSet(StringComparer.Ordinal);
        string[] blocks = [.. CodeBlock().Matches(Guide()).Select(static match => match.Groups[1].Value)];

        Assert.AreNotEqual(0, blocks.Length);
        foreach (string line in blocks.SelectMany(static block => block.Split('\n')).Select(static line => line.Trim()))
        {
            Assert.IsTrue(line.Length == 0 || compiled.Contains(line), "The guide has a line that the test does not compile: " + line);
        }
    }

    // Every code of chapter 33 is in the guide except PS3304 and PS3307, which are repairs and notes that need no action, and the guide names no code that does not exist.
    [TestMethod]
    public void GuideCodes_AreRegistered()
    {
        string[] codes = [.. Code().Matches(Guide()).Select(static match => match.Value).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

        CollectionAssert.AreEqual((string[])["PS0511", "PS3301", "PS3302", "PS3303", "PS3305", "PS3306", "PS3308", "PS3309"], codes);
        string reference = File.ReadAllText(RepositoryFiles.Path("docs/reference/codes.md"));
        foreach (string code in codes)
        {
            Assert.Contains(code, reference);
        }
    }

    private static string Guide()
    {
        return File.ReadAllText(RepositoryFiles.Path("docs/guide/vba.md"));
    }

    [GeneratedRegex("```csharp\r?\n(.*?)```", RegexOptions.Singleline)]
    private static partial Regex CodeBlock();

    [GeneratedRegex("PS[0-9]{4}")]
    private static partial Regex Code();
}
