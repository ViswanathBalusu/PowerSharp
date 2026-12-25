// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using PowerSharp.AgentInterface.Operations.Animations;
using PowerSharp.Transitions;

namespace PowerSharp.AgentInterface.Lint.Export;

/// <summary>PSL3002: a transition that the target plays as a fade (spec 30 section 12.4, FR-WEB-168).</summary>
internal sealed class UnsupportedTransitionRule : ILintRule
{
    public LintRuleDescriptor Descriptor { get; } = new("PSL3002", LintRuleTarget.Slide);

    public void Check(LintContext context)
    {
        if (!ExportLintSettings.Of(context).Exports(context.Slide) || context.Slide.Transition?.Kind is not { } kind)
        {
            return;
        }

        // The frames of GIF files and image sequences come from the transitions of the renderer, which has all that it knows.
        bool isPlayer = context.Options.Profile?.StartsWith("export:html5", StringComparison.Ordinal) == true;
        if (isPlayer ? IsInPlayer(kind) : kind != TransitionKind.Unknown)
        {
            return;
        }

        var slide = ElementRef.Of(context.Slide);
        context.Report(
            slide,
            "The transition {kind} plays as a fade.",
            [new LintValue("kind", JsonNamingPolicy.CamelCase.ConvertName(kind.ToString()))],
            [new SetTransitionOperation { Slides = ToJson(slide), Kind = "fade" }]);
    }

    /// <summary>Tells whether the player of a page has a transition. It takes one of these for a random one.</summary>
    internal static bool IsInPlayer(TransitionKind kind)
    {
        return kind is TransitionKind.None or TransitionKind.Cut or TransitionKind.Fade or TransitionKind.Push or TransitionKind.Wipe or TransitionKind.Cover or TransitionKind.Pull or TransitionKind.Split
            or TransitionKind.Reveal or TransitionKind.Zoom or TransitionKind.Circle or TransitionKind.Diamond or TransitionKind.Plus or TransitionKind.RandomBar or TransitionKind.Wedge or TransitionKind.Wheel
            or TransitionKind.WheelReverse or TransitionKind.Dissolve or TransitionKind.Random;
    }

    private static JsonElement ToJson(ElementRef slide)
    {
        using var document = JsonDocument.Parse("[\"" + JsonEncodedText.Encode(slide.ToString()) + "\"]");
        return document.RootElement.Clone();
    }
}
