// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Threading;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Resources;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp.AgentInterface.Operations.Pictures;

internal static class LinkOperations
{
    // What the validator found: the links that resolve, so that the applier asks the resolver once.
    private static readonly ConditionalWeakTable<EmbedLinkedImagesOperation, List<LinkedImageEmbedder.Slot>> s_slots = [];

    public static void ValidateSetLink(SetImageLinkOperation operation, ValidationContext context)
    {
        Uri? link = null;
        if (operation.Link is { } text && !TryParse(text, out link))
        {
            PictureErrors.Report(context, PictureErrors.LinkNotAllowed, "/link", "Give an absolute file, http or https URI, a relative reference, or null.", expected: ["file", "http", "https", "relative"], found: text);
        }

        if (context.TryResolveTarget(operation.Target, "/target", out PictureFrame? frame) && operation.Link is null && frame.Image is null)
        {
            PictureErrors.Report(context, PictureErrors.LinkNotAllowed, "/link", "The picture is only linked; embed its image before the link is removed.", ElementRef.Of(frame).ToString());
        }
    }

    public static void ApplySetLink(SetImageLinkOperation operation, ApplyContext context)
    {
        PictureFrame frame = context.ResolveTarget<PictureFrame>(operation.Target);
        _ = TryParse(operation.Link ?? string.Empty, out Uri? link);
        frame.SetLink(operation.Link is null ? null : link);
        context.ReportChanged(ElementRef.Of(frame));
    }

    public static void ValidateEmbed(EmbedLinkedImagesOperation operation, ValidationContext context)
    {
        var roots = new List<object>();
        if (operation.Scope is { } scope)
        {
            for (int i = 0; i < scope.Count; i++)
            {
                if (context.TryResolveTarget(scope[i], "/scope/" + i.ToString(CultureInfo.InvariantCulture), out object? node))
                {
                    roots.Add(node);
                }
            }
        }

        if (context.HasErrors)
        {
            return;
        }

        var slots = new List<LinkedImageEmbedder.Slot>();
        foreach (LinkedImageEmbedder.Slot slot in LinkedImageEmbedder.ListSlots(context.Presentation))
        {
            if (operation.Scope is null || IsUnder(slot, roots))
            {
                slots.Add(slot);
            }
        }

        if (slots.Count > 0 && context.Resources is null)
        {
            PictureErrors.Report(context, PictureErrors.Unresolved, "/scope", "No resolver reads links; the caller sets ApplyOptions.Resources.");
            return;
        }

        // In an atomic batch one link that does not resolve fails the operation; otherwise the applier warns and goes on with the others.
        if (context.IsAtomic)
        {
            CheckResolvable(context, slots);
        }

        s_slots.AddOrUpdate(operation, slots);
    }

    public static void ApplyEmbed(EmbedLinkedImagesOperation operation, ApplyContext context)
    {
        if (!s_slots.TryGetValue(operation, out List<LinkedImageEmbedder.Slot>? slots) || slots.Count == 0)
        {
            return;
        }

        foreach (LinkedImageEmbedder.Slot slot in slots)
        {
            if (ElementRef.TryOf(slot.Owner, out ElementRef? owner))
            {
                context.ReportChanging(owner);
            }
        }

        IReadOnlyList<LinkedImageResult> results = LinkedImageEmbedder
            .EmbedAsync(context.Presentation, slots, context.Resources!, operation.KeepLink ?? false, null, CancellationToken.None)
            .AsTask().GetAwaiter().GetResult();
        foreach (LinkedImageResult result in results)
        {
            if (!result.IsEmbedded)
            {
                context.ReportWarning(PictureErrors.Unresolved, "/scope", PsaCodes.Format(PictureErrors.Unresolved, "The link stays as it is."), result.OwnerRef, null, result.Link.OriginalString, PictureErrors.Hint(PictureErrors.Unresolved));
            }
            else if (result.OwnerRef is { } reference && ElementRef.TryParse(reference, out ElementRef? changed, out _))
            {
                context.ReportChanged(changed);
            }
        }
    }

    public static void ValidateRemoveUnused(RemoveUnusedImagesOperation operation, ValidationContext context)
    {
    }

    public static void ApplyRemoveUnused(RemoveUnusedImagesOperation operation, ApplyContext context)
    {
        // The images of the collection are not in the journal; a dry run leaves them.
        if (!context.IsDryRun)
        {
            _ = context.Presentation.Images.RemoveUnused();
        }
    }

    private static void CheckResolvable(ValidationContext context, List<LinkedImageEmbedder.Slot> slots)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Callback(static _ => DiagnosticAction.Continue)));
        using var cache = new ResourceCache();
        var service = new ResourceResolutionService(new ResourceResolutionOptions { Resolver = context.Resources! }, scope, context.Presentation.Blobs, cache);
        foreach (LinkedImageEmbedder.Slot slot in slots)
        {
            if (slot.Read() is not PictureFill { Blip.Link: { } link })
            {
                continue;
            }

            ResourceOutcome outcome = service.ResolveAsync(new ResourceReference(ResourceKind.Image, ResourcePurpose.Embed, link.OriginalString)).AsTask().GetAwaiter().GetResult();
            if (!outcome.IsResolved)
            {
                string? owner = ElementRef.TryOf(slot.Owner, out ElementRef? reference) ? reference.ToString() : null;
                PictureErrors.Report(context, PictureErrors.Unresolved, "/scope", "The link of the image does not resolve.", owner, found: link.OriginalString);
            }
        }
    }

    private static bool TryParse(string text, out Uri? link)
    {
        if (text.Length is 0 or > 2_083 || !Uri.TryCreate(text, UriKind.RelativeOrAbsolute, out link))
        {
            link = null;
            return false;
        }

        bool allowed = !link.IsAbsoluteUri || link.Scheme == Uri.UriSchemeFile || link.Scheme == Uri.UriSchemeHttp || link.Scheme == Uri.UriSchemeHttps;
        if (!allowed)
        {
            link = null;
        }

        return allowed;
    }

    private static bool IsUnder(LinkedImageEmbedder.Slot slot, List<object> roots)
    {
        for (ModelNode? node = slot.Owner; node is not null; node = ParentOf(node))
        {
            if (roots.Contains(node))
            {
                return true;
            }
        }

        return false;
    }

    private static ModelNode? ParentOf(ModelNode node)
    {
        return node switch
        {
            Shape shape => shape.Parent is GroupShape group ? group : shape.Tree?.Parent,
            TableCell cell => cell.Row?.Table,
            _ => null,
        };
    }
}
