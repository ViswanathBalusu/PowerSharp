// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using Microsoft.CodeAnalysis;
using PowerSharp.Generators.Diagnostics;
using PowerSharp.Generators.Reading;
using PowerSharp.Testing;

namespace PowerSharp.Generators.Tests;

/// <summary>One template for each diagnostic of the generator (T40.29.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-240")]
public sealed class DiagnosticTests
{
    [TestMethod]
    public void ACorruptFile_IsPS4020()
    {
        Verify("PS4020", DiagnosticSeverity.Error, 0, static host => host.Add("A.potx", "no package"u8.ToArray()));
    }

    [TestMethod]
    public void AMissingFile_IsPS4020()
    {
        Verify("PS4020", DiagnosticSeverity.Error, 0, static host => host.AddMissing("A.potx"));
    }

    [TestMethod]
    public void TwoLayoutsWithOneName_ArePS4021AndGetNumbers()
    {
        string source = Verify("PS4021", DiagnosticSeverity.Warning, 1, static host => host.Add("A.potx", TemplateFiles.Package(TemplateFiles.Layout("My layout", "blank"), TemplateFiles.Layout("My-Layout", "blank"))));

        Assert.Contains("class MyLayout\n", source);
        Assert.Contains("class MyLayout_2\n", source);
    }

    [TestMethod]
    public void TwoPlaceholdersWithOneName_ArePS4022AndGetNumbers()
    {
        string source = Verify("PS4022", DiagnosticSeverity.Warning, 1, static host => host.Add("A.potx", TemplateFiles.Package(TemplateFiles.Layout("L", "cust", new("Text", "body", 1), new("text", "body", 2)))));

        Assert.Contains(" Text { get; }", source);
        Assert.Contains(" Text_2 { get; }", source);
    }

    [TestMethod]
    public void AFileOverTheLimit_IsPS4023()
    {
        Verify("PS4023", DiagnosticSeverity.Error, 0, static host => host.Property("PowerSharpTemplateMaxBytes", "100").Add("A.potx", TemplateFiles.Package(TemplateFiles.Layout("L", "blank"))));
    }

    [TestMethod]
    public void ATemplateWithoutLayouts_IsPS4024()
    {
        Verify("PS4024", DiagnosticSeverity.Warning, 0, static host => host.Add("A.potx", TemplateFiles.Package()));
    }

    [TestMethod]
    public void TheDescriptors_AreThoseOfTheRegistry()
    {
        using var registry = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "registry.json")));
        var severities = registry.RootElement.GetProperty("codes").EnumerateArray()
            .Where(static entry => entry.GetProperty("code").GetString()!.StartsWith("PS402", StringComparison.Ordinal))
            .ToDictionary(static entry => entry.GetProperty("code").GetString()!, static entry => entry.GetProperty("severity").GetString()!);
        DiagnosticDescriptor[] descriptors =
        [
            GeneratorDiagnostics.TemplateUnreadable, GeneratorDiagnostics.DuplicateLayoutNames, GeneratorDiagnostics.PlaceholderNameCollision, GeneratorDiagnostics.TemplateTooLarge, GeneratorDiagnostics.TemplateHasNoLayouts,
        ];

        Assert.HasCount(descriptors.Length, severities);
        foreach (DiagnosticDescriptor descriptor in descriptors)
        {
            Assert.AreEqual(severities[descriptor.Id], descriptor.DefaultSeverity.ToString().ToLowerInvariant(), descriptor.Id);
        }
    }

    private static string Verify(string id, DiagnosticSeverity severity, int sources, Action<GeneratorHost> add)
    {
        using var host = new GeneratorHost();
        add(host);
        GeneratorRunResult result = host.Run();
        Diagnostic diagnostic = Assert.ContainsSingle(result.Diagnostics);
        string path = Path.Combine(host.Folder, "A.potx");
        Assert.AreEqual(id, diagnostic.Id);
        Assert.AreEqual(severity, diagnostic.Severity);
        Assert.AreEqual(path, diagnostic.Location.GetLineSpan().Path);
        Assert.Contains(path, diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture));
        Assert.HasCount(sources, result.GeneratedSources);
        return sources == 0 ? "" : result.GeneratedSources[0].SourceText.ToString();
    }
}
