// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Themes;

namespace PowerSharp;

/// <content>Applying the design of another presentation.</content>
public sealed partial class Presentation
{
    /// <summary>
    /// Replaces the slide masters and layouts with those of <paramref name="template"/> (FR-THM-163): the masters come with their layouts and themes, each slide takes
    /// the new layout of the same type and name, else of the same type, else the first one, its content stays, and the old masters that are not preserved go.
    /// </summary>
    /// <param name="template">The presentation whose design is taken; it does not change.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <exception cref="ArgumentNullException"><paramref name="template"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="template"/> is this presentation, or has no slide layout.</exception>
    public void ApplyDesign(Presentation template, ApplyDesignOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(template);
        if (ReferenceEquals(template, this) || !template.Masters.Any(static master => master.Layouts.Count > 0))
        {
            throw new ArgumentException("The template is another presentation with a slide master that has layouts.", nameof(template));
        }

        DesignApplier.Apply(this, template, options ?? new ApplyDesignOptions());
    }
}
