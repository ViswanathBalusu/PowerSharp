// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;

namespace PowerSharp.AgentInterface.Lint.Rules;

// PSL0705: modern comment threads that are still active. A person decides what to do with them, so there is no fix.
internal sealed class UnresolvedCommentsRule : ILintRule
{
    public LintRuleDescriptor Descriptor { get; } = new("PSL0705", LintRuleTarget.Slide);

    public void Check(LintContext context)
    {
        List<Comment> open = [.. (context.Slide.CommentsOrNull ?? Enumerable.Empty<Comment>()).Where(static comment =>
            comment.Parent is null && comment.Storage == CommentStorage.Modern && comment.Status is null or CommentStatus.Active)];
        if (open.Count == 0)
        {
            return;
        }

        context.Report(
            ElementRef.Of(context.Slide),
            "{count} comment threads of the slide are not resolved: {comments}.",
            [new LintValue("count", open.Count), new LintValue("comments", DocumentRules.Listed(open))]);
    }
}
