// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Pictures;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp.CorpusGen.Tests;

[TestClass]
public sealed class TypicalSlideTests
{
    [TestMethod]
    public void XsDeck_Slide_HasTheShapesOfTheTypicalSlide()
    {
        using Presentation presentation = CorpusGenerator.Create(SizeClass.XS);

        Assert.AreEqual(1, presentation.Slides.Count);
        Shape[] shapes = [.. presentation.Slides[0].Shapes.Shapes];
        Assert.AreEqual(TypicalSlide.ShapeCount, shapes.Length);
        Assert.AreEqual(TypicalSlide.PictureCount, shapes.OfType<PictureFrame>().Count());
        Assert.AreEqual(TypicalSlide.LineCount, shapes.OfType<Connector>().Count());
        Assert.AreEqual(TypicalSlide.GroupCount, shapes.OfType<GroupShape>().Count());
        Assert.AreEqual(1, shapes.OfType<ChartFrame>().Count());
        Assert.AreEqual(1, shapes.Count(shape => shape.Kind == ShapeKind.Table));
        Assert.AreEqual(TypicalSlide.TextShapeCount + TypicalSlide.AutoShapeCount, shapes.OfType<AutoShape>().Count());
        Assert.AreEqual(TypicalSlide.TextShapeCount, shapes.OfType<AutoShape>().Count(shape => Glyphs(shape.TextBody) > 0));
    }

    [TestMethod]
    public void XsDeck_TextShapesAndCells_HaveTheGlyphCount()
    {
        using Presentation presentation = CorpusGenerator.Create(SizeClass.XS);
        Shape[] shapes = [.. presentation.Slides[0].Shapes.Shapes];
        Table table = shapes.OfType<Table>().Single();

        int glyphs = shapes.OfType<AutoShape>().Sum(shape => Glyphs(shape.TextBody));
        for (int row = 0; row < TypicalSlide.TableRows; row++)
        {
            for (int column = 0; column < TypicalSlide.TableColumns; column++)
            {
                glyphs += Glyphs(table[row, column].TextBody);
            }
        }

        Assert.AreEqual(TypicalSlide.Glyphs, glyphs);
    }

    [TestMethod]
    [DataRow(DocumentFormat.Pptx)]
    [DataRow(DocumentFormat.Ppt)]
    [DataRow(DocumentFormat.Odp)]
    public void Generate_SameSeed_GivesTheSameBytes(DocumentFormat format)
    {
        byte[] first = CorpusGenerator.Generate(SizeClass.XS, format, seed: 7);
        byte[] second = CorpusGenerator.Generate(SizeClass.XS, format, seed: 7);

        CollectionAssert.AreEqual(first, second);
    }

    [TestMethod]
    public void Generate_OtherSeed_GivesOtherBytes()
    {
        CollectionAssert.AreNotEqual(CorpusGenerator.Generate(SizeClass.XS, seed: 1), CorpusGenerator.Generate(SizeClass.XS, seed: 2));
    }

    private static int Glyphs(TextBody? body)
    {
        return body?.Paragraphs.Sum(paragraph => paragraph.Text.Count(character => !char.IsWhiteSpace(character))) ?? 0;
    }
}
