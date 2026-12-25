// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.AgentInterface.Builder;

namespace PowerSharp.Ai
{
    /// <summary>What somebody decided about an outline before the presentation is built (spec 39 FR-AIS-161).</summary>
    public sealed record OutlineDecision
    {
        private OutlineDecision(bool isApproved, DeckOutline? outline, string? reason)
        {
            IsApproved = isApproved;
            Outline = outline;
            Reason = reason;
        }

        /// <summary>Gets the decision to build the outline as it is.</summary>
        public static OutlineDecision Approved { get; } = new(true, null, null);

        /// <summary>Gets a value indicating whether the presentation is built.</summary>
        public bool IsApproved { get; }

        /// <summary>Gets the outline that takes the place of the one of the model, or <see langword="null"/>.</summary>
        public DeckOutline? Outline { get; }

        /// <summary>Gets why the outline was refused, or <see langword="null"/>.</summary>
        public string? Reason { get; }

        /// <summary>Builds another outline, usually the one of the model with changes. The limits of <see cref="ContentDensity"/> do not hold for it.</summary>
        /// <param name="outline">The outline.</param>
        /// <returns>The decision.</returns>
        public static OutlineDecision Edited(DeckOutline outline)
        {
            ArgumentNullException.ThrowIfNull(outline);
            return new OutlineDecision(true, outline, null);
        }

        /// <summary>Builds nothing. The run ends with <see cref="AiFailureCause.Refused"/>.</summary>
        /// <param name="reason">The reason, or <see langword="null"/>. It is in <see cref="PowerSharpAiException.Errors"/>.</param>
        /// <returns>The decision.</returns>
        public static OutlineDecision Refuse(string? reason = null)
        {
            return new OutlineDecision(false, null, reason);
        }
    }
}

namespace PowerSharp.Ai.Generation
{
    /// <summary>Asks about the outline (T39.09.03).</summary>
    internal static class OutlineApproval
    {
        /// <summary>Asks, when the options have somebody to ask.</summary>
        /// <returns>The outline to build.</returns>
        /// <exception cref="PowerSharpAiException">The outline was refused.</exception>
        internal static async Task<DeckOutline> RequestAsync(FeatureRun run, DeckOutline outline, GenerateOptions options, CancellationToken cancellationToken)
        {
            if (options.ApproveOutline is not { } ask)
            {
                return outline;
            }

            OutlineDecision decision = await run.Meter.WaitAsync(() => ask(outline, cancellationToken)).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            return decision.IsApproved ? decision.Outline ?? outline : throw run.Refused(decision.Reason);
        }
    }
}
