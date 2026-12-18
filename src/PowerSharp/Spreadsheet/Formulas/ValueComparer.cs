// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Spreadsheet.Formulas;

/// <summary>
/// The comparison of spec 16 section 6.11.4 (FR-CHM-303) for the operators <c>=</c>, <c>&lt;&gt;</c>, <c>&lt;</c>, <c>&lt;=</c>, <c>&gt;</c> and
/// <c>&gt;=</c>: an empty value takes the type of the other value (0, empty text or FALSE), values of different types order as numbers, then text,
/// then Booleans, numbers that round to the same 15-significant-digit decimal are equal, text compares by the invariant upper-casing of each UTF-16
/// code unit and then ordinally, and FALSE orders before TRUE.
/// </summary>
/// <remarks>
/// Errors propagate before a comparison (the left operand's error wins), which the evaluator does; so that the order stays total for callers that
/// sort, <see cref="Compare(CellValue, CellValue)"/> places errors after Booleans, ordered by <see cref="CellError"/>. Ordering text by code units
/// is a documented deviation from Excel's locale collation for <c>&lt;</c> and <c>&gt;</c>; <c>=</c> and <c>&lt;&gt;</c> agree with Excel when two
/// texts differ only in letter case.
/// </remarks>
internal static class ValueComparer
{
    /// <summary>Compares two values by spec 16 section 6.11.4.</summary>
    /// <param name="left">The left value.</param>
    /// <param name="right">The right value.</param>
    /// <returns>A negative number, zero or a positive number as <paramref name="left"/> orders before, with or after <paramref name="right"/>.</returns>
    internal static int Compare(CellValue left, CellValue right)
    {
        if (left.IsEmpty && right.IsEmpty)
        {
            return 0;
        }

        // An empty operand takes the type of the other operand.
        if (left.IsEmpty)
        {
            left = EmptyAs(right.Kind);
        }
        else if (right.IsEmpty)
        {
            right = EmptyAs(left.Kind);
        }

        int leftRank = Rank(left.Kind);
        int rightRank = Rank(right.Kind);
        if (leftRank != rightRank)
        {
            return leftRank < rightRank ? -1 : 1;
        }

        return left.Kind switch
        {
            CellValueKind.Number => CompareNumbers(left.Number, right.Number),
            CellValueKind.Text => CompareText(left.Text!, right.Text!),
            CellValueKind.Boolean => left.Boolean == right.Boolean ? 0 : (left.Boolean ? 1 : -1),
            _ => ((int)left.Error).CompareTo((int)right.Error),
        };
    }

    /// <summary>Tells whether two values are equal by spec 16 section 6.11.4.</summary>
    /// <param name="left">The left value.</param>
    /// <param name="right">The right value.</param>
    /// <returns><see langword="true"/> when <see cref="Compare(CellValue, CellValue)"/> gives zero.</returns>
    internal static bool AreEqual(CellValue left, CellValue right)
    {
        return Compare(left, right) == 0;
    }

    /// <summary>
    /// Compares two numbers: equal when both round to the same 15-significant-digit decimal (observed Excel behaviour, spec 16 section 6.11.4
    /// rule 4), otherwise by numeric value.
    /// </summary>
    /// <param name="left">The left number, finite.</param>
    /// <param name="right">The right number, finite.</param>
    /// <returns>A negative number, zero or a positive number.</returns>
    internal static int CompareNumbers(double left, double right)
    {
        if (left == right || !double.IsFinite(left) || !double.IsFinite(right))
        {
            return left.CompareTo(right);
        }

        if (DecimalDigits.FromDouble(left) == DecimalDigits.FromDouble(right))
        {
            return 0;
        }

        return left < right ? -1 : 1;
    }

    /// <summary>Compares two texts case-insensitively: each UTF-16 code unit is upper-cased by the invariant mapping, then the code units compare ordinally.</summary>
    /// <param name="left">The left text.</param>
    /// <param name="right">The right text.</param>
    /// <returns>A negative number, zero or a positive number.</returns>
    internal static int CompareText(string left, string right)
    {
        int length = left.Length < right.Length ? left.Length : right.Length;
        for (int i = 0; i < length; i++)
        {
            char a = char.ToUpperInvariant(left[i]);
            char b = char.ToUpperInvariant(right[i]);
            if (a != b)
            {
                return a < b ? -1 : 1;
            }
        }

        return left.Length.CompareTo(right.Length);
    }

    private static int Rank(CellValueKind kind)
    {
        return kind switch
        {
            CellValueKind.Number => 0,
            CellValueKind.Text => 1,
            CellValueKind.Boolean => 2,
            _ => 3,
        };
    }

    private static CellValue EmptyAs(CellValueKind kind)
    {
        return kind switch
        {
            CellValueKind.Text => CellValue.FromText(string.Empty),
            CellValueKind.Boolean => CellValue.FromBoolean(false),
            _ => CellValue.FromNumber(0d),
        };
    }
}
