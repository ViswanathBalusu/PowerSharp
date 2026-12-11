// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace PowerSharp.Analyzers.Tests;

/// <summary>
/// Compiles a C# snippet in memory against the reference assemblies of the running shared framework and runs one analyzer
/// over it. The snippet must compile without errors, so a test that expects a diagnostic cannot pass by accident on a typo.
/// </summary>
internal static class AnalyzerHost
{
    private static readonly string[] s_referenceNames =
    [
        "System.Private.CoreLib",
        "System.Runtime",
        "System.Collections",
        "System.Collections.Immutable",
        "System.Drawing.Primitives",
        "System.Linq",
        "System.ObjectModel",
        "System.Runtime.Numerics",
        "System.Text.RegularExpressions",
        "System.Threading",
        "System.Threading.Tasks",
    ];

    private static readonly Lazy<ImmutableArray<MetadataReference>> s_references = new(LoadReferences);

    /// <summary>The attribute that opts a class into a model hierarchy; the snippets declare it themselves because the real one lives in the core assembly.</summary>
    public const string ModelHierarchyDeclaration = """
        namespace PowerSharp
        {
            [System.AttributeUsage(System.AttributeTargets.Class)]
            public sealed class ModelHierarchyAttribute : System.Attribute { }
        }
        """;

    /// <summary>Runs <typeparamref name="TAnalyzer"/> over <paramref name="source"/> and returns its diagnostics, ordered by position.</summary>
    public static async Task<ImmutableArray<Diagnostic>> RunAsync<TAnalyzer>(string source)
        where TAnalyzer : DiagnosticAnalyzer, new()
    {
        SyntaxTree tree = CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest), cancellationToken: CancellationToken.None);
        var compilation = CSharpCompilation.Create(
            "AnalyzerTestAssembly",
            [tree],
            s_references.Value,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

        var errors = compilation.GetDiagnostics(CancellationToken.None)
            .Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
            .ToImmutableArray();
        Assert.IsTrue(errors.IsEmpty, "The snippet does not compile:" + Environment.NewLine + string.Join(Environment.NewLine, errors));

        CompilationWithAnalyzers withAnalyzers = compilation.WithAnalyzers([new TAnalyzer()]);
        ImmutableArray<Diagnostic> diagnostics = await withAnalyzers.GetAnalyzerDiagnosticsAsync(CancellationToken.None);
        return [.. diagnostics.OrderBy(diagnostic => diagnostic.Location.SourceSpan.Start)];
    }

    /// <summary>The text of the source that a diagnostic points at, for example the identifier of the reported member.</summary>
    public static string TextOf(Diagnostic diagnostic)
    {
        return diagnostic.Location.SourceTree!.GetText(CancellationToken.None).ToString(diagnostic.Location.SourceSpan);
    }

    private static ImmutableArray<MetadataReference> LoadReferences()
    {
        string frameworkDirectory = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
        ImmutableArray<MetadataReference>.Builder references = ImmutableArray.CreateBuilder<MetadataReference>();
        foreach (string name in s_referenceNames)
        {
            string path = Path.Combine(frameworkDirectory, name + ".dll");
            Assert.IsTrue(File.Exists(path), "Reference assembly not found in the shared framework: " + path);
            references.Add(MetadataReference.CreateFromFile(path));
        }

        return references.ToImmutable();
    }
}
