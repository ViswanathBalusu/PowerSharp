// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Text.Diagnostics;
using PowerSharp.Text.Fonts.OpenType;
using PowerSharp.Text.Fonts.OpenType.Tables;

namespace PowerSharp.Text.Fonts.Variations;

/// <summary>The result of a bold or italic request on a variable face: the location and which parts of the request the axes could carry.</summary>
/// <param name="Coordinates">The normalized location.</param>
/// <param name="BoldApplied"><see langword="true"/> when a <c>wght</c> axis carries the bold request (weight 600 or more), so that no synthetic bold is needed.</param>
/// <param name="ItalicApplied"><see langword="true"/> when an <c>ital</c> or <c>slnt</c> axis carries the italic request, so that no synthetic oblique is needed.</param>
internal readonly record struct StyleRequestResult(VariationCoordinates Coordinates, bool BoldApplied, bool ItalicApplied);

/// <summary>
/// The design space of a variable face (chapter 12 section 4.13, FR-LYT-330, FR-LYT-331): its axes and named instances from <c>fvar</c> and
/// <c>STAT</c>, the normalization of user values through <c>fvar</c> and <c>avar</c> versions 1 and 2, and the choice of an instance by
/// name or by a bold and italic request.
/// </summary>
/// <remarks>
/// <para>
/// <b>Normalization.</b> A user value is limited to the range of its axis and mapped to -1 to 1 around the default (<see cref="FvarAxis.Normalize"/>),
/// converted to an <c>F2DOT14</c> integer (rounded to nearest, halves up), then moved by the <c>avar</c> maps (<see cref="AvarTable.Map"/>).
/// A missing value is the default of its axis.
/// </para>
/// <para>
/// <b>Names.</b> An instance is named by its <c>fvar</c> subfamily name ID, or, when the <c>name</c> table lacks it, by the <c>STAT</c>
/// style name of its location (<see cref="StatTable.ComposeStyleName"/>), or by its axis values. <see cref="TrySelectByName"/> accepts the
/// style name (<c>SemiBold</c>), the style name after the family name (<c>Bahnschrift SemiBold</c>, with the typographic or the legacy
/// family name), the PostScript name of the instance and the <c>STAT</c> style name, ignoring case and runs of white space. The family
/// name alone, or an empty name, selects the default instance; a name that nothing matches selects the default instance too and
/// reports PS1210.
/// </para>
/// <para>
/// <b>Bold and italic.</b> <see cref="ForStyle"/> sets <c>wght</c> to 700 (limited to the axis range) and <c>ital</c> to 1, or, when there
/// is no such axis or its range cannot italicize, <c>slnt</c> to the negative of the italic angle (a negative <c>slnt</c> leans to the right),
/// limited to the axis range. The result says which request an axis carried, so that the caller synthesizes only what is left (chapter 12
/// section 6.5, step 4).
/// </para>
/// <para>The space is immutable and thread-safe.</para>
/// </remarks>
internal sealed class VariationSpace
{
    /// <summary>The italic angle in degrees to the right that a <c>slnt</c> axis gets when the request names no other: <c>SyntheticObliqueAngle</c> (chapter 12 section 6.21).</summary>
    public const double DefaultItalicAngle = 12;

    /// <summary>The weight a bold request sets on a <c>wght</c> axis (FR-LYT-331).</summary>
    public const double BoldWeight = 700;

    /// <summary>The smallest weight that counts as bold (chapter 12 section 6.5).</summary>
    public const double MinimumBoldWeight = 600;

    /// <summary>The tag <c>wght</c>.</summary>
    public const uint WeightTag = 0x77676874;

    /// <summary>The tag <c>ital</c>.</summary>
    public const uint ItalicTag = 0x6974616C;

    /// <summary>The tag <c>slnt</c>.</summary>
    public const uint SlantTag = 0x736C6E74;

    private readonly FvarTable _fvar;
    private readonly AvarTable? _avar;
    private readonly VariationAxis[] _axes;
    private readonly NamedInstance[] _instances;
    private readonly string[][] _instanceKeys;
    private readonly string[] _familyKeys;

    private VariationSpace(FvarTable fvar, AvarTable? avar, NameTable? names, StatTable? stat)
    {
        _fvar = fvar;
        _avar = avar;
        _axes = new VariationAxis[fvar.Axes.Count];
        uint[] tags = new uint[_axes.Length];
        for (int i = 0; i < _axes.Length; i++)
        {
            FvarAxis axis = fvar.Axes[i];
            tags[i] = axis.Tag;
            string? name = null;
            names?.TryGetName(axis.NameId, out name);
            _axes[i] = new VariationAxis(i, new OpenTypeTag(axis.Tag), axis.Minimum, axis.Default, axis.Maximum, string.IsNullOrEmpty(name) ? SfntTag.ToText(axis.Tag).TrimEnd() : name, axis.IsHidden);
        }

        var families = new List<string>();
        AddFamily(families, names?.TypographicFamilyName);
        AddFamily(families, names?.FamilyName);
        _familyKeys = [.. families];

        _instances = new NamedInstance[fvar.Instances.Count];
        _instanceKeys = new string[_instances.Length][];
        for (int i = 0; i < _instances.Length; i++)
        {
            FvarInstance record = fvar.Instances[i];
            string? styleName = null;
            names?.TryGetName(record.SubfamilyNameId, out styleName);
            string? statName = names is not null ? stat?.ComposeStyleName(tags, record.Coordinates, names) : null;
            string? postScriptName = null;
            if (record.PostScriptNameId != FvarInstance.NoPostScriptName)
            {
                names?.TryGetName(record.PostScriptNameId, out postScriptName);
            }

            string name = !string.IsNullOrEmpty(styleName) ? styleName : !string.IsNullOrEmpty(statName) ? statName : DescribeLocation(tags, record.Coordinates);
            _instances[i] = new NamedInstance(i, name, string.IsNullOrEmpty(postScriptName) ? null : postScriptName, record.Coordinates, Normalize(record.Coordinates));
            _instanceKeys[i] = MakeKeys(name, statName, postScriptName, _familyKeys);
        }
    }

    /// <summary>Gets the axes in <c>fvar</c> order.</summary>
    public IReadOnlyList<VariationAxis> Axes => _axes;

    /// <summary>Gets the named instances in <c>fvar</c> order.</summary>
    public IReadOnlyList<NamedInstance> NamedInstances => _instances;

    /// <summary>Reads the variation tables of a face.</summary>
    /// <param name="directory">The directory of the face.</param>
    /// <param name="reporter">The reporter.</param>
    /// <param name="names">The <c>name</c> table of the face, or <see langword="null"/>.</param>
    /// <returns>The design space, or <see langword="null"/> when the face has no usable <c>fvar</c> table (a static face).</returns>
    public static VariationSpace? Load(SfntDirectory directory, DiagnosticsReporter reporter, NameTable? names)
    {
        var fvar = FvarTable.Load(directory, reporter);
        if (fvar is null)
        {
            return null;
        }

        AvarTable? avar = null;
        if (TableDiagnostics.TryOpen(directory, AvarTable.AvarTag, reporter, out ReadOnlyMemory<byte> data, out TableDiagnostics diagnostics))
        {
            avar = AvarTable.Parse(data, diagnostics);
            if (avar is not null && avar.AxisCount != fvar.Axes.Count)
            {
                diagnostics.Fault(6, "The avar table is for another number of axes than the fvar table; only the axes both have are mapped.");
            }
        }

        return new VariationSpace(fvar, avar, names, StatTable.Load(directory, reporter));
    }

    /// <summary>Makes the design space from parsed tables.</summary>
    /// <param name="fvar">The <c>fvar</c> table.</param>
    /// <param name="avar">The <c>avar</c> table, or <see langword="null"/>.</param>
    /// <param name="stat">The <c>STAT</c> table, or <see langword="null"/>.</param>
    /// <param name="names">The <c>name</c> table, or <see langword="null"/>.</param>
    /// <returns>The design space.</returns>
    public static VariationSpace Create(FvarTable fvar, AvarTable? avar, StatTable? stat, NameTable? names)
    {
        ArgumentNullException.ThrowIfNull(fvar);
        return new VariationSpace(fvar, avar, names, stat);
    }

    /// <summary>Finds an axis by tag.</summary>
    /// <param name="tag">The tag as a big-endian <c>uint32</c>.</param>
    /// <returns>The index of the first axis with the tag, or -1.</returns>
    public int IndexOf(uint tag)
    {
        return _fvar.IndexOf(tag);
    }

    /// <summary>Normalizes user values: <c>fvar</c> normalization, then the <c>avar</c> maps.</summary>
    /// <param name="userValues">The user value of each axis in <c>fvar</c> order; a missing or not-a-number value is the default of the axis, a value outside the range of its axis is limited to it.</param>
    /// <returns>The location in the design space.</returns>
    public VariationCoordinates Normalize(ReadOnlySpan<double> userValues)
    {
        int count = _axes.Length;
        Span<int> buffer = stackalloc int[FvarTable.MaxAxes];
        Span<int> coordinates = buffer.Slice(0, count);
        for (int i = 0; i < count; i++)
        {
            FvarAxis axis = _fvar.Axes[i];
            double user = i < userValues.Length ? userValues[i] : axis.Default;
            coordinates[i] = (int)Math.Floor((axis.Normalize(user) * VariationCoordinates.One) + 0.5);
        }

        _avar?.Map(coordinates);
        return VariationCoordinates.FromNormalized(coordinates);
    }

    /// <summary>Finds a named instance by style name, family and style name, PostScript name or <c>STAT</c> style name.</summary>
    /// <param name="name">The requested name; case and runs of white space are ignored.</param>
    /// <param name="instance">The first instance in table order that matches, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when an instance matches.</returns>
    public bool TryFindInstance(string name, [NotNullWhen(true)] out NamedInstance? instance)
    {
        ArgumentNullException.ThrowIfNull(name);
        string key = Canonical(name);
        for (int i = 0; i < _instances.Length; i++)
        {
            foreach (string candidate in _instanceKeys[i])
            {
                if (string.Equals(candidate, key, StringComparison.OrdinalIgnoreCase))
                {
                    instance = _instances[i];
                    return true;
                }
            }
        }

        instance = null;
        return false;
    }

    /// <summary>
    /// Chooses the location for a requested name (FR-LYT-330): the instance that <see cref="TryFindInstance"/> finds; the default instance
    /// for an empty name or the family name alone; the default instance and PS1210 when nothing matches.
    /// </summary>
    /// <param name="requested">The requested name: a style name or a family and style name.</param>
    /// <param name="reporter">The reporter for PS1210, or <see langword="null"/> to report nothing.</param>
    /// <param name="coordinates">The location.</param>
    /// <returns><see langword="true"/> when the name selected the default instance or an instance; <see langword="false"/> when it matched nothing.</returns>
    public bool TrySelectByName(string requested, DiagnosticsReporter? reporter, out VariationCoordinates coordinates)
    {
        ArgumentNullException.ThrowIfNull(requested);
        string key = Canonical(requested);
        coordinates = default;
        if (key.Length == 0)
        {
            return true;
        }

        foreach (string family in _familyKeys)
        {
            if (string.Equals(family, key, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        if (TryFindInstance(key, out NamedInstance? instance))
        {
            coordinates = instance.Coordinates;
            return true;
        }

        if (reporter is not null && reporter.IsEnabled(DiagnosticDescriptors.NamedInstanceOfVariableFont))
        {
            reporter.Report(DiagnosticDescriptors.NamedInstanceOfVariableFont, deduplicationKey: "Font.NamedInstance@" + key);
        }

        return false;
    }

    /// <summary>
    /// Sets the axes for a bold or italic request (FR-LYT-331): <c>wght</c> 700 for bold, <c>ital</c> 1 or else <c>slnt</c> to the italic
    /// angle for italic, each limited to the range of its axis, then normalized with <c>avar</c>.
    /// </summary>
    /// <param name="bold"><see langword="true"/> for a bold request.</param>
    /// <param name="italic"><see langword="true"/> for an italic request.</param>
    /// <param name="baseInstance">The instance whose values the request starts from, or <see langword="null"/> for the defaults of the axes.</param>
    /// <param name="italicAngle">The angle in degrees to the right that a <c>slnt</c> axis is set to; its sign is ignored.</param>
    /// <returns>The location and what the axes carried of the request.</returns>
    public StyleRequestResult ForStyle(bool bold, bool italic, NamedInstance? baseInstance = null, double italicAngle = DefaultItalicAngle)
    {
        double[] user = new double[_axes.Length];
        for (int i = 0; i < user.Length; i++)
        {
            user[i] = baseInstance is not null && i < baseInstance.UserCoordinates.Count ? baseInstance.UserCoordinates[i] : _axes[i].Default;
        }

        bool boldApplied = false;
        bool italicApplied = false;
        int weight = bold ? IndexOf(WeightTag) : -1;
        if (weight >= 0)
        {
            user[weight] = Math.Clamp(BoldWeight, _axes[weight].Minimum, _axes[weight].Maximum);
            boldApplied = user[weight] >= MinimumBoldWeight;
        }

        if (italic)
        {
            int ital = IndexOf(ItalicTag);
            if (ital >= 0)
            {
                user[ital] = Math.Clamp(1, _axes[ital].Minimum, _axes[ital].Maximum);
                italicApplied = user[ital] > 0;
            }

            int slant = italicApplied ? -1 : IndexOf(SlantTag);
            if (slant >= 0)
            {
                double angle = double.IsFinite(italicAngle) ? -Math.Abs(italicAngle) : -DefaultItalicAngle;
                user[slant] = Math.Clamp(angle, _axes[slant].Minimum, _axes[slant].Maximum);
                italicApplied = user[slant] < 0;
            }
        }

        return new StyleRequestResult(Normalize(user), boldApplied, italicApplied);
    }

    private static void AddFamily(List<string> families, string? name)
    {
        string key = Canonical(name ?? string.Empty);
        if (key.Length > 0 && !families.Contains(key))
        {
            families.Add(key);
        }
    }

    private static string[] MakeKeys(string style, string? statName, string? postScriptName, string[] families)
    {
        var keys = new List<string> { Canonical(style) };
        foreach (string family in families)
        {
            keys.Add(family + " " + Canonical(style));
        }

        if (!string.IsNullOrEmpty(postScriptName))
        {
            keys.Add(Canonical(postScriptName));
        }

        if (!string.IsNullOrEmpty(statName))
        {
            keys.Add(Canonical(statName));
            foreach (string family in families)
            {
                keys.Add(family + " " + Canonical(statName));
            }
        }

        return [.. keys];
    }

    private static string DescribeLocation(uint[] tags, double[] values)
    {
        var builder = new StringBuilder();
        for (int i = 0; i < tags.Length && i < values.Length; i++)
        {
            if (i > 0)
            {
                builder.Append(' ');
            }

            builder.Append(SfntTag.ToText(tags[i]).TrimEnd()).Append('=').Append(values[i].ToString("0.####", CultureInfo.InvariantCulture));
        }

        return builder.ToString();
    }

    private static string Canonical(string text)
    {
        var builder = new StringBuilder(text.Length);
        bool pendingSpace = false;
        foreach (char c in text)
        {
            if (char.IsWhiteSpace(c))
            {
                pendingSpace = builder.Length > 0;
                continue;
            }

            if (pendingSpace)
            {
                builder.Append(' ');
                pendingSpace = false;
            }

            builder.Append(c);
        }

        return builder.ToString();
    }
}
