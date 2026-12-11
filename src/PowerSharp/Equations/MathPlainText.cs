// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Equations;

/// <summary>
/// The way plain-text extraction renders a math item (<c>PlainTextOptions.Math</c> of spec 11 section 3.7, FR-TXT-321, spec 19
/// FR-MTH-162).
/// </summary>
public enum MathTextMode
{
    /// <summary>The UnicodeMath linear format of UTN #28 (the default).</summary>
    Linear = 0,

    /// <summary>Canonical LaTeX (spec 19 section 6.4).</summary>
    Latex = 1,

    /// <summary>Math is left out of the text.</summary>
    None = 2,
}

/// <summary>The form of the accessible text of a math item in an export (spec 19 FR-MTH-163, FR-MTH-211).</summary>
public enum MathAccessibleTextForm
{
    /// <summary>Canonical LaTeX (spec 19 section 6.4; the default).</summary>
    Latex = 0,

    /// <summary>The UnicodeMath linear format of UTN #28.</summary>
    UnicodeMath = 1,
}

/// <summary>
/// The text forms of math content for plain-text extraction and for the accessible text of exports (spec 19 section 4.7, FR-MTH-162,
/// FR-MTH-163).
/// </summary>
/// <remarks>
/// <para>
/// Plain-text extraction renders math as UnicodeMath by default and as LaTeX when asked, or leaves it out
/// (<see cref="MathTextMode"/>). Accessible text, the alternate text of the <c>Formula</c> structure tag of an export, defaults to
/// LaTeX, with UnicodeMath as an option (<see cref="MathAccessibleTextForm"/>).
/// </para>
/// <para>
/// The text of one item has no <c>$</c> delimiters and no U+FFFC: it is the formula itself, the same for display and inline math. The
/// agent text of an item, which wraps the LaTeX in <c>$</c> or <c>$$</c> (FR-MTH-011), is a separate projection. The result depends
/// only on the content; no culture is consulted.
/// </para>
/// <para>
/// The LaTeX form comes from the LaTeX writer of T19.07.01. Until that writer exists, asking for it throws
/// <see cref="InvalidOperationException"/>; the UnicodeMath form and <see cref="MathTextMode.None"/> are complete.
/// </para>
/// </remarks>
public static class MathPlainText
{
    /// <summary>Renders math for plain-text extraction as UnicodeMath, the default of <see cref="MathTextMode"/>.</summary>
    /// <param name="content">The math of one item.</param>
    /// <returns>The UnicodeMath linear text.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="content"/> is <see langword="null"/>.</exception>
    public static string GetPlainText(MathContent content)
    {
        return GetPlainText(content, MathTextMode.Linear);
    }

    /// <summary>Renders math for plain-text extraction in the requested mode.</summary>
    /// <param name="content">The math of one item.</param>
    /// <param name="mode">The mode: UnicodeMath, LaTeX or nothing.</param>
    /// <returns>The text; empty for <see cref="MathTextMode.None"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="content"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mode"/> is not a defined value.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="mode"/> is <see cref="MathTextMode.Latex"/> and the LaTeX writer of T19.07.01 is not yet available.</exception>
    public static string GetPlainText(MathContent content, MathTextMode mode)
    {
        return GetPlainText(content, mode, WriteLatex);
    }

    /// <summary>Renders math as the accessible text of an export, in LaTeX, the default of <see cref="MathAccessibleTextForm"/>.</summary>
    /// <param name="content">The math of one item.</param>
    /// <returns>The LaTeX text.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="content"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The LaTeX writer of T19.07.01 is not yet available.</exception>
    public static string GetAccessibleText(MathContent content)
    {
        return GetAccessibleText(content, MathAccessibleTextForm.Latex);
    }

    /// <summary>Renders math as the accessible text of an export in the requested form.</summary>
    /// <param name="content">The math of one item.</param>
    /// <param name="form">The form: LaTeX or UnicodeMath.</param>
    /// <returns>The text.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="content"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="form"/> is not a defined value.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="form"/> is <see cref="MathAccessibleTextForm.Latex"/> and the LaTeX writer of T19.07.01 is not yet available.</exception>
    public static string GetAccessibleText(MathContent content, MathAccessibleTextForm form)
    {
        return GetAccessibleText(content, form, WriteLatex);
    }

    /// <summary>Renders math for plain-text extraction with the given LaTeX writer. The seam that the tests and the LaTeX writer use.</summary>
    /// <param name="content">The math of one item.</param>
    /// <param name="mode">The mode.</param>
    /// <param name="latex">The LaTeX writer.</param>
    /// <returns>The text.</returns>
    internal static string GetPlainText(MathContent content, MathTextMode mode, Func<MathContent, string> latex)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(latex);
        return mode switch
        {
            MathTextMode.Linear => UnicodeMathWriter.Write(content),
            MathTextMode.Latex => latex(content),
            MathTextMode.None => string.Empty,
            _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "Not a defined MathTextMode value."),
        };
    }

    /// <summary>Renders math as accessible text with the given LaTeX writer. The seam that the tests and the LaTeX writer use.</summary>
    /// <param name="content">The math of one item.</param>
    /// <param name="form">The form.</param>
    /// <param name="latex">The LaTeX writer.</param>
    /// <returns>The text.</returns>
    internal static string GetAccessibleText(MathContent content, MathAccessibleTextForm form, Func<MathContent, string> latex)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(latex);
        return form switch
        {
            MathAccessibleTextForm.Latex => latex(content),
            MathAccessibleTextForm.UnicodeMath => UnicodeMathWriter.Write(content),
            _ => throw new ArgumentOutOfRangeException(nameof(form), form, "Not a defined MathAccessibleTextForm value."),
        };
    }

    // T19.07.01 replaces the body with the call of its LaTeX writer.
    private static string WriteLatex(MathContent content)
    {
        throw new InvalidOperationException("The LaTeX form of math needs the LaTeX writer of T19.07.01, which is not available yet.");
    }
}
