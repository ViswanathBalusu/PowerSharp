// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Rendering.Tests.Visual.DocumentModel;
using PowerSharp.Rendering.Tests.Visual.Formatting;
using PowerSharp.Rendering.Tests.Visual.Imaging;
using PowerSharp.Rendering.Tests.Visual.Scene;
using PowerSharp.Rendering.Tests.Visual.Shapes;
using PowerSharp.Rendering.Tests.Visual.Text;
using PowerSharp.Testing;
using PowerSharp.Testing.Imaging;
using PowerSharp.Tests.Diagnostics;

namespace PowerSharp.Rendering.Tests.Visual;

/// <summary>The manifest of the decks that tests make, and the comparison that the tests use.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TST-140")]
public sealed class VisualFixtureTests
{
    private static readonly VisualFixture[] s_fixtures =
    [
        ArrowheadVisualTests.Fixture, ThreeDLevelATests.Fixture, ConnectorArrangementTests.Fixture, LayoutVisualTests.Fixture, ThreeDVisualTests.Fixture, EffectDagVisualTests.Fixture,
        SketchLineVisualTests.Fixture, ImageEffectVisualTests.Fixture, NotesHandoutVisualTests.Notes, .. NotesHandoutVisualTests.Handouts,
    ];

    [TestMethod]
    public void TheManifest_HasTheFixturesWithTheirThresholds()
    {
        CollectionAssert.AreEqual(
            s_fixtures.Select(static fixture => (fixture.Name, fixture.MinimumSsim)).ToArray(),
            VisualFixture.Entries().Select(static entry => (entry.Name, entry.MinimumSsim)).ToArray());
        foreach (VisualFixture.Entry entry in VisualFixture.Entries())
        {
            Assert.IsTrue(File.Exists(RepositoryFiles.Path($"tests/PowerSharp.Rendering.Tests/Visual/{entry.Test}.cs")), entry.Test);
        }
    }

    [TestMethod]
    public void EveryPageOfTheManifest_HasItsExpectedPicture()
    {
        foreach (VisualFixture fixture in s_fixtures)
        {
            int pages = VisualFixture.Entries().Single(entry => entry.Name == fixture.Name).Pages;
            string folder = RepositoryFiles.Path($"tests/PowerSharp.Rendering.Tests/Visual/{fixture.Folder}/Expected");
            Assert.HasCount(pages, Directory.GetFiles(folder, fixture.Name + "-*.png"), fixture.Name);
        }
    }

    /// <summary>A dot of a few pixels is far below the share of a page that the harness lets pass.</summary>
    [TestMethod]
    public void ASmallChange_IsNoMatch()
    {
        RgbaImage expected = White();
        RgbaImage actual = White();
        for (int i = 0; i < 64; i++)
        {
            actual[100 + (i % 8), 100 + (i / 8)] = (0, 0, 0, 255);
        }

        Assert.IsEmpty(ExpectedPictures.Compare(expected, White()));
        Assert.IsNotEmpty(ExpectedPictures.Compare(expected, actual));
        Assert.IsNotEmpty(ExpectedPictures.Compare(expected, new RgbaImage(10, 10)));

        static RgbaImage White()
        {
            RgbaImage image = new(960, 540);
            image.Pixels.AsSpan().Fill(255);
            return image;
        }
    }
}
