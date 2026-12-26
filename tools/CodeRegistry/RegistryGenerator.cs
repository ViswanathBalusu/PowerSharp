// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace PowerSharp.CodeRegistry;

/// <summary>What the generated files depend on besides the registry.</summary>
/// <param name="Version">The PowerSharp version written to <c>codes.json</c> (from <c>eng/Version.props</c>).</param>
/// <param name="RepositoryUrl">The repository URL that <c>helpUrl</c> values start with, without a trailing slash.</param>
/// <param name="Assemblies">The assemblies that get a <c>DiagnosticDescriptors</c> class: those that exist under <c>src/</c> and can see PowerSharp.Primitives.</param>
/// <param name="ChapterFiles">The file name of each spec chapter in <c>docs/spec</c>, by chapter number, for the links of the human catalog.</param>
internal sealed record GeneratorSettings(string Version, string RepositoryUrl, IReadOnlyList<string> Assemblies, IReadOnlyDictionary<int, string> ChapterFiles);

/// <summary>A file the tool owns: a path relative to the repository root with '/' separators, and its exact text.</summary>
internal sealed record GeneratedFile(string Path, string Content);

/// <summary>
/// Builds every file of the registry tool from the registry (FR-DIA-083 to FR-DIA-085): the registry in canonical form, one
/// <c>DiagnosticDescriptors</c> class per assembly, the human catalog and the agent catalog. The output depends on nothing but
/// the registry and the settings, so that a second run changes nothing.
/// </summary>
internal static class RegistryGenerator
{
    public const string RegistryPath = "eng/diagnostics/registry.json";
    public const string HumanCatalogPath = "docs/reference/codes.md";
    public const string AgentCatalogPath = "src/PowerSharp/Agent/Catalog/codes.json";
    public const string PrimitivesAssembly = "PowerSharp.Primitives";
    public const string DescriptorsFileName = "DiagnosticDescriptors.g.cs";
    public const int AgentCatalogSchemaVersion = 1;

    private const string GeneratedBy = "tools/CodeRegistry/CodeRegistry.cs";

    private static readonly string[] s_reservedMemberNames = ["Equals", "ReferenceEquals", "GetHashCode", "GetType", "ToString", "MemberwiseClone", "Finalize"];

    /// <summary>Gets the path of the descriptor file of an assembly.</summary>
    /// <param name="assembly">The assembly name.</param>
    /// <returns>The path relative to the repository root.</returns>
    public static string DescriptorsPath(string assembly)
    {
        return "src/" + assembly + "/Diagnostics/" + DescriptorsFileName;
    }

    /// <summary>Generates every file.</summary>
    /// <param name="registry">The registry.</param>
    /// <param name="settings">The settings.</param>
    /// <returns>The files, in a fixed order.</returns>
    /// <exception cref="RegistryException">A code lies in a block that the block table lacks, or a name cannot be a member name.</exception>
    public static IReadOnlyList<GeneratedFile> Generate(RegistryFile registry, GeneratorSettings settings)
    {
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(settings);
        var blocks = registry.Blocks.ToDictionary(b => b.Key, StringComparer.Ordinal);
        foreach (RegistryCode code in registry.Codes)
        {
            if (!blocks.ContainsKey(code.Block))
            {
                throw new RegistryException("The code " + code.Code + " lies in block " + code.Block + ", which the block table does not list.");
            }

            if (code.IsDiagnostic && Array.IndexOf(s_reservedMemberNames, code.Name) >= 0)
            {
                throw new RegistryException("The name " + code.Name + " of " + code.Code + " cannot be a member of the generated class.");
            }
        }

        var files = new List<GeneratedFile> { new(RegistryPath, registry.ToCanonicalJson()) };
        foreach (string assembly in settings.Assemblies.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            RegistryCode[] codes =
            [
                .. registry.Codes.Where(c => c.IsDiagnostic && blocks[c.Block].Assemblies.Contains(assembly, StringComparer.Ordinal)),
            ];
            if (codes.Length > 0)
            {
                files.Add(new GeneratedFile(DescriptorsPath(assembly), Descriptors(assembly, codes)));
            }
        }

        files.Add(new GeneratedFile(HumanCatalogPath, HumanCatalog(registry, settings)));
        files.Add(new GeneratedFile(AgentCatalogPath, AgentCatalog(registry, settings)));
        return files;
    }

    /// <summary>Gets the assemblies of the block table that no descriptor class is generated for, with the reason.</summary>
    /// <param name="registry">The registry.</param>
    /// <param name="settings">The settings.</param>
    /// <returns>One line per assembly that the table names, has diagnostics, and is not generated.</returns>
    public static IReadOnlyList<string> SkippedAssemblies(RegistryFile registry, GeneratorSettings settings)
    {
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(settings);
        var diagnosticBlocks = registry.Codes.Where(c => c.IsDiagnostic).Select(c => c.Block).ToHashSet(StringComparer.Ordinal);
        return
        [
            .. registry.Blocks
                .Where(b => diagnosticBlocks.Contains(b.Key))
                .SelectMany(b => b.Assemblies)
                .Distinct(StringComparer.Ordinal)
                .Where(a => !settings.Assemblies.Contains(a, StringComparer.Ordinal))
                .Order(StringComparer.Ordinal),
        ];
    }

    private static string Descriptors(string assembly, RegistryCode[] codes)
    {
        string ns = assembly + ".Diagnostics";
        var builder = new StringBuilder();
        builder.Append("// <auto-generated/>\n");
        builder.Append("// Copyright (c) PowerSharp contributors. Licensed under the MIT license.\n");
        builder.Append("// Generated by ").Append(GeneratedBy).Append(" from eng/diagnostics/registry.json (spec 05 section 3.2, FR-DIA-083). Do not edit: run\n");
        builder.Append("// `dotnet run tools/CodeRegistry/CodeRegistry.cs -- generate`.\n");
        builder.Append("#nullable enable\n\n");
        builder.Append("using System;\n");
        builder.Append("using System.Threading;\n");
        if (!string.Equals(ns, "PowerSharp.Primitives.Diagnostics", StringComparison.Ordinal))
        {
            builder.Append("using PowerSharp.Primitives.Diagnostics;\n");
        }

        builder.Append("\nnamespace ").Append(ns).Append(";\n\n");
        builder.Append("/// <summary>The descriptors of the diagnostics that ").Append(assembly).Append(" can raise: one per <c>PS</c> code of the blocks that the registry assigns to this assembly.</summary>\n");
        builder.Append("internal static partial class DiagnosticDescriptors\n{\n");
        bool first = true;
        foreach (RegistryCode code in codes)
        {
            if (!first)
            {
                builder.Append('\n');
            }

            first = false;
            builder.Append("    /// <summary>").Append(code.Code).Append(' ').Append(code.Severity).Append(": ").Append(XmlText(code.Message)).Append("</summary>\n");
            if (string.Equals(code.Status, "retired", StringComparison.Ordinal))
            {
                builder.Append("    [Obsolete(").Append(CSharpString("Retired in " + (code.RetiredIn ?? "an earlier version") + "; the code is never reused.")).Append(")]\n");
            }

            builder.Append("    public static DiagnosticDescriptor ").Append(code.Name).Append(" => field ?? Publish(ref field, new DiagnosticDescriptor(\n");
            builder.Append("        DiagnosticCode.Parse(").Append(CSharpString(code.Code)).Append("),\n");
            builder.Append("        ").Append(CSharpString(code.Name)).Append(",\n");
            builder.Append("        DiagnosticSeverity.").Append(Pascal(code.Severity ?? throw new RegistryException(code.Code + " has no severity."))).Append(",\n");
            builder.Append("        DiagnosticCategory.").Append(code.Category ?? throw new RegistryException(code.Code + " has no category.")).Append(",\n");
            builder.Append("        CompositeFormatTemplate.Parse(").Append(CSharpString(code.Message)).Append("),\n");
            builder.Append("        ").Append(CSharpString(code.Anchor)).Append("));\n");
        }

        // A descriptor is made at its first use (NFR-NFR-134): a program raises few of them, and all together took longer than a type initializer may.
        builder.Append("\n    // The first of several threads wins, so that a descriptor stays one object.\n");
        builder.Append("    private static DiagnosticDescriptor Publish(ref DiagnosticDescriptor? location, DiagnosticDescriptor created)\n    {\n");
        builder.Append("        return Interlocked.CompareExchange(ref location, created, null) ?? created;\n    }\n");
        builder.Append("}\n");
        return builder.ToString();
    }

    private static string HumanCatalog(RegistryFile registry, GeneratorSettings settings)
    {
        IGrouping<int, RegistryCode>[] chapters = [.. registry.Codes.GroupBy(c => c.Chapter).OrderBy(g => g.Key)];
        var builder = new StringBuilder();
        builder.Append("<!-- Generated by ").Append(GeneratedBy).Append(" from eng/diagnostics/registry.json (FR-DIA-084). Do not edit: run `dotnet run tools/CodeRegistry/CodeRegistry.cs -- generate`. -->\n\n");
        builder.Append("# Diagnostic code catalog\n\n");
        builder.Append("Every diagnostic (`PS`), operation error (`PSA`) and lint rule (`PSL`) of PowerSharp, from the code registry. ");
        builder.Append("The section of a code is the anchor in lower case, for example `#ps0411`; `DiagnosticDescriptor.HelpAnchor` holds it. ");
        builder.Append("Codes are never reused or removed: a code that is no longer raised stays here as retired.\n\n");
        builder.Append(Count(registry.Codes.Count)).Append(" codes in ").Append(Count(chapters.Length)).Append(" chapters.\n\n");
        builder.Append("| Chapter | Codes | Spec |\n|---|---|---|\n");
        foreach (IGrouping<int, RegistryCode> chapter in chapters)
        {
            builder.Append("| [").Append(ChapterTitle(chapter.Key)).Append("](#").Append(ChapterAnchor(chapter.Key)).Append(") | ").Append(Count(chapter.Count())).Append(" | ");
            builder.Append(SpecLink(chapter.Key, settings)).Append(" |\n");
        }

        foreach (IGrouping<int, RegistryCode> chapter in chapters)
        {
            builder.Append("\n<a id=\"").Append(ChapterAnchor(chapter.Key)).Append("\"></a>\n\n");
            builder.Append("## ").Append(ChapterTitle(chapter.Key)).Append("\n\n");
            builder.Append(SpecLink(chapter.Key, settings)).Append('\n');
            foreach (RegistryCode code in chapter)
            {
                AppendEntry(builder, code);
            }
        }

        return builder.ToString();
    }

    private static void AppendEntry(StringBuilder builder, RegistryCode code)
    {
        builder.Append("\n<a id=\"").Append(code.Anchor).Append("\"></a>\n\n");
        builder.Append("### ").Append(code.Code).Append(' ').Append(code.Name);
        if (string.Equals(code.Status, "retired", StringComparison.Ordinal))
        {
            builder.Append(" (retired)");
        }

        builder.Append("\n\n");
        builder.Append(KindTitle(code.Kind));
        if (code.Severity is not null)
        {
            builder.Append(", severity ").Append(code.Severity);
        }

        if (code.Category is not null)
        {
            builder.Append(", category ").Append(code.Category);
        }

        builder.Append(", since ").Append(code.Since);
        if (code.RetiredIn is not null)
        {
            builder.Append(", retired in ").Append(code.RetiredIn);
        }

        builder.Append("\n\n");
        builder.Append("Message: ").Append(CodeSpan(code.Message)).Append("\n\n");
        TemplateSyntax.TryGetPlaceholders(code.Message, out IReadOnlyList<string> arguments, out _);
        if (arguments.Count > 0)
        {
            builder.Append("Arguments: ").Append(string.Join(", ", arguments.Select(CodeSpan))).Append("\n\n");
        }

        string remediation = code.Remediation.Trim();
        builder.Append("Remediation: ").Append(remediation.Length == 0 ? "_not written yet_" : remediation).Append('\n');
        if (code.Requirements.Count > 0)
        {
            builder.Append("\nRequirements: ").Append(string.Join(", ", code.Requirements)).Append('\n');
        }
    }

    private static string AgentCatalog(RegistryFile registry, GeneratorSettings settings)
    {
        var codes = new List<object?>();
        foreach (RegistryCode code in registry.Codes)
        {
            codes.Add(new OrderedObject()
                .Add("code", code.Code)
                .Add("name", code.Name)
                .Add("kind", code.Kind)
                .Add("chapter", code.Chapter)
                .Add("severity", code.Severity)
                .Add("category", code.Category)
                .Add("message", code.Message)
                .Add("remediation", code.Remediation)
                .Add("status", code.Status)
                .Add("helpUrl", settings.RepositoryUrl.TrimEnd('/') + "/blob/main/" + HumanCatalogPath + "#" + code.Anchor));
        }

        return JsonText.Write(new OrderedObject()
            .Add("schemaVersion", AgentCatalogSchemaVersion)
            .Add("powerSharpVersion", settings.Version)
            .Add("codes", codes));
    }

    private static string ChapterTitle(int chapter)
    {
        return "Chapter " + chapter.ToString("00", CultureInfo.InvariantCulture);
    }

    private static string ChapterAnchor(int chapter)
    {
        return "chapter-" + chapter.ToString("00", CultureInfo.InvariantCulture);
    }

    private static string SpecLink(int chapter, GeneratorSettings settings)
    {
        return settings.ChapterFiles.TryGetValue(chapter, out string? file)
            ? "[spec " + chapter.ToString("00", CultureInfo.InvariantCulture) + "](../spec/" + file + ")"
            : "spec " + chapter.ToString("00", CultureInfo.InvariantCulture);
    }

    private static string Count(int count)
    {
        return count.ToString(CultureInfo.InvariantCulture);
    }

    private static string KindTitle(string kind)
    {
        return kind switch
        {
            RegistryFile.KindDiagnostic => "Diagnostic",
            RegistryFile.KindOperationError => "Operation error",
            RegistryFile.KindLintRule => "Lint rule",
            _ => kind,
        };
    }

    private static string Pascal(string text)
    {
        return text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text.Substring(1);
    }

    /// <summary>A Markdown code span around text that may itself contain backticks.</summary>
    private static string CodeSpan(string text)
    {
        int longest = 0;
        int run = 0;
        foreach (char c in text)
        {
            run = c == '`' ? run + 1 : 0;
            longest = Math.Max(longest, run);
        }

        string fence = new('`', longest + 1);
        bool pad = text.StartsWith('`') || text.EndsWith('`');
        return fence + (pad ? " " : string.Empty) + text + (pad ? " " : string.Empty) + fence;
    }

    /// <summary>A C# string literal in ASCII: everything outside the printable ASCII range is a \u escape.</summary>
    private static string CSharpString(string text)
    {
        var builder = new StringBuilder(text.Length + 2);
        builder.Append('"');
        foreach (char c in text)
        {
            switch (c)
            {
                case '"':
                    builder.Append("\\\"");
                    break;
                case '\\':
                    builder.Append("\\\\");
                    break;
                case '\n':
                    builder.Append("\\n");
                    break;
                case '\r':
                    builder.Append("\\r");
                    break;
                case '\t':
                    builder.Append("\\t");
                    break;
                default:
                    if (c < ' ' || c > '~')
                    {
                        builder.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                    }
                    else
                    {
                        builder.Append(c);
                    }

                    break;
            }
        }

        return builder.Append('"').ToString();
    }

    /// <summary>Text for an XML documentation comment, on one line, in ASCII: markup characters are escaped and other characters are numeric references.</summary>
    private static string XmlText(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (Rune rune in text.EnumerateRunes())
        {
            switch (rune.Value)
            {
                case '&':
                    builder.Append("&amp;");
                    break;
                case '<':
                    builder.Append("&lt;");
                    break;
                case '>':
                    builder.Append("&gt;");
                    break;
                default:
                    if (rune.Value < ' ')
                    {
                        builder.Append(' ');
                    }
                    else if (rune.Value > '~')
                    {
                        builder.Append("&#x").Append(rune.Value.ToString("X", CultureInfo.InvariantCulture)).Append(';');
                    }
                    else
                    {
                        builder.Append((char)rune.Value);
                    }

                    break;
            }
        }

        return builder.ToString();
    }
}
