// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Diagnostics;

namespace PowerSharp.RichText;

/// <summary>Evaluates fields (spec 11 section 6.4, FR-TXT-162 to FR-TXT-167). It reads the model and changes nothing.</summary>
internal static class FieldEvaluator
{
    /// <summary>What a slide number shows on a page that has none (spec 11 section 6.4.1): U+2039, the number sign and U+203A.</summary>
    internal const string NumberPlaceholder = "\u2039#\u203a";

    /// <summary>Returns the text that a field shows.</summary>
    /// <param name="field">The field.</param>
    /// <param name="context">The context of the page.</param>
    /// <returns>The value of a known type; the cached text of an unknown type, and of a header or footer whose text is not set.</returns>
    internal static string Evaluate(TextField field, FieldContext context)
    {
        FieldType type = field.Type;
        if (context.UseCachedText)
        {
            return field.CachedText;
        }

        switch (type.Kind)
        {
            case FieldKind.SlideNumber:
                return context.SlideNumber is { } number ? number.ToString(CultureInfo.InvariantCulture) : NumberPlaceholder;
            case FieldKind.DateTime:
                return DateTimeFieldFormatter.Format(type, context.TimeProvider.GetLocalNow().DateTime, context.Language ?? field.GetEffective().Language);
            case FieldKind.Header:
                return string.IsNullOrEmpty(context.HeaderText) ? field.CachedText : context.HeaderText;
            case FieldKind.Footer:
                return string.IsNullOrEmpty(context.FooterText) ? field.CachedText : context.FooterText;
            default:
                // Once per token: the reporter drops the reports that repeat a key.
                field.Presentation?.EditDiagnostics?.Report(DiagnosticDescriptors.UnknownFieldType, deduplicationKey: "unknownFieldType:" + type.Token);
                return field.CachedText;
        }
    }
}

/// <content>The evaluation.</content>
public sealed partial class TextField
{
    /// <summary>
    /// Gets the text that the field shows in <paramref name="context"/>, without changing <see cref="CachedText"/>: a slide number, a date or time, or the header or
    /// footer text. A field of an unknown type shows its cached text (FR-TXT-167), and so does a header or footer field when the context has no text for it.
    /// </summary>
    /// <param name="context">The context, for example that of <see cref="FieldContext.For"/>.</param>
    /// <returns>The text.</returns>
    /// <exception cref="System.ArgumentNullException"><paramref name="context"/> is <see langword="null"/>.</exception>
    public string Evaluate(FieldContext context)
    {
        System.ArgumentNullException.ThrowIfNull(context);
        return FieldEvaluator.Evaluate(this, context);
    }
}
