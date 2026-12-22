// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Equations;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Testing;
using static PowerSharp.Tests.Equations.MathStructureFixtures;

namespace PowerSharp.Tests.Equations;

/// <summary>
/// Tests of the editing operations of the math model: matrix rows, columns and column alignments, delimiter and equation-array
/// arguments, wrapping a zone in delimiters, node insertion and removal in every structure's arguments, formatting a whole item, and
/// inserting inline and display math into paragraphs and text bodies (T19.05.05, FR-MTH-070 to FR-MTH-076, FR-MTH-010, FR-MTH-008,
/// chapter 19 section 3.3).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MTH-008")]
[Requirement("FR-MTH-010")]
[Requirement("FR-MTH-070")]
[Requirement("FR-MTH-071")]
[Requirement("FR-MTH-072")]
[Requirement("FR-MTH-073")]
[Requirement("FR-MTH-074")]
[Requirement("FR-MTH-075")]
[Requirement("FR-MTH-076")]
public sealed class MathEditingTests
{
    // ---- Fixtures ----

    // A text body of a presentation with one empty paragraph, layout clean.
    private static (Presentation Presentation, TextBody Body) NewBody()
    {
        var presentation = new Presentation();
        var hosts = new BodyHostCollection(presentation);
        BodyHost host = hosts.Add(new BodyHost());
        var body = new TextBody();
        host.SetBody(body);
        body.MarkLayoutClean();
        return (presentation, body);
    }

    // An attached zone that holds the node: the equation of the first paragraph of a versioned body.
    private static (Presentation Presentation, TextBody Body, MathItem Item, MathZone Zone) NewEquation(params MathNode[] nodes)
    {
        (Presentation presentation, TextBody body) = NewBody();
        var zone = new MathZone();
        foreach (MathNode node in nodes)
        {
            zone.Add(node);
        }

        var item = MathItem.FromContent(zone);
        body.Paragraphs[0].InsertItem(0, item);
        body.MarkLayoutClean();
        return (presentation, body, item, zone);
    }

    // A matrix whose cells hold the runs "a", "b", "c" ... in row-major order.
    private static MathMatrix Letters(int rows, int columns)
    {
        var matrix = new MathMatrix(rows, columns);
        for (int row = 0; row < rows; row++)
        {
            for (int column = 0; column < columns; column++)
            {
                matrix[row, column].Add(new MathRun(((char)('a' + (row * columns) + column)).ToString()));
            }
        }

        return matrix;
    }

    private static string Cell(string text)
    {
        return "<m:e><m:r><m:t>" + text + "</m:t></m:r></m:e>";
    }

    private static string Row(params string[] cells)
    {
        return "<m:mr>" + string.Concat(cells) + "</m:mr>";
    }

    private static string Grid(params string[] rows)
    {
        return "<m:m>" + string.Concat(rows) + "</m:m>";
    }

    private static string Empty()
    {
        return "<m:e/>";
    }

    private static MathNode[] NodesOf(MathArgument argument)
    {
        return [.. argument.Nodes];
    }

    private static MathNode[] NodesOf(MathZone zone)
    {
        return [.. zone.Nodes];
    }

    private static string TextOf(MathArgument argument)
    {
        return string.Concat(argument.Nodes.OfType<MathRun>().Select(static run => run.Text));
    }

    // ---- Matrix rows (FR-MTH-070) ----

    [TestMethod]
    public void InsertRow_InTheMiddle_AddsEmptyCellsAndKeepsTheGridRectangular()
    {
        MathMatrix matrix = Letters(2, 2);
        MathArgument first = matrix[0, 0];
        MathArgument last = matrix[1, 1];

        matrix.InsertRow(1);

        Assert.AreEqual(3, matrix.RowCount);
        Assert.AreEqual(2, matrix.ColumnCount);
        Assert.AreEqual(Grid(Row(Cell("a"), Cell("b")), Row(Empty(), Empty()), Row(Cell("c"), Cell("d"))), MathOmmlSketch.Write(matrix));
        Assert.AreSame(first, matrix[0, 0], "Existing cells keep their identity.");
        Assert.AreSame(last, matrix[2, 1]);
        Assert.AreSame(matrix, matrix[1, 0].Parent, "The matrix owns the new cells.");
    }

    [TestMethod]
    public void InsertRow_AtTheStartAndTheEnd()
    {
        MathMatrix matrix = Letters(1, 2);

        matrix.InsertRow(0);
        matrix.InsertRow(2);

        Assert.AreEqual(Grid(Row(Empty(), Empty()), Row(Cell("a"), Cell("b")), Row(Empty(), Empty())), MathOmmlSketch.Write(matrix));
    }

    [TestMethod]
    public void InsertRow_RefusesAPositionOutsideTheGrid()
    {
        MathMatrix matrix = Letters(2, 2);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => matrix.InsertRow(-1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => matrix.InsertRow(3));

        Assert.AreEqual(2, matrix.RowCount);
    }

    [TestMethod]
    public void RemoveRowAt_RemovesTheCellsAndDetachesThemWithTheirNodes()
    {
        MathMatrix matrix = Letters(3, 2);
        MathArgument removedCell = matrix[1, 0];
        MathNode removedNode = removedCell.Nodes[0];

        matrix.RemoveRowAt(1);

        Assert.AreEqual(2, matrix.RowCount);
        Assert.AreEqual(Grid(Row(Cell("a"), Cell("b")), Row(Cell("e"), Cell("f"))), MathOmmlSketch.Write(matrix));
        Assert.IsNull(removedCell.Parent, "The removed cell is detached.");
        Assert.AreSame(removedNode, removedCell.Nodes[0], "The removed cell keeps its nodes.");
    }

    [TestMethod]
    public void RemoveRowAt_RefusesTheLastRowAndAPositionOutsideTheGrid()
    {
        MathMatrix matrix = Letters(2, 1);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => matrix.RemoveRowAt(-1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => matrix.RemoveRowAt(2));
        matrix.RemoveRowAt(0);
        InvalidOperationException last = Assert.ThrowsExactly<InvalidOperationException>(() => matrix.RemoveRowAt(0));

        StringAssert.Contains(last.Message, "at least one row");
        Assert.AreEqual(1, matrix.RowCount);
        Assert.AreEqual(Grid(Row(Cell("b"))), MathOmmlSketch.Write(matrix));
    }

    // ---- Matrix columns (FR-MTH-070, FR-MTH-071) ----

    [TestMethod]
    public void InsertColumn_AddsAnEmptyCellToEveryRowAtTheRightPlace()
    {
        MathMatrix matrix = Letters(2, 2);
        MathArgument b = matrix[0, 1];
        MathArgument d = matrix[1, 1];

        matrix.InsertColumn(1);

        Assert.AreEqual(2, matrix.RowCount);
        Assert.AreEqual(3, matrix.ColumnCount);
        Assert.AreEqual(Grid(Row(Cell("a"), Empty(), Cell("b")), Row(Cell("c"), Empty(), Cell("d"))), MathOmmlSketch.Write(matrix));
        Assert.AreSame(b, matrix[0, 2]);
        Assert.AreSame(d, matrix[1, 2]);
    }

    [TestMethod]
    public void InsertColumn_AtTheStartAndTheEnd()
    {
        MathMatrix matrix = Letters(2, 1);

        matrix.InsertColumn(0);
        matrix.InsertColumn(2);

        Assert.AreEqual(
            Grid(Row(Empty(), Cell("a"), Empty()), Row(Empty(), Cell("b"), Empty())),
            MathOmmlSketch.Write(matrix));
    }

    [TestMethod]
    public void InsertColumn_MovesTheColumnAlignmentsWithTheirColumns()
    {
        MathMatrix matrix = Letters(2, 3);
        matrix.SetColumnAlignment(0, MathHorizontalAlignment.Left);
        matrix.SetColumnAlignment(2, MathHorizontalAlignment.Right);

        matrix.InsertColumn(2);

        Assert.AreEqual(4, matrix.ColumnCount);
        Assert.AreEqual(MathHorizontalAlignment.Left, matrix.GetDeclaredColumnAlignment(0));
        Assert.IsNull(matrix.GetDeclaredColumnAlignment(1));
        Assert.IsNull(matrix.GetDeclaredColumnAlignment(2), "The new column declares no alignment.");
        Assert.AreEqual(MathHorizontalAlignment.Center, matrix.GetColumnAlignment(2), "An undeclared column is centered.");
        Assert.AreEqual(MathHorizontalAlignment.Right, matrix.GetDeclaredColumnAlignment(3), "The old third column kept its alignment.");
    }

    [TestMethod]
    public void RemoveColumnAt_RemovesTheCellsAndTheAlignmentOfTheColumn()
    {
        MathMatrix matrix = Letters(2, 3);
        matrix.SetColumnAlignment(0, MathHorizontalAlignment.Left);
        matrix.SetColumnAlignment(1, MathHorizontalAlignment.Right);
        MathArgument removedCell = matrix[1, 1];

        matrix.RemoveColumnAt(1);

        Assert.AreEqual(2, matrix.ColumnCount);
        Assert.AreEqual(Grid(Row(Cell("a"), Cell("c")), Row(Cell("d"), Cell("f"))), MathOmmlSketch.Write(matrix));
        Assert.AreEqual(MathHorizontalAlignment.Left, matrix.GetDeclaredColumnAlignment(0));
        Assert.IsNull(matrix.GetDeclaredColumnAlignment(1), "The alignment of the removed column went with it.");
        Assert.IsNull(removedCell.Parent);
        Assert.AreEqual("e", TextOf(removedCell), "The removed cell keeps its nodes.");
    }

    [TestMethod]
    public void RemoveColumnAt_RefusesTheLastColumnAndAPositionOutsideTheGrid()
    {
        MathMatrix matrix = Letters(1, 2);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => matrix.RemoveColumnAt(-1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => matrix.RemoveColumnAt(2));
        matrix.RemoveColumnAt(1);
        InvalidOperationException last = Assert.ThrowsExactly<InvalidOperationException>(() => matrix.RemoveColumnAt(0));

        StringAssert.Contains(last.Message, "at least one column");
        Assert.AreEqual(1, matrix.ColumnCount);
        Assert.AreEqual(Grid(Row(Cell("a"))), MathOmmlSketch.Write(matrix));
    }

    [TestMethod]
    public void InsertRowAndColumn_RefuseAMatrixOfMoreThanTheCellLimit()
    {
        var matrix = new MathMatrix(100, 100);

        InvalidOperationException row = Assert.ThrowsExactly<InvalidOperationException>(() => matrix.InsertRow(0));
        InvalidOperationException column = Assert.ThrowsExactly<InvalidOperationException>(() => matrix.InsertColumn(0));

        StringAssert.Contains(row.Message, "Math.MaxMatrixCells");
        StringAssert.Contains(column.Message, "Math.MaxMatrixCells");
        Assert.AreEqual(100, matrix.RowCount);
        Assert.AreEqual(100, matrix.ColumnCount);
        Assert.AreSame(matrix, matrix[99, 99].Parent);
    }

    [TestMethod]
    public void SetColumnAlignment_SetsAnAlignmentForSeveralColumnsAtOnce()
    {
        MathMatrix matrix = Letters(1, 4);

        matrix.SetColumnAlignment(1, MathHorizontalAlignment.Right, 2);

        Assert.IsNull(matrix.GetDeclaredColumnAlignment(0));
        Assert.AreEqual(MathHorizontalAlignment.Right, matrix.GetColumnAlignment(1));
        Assert.AreEqual(MathHorizontalAlignment.Right, matrix.GetColumnAlignment(2));
        Assert.AreEqual(MathHorizontalAlignment.Center, matrix.GetColumnAlignment(3), "The default is center.");
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => matrix.SetColumnAlignment(3, MathHorizontalAlignment.Left, 2));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => matrix.SetColumnAlignment(0, MathHorizontalAlignment.Left, 0));
        Assert.IsNull(matrix.GetDeclaredColumnAlignment(3), "A refused range changes nothing.");
    }

    [TestMethod]
    public void MatrixEdits_RecordOneChangeAndMarkTheBodyLayoutDirty()
    {
        MathMatrix matrix = Letters(3, 3);
        (Presentation presentation, TextBody body, _, MathZone zone) = NewEquation(matrix);

        AssertOneChange(presentation, body, () => matrix.InsertRow(1));
        AssertOneChange(presentation, body, () => matrix.InsertColumn(2));
        AssertOneChange(presentation, body, () => matrix.RemoveRowAt(0));
        AssertOneChange(presentation, body, () => matrix.RemoveColumnAt(3));
        AssertOneChange(presentation, body, () => matrix.SetColumnAlignment(0, MathHorizontalAlignment.Left, 2));
        AssertNoChange(presentation, body, () => matrix.SetColumnAlignment(0, MathHorizontalAlignment.Left, 2));

        Assert.AreEqual(3, matrix.RowCount);
        Assert.AreEqual(3, matrix.ColumnCount);
        Assert.AreSame(zone, matrix.Parent);
    }

    [TestMethod]
    public void MatrixEdits_TellObserversOneChangeOfTheMatrixOnceTheGridIsConsistent()
    {
        MathMatrix matrix = Letters(2, 2);
        (Presentation presentation, _, _, _) = NewEquation(matrix);
        var changes = new List<(ChangeKind Kind, object Scope, int Rows, int Columns)>();
        presentation.VersionStamp.Changed += change =>
            changes.Add((change.Kind, change.Scope, matrix.RowCount, matrix.ColumnCount));

        matrix.InsertColumn(0);
        matrix.RemoveRowAt(1);

        Assert.HasCount(2, changes);
        Assert.AreEqual(ChangeKind.Property, changes[0].Kind);
        Assert.AreSame(matrix, changes[0].Scope);
        Assert.AreEqual((2, 3), (changes[0].Rows, changes[0].Columns), "The observer sees the finished grid.");
        Assert.AreEqual((1, 3), (changes[1].Rows, changes[1].Columns));
    }

    [TestMethod]
    public void MatrixEdits_KeepTheGridCloneable()
    {
        MathMatrix matrix = Letters(2, 2);
        matrix.InsertColumn(1);
        matrix.InsertRow(2);
        matrix.SetColumnAlignment(2, MathHorizontalAlignment.Left);

        MathMatrix copy = matrix.Clone();

        Assert.AreEqual(3, copy.RowCount);
        Assert.AreEqual(3, copy.ColumnCount);
        Assert.AreEqual(MathOmmlSketch.Write(matrix), MathOmmlSketch.Write(copy));
        Assert.AreEqual(MathHorizontalAlignment.Left, copy.GetDeclaredColumnAlignment(2));
    }

    // ---- Delimiter and equation-array arguments (FR-MTH-073) ----

    [TestMethod]
    public void DelimiterArguments_AreAddedAndRemovedButOneRemains()
    {
        var delimiter = new MathDelimiter();
        delimiter.Arguments[0].Add(new MathRun("a"));

        MathArgument second = delimiter.AddArgument();
        second.Add(new MathRun("b"));
        MathArgument third = delimiter.AddArgument();
        delimiter.RemoveArgumentAt(0);

        Assert.HasCount(2, delimiter.Arguments);
        Assert.AreSame(second, delimiter.Arguments[0]);
        Assert.AreSame(third, delimiter.Arguments[1]);
        delimiter.RemoveArgumentAt(1);
        InvalidOperationException last = Assert.ThrowsExactly<InvalidOperationException>(() => delimiter.RemoveArgumentAt(0));
        StringAssert.Contains(last.Message, "at least one argument");
        Assert.HasCount(1, delimiter.Arguments);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => delimiter.RemoveArgumentAt(1));
    }

    [TestMethod]
    public void EquationArrayRows_AreInsertedAndRemovedButOneRemains()
    {
        var array = new MathEquationArray();
        array.Rows[0].Add(new MathRun("a"));

        MathArgument end = array.InsertRow(1);
        end.Add(new MathRun("c"));
        MathArgument middle = array.InsertRow(1);
        middle.Add(new MathRun("b"));
        MathArgument first = array.InsertRow(0);

        Assert.AreEqual("<m:eqArr><m:e/><m:e><m:r><m:t>a</m:t></m:r></m:e><m:e><m:r><m:t>b</m:t></m:r></m:e><m:e><m:r><m:t>c</m:t></m:r></m:e></m:eqArr>", MathOmmlSketch.Write(array));
        Assert.AreSame(first, array.Rows[0]);
        array.RemoveRowAt(0);
        array.RemoveRowAt(0);
        array.RemoveRowAt(0);
        InvalidOperationException last = Assert.ThrowsExactly<InvalidOperationException>(() => array.RemoveRowAt(0));
        StringAssert.Contains(last.Message, "at least one row");
        Assert.HasCount(1, array.Rows);
        Assert.AreEqual("c", TextOf(array.Rows[0]));
    }

    [TestMethod]
    public void ArgumentEdits_RecordOneChangeEach()
    {
        var delimiter = new MathDelimiter();
        var array = new MathEquationArray();
        (Presentation presentation, TextBody body, _, _) = NewEquation(delimiter, array);

        AssertOneChange(presentation, body, () => delimiter.AddArgument());
        AssertOneChange(presentation, body, () => delimiter.RemoveArgumentAt(0));
        AssertOneChange(presentation, body, () => array.InsertRow(0));
        AssertOneChange(presentation, body, () => array.RemoveRowAt(0));
        AssertNoChange(presentation, body, () => Assert.ThrowsExactly<InvalidOperationException>(() => delimiter.RemoveArgumentAt(0)));
        AssertNoChange(presentation, body, () => Assert.ThrowsExactly<InvalidOperationException>(() => array.RemoveRowAt(0)));
    }

    // ---- Delimit (FR-MTH-072) ----

    [TestMethod]
    public void Delimit_SplitsAtTheTopLevelSeparatorRuns()
    {
        var a = new MathRun("a");
        var b = new MathRun("b");
        var c = new MathRun("c");
        var zone = new MathZone();
        zone.Add(a);
        zone.Add(new MathRun("|"));
        zone.Add(b);
        var fraction = new MathFraction();
        zone.Add(fraction);
        zone.Add(new MathRun("|"));
        zone.Add(c);

        MathDelimiter delimiter = zone.Delimit("|", "[", "]");

        Assert.HasCount(1, zone.Nodes);
        Assert.AreSame(delimiter, zone.Nodes[0]);
        Assert.AreEqual("[", delimiter.BeginCharacter);
        Assert.AreEqual("|", delimiter.SeparatorCharacter);
        Assert.AreEqual("]", delimiter.EndCharacter);
        Assert.HasCount(3, delimiter.Arguments);
        CollectionAssert.AreEqual(new MathNode[] { a }, NodesOf(delimiter.Arguments[0]), "The nodes keep their identity.");
        CollectionAssert.AreEqual(new MathNode[] { b, fraction }, NodesOf(delimiter.Arguments[1]));
        CollectionAssert.AreEqual(new MathNode[] { c }, NodesOf(delimiter.Arguments[2]));
        Assert.AreSame(delimiter.Arguments[1], fraction.Parent);
        Assert.AreEqual(
            "<m:oMath><m:d><m:dPr><m:begChr m:val=\"[\"/><m:sepChr m:val=\"|\"/><m:endChr m:val=\"]\"/></m:dPr>"
            + "<m:e><m:r><m:t>a</m:t></m:r></m:e>"
            + "<m:e><m:r><m:t>b</m:t></m:r><m:f><m:num/><m:den/></m:f></m:e>"
            + "<m:e><m:r><m:t>c</m:t></m:r></m:e></m:d></m:oMath>",
            MathOmmlSketch.Write(zone));
    }

    [TestMethod]
    public void Delimit_WithoutSeparatorRunsGivesOneArgumentAndDefaultsMatchTheSchema()
    {
        var zone = new MathZone();
        zone.Add(new MathRun("a"));
        zone.Add(new MathRun("a|b"));

        MathDelimiter delimiter = zone.Delimit();

        Assert.HasCount(1, delimiter.Arguments);
        Assert.HasCount(2, delimiter.Arguments[0].Nodes);
        Assert.AreEqual("(", delimiter.BeginCharacter);
        Assert.AreEqual("|", delimiter.SeparatorCharacter);
        Assert.AreEqual(")", delimiter.EndCharacter);
        Assert.AreEqual("a|b", ((MathRun)delimiter.Arguments[0].Nodes[1]).Text, "Only a run whose whole text is the separator splits.");
    }

    [TestMethod]
    public void Delimit_KeepsEmptyArgumentsBetweenAndAroundSeparators()
    {
        var zone = new MathZone();
        zone.Add(new MathRun(";"));
        zone.Add(new MathRun("a"));
        zone.Add(new MathRun(";"));
        zone.Add(new MathRun(";"));

        MathDelimiter delimiter = zone.Delimit(";", string.Empty, string.Empty);

        Assert.HasCount(4, delimiter.Arguments);
        Assert.AreEqual("<m:oMath><m:d><m:dPr><m:begChr m:val=\"\"/><m:sepChr m:val=\";\"/><m:endChr m:val=\"\"/></m:dPr><m:e/><m:e><m:r><m:t>a</m:t></m:r></m:e><m:e/><m:e/></m:d></m:oMath>", MathOmmlSketch.Write(zone));
    }

    [TestMethod]
    public void Delimit_OfAnEmptyZoneGivesOneEmptyArgument()
    {
        var zone = new MathZone();

        MathDelimiter delimiter = zone.Delimit();

        Assert.HasCount(1, zone.Nodes);
        Assert.HasCount(1, delimiter.Arguments);
        Assert.IsEmpty(delimiter.Arguments[0].Nodes);
    }

    [TestMethod]
    public void Delimit_WithAnEmptySeparatorSplitsNowhere()
    {
        var zone = new MathZone();
        zone.Add(new MathRun(string.Empty));
        zone.Add(new MathRun("a"));

        MathDelimiter delimiter = zone.Delimit(string.Empty, "(", ")");

        Assert.HasCount(1, delimiter.Arguments);
        Assert.HasCount(2, delimiter.Arguments[0].Nodes);
        Assert.AreEqual(string.Empty, delimiter.SeparatorCharacter);
    }

    [TestMethod]
    public void Delimit_RefusesBadCharactersAndChangesNothing()
    {
        var zone = new MathZone();
        var a = new MathRun("a");
        zone.Add(a);

        Assert.ThrowsExactly<ArgumentNullException>(() => zone.Delimit(null!, "(", ")"));
        Assert.ThrowsExactly<ArgumentNullException>(() => zone.Delimit("|", null!, ")"));
        Assert.ThrowsExactly<ArgumentNullException>(() => zone.Delimit("|", "(", null!));
        Assert.ThrowsExactly<ArgumentException>(() => zone.Delimit("||", "(", ")"));
        Assert.ThrowsExactly<ArgumentException>(() => zone.Delimit("|", "((", ")"));
        Assert.ThrowsExactly<ArgumentException>(() => zone.Delimit("|", "(", "\u0001"));

        CollectionAssert.AreEqual(new MathNode[] { a }, NodesOf(zone));
        Assert.AreSame(zone, a.Parent);
    }

    [TestMethod]
    public void Delimit_RecordsOneChange()
    {
        (Presentation presentation, TextBody body, _, MathZone attached) = NewEquation(new MathRun("a"), new MathRun("|"), new MathRun("b"));
        var changes = new List<(ChangeKind Kind, object Scope)>();
        presentation.VersionStamp.Changed += change => changes.Add((change.Kind, change.Scope));

        AssertOneChange(presentation, body, () => attached.Delimit("|", "(", ")"));

        Assert.HasCount(1, changes);
        Assert.AreEqual(ChangeKind.Property, changes[0].Kind);
        Assert.AreSame(attached, changes[0].Scope);
    }

    [TestMethod]
    public void Delimit_RefusesToNestDeeperThanTheLimit()
    {
        // A chain of 64 delimiters is the deepest equation; wrapping it once more would make 65 levels.
        var zone = new MathZone();
        var outer = new MathDelimiter();
        zone.Add(outer);
        MathDelimiter inner = outer;
        for (int i = 1; i < 64; i++)
        {
            var next = new MathDelimiter();
            inner.Arguments[0].Add(next);
            inner = next;
        }

        InvalidOperationException tooDeep = Assert.ThrowsExactly<InvalidOperationException>(() => zone.Delimit());

        StringAssert.Contains(tooDeep.Message, "Math.MaxNestingDepth");
        Assert.HasCount(1, zone.Nodes);
        Assert.AreSame(outer, zone.Nodes[0], "A refused wrap leaves the zone as it was.");
        Assert.AreSame(zone, outer.Parent);

        // One level less fits.
        var parent = (MathDelimiter)outer.Arguments[0].Nodes[0];
        var shorter = new MathZone();
        shorter.Add(parent.Clone());
        MathDelimiter wrapped = shorter.Delimit();
        Assert.AreSame(wrapped, shorter.Nodes[0]);
    }

    // ---- Join, insertion and removal in every structure (FR-MTH-074) ----

    private static MathNode[] EveryStructure()
    {
        return
        [
            new MathAccent(),
            new MathBar(),
            new MathBorderBox(),
            new MathBox(),
            new MathDelimiter(),
            new MathEquationArray(),
            new MathFraction(),
            new MathFunction(),
            new MathGroupCharacter(),
            new MathLowerLimit(),
            new MathUpperLimit(),
            new MathMatrix(2, 2),
            new MathNary(),
            new MathPhantom(),
            new MathRadical(),
            new MathPreSubSuperscript(),
            new MathSubscript(),
            new MathSuperscript(),
            new MathSubSuperscript(),
        ];
    }

    [TestMethod]
    public void EveryArgumentOfEveryStructure_TakesNodesInsertedAndRemoved()
    {
        MathNode[] structures = EveryStructure();
        (Presentation presentation, TextBody body, _, MathZone zone) = NewEquation(structures);
        int arguments = 0;

        foreach (MathNode structure in structures)
        {
            var collected = new List<MathArgument>();
            structure.CollectArguments(collected);
            Assert.IsNotEmpty(collected, structure.GetType().Name);
            foreach (MathArgument argument in collected)
            {
                arguments++;
                var first = new MathRun("1");
                var second = new MathRun("2");
                string name = structure.GetType().Name;
                AssertOneChange(presentation, body, () => argument.Add(first));
                AssertOneChange(presentation, body, () => argument.Insert(0, second));
                Assert.AreEqual("21", TextOf(argument), name);
                AssertOneChange(presentation, body, () => argument.RemoveAt(0));
                Assert.AreEqual("1", TextOf(argument), name);
                AssertOneChange(presentation, body, () => argument.Clear());
                Assert.IsEmpty(argument.Nodes, name);
                Assert.IsNull(second.Parent, "A removed node is detached.");
            }
        }

        Assert.AreEqual(structures.Length, zone.Nodes.Count);
        Assert.IsGreaterThanOrEqualTo(structures.Length, arguments);
    }

    [TestMethod]
    public void Join_MovesTheNodesOfAnotherZoneToTheEndAsOneChange()
    {
        var a = new MathRun("a");
        (Presentation presentation, TextBody body, _, MathZone zone) = NewEquation(a);
        var other = new MathZone();
        var b = new MathRun("b");
        var fraction = new MathFraction();
        other.Add(b);
        other.Add(fraction);

        AssertOneChange(presentation, body, () => zone.Join(other));

        CollectionAssert.AreEqual(new MathNode[] { a, b, fraction }, NodesOf(zone));
        Assert.IsEmpty(other.Nodes);
        Assert.AreSame(zone, b.Parent);
    }

    [TestMethod]
    public void SetContent_ReplacesInlineMathByDisplayMathAndTheOldContentKeepsItsNodes()
    {
        var a = new MathRun("a");
        (Presentation presentation, TextBody body, MathItem item, MathZone zone) = NewEquation(a);
        var display = new MathParagraph();
        display.Zones[0].Add(new MathRun("z"));

        AssertOneChange(presentation, body, () => item.SetContent(display));

        Assert.IsTrue(item.IsDisplay);
        Assert.AreSame(display, item.Content);
        Assert.IsNull(zone.Parent);
        Assert.AreSame(a, zone.Nodes[0], "The detached zone keeps its nodes.");
        AssertNoChange(presentation, body, () => item.SetContent(display));
    }

    // ---- ApplyFormat (FR-MTH-075) ----

    [TestMethod]
    public void ApplyFormat_ReachesEveryRunAndEveryStructuresControlProperties()
    {
        var x = new MathRun("x");
        var fraction = new MathFraction();
        var a = new MathRun("a");
        var b = new MathRun("b");
        fraction.Numerator.Add(a);
        fraction.Denominator.Add(b);
        var delimiter = new MathDelimiter();
        var y = new MathRun("y");
        delimiter.Arguments[0].Add(y);
        (Presentation presentation, TextBody body, MathItem item, _) = NewEquation(x, fraction, delimiter);
        int calls = 0;

        AssertOneChange(
            presentation,
            body,
            () => item.ApplyFormat(properties =>
            {
                calls++;
                properties.Bold = true;
                properties.Italic = false;
            }));

        Assert.AreEqual(6, calls, "Four runs and two structures.");
        foreach (MathRun run in new[] { x, a, b, y })
        {
            Assert.IsTrue(run.DrawingProperties!.Bold, run.Text);
            Assert.IsFalse(run.DrawingProperties.Italic, run.Text);
            Assert.AreEqual("Cambria Math", run.DrawingProperties.Latin?.Typeface, "The math font stays.");
        }

        Assert.IsTrue(fraction.ControlProperties!.Bold);
        Assert.IsTrue(delimiter.ControlProperties!.Bold);
        Assert.IsNull(fraction.Numerator.ControlPropertiesOrNull, "No end mark is created for an argument.");
        Assert.IsNull(delimiter.Arguments[0].ControlPropertiesOrNull);
    }

    [TestMethod]
    public void ApplyFormat_VisitsAStructureBeforeTheNodesInsideItInDocumentOrder()
    {
        var a = new MathRun("a");
        var b = new MathRun("b");
        var c = new MathRun("c");
        var fraction = new MathFraction();
        fraction.Numerator.Add(a);
        fraction.Denominator.Add(b);
        (_, _, MathItem item, _) = NewEquation(fraction, c);
        var seen = new List<RunProperties>();

        item.ApplyFormat(seen.Add);

        Assert.HasCount(4, seen);
        Assert.AreSame(fraction.ControlProperties, seen[0]);
        Assert.AreSame(a.DrawingProperties, seen[1]);
        Assert.AreSame(b.DrawingProperties, seen[2]);
        Assert.AreSame(c.DrawingProperties, seen[3]);
    }

    [TestMethod]
    public void ApplyFormat_GivesARunWithoutDrawingPropertiesPropertiesThatDeclareOnlyTheFormat()
    {
        var fromFile = MathRun.CreateFromFile("q", null);
        Assert.IsNull(fromFile.DrawingProperties);
        (_, _, MathItem item, _) = NewEquation(fromFile);

        item.ApplyFormat(static properties => properties.Size = Length.FromPoints(18));

        Assert.IsNotNull(fromFile.DrawingProperties);
        Assert.AreEqual(Length.FromPoints(18), fromFile.DrawingProperties.Size);
        Assert.IsNull(fromFile.DrawingProperties.Latin, "A run read from a file gets no math font of its own.");
    }

    [TestMethod]
    public void ApplyFormat_ChangesTheEndMarkOfAnArgumentOnlyWhereItExists()
    {
        var fraction = new MathFraction();
        fraction.Numerator.ControlProperties.Language = "de-DE";
        (_, _, MathItem item, _) = NewEquation(fraction);

        item.ApplyFormat(static properties => properties.Bold = true);

        Assert.IsTrue(fraction.Numerator.ControlProperties.Bold);
        Assert.IsNull(fraction.Denominator.ControlPropertiesOrNull);
    }

    [TestMethod]
    public void ApplyFormat_FormatsEveryZoneOfDisplayMath()
    {
        var display = new MathParagraph();
        var first = new MathRun("a");
        var second = new MathRun("b");
        display.Zones[0].Add(first);
        var line = new MathZone();
        line.Add(second);
        display.AddZone(line);
        (Presentation presentation, TextBody body) = NewBody();
        var item = MathItem.FromContent(display);
        body.InsertMathParagraph(0, item);
        body.MarkLayoutClean();

        AssertOneChange(presentation, body, () => item.ApplyFormat(static properties => properties.Italic = true));

        Assert.IsTrue(first.DrawingProperties!.Italic);
        Assert.IsTrue(second.DrawingProperties!.Italic);
    }

    [TestMethod]
    public void ApplyFormat_ThatChangesNothingRecordsNothing()
    {
        var run = new MathRun("x", new RunProperties { Bold = true });
        (Presentation presentation, TextBody body, MathItem item, _) = NewEquation(run);

        AssertNoChange(presentation, body, () => item.ApplyFormat(static properties => properties.Bold = true));
        AssertNoChange(presentation, body, () => MathItem.FromContent(new MathZone()).ApplyFormat(static properties => properties.Bold = true));
    }

    [TestMethod]
    public void ApplyFormat_ThatThrowsStillRecordsTheOneChangeOfWhatItDid()
    {
        var fraction = new MathFraction();
        var a = new MathRun("a");
        fraction.Numerator.Add(a);
        (Presentation presentation, _, MathItem item, _) = NewEquation(fraction);
        long version = presentation.Version;
        int calls = 0;

        Assert.ThrowsExactly<FormatException>(() => item.ApplyFormat(properties =>
        {
            properties.Bold = true;
            if (++calls == 2)
            {
                throw new FormatException();
            }
        }));

        Assert.AreEqual(version + 1, presentation.Version, "The changes made before the failure are recorded once.");
        Assert.IsTrue(fraction.ControlProperties!.Bold);
        Assert.IsTrue(a.DrawingProperties!.Bold);
    }

    [TestMethod]
    public void ApplyFormat_RefusesNull()
    {
        (_, _, MathItem item, _) = NewEquation();

        Assert.ThrowsExactly<ArgumentNullException>(() => item.ApplyFormat((Action<RunProperties>)null!));
    }

    // ---- Paragraph.InsertMath (FR-MTH-076) ----

    private static MathItem InlineMath(string text)
    {
        var zone = new MathZone();
        zone.Add(new MathRun(text));
        return MathItem.FromContent(zone);
    }

    private static string Describe(Paragraph paragraph)
    {
        return string.Join(
            "|",
            paragraph.Items.Select(static item => item switch
            {
                Run run => "r:" + run.Text,
                MathItem math => "m:" + string.Concat(((MathZone)math.Content).Nodes.OfType<MathRun>().Select(static run => run.Text)),
                _ => item.GetType().Name,
            }));
    }

    [TestMethod]
    public void InsertMath_InsideARunSplitsItIntoTwoRunsWithTheSameProperties()
    {
        (Presentation presentation, TextBody body) = NewBody();
        Paragraph paragraph = body.Paragraphs[0];
        Run run = paragraph.AppendRun("abcd");
        run.Properties.Bold = true;
        body.MarkLayoutClean();
        MathItem item = InlineMath("x");

        AssertOneChange(presentation, body, () => paragraph.InsertMath(2, item));

        Assert.AreEqual("r:ab|m:x|r:cd", Describe(paragraph));
        Assert.AreSame(run, paragraph.Items[0], "The first half keeps the original run.");
        Assert.IsTrue(((Run)paragraph.Items[2]).Properties.Bold);
        Assert.IsTrue(run.Properties.Bold);
        Assert.AreSame(paragraph, item.Parent);
        Assert.AreEqual(7, paragraph.Items.Sum(static i => i.AgentLength)); // ab $x$ cd
    }

    [TestMethod]
    public void InsertMath_AtTheStartTheEndAndBetweenItems_DoesNotSplit()
    {
        (Presentation presentation, TextBody body) = NewBody();
        Paragraph paragraph = body.Paragraphs[0];
        _ = paragraph.AppendRun("ab");
        _ = paragraph.AppendRun("cd");
        body.MarkLayoutClean();

        AssertOneChange(presentation, body, () => paragraph.InsertMath(2, InlineMath("m")));
        AssertOneChange(presentation, body, () => paragraph.InsertMath(0, InlineMath("s")));
        AssertOneChange(presentation, body, () => paragraph.InsertMath(paragraph.Items.Sum(static i => i.AgentLength), InlineMath("e")));

        Assert.AreEqual("m:s|r:ab|m:m|r:cd|m:e", Describe(paragraph));
    }

    [TestMethod]
    public void InsertMath_IntoAnEmptyParagraph()
    {
        (Presentation presentation, TextBody body) = NewBody();
        Paragraph paragraph = body.Paragraphs[0];

        AssertOneChange(presentation, body, () => paragraph.InsertMath(0, InlineMath("x")));

        Assert.AreEqual("m:x", Describe(paragraph));
    }

    [TestMethod]
    public void InsertMath_CountsEarlierMathItemsInTheOffsets()
    {
        (_, TextBody body) = NewBody();
        Paragraph paragraph = body.Paragraphs[0];
        _ = paragraph.AppendRun("abcd");

        paragraph.InsertMath(2, InlineMath("1"));
        paragraph.InsertMath(6, InlineMath("2"));

        // Agent text: a b $1$ c d, so offset 6 lies between c and d.
        Assert.AreEqual("r:ab|m:1|r:c|m:2|r:d", Describe(paragraph));
    }

    [TestMethod]
    public void InsertMath_RefusesAnOffsetInsideAFieldOrASurrogatePairOrOutsideTheParagraph()
    {
        (Presentation presentation, TextBody body) = NewBody();
        Paragraph paragraph = body.Paragraphs[0];
        _ = paragraph.AppendRun("a😀");
        TextField field = paragraph.AppendField(FieldType.SlideNumber);
        field.CachedText = "12";
        body.MarkLayoutClean();
        MathItem item = InlineMath("x");

        // Agent text: a (surrogate pair) 1 2: lengths 1 + 2 + 2 = 5.
        AssertNoChange(presentation, body, () =>
        {
            ArgumentException pair = Assert.ThrowsExactly<ArgumentException>(() => paragraph.InsertMath(2, item));
            StringAssert.Contains(pair.Message, "surrogate pair");
            ArgumentException inField = Assert.ThrowsExactly<ArgumentException>(() => paragraph.InsertMath(4, item));
            StringAssert.Contains(inField.Message, "TextField");
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => paragraph.InsertMath(6, item));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => paragraph.InsertMath(-1, item));
        });

        Assert.IsFalse(item.IsAttached, "A refused insertion leaves the item detached.");
        Assert.AreEqual(2, paragraph.Items.Count);
        paragraph.InsertMath(3, item);
        Assert.AreEqual("r:a😀|m:x|TextField", Describe(paragraph));
    }

    [TestMethod]
    public void InsertMath_RefusesNullDisplayMathAndOwnedItems()
    {
        (Presentation presentation, TextBody body) = NewBody();
        Paragraph paragraph = body.Paragraphs[0];
        MathItem owned = InlineMath("o");
        paragraph.InsertMath(0, owned);
        body.MarkLayoutClean();

        AssertNoChange(presentation, body, () =>
        {
            Assert.ThrowsExactly<ArgumentNullException>(() => paragraph.InsertMath(0, null!));
            ArgumentException display = Assert.ThrowsExactly<ArgumentException>(() => paragraph.InsertMath(0, MathItem.FromContent(new MathParagraph())));
            StringAssert.Contains(display.Message, "InsertMathParagraph");
            InvalidOperationException again = Assert.ThrowsExactly<InvalidOperationException>(() => paragraph.InsertMath(0, owned));
            StringAssert.Contains(again.Message, "MathItem");
        });

        Assert.AreEqual("m:o", Describe(paragraph));
    }

    // ---- TextBody.InsertMathParagraph (FR-MTH-076) ----

    [TestMethod]
    public void InsertMathParagraph_AddsDisplayMathAsAParagraphOfItsOwnWithNeighbourFormatting()
    {
        (Presentation presentation, TextBody body) = NewBody();
        body.Paragraphs[0].AppendRun("text");
        body.Paragraphs[0].Level = 2;
        body.MarkLayoutClean();
        var display = new MathParagraph();
        display.Zones[0].Add(new MathRun("E"));
        var item = MathItem.FromContent(display);
        Paragraph? created = null;

        AssertOneChange(presentation, body, () => created = body.InsertMathParagraph(1, item));

        Assert.HasCount(2, body.Paragraphs);
        Assert.AreSame(created, body.Paragraphs[1]);
        Assert.HasCount(1, created!.Items);
        Assert.AreSame(item, created.Items[0]);
        Assert.IsTrue(item.IsDisplay);
        Assert.AreEqual(2, created.Level, "The new paragraph is formatted like its neighbour.");
        Assert.AreEqual("r:text", Describe(body.Paragraphs[0]));
    }

    [TestMethod]
    public void InsertMathParagraph_AtTheStartTakesTheFormattingOfTheNextParagraphUnlessNoneIsAsked()
    {
        (_, TextBody body) = NewBody();
        body.Paragraphs[0].Level = 3;

        Paragraph first = body.InsertMathParagraph(0, MathItem.FromContent(new MathParagraph()));
        Paragraph second = body.InsertMathParagraph(0, MathItem.FromContent(new MathParagraph()), FormatSource.None);

        Assert.AreEqual(3, first.Level);
        Assert.AreEqual(0, second.Level);
        Assert.HasCount(3, body.Paragraphs);
        Assert.AreSame(second, body.Paragraphs[0]);
        Assert.AreSame(first, body.Paragraphs[1]);
    }

    [TestMethod]
    public void InsertMathParagraph_AcceptsInlineMathToo()
    {
        (_, TextBody body) = NewBody();

        Paragraph created = body.InsertMathParagraph(1, InlineMath("x"));

        Assert.AreEqual("m:x", Describe(created));
    }

    [TestMethod]
    public void InsertMathParagraph_RefusesBadArgumentsAndChangesNothing()
    {
        (Presentation presentation, TextBody body) = NewBody();
        MathItem owned = InlineMath("o");
        body.Paragraphs[0].InsertItem(0, owned);
        body.MarkLayoutClean();

        AssertNoChange(presentation, body, () =>
        {
            Assert.ThrowsExactly<ArgumentNullException>(() => body.InsertMathParagraph(0, null!));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => body.InsertMathParagraph(-1, InlineMath("x")));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => body.InsertMathParagraph(2, InlineMath("x")));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => body.InsertMathParagraph(0, InlineMath("x"), (FormatSource)99));
            Assert.ThrowsExactly<InvalidOperationException>(() => body.InsertMathParagraph(0, owned));
        });

        Assert.HasCount(1, body.Paragraphs);
        Assert.AreSame(body.Paragraphs[0], owned.Parent);
    }

    // ---- ApplyFormat with a patch (FR-MTH-075) ----

    [TestMethod]
    public void ApplyFormatPatch_SetsAndClearsOnRunsAndControlProperties()
    {
        var run = new MathRun("a");
        var fraction = new MathFraction();
        fraction.Numerator.Add(run);
        (Presentation presentation, TextBody body, MathItem item, _) = NewEquation(fraction);

        item.ApplyFormat(new RunFormatPatch { Bold = true, Italic = true });
        long after = presentation.Version;
        item.ApplyFormat(new RunFormatPatch { Italic = false, Clear = new HashSet<RunProperty> { RunProperty.Bold } });

        Assert.IsNull(run.DrawingProperties!.Bold);
        Assert.AreEqual(false, run.DrawingProperties.Italic);
        Assert.IsNull(fraction.ControlProperties!.Bold);
        Assert.AreEqual(false, fraction.ControlProperties.Italic);
        Assert.AreEqual(after + 1, presentation.Version);
        Assert.IsTrue(body.IsLayoutDirty);
    }

    [TestMethod]
    public void ApplyFormatPatch_WithABadValue_ChangesNothing()
    {
        var run = new MathRun("a");
        (Presentation presentation, TextBody body, MathItem item, _) = NewEquation(run);
        body.MarkLayoutClean();

        AssertNoChange(presentation, body, () =>
        {
            Assert.ThrowsExactly<ArgumentNullException>(() => item.ApplyFormat((RunFormatPatch)null!));
            Assert.Throws<ArgumentException>(() => item.ApplyFormat(new RunFormatPatch { Bold = true, Size = Length.FromPoints(100000) }));
        });

        Assert.IsNull(run.DrawingProperties?.Bold, "The valid value of the patch is not applied either.");
    }

    // ---- Fixtures: a host for the text body ----

    /// <summary>A node that holds one text body, standing in for a shape.</summary>
    private sealed class BodyHost : ModelNode
    {
        private TextBody? _body;

        public void SetBody(TextBody body)
        {
            SetChild(ref _body, body);
        }
    }

    /// <summary>The hosts of a presentation, so that the bodies they hold are versioned.</summary>
    private sealed class BodyHostCollection : ModelCollection<BodyHost>
    {
        public BodyHostCollection(Presentation owner)
            : base(owner)
        {
        }

        public BodyHost Add(BodyHost host)
        {
            AttachLast(host);
            return host;
        }
    }
}
