// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;
using PowerSharp.Generators.Diagnostics;
using PowerSharp.Generators.Emit;
using PowerSharp.Generators.Reading;

namespace PowerSharp.Generators;

/// <summary>
/// Makes a class for each layout of the templates of a project, with a property for each placeholder (spec 40 EN-13, FR-ENH-240 to FR-ENH-242). A template is an additional file with the metadata
/// <c>PowerSharpTemplate="true"</c>.
/// </summary>
[Generator(LanguageNames.CSharp)]
public sealed class TemplateGenerator : IIncrementalGenerator
{
    /// <summary>The name of the step that has the bytes of the templates.</summary>
    internal const string FilesStep = "PowerSharp.TemplateFiles";

    /// <summary>The name of the step that has the layouts.</summary>
    internal const string LayoutsStep = "PowerSharp.TemplateLayouts";

    /// <inheritdoc/>
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        IncrementalValuesProvider<TemplateModel> models = TemplateFileProvider.Create(context)
            .WithTrackingName(FilesStep)
            .Select(static (file, cancellation) =>
            {
                cancellation.ThrowIfCancellationRequested();
                return new TemplateModel(file.Path, file.Namespace, file.MaxBytes, file.Content is { } content ? TemplateReader.Read(content) : TemplateInfo.Failed(file.Error));
            })
            .WithTrackingName(LayoutsStep);
        context.RegisterSourceOutput(models, static (output, model) => Emit(output, model));
    }

    private static void Emit(SourceProductionContext output, TemplateModel model)
    {
        if (model.Template.Error == TemplateError.TooLarge)
        {
            output.ReportDiagnostic(GeneratorDiagnostics.TooLarge(model.Path, model.MaxBytes));
        }
        else if (model.Template.Error != TemplateError.None)
        {
            output.ReportDiagnostic(GeneratorDiagnostics.Unreadable(model.Path));
        }
        else if (model.Template.Layouts.Items.Count == 0)
        {
            output.ReportDiagnostic(GeneratorDiagnostics.NoLayouts(model.Path));
        }
        else
        {
            var diagnostics = new List<Diagnostic>();
            string source = LayoutClassEmitter.Emit(model.Path, model.Namespace, model.Template.Layouts.Items, diagnostics);
            diagnostics.ForEach(output.ReportDiagnostic);
            output.AddSource(HintName(model), SourceText.From(source, Encoding.UTF8));
        }
    }

    // Two templates may have the same name in two folders. More of the path would make the name differ from one computer to the next.
    private static string HintName(TemplateModel model)
    {
        using var sha = SHA256.Create();
        string[] parts = model.Path.Split('/', '\\');
        byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes((parts.Length > 1 ? parts[parts.Length - 2] + "/" : "") + parts[parts.Length - 1]));
        return model.Namespace.Replace("@", "") + "." + BitConverter.ToString(hash, 0, 4).Replace("-", "").ToLowerInvariant() + ".g.cs";
    }

    private sealed record TemplateModel(string Path, string Namespace, long MaxBytes, TemplateInfo Template);
}
