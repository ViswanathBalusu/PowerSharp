// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;

namespace PowerSharp.SmartArt;

/// <summary>A child of a <c>dgm:layoutNode</c>, <c>dgm:forEach</c>, <c>dgm:if</c> or <c>dgm:else</c> of a layout definition (FR-SMA-070).</summary>
/// <remarks>Definitions are immutable.</remarks>
[ModelHierarchy]
[EditorBrowsable(EditorBrowsableState.Advanced)]
public abstract class LayoutElement
{
    private protected LayoutElement()
    {
    }

    /// <summary>Gets the entries of the extension list (<c>dgm:extLst</c>) in the order of the file, also those that PowerSharp does not interpret (FR-SMA-032).</summary>
    public IReadOnlyList<ExtensionPayload> Extensions => SmartArtExtensions.Of(Preservation.Payloads);

    /// <summary>Gets what the element keeps only to be written back.</summary>
    public DefinitionPreservation Preservation { get; internal init; } = DefinitionPreservation.None;
}

/// <summary>What a part of a definition keeps only to be written back: unknown markup and attribute values the model cannot express (FR-SMA-075).</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed class DefinitionPreservation
{
    internal DefinitionPreservation(IEnumerable<PreservedPayload>? payloads = null, IEnumerable<KeyValuePair<string, string>>? rawValues = null)
    {
        Payloads = DefinitionList.Copy(payloads);
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (KeyValuePair<string, string> pair in rawValues ?? [])
        {
            values[pair.Key] = pair.Value;
        }

        RawValues = new ReadOnlyDictionary<string, string>(values);
    }

    /// <summary>Gets the instance that keeps nothing.</summary>
    public static DefinitionPreservation None { get; } = new();

    /// <summary>
    /// Gets the unknown elements, attributes and extension lists in file order. A child anchor counts the known child
    /// elements of the owning element in the order of the file.
    /// </summary>
    public IReadOnlyList<PreservedPayload> Payloads { get; }

    /// <summary>
    /// Gets the values, as written, of the attributes whose value the model holds as <c>Unknown</c> or a default, declared defaults included. The key is
    /// the attribute name, such as <c>op</c>; an attribute of a child element that has no object of its own is <c>element/attribute</c>, such as <c>dir/val</c>.
    /// A writer writes such a value instead of the one of the model.
    /// </summary>
    public IReadOnlyDictionary<string, string> RawValues { get; }

    // The child elements without an object of their own that the file has, such as an empty dgm:catLst.
    internal IReadOnlyList<string> Wrappers { get; init; } = [];
}

// Copies a list so that nothing can change a definition after it is built.
internal static class DefinitionList
{
    internal static IReadOnlyList<T> Copy<T>(IEnumerable<T>? items)
    {
        if (items is null)
        {
            return ReadOnlyCollection<T>.Empty;
        }

        T[] array = [.. items];
        return array.Length == 0 ? ReadOnlyCollection<T>.Empty : Array.AsReadOnly(array);
    }
}
