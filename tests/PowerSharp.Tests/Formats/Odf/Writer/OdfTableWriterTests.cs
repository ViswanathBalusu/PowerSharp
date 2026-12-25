// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Odf.Writer;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Tables.Effective;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Odf.Tables;

namespace PowerSharp.Tests.Formats.Odf.Writer;

/// <summary>Tests of written tables, which the reader reads back (T23.09.04, FR-ODP-382, FR-ODP-409).</summary>
[TestClass]
public sealed class OdfTableWriterTests
{
    [TestMethod]
    [DataRow(OdfExtensions.None)]
    [DataRow(OdfExtensions.LibreOffice)]
    public void Write_ReadBack_IsEqual(OdfExtensions extensions)
    {
        using var presentation = Presentation.Create();
        Table table = CreateTable();
        NewSlide(presentation).Shapes.Shapes.Add(table);
        using var run = new Run(new OdpSaveOptions { Extensions = extensions });

        Table read = run.RoundTrip(table);

        Assert.AreEqual("a|m|* / b|*|* / c|d|e", OdfTableRun.Texts(read));
        Assert.AreEqual("Prices", read.Name);
        CollectionAssert.AreEqual(table.Columns.Select(static c => c.Width.Emu).ToArray(), read.Columns.Select(static c => c.Width.Emu).ToArray());
        CollectionAssert.AreEqual(table.Rows.Select(static r => r.Height.Emu).ToArray(), read.Rows.Select(static r => r.Height.Emu).ToArray());
        Assert.AreEqual((2, 2), (read[0, 1].RowSpan, read[0, 1].ColumnSpan));
        for (int r = 0; r < 3; r++)
        {
            for (int c = 0; c < 3; c++)
            {
                Assert.AreEqual(Look(table, r, c), Look(read, r, c), "row " + r + " column " + c);
            }
        }

        // The text has the color of the theme, which becomes a fixed one.
        Assert.AreEqual("PS2340", string.Join(' ', run.Codes));
    }

    [TestMethod]
    public void Write_ATableStyle_IsATemplateWithItsFlags()
    {
        using var presentation = Presentation.Create();
        Table table = CreateStyledTable(presentation);
        using var run = new Run(new OdpSaveOptions());

        Table read = run.RoundTrip(table);

        Assert.AreEqual("Report", TableStyleResolver.Resolve(read)!.Name);
        Assert.AreEqual(table.Options, read.Options);
        Assert.IsNotNull(TableStyleResolver.Resolve(read)![TableRegion.FirstRow]);
        Assert.IsNotNull(TableStyleResolver.Resolve(read)![TableRegion.Band1Horizontal]);
        Assert.IsNull(TableStyleResolver.Resolve(read)![TableRegion.LastRow]);
        for (int r = 0; r < 3; r++)
        {
            Assert.AreEqual(Look(table, r, 0), Look(read, r, 0));
        }

        StringAssert.Contains(run.Content, "table:template-name=\"Report\"", StringComparison.Ordinal);
        Assert.IsEmpty(run.Codes);
    }

    [TestMethod]
    public void Write_DirectOnly_FlattensTheStyleAndReportsIt()
    {
        using var presentation = Presentation.Create();
        Table table = CreateStyledTable(presentation);
        using var run = new Run(new OdpSaveOptions { TableStyles = TableStyleOutput.DirectOnly });

        Table read = run.RoundTrip(table);

        for (int r = 0; r < 3; r++)
        {
            Assert.AreEqual(Look(table, r, 0), Look(read, r, 0));
        }

        Assert.IsFalse(run.Content.Contains("template", StringComparison.Ordinal) || run.Content.Contains("table:use-", StringComparison.Ordinal));
        Assert.AreEqual("PS2351", string.Join(' ', run.Codes));
        Assert.AreEqual(DiagnosticSeverity.Info, run.Sink.Diagnostics[0].Severity);
    }

    [TestMethod]
    public void Write_TwoTablesOfOneStyle_WriteOneTemplate()
    {
        using var presentation = Presentation.Create();
        Table first = CreateStyledTable(presentation);
        Table second = CreateStyledTable(presentation, TableStyleResolver.Resolve(first));
        using var run = new Run(new OdpSaveOptions());

        run.Write(first, second);

        Assert.AreEqual(1, run.Styles.Split("<table:table-template").Length - 1);
    }

    [TestMethod]
    public void Write_FillsThatACellCannotHave_AreApproximatedAndReported()
    {
        using var presentation = Presentation.Create();
        var table = new Table([new Length(1_000_000)], [new Length(500_000)]);
        NewSlide(presentation).Shapes.Shapes.Add(table);
        table[0, 0].Format.Fill = new GradientFill([new GradientStop(Ratio.Zero, ColorSpec.FromHex("112233")), new GradientStop(Ratio.One, ColorSpec.FromHex("445566"))], null, null, TileFlip.None, null);
        table[0, 0].Format.SetDeclaredBorder(CellEdge.Left, Line("FF0000", 12700) with { Compound = CompoundLine.Triple });
        using var run = new Run(new OdpSaveOptions());

        Table read = run.RoundTrip(table);

        Assert.AreEqual(OdfTableRun.Rgb("112233"), ((SolidFill)read[0, 0].Format.Fill!).Color.Srgb);
        Assert.AreEqual(CompoundLine.Double, read[0, 0].Format.BorderLeft!.Compound);
        Assert.AreEqual("PS2343 PS2345", string.Join(' ', run.Codes.Order(StringComparer.Ordinal)));
    }

    private static Slide NewSlide(Presentation presentation)
    {
        return presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
    }

    private static Table CreateTable()
    {
        var table = new Table(
            [new Length(1_800_000), new Length(900_000), new Length(2_700_000)],
            [new Length(720_000), new Length(360_000), new Length(1_080_000)])
        { Name = "Prices" };
        MergeMap.SetArea(table, new TableRange(0, 1, 2, 2));
        foreach ((int row, int column, string text) in new[] { (0, 0, "a"), (0, 1, "m"), (1, 0, "b"), (2, 0, "c"), (2, 1, "d"), (2, 2, "e") })
        {
            _ = table[row, column].EnsureTextBody().Paragraphs[0].AppendRun(text);
        }

        CellFormat a = table[0, 0].Format;
        a.Fill = new SolidFill(ColorSpec.FromHex("FFCC00"));
        a.MarginLeft = new Length(180_000);
        a.MarginTop = new Length(36_000);
        a.Anchor = TextAnchor.Center;
        CellFormat m = table[0, 1].Format;
        m.BorderLeft = Line("FF0000", 25_400);
        m.BorderBottom = Line("0000FF", 38_100) with { Compound = CompoundLine.Double };
        CellFormat d = table[2, 1].Format;
        d.Vertical = VerticalTextKind.Vertical270;
        d.Anchor = TextAnchor.Bottom;
        d.SetDeclaredBorder(CellEdge.Bottom, Line("00AA00", 12_700) with { Dash = new PresetDash(PresetLineDash.Dash) });
        return table;
    }

    private static Table CreateStyledTable(Presentation presentation, TableStyle? style = null)
    {
        if (style is null)
        {
            style = presentation.TableStyles.AddCustom("Report");
            style[TableRegion.WholeTable] = Part("EEEEEE", null);
            style[TableRegion.Band1Horizontal] = Part("CCDDEE", null);
            style[TableRegion.FirstRow] = Part("203040", new TableCellTextStyle(OnOffStyle.On, null, null, ColorSpec.FromHex("FFFFFF")));
        }

        var table = new Table([new Length(1_800_000)], [new Length(360_000), new Length(360_000), new Length(360_000)]) { Options = new TableOptions(true, false, false, false, true, false, false) };
        NewSlide(presentation).Shapes.Shapes.Add(table);
        table.LoadStyle(new TableStyleIdReference(style.StyleId));
        return table;
    }

    private static TableStylePart Part(string color, TableCellTextStyle? text)
    {
        return new TableStylePart(text, new TableCellStyle(null, new DirectStyledFill(new SolidFill(ColorSpec.FromHex(color))), null));
    }

    private static LineProperties Line(string color, long width)
    {
        return new LineProperties { Fill = new SolidFill(ColorSpec.FromHex(color)), Width = new Length(width) };
    }

    // What a cell looks like, in words, so that a declared value equals an inherited one.
    private static string Look(Table table, int row, int column)
    {
        EffectiveCellFormat format = table.GetEffectiveCellFormat(row, column);
        return string.Join(
            "; ",
            format.Fill.Value is SolidFill solid ? solid.Color.Srgb.ToHex() : "none",
            Edge(format.BorderLeft.Value),
            Edge(format.BorderTop.Value),
            Edge(format.BorderRight.Value),
            Edge(format.BorderBottom.Value),
            table[row, column].IsHorizontalContinuation || table[row, column].IsVerticalContinuation
                ? "covered"
                : string.Join(' ', format.MarginLeft.Value.Emu, format.MarginTop.Value.Emu, format.MarginRight.Value.Emu, format.MarginBottom.Value.Emu, format.Anchor.Value, format.Vertical.Value));

        static string Edge(LineProperties? line)
        {
            return line?.Fill is not SolidFill fill
                ? "-"
                : string.Join(' ', fill.Color.Srgb.ToHex(), line.Width!.Value.Emu, line.Compound ?? CompoundLine.Single, (line.Dash as PresetDash)?.Value ?? PresetLineDash.Solid);
        }
    }

    private sealed class Run : IDisposable
    {
        private readonly OdpSaveOptions _options;

        public Run(OdpSaveOptions options)
        {
            _options = options;
            Sink = new CollectingDiagnosticsSink();
            Scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
        }

        public CollectingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public string Content { get; private set; } = string.Empty;

        public string Automatic { get; private set; } = string.Empty;

        public string Styles { get; private set; } = string.Empty;

        public string[] Codes => [.. Sink.Diagnostics.Select(static d => d.Code.Value)];

        private OdfReadRun? Back { get; set; }

        public void Write(params Table[] tables)
        {
            var theme = new OdfThemeResolver(new NoTheme(), static _ => null, Scope.Diagnostics);
            var automatic = new AutomaticStyleTable();
            var writer = new OdfTableWriter(automatic, new OdfTextWriter(new OutlineStyleWriter(theme, Scope), automatic, Scope), theme, _options, Scope);
            Content = Xml(xml =>
            {
                foreach (Table table in tables)
                {
                    xml.WriteStartElement("draw", "frame", OdfNamespaces.UriOf(OdfNamespace.Draw)!);
                    writer.Write(xml, table);
                    xml.WriteEndElement();
                }
            });
            Automatic = Xml(automatic.Write);
            Styles = Xml(writer.WriteTemplates);
        }

        public Table RoundTrip(Table table)
        {
            Write(table);
            Back = new OdfReadRun();
            Shape read = Back.ReadShapes(Content, Automatic, Styles).Shapes.Shapes[0];
            Assert.IsEmpty(Back.ShapeCodes);
            return (Table)read;
        }

        public void Dispose()
        {
            Back?.Dispose();
            Scope.Dispose();
        }

        // The children of an element; the fragment declares its own namespaces.
        private static string Xml(Action<XmlWriter> write)
        {
            var text = new StringBuilder();
            using (var xml = XmlWriter.Create(text, new XmlWriterSettings { OmitXmlDeclaration = true, ConformanceLevel = ConformanceLevel.Fragment }))
            {
                write(xml);
            }

            return text.ToString();
        }
    }

    private sealed class NoTheme : IColorContext
    {
        public SystemColorPolicy SystemColors => SystemColorPolicy.Default;

        public ColorSpec? GetSchemeColor(SchemeColor slot)
        {
            return slot is SchemeColor.Text1 or SchemeColor.Dark1 ? ColorSpec.FromHex("000000") : slot is SchemeColor.Background1 or SchemeColor.Light1 ? ColorSpec.FromHex("FFFFFF") : null;
        }
    }
}
