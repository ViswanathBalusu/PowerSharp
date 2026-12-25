// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace PowerSharp.Provenance.Jumbf;

/// <summary>
/// An immutable JUMBF box (ISO/IEC 19566-5): either a superbox (<c>jumb</c>) made of a description box and child
/// boxes, or a content box (CBOR, JSON, binary data, ...) with an opaque payload.
/// </summary>
/// <remarks>
/// Payloads are held by reference, not copied. A box returned by <see cref="JumbfReader"/> shares the memory of
/// the input, so the caller must not change that memory while it uses the box.
/// </remarks>
public sealed class JumbfBox
{
    private readonly JumbfBox[] _children;

    private JumbfBox(uint type, ReadOnlyMemory<byte> payload, JumbfDescription? description, JumbfBox[] children)
    {
        Type = type;
        Payload = payload;
        Description = description;
        _children = children;
    }

    /// <summary>Gets the four-character box type as a big-endian 32-bit value; see <see cref="JumbfBoxTypes"/>.</summary>
    public uint Type { get; }

    /// <summary>Gets a value indicating whether this box is a superbox (<c>jumb</c>).</summary>
    public bool IsSuperbox => Type == JumbfBoxTypes.Superbox;

    /// <summary>Gets the payload of a content box; empty for a superbox.</summary>
    public ReadOnlyMemory<byte> Payload { get; }

    /// <summary>Gets the description box content of a superbox, or <see langword="null"/> for a content box.</summary>
    public JumbfDescription? Description { get; }

    /// <summary>
    /// Gets everything after the header of a superbox as it was read, or empty for one that was made here. Other writers choose other headers for the boxes inside, and the hashes and
    /// signatures of their manifests hold only for the bytes that they wrote.
    /// </summary>
    internal ReadOnlyMemory<byte> RawContent { get; private init; }

    /// <summary>Gets whether the writer gives <see cref="RawContent"/> back instead of writing the boxes in its own form.</summary>
    internal bool KeepsBytes { get; private init; }

    /// <summary>Gets the boxes that follow the description box inside a superbox; empty for a content box.</summary>
    public IReadOnlyList<JumbfBox> Children => _children;

    /// <summary>Gets the label of the description box, or <see langword="null"/>.</summary>
    public string? Label => Description?.Label;

    /// <summary>Creates a superbox.</summary>
    /// <param name="description">The description box content.</param>
    /// <param name="children">The content boxes and nested superboxes, in order; may be <see langword="null"/>.</param>
    /// <returns>The new superbox.</returns>
    public static JumbfBox CreateSuperbox(JumbfDescription description, IEnumerable<JumbfBox>? children = null)
    {
        ArgumentNullException.ThrowIfNull(description);
        JumbfBox[] copy = [];
        if (children is not null)
        {
            List<JumbfBox> list = [];
            foreach (JumbfBox child in children)
            {
                ArgumentNullException.ThrowIfNull(child, nameof(children));
                list.Add(child);
            }

            copy = [.. list];
        }

        return new JumbfBox(JumbfBoxTypes.Superbox, ReadOnlyMemory<byte>.Empty, description, copy);
    }

    /// <summary>Creates a content box.</summary>
    /// <param name="type">The box type; it must not be <see cref="JumbfBoxTypes.Superbox"/> or <see cref="JumbfBoxTypes.Description"/>.</param>
    /// <param name="payload">The payload; it is referenced, not copied.</param>
    /// <returns>The new content box.</returns>
    /// <exception cref="ArgumentException"><paramref name="type"/> is a superbox or description box type.</exception>
    public static JumbfBox CreateContent(uint type, ReadOnlyMemory<byte> payload)
    {
        if (type is JumbfBoxTypes.Superbox or JumbfBoxTypes.Description)
        {
            throw new ArgumentException("Use CreateSuperbox for a superbox; a description box is part of its superbox.", nameof(type));
        }

        return new JumbfBox(type, payload, null, []);
    }

    /// <summary>Creates a CBOR content box (<c>cbor</c>).</summary>
    /// <param name="cbor">The CBOR-encoded data; it is referenced, not copied.</param>
    /// <returns>The new box.</returns>
    public static JumbfBox CreateCbor(ReadOnlyMemory<byte> cbor)
    {
        return CreateContent(JumbfBoxTypes.Cbor, cbor);
    }

    /// <summary>Creates a JSON content box (<c>json</c>).</summary>
    /// <param name="utf8Json">The UTF-8 JSON text; it is referenced, not copied.</param>
    /// <returns>The new box.</returns>
    public static JumbfBox CreateJson(ReadOnlyMemory<byte> utf8Json)
    {
        return CreateContent(JumbfBoxTypes.Json, utf8Json);
    }

    /// <summary>Creates a superbox of content type CBOR holding one CBOR box.</summary>
    /// <param name="label">The label of the superbox.</param>
    /// <param name="cbor">The CBOR-encoded data.</param>
    /// <returns>The new superbox.</returns>
    public static JumbfBox CreateCborSuperbox(string label, ReadOnlyMemory<byte> cbor)
    {
        return CreateSuperbox(new JumbfDescription(JumbfContentTypes.Cbor, label), [CreateCbor(cbor)]);
    }

    /// <summary>Creates a superbox of content type JSON holding one JSON box.</summary>
    /// <param name="label">The label of the superbox.</param>
    /// <param name="utf8Json">The UTF-8 JSON text.</param>
    /// <returns>The new superbox.</returns>
    public static JumbfBox CreateJsonSuperbox(string label, ReadOnlyMemory<byte> utf8Json)
    {
        return CreateSuperbox(new JumbfDescription(JumbfContentTypes.Json, label), [CreateJson(utf8Json)]);
    }

    /// <summary>Gets the first child box of the given type.</summary>
    /// <param name="type">The box type to look for.</param>
    /// <param name="child">The first child of that type when found.</param>
    /// <returns><see langword="true"/> when a child of that type exists.</returns>
    public bool TryGetChild(uint type, out JumbfBox child)
    {
        foreach (JumbfBox candidate in _children)
        {
            if (candidate.Type == type)
            {
                child = candidate;
                return true;
            }
        }

        child = this;
        return false;
    }

    /// <summary>Gets the first child superbox whose label equals <paramref name="label"/> (ordinal).</summary>
    /// <param name="label">The label to look for.</param>
    /// <param name="child">The first matching child superbox when found.</param>
    /// <returns><see langword="true"/> when such a child exists.</returns>
    public bool TryGetChildByLabel(string label, out JumbfBox child)
    {
        ArgumentNullException.ThrowIfNull(label);
        foreach (JumbfBox candidate in _children)
        {
            if (candidate.IsSuperbox && string.Equals(candidate.Description?.Label, label, StringComparison.Ordinal))
            {
                child = candidate;
                return true;
            }
        }

        child = this;
        return false;
    }

    /// <inheritdoc/>
    public override string ToString()
    {
        return IsSuperbox
            ? $"jumb [{Description}] {_children.Length.ToString(CultureInfo.InvariantCulture)} child boxes"
            : $"{JumbfBoxTypes.ToText(Type)} {Payload.Length.ToString(CultureInfo.InvariantCulture)} bytes";
    }

    /// <summary>Gives a box that is written with the bytes that were read, and the boxes inside it too.</summary>
    /// <returns>The box; a content box is the same one.</returns>
    internal JumbfBox AsRead()
    {
        return RawContent.IsEmpty ? this : new(Type, Payload, Description, [.. _children.Select(static child => child.AsRead())]) { RawContent = RawContent, KeepsBytes = true };
    }

    /// <summary>Creates a superbox from parts that a reader already validated.</summary>
    internal static JumbfBox FromParsedSuperbox(JumbfDescription description, JumbfBox[] children, ReadOnlyMemory<byte> rawContent)
    {
        return new(JumbfBoxTypes.Superbox, ReadOnlyMemory<byte>.Empty, description, children) { RawContent = rawContent };
    }

    /// <summary>Creates a content box without the type check of the public factory.</summary>
    internal static JumbfBox FromParsedContent(uint type, ReadOnlyMemory<byte> payload)
    {
        return new(type, payload, null, []);
    }
}
