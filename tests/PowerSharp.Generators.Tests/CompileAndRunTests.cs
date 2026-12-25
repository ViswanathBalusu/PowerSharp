// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.Json.Nodes;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Testing;
using PowerSharp.Testing.Snapshots;

namespace PowerSharp.Generators.Tests;

/// <summary>The sample, which the compiler builds with the generator and with the analyzers for trimming and NativeAOT, makes the deck of the snapshot (T40.29.06).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-ENH-012")]
[Requirement("FR-ENH-241")]
public sealed class CompileAndRunTests
{
    [TestMethod]
    [DoNotParallelize]
    [Timeout(TestTimeouts.Slow)]
    public void TheSample_MakesTheDeckOfTheSnapshot()
    {
        using var folder = new TestTempDirectory();
        using var printed = new StringWriter();
        TextWriter console = Console.Out;
        try
        {
            Console.SetOut(printed);
            _ = typeof(PowerSharp.Samples.TypedTemplate.Contoso.TitleSlide).Assembly.EntryPoint!.Invoke(null, [new[] { folder.Path }]);
        }
        finally
        {
            Console.SetOut(console);
        }

        Snapshot.Match(printed.ToString(), "transcript");
        using var deck = Presentation.Load(folder.GetPath("results.pptx"));
        string view = JsonNode.Parse(deck.Describe().ToJson())!.ToJsonString(new JsonSerializerOptions { WriteIndented = true, NewLine = "\n" });
        Snapshot.Match(view, "view", ".json");
    }

    [TestMethod]
    public void TheTemplate_HasTheClassesOfTheSample()
    {
        using var host = new GeneratorHost("public static class Uses { public static System.Type? Type(Test.App.Contoso.SalesReport report) => report.Trend.Shape?.GetType(); }");

        _ = host.Add("Contoso.potx", File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Contoso.potx"))).Compile();
    }
}
