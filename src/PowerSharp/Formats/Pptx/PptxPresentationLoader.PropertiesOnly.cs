// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Security;
using PowerSharp.Formats.Pptx.Repairs;

namespace PowerSharp.Formats.Pptx;

/// <content>
/// The load of <see cref="LoadScope.PropertiesOnly"/> (FR-PPTX-263): the document properties, the sensitivity labels, the custom XML parts and what the main part lists.
/// No slide, layout, master, theme or settings part is read, so the slides are there in their order with their identifiers and have no content and no layout.
/// </content>
internal sealed partial class PptxPresentationLoader
{
    private void RunPropertiesOnly(PackageRepairResult parts, PartGraphNode main)
    {
        using (_report.Time(LoadStages.Parse))
        {
            RegisterContentParts(parts);
            _ = ReadMainPart(main);
            ReadProperties(parts);
            _content.Labels = LabelInfoWiring.Read(_context, parts.Parts, _presentation.Security, _content.Tracker!, _report);
        }

        _presentation.IsPartialLoad = true;
        Finish();
    }
}
