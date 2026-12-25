// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Binding;

namespace PowerSharp.Samples.TemplateBinding;

/// <summary>What the sample does with the template.</summary>
internal static class Report
{
    /// <summary>Binds a template to data.</summary>
    /// <param name="file">The template as a PPTX file.</param>
    /// <param name="json">The data.</param>
    /// <returns>The report as a PPTX file, its texts, and the paths that had no value.</returns>
    internal static (byte[] File, string[] Texts, string[] Unresolved) Make(byte[] file, string json)
    {
        using var template = Presentation.Load(file);
        using var document = JsonDocument.Parse(json);
        BindResult result = template.Bind(document.RootElement);
        foreach (UnresolvedBinding missing in result.UnresolvedPaths)
        {
            Console.WriteLine($"{missing.Ref}: no value for {missing.Path}");
        }

        using Presentation report = result.Presentation;
        return (ReportTemplate.Save(report), [.. ReportTemplate.Texts(report)], [.. result.UnresolvedPaths.Select(static missing => missing.Path)]);
    }

    /// <summary>Reads the names of the data that a template needs.</summary>
    /// <param name="file">The template as a PPTX file.</param>
    internal static string[] RequiredNames(byte[] file)
    {
        using var template = Presentation.Load(file);
        JsonElement schema = template.ExtractBindingSchema();
        return [.. schema.GetProperty("required").EnumerateArray().Select(static name => name.GetString()!)];
    }

    /// <summary>Binds with a schema, so that data without a required value is refused.</summary>
    /// <param name="file">The template as a PPTX file.</param>
    /// <param name="json">The data.</param>
    /// <returns>The messages of the errors; none when the data is complete.</returns>
    internal static string[] Check(byte[] file, string json)
    {
        using var template = Presentation.Load(file);
        using var document = JsonDocument.Parse(json);
        var options = new BindOptions { Schema = template.ExtractBindingSchema() };
        try
        {
            using Presentation report = template.Bind(document.RootElement, options).Presentation;
            return [];
        }
        catch (BindingException exception)
        {
            return [.. exception.Errors.Select(static error => error.Code + " " + error.Message)];
        }
    }
}
