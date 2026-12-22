// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;

namespace PowerSharp.Tests.Agent.Builder;

/// <summary>The outlines that the builder tests and the review pictures use: short, long, and with tables.</summary>
internal static class OutlineCorpus
{
    private const string Short = """
        { "title": "Harbour cafe", "slides": [
          { "title": "A second cafe at the harbour", "subtitle": "Proposal to the owners, spring 2027", "notes": "Thank the owners for their time." },
          { "title": "Why the harbour", "bullets": [
              { "text": "**4,200 people** walk past each day" },
              { "text": "No other cafe opens before 8 am", "items": [ { "text": "Ferry passengers arrive from 6:30" }, { "text": "The fish market starts at 5" } ] },
              { "text": "The rent is *fixed* for five years" } ] },
          { "title": "Two ways to start", "left": { "heading": "Kiosk", "bullets": [ { "text": "Opens in 6 weeks" }, { "text": "Costs 38,000" }, { "text": "Takeaway only" } ] },
            "right": { "heading": "Full cafe", "bullets": [ { "text": "Opens in 5 months" }, { "text": "Costs 160,000" }, { "text": "40 seats inside" } ] } },
          { "title": "What we ask for", "body": "Approve the **kiosk** now and decide on the cafe in autumn.\n\n1. Sign the lease by 15 March\n2. Order the kiosk\n3. Hire two people\n\nThe [lease draft](https://example.com/lease) has all terms." },
          { "kind": "closing", "title": "Thank you" } ] }
        """;

    private const string Tables = """
        { "title": "Fleet report", "slides": [
          { "title": "Fleet report", "subtitle": "Third quarter" },
          { "title": "Cost by vehicle type", "table": { "headerRow": true, "rows": [ ["Type", "Vehicles", "Cost per km", "Change"], ["Van", "42", "0.31", "-4%"], ["Truck", "18", "0.78", "+2%"], ["Cargo bike", "25", "0.06", "-11%"] ] } },
          { "title": "Repairs", "table": { "headerRow": true, "rows": [ ["Date", "Vehicle", "Work done", "Cost"], @ROWS@ ] } },
          { "title": "Fuel by month", "chart": { "type": "clusteredColumn", "title": "Litres", "categories": ["July", "August", "September"], "series": [ { "name": "Vans", "values": [5200, 4900, 4700] }, { "name": "Trucks", "values": [8100, 8300, 7900] } ] } } ] }
        """;

    private const string Long = """
        { "title": "Moving to the new warehouse", "slides": [ { "title": "Moving to the new warehouse", "subtitle": "Plan for all teams" } ], "sections": [
          { "name": "Background", "slides": [
            { "kind": "section", "title": "Background", "subtitle": "What changes and why" },
            { "title": "What each team has to do", "bullets": [ @BULLETS@ ] } ] },
          { "name": "Details", "slides": [
            { "title": "How the move works", "body": "@BODY@" },
            { "title": "Before and after", "left": { "heading": "Today", "bullets": [ @LEFT@ ] }, "right": { "heading": "From June", "bullets": [ @RIGHT@ ] } } ] } ] }
        """;

    internal static string Get(string name)
    {
        return name switch
        {
            "short" => Short,
            "table" => Tables.Replace("@ROWS@", Rows(), StringComparison.Ordinal),
            _ => Long.Replace("@BULLETS@", Bullets(), StringComparison.Ordinal).Replace("@BODY@", Body(), StringComparison.Ordinal)
                .Replace("@LEFT@", Items("Orders are picked from paper lists", "Two forklifts share one narrow aisle", "Returns wait up to nine days"), StringComparison.Ordinal)
                .Replace("@RIGHT@", Items("Orders are picked with scanners", "Six forklifts work in separate lanes", "Returns are handled on the same day"), StringComparison.Ordinal),
        };
    }

    private static string Rows()
    {
        string[] work = ["New brake pads and discs", "Oil change", "Replaced the windscreen", "Tyres, four pieces", "Battery check and replacement of the alternator"];
        return string.Join(", ", Enumerable.Range(1, 26).Select(i => $"[\"2026-0{7 + (i % 3)}-{10 + (i % 18)}\", \"V-{100 + i}\", \"{work[i % work.Length]}\", \"{80 + (i * 37 % 400)}\"]"));
    }

    private static string Bullets()
    {
        string[] teams = ["Purchasing", "Receiving", "Storage", "Picking", "Packing", "Shipping", "Returns", "Office"];
        return string.Join(", ", teams.Select(static team =>
            $"{{ \"text\": \"**{team}** names one contact person by the end of April\", \"items\": [ {{ \"text\": \"Lists all equipment that has to move, with its size and weight\" }}, {{ \"text\": \"Tells the project office which days are too busy for a move\" }} ] }}"));
    }

    private static string Body()
    {
        const string Paragraph = "The move takes place on three weekends in May. Every team packs its own shelves on Friday afternoon, and the transport company drives the pallets to the new building on Saturday. On Sunday the shelves are filled in the order that the scanner shows, so that nobody has to search on Monday morning.";
        return string.Join("\\n\\n", Enumerable.Repeat(Paragraph, 5));
    }

    private static string Items(params string[] texts)
    {
        return string.Join(", ", texts.Select(static text => $"{{ \"text\": \"{text}\" }}"));
    }
}
