// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using System.Globalization;
using PowerSharp.Charts;

namespace PowerSharp.Formats.Pptx.Charts.ChartEx;

/// <summary>Reads and writes the attributes of the elements of an extended chart, whose values stand in attributes of their own names instead of children with <c>val</c>.</summary>
/// <remarks>An attribute that the file does not have, and whose value is still what its absence means, is not written (SR-CHM-131).</remarks>
internal static class ChartExAttributes
{
    private const string Automatic = "auto";

    /// <summary>Tells whether the element had an attribute.</summary>
    /// <param name="node">The node that keeps what the read has of the element, or <see langword="null"/>.</param>
    /// <param name="name">The name of the attribute.</param>
    /// <returns><see langword="true"/> when the file has it.</returns>
    public static bool WasRead(ChartElement? node, string name)
    {
        return node is not null && node.ReadAttributes.Contains(name);
    }

    /// <summary>Reads an <c>xsd:boolean</c>.</summary>
    /// <param name="content">The context of the part.</param>
    /// <param name="name">The name of the attribute.</param>
    /// <returns>The value, or <see langword="null"/> when it is absent or no boolean, which is reported.</returns>
    public static bool? ReadBoolean(ChartReadContext content, string name)
    {
        return Read(content, name, ChartSimpleTypes.ParseBoolean);
    }

    /// <summary>Reads a token.</summary>
    /// <typeparam name="T">The type of the enumeration.</typeparam>
    /// <param name="content">The context of the part.</param>
    /// <param name="name">The name of the attribute.</param>
    /// <param name="tokens">The tokens.</param>
    /// <returns>The value, or <see langword="null"/> when it is absent or unknown, which is reported.</returns>
    public static T? ReadToken<T>(ChartReadContext content, string name, ImmutableArray<(string Token, T Value)> tokens)
        where T : struct, Enum
    {
        return Read(content, name, text => ChartSimpleTypes.ParseToken(text, tokens));
    }

    /// <summary>Reads an index: an <c>xsd:unsignedInt</c> that fits the model.</summary>
    /// <param name="content">The context of the part.</param>
    /// <param name="name">The name of the attribute.</param>
    /// <returns>The value, or <see langword="null"/> when it is absent or no index, which is reported.</returns>
    public static int? ReadIndex(ChartReadContext content, string name)
    {
        return Read<int>(content, name, static text => ChartSimpleTypes.ParseInteger(text) is >= 0 and <= int.MaxValue and { } number ? (int)number : null);
    }

    /// <summary>Reads an <c>xsd:unsignedInt</c>.</summary>
    /// <param name="content">The context of the part.</param>
    /// <param name="name">The name of the attribute.</param>
    /// <returns>The value, or <see langword="null"/> when it is absent or no such number, which is reported.</returns>
    public static uint? ReadUnsigned(ChartReadContext content, string name)
    {
        return Read(content, name, ToUnsigned);
    }

    /// <summary>Reads a number that can be <c>auto</c>.</summary>
    /// <param name="content">The context of the part.</param>
    /// <param name="name">The name of the attribute.</param>
    /// <returns>The number, or <see langword="null"/> when it is absent, automatic or no finite number, which is reported.</returns>
    public static double? ReadNumber(ChartReadContext content, string name)
    {
        return IsAutomatic(content, name) ? null : Read<double>(content, name, static text => ChartSimpleTypes.ParseDouble(text));
    }

    /// <summary>Tells whether an attribute has the value <c>auto</c>.</summary>
    /// <param name="content">The context of the part.</param>
    /// <param name="name">The name of the attribute.</param>
    /// <returns><see langword="true"/> for that value.</returns>
    public static bool IsAutomatic(ChartReadContext content, string name)
    {
        ArgumentNullException.ThrowIfNull(content);
        return content.Reader.GetAttribute(name) is { } text && text.AsSpan().Trim().SequenceEqual(Automatic);
    }

    /// <summary>Reads the value of an element that has it as text, or in the attribute <c>val</c>.</summary>
    /// <param name="content">The context of the part.</param>
    /// <param name="owner">The node of the parent element.</param>
    /// <returns>The value as written.</returns>
    public static string ReadValue(ChartReadContext content, ChartElement owner)
    {
        ArgumentNullException.ThrowIfNull(content);
        return content.Reader.GetAttribute("val") is null ? content.ReadString(owner) : content.ReadText(owner)!;
    }

    /// <summary>Gets an <c>xsd:unsignedInt</c> of a text.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The number, or <see langword="null"/>.</returns>
    public static uint? ToUnsigned(string text)
    {
        return ChartSimpleTypes.ParseInteger(text) is >= 0 and <= uint.MaxValue and { } number ? (uint)number : null;
    }

    /// <summary>Adds an element whose value is text, or the attribute <c>val</c> when the file has it there.</summary>
    /// <param name="children">The children of the parent element.</param>
    /// <param name="name">The local name.</param>
    /// <param name="value">The value.</param>
    public static void AddValue(ChartChildren children, string name, string value)
    {
        ArgumentNullException.ThrowIfNull(children);
        if (WasRead(children.FindKept(name), "val"))
        {
            children.Text(name, value);
        }
        else
        {
            children.Content(name, value);
        }
    }

    /// <summary>Writes an attribute when the file had it or it does not have the value of an absent one.</summary>
    /// <param name="xml">The writer of the part.</param>
    /// <param name="node">The node that keeps what the read has of the element, or <see langword="null"/>.</param>
    /// <param name="name">The name of the attribute.</param>
    /// <param name="value">The value.</param>
    /// <param name="isAbsentValue">Whether an absent attribute means the same.</param>
    public static void Write(PptxXmlWriter xml, ChartElement? node, string name, string value, bool isAbsentValue)
    {
        ArgumentNullException.ThrowIfNull(xml);
        if (!isAbsentValue || WasRead(node, name))
        {
            xml.WriteAttribute(name, value);
        }
    }

    /// <summary>Writes a number that can be <c>auto</c>.</summary>
    /// <param name="xml">The writer of the part.</param>
    /// <param name="node">The node that keeps what the read has of the element, or <see langword="null"/>.</param>
    /// <param name="name">The name of the attribute.</param>
    /// <param name="value">The number, or <see langword="null"/> for the automatic one.</param>
    public static void WriteNumber(PptxXmlWriter xml, ChartElement? node, string name, double? value)
    {
        Write(xml, node, name, value is { } number ? ChartValueFormatter.Format(number) : Automatic, value is null);
    }

    /// <summary>Formats an unsigned number.</summary>
    /// <param name="value">The number.</param>
    /// <returns>The text.</returns>
    public static string Format(uint value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }

    private static T? Read<T>(ChartReadContext content, string name, Func<string, T?> convert)
        where T : struct
    {
        ArgumentNullException.ThrowIfNull(content);
        if (content.Reader.GetAttribute(name) is not { } text)
        {
            return null;
        }

        T? value = convert(text);
        if (value is null)
        {
            content.Report(ChartDiagnostics.InvalidChartValue);
        }

        return value;
    }
}
