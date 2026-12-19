// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;

namespace PowerSharp.Shapes;

// The declared formatting of a group (spec 10 section 3.3, T10.01.07, IR-FMT-003).
public sealed partial class GroupShape
{
    private GroupFormat? _format;

    /// <summary>
    /// Gets the declared formatting of the group: the fill, effects and 3D scene of <c>p:grpSpPr</c> (IR-FMT-003). Never <see langword="null"/>; the
    /// object belongs to the group for its whole life and declares nothing until a value is assigned.
    /// </summary>
    public GroupFormat Format => GroupFormat.GetOrCreate(this, ref _format);

    /// <summary>Gets the formatting if it was created, without creating it; a writer uses it to leave out an empty <c>p:grpSpPr</c> formatting.</summary>
    internal GroupFormat? FormatOrNull => System.Threading.Volatile.Read(ref _format);
}
