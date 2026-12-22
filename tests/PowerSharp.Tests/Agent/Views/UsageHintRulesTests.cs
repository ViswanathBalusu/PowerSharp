// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.AgentInterface.Builder;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Views;

/// <summary>What layouts are good for (T38.07.04): the table of spec 07 section 12.1, and the rules for layouts without a type.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-121")]
public sealed class UsageHintRulesTests
{
    [TestMethod]
    [DataRow(SlideLayoutType.Title, SlideKind.Title)]
    [DataRow(SlideLayoutType.SectionHeader, SlideKind.Section)]
    [DataRow(SlideLayoutType.SingleObject, SlideKind.Bullets)]
    [DataRow(SlideLayoutType.Text, SlideKind.Bullets)]
    [DataRow(SlideLayoutType.ObjectOnly, SlideKind.Bullets)]
    [DataRow(SlideLayoutType.TwoObjects, SlideKind.TwoColumn)]
    [DataRow(SlideLayoutType.TwoColumnText, SlideKind.TwoColumn)]
    [DataRow(SlideLayoutType.TwoTextAndTwoObjects, SlideKind.Comparison)]
    [DataRow(SlideLayoutType.PictureWithCaption, SlideKind.Picture)]
    [DataRow(SlideLayoutType.Chart, SlideKind.Chart)]
    [DataRow(SlideLayoutType.TextAndChart, SlideKind.Chart)]
    [DataRow(SlideLayoutType.ChartAndText, SlideKind.Chart)]
    [DataRow(SlideLayoutType.Table, SlideKind.Table)]
    [DataRow(SlideLayoutType.ObjectWithCaption, SlideKind.Quote)]
    [DataRow(SlideLayoutType.Blank, SlideKind.Blank)]
    [DataRow(SlideLayoutType.TitleOnly, SlideKind.Closing)]
    [DataRow(SlideLayoutType.VerticalTitleAndText, SlideKind.Bullets)]
    public void AType_HasItsHint(SlideLayoutType type, SlideKind expected)
    {
        // The placeholders do not count when the type is known.
        Assert.AreEqual(expected, UsageHintRules.GetHint(type, [PlaceholderType.Table]));
    }

    [TestMethod]
    [DataRow("", SlideKind.Blank)]
    [DataRow("DateTime Footer SlideNumber", SlideKind.Blank)]
    [DataRow("Title Footer", SlideKind.Closing)]
    [DataRow("CenteredTitle Subtitle", SlideKind.Title)]
    [DataRow("Title Body", SlideKind.Bullets)]
    [DataRow("Title Object SlideNumber", SlideKind.Bullets)]
    [DataRow("Title Body Body", SlideKind.TwoColumn)]
    [DataRow("Title Body Object Body Object", SlideKind.Comparison)]
    [DataRow("Title Body Picture", SlideKind.Picture)]
    [DataRow("Title Chart Picture", SlideKind.Chart)]
    [DataRow("Title Table", SlideKind.Table)]
    public void ALayoutWithoutAType_IsJudgedByItsPlaceholders(string roles, SlideKind expected)
    {
        PlaceholderType[] types = [.. roles.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(Enum.Parse<PlaceholderType>)];

        Assert.AreEqual(expected, UsageHintRules.GetHint(SlideLayoutType.Custom, types));
        Assert.AreEqual(expected, UsageHintRules.GetHint(SlideLayoutType.Unknown, types));
    }
}
