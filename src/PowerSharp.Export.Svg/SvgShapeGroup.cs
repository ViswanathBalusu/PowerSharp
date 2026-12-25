// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Xml;
using PowerSharp.AgentInterface;

namespace PowerSharp.Export.Svg;

/// <summary>
/// The shape group that the page emitter is about to write, as the formatting callbacks of spec 29 FR-SVG-086 see it: the ref of the
/// shape, the ID that the group would get, and the attributes that a callback adds. The callbacks of T29.11.01 wrap this type in their
/// public contexts.
/// </summary>
/// <remarks>
/// <para>
/// <b>ID.</b> <see cref="Id"/> starts as the deterministic ID <c>{prefix}s{slideId}-{shapeId}</c> (FR-SVG-015). The setter accepts valid XML names only and throws
/// <see cref="ArgumentException"/> otherwise (FR-SVG-016); whether the value is unique in the document is decided by the page emitter,
/// which suffixes a collision with <c>-2</c>, <c>-3</c>, … and reports <c>PS2902</c>.
/// </para>
/// <para>
/// <b>Attributes.</b> <see cref="SetAttribute"/> takes <c>class</c>, <c>role</c>, <c>aria-label</c>, <c>aria-hidden</c> and <c>data-*</c> and
/// refuses every other name, so that no event attribute, link or style can reach the output through a callback (FR-SVG-089); the
/// opt-in event attributes have their own path, <see cref="SetEventHandler"/> (T29.11.02). Setting a name again replaces its value and keeps its place. The
/// attributes are written after <c>id</c> and <c>data-ref</c> in the order in which they were first set.
/// </para>
/// </remarks>
internal sealed class SvgShapeGroup
{
    private static readonly KeyValuePair<SvgEvent, string>[] s_noHandlers = [];

    private readonly List<KeyValuePair<string, string>> _attributes = [];

    private List<KeyValuePair<SvgEvent, string>>? _handlers;

    private string _id;

    /// <summary>Initializes a group.</summary>
    /// <param name="reference">The ref of the shape.</param>
    /// <param name="generatedId">The deterministic ID of the group.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public SvgShapeGroup(ElementRef reference, string generatedId)
    {
        ArgumentNullException.ThrowIfNull(reference);
        ArgumentNullException.ThrowIfNull(generatedId);
        Ref = reference;
        GeneratedId = generatedId;
        _id = generatedId;
    }

    /// <summary>Gets the ref of the shape: <c>slide:257/shape:4</c>.</summary>
    public ElementRef Ref { get; }

    /// <summary>Gets the deterministic ID that the group gets when no callback sets one.</summary>
    public string GeneratedId { get; }

    /// <summary>Gets a value that says whether a callback set <see cref="Id"/>.</summary>
    public bool IdAssigned { get; private set; }

    /// <summary>Gets or sets the ID of the group; a valid XML name without a colon.</summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The value is not a valid XML name (FR-SVG-016).</exception>
    public string Id
    {
        get => _id;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (!IsXmlName(value))
            {
                throw new ArgumentException("An ID is a valid XML name without a colon.", nameof(value));
            }

            _id = value;
            IdAssigned = true;
        }
    }

    /// <summary>Gets the attributes that were set, in the order of their first use.</summary>
    public IReadOnlyList<KeyValuePair<string, string>> Attributes => _attributes;

    /// <summary>Sets an attribute of the group.</summary>
    /// <param name="name"><c>class</c>, <c>role</c>, <c>aria-label</c>, <c>aria-hidden</c> or <c>data-</c> followed by a name of lower-case letters, digits and <c>-</c>.</param>
    /// <param name="value">The value, not yet escaped.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="name"/> is not one of the attributes that a callback may set, or is <c>data-ref</c>, which the emitter writes.</exception>
    public void SetAttribute(string name, string value)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(value);
        if (!IsAllowedAttribute(name))
        {
            throw new ArgumentException("A callback may set class, role, aria-label, aria-hidden and data-* attributes only.", nameof(name));
        }

        for (int i = 0; i < _attributes.Count; i++)
        {
            if (string.Equals(_attributes[i].Key, name, StringComparison.Ordinal))
            {
                _attributes[i] = new KeyValuePair<string, string>(name, value);
                return;
            }
        }

        _attributes.Add(new KeyValuePair<string, string>(name, value));
    }

    /// <summary>Gets the event handlers that were set, in the order of their first use; empty unless a callback called <see cref="SetEventHandler"/>.</summary>
    public IReadOnlyList<KeyValuePair<SvgEvent, string>> EventHandlers => _handlers ?? (IReadOnlyList<KeyValuePair<SvgEvent, string>>)s_noHandlers;

    /// <summary>
    /// Sets the handler of an event (FR-SVG-088). Handlers are kept apart from <see cref="Attributes"/> and are written by <see cref="SvgEventAttributes"/> only, when the
    /// export allows event attributes (FR-SVG-089). Setting an event again replaces its script and keeps its place.
    /// </summary>
    /// <param name="svgEvent">The event.</param>
    /// <param name="script">The script, not yet escaped; at most 16 KiB of UTF-8.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="svgEvent"/> is not one of the 19 events.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="script"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="script"/> is longer than 16 KiB.</exception>
    public void SetEventHandler(SvgEvent svgEvent, string script)
    {
        SvgEventAttributes.ValidateHandler(svgEvent, script);
        _handlers ??= [];
        for (int i = 0; i < _handlers.Count; i++)
        {
            if (_handlers[i].Key == svgEvent)
            {
                _handlers[i] = new KeyValuePair<SvgEvent, string>(svgEvent, script);
                return;
            }
        }

        _handlers.Add(new KeyValuePair<SvgEvent, string>(svgEvent, script));
    }

    private static bool IsAllowedAttribute(string name)
    {
        if (name is "class" or "role" or "aria-label" or "aria-hidden")
        {
            return true;
        }

        const string DataPrefix = "data-";
        if (!name.StartsWith(DataPrefix, StringComparison.Ordinal) || name.Length == DataPrefix.Length)
        {
            return false;
        }

        // data-<name>, the name being ^[a-z][a-z0-9-]*$ (FR-SVG-087); data-ref is the emitter's own (FR-SVG-015).
        ReadOnlySpan<char> rest = name.AsSpan(DataPrefix.Length);
        if (rest[0] is < 'a' or > 'z' || name == "data-ref")
        {
            return false;
        }

        foreach (char c in rest)
        {
            if (c is not ((>= 'a' and <= 'z') or (>= '0' and <= '9') or '-'))
            {
                return false;
            }
        }

        return true;
    }

    // An NCName: an XML name without a colon, which is what an ID attribute holds.
    internal static bool IsXmlName(string name)
    {
        if (name.Length == 0 || !XmlConvert.IsStartNCNameChar(name[0]))
        {
            return false;
        }

        for (int i = 1; i < name.Length; i++)
        {
            if (!XmlConvert.IsNCNameChar(name[i]))
            {
                return false;
            }
        }

        return true;
    }
}
