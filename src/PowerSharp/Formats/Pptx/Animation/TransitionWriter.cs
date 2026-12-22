// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Transitions;

namespace PowerSharp.Formats.Pptx.Animation;

/// <summary>
/// Writes a changed <c>p:transition</c>. The element that was read is the start, and only what the model changed is written into it, so that everything the model does not know stays (FR-ANI-310, SR-ANI-181).
/// </summary>
internal static class TransitionWriter
{
    private static readonly XName s_duration = AnimationXml.P14 + "dur";

    /// <summary>Creates the markup of a transition.</summary>
    /// <param name="state">The values.</param>
    /// <param name="addSound">Gives the relationship of an audio.</param>
    /// <returns>The <c>p:transition</c>, the alternate content around it (<see cref="TransitionAlternateContent"/>), or <see langword="null"/> when nothing is declared (SR-ANI-148).</returns>
    public static XElement? Write(TransitionState state, Func<BlobId, string>? addSound)
    {
        XElement element = state.Kept?.Load() ?? new XElement(AnimationXml.P + PptxNames.Transition);
        TransitionState original = state.Kept is null ? TransitionState.Empty : TransitionReader.ReadElement(element, null, null);
        WriteAttributes(element, state, original);
        WriteEffect(element, state, original);
        TransitionSoundMapping.Write(element, state.Sound, addSound);
        AnimationXml.TrimDeclarations(element, forPage: true);
        if (!element.HasElements && !element.Attributes().Any(static attribute => !attribute.IsNamespaceDeclaration))
        {
            return null;
        }

        return TransitionAlternateContent.Apply(element, state);
    }

    // spd, p14:dur, advClick and advTm in the order of PowerPoint, and then the attributes that are not known. A value that could not be read stays until the model has another one.
    private static void WriteAttributes(XElement element, TransitionState state, TransitionState original)
    {
        if (state.Speed != original.Speed)
        {
            element.SetAttributeValue("spd", state.Speed switch { TransitionSpeed.Slow => "slow", TransitionSpeed.Medium => "med", TransitionSpeed.Fast => "fast", _ => null });
        }

        if (state.Duration != original.Duration)
        {
            element.SetAttributeValue(s_duration, Milliseconds(state.Duration));
        }

        if (state.AdvanceOnClick != original.AdvanceOnClick)
        {
            element.SetAttributeValue("advClick", state.AdvanceOnClick switch { true => "1", false => "0", _ => null });
        }

        if (state.AdvanceAfter != original.AdvanceAfter)
        {
            element.SetAttributeValue("advTm", Milliseconds(state.AdvanceAfter));
        }

        XAttribute[] attributes = [.. element.Attributes()];
        element.ReplaceAttributes(attributes.OrderBy(static attribute => RankOf(attribute)));
    }

    private static int RankOf(XAttribute attribute)
    {
        return attribute.IsNamespaceDeclaration ? 0
            : attribute.Name == "spd" ? 1
            : attribute.Name == s_duration ? 2
            : attribute.Name == "advClick" ? 3
            : attribute.Name == "advTm" ? 4
            : 5;
    }

    private static string? Milliseconds(TimeSpan? time)
    {
        return time is { } value ? ((long)value.TotalMilliseconds).ToString(CultureInfo.InvariantCulture) : null;
    }

    private static void WriteEffect(XElement element, TransitionState state, TransitionState original)
    {
        if (state.Kind == TransitionKind.Unknown || (state.Kind == original.Kind && state.Options == original.Options))
        {
            return;
        }

        XElement? effect = TransitionReader.EffectOf(element);
        if (state.Kind == TransitionKind.None)
        {
            effect?.Remove();
            return;
        }

        XName name = TransitionElements.NameOf(state.Kind);
        if (effect is null || effect.Name != name || state.Kind != original.Kind)
        {
            effect?.Remove();
            effect = new XElement(name);
            if (TransitionElements.NamespaceOf(state.Kind) != PptxNames.PresentationMl)
            {
                TransitionAlternateContent.Declare(element, state.Kind);
            }

            element.AddFirst(effect);
        }

        TransitionElements.Write(effect, state.Kind, state.Options);
    }
}

/// <summary>Decides on the alternate content around a transition (SR-ANI-192 to SR-ANI-194, FR-ANI-590, FR-ANI-591).</summary>
internal static class TransitionAlternateContent
{
    private static readonly (string Prefix, string Uri) s_2010 = ("p14", AnimationXml.PowerPoint2010);
    private static readonly (string Prefix, string Uri) s_2012 = ("p15", AnimationXml.PowerPoint2012);
    private static readonly (string Prefix, string Uri) s_2015 = ("p159", AnimationXml.PowerPoint2015);

    /// <summary>Declares the namespace of a kind on an element, so that it has the prefix of PowerPoint.</summary>
    /// <param name="element">The element.</param>
    /// <param name="kind">The kind.</param>
    public static void Declare(XElement element, TransitionKind kind)
    {
        (string prefix, string uri) = OwnRequirement(kind)!.Value;
        element.SetAttributeValue(XNamespace.Xmlns + prefix, uri);
    }

    /// <summary>Puts a transition that ECMA-376 does not know into alternate content with a fallback that it knows.</summary>
    /// <param name="element">The <c>p:transition</c>.</param>
    /// <param name="state">The values.</param>
    /// <returns>The element itself or the block.</returns>
    public static XElement Apply(XElement element, TransitionState state)
    {
        List<(string Prefix, string Uri)> requires = [];
        if (state.Kind == TransitionKind.Unknown)
        {
            foreach (string pair in (state.Kept?.Requires ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                int separator = pair.IndexOf('=', StringComparison.Ordinal);
                requires.Add((pair[..separator], pair[(separator + 1)..]));
            }
        }
        else if (OwnRequirement(state.Kind) is { } own)
        {
            requires.Add(own);
        }

        bool needs2010 = element.Attribute(AnimationXml.P14 + "dur") is not null || state.Kind is >= TransitionKind.FallOver and <= TransitionKind.Morph;
        if (needs2010 && !requires.Any(static pair => pair.Uri == AnimationXml.PowerPoint2010))
        {
            requires.Add(s_2010);
        }

        return requires.Count == 0 ? element : AnimationXml.Wrap(element, requires, CreateFallback(element, state));
    }

    private static (string Prefix, string Uri)? OwnRequirement(TransitionKind kind)
    {
        return kind switch
        {
            <= TransitionKind.Zoom => null,
            <= TransitionKind.WheelReverse => s_2010,
            <= TransitionKind.Origami => s_2012,
            TransitionKind.Morph => s_2015,
            _ => null,
        };
    }

    private static XElement CreateFallback(XElement element, TransitionState state)
    {
        var fallback = new XElement(element);
        fallback.Attributes().Where(static attribute => attribute.IsNamespaceDeclaration || attribute.Name.NamespaceName.Length > 0).Remove();
        fallback.Elements(AnimationXml.P + PptxNames.ExtLst).Remove();
        if (state.Kind == TransitionKind.Unknown || !TransitionFallbacks.IsEcma(state.Kind))
        {
            TransitionReader.EffectOf(fallback)?.Remove();
            fallback.AddFirst(new XElement(TransitionElements.NameOf(TransitionFallbacks.Get(state.Kind))));
        }

        return fallback;
    }
}
