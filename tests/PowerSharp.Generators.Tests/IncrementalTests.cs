// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.CodeAnalysis;
using PowerSharp.Generators.Reading;
using PowerSharp.Testing;

namespace PowerSharp.Generators.Tests;

/// <summary>Which files the generator reads, and that an unchanged one is not read into code again (T40.29.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-240")]
public sealed class IncrementalTests
{
    private static readonly byte[] s_one = TemplateFiles.Package(TemplateFiles.Layout("One", "title", new PlaceholderInfo("Title 1", "ctrTitle", 0)));
    private static readonly byte[] s_two = TemplateFiles.Package(TemplateFiles.Layout("Two", "title", new PlaceholderInfo("Title 1", "ctrTitle", 0)));

    [TestMethod]
    public void AnUnchangedTemplate_IsCachedInTheSecondRun()
    {
        using var host = new GeneratorHost();
        _ = host.Add("A.potx", s_one).Add("B.potx", s_one);
        GeneratorRunResult first = host.Run();
        Assert.AreEqual("New New", Reasons(first));

        // The same bytes in a new file of a new time.
        GeneratorRunResult second = host.Add("A.potx", s_one).Run();
        Assert.AreEqual("Cached Cached", Reasons(second));
        Assert.IsTrue(second.TrackedOutputSteps.Values.SelectMany(static steps => steps).SelectMany(static step => step.Outputs).All(static output => output.Reason == IncrementalStepRunReason.Cached));

        GeneratorRunResult third = host.Add("A.potx", s_two).Run();
        Assert.AreEqual("Cached Modified", Reasons(third));
        Assert.Contains("class Two", third.GeneratedSources.Single(static item => item.HintName.StartsWith("Test.App.A.", StringComparison.Ordinal)).SourceText.ToString());
    }

    [TestMethod]
    public void OnlyFilesWithTheMetadata_AreTemplates()
    {
        using var host = new GeneratorHost();

        GeneratorRunResult result = host.Add("A.potx", s_one).Add("B.potx", s_one, isTemplate: false).Run();

        Assert.Contains("namespace Test.App.A", Assert.ContainsSingle(result.GeneratedSources).SourceText.ToString());
    }

    [TestMethod]
    [DataRow(null, "Test.App.My_2026Deck")]
    [DataRow("Contoso.Decks", "Contoso.Decks")]
    [DataRow("contoso.new.class", "contoso.@new.@class")]
    public void TheNamespace_IsThatOfTheItemOrMadeFromTheFileName(string? given, string expected)
    {
        using var host = new GeneratorHost();

        GeneratorRunResult result = host.Add("my_2026 deck.potx", s_one, classNamespace: given).Run();

        Assert.Contains("namespace " + expected + "\n", Assert.ContainsSingle(result.GeneratedSources).SourceText.ToString());
    }

    [TestMethod]
    public void ThePropsFile_ShowsTheMetadataToTheCompiler()
    {
        string props = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "PowerSharp.Generators.props"));

        Assert.Contains("""<CompilerVisibleItemMetadata Include="AdditionalFiles" MetadataName="PowerSharpTemplate" />""", props);
        Assert.Contains("""<CompilerVisibleItemMetadata Include="AdditionalFiles" MetadataName="PowerSharpTemplateNamespace" />""", props);
        Assert.Contains("""<CompilerVisibleProperty Include="PowerSharpTemplateMaxBytes" />""", props);
    }

    private static string Reasons(GeneratorRunResult result)
    {
        return string.Join(' ', result.TrackedSteps[TemplateGenerator.LayoutsStep].SelectMany(static step => step.Outputs).Select(static output => output.Reason.ToString()).Order(StringComparer.Ordinal));
    }
}
