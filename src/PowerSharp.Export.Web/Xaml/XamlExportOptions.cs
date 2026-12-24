// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Export;

namespace PowerSharp.Export.Web;

/// <summary>How the text of a XAML page is written.</summary>
public enum XamlTextMode
{
    /// <summary>As <c>Glyphs</c> elements with the glyphs of font files in the folder <c>fonts</c>. Text in a font whose license does not allow a plain file is drawn as outlines.</summary>
    Glyphs,

    /// <summary>As the outlines of the glyphs, without font files.</summary>
    Outlines,
}

/// <summary>The options of <see cref="XamlExport"/> (spec 30 section 3.8, FR-WEB-280 to FR-WEB-284). The record is immutable; change a copy with a <c>with</c> expression.</summary>
public sealed record XamlExportOptions
{
    private const string Number = "{0}";

    /// <summary>Gets a value indicating whether hidden slides are written.</summary>
    public bool IncludeHiddenSlides { get; init; }

    /// <summary>Gets how the text is written.</summary>
    public XamlTextMode Text { get; init; } = XamlTextMode.Glyphs;

    /// <summary>Gets the names of the pages, where <c>{0}</c> stands for the number of the slide. It is a relative path with <c>/</c> between folders, and has no other brace.</summary>
    public string FileNamePattern { get; init; } = "slide-{0}.xaml";

    /// <summary>Gets the slides.</summary>
    public ExportPageSelection Pages { get; init; } = ExportPageSelection.All;

    /// <summary>Gets how the slides are drawn, such as the fonts. The layout of the pages in it is not used.</summary>
    public RenderOptions Rendering { get; init; } = new();

    /// <summary>Gets the settings that do not change the files: diagnostics, progress, limits and parallelism.</summary>
    public ExportRuntimeOptions Runtime { get; init; } = new();

    /// <summary>Checks the options.</summary>
    /// <exception cref="ArgumentException">A value is not allowed; <see cref="ArgumentException.ParamName"/> names the property.</exception>
    public void Validate()
    {
        WebOptionsValidation.RequireDefined(Text, nameof(Text));
        WebOptionsValidation.RequireNotNull(FileNamePattern, nameof(FileNamePattern));
        string rest = FileNamePattern.Replace(Number, string.Empty, StringComparison.Ordinal);
        if (rest.Length == FileNamePattern.Length || rest.AsSpan().ContainsAny('{', '}'))
        {
            throw new ArgumentException("The pattern has {0} for the number of the slide and no other brace.", nameof(FileNamePattern));
        }

        WebOptionsValidation.RequireRelativePath(GetFileName(1), nameof(FileNamePattern));
        WebOptionsValidation.RequireNotNull(Pages, nameof(Pages));
        WebOptionsValidation.RequireNotNull(Rendering, nameof(Rendering));
        WebOptionsValidation.RequireNotNull(Runtime, nameof(Runtime));
    }

    /// <summary>Gets the name of the page of a slide.</summary>
    internal string GetFileName(int number)
    {
        return FileNamePattern.Replace(Number, number.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }
}
