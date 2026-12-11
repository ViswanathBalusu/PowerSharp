// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Placeholders;

/// <summary>
/// Tests of the master text style class that orphan placeholders take their text defaults from: title class to the title
/// style, body class to the body style, everything else to the other style (T07.02.05, FR-DOM-107, spec 11 section 6.1.6).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-107")]
public sealed class TextStyleClassTests
{
    [TestMethod]
    [DataRow(PlaceholderType.Title, "Title")]
    [DataRow(PlaceholderType.CenteredTitle, "Title")]
    [DataRow(PlaceholderType.Body, "Body")]
    [DataRow(PlaceholderType.Subtitle, "Body")]
    [DataRow(PlaceholderType.Object, "Body")]
    [DataRow(PlaceholderType.Chart, "Body")]
    [DataRow(PlaceholderType.Table, "Body")]
    [DataRow(PlaceholderType.ClipArt, "Body")]
    [DataRow(PlaceholderType.Diagram, "Body")]
    [DataRow(PlaceholderType.Media, "Body")]
    [DataRow(PlaceholderType.Picture, "Body")]
    [DataRow(PlaceholderType.Unknown, "Body")]
    [DataRow(PlaceholderType.DateTime, "Other")]
    [DataRow(PlaceholderType.Footer, "Other")]
    [DataRow(PlaceholderType.SlideNumber, "Other")]
    [DataRow(PlaceholderType.Header, "Other")]
    [DataRow(PlaceholderType.SlideImage, "Other")]
    public void EveryPlaceholderType_MapsToItsClass(PlaceholderType type, string className)
    {
        // The class is internal, so the rows name it.
        TextStyleClass expected = Enum.Parse<TextStyleClass>(className);
        var shape = new AutoShape { Placeholder = Placeholder.FromTypeToken(type == PlaceholderType.Unknown ? "cameo" : PlaceholderTokens.ToToken(type), 4) };

        Assert.AreEqual(expected, PlaceholderChain.GetTextStyleClass(type));
        Assert.AreEqual(expected, PlaceholderChain.GetTextStyleClass(shape));
    }

    [TestMethod]
    public void DataRows_CoverEveryPlaceholderType()
    {
        // The data rows above list each member once; a new member of the enumeration must be added there.
        Assert.HasCount(17, Enum.GetValues<PlaceholderType>());
    }

    [TestMethod]
    public void ClassFollowsTheTypeClassOfTheMatcher()
    {
        foreach (PlaceholderType type in Enum.GetValues<PlaceholderType>())
        {
            TextStyleClass expected = PlaceholderMatcher.ClassOf(type) switch
            {
                PlaceholderTypeClass.Title => TextStyleClass.Title,
                PlaceholderTypeClass.Body => TextStyleClass.Body,
                _ => TextStyleClass.Other,
            };

            Assert.AreEqual(expected, PlaceholderChain.GetTextStyleClass(type), type.ToString());
        }
    }

    [TestMethod]
    public void PlaceholderWithoutType_IsAnObjectInTheBodyClass()
    {
        var shape = new AutoShape { Placeholder = new Placeholder() };

        Assert.AreEqual(TextStyleClass.Body, PlaceholderChain.GetTextStyleClass(shape));
    }

    [TestMethod]
    public void ShapeThatIsNotAPlaceholder_TakesTheOtherStyle()
    {
        Assert.AreEqual(TextStyleClass.Other, PlaceholderChain.GetTextStyleClass(new AutoShape()));
        Assert.AreEqual(TextStyleClass.Other, PlaceholderChain.GetTextStyleClass(new GroupShape()));
    }

    [TestMethod]
    public void OrphanPlaceholder_KeepsTheClassOfItsType()
    {
        var presentation = Presentation.Create(new CreateOptions { IdSeed = new Guid("5e2b8c71-0a4d-4f93-b6e8-17c3d9a20f45") });
        var master = new SlideMaster(presentation);
        presentation.PageIds.AssignNewId(master);
        presentation.Masters.AttachLast(master);
        var layout = new SlideLayout(presentation);
        presentation.PageIds.AssignNewId(layout);
        master.Layouts.AttachLast(layout);
        var orphan = new AutoShape { Placeholder = new Placeholder(PlaceholderType.CenteredTitle) };
        layout.Shapes.Shapes.Add(orphan);

        Assert.IsNull(orphan.GetPlaceholderParent(), "The master has no title placeholder.");
        Assert.AreEqual(TextStyleClass.Title, PlaceholderChain.GetTextStyleClass(orphan));
    }

    [TestMethod]
    public void NullShape_IsRejected()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => PlaceholderChain.GetTextStyleClass((Shape)null!));
    }
}
