// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Runtime.CompilerServices;

namespace PowerSharp.AgentInterface.Operations.SmartArt;

// The checked fill, outline and effects of a SmartArt operation, kept from its validator for its applier.
internal sealed record SmartArtFormatRequest(FillRequest? Fill, LineRequest? Line, EffectsRequest? Effects)
{
    private static readonly ConditionalWeakTable<DeckOperation, SmartArtFormatRequest> s_parsed = [];

    public static SmartArtFormatRequest Parse(ValidationContext context, DeckOperation operation, FillSpecJson? fill, LineSpecJson? line, EffectsSpecJson? effects)
    {
        var reader = new SpecReader(context);
        var request = new SmartArtFormatRequest(
            fill is null ? null : FillRequest.Parse(reader, fill.Value, "/fill", FillUse.Background),
            line is null ? null : LineRequest.Parse(reader, line.Value, "/line"),
            effects is null ? null : EffectsRequest.Parse(reader, effects.Value, "/effects"));
        s_parsed.AddOrUpdate(operation, request);
        return request;
    }

    public static SmartArtFormatRequest Of(DeckOperation operation)
    {
        return s_parsed.TryGetValue(operation, out SmartArtFormatRequest? parsed) ? parsed : throw new System.InvalidOperationException("The formatting was not parsed.");
    }
}
