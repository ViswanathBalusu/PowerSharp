// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Formatting;

public sealed partial class ShapeFormat
{
    /// <summary>
    /// Changes members of the declared line: <paramref name="update"/> receives the declared line, or a line that declares nothing when the shape has none, and returns the line to declare, for example
    /// <c>format.UpdateLine(line =&gt; line with { Width = Length.FromPoints(2) })</c>.
    /// </summary>
    /// <param name="update">Gives the new line. It sees declared values only, not inherited ones.</param>
    /// <remarks>It is the assignment of <see cref="Line"/>: one mutation, and none when the line is equal. When <paramref name="update"/> throws, nothing changes.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="update"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="update"/> returned <see langword="null"/>; assign <see langword="null"/> to <see cref="Line"/> to remove the line.</exception>
    public void UpdateLine(Func<LineProperties, LineProperties> update)
    {
        ArgumentNullException.ThrowIfNull(update);
        Line = update(_line ?? new LineProperties())
            ?? throw new InvalidOperationException("The update of the line returned null; assign null to Line to remove the declared line.");
    }
}
