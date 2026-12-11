// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Vba;

namespace PowerSharp.Tests.Vba;

/// <summary>Tests of the macro enumeration (T33.06.01, FR-VBA-142, FR-VBA-161).</summary>
[TestClass]
public sealed class MacroEnumeratorTests
{
    private static IReadOnlyList<VbaMacro> Scan(string source, string moduleName = "Module1")
    {
        var project = new VbaProject();
        project.Modules.AddStandardModule(moduleName).SourceCode = source;
        return MacroEnumerator.Enumerate(project);
    }

    private static void AssertSequence<T>(IEnumerable<T> actual, params T[] expected)
    {
        CollectionAssert.AreEqual(expected, actual.ToArray());
    }

    [TestMethod]
    public void Enumerate_ListsPublicAndDefaultScopeProceduresOnly()
    {
        IReadOnlyList<VbaMacro> macros = Scan(
            "Attribute VB_Name = \"Module1\"\r\n"
            + "Option Explicit\r\n"
            + "Public Sub Alpha()\r\n"
            + "End Sub\r\n"
            + "Private Sub Hidden()\r\n"
            + "End Sub\r\n"
            + "Function Beta(ByVal x As Long) As Long\r\n"
            + "    Beta = x\r\n"
            + "End Function\r\n"
            + "Friend Function Gamma()\r\n"
            + "End Function\r\n"
            + "Public Static Sub Delta()\r\n"
            + "End Sub\r\n"
            + "Static Function Epsilon()\r\n"
            + "End Function\r\n"
            + "Private Static Sub Zeta()\r\n"
            + "End Sub\r\n");

        AssertSequence(macros.Select(m => m.Name), "Alpha", "Beta", "Delta", "Epsilon");
        AssertSequence(macros.Select(m => m.IsFunction), false, true, false, true);
        AssertSequence(macros.Select(m => m.Line), 3, 7, 12, 14);
        Assert.IsTrue(macros.All(m => m.ModuleName == "Module1"));
    }

    [TestMethod]
    public void Enumerate_CountsParameters()
    {
        IReadOnlyList<VbaMacro> macros = Scan(
            "Sub NoParens\r\n"
            + "End Sub\r\n"
            + "Sub Empty()\r\n"
            + "End Sub\r\n"
            + "Sub Spaces(  )\r\n"
            + "End Sub\r\n"
            + "Sub One(a As Long)\r\n"
            + "End Sub\r\n"
            + "Sub Three(ByVal a As Long, ByRef b() As String, Optional c As String = \"x,y)(\")\r\n"
            + "End Sub\r\n"
            + "Sub Variadic(first, ParamArray rest() As Variant)\r\n"
            + "End Sub\r\n"
            + "Sub Nested(Optional a As Variant = Array(1, 2), b)\r\n"
            + "End Sub\r\n"
            + "Sub Bracketed([a,b] As Long, c)\r\n"
            + "End Sub\r\n");

        AssertSequence(macros.Select(m => m.ParameterCount), 0, 0, 0, 1, 3, 2, 2, 2);
    }

    [TestMethod]
    public void Enumerate_JoinsContinuationLines()
    {
        IReadOnlyList<VbaMacro> macros = Scan(
            "Public Sub Split( _\r\n"
            + "    ByVal a As Long, _\r\n"
            + "    ByVal b As Long, _\r\n"
            + "    ByVal c As Long _\r\n"
            + ")\r\n"
            + "End Sub\r\n"
            + "Public _\r\n"
            + "    Function Wrapped _\r\n"
            + "    (x)\r\n"
            + "End Function\r\n"
            + "Sub After()\r\n"
            + "End Sub\r\n");

        AssertSequence(macros.Select(m => m.Name), "Split", "Wrapped", "After");
        AssertSequence(macros.Select(m => m.ParameterCount), 3, 1, 0);
        AssertSequence(macros.Select(m => m.Line), 1, 7, 11);
    }

    [TestMethod]
    public void Enumerate_ContinuedCommentOrStatementDoesNotDeclareProcedures()
    {
        IReadOnlyList<VbaMacro> macros = Scan(
            "' a comment that continues _\r\n"
            + "Public Sub InComment()\r\n"
            + "Dim total As Long: total = 1 + _\r\n"
            + "Sub InStatement()\r\n"
            + "Public Sub Real()\r\n"
            + "End Sub\r\n"
            + "Dim x_\r\n"
            + "Sub Underscored_()\r\n"
            + "End Sub\r\n");

        AssertSequence(macros.Select(m => m.Name), "Real", "Underscored_");
    }

    [TestMethod]
    public void Enumerate_IgnoresCommentsDeclareStatementsAndBodyStatements()
    {
        IReadOnlyList<VbaMacro> macros = Scan(
            "' Public Sub CommentedOut()\r\n"
            + "Rem Public Sub RemmedOut()\r\n"
            + "Public Declare Function GetTickCount Lib \"kernel32\" () As Long\r\n"
            + "Private Declare PtrSafe Sub Sleep Lib \"kernel32\" (ByVal ms As Long)\r\n"
            + "Public Property Get Value() As Long\r\n"
            + "End Property\r\n"
            + "Public Const Subtotal = 3\r\n"
            + "Public Subtotal2 As Long\r\n"
            + "Public Sub Real()\r\n"
            + "    Static counter As Long\r\n"
            + "    Dim s As String: s = \"Public Sub InString()\"\r\n"
            + "    Exit Sub\r\n"
            + "End Sub\r\n");

        AssertSequence(macros.Select(m => m.Name), "Real");
    }

    [TestMethod]
    public void Enumerate_SetsAutoRunFlagCaseInsensitively()
    {
        IReadOnlyList<VbaMacro> macros = Scan(
            "Sub Auto_Open()\r\nEnd Sub\r\n"
            + "Sub auto_close()\r\nEnd Sub\r\n"
            + "Sub AUTO_EXEC()\r\nEnd Sub\r\n"
            + "Sub AutoExec()\r\nEnd Sub\r\n"
            + "Sub OnSlideShowPageChange(ByVal SSW As SlideShowWindow)\r\nEnd Sub\r\n"
            + "Sub OnSlideShowTerminate(ByVal SSW As SlideShowWindow)\r\nEnd Sub\r\n"
            + "Sub Document_Open()\r\nEnd Sub\r\n"
            + "Sub AutoOpen()\r\nEnd Sub\r\n"
            + "Sub Normal()\r\nEnd Sub\r\n");

        AssertSequence(macros.Select(m => m.IsAutoRun), true, true, true, true, true, true, false, false, false);
    }

    [TestMethod]
    public void Enumerate_SkipsNonStandardModules()
    {
        var project = new VbaProject();
        project.Modules.AddClassModule("Widget").SourceCode =
            "Attribute VB_Name = \"Widget\"\r\nPublic Sub Method()\r\nEnd Sub\r\n";
        project.Modules.AddStandardModule("First").SourceCode = "Sub A()\r\nEnd Sub\r\n";
        project.Modules.AddStandardModule("Second").SourceCode = "Function B()\r\nEnd Function\r\n";

        IReadOnlyList<VbaMacro> macros = MacroEnumerator.Enumerate(project);

        AssertSequence(macros.Select(m => m.Name), "A", "B");
        AssertSequence(macros.Select(m => m.ModuleName), "First", "Second");
    }

    [TestMethod]
    public void Enumerate_EmptyProjectAndEmptySourceYieldNothing()
    {
        var project = new VbaProject();
        Assert.IsEmpty(MacroEnumerator.Enumerate(project));

        project.Modules.AddStandardModule("Module1").SourceCode = string.Empty;
        Assert.IsEmpty(MacroEnumerator.Enumerate(project));
    }

    [TestMethod]
    public void Enumerate_NullProject_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => MacroEnumerator.Enumerate(null!));
    }

    [TestMethod]
    public void Enumerate_ListsFirstOfDuplicateNamesAcrossConditionalBranches()
    {
        IReadOnlyList<VbaMacro> macros = Scan(
            "#If VBA7 Then\r\n"
            + "Public Sub Run(a As Long)\r\n"
            + "End Sub\r\n"
            + "#Else\r\n"
            + "Public Sub RUN()\r\n"
            + "End Sub\r\n"
            + "#End If\r\n");

        Assert.HasCount(1, macros);
        Assert.AreEqual("Run", macros[0].Name);
        Assert.AreEqual(1, macros[0].ParameterCount);
        Assert.AreEqual(2, macros[0].Line);
    }

    [TestMethod]
    public void Enumerate_HandlesSuffixesBracketedNamesTabsAndMixedCase()
    {
        IReadOnlyList<VbaMacro> macros = Scan(
            "\tPUBLIC\tFUNCTION\tName$(x)\r\n"
            + "End Function\r\n"
            + "sub [Odd Name]()\r\n"
            + "end sub\r\n"
            + "Sub 1Bad()\r\n"
            + "Sub\r\n"
            + "Public Sub ()\r\n");

        AssertSequence(macros.Select(m => m.Name), "Name", "Odd Name");
        AssertSequence(macros.Select(m => m.IsFunction), true, false);
    }

    [TestMethod]
    public void Enumerate_UnterminatedParameterListAndTrailingContinuationDoNotThrow()
    {
        IReadOnlyList<VbaMacro> macros = Scan("Sub Open(a, b _");

        Assert.HasCount(1, macros);
        Assert.AreEqual(2, macros[0].ParameterCount);

        Assert.IsEmpty(Scan("_"));
        Assert.IsEmpty(Scan("Public _\r\n_\r\n_"));
    }

    [TestMethod]
    public void Enumerate_AcceptsLfSourceAssignedBySetter()
    {
        IReadOnlyList<VbaMacro> macros = Scan("Sub A()\nEnd Sub\nSub B()\rEnd Sub\r\n");

        AssertSequence(macros.Select(m => m.Name), "A", "B");
        AssertSequence(macros.Select(m => m.Line), 1, 3);
    }

    [TestMethod]
    public void Enumerate_ScansManyProceduresWithoutQuadraticBlowUp()
    {
        const int Count = 50_000;
        var source = new StringBuilder();
        for (int i = 0; i < Count; i++)
        {
            source.Append("Public Sub P").Append(i).Append("(a, b)\r\nEnd Sub\r\n");
        }

        IReadOnlyList<VbaMacro> macros = Scan(source.ToString());

        Assert.HasCount(Count, macros);
        Assert.AreEqual("P49999", macros[^1].Name);
        Assert.AreEqual((2 * (Count - 1)) + 1, macros[^1].Line);
        Assert.IsTrue(macros.All(m => m.ParameterCount == 2));
    }
}
