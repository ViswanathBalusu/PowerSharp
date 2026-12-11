// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Graphics.Debug;

/// <summary>
/// Compares two display lists structurally and reports where they first differ (spec 03 section 9, FR-DLS-094).
/// </summary>
/// <remarks>
/// <para>
/// <b>What equal means.</b> Two lists are equal exactly when their canonical texts are identical (docs/formats/psdl-text.md section 1),
/// so the comparison follows the text and not the objects: every <see cref="float"/> counts at the resolution of the text (rounded to a
/// multiple of 1/4096, <c>-0</c> equal to <c>0</c>), resources are compared by their contents and by how the commands use them (a resource
/// may have another ID in the other list; two uses that share one resource in one list must share one in the other), an absent effect stack
/// equals an empty one, and the page description, the page size, the background and the commands in drawing order are compared.
/// Information about how a list was produced is not compared: command bounds, element bounds, <see cref="DisplayList.DroppedCommandCount"/>
/// and resources that no command reaches. A list that the builder made and one that the text reader made from the text of the first are equal.
/// </para>
/// <para>
/// <b>Order.</b> The page description, the size and the background come first, then the commands in drawing order, each in the order of
/// its fields; a command that refers to a sub-list is compared together with the commands of the sub-list, the first time the sub-list is used.
/// The first difference in this order is the one reported.
/// </para>
/// <para>Comparing does not change a list, keeps no state and is safe from any number of threads. It allocates only for what it reports and for the tables of the resources it meets.</para>
/// </remarks>
public static class DisplayListComparer
{
    /// <summary>Finds the first difference between two display lists.</summary>
    /// <param name="left">The first display list.</param>
    /// <param name="right">The second display list.</param>
    /// <returns><see langword="null"/> when the lists are structurally equal; otherwise the first difference, with the scope path of its command and the name of the field.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="left"/> or <paramref name="right"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The resources of a list refer to one another in a chain that is too long or a cycle, which a list made by the builder never does.</exception>
    public static DisplayListDifference? FindFirstDifference(DisplayList left, DisplayList right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        if (ReferenceEquals(left, right))
        {
            return null;
        }

        return new DisplayListComparison(left, right).Run();
    }
}
