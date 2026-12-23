// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Tables;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Transitions;

namespace PowerSharp.Formats.Odf.Timing;

/// <summary>Reads the transition of a page from its drawing-page style and its timing tree into the transition of the slide (FR-ODP-299, FR-ODP-300).</summary>
internal sealed class OdfTransitionReader
{
    private readonly OdfPartContext _part;

    /// <summary>Initializes the reader.</summary>
    /// <param name="part">The part that has the pages.</param>
    /// <exception cref="ArgumentNullException"><paramref name="part"/> is <see langword="null"/>.</exception>
    public OdfTransitionReader(OdfPartContext part)
    {
        ArgumentNullException.ThrowIfNull(part);
        _part = part;
    }

    /// <summary>Reads the transition of a page. A page without one leaves the slide as it is.</summary>
    /// <param name="slide">The slide, which is in the presentation.</param>
    /// <param name="layers">The layers of the style of the page.</param>
    /// <param name="page">The transition of the timing tree of the page, or <see langword="null"/>.</param>
    /// <param name="location">Where the page is, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="slide"/> or <paramref name="layers"/> is <see langword="null"/>.</exception>
    public void Read(Slide slide, OdfStyleLayers layers, SmilPageTransition? page, DiagnosticLocation? location)
    {
        ArgumentNullException.ThrowIfNull(slide);
        ArgumentNullException.ThrowIfNull(layers);
        (TransitionKind Kind, TransitionOptions Options)? found = FindKind(slide, layers, page, location);
        ReadAdvance(slide, layers, location);
        TransitionSound? sound = ReadSound(layers, page, location);
        if (found is not { } known)
        {
            if (sound is not null)
            {
                slide.GetOrCreateTransition().Sound = sound;
            }

            return;
        }

        SlideTransition transition = slide.GetOrCreateTransition();
        transition.Set(known.Kind, known.Options);
        transition.Sound = sound;
        transition.Speed = ReadSpeed(layers, location);
        if (page?.Duration is { } duration && duration > TimeSpan.Zero && duration <= SlideTransition.MaxDuration)
        {
            transition.Duration = duration;
        }
    }

    private static string? Value(OdfStyleLayers layers, OdfNamespace ns, string localName)
    {
        return layers.TryResolve(new OdfPropertySpec(OdfPropertyGroup.DrawingPage, ns, localName), out OdfEmittedValue value) ? value.Value.Trim() : null;
    }

    // smil:type of the style, then its older style name, then the timing tree.
    private (TransitionKind Kind, TransitionOptions Options)? FindKind(Slide slide, OdfStyleLayers layers, SmilPageTransition? page, DiagnosticLocation? location)
    {
        string? type = Value(layers, OdfNamespace.Smil, "type");
        if (!string.IsNullOrEmpty(type))
        {
            return FindSmil(slide, type, Value(layers, OdfNamespace.Smil, "subtype"), Value(layers, OdfNamespace.Smil, "direction") == "reverse", Value(layers, OdfNamespace.Smil, "fadeColor"), location);
        }

        string? style = Value(layers, OdfNamespace.Presentation, "transition-style");
        if (!string.IsNullOrEmpty(style) && style != "none")
        {
            LegacyTransitionRow? row = SlideTransitionTable.FindLegacy(style);
            if (row is null || row.IsApproximated)
            {
                Report(style, location);
                _ = _part.Names.Record(slide, OdfNamespace.Presentation, "transition-style", style);
            }

            return row is null ? null : (row.Kind, row.Options);
        }

        return style is null && !string.IsNullOrEmpty(page?.Type) ? FindSmil(slide, page.Type, page.Subtype, page.IsReverse, page.FadeColor, location) : null;
    }

    private (TransitionKind Kind, TransitionOptions Options)? FindSmil(Slide slide, string type, string? subtype, bool isReverse, string? fadeColor, DiagnosticLocation? location)
    {
        SlideTransitionRow? row = SlideTransitionTable.Find(type, subtype, isReverse, fadeColor?.ToLowerInvariant(), out bool isExact);
        if (!isExact)
        {
            Report(type + "/" + subtype, location);
            _ = _part.Names.Record(slide, OdfNamespace.Smil, "type", type);
            _ = _part.Names.Record(slide, OdfNamespace.Smil, "subtype", subtype);
            _ = _part.Names.Record(slide, OdfNamespace.Smil, "direction", isReverse ? "reverse" : null);
            _ = _part.Names.Record(slide, OdfNamespace.Smil, "fadeColor", fadeColor);
        }

        return row is null ? null : (row.Kind, row.Options);
    }

    private void Report(string name, DiagnosticLocation? location)
    {
        _part.Scope.Diagnostics.Report(DiagnosticDescriptors.TransitionUnknownOrApproximated, location, deduplicationKey: "odf.transition:" + name);
    }

    private TransitionSpeed ReadSpeed(OdfStyleLayers layers, DiagnosticLocation? location)
    {
        switch (Value(layers, OdfNamespace.Presentation, "transition-speed"))
        {
            case "slow":
                return TransitionSpeed.Slow;
            case "fast":
                return TransitionSpeed.Fast;
            case "medium" or null:
                return TransitionSpeed.Medium;
            default:
                OdfValueSupport.ReportInvalid(_part.Scope, "presentation:transition-speed", location);
                return TransitionSpeed.Medium;
        }
    }

    // A page that is shown for a time goes on by itself, and a click still goes on before that: LibreOffice shows and exports it so.
    private void ReadAdvance(Slide slide, OdfStyleLayers layers, DiagnosticLocation? location)
    {
        switch (Value(layers, OdfNamespace.Presentation, "transition-type"))
        {
            case "automatic":
                TimeSpan after = TimeSpan.Zero;
                if (Value(layers, OdfNamespace.Presentation, "duration") is { } text && (!OdfDuration.TryParse(text, out after) || after < TimeSpan.Zero))
                {
                    OdfValueSupport.ReportInvalid(_part.Scope, "presentation:duration", location);
                    after = TimeSpan.Zero;
                }

                SlideTransition transition = slide.GetOrCreateTransition();
                transition.AdvanceAfter = after > SlideTransition.MaxAdvanceAfter ? SlideTransition.MaxAdvanceAfter : after;
                break;
            case "manual" or "semi-automatic" or null:
                break;
            default:
                OdfValueSupport.ReportInvalid(_part.Scope, "presentation:transition-type", location);
                break;
        }
    }

    private TransitionSound? ReadSound(OdfStyleLayers layers, SmilPageTransition? page, DiagnosticLocation? location)
    {
        if (layers.TryResolve(new OdfPropertySpec(OdfPropertyGroup.DrawingPage, OdfNamespace.Presentation, "sound", IsElement: true), out OdfEmittedValue value)
            && value.Style?.FindPropertyChild(OdfPropertyGroup.DrawingPage, OdfNamespace.Presentation, "sound") is { } sound)
        {
            string? href = sound.GetAttribute(OdfNamespace.Xlink, "href");
            if (SmilTimingReader.FindSound(_part, href) is { } audio)
            {
                return new StartTransitionSound(audio.Audio, audio.Name);
            }

            Report("sound:" + href, location);
        }

        return page?.StopsSound == true ? new StopPreviousSound() : null;
    }
}
