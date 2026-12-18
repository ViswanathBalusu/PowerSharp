// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;

namespace PowerSharp.Shapes;

// The declared formatting of a connector (spec 10 section 3.3, T10.01.07, IR-FMT-003).
public sealed partial class Connector
{
    private ShapeFormat? _format;

    /// <summary>
    /// Gets the declared formatting of the connector: the fill, line, effects and 3D of <c>p:spPr</c> (IR-FMT-003). Never
    /// <see langword="null"/>; the object belongs to the connector for its whole life and declares nothing until a value is assigned.
    /// </summary>
    public ShapeFormat Format => ShapeFormat.GetOrCreate(this, ref _format);

    /// <summary>Gets the formatting if it was created, without creating it; a writer uses it to leave out an empty <c>p:spPr</c> formatting.</summary>
    internal ShapeFormat? FormatOrNull => System.Threading.Volatile.Read(ref _format);
}
