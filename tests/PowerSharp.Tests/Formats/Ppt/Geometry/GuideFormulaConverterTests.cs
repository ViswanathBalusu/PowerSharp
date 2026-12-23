// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Ppt.Geometry;
using PowerSharp.Primitives;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Ppt.Geometry;

/// <summary>The guide formulas in both directions (T22.10.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class GuideFormulaConverterTests
{
    private const int Samples = 40;

    [TestMethod]
    [Requirement("SR-PPT-042")]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
    [DataRow(5)]
    [DataRow(6)]
    [DataRow(7)]
    [DataRow(8)]
    [DataRow(9)]
    [DataRow(10)]
    [DataRow(11)]
    [DataRow(12)]
    [DataRow(13)]
    [DataRow(14)]
    [DataRow(15)]
    [DataRow(16)]
    public void BinaryFormula_HasTheSameValueInTheModel(int formula)
    {
        var random = new Random(formula);
        for (int i = 0; i < Samples; i++)
        {
            // The first formula makes a negative operand, so that signs count.
            int a = random.Next(1, 65536);
            int b = random.Next(1, 65536);
            int c = random.Next(1, 200);
            if (formula == 15)
            {
                (a, b) = (Math.Min(a, b), Math.Max(a, b) + 1);
                b = Math.Min(b, 65535);
                a = Math.Min(a, b);
            }

            bool isNegative = formula is not (13 or 15) && i % 2 == 0;
            BinaryGuide[] guides =
            [
                new(BinaryFormula.Sum, BinaryOperand.Constant(0), BinaryOperand.Constant(0), BinaryOperand.Constant((ushort)a)),
                new((BinaryFormula)formula, isNegative ? BinaryOperand.Guide(0) : BinaryOperand.Constant((ushort)a), BinaryOperand.Constant((ushort)b), BinaryOperand.Constant((ushort)c)),
            ];
            double expected = Reference(formula, isNegative ? -a : a, b, c);

            Near(expected, GuideFormulaConverter.Evaluate(guides, new GuideContext())[1]);
            Near(expected, Model([], GuideFormulaConverter.ToModel(guides, new GuideContext()), 1000, 500).GetGuide("G1"));
        }
    }

    [TestMethod]
    [Requirement("SR-PPT-042")]
    [DataRow(GuideOperator.MultiplyDivide)]
    [DataRow(GuideOperator.AddSubtract)]
    [DataRow(GuideOperator.AddDivide)]
    [DataRow(GuideOperator.IfElse)]
    [DataRow(GuideOperator.Absolute)]
    [DataRow(GuideOperator.ArcTan2)]
    [DataRow(GuideOperator.CosArcTan2)]
    [DataRow(GuideOperator.Cosine)]
    [DataRow(GuideOperator.Maximum)]
    [DataRow(GuideOperator.Minimum)]
    [DataRow(GuideOperator.Modulus)]
    [DataRow(GuideOperator.Pin)]
    [DataRow(GuideOperator.SinArcTan2)]
    [DataRow(GuideOperator.Sine)]
    [DataRow(GuideOperator.SquareRoot)]
    [DataRow(GuideOperator.Tangent)]
    [DataRow(GuideOperator.Value)]
    public void ModelFormula_HasTheSameValueInTheBinaryFormat(GuideOperator op)
    {
        var random = new Random((int)op + 100);
        int count = op switch
        {
            GuideOperator.Absolute or GuideOperator.SquareRoot or GuideOperator.Value => 1,
            GuideOperator.ArcTan2 or GuideOperator.Cosine or GuideOperator.Sine or GuideOperator.Tangent or GuideOperator.Maximum or GuideOperator.Minimum => 2,
            _ => 3,
        };
        for (int i = 0; i < Samples; i++)
        {
            GeometryValue[] operands = [.. Enumerable.Range(0, 3).Select(_ => GeometryValue.Of(random.Next(op == GuideOperator.SquareRoot ? 1 : -3000000, 3000000)))];
            GeometryGuide[] guides = [new("x", new GuideFormula(op, operands[0], count > 1 ? operands[1] : null, count > 2 ? operands[2] : null))];

            Assert.IsTrue(GuideFormulaConverter.TryToBinary([], guides, out List<BinaryGuide>? formulas, out Dictionary<string, int>? indexes));
            double[] values = GuideFormulaConverter.Evaluate(formulas.ToArray(), new GuideContext { ShapeWidth = 1000, ShapeHeight = 500 });
            Near(Model([], guides, 1000, 500).GetGuide("x"), values[indexes["x"]]);
        }
    }

    [TestMethod]
    [Requirement("SR-PPT-042")]
    public void Pin_AndAGuideAsAValue_AreExpanded()
    {
        GeometryGuide[] adjusts = [Guide("adj1", "val 70000")];
        GeometryGuide[] guides = [Guide("a", "pin 0 adj1 50000"), Guide("b", "val a"), Guide("c", "*/ ss b 100000"), Guide("d", "+- r 0 c"), Guide("e", "*/ wd4 3 1"), Guide("f", "cos ssd8 cd8")];

        Assert.IsTrue(GuideFormulaConverter.TryToBinary(adjusts, guides, out List<BinaryGuide>? formulas, out Dictionary<string, int>? indexes));
        double[] values = GuideFormulaConverter.Evaluate(formulas.ToArray(), new GuideContext { ShapeWidth = 1000, ShapeHeight = 600, Adjusts = [70000] });
        double[] expected = [50000, 50000, 300, 700, 750, 75 * Math.Sqrt(0.5)];
        for (int i = 0; i < guides.Length; i++)
        {
            Near(expected[i], values[indexes[guides[i].Name]]);
        }
    }

    [TestMethod]
    [Requirement("SR-PPT-042")]
    public void WhatTheBinaryFormatHasNoRoomFor_IsRefused()
    {
        GeometryGuide[] many = [.. Enumerable.Range(0, 129).Select(static i => Guide("g" + i, "+- " + i + " 0 0"))];
        Assert.IsTrue(GuideFormulaConverter.TryToBinary([], many[..128], out _, out _));
        Assert.IsFalse(GuideFormulaConverter.TryToBinary([], many, out _, out _));
        Assert.IsFalse(GuideFormulaConverter.TryToBinary([], [Guide("a", "val unknown")], out _, out _));
    }

    [TestMethod]
    [Requirement("SR-PPT-042")]
    public void References_ReadTheShape()
    {
        // Center, size and limits of the coordinate space, the first adjust value, the line, and the size of the shape in EMU and in pixels.
        (ushort Reference, double Expected)[] cases =
        [
            (0x0140, 5500), (0x0141, 2100), (0x0142, 9000), (0x0143, 3800), (0x0147, 77), (0x0148, 0), (0x0153, 5), (0x0154, 6), (0x01FC, 1),
            (0x04F7, 2), (0x04F8, 100), (0x04F9, 50), (0x04FC, 952500), (0x04FD, 476250), (0x04FE, 476250), (0x04FF, 238125), (0x0400, 0), (0x0999, 0),
        ];
        var context = new GuideContext(1000, 200, 10000, 4000) { Adjusts = [77], LimitX = 5, LimitY = 6, LineWidth = 19050, ShapeWidth = 952500, ShapeHeight = 476250 };
        foreach ((ushort reference, double expected) in cases)
        {
            BinaryGuide[] formula = [new(BinaryFormula.Sum, new BinaryOperand(true, reference), BinaryOperand.Constant(0), BinaryOperand.Constant(0))];
            Near(expected, GuideFormulaConverter.Evaluate(formula, context)[0]);
            Near(expected, Model([Guide("adj1", "val 77"), Guide("adj2", "val 0")], GuideFormulaConverter.ToModel(formula, context), 952500, 476250).GetGuide("G0"));
        }
    }

    [TestMethod]
    [Requirement("SR-PPT-042")]
    public void Record_ReadsAndWritesTheSameBytes()
    {
        byte[] bytes = [0x03, 0x60, 0x47, 0x01, 0x00, 0x04, 0x39, 0x30];
        var guide = BinaryGuide.Read(bytes);

        Assert.AreEqual(new BinaryGuide(BinaryFormula.Absolute, new BinaryOperand(true, 0x147), BinaryOperand.Guide(0), BinaryOperand.Constant(12345)), guide);
        byte[] written = new byte[8];
        guide.Write(written);
        CollectionAssert.AreEqual(bytes, written);
    }

    // [MS-ODRAW] 2.2.58: the table of sgf, with angles in 16.16 degrees.
    private static double Reference(int formula, double a, double b, double c)
    {
        const double Radians = Math.PI / 180 / 65536;
        return formula switch
        {
            0 => a + b - c,
            1 => a * b / c,
            2 => (a + b) / 2,
            3 => Math.Abs(a),
            4 => Math.Min(a, b),
            5 => Math.Max(a, b),
            6 => a > 0 ? b : c,
            7 => Math.Sqrt((a * a) + (b * b) + (c * c)),
            8 => Math.Atan2(b, a) / Radians,
            9 => a * Math.Sin(b * Radians),
            10 => a * Math.Cos(b * Radians),
            11 => a * b / Math.Sqrt((b * b) + (c * c)),
            12 => a * c / Math.Sqrt((b * b) + (c * c)),
            13 => Math.Sqrt(a),
            14 => a + ((b - c) * 65536),
            15 => c * Math.Sqrt(1 - (a * a / (b * b))),
            _ => a * Math.Tan(b * Radians),
        };
    }

    private static GeometryGuide Guide(string name, string formula)
    {
        return new GeometryGuide(name, GuideFormula.Parse(formula));
    }

    private static EvaluatedGeometry Model(IReadOnlyList<GeometryGuide> adjusts, IReadOnlyList<GeometryGuide> guides, long width, long height)
    {
        return GeometryEvaluator.Evaluate(new CustomGeometry(adjusts, guides, [], [], null, []), new Length(width), new Length(height));
    }

    private static void Near(double expected, double actual)
    {
        Assert.AreEqual(expected, actual, 1e-6 * Math.Max(1, Math.Abs(expected)));
    }
}
