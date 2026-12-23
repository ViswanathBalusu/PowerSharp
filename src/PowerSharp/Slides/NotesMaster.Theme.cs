// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.SmartArt;
using PowerSharp.Themes;

namespace PowerSharp;

// The theme of the notes master (spec 08 section 3.3, FR-THM-003, FR-THM-100, INV-THM-1).
public sealed partial class NotesMaster
{
    // Created on first use and published with a compare-and-swap; see SlideMaster.Theme.cs.
    private Theme? _theme;

    /// <summary>
    /// Gets or sets the theme of the notes master (FR-THM-100): the colors, fonts and formats of the notes master and of the notes slides.
    /// The notes master owns exactly one theme, which no other master shares (INV-THM-1, FR-THM-003). A notes master that was not given
    /// one has the theme that <c>new Theme()</c> creates.
    /// </summary>
    /// <remarks>
    /// Setting the property stores a deep copy of the value, which the notes master owns from then on: later changes to the value do not
    /// reach the notes master, and the other way round. Read the property to edit the theme the notes master holds. Setting it to the theme
    /// it already holds changes nothing.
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
            FontScheme? old = _theme?.Fonts;
            _ = SetChild(ref _theme, copy);
            SmartArtThemeFonts.OnReplaced(this, old, copy.Fonts);
        }
    }

    // For readers that must not change the model: the getter above creates the theme. ThemeForReading is not stored and must not be edited.
    internal Theme? ThemeOrNull => Volatile.Read(ref _theme);

    internal Theme ThemeForReading => Volatile.Read(ref _theme) ?? new Theme();

    // Creating the theme the notes master holds for its whole life is not a mutation, so it records nothing.
    private Theme CreateTheme()
    {
        Theme created = Adopt(new Theme());
        return Interlocked.CompareExchange(ref _theme, created, null) ?? created;
    }
}
