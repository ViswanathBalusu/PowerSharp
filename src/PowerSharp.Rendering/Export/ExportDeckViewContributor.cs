// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface.Lint.Export;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Media;
using PowerSharp.Objects;
using PowerSharp.Rendering.Fonts;
using PowerSharp.Rendering.Text;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Export;

/// <summary>
/// The Full field <c>export</c> of the deck (spec 27 section 12.1, FR-PDF-490): what an agent wants to know before it exports. <c>title</c> {<c>text</c>}, <c>language</c>, the numbers <c>hiddenSlides</c>,
/// <c>oleObjects</c> and <c>media</c>, and <c>fonts</c> {<c>name</c>, <c>style</c>, <c>embedding</c>, <c>noSubsetting</c>, <c>available</c>}, whose license decides what a file can hold.
/// </summary>
/// <param name="fonts">The fonts, or <see langword="null"/> for those that the presentation was loaded with (<see cref="LoadOptions.Fonts"/>).</param>
internal sealed class ExportDeckViewContributor(IFontProvider? fonts) : DeckViewContributor<Presentation>
{
    private static readonly DeckViewField s_export = new("export", DetailLevel.Full, DeckViewFieldKind.DocumentText);

    private static readonly Comparer<(string Name, int Style)> s_byName = Comparer<(string Name, int Style)>.Create(static (left, right) =>
        string.CompareOrdinal(left.Name, right.Name) is var order and not 0 ? order : left.Style.CompareTo(right.Style));

    public override IReadOnlyList<DeckViewField> Fields { get; } = [s_export];

    protected override void ContributeCore(Presentation node, DeckViewNodeBuilder builder)
    {
        if (builder.Detail < DetailLevel.Full || !builder.Includes(s_export))
        {
            return;
        }

        _ = builder.Set(s_export, TextLayoutViewContributor.Object(
            new("title", TextLayoutViewContributor.Object(new KeyValuePair<string, DeckViewValue>("text", DeckViewValue.FromText(node.ExistingProperties?.Core.Title)))),
            new("language", DeckViewValue.FromToken(MissingLanguageRule.GetLanguage(node))),
            new("hiddenSlides", DeckViewValue.FromInteger(node.Slides.Count(static slide => slide.Hidden))),
            new("oleObjects", DeckViewValue.FromInteger(node.Slides.Sum(static slide => slide.Shapes.Descendants().OfType<OleObjectFrame>().Count()))),
            new("media", DeckViewValue.FromInteger(node.Slides.Sum(static slide => slide.Shapes.Descendants().OfType<MediaFrame>().Count()))),
            new("fonts", DeckViewValue.FromArray(GetFonts(node)))));
    }

    // A font that is not there is listed with its name, and then the one that takes its place: that one is in the file.
    private IEnumerable<DeckViewValue> GetFonts(Presentation presentation)
    {
        var found = new SortedDictionary<(string Name, int Style), FontFace>(s_byName);
        var missing = new SortedSet<string>(StringComparer.Ordinal);
        foreach (DeckFontUse use in DeckFontUse.Of(presentation.Slides, SharedFonts.For(presentation, fonts)))
        {
            LayoutItem item = use.Use.Item;
            if (item.Face is { } face)
            {
                _ = found.TryAdd((face.FamilyName, (face.IsBold ? 1 : 0) + (face.IsItalic ? 2 : 0)), face);
            }

            if (item.PrimarySubstitutions.Any(DeckFontViewContributor.IsMissing))
            {
                _ = missing.Add(item.Typeface.Trim());
            }
        }

        foreach (string name in missing)
        {
            yield return TextLayoutViewContributor.Object(new("name", DeckViewValue.FromText(name)), new("available", DeckViewValue.FromBoolean(false)));
        }

        foreach (((string name, int style), FontFace face) in found)
        {
            yield return TextLayoutViewContributor.Object(
                new("name", DeckViewValue.FromText(name)),
                new("style", DeckViewValue.FromToken(style switch { 1 => "bold", 2 => "italic", 3 => "boldItalic", _ => "regular" })),
                new("embedding", DeckViewValue.FromToken(NameOf(face.EmbeddingPermissions))),
                new("noSubsetting", DeckViewValue.FromBoolean(face.EmbeddingPermissions.HasFlag(FontEmbeddingPermissions.NoSubsetting))),
                new("available", DeckViewValue.FromBoolean(true)));
        }
    }

    // The bits of fsType; the least restrictive of several counts, as OpenType says.
    private static string NameOf(FontEmbeddingPermissions permissions)
    {
        return permissions.HasFlag(FontEmbeddingPermissions.BitmapOnly) ? "bitmapOnly"
            : permissions.HasFlag(FontEmbeddingPermissions.Editable) ? "editable"
            : permissions.HasFlag(FontEmbeddingPermissions.PreviewAndPrint) ? "previewPrint"
            : permissions.HasFlag(FontEmbeddingPermissions.Restricted) ? "restricted"
            : "installable";
    }
}
