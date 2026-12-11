// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp;

/// <summary>
/// The root of the document model: a presentation and everything it owns (spec 01 section 6.1, spec 07 section 3.4).
/// Every <see cref="ModelNode"/> of the tree reaches its presentation through <see cref="ModelNode.Presentation"/>.
/// </summary>
/// <remarks>
/// This is the skeleton the model-node infrastructure (T01.04.01) needs. The entry points (<c>Create</c>,
/// <c>Load</c>, <c>Save</c>), the page collections and the other members of spec 07 section 3.4 are added by the
/// document-model tasks of E07.
/// </remarks>
public sealed class Presentation
{
    /// <summary>Initializes an empty presentation. The public entry points are the static factory methods of E07.</summary>
    internal Presentation()
    {
    }
}
