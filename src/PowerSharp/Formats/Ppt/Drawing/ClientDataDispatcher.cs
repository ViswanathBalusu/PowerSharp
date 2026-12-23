// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using PowerSharp.Formats.Ppt.Records;

namespace PowerSharp.Formats.Ppt.Drawing;

/// <summary>Receives the children of an <c>OfficeArtClientData</c> container, each by its kind (FR-PPT-149).</summary>
internal interface IPptClientDataHandler
{
    /// <summary>A <c>PlaceholderAtom</c>.</summary>
    /// <param name="placeholder">The fields.</param>
    void OnPlaceholder(PptPlaceholderAtom placeholder);

    /// <summary>A <c>RecolorInfoAtom</c>.</summary>
    /// <param name="record">The record.</param>
    void OnRecolor(in RecordEntry record);

    /// <summary>An <c>ExObjRefAtom</c>.</summary>
    /// <param name="externalObjectId">The <c>exObjIdRef</c>.</param>
    void OnExternalObject(uint externalObjectId);

    /// <summary>An <c>AnimationInfoContainer</c>.</summary>
    /// <param name="record">The record.</param>
    void OnAnimation(in RecordEntry record);

    /// <summary>A <c>MouseClickInteractiveInfoContainer</c> or <c>MouseOverInteractiveInfoContainer</c>.</summary>
    /// <param name="record">The record.</param>
    /// <param name="isHover">Whether it is the one for mouse over.</param>
    void OnInteractive(in RecordEntry record, bool isHover);

    /// <summary>A <c>ShapeFlagsAtom</c> or a <c>ShapeFlags10Atom</c>.</summary>
    /// <param name="flags">The byte of flags.</param>
    /// <param name="isVersion10">Whether it is the <c>ShapeFlags10Atom</c>.</param>
    void OnFlags(byte flags, bool isVersion10);

    /// <summary>A round-trip atom of the shape.</summary>
    /// <param name="record">The record.</param>
    void OnRoundTrip(in RecordEntry record);

    /// <summary>The <c>ShapeProgsTagContainer</c>.</summary>
    /// <param name="record">The record.</param>
    void OnTags(in RecordEntry record);

    /// <summary>A record that no reader knows; it is preserved.</summary>
    /// <param name="record">The record.</param>
    void OnUnknown(in RecordEntry record);
}

/// <summary>Walks the client data of a shape and hands each child to its handler (FR-PPT-149, T22.08.04).</summary>
internal static class ClientDataDispatcher
{
    private const int PlaceholderAtomLength = 8;
    private const ushort HoverInstance = 1;

    /// <summary>Dispatches the children of the container.</summary>
    /// <param name="reader">The reader of the stream.</param>
    /// <param name="clientData">The <c>OfficeArtClientData</c>.</param>
    /// <param name="handler">Receives the children in the order of the file.</param>
    internal static void Dispatch(RecordReader reader, in RecordEntry clientData, IPptClientDataHandler handler)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(handler);
        foreach (RecordEntry child in reader.Children(clientData))
        {
            switch ((RecordType)child.Header.Type)
            {
                case RecordType.PlaceholderAtom:
                    if (TryRead(reader, child, PlaceholderAtomLength, out ulong placeholder))
                    {
                        handler.OnPlaceholder(new PptPlaceholderAtom((int)(uint)placeholder, (byte)(placeholder >> 32), (byte)(placeholder >> 40)));
                    }

                    break;
                case RecordType.ExternalObjectRefAtom:
                    if (TryRead(reader, child, sizeof(uint), out ulong externalObject))
                    {
                        handler.OnExternalObject((uint)externalObject);
                    }

                    break;
                case RecordType.ShapeAtom:
                case RecordType.ShapeFlags10Atom:
                    if (TryRead(reader, child, 1, out ulong flags))
                    {
                        handler.OnFlags((byte)flags, (RecordType)child.Header.Type == RecordType.ShapeFlags10Atom);
                    }

                    break;
                case RecordType.RecolorInfoAtom:
                    handler.OnRecolor(child);
                    break;
                case RecordType.AnimationInfo:
                    handler.OnAnimation(child);
                    break;
                case RecordType.InteractiveInfo:
                    handler.OnInteractive(child, child.Header.Instance == HoverInstance);
                    break;
                case RecordType.RoundTripNewPlaceholderId12Atom:
                case RecordType.RoundTripShapeId12Atom:
                case RecordType.RoundTripHFPlaceholder12Atom:
                case RecordType.RoundTripShapeCheckSumForCL12Atom:
                    handler.OnRoundTrip(child);
                    break;
                case RecordType.ProgTags:
                    handler.OnTags(child);
                    break;
                default:
                    handler.OnUnknown(child);
                    break;
            }
        }
    }

    // The first bytes of an atom, little endian; a shorter record is reported by the reader with PS2204 and skipped.
    private static bool TryRead(RecordReader reader, in RecordEntry record, int length, out ulong value)
    {
        value = 0;
        if (!reader.TryGetBody(record, length, out ReadOnlySequence<byte> body))
        {
            return false;
        }

        Span<byte> bytes = stackalloc byte[sizeof(ulong)];
        bytes.Clear();
        body.Slice(0, length).CopyTo(bytes);
        value = BinaryPrimitives.ReadUInt64LittleEndian(bytes);
        return true;
    }
}

/// <summary>
/// The client data of one shape, sorted by kind. Later readers take from here what they map: the placeholder, the external object, the
/// animation, the actions, the round-trip atoms and the tags.
/// </summary>
internal sealed class PptClientData : IPptClientDataHandler
{
    private const byte PhotoAlbumPictureFlag = 0x04;

    private List<RecordEntry>? _roundTrip;
    private List<RecordEntry>? _unknown;

    /// <summary>The placeholder atom; a <c>placementId</c> of 0 is no placeholder.</summary>
    internal PptPlaceholderAtom? Placeholder { get; private set; }

    /// <summary>Whether the shape takes part in the placeholder inheritance (FR-PPT-140).</summary>
    internal bool IsPlaceholder => Placeholder is { PlacementId: not 0 };

    /// <summary>The <c>RecolorInfoAtom</c>.</summary>
    internal RecordEntry? Recolor { get; private set; }

    /// <summary>The identifier of the external object that the shape shows.</summary>
    internal uint? ExternalObjectId { get; private set; }

    /// <summary>The <c>AnimationInfoContainer</c>.</summary>
    internal RecordEntry? Animation { get; private set; }

    /// <summary>The interactive info for a click.</summary>
    internal RecordEntry? Click { get; private set; }

    /// <summary>The interactive info for mouse over.</summary>
    internal RecordEntry? Hover { get; private set; }

    /// <summary>The <c>ShapeProgsTagContainer</c>.</summary>
    internal RecordEntry? Tags { get; private set; }

    /// <summary>Whether <c>ShapeFlags10Atom</c> marks a picture of a photo album.</summary>
    internal bool IsPhoto { get; private set; }

    /// <summary>The round-trip atoms in the order of the file.</summary>
    internal IReadOnlyList<RecordEntry> RoundTrip => _roundTrip ?? [];

    /// <summary>The records that no reader knows.</summary>
    internal IReadOnlyList<RecordEntry> Unknown => _unknown ?? [];

    /// <summary>Reads the client data of a shape.</summary>
    /// <param name="reader">The reader of the stream.</param>
    /// <param name="clientData">The container, or <see langword="null"/>.</param>
    /// <returns>The sorted children.</returns>
    internal static PptClientData Read(RecordReader reader, RecordEntry? clientData)
    {
        var data = new PptClientData();
        if (clientData is RecordEntry container)
        {
            ClientDataDispatcher.Dispatch(reader, container, data);
        }

        return data;
    }

    /// <inheritdoc />
    public void OnPlaceholder(PptPlaceholderAtom placeholder)
    {
        Placeholder ??= placeholder;
    }

    /// <inheritdoc />
    public void OnRecolor(in RecordEntry record)
    {
        Recolor ??= record;
    }

    /// <inheritdoc />
    public void OnExternalObject(uint externalObjectId)
    {
        ExternalObjectId ??= externalObjectId;
    }

    /// <inheritdoc />
    public void OnAnimation(in RecordEntry record)
    {
        Animation ??= record;
    }

    /// <inheritdoc />
    public void OnInteractive(in RecordEntry record, bool isHover)
    {
        if (isHover)
        {
            Hover ??= record;
        }
        else
        {
            Click ??= record;
        }
    }

    /// <inheritdoc />
    public void OnFlags(byte flags, bool isVersion10)
    {
        IsPhoto |= isVersion10 && (flags & PhotoAlbumPictureFlag) != 0;
    }

    /// <inheritdoc />
    public void OnRoundTrip(in RecordEntry record)
    {
        (_roundTrip ??= []).Add(record);
    }

    /// <inheritdoc />
    public void OnTags(in RecordEntry record)
    {
        Tags ??= record;
    }

    /// <inheritdoc />
    public void OnUnknown(in RecordEntry record)
    {
        (_unknown ??= []).Add(record);
    }
}
