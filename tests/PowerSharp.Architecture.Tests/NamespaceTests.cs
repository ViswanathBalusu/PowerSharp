// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;
using PowerSharp.Architecture.Tests.Layering;
using PowerSharp.Architecture.Tests.Security;
using PowerSharp.Testing;

namespace PowerSharp.Architecture.Tests;

/// <summary>
/// Rule NS5 of <c>docs/api/namespaces.md</c> (T38.03.09, FR-AIX-030): no namespace of the document core (assembly <c>PowerSharp</c>) starts, below
/// <c>PowerSharp</c>, with a first segment that another assembly owns. The first version of the agent interface sat in <c>PowerSharp.Agent.*</c>,
/// which belongs to the Agents assemblies; it now lives in <c>PowerSharp.AgentInterface.*</c>. The check reads the defined types of the compiled
/// core assembly, nested types and compiler-generated types included, so a violation cannot hide behind visibility. The check is a pure function
/// that the tests below also run on synthetic input, and one test compares the list below with the rule in the document, so the list cannot drift.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-030")]
public sealed class NamespaceTests
{
    private const string CoreAssembly = "PowerSharp";

    private const string RootNamespace = "PowerSharp";

    /// <summary>
    /// The reserved first segments of rule NS5 in <c>docs/api/namespaces.md</c> section 1, in the order of the rule. Each is owned by another assembly
    /// (<c>PowerSharp.Primitives</c>, <c>PowerSharp.Rendering</c>, <c>PowerSharp.Agents</c>, ...), so the document core must not declare a namespace
    /// below it. <see cref="ReservedSegments_Rule_MatchTheDocument"/> fails when the document and this list differ.
    /// </summary>
    private static readonly string[] s_reservedFirstSegments =
    [
        "Primitives",
        "Graphics",
        "Packaging",
        "Text",
        "Imaging",
        "Rendering",
        "Export",
        "Import",
        "Provenance",
        "Ai",
        "Conversion",
        "Mcp",
        "Cli",
        "Agents",
        "Agent",
        "AgentServer",
        "Generators",
        "Migration",
        "Compat",
        "Extensions",
        "Testing",
    ];

    private static readonly Regex s_backtickSegment = new("`([A-Za-z]+)`", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(5));

    /// <summary>The namespace of a type full name as the metadata reader formats it (<c>Namespace.Outer+Inner</c>); empty for a type in the global namespace.</summary>
    private static string NamespaceOf(string fullName)
    {
        int plus = fullName.IndexOf('+', StringComparison.Ordinal);
        string outer = plus < 0 ? fullName : fullName[..plus];
        int dot = outer.LastIndexOf('.');
        return dot < 0 ? string.Empty : outer[..dot];
    }

    /// <summary>The violations of NS5 among the given type full names, one message per namespace that uses a reserved first segment.</summary>
    private static List<string> CheckTypes(IEnumerable<string> typeFullNames)
    {
        HashSet<string> reserved = [.. s_reservedFirstSegments];
        SortedSet<string> reported = new(StringComparer.Ordinal);
        List<string> violations = [];
        foreach (string fullName in typeFullNames)
        {
            string ns = NamespaceOf(fullName);
            string[] segments = ns.Split('.');
            if (segments.Length < 2 || segments[0] != RootNamespace || !reserved.Contains(segments[1]))
            {
                continue;
            }

            if (reported.Add(ns))
            {
                violations.Add($"Namespace {ns} (for example type {fullName}) starts with the segment '{segments[1]}', which rule NS5 of docs/api/namespaces.md reserves for another assembly; use the namespace the table assigns.");
            }
        }

        return violations;
    }

    [TestMethod]
    public void CoreAssembly_Types_UseNoReservedFirstSegment()
    {
        CompiledAssembly assembly = RepositoryReader.ReadCompiledAssemblies().Single(static candidate => candidate.Name == CoreAssembly);
        var core = MetadataFacts.ReadFile(assembly.Path);

        Assert.IsNotEmpty(core.DefinedTypes, "The compiled PowerSharp assembly defines no type; see layering-assemblies.txt.");
        Assert.IsTrue(
            core.DefinedTypes.Any(static type => type.FullName == "PowerSharp.AgentInterface.ElementRef"),
            "The compiled core assembly does not define PowerSharp.AgentInterface.ElementRef, so the scan may not be looking at the right assembly.");

        List<string> violations = CheckTypes(core.DefinedTypes.Select(static type => type.FullName));

        Assert.IsEmpty(violations, Environment.NewLine + string.Join(Environment.NewLine, violations));
    }

    [TestMethod]
    public void ReservedSegments_Rule_MatchTheDocument()
    {
        string document = File.ReadAllText(Path.Combine(RepositoryReader.Root, "docs", "api", "namespaces.md"));
        string? rule = document.Split('\n').FirstOrDefault(static line => line.StartsWith("| NS5 |", StringComparison.Ordinal));
        Assert.IsNotNull(rule, "docs/api/namespaces.md has no row for rule NS5.");

        // The segments are the backticked words between "owned by another assembly:" and the first full stop after the list; the sentence about
        // PowerSharp.RichText that follows holds backticked names too and is cut off.
        int start = rule.IndexOf("owned by another assembly:", StringComparison.Ordinal);
        Assert.IsGreaterThanOrEqualTo(0, start, "The NS5 row no longer introduces its list with 'owned by another assembly:'; update NamespaceTests.");
        int end = rule.IndexOf(". ", start, StringComparison.Ordinal);
        string list = end < 0 ? rule[start..] : rule[start..end];
        string[] fromDocument = [.. s_backtickSegment.Matches(list).Select(static match => match.Groups[1].Value)];

        CollectionAssert.AreEqual(fromDocument, s_reservedFirstSegments, "The reserved first segments of rule NS5 in docs/api/namespaces.md changed; update s_reservedFirstSegments.");
    }

    [TestMethod]
    public void CheckTypes_ReservedFirstSegment_IsReportedOncePerNamespace()
    {
        List<string> violations = CheckTypes(
        [
            "PowerSharp.Agent.Refs.ElementRef",
            "PowerSharp.Agent.Refs.RefParser",
            "PowerSharp.Agent.Refs.RefParser+Cursor",
            "PowerSharp.Text.Run",
        ]);

        Assert.HasCount(2, violations);
        StringAssert.Contains(violations[0], "PowerSharp.Agent.Refs");
        StringAssert.Contains(violations[0], "'Agent'");
        StringAssert.Contains(violations[1], "PowerSharp.Text");
    }

    [TestMethod]
    public void CheckTypes_AllowedNamespaces_AreNotReported()
    {
        List<string> violations = CheckTypes(
        [
            "PowerSharp.Presentation",
            "PowerSharp.AgentInterface.ElementRef",
            "PowerSharp.AgentInterface.Views.DeckView",
            "PowerSharp.RichText.TextBody",
            "PowerSharp.Importing.Thing",
            "PowerSharp.Formats.Pptx.PptxReader+State",
            "Microsoft.CodeAnalysis.EmbeddedAttribute",
            "System.Runtime.CompilerServices.NullableAttribute",
            "<PrivateImplementationDetails>",
            "Agent.Refs.Elsewhere",
        ]);

        Assert.IsEmpty(violations, string.Join(Environment.NewLine, violations));
    }

    [TestMethod]
    public void CheckTypes_ReservedWordBelowTheFirstSegment_IsNotReported()
    {
        // A segment is reserved as the first one below PowerSharp only; the same word deeper down is the owner's choice (PowerSharp.Formats.Export is allowed).
        Assert.IsEmpty(CheckTypes(["PowerSharp.Formats.Export.Thing", "PowerSharp.Shapes.Text.Thing"]));
        Assert.HasCount(1, CheckTypes(["PowerSharp.Export.Thing"]));
    }
}
