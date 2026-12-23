// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Tests.Agent.Views;

namespace PowerSharp.Tests.Agent.Operations.Animation;

/// <summary>Runs operations, given as JSON, on the deck of the animation views; <c>@S</c> is its slide, <c>@1</c>, <c>@2</c> and <c>@3</c> its shapes.</summary>
internal static class AnimationOps
{
    public static ApplyResult Run(AnimationViewDeck deck, string batch, bool dryRun = false)
    {
        string text = batch.Replace("@S", ElementRef.Of(deck.Slide).ToString(), System.StringComparison.Ordinal)
            .Replace("@1", ElementRef.Of(deck.First).ToString(), System.StringComparison.Ordinal)
            .Replace("@2", ElementRef.Of(deck.Second).ToString(), System.StringComparison.Ordinal)
            .Replace("@3", ElementRef.Of(deck.Button).ToString(), System.StringComparison.Ordinal);
        RequestReadResult read = RequestReader.Read("{ \"ops\": [ " + text + " ] }", OperationRegistry.Core, null);
        Assert.IsNotNull(read.Request, "The request cannot be read: " + string.Join("; ", read.Errors));
        return deck.Presentation.Apply(read.Request!.Operations, new ApplyOptions(DryRun: dryRun));
    }

    public static ApplyResult Applied(AnimationViewDeck deck, string batch)
    {
        ApplyResult result = Run(deck, batch);
        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors));
        return result;
    }

    /// <summary>The codes of a batch that is refused, whether its request cannot be read or its operations are rejected.</summary>
    public static List<string> Refused(AnimationViewDeck deck, string batch)
    {
        ApplyResult result = Run(deck, batch);
        Assert.AreEqual(ApplyStatus.Rejected, result.Status);
        return [.. result.Errors.Select(static error => error.Code)];
    }
}
