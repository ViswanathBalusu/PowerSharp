// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace PowerSharp.DocChecks;

/// <summary>One C# code block of a guide or of a package readme.</summary>
/// <param name="Line">The line of the guide where the code begins, counted from 1.</param>
/// <param name="Code">The code, with <c>\n</c> line endings.</param>
/// <param name="IsFragment">The block has the opt-out marker and is not compiled.</param>
internal sealed record Snippet(int Line, string Code, bool IsFragment);

/// <summary>
/// The C# blocks of <c>docs/guides</c> and of <c>src/*/README.md</c>, the pages of the packages on nuget.org (T35.16.03, NFR-NFR-262): they are written into a
/// project that CI compiles. Each page becomes one class. A block is the body of a method of that class, or members of the class when its first line declares
/// one. Two HTML comments of a page control this and are not shown, neither on GitHub nor on nuget.org:
/// <list type="bullet">
/// <item><c>&lt;!-- snippet: fragment --&gt;</c> on the line before a block leaves it out, for code that only illustrates.</item>
/// <item><c>&lt;!-- snippet-context</c> ... <c>--&gt;</c> holds the <c>using</c> directives and the members (the variables that the blocks assume) of the guide.</item>
/// </list>
/// </summary>
internal static partial class SnippetExtractor
{
    public const string GuidesFolder = "docs/guides";
    public const string PackagesFolder = "src";
    private const string ReadmeName = "README.md";

    private const string FragmentMarker = "<!-- snippet: fragment -->";
    private const string ContextMarker = "<!-- snippet-context";

    private static readonly string[] s_commonUsings =
    [
        "System", "System.Collections.Generic", "System.IO", "System.Linq", "System.Threading", "System.Threading.Tasks",
    ];

    /// <summary>Gets the C# blocks of a guide.</summary>
    /// <exception cref="InvalidDataException">A block or a comment does not end.</exception>
    public static IReadOnlyList<Snippet> Blocks(string markdown)
    {
        string[] lines = markdown.ReplaceLineEndings("\n").Split('\n');
        List<Snippet> blocks = [];
        for (int i = 0; i < lines.Length; i++)
        {
            if (lines[i].TrimStart() != "```csharp")
            {
                continue;
            }

            int indent = lines[i].Length - lines[i].TrimStart().Length;
            int start = i + 1;
            int end = Array.FindIndex(lines, start, static line => line.TrimStart() == "```");
            if (end < 0)
            {
                throw new InvalidDataException($"The code block of line {i + 1} does not end.");
            }

            int before = i - 1;
            while (before >= 0 && lines[before].Trim().Length == 0)
            {
                before--;
            }

            string code = string.Join('\n', lines[start..end].Select(line => line.Length >= indent ? line[indent..] : line.TrimStart()));
            blocks.Add(new Snippet(start + 1, code, before >= 0 && lines[before].Trim() == FragmentMarker));
            i = end;
        }

        return blocks;
    }

    /// <summary>Gets the lines of the <c>snippet-context</c> comments of a guide, each with its line number.</summary>
    /// <exception cref="InvalidDataException">A comment does not end.</exception>
    public static IReadOnlyList<(int Line, string Text)> Context(string markdown)
    {
        string[] lines = markdown.ReplaceLineEndings("\n").Split('\n');
        List<(int Line, string Text)> context = [];
        for (int i = 0; i < lines.Length; i++)
        {
            if (lines[i].Trim() != ContextMarker)
            {
                continue;
            }

            for (i++; i < lines.Length && lines[i].Trim() != "-->"; i++)
            {
                context.Add((i + 1, lines[i]));
            }

            if (i == lines.Length)
            {
                throw new InvalidDataException("A snippet-context comment does not end.");
            }
        }

        return context;
    }

    /// <summary>Gets the C# file of one guide; compile errors name the guide and its line.</summary>
    /// <param name="guide">The path of the guide from the root of the repository, with <c>/</c>.</param>
    /// <param name="path">The path that compile errors name.</param>
    /// <param name="markdown">The text of the guide.</param>
    /// <returns>The file, or <see langword="null"/> when the guide has nothing to compile.</returns>
    public static string? Generate(string guide, string path, string markdown)
    {
        Snippet[] blocks = [.. Blocks(markdown).Where(static block => !block.IsFragment)];
        if (blocks.Length == 0)
        {
            return null;
        }

        SortedSet<string> usings = new(s_commonUsings.Select(static name => "using " + name + ";"), StringComparer.Ordinal);
        StringBuilder members = new();
        foreach ((int line, string text) in Context(markdown))
        {
            if (UsingDirective().IsMatch(text))
            {
                _ = usings.Add(text.Trim());
            }
            else if (text.Trim().Length > 0)
            {
                _ = members.Append(CultureInfo.InvariantCulture, $"#line {line} \"{path}\"\n{text}\n");
            }
        }

        for (int i = 0; i < blocks.Length; i++)
        {
            string[] lines = blocks[i].Code.Split('\n');
            for (int j = 0; j < lines.Length; j++)
            {
                if (UsingDirective().IsMatch(lines[j]))
                {
                    _ = usings.Add(lines[j].Trim());
                    lines[j] = string.Empty;
                }
            }

            string? first = lines.FirstOrDefault(static line => line.Trim().Length > 0 && !line.TrimStart().StartsWith("//", StringComparison.Ordinal));
            bool isMember = first is not null && MemberDeclaration().IsMatch(first);
            string code = string.Join('\n', lines);
            _ = members.Append(isMember
                ? string.Create(CultureInfo.InvariantCulture, $"#line {blocks[i].Line} \"{path}\"\n{code}\n#line default\n")
                : string.Create(CultureInfo.InvariantCulture, $"#line default\nprivate static async Task Block{i + 1}()\n{{\nawait Task.CompletedTask;\n#line {blocks[i].Line} \"{path}\"\n{code}\n#line default\n}}\n"));
        }

        return "// Generated from " + guide + " by powersharp-doc-checks snippets.\n"
            + string.Join('\n', usings) + "\n\nnamespace Snippets." + Identifier(guide) + ";\n\ninternal static class Guide\n{\n" + members + "#line default\n}\n";
    }

    /// <summary>Writes the project of all guides and readmes into a folder and returns the findings: a page that cannot be read, or a link that leads to no file.</summary>
    public static (int Guides, int Blocks, int Fragments, IReadOnlyList<string> Findings) Write(string root, string folder)
    {
        List<string> findings = [];
        int guides = 0;
        int blocks = 0;
        int fragments = 0;
        if (Directory.Exists(folder))
        {
            foreach (string old in Directory.EnumerateFiles(folder, "*.cs"))
            {
                File.Delete(old);
            }
        }

        Directory.CreateDirectory(folder);
        foreach (string file in Pages(root))
        {
            string guide = Path.GetRelativePath(root, file).Replace('\\', '/');
            string pageFolder = Path.GetDirectoryName(file)!;
            string markdown = File.ReadAllText(file);
            foreach (Match link in Link().Matches(markdown))
            {
                string target = link.Groups[1].Value;
                if (!target.Contains(':', StringComparison.Ordinal) && !Path.Exists(Path.GetFullPath(Path.Combine(pageFolder, target))))
                {
                    findings.Add($"{guide}: the link '{target}' leads to no file.");
                }
            }

            try
            {
                string? code = Generate(guide, Path.GetFullPath(file), markdown);
                IReadOnlyList<Snippet> all = Blocks(markdown);
                fragments += all.Count(static block => block.IsFragment);
                if (code is null)
                {
                    continue;
                }

                guides++;
                blocks += all.Count(static block => !block.IsFragment);
                File.WriteAllText(Path.Combine(folder, Identifier(guide) + ".cs"), code, new UTF8Encoding(false));
            }
            catch (InvalidDataException exception)
            {
                findings.Add($"{guide}: {exception.Message}");
            }
        }

        File.WriteAllText(Path.Combine(folder, "Snippets.csproj"), Project(root, folder), new UTF8Encoding(false));
        return (guides, blocks, fragments, findings);
    }

    // The guides, then the readme of every project of src/.
    private static IEnumerable<string> Pages(string root)
    {
        IEnumerable<string> guides = Directory.EnumerateFiles(Path.Combine(root, GuidesFolder), "*.md").Order(StringComparer.Ordinal);
        IEnumerable<string> readmes = Directory.EnumerateDirectories(Path.Combine(root, PackagesFolder))
            .Select(static directory => Path.Combine(directory, ReadmeName))
            .Where(File.Exists)
            .Order(StringComparer.Ordinal);
        return guides.Concat(readmes);
    }

    // Every library of src/, so that a guide can use any of them. The project is compiled only: no analyzers, no lock file.
    private static string Project(string root, string folder)
    {
        StringBuilder references = new();
        foreach (string project in Directory.EnumerateDirectories(Path.Combine(root, "src")).Order(StringComparer.Ordinal)
            .Select(static directory => Path.Combine(directory, Path.GetFileName(directory) + ".csproj"))
            .Where(static project => File.Exists(project) && !File.ReadAllText(project).Contains("netstandard", StringComparison.Ordinal)
                && !project.EndsWith(".Migration.Analyzers.csproj", StringComparison.Ordinal) && !project.EndsWith(".Generators.csproj", StringComparison.Ordinal)))
        {
            _ = references.Append(CultureInfo.InvariantCulture, $"    <ProjectReference Include=\"{Path.GetRelativePath(folder, project)}\" />\n");
        }

        return "<Project Sdk=\"Microsoft.NET.Sdk\">\n"
            + "  <PropertyGroup>\n"
            + "    <TreatWarningsAsErrors>false</TreatWarningsAsErrors>\n"
            + "    <EnforceCodeStyleInBuild>false</EnforceCodeStyleInBuild>\n"
            + "    <RunAnalyzers>false</RunAnalyzers>\n"
            + "    <RestorePackagesWithLockFile>false</RestorePackagesWithLockFile>\n"
            + "    <RestoreLockedMode>false</RestoreLockedMode>\n"
            + "  </PropertyGroup>\n"
            + "  <ItemGroup>\n"
            + "    <FrameworkReference Include=\"Microsoft.AspNetCore.App\" />\n"
            + references
            + "  </ItemGroup>\n"
            + "</Project>\n";
    }

    // A guide is named by its file. The readmes all have the same file name, so a readme is named by its folder.
    private static string Identifier(string guide)
    {
        bool isReadme = guide.StartsWith(PackagesFolder + "/", StringComparison.Ordinal);
        string name = isReadme ? Path.GetFileName(Path.GetDirectoryName(guide)!) : Path.GetFileNameWithoutExtension(guide);
        return (isReadme ? "R_" : "G_") + string.Concat(name.Select(static character => char.IsAsciiLetterOrDigit(character) ? character : '_'));
    }

    // A directive, not a using statement or declaration.
    [GeneratedRegex(@"^\s*using\s+(static\s+)?[\w.]+(\s*=\s*[\w.<>, ]+)?\s*;\s*$", RegexOptions.None, 1000)]
    private static partial Regex UsingDirective();

    [GeneratedRegex(@"^\s*(\[|(internal|public|private|protected|file)\s)", RegexOptions.None, 1000)]
    private static partial Regex MemberDeclaration();

    [GeneratedRegex(@"\]\(([^)#\s]+)[^)]*\)", RegexOptions.None, 1000)]
    private static partial Regex Link();
}
