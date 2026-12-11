// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using PowerSharp.Testing;

namespace PowerSharp.Analyzers.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("IR-ARC-003")]
public sealed class SettableCollectionPropertyAnalyzerTests
{
    private const string Usings = "using System.Collections.Generic;\nusing System.Collections.Immutable;\n";

    [TestMethod]
    [DataRow("List<int>", "get; set;")]
    [DataRow("IList<int>", "get; set;")]
    [DataRow("Dictionary<string, int>", "get; set;")]
    [DataRow("HashSet<string>", "get; set;")]
    [DataRow("IEnumerable<int>", "get; set;")]
    [DataRow("int[]", "get; set;")]
    [DataRow("IReadOnlyList<string>", "get; set;")]
    [DataRow("ImmutableArray<int>", "get; set;")]
    [DataRow("List<int>", "get; init;")]
    [DataRow("int[]", "get; init;")]
    [DataRow("IList<int>", "get; init;")]
    [DataRow("IReadOnlyList<string>", "get; protected set;")]
    [DataRow("List<int>", "get; protected init;")]
    public async Task PublicProperty_CollectionWithSetterOrMutableInit_IsReported(string type, string accessors)
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync($"public abstract class Deck {{ public {type} Items {{ {accessors} }} }}");

        AnalyzerAssert.Reports(diagnostics, "PSR002", "Items");
    }

    [TestMethod]
    public async Task PublicProperty_NullableCollectionWithSetter_IsReported()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("public sealed class Deck { public List<int>? Items { get; set; } }");

        AnalyzerAssert.Reports(diagnostics, "PSR002", "Items");
    }

    [TestMethod]
    public async Task InterfaceProperty_CollectionWithSetter_IsReported()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("public interface IDeck { IList<int> Items { get; set; } }");

        AnalyzerAssert.Reports(diagnostics, "PSR002", "Items");
    }

    [TestMethod]
    public async Task RecordPrimaryConstructor_MutableCollectionParameter_IsReported()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("public sealed record Options(List<string> Folders);");

        AnalyzerAssert.Reports(diagnostics, "PSR002", "Folders");
    }

    [TestMethod]
    [DataRow("IReadOnlyList<int>")]
    [DataRow("IReadOnlyCollection<int>")]
    [DataRow("IReadOnlyDictionary<string, int>")]
    [DataRow("IReadOnlySet<int>")]
    [DataRow("ImmutableArray<int>")]
    [DataRow("ImmutableList<int>")]
    [DataRow("List<int>")]
    [DataRow("int[]")]
    public async Task PublicProperty_GetOnly_IsAccepted(string type)
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync($"public sealed class Deck {{ public {type} Items {{ get; }} = default!; }}");

        AnalyzerAssert.NoDiagnostics(diagnostics);
    }

    [TestMethod]
    [DataRow("IReadOnlyList<string>")]
    [DataRow("IReadOnlyCollection<string>")]
    [DataRow("IReadOnlyDictionary<string, string>")]
    [DataRow("IReadOnlySet<string>")]
    [DataRow("ImmutableArray<string>")]
    [DataRow("ImmutableList<string>")]
    public async Task OptionsRecord_InitOnlyReadOnlyCollection_IsAccepted(string type)
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync($"public sealed record Options {{ public {type} Items {{ get; init; }} = default!; }}");

        AnalyzerAssert.NoDiagnostics(diagnostics);
    }

    [TestMethod]
    public async Task RecordPrimaryConstructor_ReadOnlyCollectionParameter_IsAccepted()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("public sealed record Options(IReadOnlyList<string> Folders);");

        AnalyzerAssert.NoDiagnostics(diagnostics);
    }

    [TestMethod]
    public async Task PublicProperty_NotACollection_IsAccepted()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("public sealed class Deck { public string Name { get; set; } = \"\"; public int Count { get; set; } public object? Tag { get; set; } }");

        AnalyzerAssert.NoDiagnostics(diagnostics);
    }

    [TestMethod]
    public async Task Property_SetterNotVisibleOutsideTheAssembly_IsAccepted()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            public sealed class Deck
            {
                public List<int> A { get; private set; } = new();
                public List<int> B { get; internal set; } = new();
                public List<int> C { get; private protected set; } = new();
                protected List<int> D { get; set; } = new();
            }
            """);

        AnalyzerAssert.NoDiagnostics(diagnostics);
    }

    [TestMethod]
    public async Task Property_InNonPublicType_IsAccepted()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            internal sealed class Hidden { public List<int> Items { get; set; } = new(); }
            public sealed class Outer { private sealed class Inner { public List<int> Items { get; set; } = new(); } }
            """);

        AnalyzerAssert.NoDiagnostics(diagnostics);
    }

    [TestMethod]
    public async Task Indexer_WithSetter_IsAccepted()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("public sealed class Deck { public List<int> this[int index] { get => new(); set { } } }");

        AnalyzerAssert.NoDiagnostics(diagnostics);
    }

    [TestMethod]
    public async Task OverrideAndInterfaceImplementation_AreNotReportedAgain()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            internal interface IDeck { IList<int> Items { get; set; } }
            public abstract class Base { public abstract IList<int> Items { get; set; } }
            public sealed class Impl : Base, IDeck
            {
                public override IList<int> Items { get; set; } = new List<int>();
            }
            public sealed class Other : IDeck
            {
                public IList<int> Items { get; set; } = new List<int>();
            }
            """);

        AnalyzerAssert.Reports(diagnostics, "PSR002", "Items");
    }

    [TestMethod]
    public void Descriptor_HasIdSeverityCategoryAndHelpLink()
    {
        AnalyzerAssert.DescriptorIsComplete(ApiRules.SettableCollectionProperty, "PSR002");
    }

    private static Task<ImmutableArray<Diagnostic>> RunAsync(string source)
    {
        return AnalyzerHost.RunAsync<SettableCollectionPropertyAnalyzer>(Usings + source);
    }
}
