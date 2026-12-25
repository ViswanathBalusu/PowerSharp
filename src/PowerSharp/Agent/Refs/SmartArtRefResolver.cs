// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.RichText;
using PowerSharp.SmartArt;

namespace PowerSharp.AgentInterface;

/// <summary>
/// The <c>node:&lt;key&gt;</c> step of SmartArt frames and the <c>text</c> step after it (spec 18 section 12.2, FR-SMA-305). The key follows
/// from the model ID, so a ref stays valid while the node exists (FR-SMA-306).
/// </summary>
internal static class SmartArtStepResolvers
{
    internal sealed class NodeStep : IRefStepResolver
    {
        public RefStepKind Kind => RefStepKind.Node;

        public RefStepResult Resolve(object parent, RefStep refStep)
        {
            if (parent is not SmartArtFrame frame)
            {
                return RefStepResult.NotApplicable;
            }

            // Only the canonical digits name a node, so that a node has one ref.
            string key = refStep.Key!;
            if (long.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out long value)
                && string.Equals(value.ToString(CultureInfo.InvariantCulture), key, System.StringComparison.Ordinal)
                && frame.Diagram.FindNode(new SmartArtNodeKey(value)) is { } node)
            {
                return RefStepResult.Found(node);
            }

            return RefStepResult.Failed(RefErrorReason.NotFound, "The diagram has no node with that key.");
        }

        public bool TryGetStep(object parent, object node, out RefStep refStep)
        {
            if (parent is SmartArtFrame frame && node is SmartArtPoint { IsNode: true } point
                && frame.Diagram.Data.FindKey(point.Node) is { } key)
            {
                refStep = RefStep.WithKey(RefStepKind.Node, key.ToString());
                return true;
            }

            refStep = default;
            return false;
        }
    }

    internal sealed class NodeTextStep : IRefStepResolver
    {
        public RefStepKind Kind => RefStepKind.Text;

        // A node without stored text has an empty body, which becomes its text when it is changed (FR-SMA-024).
        public RefStepResult Resolve(object parent, RefStep refStep)
        {
            return parent is SmartArtNode node ? RefStepResult.Found(node.Text) : RefStepResult.NotApplicable;
        }

        public bool TryGetStep(object parent, object node, out RefStep refStep)
        {
            if (parent is SmartArtPoint { IsNode: true, TextBody: null } point && node is TextBody body && ReferenceEquals(body.Parent, point))
            {
                refStep = RefStep.Text;
                return true;
            }

            refStep = default;
            return false;
        }
    }
}
