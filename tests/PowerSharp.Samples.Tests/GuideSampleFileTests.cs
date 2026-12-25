// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using PowerSharp.Testing;
using PowerSharp.Testing.Conformance;

namespace PowerSharp.Samples.Tests;

/// <summary>The files that the samples of the guides write are valid against the schemas. What the samples print is checked by the samples job.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-THM-162")]
[Requirement("FR-MTH-090")]
[Requirement("IR-XPS-001")]
public sealed class GuideSampleFileTests
{
    [TestMethod]
    [DataRow("Rebrand", null, "rebranded.pptx")]
    [DataRow("EquationsFromLatex", "deck.pptx", "deck.pptx")]
    [DataRow("BuilderApi", "deck.pptx", "deck.pptx")]
    [DataRow("PptConversion", null, "from-ppt.pptx")]
    [DataRow("OdpConversion", null, "from-odp.pptx")]
    public void SavedPresentation_IsValid(string sample, string? argument, string file)
    {
        using var folder = new TestTempDirectory();
        Run(sample, argument is null ? folder.Path : Path.Combine(folder.Path, argument));

        SchemaAssert.Valid(File.ReadAllBytes(Path.Combine(folder.Path, file)), message: sample);
    }

    [TestMethod]
    [DataRow("deck.xps")]
    [DataRow("deck.oxps")]
    public void XpsPackage_IsValid(string file)
    {
        using var folder = new TestTempDirectory();
        Run("XpsExport", folder.Path);

        using FileStream package = File.OpenRead(Path.Combine(folder.Path, file));
        XpsValidation.AssertValid(package, file);
    }

    private static void Run(string sample, string argument)
    {
        MethodInfo main = Assembly.Load(sample).EntryPoint!;
        _ = main.Invoke(null, [new[] { argument }]);
    }
}
