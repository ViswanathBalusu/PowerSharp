// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Objects;

namespace PowerSharp.AgentInterface.Lint.Export;

// PSL2708: the request asks for the data of OLE objects, and the profile takes no embedded files.
internal sealed class EmbeddedFilesForbiddenRule : ILintRule
{
    public LintRuleDescriptor Descriptor { get; } = new("PSL2708", LintRuleTarget.Deck);

    public void Check(LintContext context)
    {
        var settings = ExportLintSettings.Of(context);
        if (!settings.EmbedsObjects)
        {
            return;
        }

        int count = settings.ExportedSlides(context.Presentation).Sum(static slide => slide.Shapes.Descendants().OfType<OleObjectFrame>().Count());
        if (count > 0)
        {
            context.Report(ElementRef.Deck, "{count} objects lose their data. The profiles pdfa-3b and pdfa-4f take embedded files.", [new LintValue("count", count)]);
        }
    }
}
