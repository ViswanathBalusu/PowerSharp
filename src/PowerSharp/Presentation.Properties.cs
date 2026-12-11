// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Threading;

namespace PowerSharp;

// The document properties of the presentation (spec 07 section 3.7, T07.05.01). They exist for the whole life of the
// presentation but are created when they are first read: creating a node that is attached to its owner is not a mutation.
public sealed partial class Presentation
{
    private DocumentProperties? _properties;

    /// <summary>
    /// Gets the document properties: core, extended and custom (FR-DOM-180, FR-DOM-181). Never <see langword="null"/>; the
    /// presentation owns them for its whole life.
    /// </summary>
    public DocumentProperties Properties => Volatile.Read(ref _properties) ?? CreateOwned(ref _properties, new DocumentProperties());
}
