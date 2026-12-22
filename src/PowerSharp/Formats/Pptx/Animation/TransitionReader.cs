// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Transitions;

namespace PowerSharp.Formats.Pptx.Animation;

/// <summary>Reads <c>p:transition</c> into its values (SR-ANI-140 to SR-ANI-201).</summary>
internal static class TransitionReader
{
    /// <summary>Reads the transition of a page from the payload that the page keeps of it.</summary>
    /// <param name="page">The page: a slide, a layout or a master.</param>
    /// <param name="findSound">Gives the audio that a relationship of the page leads to, or <see langword="null"/> when it leads to none.</param>
    /// <param name="report">Reports what is wrong with the markup.</param>
    /// <returns>The transition, or <see langword="null"/> when the page has none.</returns>
    public static SlideTransition? Read(SlideBase page, Func<string, BlobId?>? findSound, Action<DiagnosticDescriptor, string>? report)
    {
        if (AnimationXml.Find(page, PptxNames.Transition) is not { } found
            || AnimationXml.Select(found.Payload, found.Xml, PptxNames.Transition, out bool isResolved) is not { } element)
        {
            return null;
        }

        AnimationXml.TrimDeclarations(element, forPage: false);
        TransitionState state = ReadElement(element, findSound, report) with
        {
            Kept = new KeptTransition(element.ToString(System.Xml.Linq.SaveOptions.DisableFormatting), AnimationXml.RequirementsOf(found.Payload, found.Xml)),
        };
        if (!isResolved)
        {
            report?.Invoke(DiagnosticDescriptors.AlternateContentWithNoSupportedChoice, "transition");
            XElement? effect = EffectOf(element);
            state = state with { Kind = TransitionKind.Unknown, Options = new UnknownTransitionOptions(effect?.Name.LocalName ?? PptxNames.Transition, effect?.Name.NamespaceName ?? PptxNames.PresentationMl) };
        }
        else if (state.Kind == TransitionKind.Unknown)
        {
            report?.Invoke(DiagnosticDescriptors.TransitionChildUnknown, "transition");
        }

        var transition = new SlideTransition { Loaded = new LoadedTransition(found.Payload, state) };
        transition.SetState(state);
        return transition;
    }

    /// <summary>Reads the values of a <c>p:transition</c>.</summary>
    /// <param name="element">The element.</param>
    /// <param name="findSound">Gives the audio of a relationship.</param>
    /// <param name="report">Reports what is wrong with the markup.</param>
    /// <returns>The values.</returns>
    public static TransitionState ReadElement(XElement element, Func<string, BlobId?>? findSound, Action<DiagnosticDescriptor, string>? report)
    {
        (TransitionKind kind, TransitionOptions options) = EffectOf(element) is { } effect ? TransitionElements.Read(effect, Invalid) : (TransitionKind.None, TransitionFamilies.None);
        return new TransitionState
        {
            Kind = kind,
            Options = options,
            Speed = ReadSpeed(),
            Duration = ReadTime(AnimationXml.P14 + "dur", SlideTransition.MaxDuration),
            AdvanceOnClick = ReadAdvanceOnClick(),
            AdvanceAfter = ReadTime("advTm", SlideTransition.MaxAdvanceAfter),
            Sound = TransitionSoundMapping.Read(element, findSound, report),
        };

        TransitionSpeed? ReadSpeed()
        {
            if (element.Attribute("spd") is not { } attribute)
            {
                return null;
            }

            switch (attribute.Value.Trim())
            {
                case "slow":
                    return TransitionSpeed.Slow;
                case "med":
                    return TransitionSpeed.Medium;
                case "fast":
                    return TransitionSpeed.Fast;
                default:
                    Invalid(attribute);
                    return null;
            }
        }

        bool? ReadAdvanceOnClick()
        {
            if (element.Attribute("advClick") is not { } attribute)
            {
                return null;
            }

            if (TransitionElements.TryParseBoolean(attribute.Value, out bool value))
            {
                return value;
            }

            Invalid(attribute);
            return null;
        }

        TimeSpan? ReadTime(XName name, TimeSpan maximum)
        {
            if (element.Attribute(name) is not { } attribute)
            {
                return null;
            }

            if (uint.TryParse(attribute.Value, NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite, CultureInfo.InvariantCulture, out uint milliseconds) && milliseconds <= maximum.TotalMilliseconds)
            {
                return TimeSpan.FromMilliseconds(milliseconds);
            }

            Invalid(attribute);
            return null;
        }

        void Invalid(XAttribute attribute)
        {
            report?.Invoke(DiagnosticDescriptors.InvalidAttributeValue, attribute.Parent!.Name.LocalName + "@" + attribute.Name.LocalName);
        }
    }

    /// <summary>Gets the child of a <c>p:transition</c> that names the effect.</summary>
    /// <param name="element">The element.</param>
    /// <returns>The child, or <see langword="null"/> when there is none.</returns>
    public static XElement? EffectOf(XElement element)
    {
        return element.Elements().FirstOrDefault(static child => child.Name != AnimationXml.P + "sndAc" && child.Name != AnimationXml.P + PptxNames.ExtLst);
    }
}

/// <summary>What a transition was read from: while the values are still the same, the payload is written as it was read (SR-ANI-191).</summary>
/// <param name="Payload">The payload of the page.</param>
/// <param name="State">The values that were read.</param>
internal sealed record LoadedTransition(PreservedPayload Payload, TransitionState State);

/// <summary>The <c>p:transition</c> that a transition was read from, which holds what the model does not: an unknown effect, unknown attributes and the extension list.</summary>
/// <param name="Xml">The element, which declares what it needs.</param>
/// <param name="Requires">What the choice around it required (<see cref="AnimationXml.RequirementsOf"/>).</param>
internal sealed record KeptTransition(string Xml, string Requires)
{
    /// <summary>Loads the element.</summary>
    /// <returns>A new element.</returns>
    public XElement Load()
    {
        return AnimationXml.Parse(Xml);
    }

    /// <summary>Gets what a transition of another page can keep: everything but the sound and the extensions that name relationships of this page.</summary>
    /// <returns>The element.</returns>
    public KeptTransition ForAnotherPage()
    {
        XElement element = Load();
        element.Elements().Where(static child => child.Name == AnimationXml.P + "sndAc" || child.DescendantsAndSelf().Attributes().Any(static attribute => attribute.Name.Namespace == AnimationXml.R)).Remove();
        return new KeptTransition(element.ToString(System.Xml.Linq.SaveOptions.DisableFormatting), Requires);
    }
}
