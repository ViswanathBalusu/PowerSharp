// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Primitives.Tests;

[TestClass]
public sealed class W3cDateTimeTextTests
{
    [TestMethod]
    [DataRow("2024-03-05T14:30:15.250+02:00")]
    [DataRow("2024-03-05T14:30:15Z")]
    [DataRow("2024-03")]
    [DataRow("2024")]
    public void ToString_IsTheW3cdtfTextUnderAnyCulture(string text)
    {
        W3cDateTime parsed = OoxmlValues.ParseW3cDateTime(text).Value;

        // A modified clone of the invariant culture exists even in invariant-globalization mode.
        var odd = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        odd.DateTimeFormat.ShortDatePattern = "dd.MM.yyyy";
        odd.DateTimeFormat.LongTimePattern = "HH.mm.ss";
        odd.NumberFormat.NegativeSign = "~";
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            Assert.AreEqual(text, parsed.ToString());
            CultureInfo.CurrentCulture = odd;
            Assert.AreEqual(text, parsed.ToString());
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }
}
