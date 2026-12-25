// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Spreadsheet.Import;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Spreadsheets;

/// <summary>Tests of references to tables (T31.22.06, FR-IMP-425, SR-IMP-113).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class StructuredReferenceTests
{
    [TestMethod]
    [Requirement("FR-IMP-425")]
    [DataRow("Table1", "Data!B3:D5")]
    [DataRow("table1[]", "Data!B3:D5")]
    [DataRow("Table1[#Data]", "Data!B3:D5")]
    [DataRow("Table1[#All]", "Data!B2:D6")]
    [DataRow("Table1[#Headers]", "Data!B2:D2")]
    [DataRow("Table1[#Totals]", "Data!B6:D6")]
    [DataRow("Table1[Amount]", "Data!C3:C5")]
    [DataRow("Table1[[Amount]:[Note]]", "Data!C3:D5")]
    [DataRow("Table1[[#All],[Amount]]", "Data!C2:C6")]
    [DataRow("Table1[[#Headers],[#Data],[Region]]", "Data!B2:B5")]
    [DataRow("=Table1[[#Headers],[Region]:[Amount]]", "Data!B2:C2")]
    public void GetRange_ResolvesEachSpecifier(string reference, string expected)
    {
        using Workbook workbook = Open();

        Assert.AreEqual(expected, workbook.GetRange(reference).ToString());
    }

    [TestMethod]
    [Requirement("FR-IMP-425")]
    [DataRow("Table1[Unknown]")]
    [DataRow("Table2[#All]")]
    [DataRow("Table1[#Nothing]")]
    [DataRow("Table1[#This Row]")]
    public void GetRange_WhatTheTableDoesNotHave_Throws(string reference)
    {
        using Workbook workbook = Open();

        Assert.ThrowsExactly<ArgumentException>(() => workbook.GetRange(reference));
    }

    private static Workbook Open()
    {
        return SheetPackages.Open(TablePackages.WithTable());
    }
}
