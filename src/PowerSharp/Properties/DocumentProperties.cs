// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp;

/// <summary>
/// The document properties of a presentation: the core properties, the extended properties and the custom properties (spec 07
/// section 3.7, FR-DOM-180, FR-DOM-181, FR-DOM-183, FR-DOM-187). A presentation has them as <see cref="Presentation.Properties"/>;
/// a set that is created with <c>new</c> is detached and can be edited and handed to code that takes a set of properties.
/// </summary>
/// <remarks>
/// <see cref="Core"/>, <see cref="Extended"/> and <see cref="Custom"/> exist for the whole life of the set and belong to it.
/// <see cref="ClearBuiltIn"/> resets the core and extended properties and leaves the custom ones; <see cref="Clone"/> copies all three.
/// </remarks>
public sealed class DocumentProperties : ModelNode
{
    /// <summary>Initializes a detached set of properties that declares nothing.</summary>
    public DocumentProperties()
        : this(new CoreProperties(), new ExtendedProperties())
    {
    }

    private DocumentProperties(CoreProperties core, ExtendedProperties extended)
    {
        Core = Adopt(core);
        Extended = Adopt(extended);
        Custom = new CustomPropertyCollection(this);
    }

    /// <summary>Gets the core properties (FR-DOM-180). Never <see langword="null"/>.</summary>
    public CoreProperties Core { get; }

    /// <summary>Gets the extended properties (FR-DOM-181). Never <see langword="null"/>.</summary>
    public ExtendedProperties Extended { get; }

    /// <summary>Gets the custom properties (FR-DOM-183). Never <see langword="null"/>; empty when the presentation has none.</summary>
    public CustomPropertyCollection Custom { get; }

    /// <inheritdoc/>
    internal override string DiagnosticName => "document properties";

    /// <summary>
    /// Resets every core and extended property except the statistics to absent (FR-DOM-187): the core properties, the extended
    /// properties that are not statistics, and the heading pairs and titles of parts. The custom properties are not built in and
    /// stay, and so does content that the model does not understand (<see cref="ModelNode.Preserved"/>). A call that resets nothing
    /// records no mutation; otherwise it records one.
    /// </summary>
    public void ClearBuiltIn()
    {
        bool changed = Core.ResetAll();
        changed |= Extended.ResetBuiltIn();
        if (changed)
        {
            OnChanged(ChangeKind.Property);
        }
    }

    /// <summary>
    /// Creates a detached copy of all three sets, so that editing the copy never changes this one and the other way round
    /// (FR-DOM-187). The custom properties keep their order and identifiers.
    /// </summary>
    /// <returns>The copy, which belongs to no presentation.</returns>
    public DocumentProperties Clone()
    {
        var copy = new DocumentProperties(Core.Clone(), Extended.Clone());
        copy.Custom.CopyFrom(Custom);
        CopyPreserved(this, copy);
        return copy;
    }

    /// <summary>Resets a declared value to absent.</summary>
    /// <typeparam name="T">The type of the value, a reference type or a nullable value type.</typeparam>
    /// <param name="field">The field that holds the value.</param>
    /// <returns><see langword="true"/> when the field held a value.</returns>
    internal static bool Reset<T>(ref T? field)
    {
        if (EqualityComparer<T?>.Default.Equals(field, default))
        {
            return false;
        }

        field = default;
        return true;
    }

    /// <summary>Copies the preserved content of one node to a detached copy of it.</summary>
    /// <param name="source">The node.</param>
    /// <param name="copy">The copy.</param>
    internal static void CopyPreserved(ModelNode source, ModelNode copy)
    {
        PreservedContent? preserved = source.PreservedOrNull;
        if (preserved is { Count: > 0 })
        {
            foreach (PreservedPayload payload in preserved)
            {
                copy.Preserved.Add(payload);
            }
        }
    }

    /// <inheritdoc/>
    /// <remarks>
    /// The custom properties are written to a part of their own and take no place in the sequence of children that the anchors of the
    /// preserved content of this node count, so adding or removing one moves no anchor.
    /// </remarks>
    internal override int PreservedChildBase(object collection)
    {
        return ReferenceEquals(collection, Custom) ? -1 : 0;
    }
}
