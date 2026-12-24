// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Packaging.Opc;
using PowerSharp.Pictures;
using PowerSharp.RichText;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>Holds what the shapes of a chart drawing refer to while they are written and read again as a copy in memory (<see cref="ChartDrawingSource.Copy"/>). Every other identifier is one of the part.</summary>
/// <param name="images">The images of the part.</param>
/// <param name="hyperlinks">The hyperlinks of the part.</param>
/// <param name="map">What a copy in another presentation translates, or <see langword="null"/>.</param>
internal sealed class ChartDrawingCopyHost(IBlipReadHost images, IHyperlinkReadHost hyperlinks, TextCloneMap? map) : IBlipReadHost, IBlipWriteHost, IHyperlinkReadHost, IHyperlinkWriteHost
{
    // Custom shows of a file have small identifiers.
    private const uint FirstShowId = 0x7000_0000;

    private const string FirstPrefix = "powersharp-copy-";

    // A copy of a copy has identifiers of both.
    private readonly string _prefix = images is ChartDrawingCopyHost inner ? "x" + inner._prefix : FirstPrefix;
    private readonly Dictionary<string, Relationship> _relationships = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ImageReference> _images = new(StringComparer.Ordinal);
    private readonly Dictionary<string, HyperlinkSound> _sounds = new(StringComparer.Ordinal);
    private readonly Dictionary<PartName, Slide> _slides = [];
    private readonly List<CustomShow> _shows = [];

    /// <inheritdoc/>
    public bool HasRelationships => images.HasRelationships;

    /// <summary>Tells whether an identifier is one of a copy and not of a part.</summary>
    /// <param name="id">The identifier.</param>
    /// <returns><see langword="true"/> for an identifier that no part has.</returns>
    public static bool IsCopy(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        return id.Contains(FirstPrefix, StringComparison.Ordinal);
    }

    /// <inheritdoc cref="IBlipReadHost.GetRelationship"/>
    public Relationship? GetRelationship(string id)
    {
        return _relationships.TryGetValue(id, out Relationship? own) ? own : images.GetRelationship(id) ?? hyperlinks.GetRelationship(id);
    }

    /// <inheritdoc/>
    public bool TryGetImage(Relationship relationship, out ImageReference image)
    {
        ArgumentNullException.ThrowIfNull(relationship);
        if (!_images.TryGetValue(relationship.Id, out image) && !images.TryGetImage(relationship, out image))
        {
            return false;
        }

        if (map?.Image is not { } translate)
        {
            return true;
        }

        ImageReference? translated = translate(image);
        image = translated.GetValueOrDefault();
        return translated is not null;
    }

    /// <inheritdoc/>
    public Slide? FindSlide(PartName part)
    {
        Slide? slide = _slides.TryGetValue(part, out Slide? own) ? own : hyperlinks.FindSlide(part);
        return slide is null || map?.Target is not { } translate ? slide : translate(slide) as Slide;
    }

    /// <inheritdoc/>
    public CustomShow? FindCustomShow(uint id)
    {
        CustomShow? show = id >= FirstShowId && id - FirstShowId < _shows.Count ? _shows[(int)(id - FirstShowId)] : hyperlinks.FindCustomShow(id);
        return show is null || map?.Target is not { } translate ? show : translate(show) as CustomShow;
    }

    /// <inheritdoc/>
    public bool TryReadAudio(Relationship relationship, out ReadOnlyMemory<byte> wav)
    {
        ArgumentNullException.ThrowIfNull(relationship);
        if (_sounds.TryGetValue(relationship.Id, out HyperlinkSound? sound))
        {
            wav = sound.Data;
            return true;
        }

        return hyperlinks.TryReadAudio(relationship, out wav);
    }

    /// <inheritdoc/>
    public string? AddImageRelationship(ImageReference image, BlipImageRole role)
    {
        string id = Add(RelationshipBlipWriteHost.ImageRelationshipType, null);
        _images.Add(id, image);
        return id;
    }

    /// <inheritdoc/>
    public string AddLinkRelationship(Uri link)
    {
        ArgumentNullException.ThrowIfNull(link);
        return Add(RelationshipBlipWriteHost.ImageRelationshipType, link.OriginalString);
    }

    /// <inheritdoc/>
    public string? KeepUnresolvedRelationship(string id)
    {
        return id;
    }

    /// <inheritdoc/>
    public string? KeepOtherRelationship(Relationship relationship)
    {
        ArgumentNullException.ThrowIfNull(relationship);
        if (GetRelationship(relationship.Id) == relationship)
        {
            return relationship.Id;
        }

        string id = NextId();
        _relationships.Add(id, relationship with { Id = id });
        return id;
    }

    /// <inheritdoc/>
    public string AddExternalRelationship(string target)
    {
        return Add(HyperlinkMapper.HyperlinkRelationshipType, target);
    }

    /// <inheritdoc/>
    public string? AddSlideRelationship(Slide slide)
    {
        string id = Add(HyperlinkMapper.SlideRelationshipType, null);
        _slides.Add(_relationships[id].ResolvedTarget!.Value, slide);
        return id;
    }

    /// <inheritdoc/>
    public uint? GetCustomShowId(CustomShow show)
    {
        _shows.Add(show);
        return FirstShowId + (uint)(_shows.Count - 1);
    }

    /// <inheritdoc/>
    public string AddAudioRelationship(HyperlinkSound sound)
    {
        string id = Add(HyperlinkMapper.AudioRelationshipType, null);
        _sounds.Add(id, sound);
        return id;
    }

    private string Add(string type, string? external)
    {
        string id = NextId();
        var part = PartName.Parse("/copy/" + id + ".bin");
        _relationships.Add(id, external is null ? new Relationship(id, type, part.Value, TargetMode.Internal) { ResolvedTarget = part } : new Relationship(id, type, external, TargetMode.External));
        return id;
    }

    private string NextId()
    {
        return _prefix + _relationships.Count.ToString(CultureInfo.InvariantCulture);
    }
}
