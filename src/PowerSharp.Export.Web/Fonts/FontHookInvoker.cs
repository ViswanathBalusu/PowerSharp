// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Export.Svg.Text;
using PowerSharp.Export.Web.Diagnostics;
using PowerSharp.Graphics.Text;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Export.Web.Fonts;

/// <summary>
/// Decides which faces are not carried but named: the excluded families (FR-WEB-072) and those that the hook or the resource policy of the caller refuses (T30.05.03,
/// FR-WEB-074, FR-WEB-110). Both are asked once for each face, before text is written with it, and never about a font whose license forbids embedding.
/// </summary>
internal sealed class FontHookInvoker
{
    private readonly HtmlExportSession _session;
    private readonly HashSet<string> _excluded;
    private readonly Dictionary<FontFaceIdentity, bool> _answers = [];

    /// <summary>Creates the invoker of an export.</summary>
    /// <param name="session">The export.</param>
    public FontHookInvoker(HtmlExportSession session)
    {
        _session = session;
        _excluded = session.Options.Fonts.ExcludedFamilies.Select(static name => name.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Tells whether text of a face names its family.</summary>
    /// <param name="face">The face.</param>
    /// <returns><see langword="true"/> when the face is not carried.</returns>
    public bool IsNamed(FontFace face)
    {
        ArgumentNullException.ThrowIfNull(face);
        if (_excluded.Contains(face.FamilyName) || (face.TypographicFamilyName is { } family && _excluded.Contains(family)))
        {
            return true;
        }

        Func<HtmlFontContext, bool>? hook = _session.Options.Hooks?.Font;
        if ((hook is null && !_session.Policy.HasPolicy) || !SvgFontEmbedder.MayEmbed(face))
        {
            return false;
        }

        FontFaceIdentity identity = ((IFontFaceRef)face).Identity;
        if (!_answers.TryGetValue(identity, out bool isNamed))
        {
            isNamed = (hook is not null && !Ask(hook, face)) || _session.Fonts.IsIgnored(face);
            _answers.Add(identity, isNamed);
        }

        return isNamed;
    }

    private bool Ask(Func<HtmlFontContext, bool> hook, FontFace face)
    {
        FontStyleFlags style = (face.IsBold ? FontStyleFlags.Bold : FontStyleFlags.Regular) | (face.IsItalic ? FontStyleFlags.Italic : FontStyleFlags.Regular);
        ReadOnlyMemory<byte> data = face.GetFontProgram();
        string mediaType = data.Span.StartsWith("OTTO"u8) ? "font/otf" : "font/ttf";
        bool answer;
        try
        {
            answer = hook(new HtmlFontContext(face.FamilyName, style, mediaType, data));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            WebExportException.Throw(_session.Reporter, DiagnosticDescriptors.HookThrew, "The font hook failed.", innerException: exception);
            throw;
        }

        _session.ThrowIfChanged();
        return answer;
    }
}
