// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using PowerSharp.Animation;

namespace PowerSharp.AgentInterface.Operations.Animations;

/// <summary>The error codes of the animation and transition operations (spec 20 section 12.3, FR-ANI-929) and their reports.</summary>
internal static class AnimationErrorCodes
{
    public const string UnknownPreset = "PSA2001";
    public const string InvalidSubtype = "PSA2002";
    public const string TargetCannotTake = "PSA2003";
    public const string RangeOutOfBounds = "PSA2004";
    public const string EffectNotFound = "PSA2005";
    public const string TriggerNotFound = "PSA2006";
    public const string InconsistentTiming = "PSA2007";
    public const string UnknownTransition = "PSA2008";
    public const string InvalidTransitionOption = "PSA2009";
    public const string InvalidSound = "PSA2010";
    public const string InvalidPath = "PSA2011";
    public const string NotCanonical = "PSA2012";
    public const string InvalidBookmark = "PSA2013";
    public const string InvalidBehavior = "PSA2014";
    public const string InvalidDestination = "PSA2015";
    public const string NoTransition = "PSA2016";
    public const string UnknownIntent = "PSA2017";

    public static IReadOnlyList<string> Codes { get; } =
    [
        UnknownPreset, InvalidSubtype, TargetCannotTake, RangeOutOfBounds, EffectNotFound, TriggerNotFound, InconsistentTiming, UnknownTransition,
        InvalidTransitionOption, InvalidSound, InvalidPath, NotCanonical, InvalidBookmark, InvalidBehavior, InvalidDestination, NoTransition, UnknownIntent,
    ];

    public static void Report(ValidationContext context, string code, string pointer, string detail, IReadOnlyList<string>? expected = null, string? found = null, string? hint = null, string? target = null)
    {
        context.Report(code, pointer, PsaCodes.Format(code, detail), target, expected, found, hint);
    }

    public static string Say(int value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Resolves an effect ref; a ref that does not name an effect reports PSA2005.</summary>
    public static bool TryEffect(ValidationContext context, string? reference, string pointer, [NotNullWhen(true)] out AnimationEffect? effect)
    {
        effect = null;
        if (reference is not null && ElementRef.TryParse(reference, out ElementRef? parsed) && context.Aliases is var _ && context.Resolver.Resolve(context.Presentation, parsed).Node is AnimationEffect found)
        {
            effect = found;
            return true;
        }

        Report(context, EffectNotFound, pointer, "The ref names no effect.", ["a ref such as slide:256/timing/main/effect:0"], reference,
            "Take the ref of the effect from a full DeckView; indices count from 0.", reference);
        return false;
    }

    /// <summary>Reports a timing tree that the typed API does not edit.</summary>
    public static bool CheckEditable(ValidationContext context, SlideTiming? timing, string pointer)
    {
        if (timing is not { IsReadOnly: true })
        {
            return true;
        }

        Report(context, NotCanonical, pointer, "The animation timing of the slide is not in canonical form.", hint: "Run normalizeTiming on the slide, or set the behaviors with setEffectBehaviors.");
        return false;
    }
}
