// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Equations.Layout;

/// <summary>The four styles of math layout (chapter 19 §6.6.1), from the largest to the smallest.</summary>
internal enum MathLayoutStyle
{
    /// <summary>Display style: the style of display math, with limits above and below large operators.</summary>
    Display,

    /// <summary>Text style: the style of inline math, at the size of the text.</summary>
    Text,

    /// <summary>Script style: the style of scripts, one script level deeper than text style.</summary>
    Script,

    /// <summary>Script-script style: the style of scripts of scripts, the deepest level.</summary>
    ScriptScript,
}

/// <summary>
/// The place of an argument in a structure, which decides its style relative to the style of the structure: the rows of the style
/// table of chapter 19 §6.6.1 (FR-MTH-182).
/// </summary>
internal enum MathStyleRole
{
    /// <summary>An argument that keeps the style of its structure: delimiter, function, box, phantom and border-box arguments, n-ary bodies and the parts of a linear fraction.</summary>
    Same,

    /// <summary>The numerator of a fraction with a bar or without: one step smaller.</summary>
    FractionNumerator,

    /// <summary>The denominator of a fraction with a bar or without: one step smaller and cramped.</summary>
    FractionDenominator,

    /// <summary>A part of a skewed fraction: script style (the default of the calibration constant <c>SkewedFractionStyle</c>).</summary>
    SkewedFractionPart,

    /// <summary>The base of a radical: the same style, cramped.</summary>
    RadicalBase,

    /// <summary>The degree of a radical: script-script style.</summary>
    RadicalDegree,

    /// <summary>A subscript or a lower n-ary or lower-limit argument: one script level deeper and cramped.</summary>
    Subscript,

    /// <summary>A superscript, a pre-script superscript or an upper n-ary or upper-limit argument: one script level deeper.</summary>
    Superscript,

    /// <summary>The base of an accent or a bar: the same style, cramped.</summary>
    AccentBase,

    /// <summary>A cell of a matrix or an equation array: text style when the parent is display style, otherwise the same.</summary>
    TableCell,
}

/// <summary>
/// The style of a part of an equation (FR-MTH-182): one of the four <see cref="MathLayoutStyle"/> values, its script level and whether it is
/// cramped. The style table of chapter 19 §6.6.1 is <see cref="GetChild(MathStyleRole)"/>, <c>m:argSz</c> is
/// <see cref="WithArgumentSize(int)"/>, and the size of the text at a style is <see cref="GetScale(float, float)"/>.
/// </summary>
/// <remarks>
/// <para>
/// The script level is 0 for display and text style, 1 for script style and 2 for script-script style; <c>m:argSz</c> reaches the levels
/// -1 and -2 (the text is set larger than the text of the context, and a style there is display or text style). A level never leaves
/// -2 to 2. The default value is text style at level 0, not cramped.
/// </para>
/// <para>
/// Cramped styles are those where superscripts are not raised as far (the denominator of a fraction, subscripts, radical, accent and
/// bar bases); the flag passes into every child style except where a row of the table sets it.
/// </para>
/// </remarks>
internal readonly struct MathStyleLevel : IEquatable<MathStyleLevel>
{
    /// <summary>The least script level (<c>m:argSz</c> 2 in script-level terms: two levels larger than the context).</summary>
    public const int MinimumScriptLevel = -2;

    /// <summary>The greatest script level (script-script style).</summary>
    public const int MaximumScriptLevel = 2;

    /// <summary>The <c>ScriptPercentScaleDown</c> of the layout when the font does not give one: 70, the default of chapter 19 §6.7.</summary>
    public const float DefaultScriptPercentScaleDown = 70;

    /// <summary>The <c>ScriptScriptPercentScaleDown</c> of the layout when the font does not give one: 50, the default of chapter 19 §6.7.</summary>
    public const float DefaultScriptScriptPercentScaleDown = 50;

    private readonly sbyte _level;
    private readonly bool _isDisplay;
    private readonly bool _isCramped;

    private MathStyleLevel(int level, bool isDisplay, bool isCramped)
    {
        _level = (sbyte)level;
        _isDisplay = isDisplay && level <= 0;
        _isCramped = isCramped;
    }

    /// <summary>Gets display style at level 0, not cramped: the style a display zone starts in.</summary>
    public static MathStyleLevel Display => new(0, true, false);

    /// <summary>Gets text style at level 0, not cramped: the style an inline zone starts in.</summary>
    public static MathStyleLevel Text => new(0, false, false);

    /// <summary>Gets script style at level 1, not cramped.</summary>
    public static MathStyleLevel Script => new(1, false, false);

    /// <summary>Gets script-script style at level 2, not cramped.</summary>
    public static MathStyleLevel ScriptScript => new(2, false, false);

    /// <summary>Gets the style of a zone: display for display math, text for inline math.</summary>
    /// <param name="isDisplay"><see langword="true"/> for a zone of a math paragraph (display math).</param>
    /// <returns>The starting style of the zone.</returns>
    public static MathStyleLevel ForZone(bool isDisplay)
    {
        return isDisplay ? Display : Text;
    }

    /// <summary>Gets the style at a script level.</summary>
    /// <param name="scriptLevel">The script level, -2 to 2.</param>
    /// <param name="isDisplay">Whether the style is display style; only a level of 0 or less can be display style, and the value is ignored above that.</param>
    /// <param name="isCramped">Whether the style is cramped.</param>
    /// <returns>The style.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="scriptLevel"/> is outside -2 to 2.</exception>
    public static MathStyleLevel Create(int scriptLevel, bool isDisplay = false, bool isCramped = false)
    {
        if (scriptLevel is < MinimumScriptLevel or > MaximumScriptLevel)
        {
            throw new ArgumentOutOfRangeException(nameof(scriptLevel), scriptLevel, "The script level is -2 to 2.");
        }

        return new MathStyleLevel(scriptLevel, isDisplay, isCramped);
    }

    /// <summary>Gets the script level: 0 for display and text style, 1 for script, 2 for script-script, -1 and -2 for argument sizes larger than the context.</summary>
    public int ScriptLevel => _level;

    /// <summary>Gets a value indicating whether this is display style.</summary>
    public bool IsDisplay => _isDisplay;

    /// <summary>Gets a value indicating whether the style is cramped.</summary>
    public bool IsCramped => _isCramped;

    /// <summary>Gets the style of the four: display and text style for levels of 0 or less, script style at level 1, script-script at level 2.</summary>
    public MathLayoutStyle Style => _level >= 2 ? MathLayoutStyle.ScriptScript : _level == 1 ? MathLayoutStyle.Script : _isDisplay ? MathLayoutStyle.Display : MathLayoutStyle.Text;

    /// <summary>Gets this style, cramped.</summary>
    /// <returns>The style with the cramped flag set.</returns>
    public MathStyleLevel Cramped()
    {
        return new MathStyleLevel(_level, _isDisplay, true);
    }

    /// <summary>Gets the style one step smaller: display becomes text at the same size, any other style one script level deeper (script-script stays).</summary>
    /// <returns>The smaller style, with the cramped flag kept.</returns>
    public MathStyleLevel Smaller()
    {
        return _isDisplay ? new MathStyleLevel(_level, false, _isCramped) : new MathStyleLevel(Math.Min(_level + 1, MaximumScriptLevel), false, _isCramped);
    }

    /// <summary>Gets the style of scripts: one script level deeper (script, then script-script), whether this is display or text style.</summary>
    /// <returns>The script style, with the cramped flag kept.</returns>
    public MathStyleLevel ScriptOf()
    {
        return new MathStyleLevel(Math.Min(_level + 1, MaximumScriptLevel), false, _isCramped);
    }

    /// <summary>Applies the size of an argument (<c>m:argSz</c>), which changes the script level by minus the size.</summary>
    /// <param name="argumentSize">The size, -2 to 2 (a value beyond is clamped); a negative size sets the argument smaller, a positive one larger.</param>
    /// <returns>The style at the changed level, clamped to -2 to 2; it stays display style while the level is 0 or less.</returns>
    public MathStyleLevel WithArgumentSize(int argumentSize)
    {
        int size = Math.Clamp(argumentSize, MinimumScriptLevel, MaximumScriptLevel);
        int level = Math.Clamp(_level - size, MinimumScriptLevel, MaximumScriptLevel);
        return new MathStyleLevel(level, _isDisplay, _isCramped);
    }

    /// <summary>Gets this style, no larger than the text of the equation.</summary>
    /// <returns>The style with a script level of 0 or more.</returns>
    public MathStyleLevel NotEnlarged()
    {
        return _level < 0 ? new MathStyleLevel(0, _isDisplay, _isCramped) : this;
    }

    /// <summary>Gets the style of an argument by its place in a structure: the style table of chapter 19 §6.6.1.</summary>
    /// <param name="role">The place of the argument.</param>
    /// <returns>The style of the argument, before its own <c>m:argSz</c> is applied.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="role"/> is not a defined value.</exception>
    public MathStyleLevel GetChild(MathStyleRole role)
    {
        return role switch
        {
            MathStyleRole.Same => this,
            MathStyleRole.FractionNumerator => Smaller(),
            MathStyleRole.FractionDenominator => Smaller().Cramped(),
            MathStyleRole.SkewedFractionPart => ScriptOf(),
            MathStyleRole.RadicalBase => Cramped(),
            MathStyleRole.RadicalDegree => ScriptScript,
            MathStyleRole.Subscript => ScriptOf().Cramped(),
            MathStyleRole.Superscript => ScriptOf(),
            MathStyleRole.AccentBase => Cramped(),
            MathStyleRole.TableCell => _isDisplay ? new MathStyleLevel(_level, false, _isCramped) : this,
            _ => throw new ArgumentOutOfRangeException(nameof(role), role, "The style role is not defined."),
        };
    }

    /// <summary>Gets the factor of the size of the text at this style's script level over the size at level 0.</summary>
    /// <param name="scriptPercentScaleDown">The <c>ScriptPercentScaleDown</c> of the math font, in percent; a value that is not finite or not above 0 reads as 70.</param>
    /// <param name="scriptScriptPercentScaleDown">The <c>ScriptScriptPercentScaleDown</c> of the math font, in percent; a value that is not finite or not above 0 reads as 50.</param>
    /// <returns>1 at level 0; <c>ScriptPercentScaleDown / 100</c> at level 1; <c>ScriptScriptPercentScaleDown / 100</c> at level 2; <c>(100 / ScriptPercentScaleDown)^|level|</c> below 0.</returns>
    public float GetScale(float scriptPercentScaleDown, float scriptScriptPercentScaleDown)
    {
        double script = IsUsable(scriptPercentScaleDown) ? scriptPercentScaleDown : DefaultScriptPercentScaleDown;
        double scriptScript = IsUsable(scriptScriptPercentScaleDown) ? scriptScriptPercentScaleDown : DefaultScriptScriptPercentScaleDown;
        double factor = _level switch
        {
            0 => 1,
            1 => script / 100,
            2 => scriptScript / 100,
            _ => DeterministicMath.Pow(100 / script, -_level),
        };
        return (float)factor;
    }

    /// <summary>Gets the font size at this style.</summary>
    /// <param name="baseFontSize">The font size at level 0, in points.</param>
    /// <param name="scriptPercentScaleDown">The <c>ScriptPercentScaleDown</c> of the math font, in percent.</param>
    /// <param name="scriptScriptPercentScaleDown">The <c>ScriptScriptPercentScaleDown</c> of the math font, in percent.</param>
    /// <returns>The base size times <see cref="GetScale(float, float)"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="baseFontSize"/> is negative, infinite or not a number.</exception>
    public float GetFontSize(float baseFontSize, float scriptPercentScaleDown, float scriptScriptPercentScaleDown)
    {
        if (!float.IsFinite(baseFontSize) || baseFontSize < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(baseFontSize), baseFontSize, "The font size must be finite and not negative.");
        }

        return baseFontSize * GetScale(scriptPercentScaleDown, scriptScriptPercentScaleDown);
    }

    /// <inheritdoc/>
    public bool Equals(MathStyleLevel other)
    {
        return _level == other._level && _isDisplay == other._isDisplay && _isCramped == other._isCramped;
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj)
    {
        return obj is MathStyleLevel other && Equals(other);
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        return HashCode.Combine(_level, _isDisplay, _isCramped);
    }

    /// <summary>Tells whether two styles are the same.</summary>
    /// <param name="left">The first style.</param>
    /// <param name="right">The second style.</param>
    /// <returns><see langword="true"/> when level, display flag and cramped flag are equal.</returns>
    public static bool operator ==(MathStyleLevel left, MathStyleLevel right)
    {
        return left.Equals(right);
    }

    /// <summary>Tells whether two styles differ.</summary>
    /// <param name="left">The first style.</param>
    /// <param name="right">The second style.</param>
    /// <returns><see langword="true"/> when they are not the same.</returns>
    public static bool operator !=(MathStyleLevel left, MathStyleLevel right)
    {
        return !left.Equals(right);
    }

    /// <inheritdoc/>
    public override string ToString()
    {
        return Style + (_isCramped ? " (cramped)" : string.Empty) + ", level " + _level.ToString(CultureInfo.InvariantCulture);
    }

    private static bool IsUsable(float percent)
    {
        return float.IsFinite(percent) && percent > 0;
    }
}
