// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;
using PowerSharp.Agent.Refs;

namespace PowerSharp.Agent.Views;

/// <summary>
/// One node of a <see cref="DeckView"/>: an addressable element (the deck, a slide, a shape, a text body, a paragraph, an area element)
/// with its ref and the fields its contributors added (spec 38 section 5.1, FR-AIX-010, FR-AIX-110).
/// </summary>
/// <remarks>
/// <para>
/// Every node carries <see cref="Ref"/>, written first as <c>"ref"</c>. The fields follow in a fixed order that does not depend on the
/// order in which contributors wrote them: value fields before child-node fields, so that deck-level and slide-level data precede the
/// slides and shapes below them (FR-AIX-112); within each group by detail level, then by contributor registration order, then by
/// declaration order in the contributor. The same model, detail level and registration therefore always give the same node.
/// </para>
/// <para>
/// Nodes are made by the describe pipeline only, are immutable and hold no reference to the model, so a view stays valid and safe to
/// share between threads after the presentation changes.
/// </para>
/// </remarks>
[JsonConverter(typeof(DeckViewJsonContext.NodeConverter))]
public sealed class DeckViewNode
{
    private readonly KeyValuePair<DeckViewField, DeckViewValue>[] _fields;

    /// <summary>Creates a node.</summary>
    /// <param name="reference">The canonical ref of the element.</param>
    /// <param name="fields">The fields in writing order; the array is owned by the node.</param>
    internal DeckViewNode(ElementRef reference, KeyValuePair<DeckViewField, DeckViewValue>[] fields)
    {
        Ref = reference;
        _fields = fields;
        Fields = new ReadOnlyCollection<KeyValuePair<DeckViewField, DeckViewValue>>(fields);
    }

    /// <summary>Gets the canonical ref of the element the node describes.</summary>
    public ElementRef Ref { get; }

    /// <summary>Gets the fields in writing order, each with the declaration that produced it.</summary>
    public IReadOnlyList<KeyValuePair<DeckViewField, DeckViewValue>> Fields { get; }

    /// <summary>Gets the value of a field.</summary>
    /// <param name="name">The field name.</param>
    /// <returns>The value.</returns>
    /// <exception cref="KeyNotFoundException">The node has no such field.</exception>
    public DeckViewValue this[string name] => TryGetField(name, out DeckViewValue? value)
        ? value
        : throw new KeyNotFoundException("The DeckView node " + Ref + " has no field \"" + DeckViewField.Sanitize(name ?? string.Empty) + "\".");

    /// <summary>Looks up a field by name.</summary>
    /// <param name="name">The field name.</param>
    /// <param name="value">The value, or <see langword="null"/> when the node has no such field.</param>
    /// <returns><see langword="true"/> when the node has the field.</returns>
    public bool TryGetField(string name, [NotNullWhen(true)] out DeckViewValue? value)
    {
        foreach (KeyValuePair<DeckViewField, DeckViewValue> field in _fields)
        {
            if (string.Equals(field.Key.Name, name, StringComparison.Ordinal))
            {
                value = field.Value;
                return true;
            }
        }

        value = null;
        return false;
    }

    /// <summary>Returns the node as compact JSON, as <see cref="DeckView.ToJson"/> writes it.</summary>
    /// <returns>The JSON text.</returns>
    public override string ToString()
    {
        return DeckViewJsonContext.Write(DeckViewValue.FromNode(this));
    }
}
