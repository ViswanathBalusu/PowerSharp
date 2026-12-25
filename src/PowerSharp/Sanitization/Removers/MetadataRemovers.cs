// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.Disclosure;
using PowerSharp.Inspection;
using PowerSharp.Objects;
using PowerSharp.Shapes;

namespace PowerSharp.Sanitization.Removers;

/// <summary>Removes data about the presentation (T40.14.03): personal and custom properties, custom XML and tags, the thumbnail, creation and revision IDs, and sensitivity labels.</summary>
internal static class MetadataRemovers
{
    private const string LabelPropertyPrefix = "MSIP_Label_";

    /// <summary>Runs the selected removals.</summary>
    /// <param name="context">The run.</param>
    internal static void Run(SanitizeContext context)
    {
        if (context.Selects(SanitizeCategory.PersonalDocumentProperties))
        {
            RemovePersonalProperties(context);
        }

        if (context.Selects(SanitizeCategory.SensitivityLabels))
        {
            RemoveLabels(context);
        }

        if (context.Selects(SanitizeCategory.CustomProperties) && context.Presentation.Properties.Custom is { Count: > 0 } custom)
        {
            custom.Clear();
            RemovedAsInspected(context, SanitizeCategory.CustomProperties);
        }

        if (context.Selects(SanitizeCategory.CustomXmlParts))
        {
            RemoveCustomData(context);
        }

        if (context.Selects(SanitizeCategory.Thumbnails))
        {
            RemoveInspectedParts(context, SanitizeCategory.Thumbnails, InspectionCategory.Thumbnails);
        }

        if (context.Selects(SanitizeCategory.RevisionAndCreationIds))
        {
            RemoveInspectedParts(context, SanitizeCategory.RevisionAndCreationIds, InspectionCategory.RevisionAndCreationIds);
            RemoveCreationIds(context);
        }

        if (context.Selects(SanitizeCategory.OperationLog))
        {
            RemoveOperationLog(context, SanitizeCategory.OperationLog);
        }
    }

    /// <summary>Removes the operation log of the package and of the memory.</summary>
    /// <param name="context">The run.</param>
    /// <param name="category">The category that it is removed for: its own, or the redaction.</param>
    internal static void RemoveOperationLog(SanitizeContext context, SanitizeCategory category)
    {
        foreach (InspectionFinding finding in context.Inspect(InspectionCategory.OperationLog))
        {
            context.Removed(category, partNames: finding.PartNames, bytes: finding.PartNames.Count > 0 ? finding.Bytes ?? 0 : 0, note: "The operation log was removed; the changes before cannot be replayed from it.");
        }

        context.Presentation.RemoveOperationLog();
    }

    /// <summary>Removes the preserved parts that the inspector lists for a category.</summary>
    /// <param name="context">The run.</param>
    /// <param name="category">The category.</param>
    /// <param name="inspected">The category of the inspector.</param>
    internal static void RemoveInspectedParts(SanitizeContext context, SanitizeCategory category, InspectionCategory inspected)
    {
        foreach (InspectionFinding finding in context.Inspect(inspected))
        {
            context.RemoveParts(category, finding.PartNames, finding.Bytes ?? 0);
        }
    }

    private static void RemovedAsInspected(SanitizeContext context, SanitizeCategory category)
    {
        context.Removed(category, [ElementRef.Deck]);
    }

    private static void RemovePersonalProperties(SanitizeContext context)
    {
        DocumentProperties properties = context.Presentation.Properties;
        if (properties.Core.Creator is null && properties.Core.LastModifiedBy is null && properties.Extended.Company is null && properties.Extended.Manager is null)
        {
            return;
        }

        properties.Core.Creator = null;
        properties.Core.LastModifiedBy = null;
        properties.Extended.Company = null;
        properties.Extended.Manager = null;
        RemovedAsInspected(context, SanitizeCategory.PersonalDocumentProperties);
    }

    // A label is in three places: the model of the label part, the part that a reader kept, and the custom properties of older versions.
    private static void RemoveLabels(SanitizeContext context)
    {
        CustomPropertyCollection custom = context.Presentation.Properties.Custom;
        string[] names = [.. custom.Select(static property => property.Name).Where(static name => name.StartsWith(LabelPropertyPrefix, StringComparison.OrdinalIgnoreCase))];
        foreach (string name in names)
        {
            _ = custom.Remove(name);
        }

        Security.SensitivityLabelCollection labels = context.Presentation.Security.SensitivityLabels;
        int count = labels.Count;
        labels.Clear();
        if (names.Length + count > 0)
        {
            RemovedAsInspected(context, SanitizeCategory.SensitivityLabels);
        }

        RemoveInspectedParts(context, SanitizeCategory.SensitivityLabels, InspectionCategory.SensitivityLabels);
    }

    /// <summary>Removes the records of AI-generated content. The metadata of the pictures and the visible disclosures are not records and stay.</summary>
    /// <param name="context">The run.</param>
    internal static void RemoveAiRecords(SanitizeContext context)
    {
        Presentation presentation = context.Presentation;
        CustomXmlPart[] records = AiContentMarking.RecordParts(presentation);
        if (records.Length == 0)
        {
            return;
        }

        ElementRef[] pictures = [.. AiContentMarking.FindMarkedPictures(presentation)];
        long bytes = records.Sum(static part => part.Length);
        Array.ForEach(records, part => _ = presentation.CustomXmlParts.Remove(part));
        context.Removed(SanitizeCategory.AiGenerationRecords, [ElementRef.Deck], bytes: bytes);
        if (pictures.Length > 0)
        {
            context.Stays(SanitizeCategory.AiGenerationRecords, "The metadata of the pictures still says that a model made or changed them.", pictures);
        }
    }

    private static void RemoveCustomData(SanitizeContext context)
    {
        CustomXmlPartCollection parts = context.Presentation.CustomXmlParts;
        CustomXmlPart[] records = AiContentMarking.RecordParts(context.Presentation);
        CustomXmlPart[] removed = [.. parts.Except(records)];
        if (removed.Length > 0)
        {
            long bytes = removed.Sum(static part => part.Length);
            if (records.Length == 0)
            {
                parts.Clear();
            }
            else
            {
                Array.ForEach(removed, part => _ = parts.Remove(part));
            }

            context.Removed(SanitizeCategory.CustomXmlParts, bytes: bytes);
        }

        // Losing them unasked could break a duty to mark such content.
        if (records.Length > 0 && !context.Selects(SanitizeCategory.AiGenerationRecords))
        {
            context.Stays(SanitizeCategory.CustomXmlParts, "The records of AI-generated content stay; the category aiGenerationRecords removes them.", [ElementRef.Deck]);
        }

        // The inspector reports tags under custom XML, so they go with it.
        if (ClearTags(context.Presentation.ExistingCustomData))
        {
            RemovedAsInspected(context, SanitizeCategory.CustomXmlParts);
        }

        foreach (SlideBase page in context.AllPages())
        {
            bool found = ClearTags(page.ExistingCustomData);
            foreach (Shape shape in page.Shapes.Descendants())
            {
                found |= ClearTags(shape.ExistingCustomData);
            }

            if (found)
            {
                context.Removed(SanitizeCategory.CustomXmlParts, [SanitizeContext.RefOf(page)]);
            }
        }
    }

    private static bool ClearTags(CustomData? data)
    {
        if (data is not { Tags.Count: > 0 })
        {
            return false;
        }

        data.Tags.Clear();
        return true;
    }

    private static void RemoveCreationIds(SanitizeContext context)
    {
        SlideBase[] pages = context.AllPages();

        // A zoom names its slide by both IDs, and the schema requires them, so the creation ID of such a slide stays.
        HashSet<SlideBase> zoomed = [.. pages.SelectMany(static page => page.Shapes.Descendants()).OfType<SlideZoomFrame>().Select(static zoom => zoom.Target)];
        var changed = new List<ElementRef>();
        var kept = new List<ElementRef>();
        foreach (SlideBase page in pages)
        {
            bool found = false;
            if (page.CreationId is not null)
            {
                if (zoomed.Contains(page))
                {
                    kept.Add(SanitizeContext.RefOf(page));
                }
                else
                {
                    page.CreationId = null;
                    found = true;
                }
            }

            foreach (Shape shape in page.Shapes.Descendants())
            {
                if (shape.CreationId is not null)
                {
                    shape.CreationId = null;
                    found = true;
                }
            }

            if (found)
            {
                changed.Add(SanitizeContext.RefOf(page));
            }
        }

        if (changed.Count > 0)
        {
            context.Removed(SanitizeCategory.RevisionAndCreationIds, changed);
        }

        if (kept.Count > 0)
        {
            context.Stays(SanitizeCategory.RevisionAndCreationIds, "A zoom names the slide by its creation ID.", kept);
        }
    }
}
