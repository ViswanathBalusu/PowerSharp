// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;

namespace PowerSharp.RichText;

/// <summary>
/// The autofit choice of a text body (<c>a:noAutofit</c>, <c>a:normAutofit</c> or <c>a:spAutoFit</c>; spec 11 FR-TXT-025,
/// FR-TXT-026, SR-TXT-021 to SR-TXT-023). The three choices are exclusive, and a body that declares none of them has a
/// <see langword="null"/> autofit and inherits the choice as a whole. The hierarchy is closed (IR-TXT-002).
/// </summary>
[ModelHierarchy]
public abstract record Autofit
{
    private protected Autofit()
    {
    }

    /// <summary>The text is neither shrunk nor is the shape resized (<c>a:noAutofit</c>).</summary>
    public sealed record None : Autofit;

    /// <summary>The text shrinks to fit the shape (<c>a:normAutofit</c>), with the scale PowerPoint computed.</summary>
    public sealed record Normal : Autofit
    {
        private readonly Ratio? _fontScale;
        private readonly Ratio? _lineSpacingReduction;

        /// <summary>Initializes a normal autofit.</summary>
        /// <param name="fontScale">The declared font scale, from 1 % to 100 %, or <see langword="null"/> when not declared (100 %).</param>
        /// <param name="lineSpacingReduction">The declared line spacing reduction, from 0 % to 13200 % (PowerPoint writes 0, 10 % or 20 %), or <see langword="null"/> when not declared (0 %).</param>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="fontScale"/> or <paramref name="lineSpacingReduction"/> is outside its range.</exception>
        public Normal(Ratio? fontScale = null, Ratio? lineSpacingReduction = null)
        {
            _fontScale = CheckFontScale(fontScale, nameof(fontScale));
            _lineSpacingReduction = CheckLineSpacingReduction(lineSpacingReduction, nameof(lineSpacingReduction));
        }

        /// <summary>Gets the declared font scale (<c>fontScale</c>), from 1 % to 100 %, kept exactly as declared (FR-TXT-026).</summary>
        /// <exception cref="ArgumentOutOfRangeException">The value assigned in an object initializer or <see langword="with"/> expression is outside 1 % to 100 %.</exception>
        public Ratio? FontScale
        {
            get => _fontScale;
            init => _fontScale = CheckFontScale(value, nameof(FontScale));
        }

        /// <summary>Gets the declared line spacing reduction (<c>lnSpcReduction</c>), from 0 % to 13200 %, kept exactly as declared.</summary>
        /// <exception cref="ArgumentOutOfRangeException">The value assigned in an object initializer or <see langword="with"/> expression is outside 0 % to 13200 %.</exception>
        public Ratio? LineSpacingReduction
        {
            get => _lineSpacingReduction;
            init => _lineSpacingReduction = CheckLineSpacingReduction(value, nameof(LineSpacingReduction));
        }

        private static Ratio? CheckFontScale(Ratio? value, string paramName)
        {
            if (value is { } scale)
            {
                TextValueChecks.CheckRatio(scale, TextValueChecks.MinFontScaleUnits, TextValueChecks.MaxFontScaleUnits, paramName, "A font scale must be from 1 % to 100 %.");
            }

            return value;
        }

        private static Ratio? CheckLineSpacingReduction(Ratio? value, string paramName)
        {
            if (value is { } reduction)
            {
                TextValueChecks.CheckRatio(reduction, 0, TextValueChecks.MaxSpacingPercentUnits, paramName, "A line spacing reduction must be from 0 % to 13200 %.");
            }

            return value;
        }
    }

    /// <summary>The shape grows or shrinks to fit the text (<c>a:spAutoFit</c>).</summary>
    public sealed record Shape : Autofit;
}
