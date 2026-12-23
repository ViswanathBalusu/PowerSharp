// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Equations;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.SmartArt;

/// <summary>Turns a shape with text into a diagram (spec 18 section 6.14, FR-SMA-266).</summary>
public static class TextToSmartArtConverter
{
    /// <summary>
    /// Replaces a shape with text by a diagram of the same place, position among the shapes, ID, name and alternative text. Each paragraph that is not empty
    /// becomes a node; its level is that of the paragraph, and one more than a level deeper than the paragraph before attaches to the nearest shallower one.
    /// The runs keep their formatting and hyperlinks. Fill and outline of the shape are lost, and animations of its paragraphs are removed.
    /// </summary>
    /// <param name="shape">The shape, on a page.</param>
    /// <param name="layout">The layout, or <see langword="null"/> for the one that <see cref="SmartArtLibrary.RecommendLayouts"/> ranks first.</param>
    /// <param name="options">The styles and the library; its nodes are not used. <see langword="null"/> for the defaults.</param>
    /// <returns>The new frame.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="shape"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">There are more paragraphs than a diagram may have nodes; nothing changes.</exception>
    /// <exception cref="InvalidOperationException">The shape is on no page or has no paragraph with text; nothing changes.</exception>
    /// <exception cref="FeatureNotSupportedException">The library has no definition for the layout or a style; nothing changes.</exception>
    public static SmartArtFrame ConvertTextToSmartArt(this AutoShape shape, SmartArtLayout? layout = null, SmartArtCreateOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(shape);
        if (shape.ParentCollection is not { } shapes || shape.Tree is not { } tree || shape.Presentation is null)
        {
            throw new InvalidOperationException("Only a shape on a page can be converted to a diagram.");
        }

        Paragraph[] paragraphs = [.. TextParagraphs(shape)];
        if (paragraphs.Length == 0)
        {
            throw new InvalidOperationException("The shape has no paragraph with text to convert.");
        }

        options ??= new SmartArtCreateOptions();
        SmartArtLibrary library = options.Library ?? SmartArtLibrary.BuiltIn;
        IReadOnlyList<SmartArtNodeSpec> nodes = SpecsOf(paragraphs);
        var recommend = new LayoutRecommendationOptions();
        LayoutDefinition definition = SmartArtLibraryEntries.Layout(library, layout ?? LayoutRecommender.First(library.RecommendLayouts(nodes, recommend), recommend).Layout);
        ColorsDefinition colors = SmartArtLibraryEntries.Colors(library, options.ColorStyle);
        QuickStyleDefinition quickStyle = SmartArtLibraryEntries.QuickStyle(library, options.QuickStyle);
        ShapeFrame place = shape.GetEffectiveFrame().Value;

        using (ChangeBatch.Begin(tree))
        {
            SmartArtFrame frame = SmartArtBuilder.Create(
                shapes,
                new Rect2D(place.Offset, new Size2D(place.Width, place.Height)),
                definition,
                quickStyle,
                colors,
                library,
                options with { Nodes = nodes },
                added =>
                {
                    SmartArtAnimationTargets.OnTextShapeReplaced(shape);
                    added.Name = shape.Name;
                    added.AltText = shape.AltText;
                    added.AltTextTitle = shape.AltTextTitle;
                    added.DeclaredDecorative = shape.DeclaredDecorative;
                    added.IsHidden = shape.IsHidden;
                    shapes.ReplaceKeepingId(shape, added);
                    added.CopyHyperlinksFrom(shape);
                });

            // The builder names new diagrams after their ID.
            frame.Name = shape.Name;

            // The nodes in pre-order are the paragraphs in their order.
            IReadOnlyList<SmartArtNode> made = frame.Diagram.GetAllNodes();
            for (int i = 0; i < paragraphs.Length; i++)
            {
                SetText(made[i].Text, paragraphs[i]);
            }

            _ = frame.Diagram.RebuildPresentation();
            return frame;
        }
    }

    /// <summary>The paragraphs that become nodes; also what <c>convertTextToSmartArt</c> validates.</summary>
    internal static IEnumerable<Paragraph> TextParagraphs(AutoShape shape)
    {
        return shape.TextBody?.Paragraphs.Where(static paragraph => !string.IsNullOrWhiteSpace(PlainText(paragraph))) ?? [];
    }

    internal static IReadOnlyList<SmartArtNodeSpec> SpecsOf(IReadOnlyList<Paragraph> paragraphs)
    {
        // The open nodes of the branch with the levels of their paragraphs.
        var roots = new List<Branch>();
        var open = new Stack<Branch>();
        foreach (Paragraph paragraph in paragraphs)
        {
            var branch = new Branch(paragraph.Properties.Level ?? 0, PlainText(paragraph));
            while (open.TryPeek(out Branch? above) && above.Level >= branch.Level)
            {
                _ = open.Pop();
            }

            (open.TryPeek(out Branch? parent) ? parent.Children : roots).Add(branch);
            open.Push(branch);
        }

        return [.. roots.Select(Spec)];

        // Paragraph levels are 0 to 8, which bounds the depth.
        static SmartArtNodeSpec Spec(Branch branch)
        {
            return new SmartArtNodeSpec(branch.Text, branch.Children.Count == 0 ? null : [.. branch.Children.Select(Spec)]);
        }
    }

    private static string PlainText(Paragraph paragraph)
    {
        return string.Concat(paragraph.Items.Select(static item => item switch
        {
            Run run => run.Text,
            TextField field => field.CachedText,
            LineBreak => "\v",
            MathItem => "?",
            _ => string.Empty,
        }));
    }

    // The paragraph replaces what SetNodes wrote. Level, indent and bullet are the business of the layout.
    private static void SetText(TextBody body, Paragraph source)
    {
        Paragraph copy = source.Clone();
        copy.Properties.Level = null;
        copy.Properties.MarginLeft = null;
        copy.Properties.Indent = null;
        copy.Properties.Bullet = null;
        _ = body.AddParagraph(copy);
        while (body.Paragraphs.Count > 1)
        {
            body.RemoveParagraphAt(0);
        }

        SmartArtConverter.RemoveRelationships(body);
    }

    private sealed record Branch(int Level, string Text)
    {
        internal List<Branch> Children { get; } = [];
    }
}
