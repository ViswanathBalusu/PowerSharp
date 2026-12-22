// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Themes;

namespace PowerSharp;

// The theme of the master (spec 08 section 3.3, FR-THM-003, FR-THM-100, INV-THM-1).
public sealed partial class SlideMaster
{
    // Created on first use so that a master that is only read from a file pays nothing until its theme is read or set; published with a
    // compare-and-swap so that concurrent readers of an unmodified presentation (FR-ARC-070) see one theme.
    private Theme? _theme;

    /// <summary>
    /// Gets or sets the theme of the master (<c>p:sldMaster</c>'s theme part, FR-THM-100): the colors, fonts and formats of the master, its
    /// layouts and their slides. Every master owns exactly one theme, and themes are never shared between masters (INV-THM-1, FR-THM-003). A
    /// master that was not given one has the theme that <c>new Theme()</c> creates.
    /// </summary>
    /// <remarks>
    /// Setting the property stores a deep copy of the value, which the master owns from then on: later changes to the value do not reach
    /// the master, and the other way round. Read the property to edit the theme the master holds. Setting it to the theme it already holds
    /// changes nothing.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public Theme Theme
    {
        get => Volatile.Read(ref _theme) ?? CreateTheme();
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (ReferenceEquals(value, Volatile.Read(ref _theme)))
            {
                return;
            }

            Theme copy = value.Clone();

            // The images that the copy refers to are taken into this presentation first, so that a failure leaves the master as it was.
            ThemeRelationshipTargets.AttachTheme(HomePresentation, copy);
            _ = SetChild(ref _theme, copy);
        }
    }

    // Creating the theme the master holds for its whole life is not a mutation, so it records nothing.
    private Theme CreateTheme()
    {
        Theme created = Adopt(new Theme());
        return Interlocked.CompareExchange(ref _theme, created, null) ?? created;
    }
}
