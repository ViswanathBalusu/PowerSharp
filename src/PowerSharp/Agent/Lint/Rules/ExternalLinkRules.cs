// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Resources;

namespace PowerSharp.AgentInterface.Lint.Rules;

/// <summary>
/// The structural lint rules of linked resources, PSL0501 to PSL0503 (spec 05 section 12.3, FR-DIA-313). They look at what the deck
/// links to (<see cref="Presentation.GetExternalResources"/>); hyperlinks are not resources and are left out. Only PSL0501 calls a
/// resolver, and only with <see cref="LintOptions.CheckExternalLinks"/>.
/// </summary>
internal static class ExternalLinkRules
{
    internal static ILintRule[] All => LazyInitializer.EnsureInitialized(ref field, static () => [new UnresolvableRule(), new PortabilityRule(), new UnsafeLinkRule()]);

    private static List<ExternalResourceInfo> Linked(Presentation presentation)
    {
        return [.. presentation.GetExternalResources().Where(static item => !item.IsHyperlink)];
    }

    private static ElementRef RefOf(ExternalResourceInfo item)
    {
        return ElementRef.TryParse(item.OwnerRef, out ElementRef? reference) ? reference : ElementRef.Deck;
    }

    private static LintValue[] ValuesOf(ExternalResourceInfo item, string name, string value)
    {
        return [new LintValue("kind", item.Kind.ToString()), new LintValue("target", ResourceOperationTargets.Shown(item.Target)), new LintValue(name, value)];
    }

    // The reason why a target is not safe to follow, or null.
    private static string? ProblemOf(string target, Uri? baseUri)
    {
        if (target.StartsWith(@"\\", StringComparison.Ordinal) || target.StartsWith("//", StringComparison.Ordinal))
        {
            return "a UNC path";
        }

        bool isDrivePath = target.Length >= 2 && char.IsAsciiLetter(target[0]) && target[1] == ':';
        int colon = target.IndexOf(':', StringComparison.Ordinal);
        bool hasScheme = !isDrivePath && colon > 0 && Uri.CheckSchemeName(target[..colon]);
        string path = target;
        if (hasScheme)
        {
            string scheme = target[..colon].ToLowerInvariant();
            if (scheme is "http" or "https")
            {
                return null;
            }

            if (scheme != "file")
            {
                return "the scheme " + MessageText.Sanitize(scheme);
            }

            if (!Uri.TryCreate(target, UriKind.Absolute, out Uri? file))
            {
                return "a file: URI that is not well-formed";
            }

            if (file.Host.Length > 0 && !string.Equals(file.Host, "localhost", StringComparison.OrdinalIgnoreCase))
            {
                return "a UNC path";
            }
        }
        else if (isDrivePath)
        {
            path = "file:///" + target.Replace('\\', '/');
        }
        else
        {
            path = target.Replace('\\', '/');
        }

        const string Outside = "a file outside the document folder";
        if (baseUri is not { IsAbsoluteUri: true, IsFile: true })
        {
            // Without the folder of the document, a path is inside it only when it is relative and never climbs above where it starts.
            return hasScheme || isDrivePath || path.StartsWith('/') || Climbs(path) ? Outside : null;
        }

        var folder = new Uri(baseUri, ".");
        return Uri.TryCreate(folder, path, out Uri? resolved) && resolved.IsFile
            && string.Equals(resolved.Host, folder.Host, StringComparison.OrdinalIgnoreCase)
            && resolved.AbsolutePath.StartsWith(folder.AbsolutePath, StringComparison.OrdinalIgnoreCase)
                ? null
                : Outside;
    }

    private static bool Climbs(string path)
    {
        int depth = 0;
        foreach (string segment in Uri.UnescapeDataString(path).Split('/'))
        {
            if (segment == "..")
            {
                if (--depth < 0)
                {
                    return true;
                }
            }
            else if (segment.Length > 0 && segment != ".")
            {
                depth++;
            }
        }

        return false;
    }

    private sealed class UnresolvableRule : ILintRule
    {
        public LintRuleDescriptor Descriptor { get; } = new("PSL0501", LintRuleTarget.Deck);

        public void Check(LintContext context)
        {
            LintOptions options = context.Options;
            if (!options.CheckExternalLinks || Linked(context.Presentation) is not { Count: > 0 } items)
            {
                return;
            }

            // What is resolved is thrown away with the blob store: the rule only asks whether it can be had.
            using var scope = new OperationScope(options.Limits, options.Diagnostics.CreateReporter(), timeProvider: options.TimeProvider, cancellation: context.CancellationToken);
            using var blobs = new BlobStore();
            using var cache = new ResourceCache();
            var service = new ResourceResolutionService(options.Resources, scope, blobs, cache);
            foreach (ExternalResourceInfo item in items)
            {
                ElementRef target = RefOf(item);
                if (!context.IsInScope(target))
                {
                    continue;
                }

                var reference = new ResourceReference(item.Kind, ResourcePurpose.Lint, item.Target)
                {
                    SourcePartName = item.SourcePartName,
                    RelationshipId = item.RelationshipId,
                    OwnerRef = item.OwnerRef,
                };
                ResourceOutcome outcome = service.ResolveAsync(reference, context.CancellationToken).AsTask().GetAwaiter().GetResult();
                if (outcome.Status is ResourceOutcomeStatus.Resolved or ResourceOutcomeStatus.Skipped)
                {
                    continue;
                }

                context.Report(target, "The {kind} target {target} gave {status}.", ValuesOf(item, "status", outcome.Status.ToString()));
            }
        }
    }

    private sealed class PortabilityRule : ILintRule
    {
        public LintRuleDescriptor Descriptor { get; } = new("PSL0502", LintRuleTarget.Deck);

        public void Check(LintContext context)
        {
            List<ExternalResourceInfo> items = Linked(context.Presentation);
            if (items.Count == 0)
            {
                return;
            }

            string kinds = string.Join(
                ", ",
                items.GroupBy(static item => item.Kind).OrderBy(static group => group.Key).Select(static group => FormattableString.Invariant($"{group.Key} {group.Count()}")));
            context.Report(ElementRef.Deck, "Linked: {count} ({kinds}).", [new LintValue("count", items.Count), new LintValue("kinds", kinds)]);
        }
    }

    private sealed class UnsafeLinkRule : ILintRule
    {
        public LintRuleDescriptor Descriptor { get; } = new("PSL0503", LintRuleTarget.Deck);

        public void Check(LintContext context)
        {
            foreach (ExternalResourceInfo item in Linked(context.Presentation))
            {
                if (ProblemOf(item.Target, context.Options.Resources.BaseUri) is { } problem)
                {
                    context.Report(RefOf(item), "The {kind} target {target} is {reason}.", ValuesOf(item, "reason", problem));
                }
            }
        }
    }
}
