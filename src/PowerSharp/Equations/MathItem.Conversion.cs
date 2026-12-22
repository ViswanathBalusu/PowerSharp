// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Equations;

/// <content>The conversions of chapter 19 section 3.5.</content>
public sealed partial class MathItem
{
    /// <summary>Creates a detached item from LaTeX math.</summary>
    /// <param name="latex">The math, without <c>$</c> delimiters.</param>
    /// <param name="display">Whether the item is display math.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <returns>The item.</returns>
    /// <exception cref="System.ArgumentNullException"><paramref name="latex"/> is <see langword="null"/>.</exception>
    /// <exception cref="MathParseException">The LaTeX is wrong, not supported or over a limit.</exception>
    public static MathItem FromLatex(string latex, bool display = false, LatexReadOptions? options = null)
    {
        return new MathItem(MathConverter.ParseLatex(latex, display, options));
    }

    /// <summary>Creates a detached item from presentation MathML (FR-MTH-144).</summary>
    /// <param name="mathml">The <c>math</c> element.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <returns>The item.</returns>
    /// <exception cref="System.ArgumentNullException"><paramref name="mathml"/> is <see langword="null"/>.</exception>
    /// <exception cref="MathParseException">The input is not well-formed MathML or is over a limit.</exception>
    public static MathItem FromMathML(string mathml, MathMLReadOptions? options = null)
    {
        return new MathItem(MathConverter.ParseMathML(mathml, options));
    }

    /// <summary>Creates a detached item from UnicodeMath (FR-MTH-161).</summary>
    /// <param name="text">The linear text.</param>
    /// <param name="display">Whether the item is display math.</param>
    /// <returns>The item.</returns>
    /// <exception cref="System.ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    /// <exception cref="MathParseException">The brackets do not match or the input is over a limit.</exception>
    public static MathItem FromUnicodeMath(string text, bool display = false)
    {
        return new MathItem(MathConverter.ParseUnicodeMath(text, display));
    }

    /// <summary>Writes the equation as canonical LaTeX (chapter 19 section 6.4).</summary>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <returns>The LaTeX, on one line.</returns>
    public string ToLatex(LatexWriteOptions? options = null)
    {
        return MathConverter.ToLatex(Content, options);
    }

    /// <summary>Writes the equation as MathML (chapter 19 section 6.5).</summary>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <returns>The <c>math</c> element.</returns>
    public string ToMathML(MathMLWriteOptions? options = null)
    {
        return MathConverter.ToMathML(Content, options);
    }

    /// <summary>Writes the equation in the linear format of Unicode Technical Note 28.</summary>
    /// <returns>The linear text.</returns>
    public string ToUnicodeMath()
    {
        return MathConverter.ToUnicodeMath(Content);
    }
}
