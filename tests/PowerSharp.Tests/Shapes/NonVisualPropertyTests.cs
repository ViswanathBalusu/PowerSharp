// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Shapes;

/// <summary>
/// Tests of the non-visual properties of a shape: name, alternative text, hidden, photo, user-drawn and black-and-white mode
/// (T09.01.03, FR-SHP-020, FR-SHP-021, FR-SHP-022, FR-SHP-026, FR-SHP-027, FR-SHP-029, SR-SHP-027).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-020")]
[Requirement("FR-SHP-021")]
[Requirement("FR-SHP-022")]
[Requirement("FR-SHP-026")]
[Requirement("FR-SHP-027")]
[Requirement("FR-SHP-029")]
public sealed class NonVisualPropertyTests
{
    private static readonly Guid s_seed = new("5d0e7c1a-6b0a-4e0e-9a43-3f2e4f5a6b77");

    private static readonly string[] s_tokens =
    [
        "clr", "auto", "gray", "ltGray", "invGray", "grayWhite", "blackGray", "blackWhite", "black", "white", "hidden",
    ];

    // ---- Fixtures ----

    // A shape inside a presentation, so that its mutations are versioned. The tree is attached to the presentation directly
    // until the pages own their trees (T09.01.02).
    private static (Presentation Presentation, GroupShape Shape) NewVersionedShape()
    {
        var presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
        var tree = new ShapeTree();
        tree.AttachTo(presentation);
        var shape = new GroupShape { Id = 3 };
        tree.Shapes.AttachLast(shape);
        return (presentation, shape);
    }

    // ---- Defaults ----

    [TestMethod]
    public void NewShape_HasEmptyNameAndNoOtherNonVisualValues()
    {
        var shape = new GroupShape();

        Assert.AreEqual(string.Empty, shape.Name);
        Assert.IsNull(shape.AltText);
        Assert.IsNull(shape.AltTextTitle);
        Assert.IsFalse(shape.IsHidden);
        Assert.IsFalse(shape.IsPhoto);
        Assert.IsFalse(shape.IsUserDrawn);
        Assert.IsNull(shape.BlackWhiteMode);
        Assert.IsNull(shape.BlackWhiteModeToken);
    }

    // ---- Name (FR-SHP-020) ----

    [TestMethod]
    public void Name_RoundTripsEmptySurroundingSpacesAndNonAscii()
    {
        var shape = new GroupShape();

        foreach (string name in new[] { "Title 1", string.Empty, "  padded  ", "Grüße 日本語 \U0001F600", "a\tb\r\nc" })
        {
            shape.Name = name;
            Assert.AreEqual(name, shape.Name);
        }
    }

    [TestMethod]
    public void Name_Null_ThrowsAndKeepsTheValue()
    {
        (Presentation presentation, GroupShape shape) = NewVersionedShape();
        using (presentation)
        {
            shape.Name = "kept";
            long version = presentation.Version;

            Assert.ThrowsExactly<ArgumentNullException>(() => shape.Name = null!);

            Assert.AreEqual("kept", shape.Name);
            Assert.AreEqual(version, presentation.Version);
        }
    }

    [TestMethod]
    public void Name_WithNul_ThrowsAndKeepsTheValue()
    {
        (Presentation presentation, GroupShape shape) = NewVersionedShape();
        using (presentation)
        {
            shape.Name = "kept";
            long version = presentation.Version;

            Assert.ThrowsExactly<ArgumentException>(() => shape.Name = "a\0b");
            Assert.ThrowsExactly<ArgumentException>(() => shape.Name = "\0");

            Assert.AreEqual("kept", shape.Name);
            Assert.AreEqual(version, presentation.Version);
        }
    }

    [TestMethod]
    public void DiagnosticName_AddsTheNameOnlyWhenItIsShortAndNotEmpty()
    {
        var shape = new GroupShape { Id = 12 };
        Assert.AreEqual("GroupShape 12", shape.DiagnosticName);

        shape.Name = "Title 1";
        Assert.AreEqual("GroupShape 12 'Title 1'", shape.DiagnosticName);

        shape.Name = new string('x', 41);
        Assert.AreEqual("GroupShape 12", shape.DiagnosticName);

        shape.Name = string.Empty;
        Assert.AreEqual("GroupShape 12", shape.DiagnosticName);
    }

    // ---- Alternative text (FR-SHP-021, FR-SHP-029) ----

    [TestMethod]
    public void AltText_DistinguishesNullFromEmpty()
    {
        var shape = new GroupShape();

        shape.AltText = string.Empty;
        Assert.IsNotNull(shape.AltText);
        Assert.AreEqual(string.Empty, shape.AltText);

        shape.AltText = null;
        Assert.IsNull(shape.AltText);

        shape.AltTextTitle = string.Empty;
        Assert.AreEqual(string.Empty, shape.AltTextTitle);

        shape.AltTextTitle = null;
        Assert.IsNull(shape.AltTextTitle);
    }

    [TestMethod]
    public void AltText_NullToEmptyAndBack_IsAChangeEachTime()
    {
        (Presentation presentation, GroupShape shape) = NewVersionedShape();
        using (presentation)
        {
            long version = presentation.Version;

            shape.AltText = string.Empty;
            shape.AltTextTitle = string.Empty;
            Assert.AreEqual(version + 2, presentation.Version);

            shape.AltText = string.Empty;
            shape.AltTextTitle = string.Empty;
            Assert.AreEqual(version + 2, presentation.Version, "The same value is no change.");

            shape.AltText = null;
            shape.AltTextTitle = null;
            Assert.AreEqual(version + 4, presentation.Version);
        }
    }

    [TestMethod]
    public void AltText_IsStoredExactlyAsGiven()
    {
        var shape = new GroupShape();
        const string Text = "  A chart\r\n\twith  spacing, <markup> & é́ \U0001F600  ";

        shape.AltText = Text;
        shape.AltTextTitle = Text;

        Assert.AreEqual(Text, shape.AltText);
        Assert.AreEqual(Text, shape.AltTextTitle);
    }

    [TestMethod]
    public void AltText_WithNul_ThrowsAndKeepsTheValue()
    {
        (Presentation presentation, GroupShape shape) = NewVersionedShape();
        using (presentation)
        {
            shape.AltText = "text";
            shape.AltTextTitle = "title";
            long version = presentation.Version;

            Assert.ThrowsExactly<ArgumentException>(() => shape.AltText = "a\0b");
            Assert.ThrowsExactly<ArgumentException>(() => shape.AltTextTitle = "\0");

            Assert.AreEqual("text", shape.AltText);
            Assert.AreEqual("title", shape.AltTextTitle);
            Assert.AreEqual(version, presentation.Version);
        }
    }

    // ---- Flags (FR-SHP-022, FR-SHP-026) ----

    [TestMethod]
    public void Flags_RoundTripAndAreIndependent()
    {
        var shape = new GroupShape();

        shape.IsHidden = true;
        Assert.IsTrue(shape.IsHidden);
        Assert.IsFalse(shape.IsPhoto);
        Assert.IsFalse(shape.IsUserDrawn);

        shape.IsPhoto = true;
        shape.IsUserDrawn = true;
        Assert.IsTrue(shape.IsPhoto);
        Assert.IsTrue(shape.IsUserDrawn);

        shape.IsHidden = false;
        Assert.IsFalse(shape.IsHidden);
        Assert.IsTrue(shape.IsPhoto);
    }

    [TestMethod]
    public void HiddenShape_StaysInTheTreeAndKeepsItsZIndex()
    {
        (Presentation presentation, GroupShape shape) = NewVersionedShape();
        using (presentation)
        {
            shape.IsHidden = true;

            Assert.IsNotNull(shape.Tree);
            Assert.AreEqual(0, shape.ZIndex);
        }
    }

    // ---- Version (T09.01.03: each setter increments the version once) ----

    [TestMethod]
    public void EverySetter_IncrementsTheVersionOnceAndOnlyWhenTheValueDiffers()
    {
        (Presentation presentation, GroupShape shape) = NewVersionedShape();
        using (presentation)
        {
            long version = presentation.Version;
            Action[] setters =
            [
                () => shape.Name = "Name",
                () => shape.AltText = "alt",
                () => shape.AltTextTitle = "title",
                () => shape.IsHidden = true,
                () => shape.IsPhoto = true,
                () => shape.IsUserDrawn = true,
                () => shape.BlackWhiteMode = BlackWhiteMode.Gray,
            ];

            foreach (Action set in setters)
            {
                set();
                version++;
                Assert.AreEqual(version, presentation.Version);
            }

            foreach (Action set in setters)
            {
                set();
            }

            Assert.AreEqual(version, presentation.Version, "Assigning the current values changes nothing.");
        }
    }

    [TestMethod]
    public void Setters_OnADetachedShape_DoNotThrowAndHaveNoVersion()
    {
        var shape = new GroupShape();

        shape.Name = "x";
        shape.IsHidden = true;
        shape.BlackWhiteMode = BlackWhiteMode.Black;

        Assert.IsNull(shape.Presentation);
        Assert.AreEqual("x", shape.Name);
    }

    // ---- Black and white mode (FR-SHP-027, SR-SHP-027) ----

    [TestMethod]
    public void BlackWhiteMode_HasTheElevenTokensOfTheSchemaPlusUnknown()
    {
        BlackWhiteMode[] expected =
        [
            BlackWhiteMode.Color, BlackWhiteMode.Automatic, BlackWhiteMode.Gray, BlackWhiteMode.LightGray,
            BlackWhiteMode.InverseGray, BlackWhiteMode.GrayWhite, BlackWhiteMode.BlackGray, BlackWhiteMode.BlackWhite,
            BlackWhiteMode.Black, BlackWhiteMode.White, BlackWhiteMode.Hidden, BlackWhiteMode.Unknown,
        ];

        CollectionAssert.AreEqual(expected, Enum.GetValues<BlackWhiteMode>());
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.AreEqual(i, (int)expected[i], expected[i].ToString());
        }

        Assert.HasCount(11, s_tokens);
    }

    [TestMethod]
    public void BlackWhiteMode_EachSchemaToken_ParsesToItsMemberAndWritesBack()
    {
        for (int i = 0; i < s_tokens.Length; i++)
        {
            var shape = new GroupShape();

            shape.SetBlackWhiteModeFromToken(s_tokens[i]);

            Assert.AreEqual((BlackWhiteMode)i, shape.BlackWhiteMode, s_tokens[i]);
            Assert.AreEqual(s_tokens[i], shape.BlackWhiteModeToken);
            Assert.AreEqual(s_tokens[i], BlackWhiteModeTokens.ToToken((BlackWhiteMode)i));
            Assert.AreEqual((BlackWhiteMode)i, BlackWhiteModeTokens.Parse(s_tokens[i]));
        }
    }

    [TestMethod]
    public void BlackWhiteMode_AssignedMember_ReportsItsSchemaToken()
    {
        var shape = new GroupShape();

        shape.BlackWhiteMode = BlackWhiteMode.LightGray;

        Assert.AreEqual("ltGray", shape.BlackWhiteModeToken);
    }

    [TestMethod]
    public void BlackWhiteMode_UnknownToken_IsUnknownAndKeepsItsSpelling()
    {
        var shape = new GroupShape();

        foreach (string raw in new[] { "future", "Gray", "LTGRAY", string.Empty, " gray" })
        {
            shape.SetBlackWhiteModeFromToken(raw);

            Assert.AreEqual(BlackWhiteMode.Unknown, shape.BlackWhiteMode, "'" + raw + "'");
            Assert.AreEqual(raw, shape.BlackWhiteModeToken);
        }
    }

    [TestMethod]
    public void BlackWhiteMode_AssigningAMemberOrNull_ReplacesAnUnknownToken()
    {
        var shape = new GroupShape();
        shape.SetBlackWhiteModeFromToken("future");

        shape.BlackWhiteMode = BlackWhiteMode.White;
        Assert.AreEqual("white", shape.BlackWhiteModeToken);

        shape.SetBlackWhiteModeFromToken("future");
        shape.BlackWhiteMode = null;
        Assert.IsNull(shape.BlackWhiteMode);
        Assert.IsNull(shape.BlackWhiteModeToken);
    }

    [TestMethod]
    public void BlackWhiteMode_AssigningUnknown_IsRejectedUnlessTheShapeAlreadyHoldsOne()
    {
        var shape = new GroupShape { BlackWhiteMode = BlackWhiteMode.Gray };

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => shape.BlackWhiteMode = BlackWhiteMode.Unknown);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => shape.BlackWhiteMode = (BlackWhiteMode)99);
        Assert.AreEqual(BlackWhiteMode.Gray, shape.BlackWhiteMode);

        shape.SetBlackWhiteModeFromToken("future");
        shape.BlackWhiteMode = BlackWhiteMode.Unknown;

        Assert.AreEqual(BlackWhiteMode.Unknown, shape.BlackWhiteMode);
        Assert.AreEqual("future", shape.BlackWhiteModeToken, "Assigning Unknown again keeps the raw token.");
    }

    [TestMethod]
    public void BlackWhiteMode_FromTokenNull_Throws()
    {
        var shape = new GroupShape();

        Assert.ThrowsExactly<ArgumentNullException>(() => shape.SetBlackWhiteModeFromToken(null!));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => BlackWhiteModeTokens.ToToken(BlackWhiteMode.Unknown));
    }

    [TestMethod]
    public void BlackWhiteMode_FromToken_RaisesTheVersionOnlyWhenTheStateDiffers()
    {
        (Presentation presentation, GroupShape shape) = NewVersionedShape();
        using (presentation)
        {
            long version = presentation.Version;

            shape.SetBlackWhiteModeFromToken("gray");
            shape.SetBlackWhiteModeFromToken("gray");
            Assert.AreEqual(version + 1, presentation.Version);

            shape.SetBlackWhiteModeFromToken("a");
            shape.SetBlackWhiteModeFromToken("a");
            Assert.AreEqual(version + 2, presentation.Version);

            shape.SetBlackWhiteModeFromToken("b");
            Assert.AreEqual(version + 3, presentation.Version, "A different raw token is a change.");
        }
    }
}
