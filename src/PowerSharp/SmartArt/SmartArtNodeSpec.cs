// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.SmartArt;

/// <summary>A node to make, with its children (spec 18 section 3.4), as <see cref="SmartArtDiagram.SetNodes"/> takes it.</summary>
/// <param name="Text">
/// The text, in which a line break starts a new paragraph. <see langword="null"/> leaves the text of an existing node as it is and gives a new node none.
/// </param>
/// <param name="Children">The children in order, or <see langword="null"/> for none.</param>
/// <param name="IsAssistant">Whether the node is an assistant.</param>
/// <param name="Key">The key of an existing node that is used again with its model ID and formats, or <see langword="null"/> for a new node.</param>
public sealed partial record SmartArtNodeSpec(string? Text, IReadOnlyList<SmartArtNodeSpec>? Children = null, bool IsAssistant = false, SmartArtNodeKey? Key = null);
