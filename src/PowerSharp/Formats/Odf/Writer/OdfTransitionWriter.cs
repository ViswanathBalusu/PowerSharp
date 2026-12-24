// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Tables;
using PowerSharp.Formats.Odf.Timing;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Operations;
using PowerSharp.Transitions;

namespace PowerSharp.Formats.Odf.Writer;

/// <summary>The transition of a slide as ODF has it.</summary>
/// <param name="Properties">The properties of the drawing-page style, for <see cref="PageSource.DrawingPageProperties"/>.</param>
/// <param name="Page">What the timing tree has as well, for <see cref="SmilTimingWriter.ForSlide"/>: an exact duration and the end of the sound; or <see langword="null"/>.</param>
internal sealed record OdfSlideTransition(IReadOnlyList<AutomaticStyleProperty> Properties, SmilPageTransition? Page)
{
    /// <summary>Gets the transition of a slide that has none.</summary>
    public static OdfSlideTransition None { get; } = new([], null);
}

/// <summary>Maps the transitions of slides to the properties of their drawing-page styles (FR-ODP-386, table 5.13 in reverse).</summary>
internal sealed class OdfTransitionWriter
{
    private readonly OdfTargetProfile _profile;
    private readonly OperationScope _scope;
    private readonly Func<BlobId, string, string?>? _addSound;

    /// <summary>Initializes a writer for one save.</summary>
    /// <param name="profile">The target profile. It decides whether the subtypes of LibreOffice are written, and receives what is left out.</param>
    /// <param name="scope">The operation scope that receives the diagnostics.</param>
    /// <param name="addSound">Adds the sound of a transition to the package and returns its path, or <see langword="null"/> when sounds are not written.</param>
    /// <exception cref="ArgumentNullException"><paramref name="profile"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    public OdfTransitionWriter(OdfTargetProfile profile, OperationScope scope, Func<BlobId, string, string?>? addSound = null)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(scope);
        _profile = profile;
        _scope = scope;
        Losses = new OdfSaveLosses(scope);
        _addSound = addSound;
    }

    /// <summary>Gets what receives the losses of the save: the diagnostics, unless the save is planned.</summary>
    internal OdfSaveLosses Losses { get; init; }

    /// <summary>Maps the transition that a slide declares.</summary>
    /// <param name="transition">The transition, or <see langword="null"/>.</param>
    /// <returns>The properties and what the timing tree has. What ODF does not have is reported as PS2355 (FR-ODP-411).</returns>
    public OdfSlideTransition Map(SlideTransition? transition)
    {
        if (transition is null)
        {
            return OdfSlideTransition.None;
        }

        var properties = new List<AutomaticStyleProperty>();
        if (transition.AdvanceAfter is { } after)
        {
            Add(properties, OdfNamespace.Presentation, "transition-type", "automatic");
            Add(properties, OdfNamespace.Presentation, "duration", OdfDuration.Format(after));
        }

        if (transition.AdvanceOnClick == false)
        {
            // A click always goes on in ODF.
            Report("advance-on-click");
        }

        // A cut is what a page without a transition does.
        SlideTransitionRow? row = null;
        if (transition.Kind is not TransitionKind.None && transition is not { Kind: TransitionKind.Cut, Options: ThroughBlackOptions { ThroughBlack: false } })
        {
            row = SlideTransitionTable.Find(transition.Kind, transition.Options, _profile.WritesLibreOfficeExtensions, out bool isExact);
            if (!isExact)
            {
                Report(transition.Kind.ToString());
            }

            Add(properties, OdfNamespace.Presentation, "transition-speed", SpeedOf(transition) switch
            {
                TransitionSpeed.Slow => "slow",
                TransitionSpeed.Medium => "medium",
                _ => "fast",
            });
            Add(properties, OdfNamespace.Smil, "type", row.Type);
            Add(properties, OdfNamespace.Smil, "subtype", row.Subtype);
            Add(properties, OdfNamespace.Smil, "direction", row.IsReverse == true ? "reverse" : null);
            Add(properties, OdfNamespace.Smil, "fadeColor", row.FadeColor);
        }

        AddSound(properties, transition.Sound);
        bool stops = transition.Sound is StopPreviousSound;
        SmilPageTransition? page = stops || (row is not null && transition.Duration > TimeSpan.Zero)
            ? new SmilPageTransition(row?.Type, row?.Subtype, row?.IsReverse == true, row?.FadeColor, transition.Duration, stops)
            : null;
        return properties.Count == 0 && page is null ? OdfSlideTransition.None : new OdfSlideTransition(properties, page);
    }

    private static void Add(List<AutomaticStyleProperty> properties, OdfNamespace ns, string localName, string? value)
    {
        if (value is not null)
        {
            properties.Add(new AutomaticStyleProperty(OdfPropertyGroup.DrawingPage, ns, localName, value));
        }
    }

    // Half a second, three quarters and one second are what PowerPoint shows for the three.
    private static TransitionSpeed SpeedOf(SlideTransition transition)
    {
        return transition.Speed ?? (transition.Duration is not { } duration || duration.TotalSeconds <= 0.5 ? TransitionSpeed.Fast
            : duration.TotalSeconds <= 0.75 ? TransitionSpeed.Medium
            : TransitionSpeed.Slow);
    }

    private void AddSound(List<AutomaticStyleProperty> properties, TransitionSound? sound)
    {
        if (sound is not StartTransitionSound start)
        {
            return;
        }

        if (_addSound?.Invoke(start.Audio, start.Name) is not { } path)
        {
            Report("sound");
            return;
        }

        if (start.Loop)
        {
            Report("sound-loop");
        }

        string presentation = OdfNamespaces.UriOf(OdfNamespace.Presentation)!;
        var element = new OdfStyleElement(presentation, "sound", "presentation", [Link("href", path), Link("type", "simple"), Link("show", "new"), Link("actuate", "onRequest")], [], string.Empty);
        properties.Add(new AutomaticStyleProperty(OdfPropertyGroup.DrawingPage, OdfNamespace.Presentation, "sound", string.Empty, Element: element));

        static OdfStyleAttribute Link(string name, string value)
        {
            return new OdfStyleAttribute(OdfNamespace.Xlink, OdfNamespaces.UriOf(OdfNamespace.Xlink)!, name, "xlink", value);
        }
    }

    private void Report(string what)
    {
        Losses.Report(DiagnosticDescriptors.TransitionApproximated2, "odf.transition:" + what);
        _profile.Omit("PS2355", "transition." + what);
    }
}
