// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace PowerSharp.SecurityScanning.Checks;

/// <summary>Reads schemes and hosts of link addresses and of the text of links. Nothing is resolved or opened. The addresses are untrusted data.</summary>
internal static class LinkAddress
{
    /// <summary>What <see cref="SchemeOf"/> says of an address without a scheme, which a consumer resolves against the place of the file.</summary>
    internal const string Relative = "relative";

    private const int MaxHostText = 512;

    // Generic top-level domains that a text without a scheme is taken for a domain with, beside those of two letters. A file name (deck.pptx) must not be one.
    private static readonly FrozenSet<string> s_genericDomains = new[]
    {
        "academy", "agency", "app", "bank", "biz", "blog", "business", "center", "cloud", "club", "com", "community", "company", "consulting", "dev", "digital", "edu",
        "email", "events", "finance", "global", "gov", "group", "health", "info", "int", "live", "media", "mil", "money", "net", "network", "news", "online", "org",
        "page", "pro", "services", "shop", "site", "software", "solutions", "space", "store", "support", "systems", "team", "tech", "today", "tools", "top", "travel",
        "website", "work", "world", "xyz",
    }.ToFrozenSet(StringComparer.Ordinal);

    // The country codes of ISO 3166-1 that are in use as domains, with eu and uk, without those that are better known as file extensions (md, pl, ps, py, rs, sh, so).
    private static readonly FrozenSet<string> s_countries = (
        "ac ad ae af ag al am ao aq ar as at au aw ax az ba bb bd be bf bg bh bi bj bm bn bo br bs bt bw by bz ca cc cd cf cg ch ci ck cl cm cn co cr cu cv cw cx cy cz "
        + "de dj dk dm do dz ec ee eg er es et eu fi fj fk fm fo fr ga gd ge gf gg gh gi gl gm gn gp gq gr gs gt gu gw gy hk hm hn hr ht hu id ie il im in io iq ir is it "
        + "je jm jo jp ke kg kh ki km kn kp kr kw ky kz la lb lc li lk lr ls lt lu lv ly ma mc me mg mh mk ml mm mn mo mp mq mr ms mt mu mv mw mx my mz na nc ne nf ng ni "
        + "nl no np nr nu nz om pa pe pf pg ph pk pm pn pr pt pw qa re ro ru rw sa sb sc sd se sg si sk sl sm sn sr ss st su sv sx sy sz tc td tf tg th tj tk tl tm tn to "
        + "tr tt tv tw tz ua ug uk us uy uz va vc ve vg vi vn vu wf ws ye yt za zm zw ai").Split(' ').ToFrozenSet(StringComparer.Ordinal);

    // Product names that read like a domain.
    private static readonly FrozenSet<string> s_products = new[] { "ASP.NET", "ADO.NET", "VB.NET", "ML.NET" }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>
    /// Gets the scheme of an address in lowercase: <c>file</c> also for a drive letter or a network path, and <see cref="Relative"/> for an address without one. A script or
    /// file scheme that is written with percent escapes, white space or control characters is found too.
    /// </summary>
    /// <param name="address">The address as the file has it.</param>
    /// <returns>The scheme, or an empty text for an address that stays in the document.</returns>
    internal static string SchemeOf(string address)
    {
        string text = address.TrimStart();
        for (int pass = 0; ; pass++)
        {
            string? scheme = HyperlinkUrl.GetScheme(text);
            if (scheme is { Length: 1 })
            {
                scheme = "file";
            }

            // Only what is dangerous counts when it had to be decoded: the colon of a relative "a%3Ab" makes no scheme.
            if (scheme is not null && (pass == 0 || IsScriptOrFile(scheme)))
            {
                return scheme;
            }

            string decoded = pass < 3 ? Uri.UnescapeDataString(text) : text;
            if (string.Equals(decoded, text, StringComparison.Ordinal))
            {
                break;
            }

            text = decoded;
        }

        text = address.TrimStart();
        return text.Length == 0 || text[0] == '#' ? string.Empty
            : text.StartsWith(@"\\", StringComparison.Ordinal) || text.StartsWith("//", StringComparison.Ordinal) ? "file"
            : Relative;
    }

    /// <summary>Tells whether following a link of a scheme runs a script or opens a local file.</summary>
    /// <param name="scheme">The scheme, in lowercase.</param>
    /// <returns>Whether it does.</returns>
    internal static bool IsScriptOrFile(string scheme)
    {
        return scheme == "file" || HyperlinkUrl.IsUnsafeScheme(scheme);
    }

    /// <summary>Gets the host of an http, https or ftp address in ASCII form.</summary>
    /// <param name="address">The address.</param>
    /// <returns>The host, or <see langword="null"/>.</returns>
    internal static string? HostOf(string address)
    {
        return Uri.TryCreate(address.Trim(), UriKind.Absolute, out Uri? uri) && uri.Scheme is "http" or "https" or "ftp" && uri.Host.Length > 0 ? ToAscii(uri.Host) : null;
    }

    /// <summary>Gets the host that the text of a link shows: of an address with a scheme or <c>www.</c> in it, or of a text that is a domain as a whole.</summary>
    /// <param name="text">The text of the link.</param>
    /// <returns>The host in ASCII form, or <see langword="null"/> when the text shows none.</returns>
    internal static string? HostShownIn(string text)
    {
        string visible = Visible(text);
        string[] words = visible.Split([' ', '\t', '\r', '\n', '\v', '\u00A0', '\u3000'], StringSplitOptions.RemoveEmptyEntries);
        foreach (string word in words)
        {
            string address = word.Trim('(', ')', '[', ']', '<', '>', '"', '\'', ',', ';', '.', '!', '?', '\u201C', '\u201D', '\u2018', '\u2019');
            bool hasScheme = address.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || address.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
            if (hasScheme)
            {
                return HostOf(address);
            }

            if (address.StartsWith("www.", StringComparison.OrdinalIgnoreCase) || (words.Length == 1 && LooksLikeDomain(address)))
            {
                return HostOf("https://" + address);
            }
        }

        return null;
    }

    /// <summary>Tells whether two hosts belong together: equal without <c>www.</c>, or one below the other.</summary>
    /// <param name="shown">The host in the text.</param>
    /// <param name="target">The host of the address.</param>
    /// <returns>Whether they do.</returns>
    internal static bool AreRelated(string shown, string target)
    {
        string left = WithoutWww(shown);
        string right = WithoutWww(target);
        return string.Equals(left, right, StringComparison.Ordinal)
            || right.EndsWith("." + left, StringComparison.Ordinal)
            || left.EndsWith("." + right, StringComparison.Ordinal);
    }

    private static string WithoutWww(string host)
    {
        return host.StartsWith("www.", StringComparison.Ordinal) ? host[4..] : host;
    }

    private static bool LooksLikeDomain(string word)
    {
        int end = word.AsSpan().IndexOfAny('/', '?', '#');
        string host = end < 0 ? word : word[..end];
        int colon = host.IndexOf(':', StringComparison.Ordinal);
        host = colon < 0 ? host : host[..colon];
        int dot = host.LastIndexOf('.');
        if (dot <= 0 || host.Length > MaxHostText || host.Contains('@', StringComparison.Ordinal) || s_products.Contains(host))
        {
            return false;
        }

        foreach (char value in host)
        {
            if (!char.IsLetterOrDigit(value) && value is not ('.' or '-') && !char.IsSurrogate(value) && char.GetUnicodeCategory(value) != UnicodeCategory.NonSpacingMark)
            {
                return false;
            }
        }

        return ToAscii(host) is { } ascii
            && ascii[(ascii.LastIndexOf('.') + 1)..] is { } top
            && (s_genericDomains.Contains(top) || s_countries.Contains(top) || top.StartsWith("xn--", StringComparison.Ordinal));
    }

    // The text as a reader sees it: without format characters such as the zero width space, and with the other full stops of IDNA as dots.
    private static string Visible(string text)
    {
        var visible = new StringBuilder(text.Length);
        foreach (char value in text)
        {
            if (value is '\u3002' or '\uFF0E' or '\uFF61')
            {
                _ = visible.Append('.');
            }
            else if (char.GetUnicodeCategory(value) != UnicodeCategory.Format)
            {
                _ = visible.Append(value);
            }
        }

        return visible.ToString();
    }

    private static string? ToAscii(string host)
    {
        // The address of an IPv6 host has colons, which no domain has.
        string name = host.TrimEnd('.');
        if (name.Length == 0 || name.Length > MaxHostText || name.Contains(':', StringComparison.Ordinal))
        {
            return name.Length == 0 ? null : name.ToLowerInvariant();
        }

        try
        {
            return new IdnMapping { AllowUnassigned = true }.GetAscii(name).ToLowerInvariant();
        }
        catch (ArgumentException)
        {
            // Not a domain by the rules of IDNA; it is compared as it is.
            return name.ToLowerInvariant();
        }
    }
}
