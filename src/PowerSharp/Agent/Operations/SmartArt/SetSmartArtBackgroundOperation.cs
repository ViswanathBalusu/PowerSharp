// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.Operations.Formatting;
using PowerSharp.Formatting;
using PowerSharp.SmartArt;

namespace PowerSharp.AgentInterface.Operations.SmartArt;

internal static class SetSmartArtBackgroundOperations
{
    public static void Validate(SetSmartArtBackgroundOperation operation, ValidationContext context)
    {
        _ = SmartArtTargets.TryFrame(context, operation.Target, out _);
        if (operation.Fill is null && operation.Line is null && operation.Effects is null)
        {
            context.Report(PsaCodes.SchemaViolation, "", "setSmartArtBackground needs a change.", null, ["fill", "line", "effects"], "none", "Give at least one of them.");
        }

        _ = SmartArtFormatRequest.Parse(context, operation, operation.Fill, operation.Line, operation.Effects);
    }

    public static void Apply(SetSmartArtBackgroundOperation operation, ApplyContext context)
    {
        var request = SmartArtFormatRequest.Of(operation);
        SmartArtFrame frame = context.ResolveReference<SmartArtFrame>(operation.Target);
        var changes = SmartArtChangeReporter.Before(context, frame);
        SmartArtBackground background = frame.Diagram.Background;
        if (request.Fill is { } fill)
        {
            background.Fill = fill.Resolve(context, FormattingOperationErrors.BoxOf(frame));
        }

        if (request.Line is { } line)
        {
            background.Line = line.Change(background.Line);
        }

        if (request.Effects is { } effects)
        {
            background.Effects = effects.Apply(background.Effects, () => background.GetEffective().Effects.Value as EffectList ?? EffectList.Empty, merge: true);
        }

        changes.Report(context);
    }
}
