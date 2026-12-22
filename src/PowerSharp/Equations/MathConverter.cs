// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;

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

    /// <summary>Writes math content as MathML (chapter 19 section 6.5).</summary>
    /// <param name="content">The content.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <returns>The <c>math</c> element, without an XML declaration.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="content"/> is <see langword="null"/>.</exception>
    public static string ToMathML(MathContent content, MathMLWriteOptions? options = null)
    {
        return MathMLWriter.Write(content, options ?? new MathMLWriteOptions(), null);
    }

    /// <summary>Writes math content as MathML and reports what was left out.</summary>
    /// <param name="content">The content.</param>
    /// <param name="report">The losses.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <returns>The <c>math</c> element, without an XML declaration.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="content"/> is <see langword="null"/>.</exception>
    public static string ToMathMLWithReport(MathContent content, out MathConversionReport report, MathMLWriteOptions? options = null)
    {
        var warnings = new List<MathMLWarning>();
        string mathml = MathMLWriter.Write(content, options ?? new MathMLWriteOptions(), warnings);
        report = MathConversionReport.Create(content, [.. warnings.Select(static w => ("preserved content", w.Message, 1))]);
        return mathml;
    }

    /// <summary>Reads presentation MathML (FR-MTH-144). Document type declarations are refused; content MathML is left out.</summary>
    /// <param name="mathml">The <c>math</c> element.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <returns>A <see cref="MathParagraph"/> for <c>display="block"</c>, else a <see cref="MathZone"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="mathml"/> is <see langword="null"/>.</exception>
    /// <exception cref="MathParseException">The input is not well-formed MathML or is over a limit.</exception>
    public static MathContent ParseMathML(string mathml, MathMLReadOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(mathml);
        return MathMLImporter.Import(mathml, (options ?? new MathMLReadOptions()).MaxLength, out _);
    }

    /// <summary>Reads presentation MathML and reports what was left out (FR-MTH-145).</summary>
    /// <param name="mathml">The <c>math</c> element.</param>
    /// <param name="report">The losses.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <returns>The content.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="mathml"/> is <see langword="null"/>.</exception>
    /// <exception cref="MathParseException">The input is not well-formed MathML or is over a limit.</exception>
    public static MathContent ParseMathMLWithReport(string mathml, out MathConversionReport report, MathMLReadOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(mathml);
        MathContent content = MathMLImporter.Import(
            mathml, (options ?? new MathMLReadOptions()).MaxLength, out IReadOnlyList<(string Feature, string Action, int Count)> losses);
        report = MathConversionReport.Create(content, losses);
        return content;
    }

    /// <summary>Reads UnicodeMath, the linear format of Unicode Technical Note #28 (FR-MTH-161).</summary>
    /// <param name="text">The linear text.</param>
    /// <param name="display">Whether the result is display math.</param>
    /// <returns>A <see cref="MathParagraph"/> when <paramref name="display"/> is set, else a <see cref="MathZone"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    /// <exception cref="MathParseException">The brackets do not match or the input is over a limit.</exception>
    public static MathContent ParseUnicodeMath(string text, bool display)
    {
        ArgumentNullException.ThrowIfNull(text);
        return UnicodeMathReader.Read(text, display);
    }

    /// <summary>Writes math content in the linear format of Unicode Technical Note 28.</summary>
    /// <param name="content">The content.</param>
    /// <returns>The linear text.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="content"/> is <see langword="null"/>.</exception>
    public static string ToUnicodeMath(MathContent content)
    {
        ArgumentNullException.ThrowIfNull(content);
        return UnicodeMathWriter.Write(content);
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
