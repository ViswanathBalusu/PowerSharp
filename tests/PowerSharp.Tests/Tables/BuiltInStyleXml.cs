// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using PowerSharp.Tables;
using PowerSharp.Tests.Formats.Pptx.Tables;
using static PowerSharp.Tests.Agent.Refs.RefFixtures;

namespace PowerSharp.Tests.Tables;

/// <summary>The catalog definitions as the XML that a save writes, and the checks that every family of styles shares.</summary>
internal static class BuiltInStyleXml
{
    private static readonly string[] s_themeColors = ["accent1", "accent2", "accent3", "accent4", "accent5", "accent6", "bg1", "dk1", "lt1", "tx1"];

    internal static XElement Of(BuiltInTableStyle style)
    {
        using Presentation presentation = NewPresentation();
        _ = presentation.TableStyles.EnsureBuiltIn(style);
        return TableStylesHarness.Write(presentation).Elements().Single(element => Guid.Parse(element.Attribute("styleId")!.Value) == BuiltInTableStyleIds.IdOf(style));
    }

    internal static BuiltInTableStyle[] Family(string prefix)
    {
        return [.. Enum.GetValues<BuiltInTableStyle>().Where(style => style.ToString().StartsWith(prefix, StringComparison.Ordinal))];
    }

    /// <summary>Colors are theme colors; the only literal is the black of a font reference, which the text color next to it replaces.</summary>
    internal static void AssertThemeColorsOnly(IEnumerable<BuiltInTableStyle> styles)
    {
        foreach (BuiltInTableStyle style in styles)
        {
            XElement[] colors = [.. Of(style).Descendants().Where(static element => element.Name.LocalName.EndsWith("Clr", StringComparison.Ordinal))];
            Assert.IsNotEmpty(colors, style.ToString());
            foreach (XElement color in colors)
            {
                if (color.Name.LocalName == "schemeClr")
                {
                    CollectionAssert.Contains(s_themeColors, (string?)color.Attribute("val"), style.ToString());
                }
                else
                {
                    Assert.AreEqual("fontRef", color.Parent!.Name.LocalName, style.ToString());
                    Assert.IsTrue((string?)color.Attribute("val") == "black" || color.Attributes().All(static attribute => attribute.Value == "0"), style + ": " + color);
                }
            }
        }
    }

    /// <summary>The styles of the six accents differ only in the accent.</summary>
    internal static void AssertAccentsAlike(string family)
    {
        string first = Neutral(Enum.Parse<BuiltInTableStyle>(family + "Accent1"), 1);
        StringAssert.Contains(first, "\"accent#\"");
        for (int accent = 2; accent <= 6; accent++)
        {
            Assert.AreEqual(first, Neutral(Enum.Parse<BuiltInTableStyle>(family + "Accent" + accent), accent), family + accent);
        }
    }

    private static string Neutral(BuiltInTableStyle style, int accent)
    {
        return string.Concat(Of(style).Nodes()).Replace("\"accent" + accent + "\"", "\"accent#\"", StringComparison.Ordinal);
    }
}
