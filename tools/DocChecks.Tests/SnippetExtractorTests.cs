// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.DocChecks;

namespace PowerSharp.DocChecks.Tests;

/// <summary>The C# blocks of the guides and package readmes become a project that the docs job compiles (T35.16.03, NFR-NFR-262).</summary>
[TestClass]
public sealed class SnippetExtractorTests
{
    private const string Guide = """
        # A guide

        <!-- snippet-context
        using PowerSharp;
        static Presentation deck = null!;
        -->

        ```csharp
        using System.Text;
        using var file = new MemoryStream();
        ```

        <!-- snippet: fragment -->

        ```csharp
        catch (Exception)
        ```

        - In a list:

          ```csharp
          internal sealed class Helper
          {
          }
          ```

        ```text
        not code
        ```
        """;

    [TestMethod]
    public void Blocks_FindsTheCSharpBlocksWithTheirLinesAndTheMarker()
    {
        IReadOnlyList<Snippet> blocks = SnippetExtractor.Blocks(Guide);

        CollectionAssert.AreEqual(new[] { 9, 16, 22 }, blocks.Select(static block => block.Line).ToArray());
        CollectionAssert.AreEqual(new[] { false, true, false }, blocks.Select(static block => block.IsFragment).ToArray());
        Assert.AreEqual("internal sealed class Helper\n{\n}", blocks[2].Code);
    }

    [TestMethod]
    public void Generate_PutsUsingsOnTopStatementsIntoMethodsAndDeclarationsIntoTheClass()
    {
        string code = SnippetExtractor.Generate("docs/guides/a-guide.md", "a-guide.md", Guide)!;

        Assert.Contains("using PowerSharp;\n", code);
        Assert.Contains("using System.Text;\n", code);
        Assert.Contains("namespace Snippets.G_a_guide;", code);
        Assert.Contains("#line 5 \"a-guide.md\"\nstatic Presentation deck = null!;", code);
        Assert.Contains("private static async Task Block1()", code);
        Assert.Contains("#line 9 \"a-guide.md\"\n\nusing var file", code);
        Assert.Contains("#line 22 \"a-guide.md\"\ninternal sealed class Helper", code);
        Assert.DoesNotContain("catch (Exception)", code);
        Assert.DoesNotContain("not code", code);
    }

    [TestMethod]
    public void Generate_OnlyFragments_GivesNothing()
    {
        Assert.IsNull(SnippetExtractor.Generate("a.md", "a.md", "<!-- snippet: fragment -->\n```csharp\nx\n```\n"));
    }

    [TestMethod]
    public void Blocks_UnendedBlockOrComment_Throws()
    {
        Assert.ThrowsExactly<InvalidDataException>(() => SnippetExtractor.Blocks("```csharp\nx\n"));
        Assert.ThrowsExactly<InvalidDataException>(() => SnippetExtractor.Context("<!-- snippet-context\nx\n"));
    }

    [TestMethod]
    public void Write_PlantedLinkToNoFile_IsAFindingAndTheProjectIsWritten()
    {
        using TempRepository repository = new TempRepository()
            .Write("src/PowerSharp.Thing/PowerSharp.Thing.csproj", "<Project />")
            .Write("docs/guides/a.md", "[there](b.md) [web](https://example.com) [gone](missing.md)\n```csharp\nint x = 1;\n```\n")
            .Write("docs/guides/b.md", "text\n");
        string folder = Path.Combine(repository.Root, "out");

        (int guides, int blocks, int fragments, IReadOnlyList<string> findings) = SnippetExtractor.Write(repository.Root, folder);

        Assert.AreEqual((1, 1, 0), (guides, blocks, fragments));
        Assert.HasCount(1, findings);
        Assert.Contains("missing.md", findings[0]);
        Assert.IsTrue(File.Exists(Path.Combine(folder, "G_a.cs")));
        Assert.Contains("PowerSharp.Thing.csproj", File.ReadAllText(Path.Combine(folder, "Snippets.csproj")));
    }

    [TestMethod]
    public void Write_Readmes_AreNamedByTheirFolderAndCheckedLikeGuides()
    {
        using TempRepository repository = new TempRepository()
            .Write("docs/guides/a.md", "text\n")
            .Write("src/PowerSharp.One/README.md", "```csharp\nint x = 1;\n```\n")
            .Write("src/PowerSharp.Two/README.md", "[gone](missing.md)\n```csharp\nint y = 2;\n```\n<!-- snippet: fragment -->\n```csharp\nz\n```\n");
        string folder = Path.Combine(repository.Root, "out");

        (int pages, int blocks, int fragments, IReadOnlyList<string> findings) = SnippetExtractor.Write(repository.Root, folder);

        Assert.AreEqual((2, 2, 1), (pages, blocks, fragments));
        Assert.HasCount(1, findings);
        Assert.Contains("src/PowerSharp.Two/README.md", findings[0]);
        Assert.Contains("namespace Snippets.R_PowerSharp_One;", File.ReadAllText(Path.Combine(folder, "R_PowerSharp_One.cs")));
        Assert.Contains("int y = 2;", File.ReadAllText(Path.Combine(folder, "R_PowerSharp_Two.cs")));
    }

    [TestMethod]
    public void Write_Repository_HasNoFindings()
    {
        using TempRepository output = new();

        (int guides, int blocks, _, IReadOnlyList<string> findings) = SnippetExtractor.Write(Repository.Root, output.Root);

        Assert.IsEmpty(findings, string.Join('\n', findings));
        Assert.IsGreaterThan(20, guides);
        Assert.IsGreaterThan(guides, blocks);
    }
}
