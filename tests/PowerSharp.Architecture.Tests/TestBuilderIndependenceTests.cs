// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;
using PowerSharp.Architecture.Tests.Layering;
using PowerSharp.Architecture.Tests.Security;
using PowerSharp.Testing;

namespace PowerSharp.Architecture.Tests;

/// <summary>
/// The test package builders do not use the code that they test (FR-TST-324, T36.21.05): no source file of
/// <c>tests/PowerSharp.TestUtilities/Builders</c> names the namespaces of <c>PowerSharp</c>, <c>PowerSharp.Packaging</c> or
/// <c>PowerSharp.Rendering</c>, and the project of the builders does not reference the assemblies <c>PowerSharp</c> and
/// <c>PowerSharp.Rendering</c>. The project does reference <c>PowerSharp.Packaging</c> for the schema harness, so the sources decide for that one.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TST-324")]
public sealed class TestBuilderIndependenceTests
{
    // Every "PowerSharp.X" but the test namespace PowerSharp.Testing, the root namespace itself, and the partial names that resolve from
    // inside namespace PowerSharp.
    private static readonly Regex s_productName = new(
        @"\bPowerSharp\b(?!\s*\.\s*Testing\b)|(?<![\w.])(Packaging|Rendering)\s*\.",
        RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(5));

    private static readonly Regex s_namespaceDeclaration = new(
        @"^\s*namespace\s+[\w.]+\s*[;{]?",
        RegexOptions.CultureInvariant | RegexOptions.Multiline,
        TimeSpan.FromSeconds(5));

    private static List<string> CheckSource(string path, string source)
    {
        string code = s_namespaceDeclaration.Replace(CodeMasker.Mask(source), string.Empty);
        return [.. s_productName.Matches(code).Select(match => $"{path} names '{match.Value}'; the test package builders use no code of the product (FR-TST-324).")];
    }

    private static List<string> CheckProject(string path, string xml)
    {
        ProjectFile project = RepositoryReader.ParseProject(path, xml);
        return
        [
            .. project.ProjectReferences
                .Where(static name => name is "PowerSharp" or "PowerSharp.Rendering")
                .Select(name => $"{path} references {name}; the test package builders use no code of the product (FR-TST-324)."),
        ];
    }

    [TestMethod]
    public void Sources_OfTheBuilders_NameNoProductNamespace()
    {
        string folder = Path.Combine(RepositoryReader.Root, "tests", "PowerSharp.TestUtilities", "Builders");
        string[] files = [.. Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories).Order(StringComparer.Ordinal)];

        Assert.IsGreaterThan(5, files.Length);
        List<string> violations = [.. files.SelectMany(file => CheckSource(Path.GetRelativePath(RepositoryReader.Root, file).Replace('\\', '/'), File.ReadAllText(file)))];

        Assert.IsEmpty(violations, Environment.NewLine + string.Join(Environment.NewLine, violations));
    }

    [TestMethod]
    public void Project_OfTheBuilders_ReferencesNeitherTheDocumentModelNorRendering()
    {
        const string Project = "tests/PowerSharp.TestUtilities/PowerSharp.TestUtilities.csproj";

        List<string> violations = CheckProject(Project, File.ReadAllText(Path.Combine(RepositoryReader.Root, Project)));

        Assert.IsEmpty(violations, Environment.NewLine + string.Join(Environment.NewLine, violations));
    }

    [TestMethod]
    [DataRow("using PowerSharp;")]
    [DataRow("using PowerSharp.Packaging;")]
    [DataRow("var deck = new PowerSharp.Presentation();")]
    [DataRow("var part = Packaging.OpcPackage.Open(stream);")]
    [DataRow("using Scene = PowerSharp.Rendering.Scene;")]
    public void CheckSource_BuilderThatUsesTheProduct_Fails(string line)
    {
        Assert.IsNotEmpty(CheckSource("fixture.cs", "namespace PowerSharp.Testing.Builders;\n" + line));
    }

    [TestMethod]
    public void CheckSource_NamesInCommentsStringsAndTheTestNamespace_Pass()
    {
        const string Source = "using PowerSharp.Testing;\nnamespace PowerSharp.Testing.Builders;\n// PowerSharp.Packaging\nvar text = \"PowerSharp.Rendering\";";

        Assert.IsEmpty(CheckSource("fixture.cs", Source));
    }

    [TestMethod]
    public void CheckProject_ReferenceToRendering_Fails()
    {
        const string Xml = "<Project><ItemGroup><ProjectReference Include=\"..\\..\\src\\PowerSharp.Rendering\\PowerSharp.Rendering.csproj\" /></ItemGroup></Project>";

        Assert.HasCount(1, CheckProject("fixture.csproj", Xml));
    }
}
