// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;
using PowerSharp.Testing;

namespace PowerSharp.Generators.Tests;

/// <summary>A project in memory with templates on disk, whose generator runs as in the compiler.</summary>
internal sealed class GeneratorHost : IDisposable
{
    private static readonly Lazy<ImmutableArray<MetadataReference>> s_references = new(static () =>
    [
        .. ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Where(static path => Path.GetFileName(path) is ("PowerSharp.dll" or "netstandard.dll") || (Path.GetFileName(path) is { } name && (name.StartsWith("System.", StringComparison.Ordinal) || name.StartsWith("PowerSharp.Pr", StringComparison.Ordinal))))
            .Select(static path => (MetadataReference)MetadataReference.CreateFromFile(path)),
    ]);

    private readonly TestTempDirectory _folder = new();
    private readonly Dictionary<string, Dictionary<string, string>> _metadata = [];
    private readonly Dictionary<string, string> _properties = new() { ["build_property.RootNamespace"] = "Test.App" };
    private readonly CSharpCompilation _compilation;
    private GeneratorDriver _driver;

    public GeneratorHost(string source = "")
    {
        _compilation = CSharpCompilation.Create(
            "TypedTemplateTest",
            [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest))],
            s_references.Value,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        _driver = CSharpGeneratorDriver.Create(
            [new TemplateGenerator().AsSourceGenerator()],
            driverOptions: new GeneratorDriverOptions(default, trackIncrementalGeneratorSteps: true));
    }

    public string Folder => _folder.Path;

    /// <summary>Writes a file and adds it to the project, by default as a template.</summary>
    public GeneratorHost Add(string name, byte[] content, bool isTemplate = true, string? classNamespace = null)
    {
        File.WriteAllBytes(Path.Combine(Folder, name), content);
        return AddMissing(name, isTemplate, classNamespace);
    }

    /// <summary>Adds a file to the project without writing it.</summary>
    public GeneratorHost AddMissing(string name, bool isTemplate = true, string? classNamespace = null)
    {
        Dictionary<string, string> metadata = [];
        if (isTemplate)
        {
            metadata["build_metadata.AdditionalFiles.PowerSharpTemplate"] = "true";
        }

        if (classNamespace is not null)
        {
            metadata["build_metadata.AdditionalFiles.PowerSharpTemplateNamespace"] = classNamespace;
        }

        _metadata[Path.Combine(Folder, name)] = metadata;
        return this;
    }

    public GeneratorHost Property(string name, string value)
    {
        _properties["build_property." + name] = value;
        return this;
    }

    /// <summary>Runs the generator. Every run gets new objects for the files, as every build of the compiler does.</summary>
    public GeneratorRunResult Run()
    {
        _driver = _driver.ReplaceAdditionalTexts([.. _metadata.Keys.Select(static path => (AdditionalText)new TemplateText(path))])
            .WithUpdatedAnalyzerConfigOptions(new Options(this))
            .RunGenerators(_compilation);
        GeneratorRunResult result = _driver.GetRunResult().Results.Single();
        Assert.IsNull(result.Exception, result.Exception?.ToString());
        return result;
    }

    /// <summary>Compiles the project with the code of the generator, without a warning, and returns the assembly.</summary>
    /// <param name="allowed">The diagnostics that the generator may report.</param>
    public byte[] Compile(params string[] allowed)
    {
        GeneratorRunResult result = Run();
        Assert.IsEmpty(result.Diagnostics.Where(diagnostic => !allowed.Contains(diagnostic.Id)));
        CSharpCompilation full = _compilation.WithOptions(_compilation.Options.WithGeneralDiagnosticOption(ReportDiagnostic.Error)).AddSyntaxTrees(result.GeneratedSources.Select(static item => item.SyntaxTree));
        using var stream = new MemoryStream();
        Microsoft.CodeAnalysis.Emit.EmitResult emitted = full.Emit(stream);
        Assert.IsTrue(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
        return stream.ToArray();
    }

    public void Dispose()
    {
        _folder.Dispose();
    }

    private sealed class TemplateText(string path) : AdditionalText
    {
        public override string Path { get; } = path;

        public override SourceText? GetText(CancellationToken cancellationToken = default)
        {
            throw new InvalidOperationException("A template is no text.");
        }
    }

    private sealed class Options(GeneratorHost host) : AnalyzerConfigOptionsProvider
    {
        public override AnalyzerConfigOptions GlobalOptions { get; } = new Values(host._properties);

        public override AnalyzerConfigOptions GetOptions(SyntaxTree tree)
        {
            return new Values([]);
        }

        public override AnalyzerConfigOptions GetOptions(AdditionalText textFile)
        {
            return new Values(host._metadata[textFile.Path]);
        }
    }

    private sealed class Values(Dictionary<string, string> values) : AnalyzerConfigOptions
    {
        public override bool TryGetValue(string key, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out string? value)
        {
            return values.TryGetValue(key, out value);
        }
    }
}
