// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text;

namespace PowerSharp.Primitives.Colors;

/// <summary>
/// The exact, case-sensitive schema tokens of <see cref="SchemeColor"/> (<c>ST_SchemeColorVal</c>) and
/// <see cref="SystemColor"/> (<c>ST_SystemColorVal</c>), and the lookups between members and tokens (FR-CORE-140).
/// </summary>
/// <remarks>
/// The tables are built once and never change. Looking up a token from UTF-16 or UTF-8 characters, and getting the
/// token of a member, do not allocate. A token that is not in the schema, including one that differs only in case
/// (<c>Accent1</c>), maps to <see cref="SchemeColor.Unknown"/> or <see cref="SystemColor.Unknown"/>; the caller keeps
/// the raw token in <see cref="ColorSpec.UnknownToken"/>. The <c>Unknown</c> members have no token of their own.
/// </remarks>
public static class ColorTokens
{
    // Tokens in the member order of the enumerations; the order of the array is the numeric value of the member.
    private static readonly TokenTable s_scheme = new(
    [
        "bg1",
        "tx1",
        "bg2",
        "tx2",
        "accent1",
        "accent2",
        "accent3",
        "accent4",
        "accent5",
        "accent6",
        "hlink",
        "folHlink",
        "phClr",
        "dk1",
        "lt1",
        "dk2",
        "lt2",
    ]);

    private static readonly TokenTable s_system = new(
    [
        "scrollBar",
        "background",
        "activeCaption",
        "inactiveCaption",
        "menu",
        "window",
        "windowFrame",
        "menuText",
        "windowText",
        "captionText",
        "activeBorder",
        "inactiveBorder",
        "appWorkspace",
        "highlight",
        "highlightText",
        "btnFace",
        "btnShadow",
        "grayText",
        "btnText",
        "inactiveCaptionText",
        "btnHighlight",
        "3dDkShadow",
        "3dLight",
        "infoText",
        "infoBk",
        "hotLight",
        "gradientActiveCaption",
        "gradientInactiveCaption",
        "menuHighlight",
        "menuBar",
    ]);

    /// <summary>Gets the number of <c>ST_SchemeColorVal</c> tokens, which is the number of <see cref="SchemeColor"/> members except <see cref="SchemeColor.Unknown"/>.</summary>
    public static int SchemeColorCount => s_scheme.Count;

    /// <summary>Gets the number of <c>ST_SystemColorVal</c> tokens, which is the number of <see cref="SystemColor"/> members except <see cref="SystemColor.Unknown"/>.</summary>
    public static int SystemColorCount => s_system.Count;

    /// <summary>Gets the schema token of a scheme color, for example <c>accent1</c> or <c>folHlink</c>.</summary>
    /// <param name="color">The scheme color.</param>
    /// <returns>The exact token. The same instance is returned on every call.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="color"/> is <see cref="SchemeColor.Unknown"/> or not a defined member.</exception>
    public static string GetSchemeToken(SchemeColor color)
    {
        return s_scheme.GetToken((int)color, nameof(color));
    }

    /// <summary>Gets the schema token of a scheme color as UTF-8 bytes.</summary>
    /// <param name="color">The scheme color.</param>
    /// <returns>The token in ASCII. The memory belongs to the table and is never modified.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="color"/> is <see cref="SchemeColor.Unknown"/> or not a defined member.</exception>
    public static ReadOnlySpan<byte> GetSchemeTokenUtf8(SchemeColor color)
    {
        return s_scheme.GetUtf8((int)color, nameof(color));
    }

    /// <summary>Finds the scheme color of a schema token, comparing ordinally and case-sensitively.</summary>
    /// <param name="token">The token as UTF-16 characters, for example the value of <c>a:schemeClr@val</c>.</param>
    /// <returns>The member, or <see cref="SchemeColor.Unknown"/> when <paramref name="token"/> is not an <c>ST_SchemeColorVal</c> token.</returns>
    public static SchemeColor GetSchemeColor(ReadOnlySpan<char> token)
    {
        int member = s_scheme.Find(token);
        return member < 0 ? SchemeColor.Unknown : (SchemeColor)member;
    }

    /// <summary>Finds the scheme color of a schema token, comparing ordinally and case-sensitively.</summary>
    /// <param name="utf8Token">The token as UTF-8 bytes.</param>
    /// <returns>The member, or <see cref="SchemeColor.Unknown"/> when the bytes are not an <c>ST_SchemeColorVal</c> token.</returns>
    public static SchemeColor GetSchemeColor(ReadOnlySpan<byte> utf8Token)
    {
        int member = s_scheme.Find(utf8Token);
        return member < 0 ? SchemeColor.Unknown : (SchemeColor)member;
    }

    /// <summary>Gets the schema token of a system color, for example <c>windowText</c> or <c>3dDkShadow</c>.</summary>
    /// <param name="color">The system color.</param>
    /// <returns>The exact token. The same instance is returned on every call.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="color"/> is <see cref="SystemColor.Unknown"/> or not a defined member.</exception>
    public static string GetSystemToken(SystemColor color)
    {
        return s_system.GetToken((int)color, nameof(color));
    }

    /// <summary>Gets the schema token of a system color as UTF-8 bytes.</summary>
    /// <param name="color">The system color.</param>
    /// <returns>The token in ASCII. The memory belongs to the table and is never modified.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="color"/> is <see cref="SystemColor.Unknown"/> or not a defined member.</exception>
    public static ReadOnlySpan<byte> GetSystemTokenUtf8(SystemColor color)
    {
        return s_system.GetUtf8((int)color, nameof(color));
    }

    /// <summary>Finds the system color of a schema token, comparing ordinally and case-sensitively.</summary>
    /// <param name="token">The token as UTF-16 characters, for example the value of <c>a:sysClr@val</c>.</param>
    /// <returns>The member, or <see cref="SystemColor.Unknown"/> when <paramref name="token"/> is not an <c>ST_SystemColorVal</c> token.</returns>
    public static SystemColor GetSystemColor(ReadOnlySpan<char> token)
    {
        int member = s_system.Find(token);
        return member < 0 ? SystemColor.Unknown : (SystemColor)member;
    }

    /// <summary>Finds the system color of a schema token, comparing ordinally and case-sensitively.</summary>
    /// <param name="utf8Token">The token as UTF-8 bytes.</param>
    /// <returns>The member, or <see cref="SystemColor.Unknown"/> when the bytes are not an <c>ST_SystemColorVal</c> token.</returns>
    public static SystemColor GetSystemColor(ReadOnlySpan<byte> utf8Token)
    {
        int member = s_system.Find(utf8Token);
        return member < 0 ? SystemColor.Unknown : (SystemColor)member;
    }

    // A fixed set of ASCII tokens that is searched by binary search over the ordinal order of the tokens. The member
    // number is the position in the array given to the constructor. Tokens are ASCII, so the UTF-16 and UTF-8 orders
    // are the same.
    private sealed class TokenTable
    {
        private readonly string[] _tokens;
        private readonly byte[][] _utf8Tokens;
        private readonly int[] _membersInTokenOrder;

        public TokenTable(string[] tokens)
        {
            _tokens = tokens;
            _utf8Tokens = new byte[tokens.Length][];
            _membersInTokenOrder = new int[tokens.Length];
            for (int i = 0; i < tokens.Length; i++)
            {
                _utf8Tokens[i] = Encoding.UTF8.GetBytes(tokens[i]);
                _membersInTokenOrder[i] = i;
            }

            Array.Sort(_membersInTokenOrder, (a, b) => string.CompareOrdinal(tokens[a], tokens[b]));
        }

        public int Count => _tokens.Length;

        public string GetToken(int member, string parameterName)
        {
            if ((uint)member >= (uint)_tokens.Length)
            {
                throw CreateException(member, parameterName);
            }

            return _tokens[member];
        }

        public ReadOnlySpan<byte> GetUtf8(int member, string parameterName)
        {
            if ((uint)member >= (uint)_utf8Tokens.Length)
            {
                throw CreateException(member, parameterName);
            }

            return _utf8Tokens[member];
        }

        public int Find(ReadOnlySpan<char> token)
        {
            int low = 0;
            int high = _membersInTokenOrder.Length - 1;
            while (low <= high)
            {
                int middle = low + ((high - low) >> 1);
                int member = _membersInTokenOrder[middle];
                int order = token.SequenceCompareTo(_tokens[member].AsSpan());
                if (order == 0)
                {
                    return member;
                }

                if (order < 0)
                {
                    high = middle - 1;
                }
                else
                {
                    low = middle + 1;
                }
            }

            return -1;
        }

        public int Find(ReadOnlySpan<byte> token)
        {
            int low = 0;
            int high = _membersInTokenOrder.Length - 1;
            while (low <= high)
            {
                int middle = low + ((high - low) >> 1);
                int member = _membersInTokenOrder[middle];
                int order = token.SequenceCompareTo(_utf8Tokens[member].AsSpan());
                if (order == 0)
                {
                    return member;
                }

                if (order < 0)
                {
                    high = middle - 1;
                }
                else
                {
                    low = middle + 1;
                }
            }

            return -1;
        }

        private static ArgumentOutOfRangeException CreateException(int member, string parameterName)
        {
            return new ArgumentOutOfRangeException(
                parameterName,
                member,
                "The Unknown member and undefined values have no schema token.");
        }
    }
}
