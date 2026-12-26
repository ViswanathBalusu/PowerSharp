// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Package;
using PowerSharp.Inspection.Detectors;
using PowerSharp.Privacy;
using PowerSharp.Sanitization;
using PowerSharp.Shapes;

namespace PowerSharp.Inspection;

/// <summary>
/// The lint rules of the document inspector (FR-ENH-913): PSL4040 to PSL4043 from its findings and PSL4044 from the search for personal data. Each suggests
/// <c>sanitizeDocument</c> with the category of the finding. PSL4044 gives the kind and the count and never a value.
/// </summary>
internal static class InspectionLintRules
{
    /// <summary>Gets the rules in the order of their codes.</summary>
    internal static ILintRule[] All => LazyInitializer.EnsureInitialized(ref field, static () => [new HiddenContentRule(), new OffSlideRule(), new PropertiesRule(), new CommentsRule(), new PersonalDataPatternRule()]);

    private static DeckOperation[] Remove(SanitizeCategory category)
    {
        return [new SanitizeDocumentOperation { Categories = [SanitizeDocumentOperations.NameOf(category)] }];
    }

    // An empty placeholder or text box gives nothing away.
    private static bool HasContent(Shape shape)
    {
        return shape switch
        {
            GroupShape group => group.Shapes.Any(HasContent),
            AutoShape { TextBody: { } text } => text.GetPlainText().Any(static c => !char.IsWhiteSpace(c)),
            AutoShape { Placeholder: not null } => false,
            _ => true,
        };
    }

    private sealed class HiddenContentRule : ILintRule
    {
        public LintRuleDescriptor Descriptor { get; } = new("PSL4040", LintRuleTarget.Slide);

        public void Check(LintContext context)
        {
            Slide slide = context.Slide;
            if (slide.Hidden && slide.Shapes.Shapes.Any(HasContent))
            {
                context.Report(ElementRef.Of(slide), "The slide is hidden.", null, Remove(SanitizeCategory.HiddenSlides));
            }

            foreach (Shape shape in slide.Shapes.Descendants())
            {
                if (shape.IsHidden && HasContent(shape) && ElementRef.TryOf(shape, out ElementRef? reference))
                {
                    context.Report(reference, "The shape is hidden.", null, Remove(SanitizeCategory.HiddenShapes));
                }
            }
        }
    }

    private sealed class OffSlideRule : ILintRule
    {
        public LintRuleDescriptor Descriptor { get; } = new("PSL4041", LintRuleTarget.Slide);

        public void Check(LintContext context)
        {
            Slide slide = context.Slide;
            foreach (Shape shape in GeometryDetectors.Find(slide, InspectionCategory.OffSlideContent, InspectionOptions.Default))
            {
                if (ElementRef.TryOf(shape, out ElementRef? reference))
                {
                    context.Report(reference, null, null, Remove(SanitizeCategory.OffSlideContent));
                }
            }
        }
    }

    private sealed class PropertiesRule : ILintRule
    {
        public LintRuleDescriptor Descriptor { get; } = new("PSL4042", LintRuleTarget.Deck);

        public void Check(LintContext context)
        {
            if (context.Presentation.ExistingProperties is null)
            {
                return;
            }

            foreach (InspectionFinding finding in MetadataDetectors.DetectPersonalProperties(context.Presentation))
            {
                context.Report(ElementRef.Deck, "{count} of 4 personal properties have a value.", [new LintValue("count", finding.Count)], Remove(SanitizeCategory.PersonalDocumentProperties));
            }
        }
    }

    private sealed class CommentsRule : ILintRule
    {
        public LintRuleDescriptor Descriptor { get; } = new("PSL4043", LintRuleTarget.Slide);

        public void Check(LintContext context)
        {
            Slide slide = context.Slide;
            int count = slide.CommentsOrNull?.EnumerateDepthFirst().Count() ?? 0;
            if (count > 0)
            {
                context.Report(ElementRef.Of(slide), "The slide has {count} comments and replies.", [new LintValue("count", count)], Remove(SanitizeCategory.Comments));
            }
        }
    }

    private sealed class PersonalDataPatternRule : ILintRule
    {
        public LintRuleDescriptor Descriptor { get; } = new("PSL4044", LintRuleTarget.Deck);

        public void Check(LintContext context)
        {
            PiiReport report = Redactor.FindInModel(context.Presentation, context.CancellationToken);
            foreach (PiiFindingSummary finding in report.Findings)
            {
                bool canRedact = !report.NotCovered.Any(place => place.Place == finding.Place && place.Reason != PiiNotCoveredReason.NotExamined);
                context.Report(
                    finding.Refs.Count == 1 ? finding.Refs[0] : ElementRef.Deck,
                    "Kind {kind}, {count} times, in {place}.",
                    [new LintValue("kind", finding.Category), new LintValue("count", finding.Count), new LintValue("place", JsonNamingPolicy.CamelCase.ConvertName(finding.Place.ToString()))],
                    canRedact ? Remove(SanitizeCategory.PiiRedaction) : null);
            }
        }
    }
}
