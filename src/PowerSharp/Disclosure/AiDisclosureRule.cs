// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.AgentInterface.Operations.Text;
using PowerSharp.Inspection.Detectors;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Disclosure;

/// <summary>
/// PSL4020 (spec 40 FR-ENH-165, FR-ENH-914): a slide has AI-generated content, by the records of the presentation, and not the disclosure that
/// <see cref="LintOptions.AiDisclosure"/> asks for. It reports nothing without such a policy. The suggestion adds the visible text where that satisfies the policy; a manifest needs
/// the credentials of the caller, so no operation can add one.
/// </summary>
internal sealed class AiDisclosureRule : ILintRule
{
    public LintRuleDescriptor Descriptor { get; } = new("PSL4020", LintRuleTarget.Deck);

    public void Check(LintContext context)
    {
        AiDisclosurePolicy policy = context.Options.AiDisclosure;
        foreach (Slide slide in AiContentDetector.Find(context.Presentation, policy, context.Options.AiDisclosureText))
        {
            context.CancellationToken.ThrowIfCancellationRequested();
            var target = ElementRef.Of(slide);
            if (policy == AiDisclosurePolicy.Manifest)
            {
                context.Report(target, "The presentation has no C2PA manifest; sign it with the credentials of its owner.");
            }
            else
            {
                context.Report(target, "The slide has no visible disclosure.", null, [Suggest(context.Presentation, target, context.Options.AiDisclosureText)]);
            }
        }
    }

    // The same text box as the stamper makes.
    private static AddShapeOperation Suggest(Presentation presentation, ElementRef slide, string text)
    {
        DisclosureOptions options = DisclosureOptions.Default;
        Rect2D frame = DisclosureStamper.FrameOf(presentation.SlideSize, options);
        return new AddShapeOperation
        {
            Parent = slide.ToString(),
            Kind = AddShapeKind.TextBox,
            Bounds = BoundsJson.Create(LengthJson.FromLength(frame.X), LengthJson.FromLength(frame.Y), LengthJson.FromLength(frame.Width), LengthJson.FromLength(frame.Height)),
            Name = DisclosureStamper.ShapeName,
            Decorative = true,
            Text = new TextContentJson
            {
                Paragraphs = [new TextParagraphJson { Runs = [new TextRunJson { Text = text, Size = options.FontSize.ToPoints() }], Alignment = DisclosureStamper.AlignmentOf(options.Position) }],
            },
        };
    }
}
