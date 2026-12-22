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

    /// <summary>Writes the equation as canonical LaTeX (chapter 19 section 6.4).</summary>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <returns>The LaTeX, on one line.</returns>
    public string ToLatex(LatexWriteOptions? options = null)
    {
        return MathConverter.ToLatex(Content, options);
    }
}
