// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;

namespace PowerSharp.Samples.Tests;

/// <summary>Each persona of section 4 of spec chapter 00 has a sample that the samples job builds, runs and checks (T35.16.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("NFR-NFR-261")]
public sealed class PersonaSampleTests
{
    private static readonly string s_root = Testing.Corpus.Corpus.Default.RepositoryRoot;

    // The first words of the persona in the table, and samples for it.
    private static readonly (string Persona, string Samples)[] s_samples =
    [
        ("Server developer", "Pptx/SaveVariants XpsExport"),
        ("Document-generation developer", "PowerSharp.Samples.TemplateBinding DocumentModel/BuildFromTemplate"),
        ("Content-processing developer", "Pictures/ExtractImages DocumentModel/MergeDecks"),
        ("Desktop/mobile developer", "PowerSharp.Samples.RasterOutput"),
        ("Compliance engineer", "Compliance/ArchivalPdf Compliance/PasswordProtection"),
        ("Migrating", "Migration/MoveFromAnotherLibrary"),
        ("AI agent developer", "Ai/FunctionCalling Mcp/EmbeddedServer"),
        ("AI agent (", "Agents/AgentLoop"),
        ("Person working with the agent", "Agents/DeckAgent"),
        ("Remote agent", "Mcp/EmbeddedServer"),
    ];

    [TestMethod]
    public void EveryPersonaOfTheSpec_HasASampleWithExpectedOutput()
    {
        string chapter = File.ReadAllText(Path.Combine(s_root, "docs", "spec", "00-overview.md"));
        string[] personas =
        [
            .. chapter.ReplaceLineEndings("\n").Split("\n## 4. Personas\n")[1].Split("\n## ")[0].Split('\n')
                .Where(static line => line.StartsWith('|')).Skip(2).Select(static line => line.Split('|')[1].Trim()),
        ];

        Assert.HasCount(s_samples.Length, personas);
        foreach (string persona in personas)
        {
            string samples = Assert.ContainsSingle(entry => persona.StartsWith(entry.Persona, StringComparison.Ordinal), s_samples, persona).Samples;
            foreach (string sample in samples.Split(' '))
            {
                string name = Path.GetFileName(sample);
                string folder = Path.Combine(s_root, "samples", sample);
                Assert.IsTrue(File.Exists(Path.Combine(folder, name + ".csproj")) && File.Exists(Path.Combine(folder, name + ".expected.txt")), sample);
            }
        }
    }
}
