// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Equations;

/// <summary>Converts math content to and from its text forms (chapter 19 section 3.5).</summary>
public static partial class MathConverter
{
    /// <summary>Reads LaTeX math (chapter 19 section 6.3).</summary>
    /// <param name="latex">The math, without <c>$</c> delimiters.</param>
    /// <param name="display">Whether the result is display math.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <returns>A <see cref="MathParagraph"/> for display math, else a <see cref="MathZone"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="latex"/> is <see langword="null"/>.</exception>
    /// <exception cref="MathParseException">The LaTeX is wrong, not supported or over a limit.</exception>
    public static MathContent ParseLatex(string latex, bool display, LatexReadOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(latex);
        options ??= new LatexReadOptions();
        LatexGroup formula = LatexParser.Parse(latex, options.AllowUnknownCommandsAsText, options.MaxLength);
        return Wrap(LatexStructureMapper.Map(formula, latex), display);
    }

    /// <summary>Writes math content as canonical LaTeX (chapter 19 section 6.4).</summary>
    /// <param name="content">The content.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <returns>The LaTeX, on one line.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="content"/> is <see langword="null"/>.</exception>
    public static string ToLatex(MathContent content, LatexWriteOptions? options = null)
    {
        return LatexWriter.Write(content, options);
    }

    /// <summary>Writes math content as LaTeX and reports what LaTeX cannot say (FR-MTH-124).</summary>
    /// <param name="content">The content.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="report">The losses.</param>
    /// <returns>The LaTeX, on one line.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="content"/> is <see langword="null"/>.</exception>
    public static string ToLatexWithReport(MathContent content, out MathConversionReport report, LatexWriteOptions? options = null)
    {
        string latex = LatexWriter.Write(content, options, out LatexLosses losses);
        report = MathConversionReport.Create(content, losses.Items);
        return latex;
    }

    private static MathContent Wrap(MathZone zone, bool display)
    {
        if (!display)
        {
            return zone;
        }

        var paragraph = new MathParagraph();
        paragraph.InsertZone(0, zone);
        while (paragraph.Zones.Count > 1)
        {
            paragraph.RemoveZoneAt(1);
        }

        return paragraph;
    }
}
