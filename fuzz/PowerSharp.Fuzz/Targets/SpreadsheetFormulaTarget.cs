// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Primitives.Operations;
using PowerSharp.Spreadsheet;
using PowerSharp.Spreadsheet.Formulas;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// Workbook formulas of chart data (spec 16 section 6.11, T16.20.02): <see cref="FormulaTokenizer"/> and <see cref="FormulaParser"/>, which never
/// throw for text. The first input byte picks the comma rule (cell formula, defined name or chart reference); the rest is the formula. The
/// limits are small so that the depth, function-nesting and argument limits are reached by inputs of the engine's length.
/// </summary>
internal sealed class SpreadsheetFormulaTarget : IFuzzTarget
{
    private static readonly ChartWorkbookOptions s_options = new() { MaxFormulaLength = 4_096, MaxEvaluationDepth = 96 };

    public string Name => "spreadsheet-formula";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Text;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } = TextInput.Seeds(
        "0SUM(Sheet1!$B$2:$B$5)/COUNT(B2:B5)",
        "0-2^2+2^3^2&\"x\"\"y\"<>50%",
        "0IF(A1>=1,,_xlfn.XLOOKUP(A1,{1,2;3,4},'My sheet'!C:C))",
        "0SUM((A1,C1)) A1:B2 B1:C3",
        "0Sheet1:Sheet3!A1+[1]Sheet1!A1+Sheet1!#REF!+[0]!Name",
        "0Table1[[#This Row],[Col]]*@A1:A3+A1#",
        "1Sheet1!$A$1:$A$3,Sheet1!$C$1",
        "2('Chart data'!$B$1,'Chart data'!$D$1)",
        "0----1+++1%%",
        "0_xlfn.LET(_xlpm.x,1,_xlpm.x+1)");

    public IReadOnlyList<string> Dictionary { get; } =
    [
        "SUM(", "IF(", "_xlfn.", "_xlfn._xlws.", "_xlpm.", "(", ")", ",", ":", "!", "Sheet1!", "'a b'!", "[1]", "$", "A1", "$B$2", "XFD1048576", "A:C",
        "1:3", "{", "}", ";", "\"", "#REF!", "#N/A", "#", "@", " ", "+", "-", "*", "/", "^", "&", "%", "=", "<>", "<=", ">=", "<", ">", "TRUE",
        "1E5", ".5", "Table1[Col]",
    ];

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        FormulaParseContext context = input.IsEmpty ? FormulaParseContext.CellFormula : (FormulaParseContext)(input[0] % 3);
        string text = TextInput.Decode(input.IsEmpty ? input : input[1..]);
        if (FormulaParser.TryParse(text, context, s_options, scope.Budget, out FormulaExpression? root, out int position, out _))
        {
            // The node count and the set of node kinds are the feedback: a new kind of node is a new behaviour.
            int nodes = 0;
            int kinds = 0;
            var pending = new Stack<FormulaExpression>();
            pending.Push(root);
            while (pending.Count > 0)
            {
                FormulaExpression node = pending.Pop();
                nodes++;
                kinds |= 1 << (int)node.Kind;
                foreach (FormulaExpression child in node.Children)
                {
                    pending.Push(child);
                }
            }

            string outcome = string.Concat(TextInput.Ok, "-", kinds.ToString("x4", CultureInfo.InvariantCulture));
            return new FuzzRunResult(nodes, outcome, root.ToString());
        }

        return new FuzzRunResult(0, TextInput.SyntaxErrorAt(position));
    }
}
