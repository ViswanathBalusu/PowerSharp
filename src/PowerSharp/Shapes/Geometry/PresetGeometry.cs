// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using PowerSharp.Primitives;

namespace PowerSharp.Shapes.Geometry;

/// <summary>
/// The geometry of a preset shape (<c>a:prstGeom</c>, ECMA-376 Part 1 section 20.1.9.18): the preset and the adjust values declared
/// for it (spec 09 section 3.5, FR-SHP-083 to FR-SHP-085, FR-SHP-088).
/// </summary>
/// <remarks>
/// <para>
/// <b>Adjust values.</b> <see cref="Adjustments"/> holds only the declared values (<c>a:avLst/a:gd</c>); every other adjust value of
/// the preset has its default. A declared value overrides the default of the same name, the last one when a name is declared
/// twice; a name the preset does not define is kept, so that it is written back, and ignored in evaluation (FR-SHP-083). A value
/// outside the range the handles offer is kept as declared and limited only where the preset's own <c>pin</c> guides limit it
/// during evaluation (FR-SHP-084).
/// </para>
/// <para>
/// <b>Changing the preset.</b> <see cref="WithPreset"/> resets the adjust values to the new preset's defaults unless the caller
/// supplies values (FR-SHP-088); the preset cannot be changed with a <see langword="with"/> expression, which would keep values
/// meant for the old preset.
/// </para>
/// <para>
/// <b>Equality.</b> Two preset geometries are equal when they have the same preset, the same raw token (ordinal) and equal declared
/// adjust values in the same order. The value is immutable and safe to share between shapes and threads.
/// </para>
/// </remarks>
public sealed partial record PresetGeometry : ShapeGeometry
{
    private readonly GeometryGuide[] _adjustments;

    /// <summary>Initializes preset geometry.</summary>
    /// <param name="preset">The preset shape.</param>
    /// <param name="adjustments">The declared adjust values, in file order; copied.</param>
    /// <param name="rawToken">The <c>prst</c> token as read when it is not a known preset (<see cref="PresetShape.Unknown"/>, FR-SHP-087); ignored (kept as <see langword="null"/>) for any other preset, whose token is its own.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="preset"/> is not a member of <see cref="PresetShape"/>.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="adjustments"/> is <see langword="null"/>.</exception>
    public PresetGeometry(PresetShape preset, IReadOnlyList<GeometryGuide> adjustments, string? rawToken = null)
    {
        if ((uint)preset > (uint)PresetShape.Unknown)
        {
            throw new ArgumentOutOfRangeException(nameof(preset), preset, "Not a preset shape.");
        }

        ArgumentNullException.ThrowIfNull(adjustments);
        Preset = preset;
        _adjustments = [.. adjustments];
        Adjustments = Array.AsReadOnly(_adjustments);
        RawToken = preset == PresetShape.Unknown ? rawToken : null;
    }

    /// <summary>Gets the preset shape; <see cref="PresetShape.Unknown"/> evaluates as <c>rect</c>.</summary>
    public PresetShape Preset { get; }

    /// <summary>Gets the declared adjust values (<c>a:avLst</c>), in file order, unknown names included.</summary>
    public IReadOnlyList<GeometryGuide> Adjustments { get; }

    /// <summary>Gets the <c>prst</c> token as read when it is not a known preset, else <see langword="null"/>.</summary>
    public string? RawToken { get; }

    /// <summary>
    /// Gets the <c>prst</c> token to write (FR-SHP-087): the schema token of a known preset, the raw token of an unknown one, and <c>rect</c>, which an unknown preset is evaluated as, when an unknown preset
    /// has no token (one made through the API).
    /// </summary>
    internal string Token => Preset == PresetShape.Unknown ? RawToken ?? "rect" : PresetShapeTokens.ToToken(Preset);

    /// <summary>Creates preset geometry with the default adjust values.</summary>
    /// <param name="preset">The preset shape.</param>
    /// <returns>The geometry.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="preset"/> is not a member of <see cref="PresetShape"/>.</exception>
    public static PresetGeometry Create(PresetShape preset)
    {
        return new PresetGeometry(preset, []);
    }

    /// <summary>
    /// Gets the value of an adjust value: the last declared value of the name, else the preset default. A declared formula is
    /// computed with the built-in guides of a shape of no size; adjust values are plain numbers in practice (<c>val 25000</c>).
    /// </summary>
    /// <param name="name">The name, for example <c>adj</c>.</param>
    /// <returns>The value, rounded to the nearest integer.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The name is neither declared nor an adjust value of the preset.</exception>
    public long GetAdjustment(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var program = GuideProgram.ForPreset(Preset);
        Span<double> slots = stackalloc double[BuiltInGuides.Count];
        BuiltInGuides.Seed(slots, 0.0, 0.0);
        int declared = GeometryEvaluator.FindDeclared(Adjustments, name);
        if (declared >= 0)
        {
            return ToInteger(GeometryEvaluator.EvaluateDeclared(_adjustments[declared], slots, default));
        }

        int index = FindAdjust(program, name);
        return index >= 0
            ? ToInteger(program.Execute(index, slots))
            : throw new ArgumentException(UnknownNameMessage(program, name), nameof(name));
    }

    /// <summary>Returns whether a name is one of the adjust values that the preset defines.</summary>
    /// <param name="name">The name, for example <c>adj</c>.</param>
    /// <returns><see langword="true"/> when the preset defines it.</returns>
    internal bool HasAdjustment(string name)
    {
        return FindAdjust(GuideProgram.ForPreset(Preset), name) >= 0;
    }

    /// <summary>
    /// Returns geometry with one adjust value declared as a number: the first declaration of the name is replaced and later ones
    /// removed, or the value is added at the end.
    /// </summary>
    /// <param name="name">The name of an adjust value of the preset (any name for <see cref="PresetShape.Unknown"/>).</param>
    /// <param name="value">
    /// The value, kept as given even outside the range the handles offer (FR-SHP-084); at most
    /// <see cref="GeometryValue.MaxLiteralMagnitude"/> in magnitude, which is what a formula can hold.
    /// </param>
    /// <returns>The new geometry.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="name"/> is empty, or the preset has no adjust value of that name.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is beyond <see cref="GeometryValue.MaxLiteralMagnitude"/> in magnitude.</exception>
    public PresetGeometry WithAdjustment(string name, long value)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        if (Preset != PresetShape.Unknown && FindAdjust(GuideProgram.ForPreset(Preset), name) < 0)
        {
            throw new ArgumentException(UnknownNameMessage(GuideProgram.ForPreset(Preset), name), nameof(name));
        }

        if (value is > GeometryValue.MaxLiteralMagnitude or < -GeometryValue.MaxLiteralMagnitude)
        {
            throw new ArgumentOutOfRangeException(nameof(value), value, "An adjust value is at most 2^40 in magnitude.");
        }

        var guide = new GeometryGuide(name, new GuideFormula(GuideOperator.Value, GeometryValue.Of(value)));
        var result = new List<GeometryGuide>(_adjustments.Length + 1);
        bool placed = false;
        foreach (GeometryGuide existing in _adjustments)
        {
            if (!string.Equals(existing.Name, name, StringComparison.Ordinal))
            {
                result.Add(existing);
            }
            else if (!placed)
            {
                result.Add(guide);
                placed = true;
            }
        }

        if (!placed)
        {
            result.Add(guide);
        }

        return new PresetGeometry(Preset, result, RawToken);
    }

    /// <summary>Returns geometry of the same preset with no declared adjust values, so that every adjust value has its default.</summary>
    /// <returns>The new geometry.</returns>
    public PresetGeometry WithDefaultAdjustments()
    {
        return new PresetGeometry(Preset, [], RawToken);
    }

    /// <summary>
    /// Returns geometry of another preset. The adjust values are reset to the new preset's defaults unless
    /// <paramref name="adjustments"/> supplies values (FR-SHP-088), and the raw token is dropped; with the same preset and no
    /// values, the geometry is returned unchanged.
    /// </summary>
    /// <param name="preset">The new preset shape.</param>
    /// <param name="adjustments">The declared adjust values for the new preset, or <see langword="null"/> for its defaults.</param>
    /// <returns>The new geometry.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="preset"/> is not a member of <see cref="PresetShape"/>.</exception>
    public PresetGeometry WithPreset(PresetShape preset, IReadOnlyList<GeometryGuide>? adjustments = null)
    {
        return preset == Preset && adjustments is null ? this : new PresetGeometry(preset, adjustments ?? []);
    }

    /// <summary>
    /// Describes every adjust value of the preset, in definition order, without a shape size: limits that depend on the size are
    /// <see langword="null"/> (use <see cref="DescribeAdjustments(Length, Length)"/>).
    /// </summary>
    /// <returns>One entry per adjust value of the preset; declared names the preset does not define are not described.</returns>
    public IReadOnlyList<AdjustmentInfo> DescribeAdjustments()
    {
        return Describe(0.0, 0.0, sized: false);
    }

    /// <summary>Describes every adjust value of the preset for a shape size, in definition order (FR-SHP-085).</summary>
    /// <param name="width">The width of the shape.</param>
    /// <param name="height">The height of the shape.</param>
    /// <returns>One entry per adjust value of the preset; declared names the preset does not define are not described.</returns>
    public IReadOnlyList<AdjustmentInfo> DescribeAdjustments(Length width, Length height)
    {
        return Describe(width.Emu, height.Emu, sized: true);
    }

    /// <summary>
    /// Converts the preset, at a shape size, into custom geometry that draws the same outline: the "Edit Points" of an editor.
    /// </summary>
    /// <param name="width">The width of the shape the geometry is for.</param>
    /// <param name="height">The height of the shape the geometry is for.</param>
    /// <returns>
    /// Custom geometry with literal coordinates only, no adjust values, guides or handles. Its paths, connection sites and text
    /// rectangle evaluate, at the same size, to those of the preset with the adjust values of this geometry, within 1 EMU (FR-SHP-089).
    /// Each path keeps its fill mode, stroke flag and extrusion flag, and has the shape size as its coordinate space (<c>w</c> and
    /// <c>h</c>; 0 for an axis without extent), so that the outline follows when the shape is resized. The connection sites and the
    /// text rectangle are literals in shape coordinates and do not follow: after a resize they stay at the positions of the converted
    /// size, so a connector attached to a site and the text area keep their old place relative to the shape. Convert at the final
    /// size, or set the sites and the text rectangle again after a resize. Arcs become cubic Bézier segments, as evaluation
    /// makes them. An <see cref="PresetShape.Unknown"/> preset converts as <c>rect</c>.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="width"/> or <paramref name="height"/> is negative or beyond <see cref="GeometryValue.MaxLiteralMagnitude"/> EMU.</exception>
    public CustomGeometry ToCustomGeometry(Length width, Length height)
    {
        return PresetToCustomConverter.Convert(this, width, height);
    }

    /// <summary>Tells whether another preset geometry has the same preset, raw token and declared adjust values.</summary>
    /// <param name="other">The other geometry.</param>
    /// <returns><see langword="true"/> when they are equal.</returns>
    public bool Equals(PresetGeometry? other)
    {
        return other is not null
            && (ReferenceEquals(this, other)
                || (Preset == other.Preset
                    && string.Equals(RawToken, other.RawToken, StringComparison.Ordinal)
                    && _adjustments.AsSpan().SequenceEqual(other._adjustments)));
    }

    /// <summary>Gets a hash code of the preset, the raw token and the declared adjust values.</summary>
    /// <returns>The hash code.</returns>
    public override int GetHashCode()
    {
        var hash = default(HashCode);
        hash.Add(Preset);
        hash.Add(RawToken is null ? 0 : StringComparer.Ordinal.GetHashCode(RawToken));
        foreach (GeometryGuide guide in _adjustments)
        {
            hash.Add(guide);
        }

        return hash.ToHashCode();
    }

    private static int FindAdjust(GuideProgram program, string name)
    {
        for (int i = program.AdjustCount - 1; i >= 0; i--)
        {
            if (string.Equals(program.GetName(i), name, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }

    private static string UnknownNameMessage(GuideProgram program, string name)
    {
        string[] names = new string[program.AdjustCount];
        for (int i = 0; i < names.Length; i++)
        {
            names[i] = program.GetName(i);
        }

        string known = names.Length == 0 ? "none" : string.Join(", ", names);
        return $"The preset has no adjust value '{name}'; its adjust values are: {known}.";
    }

    // The nearest integer, saturated to the range of long; NaN is 0.
    private static long ToInteger(double value)
    {
        if (double.IsNaN(value))
        {
            return 0;
        }

        double rounded = Math.Round(value, MidpointRounding.AwayFromZero);
        return rounded >= 9.2233720368547758E18 ? long.MaxValue : rounded <= -9.2233720368547758E18 ? long.MinValue : (long)rounded;
    }

    private static long? Limit(GuideOperand? operand, ReadOnlySpan<double> slots, bool[]? sizeDependent)
    {
        if (operand is not GuideOperand value)
        {
            return null;
        }

        if (value.Slot < 0)
        {
            return ToInteger(value.Literal);
        }

        return sizeDependent is not null && sizeDependent[value.Slot] ? null : ToInteger(slots[value.Slot]);
    }

    private ReadOnlyCollection<AdjustmentInfo> Describe(double width, double height, bool sized)
    {
        var program = GuideProgram.ForPreset(Preset);
        var body = GeometryBody.ForPreset(Preset);
        AdjustmentUnit[] units = AdjustmentUnits.ForPreset(Preset);
        AdjustmentRole[] roles = AdjustmentRoles.ForPreset(Preset);
        double[] slots = new double[program.SlotCount];
        GeometryEvaluator.EvaluateGuides(program, slots, width, height, _adjustments, default);
        bool[]? sizeDependent = sized ? null : SizeDependence(program);

        var result = new AdjustmentInfo[program.AdjustCount];
        for (int i = 0; i < result.Length; i++)
        {
            int handleIndex = -1;
            GuideOperand? minimum = null;
            GuideOperand? maximum = null;
            for (int h = 0; h < body.Handles.Length && handleIndex < 0; h++)
            {
                CompiledHandle handle = body.Handles[h];
                if (handle.Reference1 == i)
                {
                    (handleIndex, minimum, maximum) = (h, handle.Minimum1, handle.Maximum1);
                }
                else if (handle.Reference2 == i)
                {
                    (handleIndex, minimum, maximum) = (h, handle.Minimum2, handle.Maximum2);
                }
            }

            result[i] = new AdjustmentInfo(
                program.GetName(i),
                ToInteger(program.Execute(i, slots)),
                ToInteger(slots[GuideProgram.AdjustSlot(i)]),
                Limit(minimum, slots, sizeDependent),
                Limit(maximum, slots, sizeDependent),
                units[i],
                i < roles.Length ? roles[i] : AdjustmentRole.Custom,
                handleIndex < 0 ? null : handleIndex);
        }

        return Array.AsReadOnly(result);
    }

    // Which slots depend on the shape size, with the declared adjust values in place of the defaults.
    private bool[] SizeDependence(GuideProgram program)
    {
        bool[] dependent = new bool[program.SlotCount];
        for (int slot = 0; slot < BuiltInGuides.Count; slot++)
        {
            dependent[slot] = BuiltInGuides.DependsOnSize(slot);
        }

        for (int i = 0; i < program.FormulaCount; i++)
        {
            int declared = i < program.AdjustCount ? GeometryEvaluator.FindDeclared(Adjustments, program.GetName(i)) : -1;
            bool depends = false;
            if (declared >= 0)
            {
                GuideFormula formula = _adjustments[declared].Formula;
                depends = UsesSize(formula.A) || UsesSize(formula.B.GetValueOrDefault()) || UsesSize(formula.C.GetValueOrDefault());
            }
            else if (program.GetOperator(i) is not null)
            {
                foreach (GuideOperand operand in program.GetOperands(i))
                {
                    depends |= operand.Slot >= 0 && dependent[operand.Slot];
                }
            }

            dependent[BuiltInGuides.Count + i] = depends;
        }

        return dependent;
    }

    private static bool UsesSize(GeometryValue value)
    {
        return value.GuideName is string name && BuiltInGuides.TryFind(name, out int slot) && BuiltInGuides.DependsOnSize(slot);
    }
}
