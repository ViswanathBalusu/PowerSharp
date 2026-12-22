// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Text;
using PowerSharp.Export.Svg.Writer;
using PowerSharp.Graphics.Tags;
using PowerSharp.Shapes;

namespace PowerSharp.Export.Svg.Accessibility;

/// <summary>
/// The accessibility markup of an SVG page (spec 29 FR-SVG-083 to FR-SVG-085, FR-SVG-017, SR-SVG-006, section 6.7): the roles and the title of the
/// root, the <c>role</c>, <c>aria-label</c> and <c>aria-hidden</c> of shape groups and of structure tags, and the rule that the document order of
/// the elements is the reading order. Everything here is written only when the <c>Accessibility</c> option is on; the callers decide that.
/// </summary>
/// <remarks>
/// <para>
/// <b>Root (FR-SVG-083).</b> <see cref="WriteRootAttributes"/> adds <c>role="graphics-document"</c>, <c>aria-roledescription="slide"</c> and
/// <c>aria-labelledby="{prefix}title"</c> to the open start tag of the root, after the attributes of <see cref="SvgRootWriter"/> (the language is
/// among them). <see cref="WriteTitle"/> then writes <c>&lt;title id="{prefix}title"&gt;</c> as the first child, before the <c>&lt;defs&gt;</c>
/// (FR-SVG-013). <see cref="ResolveTitle"/> gives the text: the slide title with every run of white space folded to one space, trimmed, at most
/// 255 UTF-16 units, or, when nothing is left, the fallback of FR-PDF-250 (<c>Slide {0}</c> with the slide number). The page writes the title with
/// <c>Accessibility</c> on only; with it off the spec asks for none, and a <c>&lt;title&gt;</c> child of the root would show as a tooltip.
/// </para>
/// <para>
/// <b>Shapes (FR-SVG-084, section 6.7).</b> <see cref="ForShape(Shape, Func{Shape, bool}?)"/> decides from the shape: a decorative shape
/// (<see cref="Shape.IsDecorative"/>) is <c>aria-hidden="true"</c> and nothing else. A shape with alternate text (the title or the text of
/// <see cref="Shape.AltTextTitle"/> and <see cref="Shape.AltText"/>, named by <see cref="Shape.GetAccessibleName"/> so that agents and exporters
/// share one rule, FR-SHP-030) gets an <c>aria-label</c> and a role: <c>img</c> for a picture, chart, SmartArt, OLE object, media, zoom, 3-D model, ink, an
/// unknown graphic frame or content part, a connector and a shape that hosts no text; <c>group</c> for a group shape, a table, and a shape that
/// hosts text (an <c>img</c> role would make its text unreadable). A shape without alternate text gets nothing: its text is read in order. The
/// kind-by-kind rule is <see cref="ForKind"/>.
/// </para>
/// <para>
/// <b>Tags (SR-SVG-006).</b> <see cref="ForTag"/> maps a structure tag to the same three attributes and nothing else. A figure or formula with
/// alternate text is <c>img</c> with the label; one whose alternate text is present and empty is decorative (<c>aria-hidden</c>), as
/// <see cref="StructureTag.AlternateText"/> defines; any other role with alternate text is a <c>group</c> with the label. The page emitter writes a
/// group for such a tag with <see cref="Write"/>; it still writes none for a tag without attributes.
/// </para>
/// <para>
/// <b>Callbacks.</b> <see cref="CreateShapeAction"/> puts <see cref="Apply"/> in front of the <c>onShape</c> callback of FR-SVG-086. The defaults are set
/// first and the callback then replaces any of them, so a label that a callback sets with <c>SetAriaLabel</c> wins over the alternate text (the spec
/// is silent; the author's explicit label is the more specific one). A callback does not make a decorative shape visible to assistive
/// technology: <c>aria-hidden</c> stays unless the callback sets the attribute itself.
/// </para>
/// <para>
/// <b>Reading order (FR-SVG-085).</b> Nothing is reordered: elements are written in display-list order, which scene construction emits as the reading
/// order. <see cref="StructureTag.ReadingOrder"/> is not used, because moving an element in an SVG changes its z-order.
/// </para>
/// </remarks>
internal static class SvgAccessibilityWriter
{
    /// <summary>The role of the root element (FR-SVG-083).</summary>
    public const string DocumentRole = "graphics-document";

    /// <summary>The <c>aria-roledescription</c> of the root element (FR-SVG-083).</summary>
    public const string SlideRoleDescription = "slide";

    /// <summary>The role of a picture or any other graphic with alternate text (FR-SVG-084).</summary>
    public const string ImageRole = "img";

    /// <summary>The role of a group, a table or a text shape with alternate text (section 6.7).</summary>
    public const string GroupRole = "group";

    /// <summary>The most UTF-16 units that the title of the page holds (FR-PDF-250).</summary>
    public const int MaxTitleLength = 255;

    /// <summary>The text of the title of a slide that has none; <c>{0}</c> is the slide number (FR-PDF-250).</summary>
    public const string DefaultFallbackTitle = "Slide {0}";

    private const string TitleIdSuffix = "title";

    /// <summary>Gets the ID of the <c>&lt;title&gt;</c> element: the ID prefix followed by <c>title</c>, which the page emitter keeps free (FR-SVG-016).</summary>
    /// <param name="idPrefix">The ID prefix of the export, or empty.</param>
    /// <returns>The ID.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="idPrefix"/> is <see langword="null"/>.</exception>
    public static string TitleId(string idPrefix)
    {
        ArgumentNullException.ThrowIfNull(idPrefix);
        return string.Concat(idPrefix, TitleIdSuffix);
    }

    /// <summary>Gives the text of the title of a page (FR-SVG-083).</summary>
    /// <param name="slideTitle">The title text of the slide, or <see langword="null"/> or empty when it has none.</param>
    /// <param name="slideNumber">The number of the slide, one or more, for the fallback.</param>
    /// <param name="fallbackFormat">The fallback with <c>{0}</c> for the slide number, or <see langword="null"/> for <see cref="DefaultFallbackTitle"/>.</param>
    /// <returns>The title with every run of white space (line breaks and tabs included) folded to one space, trimmed and cut to <see cref="MaxTitleLength"/>; never empty unless the fallback is.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="slideNumber"/> is less than one.</exception>
    public static string ResolveTitle(string? slideTitle, int slideNumber, string? fallbackFormat = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(slideNumber, 1);
        string title = Fold(slideTitle);
        if (title.Length != 0)
        {
            return title;
        }

        // A plain replacement of {0}: the fallback is text of the options, and a stray brace in it must not fail the export.
        string format = fallbackFormat ?? DefaultFallbackTitle;
        return Fold(format.Replace("{0}", slideNumber.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal));
    }

    /// <summary>Adds the accessibility attributes of the root to its open start tag (FR-SVG-083).</summary>
    /// <param name="writer">The writer, with the start tag of the root element open.</param>
    /// <param name="idPrefix">The ID prefix of the export, or empty; <see cref="WriteTitle"/> must use the same.</param>
    /// <param name="roleDescription">The <c>aria-roledescription</c>, or <see langword="null"/> for a slide.</param>
    /// <returns>The writer.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="writer"/> has not exactly one element open.</exception>
    public static SvgXmlWriter WriteRootAttributes(SvgXmlWriter writer, string idPrefix, string? roleDescription = null)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(idPrefix);
        RequireRoot(writer);
        return writer
            .Attribute("role", DocumentRole)
            .Attribute("aria-roledescription", roleDescription ?? SlideRoleDescription)
            .Attribute("aria-labelledby", TitleId(idPrefix));
    }

    /// <summary>Writes <c>&lt;title id="{prefix}title"&gt;</c> with the title of the page as the first child of the root (FR-SVG-083).</summary>
    /// <param name="writer">The writer, with the root element open and nothing written inside it yet.</param>
    /// <param name="idPrefix">The ID prefix of the export, or empty.</param>
    /// <param name="title">The text, as <see cref="ResolveTitle"/> gives it.</param>
    /// <returns>The writer.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="writer"/> has not exactly one element open.</exception>
    public static SvgXmlWriter WriteTitle(SvgXmlWriter writer, string idPrefix, string title)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(idPrefix);
        ArgumentNullException.ThrowIfNull(title);
        RequireRoot(writer);
        return writer
            .StartElement("title")
            .Attribute("id", TitleId(idPrefix))
            .Text(title)
            .EndElement();
    }

    /// <summary>Decides the accessibility attributes of a shape group (FR-SVG-084, section 6.7).</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="hostsText">
    /// Tells whether a shape of kind <see cref="ShapeKind.AutoShape"/> or <see cref="ShapeKind.TextBox"/> holds text. The document model has no
    /// public text for these shapes yet, so the default assumes that both do, which gives <c>group</c> and never hides text behind an <c>img</c>;
    /// pass a probe when the text is known.
    /// </param>
    /// <returns>The attributes; <see cref="SvgAccessibilityAttributes.None"/> for a shape that needs none.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="shape"/> is <see langword="null"/>.</exception>
    public static SvgAccessibilityAttributes ForShape(Shape shape, Func<Shape, bool>? hostsText = null)
    {
        ArgumentNullException.ThrowIfNull(shape);
        string? label = HasAlternateText(shape) ? shape.GetAccessibleName() : null;
        bool text = shape.Kind is ShapeKind.AutoShape or ShapeKind.TextBox && (hostsText?.Invoke(shape) ?? true);
        return ForKind(shape.Kind, shape.IsDecorative, label, text);
    }

    /// <summary>Decides the accessibility attributes from the kind of a shape and what is known about it; the rule behind <see cref="ForShape(Shape, Func{Shape, bool}?)"/>.</summary>
    /// <param name="kind">The kind of the shape.</param>
    /// <param name="isDecorative">Whether the shape is marked decorative.</param>
    /// <param name="label">The accessible name from the alternate text, or <see langword="null"/> or white space for none.</param>
    /// <param name="hostsText">Whether the shape holds text of its own.</param>
    /// <returns>The attributes.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a defined value.</exception>
    public static SvgAccessibilityAttributes ForKind(ShapeKind kind, bool isDecorative, string? label, bool hostsText)
    {
        if ((uint)kind > (uint)ShapeKind.UnknownShape)
        {
            throw new ArgumentOutOfRangeException(nameof(kind), (int)kind, "The value is not a defined ShapeKind.");
        }

        if (isDecorative)
        {
            return SvgAccessibilityAttributes.Hide();
        }

        if (string.IsNullOrWhiteSpace(label))
        {
            return SvgAccessibilityAttributes.None;
        }

        string role = kind switch
        {
            ShapeKind.Group or ShapeKind.Table => GroupRole,
            ShapeKind.AutoShape or ShapeKind.TextBox => hostsText || kind == ShapeKind.TextBox ? GroupRole : ImageRole,
            _ => ImageRole,
        };
        return new SvgAccessibilityAttributes(role, label, Hidden: false);
    }

    /// <summary>Decides the accessibility attributes of a structure tag (SR-SVG-006).</summary>
    /// <param name="tag">The tag.</param>
    /// <returns>The attributes; <see cref="SvgAccessibilityAttributes.None"/> for a tag without alternate text.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="tag"/> is <see langword="null"/>.</exception>
    public static SvgAccessibilityAttributes ForTag(StructureTag tag)
    {
        ArgumentNullException.ThrowIfNull(tag);
        string? alternate = tag.AlternateText;
        if (alternate is null)
        {
            return SvgAccessibilityAttributes.None;
        }

        bool graphic = tag.Role is StructureRole.Figure or StructureRole.Formula;
        if (string.IsNullOrWhiteSpace(alternate))
        {
            // Present and empty: the element needs no alternate text, which is what decorative means (StructureTag). Only a graphic can be it.
            return graphic ? SvgAccessibilityAttributes.Hide() : SvgAccessibilityAttributes.None;
        }

        return new SvgAccessibilityAttributes(graphic ? ImageRole : GroupRole, alternate, Hidden: false);
    }

    /// <summary>Sets the attributes on a shape group, replacing what is there under the same names (<c>role</c>, <c>aria-label</c>, <c>aria-hidden</c>).</summary>
    /// <param name="group">The group that is about to be written.</param>
    /// <param name="attributes">The attributes.</param>
    /// <exception cref="ArgumentNullException"><paramref name="group"/> is <see langword="null"/>.</exception>
    public static void Apply(SvgShapeGroup group, SvgAccessibilityAttributes attributes)
    {
        ArgumentNullException.ThrowIfNull(group);
        if (attributes.Role is { } role)
        {
            group.SetAttribute("role", role);
        }

        if (attributes.Label is { } label)
        {
            group.SetAttribute("aria-label", label);
        }

        if (attributes.Hidden)
        {
            group.SetAttribute("aria-hidden", "true");
        }
    }

    /// <summary>Writes the attributes on the open start tag of a group in the page body, in the order <c>role</c>, <c>aria-label</c>, <c>aria-hidden</c>.</summary>
    /// <param name="body">The buffer, with a start tag open.</param>
    /// <param name="attributes">The attributes.</param>
    /// <returns>The buffer.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="body"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The buffer is sealed or no start tag is open.</exception>
    public static SvgPageBuffer Write(SvgPageBuffer body, SvgAccessibilityAttributes attributes)
    {
        ArgumentNullException.ThrowIfNull(body);
        if (attributes.Role is { } role)
        {
            _ = body.Attribute("role", role);
        }

        if (attributes.Label is { } label)
        {
            _ = body.Attribute("aria-label", label);
        }

        if (attributes.Hidden)
        {
            _ = body.Attribute("aria-hidden", "true");
        }

        return body;
    }

    /// <summary>
    /// Makes the <c>onShape</c> action of the page emitter: it sets the attributes of <see cref="ForShape(Shape, Func{Shape, bool}?)"/> on the group
    /// and then runs the callback, which therefore sees them and may replace them.
    /// </summary>
    /// <param name="lookup">Finds the model node of a ref; a ref that is not a shape gets no attributes.</param>
    /// <param name="accessibility">The <c>Accessibility</c> option; with <see langword="false"/> the callback is returned unchanged.</param>
    /// <param name="callback">The action of the formatting callbacks (<see cref="SvgCallbackInvoker.InvokeShape"/>), or <see langword="null"/>.</param>
    /// <param name="hostsText">The probe of <see cref="ForShape(Shape, Func{Shape, bool}?)"/>, or <see langword="null"/>.</param>
    /// <returns>The action, or <see langword="null"/> when there is nothing to run.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="lookup"/> is <see langword="null"/>.</exception>
    public static Action<SvgShapeGroup>? CreateShapeAction(
        SvgModelLookup lookup,
        bool accessibility,
        Action<SvgShapeGroup>? callback,
        Func<Shape, bool>? hostsText = null)
    {
        ArgumentNullException.ThrowIfNull(lookup);
        if (!accessibility)
        {
            return callback;
        }

        return group =>
        {
            if (lookup(group.Ref) is Shape shape)
            {
                Apply(group, ForShape(shape, hostsText));
            }

            callback?.Invoke(group);
        };
    }

    private static bool HasAlternateText(Shape shape)
    {
        return !string.IsNullOrWhiteSpace(shape.AltTextTitle) || !string.IsNullOrWhiteSpace(shape.AltText);
    }

    private static void RequireRoot(SvgXmlWriter writer)
    {
        if (writer.Depth != 1)
        {
            throw new ArgumentException("The root element, and only it, is open.", nameof(writer));
        }
    }

    // Every run of white space becomes one space; no space at either end; at most MaxTitleLength units, never half a surrogate pair.
    private static string Fold(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        var result = new StringBuilder(Math.Min(text.Length, MaxTitleLength));
        bool pendingSpace = false;
        foreach (char c in text)
        {
            if (char.IsWhiteSpace(c))
            {
                pendingSpace = result.Length > 0;
                continue;
            }

            if (result.Length + (pendingSpace ? 1 : 0) >= MaxTitleLength)
            {
                break;
            }

            if (pendingSpace)
            {
                _ = result.Append(' ');
                pendingSpace = false;
            }

            _ = result.Append(c);
        }

        if (result.Length > 0 && char.IsHighSurrogate(result[^1]))
        {
            result.Length--;
        }

        return result.ToString();
    }
}

/// <summary>
/// The accessibility attributes of one element: a <c>role</c>, an <c>aria-label</c> and <c>aria-hidden="true"</c> (spec 29 section 6.7). A hidden
/// element has neither role nor label.
/// </summary>
/// <param name="Role">The ARIA role, or <see langword="null"/> for none.</param>
/// <param name="Label">The label, or <see langword="null"/> for none.</param>
/// <param name="Hidden">Whether the element is hidden from assistive technology.</param>
internal readonly record struct SvgAccessibilityAttributes(string? Role, string? Label, bool Hidden)
{
    /// <summary>Gets the attributes of an element that needs none.</summary>
    public static SvgAccessibilityAttributes None => default;

    /// <summary>Gets a value that says whether there is nothing to write.</summary>
    public bool IsEmpty => Role is null && Label is null && !Hidden;

    /// <summary>Gets the attributes of decorative content: <c>aria-hidden="true"</c> and nothing else.</summary>
    /// <returns>The attributes.</returns>
    public static SvgAccessibilityAttributes Hide()
    {
        return new SvgAccessibilityAttributes(null, null, Hidden: true);
    }
}
