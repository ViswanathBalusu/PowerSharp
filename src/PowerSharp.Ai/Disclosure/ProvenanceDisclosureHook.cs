// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Disclosure;

namespace PowerSharp.Ai;

/// <summary>
/// The hook that marks changes in the presentation itself (spec 40 FR-ENH-163, T40.24.03): it records them with <see cref="AiContentMarking"/> and, when it has
/// <see cref="DisclosureOptions"/>, puts the visible text on the slides.
/// </summary>
/// <param name="visibleText">The visible text, or <see langword="null"/> for none.</param>
public sealed class ProvenanceDisclosureHook(DisclosureOptions? visibleText = null) : IAiDisclosureHook
{
    /// <inheritdoc/>
    public void OnChanged(Presentation presentation, AiChangeSet changeSet)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(changeSet);
        _ = AiContentMarking.Mark(presentation, changeSet);
        if (visibleText is not null)
        {
            _ = DisclosureStamper.Stamp(presentation, visibleText);
        }
    }
}
