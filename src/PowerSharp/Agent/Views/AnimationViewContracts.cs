// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.AgentInterface.Views;

/// <summary>
/// The fields that animations and transitions add to a DeckView (spec 20 section 12.1). Sound names and bookmarks come from the file, so the
/// field that holds them is marked as document text and their members hold them as text values (FR-ANI-902).
/// </summary>
internal static class AnimationViewContracts
{
    public const string Transition = "transition";

    public const string EffectCount = "effectCount";

    public const string Animation = "animation";

    public const string Canonical = "timingCanonical";

    public const string AppearsAtStep = "appearsAtStep";

    public const string HiddenAtStep = "hiddenAtStep";

    public static DeckViewField TransitionField { get; } = new(Transition, DetailLevel.Outline, DeckViewFieldKind.DocumentText);

    public static DeckViewField EffectCountField { get; } = new(EffectCount, DetailLevel.Outline);

    public static DeckViewField AnimationField { get; } = new(Animation, DetailLevel.Full, DeckViewFieldKind.DocumentText);

    public static DeckViewField CanonicalField { get; } = new(Canonical, DetailLevel.Full);

    public static DeckViewField AppearsAtStepField { get; } = new(AppearsAtStep, DetailLevel.Full);

    public static DeckViewField HiddenAtStepField { get; } = new(HiddenAtStep, DetailLevel.Full);
}
