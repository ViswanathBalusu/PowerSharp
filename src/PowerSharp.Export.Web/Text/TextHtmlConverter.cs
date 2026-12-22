// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using PowerSharp.Export.Web.Diagnostics;
using PowerSharp.Export.Web.Html;
using PowerSharp.Export.Web.Semantic;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Values;
using PowerSharp.RichText;
using PowerSharp.Themes;

namespace PowerSharp.Export.Web.Text;

// FR-WEB-130: the paragraphs of a text, in lists where they have bullets, with a span for each run.
internal sealed class TextHtmlConverter
{
    private const string PagePath = "index.html";

    private readonly TextBody _text;
    private readonly TextToHtmlOptions _options;
    private readonly DiagnosticsReporter _reporter;
    private readonly IColorContext _colors;
    private readonly FontScheme? _fonts;
    private readonly Presentation? _presentation;
    private readonly int? _slideNumber;
    private readonly WebResourceRegistry _registry;
    private readonly ResourcePolicyEvaluator _policy;

    public TextHtmlConverter(TextBody text, TextToHtmlOptions options)
    {
        _text = text;
        _options = options;
        _reporter = options.CreateReporter();
        _presentation = text.Owner?.Presentation;
        SlideBase? slide = null;
        for (ModelNode? node = text.Owner; node is not null && slide is null; node = node.Parent)
        {
            slide = node as SlideBase;
        }

        EffectiveTheme? theme = slide?.GetEffectiveTheme();
        _colors = theme is null ? new NoTheme() : theme;
        _fonts = theme?.Fonts;
        _slideNumber = (slide as Slide)?.Number;
        _registry = new WebResourceRegistry(options.Resources, HtmlDocumentHeader.ProductVersion, resourceUrl: null);
        _policy = new ResourcePolicyEvaluator(new HtmlExportOptions { ResourcePolicy = options.ResourcePolicy }, _registry, new ContentSecurityPolicyBuilder(), () => _reporter);
    }

    public string Write(int first, int count)
    {
        using var output = new StringWriter(new StringBuilder(), CultureInfo.InvariantCulture) { NewLine = "\n" };
        using (var writer = new HtmlWriter(output))
        {
            var lists = new ListNester(writer);
            for (int i = first; i < first + count; i++)
            {
                WriteParagraph(writer, lists, _text.Paragraphs[i]);
            }

            lists.Close();
        }

        return output.ToString();
    }

    private void WriteParagraph(HtmlWriter writer, ListNester lists, Paragraph paragraph)
    {
        bool isAll = _options.Inheritance == TextInheritanceScope.All;
        List<ParagraphProperties> chain = GetChain(paragraph);
        EffectiveParagraphProperties effective = paragraph.GetEffective();
        ParagraphValues values = isAll ? ParagraphStyleMapper.Effective(effective) : ParagraphStyleMapper.Declared(chain);

        // A bullet is what the scope declares; its number counts the paragraphs before it in any scope.
        Bullet? declared = null;
        foreach (ParagraphProperties properties in chain)
        {
            declared ??= properties.Bullet;
        }

        bool isItem = isAll ? effective.Bullet.IsVisible : declared is not null and not Bullet.None && effective.Bullet.IsVisible;
        BulletMarkup? bullet = null;
        if (isItem)
        {
            BulletColor? color = null;
            BulletSize? size = null;
            BulletTypeface? font = null;
            foreach (ParagraphProperties properties in chain)
            {
                color ??= properties.BulletColor;
                size ??= properties.BulletSize;
                font ??= properties.BulletFont;
            }

            if (isAll)
            {
                EffectiveBullet shown = effective.Bullet;
                color ??= shown is { ColorFollowsText: false, Color: { } own } ? new BulletColor.Explicit(own) : null;
                size ??= shown.Size;
                font ??= shown is { FontFollowsText: false, Font: { } face } ? new BulletTypeface.Explicit(new TextFont(face.Typeface)) : null;
            }

            bullet = BulletMapper.Map(effective.Bullet, color, size, font, _colors);
            lists.BeginItem(effective.Level, bullet.Scheme, bullet.Number);
        }
        else
        {
            lists.Close();
            _ = writer.StartElement("p");
        }

        if (values.RightToLeft == true)
        {
            _ = writer.Attribute("dir", "rtl");
        }

        var style = new StringBuilder(ParagraphStyleMapper.Map(values, isItem));
        if (bullet?.ListStyle is { } list)
        {
            RunStyleMapper.Add(style, "list-style-type", list);
        }

        if (style.Length != 0)
        {
            _ = writer.Attribute("style", style.ToString());
        }

        if (bullet is not null)
        {
            WriteBullet(writer, bullet);
        }

        WriteItems(writer, paragraph, chain);
        if (!isItem)
        {
            _ = writer.EndElement().NewLine();
        }
    }

    // The property sets of a paragraph in the scope, the nearest first. In the scope of everything they only name what a bullet declares.
    private List<ParagraphProperties> GetChain(Paragraph paragraph)
    {
        var chain = new List<ParagraphProperties> { paragraph.Properties };
        if (_options.Inheritance != TextInheritanceScope.ParagraphOnly)
        {
            if (_text.ListStyle.GetLevel(Math.Clamp(paragraph.Level, 0, 8)) is { } level)
            {
                chain.Add(level);
            }

            if (_text.ListStyle.DefaultLevel is { } fallback)
            {
                chain.Add(fallback);
            }
        }

        return chain;
    }

    private void WriteBullet(HtmlWriter writer, BulletMarkup bullet)
    {
        if (bullet.Picture is { } picture)
        {
            WritePictureBullet(writer, picture, bullet.SpanStyle);
        }
        else if (bullet.Label is not null)
        {
            _ = writer.StartElement("span").Attribute("aria-hidden", "true");
            if (bullet.SpanStyle.Length != 0)
            {
                _ = writer.Attribute("style", bullet.SpanStyle);
            }

            _ = writer.Text(bullet.Label + " ").EndElement();
        }
    }

    private void WritePictureBullet(HtmlWriter writer, Pictures.ImageReference picture, string spanStyle)
    {
        if (_presentation?.Images.Find(picture.Id) is not { } image)
        {
            return;
        }

        WebResource resource = _registry.Register(WebResourceKind.Picture, image.Reference.ContentType ?? "application/octet-stream", image.ReadAllBytes());
        if (_policy.Resolve(resource, embed: _options.Resources is null, PagePath, CspDirective.Image, CancellationToken.None) is not { } url)
        {
            return;
        }

        _ = writer.StartElement("span").Attribute("aria-hidden", "true");
        if (spanStyle.Length != 0)
        {
            _ = writer.Attribute("style", spanStyle);
        }

        _ = writer.StartElement("img");
        ResourcePolicyEvaluator.WriteUrl(writer, "src", url);
        _ = writer.Attribute("alt", string.Empty).Attribute("style", "height:0.8em").EndElement().Text(" ").EndElement();
    }

    private void WriteItems(HtmlWriter writer, Paragraph paragraph, List<ParagraphProperties> chain)
    {
        var items = new List<(InlineItem Item, RunValues? Values)>();
        foreach (InlineItem item in paragraph.Items)
        {
            string text = InlineContentMapper.GetText(item, _slideNumber);
            if (item is Run or TextField && text.Length != 0)
            {
                items.Add((item, GetRunValues(item, text, chain)));
            }
            else if (item is LineBreak or Equations.MathItem)
            {
                items.Add((item, null));
            }
        }

        if (items.Count == 0)
        {
            // FR-WEB-135: an empty paragraph keeps its line.
            _ = writer.StartElement("br").EndElement();
            return;
        }

        for (int i = 0; i < items.Count;)
        {
            Hyperlink? link = items[i].Values?.Link;
            int end = i + 1;
            while (end < items.Count && link is not null && (items[end].Values is null ? items[end].Item is LineBreak : Equals(items[end].Values!.Link, link)))
            {
                end++;
            }

            bool isLink = link is not null && BeginLink(writer, link);
            for (; i < end; i++)
            {
                WriteItem(writer, items[i].Item, items[i].Values);
            }

            if (isLink)
            {
                _ = writer.EndElement();
            }
        }

        // A break at the end of a block shows no line without a second one.
        if (items[^1].Item is LineBreak)
        {
            _ = writer.StartElement("br").EndElement();
        }
    }

    private void WriteItem(HtmlWriter writer, InlineItem item, RunValues? values)
    {
        switch (item)
        {
            case LineBreak:
                _ = writer.StartElement("br").EndElement();
                return;
            case Equations.MathItem math:
                InlineContentMapper.WriteMath(writer, math, _options.MathAsMathML);
                return;
            default:
                break;
        }

        (string outer, string inner) = RunStyleMapper.Map(values!);
        _ = writer.StartElement("span");
        if (values!.Language is { Length: > 0 } language && LanguageTag.IsWellFormed(language))
        {
            _ = writer.Attribute("lang", language);
        }

        if (values.IsRightToLeft)
        {
            _ = writer.Attribute("dir", "rtl");
        }

        if (outer.Length != 0)
        {
            _ = writer.Attribute("style", outer);
        }

        if (inner.Length != 0)
        {
            _ = writer.StartElement("span").Attribute("style", inner);
        }

        InlineContentMapper.WriteText(writer, InlineContentMapper.GetText(item, _slideNumber));
        if (inner.Length != 0)
        {
            _ = writer.EndElement();
        }

        _ = writer.EndElement();
    }

    private RunValues GetRunValues(InlineItem item, string text, List<ParagraphProperties> chain)
    {
        if (_options.Inheritance == TextInheritanceScope.All)
        {
            EffectiveRunProperties effective = item is Run run ? run.GetEffective() : ((TextField)item).GetEffective();
            return RunStyleMapper.Effective(effective, text, _colors);
        }

        var runs = new List<RunProperties> { item is Run own ? own.Properties : ((TextField)item).Properties };
        foreach (ParagraphProperties properties in chain)
        {
            runs.Add(properties.DefaultRunProperties);
        }

        return RunStyleMapper.Declared(runs, text, _colors, _fonts);
    }

    // A fragment has no pages to go to, so only addresses are links.
    private bool BeginLink(HtmlWriter writer, Hyperlink link)
    {
        if (link.Url is not { Length: > 0 } address || UrlPolicy.Filter(address, UrlUse.Link, _reporter) is not { } href)
        {
            return false;
        }

        _ = writer.StartElement("a");
        _ = UrlPolicy.WriteLink(writer, href, openExternalInNewTab: false, reporter: null);
        if (!string.IsNullOrWhiteSpace(link.Tooltip))
        {
            _ = writer.Attribute("title", HtmlExportSession.OneLine(link.Tooltip));
        }

        return true;
    }

    // A text that is not on a slide has no theme: colors of a scheme have no value.
    private sealed class NoTheme : IColorContext
    {
        public SystemColorPolicy SystemColors => SystemColorPolicy.Default;

        public ColorSpec? GetSchemeColor(SchemeColor slot)
        {
            return null;
        }
    }
}
