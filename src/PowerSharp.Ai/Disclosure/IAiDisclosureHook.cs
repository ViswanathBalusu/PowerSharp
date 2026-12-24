// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Disclosure;

namespace PowerSharp.Ai;

/// <summary>
/// Is told of everything that a model-powered feature changed, so that a host can mark it (spec 39 FR-AIS-207, T39.15.02). <see cref="ProvenanceDisclosureHook"/> writes the
/// marks of chapter 40 into the presentation.
/// </summary>
public interface IAiDisclosureHook
{
    /// <summary>
    /// Is called once for each change set, after the changes and in the same transaction. What the method changes is undone with them, and an exception that it throws undoes all of
    /// them and ends the feature.
    /// </summary>
    /// <param name="presentation">The presentation with the changes.</param>
    /// <param name="changeSet">What was changed, by which feature and model, and when.</param>
    void OnChanged(Presentation presentation, AiChangeSet changeSet);
}
