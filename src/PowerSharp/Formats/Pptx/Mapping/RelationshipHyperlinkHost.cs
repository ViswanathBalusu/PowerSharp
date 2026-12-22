// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Packaging.Opc;
using PowerSharp.Vba;

namespace PowerSharp.Formats.Pptx.Mapping;

/// <summary>
/// What a <see cref="RelationshipHyperlinkHost"/> needs to know about the rest of the package and the model: which slide a part holds and the other way
/// round, which custom shows exist, and where the data of a sound is read from and written to. A member that is <see langword="null"/> means that the
/// part reader or writer has no such thing, as in a part of a test: slide links then do not resolve, and a sound cannot be read.
/// </summary>
internal sealed class HyperlinkPartBindings
{
    /// <summary>Gets the slide that a part holds, or <see langword="null"/> when it holds none.</summary>
    public Func<PartName, Slide?>? SlideOfPart { get; init; }

    /// <summary>Gets the part that a save writes a slide to, or <see langword="null"/> when the save does not write the slide.</summary>
    public Func<Slide, PartName?>? PartOfSlide { get; init; }

    /// <summary>Gets the custom show with an identifier, or <see langword="null"/> when there is none.</summary>
    public Func<uint, CustomShow?>? CustomShowById { get; init; }

    /// <summary>Gets whether a save writes a custom show; <see langword="null"/> when every custom show is written.</summary>
    public Func<CustomShow, bool>? IsCustomShowWritten { get; init; }

    /// <summary>Gets the data of an audio part, or <see langword="null"/> when the part does not exist or has none. It sizes the read against the limits of the operation.</summary>
    public Func<PartName, ReadOnlyMemory<byte>?>? ReadAudio { get; init; }

    /// <summary>Gets the part that holds the data of a sound, which the function creates when the package has none for it yet.</summary>
    public Func<HyperlinkSound, PartName>? AddAudio { get; init; }

    /// <summary>Gets the cleanup of the macro links of a save that drops the VBA project, or <see langword="null"/> when the save keeps them.</summary>
    public MacroHyperlinkCleanup? MacroCleanup { get; init; }
}

/// <summary>
/// The hyperlink host of one part, over the relationships of that part (<see cref="RelationshipCollection"/>) and the bindings to the rest of the package
/// (spec 21 section 6.1, SR-DOM-081, SR-DOM-083). Reading looks relationships up by identifier. Writing adds a relationship of the right type and mode, or
/// finds the one that an earlier link of the part added for the same target, so that links to one target share an identifier and the part is deterministic.
/// </summary>
/// <remarks>
/// A URL, a file, a presentation or a program is an external hyperlink relationship (<see cref="HyperlinkMapper.HyperlinkRelationshipType"/>,
/// <c>TargetMode="External"</c>), a slide an internal slide relationship, a sound an internal audio relationship. The relationship types are the Transitional
/// ones; the layer that writes a Strict package translates them (SR-PPTX-004). A host belongs to one part and one thread.
/// </remarks>
internal sealed class RelationshipHyperlinkHost : IHyperlinkReadHost, IHyperlinkWriteHost
{
    private readonly RelationshipCollection _relationships;
    private readonly HyperlinkPartBindings _bindings;

    /// <summary>Initializes the host of one part.</summary>
    /// <param name="relationships">The relationships of the part that holds the hyperlinks.</param>
    /// <param name="bindings">The bindings to the rest of the package and the model, or <see langword="null"/> for none.</param>
    /// <exception cref="ArgumentNullException"><paramref name="relationships"/> is <see langword="null"/>.</exception>
    public RelationshipHyperlinkHost(RelationshipCollection relationships, HyperlinkPartBindings? bindings = null)
    {
        ArgumentNullException.ThrowIfNull(relationships);
        _relationships = relationships;
        _bindings = bindings ?? new HyperlinkPartBindings();
    }

    /// <inheritdoc/>
    public Relationship? GetRelationship(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        return _relationships.GetById(id);
    }

    /// <inheritdoc/>
    public Slide? FindSlide(PartName part)
    {
        return _bindings.SlideOfPart?.Invoke(part);
    }

    /// <inheritdoc/>
    public CustomShow? FindCustomShow(uint id)
    {
        return _bindings.CustomShowById?.Invoke(id);
    }

    /// <inheritdoc/>
    public bool TryReadAudio(Relationship relationship, out ReadOnlyMemory<byte> wav)
    {
        ArgumentNullException.ThrowIfNull(relationship);
        wav = default;
        if (relationship.TargetMode != TargetMode.Internal || relationship.ResolvedTarget is not { } part)
        {
            return false;
        }

        ReadOnlyMemory<byte>? data = _bindings.ReadAudio?.Invoke(part);
        if (data is not { IsEmpty: false } found)
        {
            return false;
        }

        wav = found;
        return true;
    }

    /// <inheritdoc/>
    public string AddExternalRelationship(string target)
    {
        ArgumentNullException.ThrowIfNull(target);
        foreach (Relationship existing in _relationships.GetByType(HyperlinkMapper.HyperlinkRelationshipType))
        {
            if (existing.TargetMode == TargetMode.External && string.Equals(existing.Target, target, StringComparison.Ordinal))
            {
                return existing.Id;
            }
        }

        return _relationships.Add(HyperlinkMapper.HyperlinkRelationshipType, target, TargetMode.External).Id;
    }

    /// <inheritdoc/>
    public string? AddSlideRelationship(Slide slide)
    {
        ArgumentNullException.ThrowIfNull(slide);
        return _bindings.PartOfSlide?.Invoke(slide) is { } part ? AddInternal(HyperlinkMapper.SlideRelationshipType, part) : null;
    }

    /// <inheritdoc/>
    public uint? GetCustomShowId(CustomShow show)
    {
        ArgumentNullException.ThrowIfNull(show);
        return _bindings.IsCustomShowWritten is { } written && !written(show) ? null : show.Id;
    }

    /// <inheritdoc/>
    public MacroHyperlinkCleanup? MacroCleanup => _bindings.MacroCleanup;

    /// <inheritdoc/>
    public string AddAudioRelationship(HyperlinkSound sound)
    {
        ArgumentNullException.ThrowIfNull(sound);
        if (_bindings.AddAudio is not { } add)
        {
            throw new InvalidOperationException("The host has no binding that stores the data of a sound.");
        }

        return AddInternal(HyperlinkMapper.AudioRelationshipType, add(sound));
    }

    private string AddInternal(string type, PartName part)
    {
        foreach (Relationship existing in _relationships.GetByType(type))
        {
            if (existing.TargetMode == TargetMode.Internal && existing.ResolvedTarget == part)
            {
                return existing.Id;
            }
        }

        return _relationships.AddInternal(type, part).Id;
    }
}
