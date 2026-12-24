# A deck from an outline

Write the outline first: one message for each slide, as its title. Then send it with `build_from_outline`, which chooses layouts and fits the texts.

```json
{
  "outline": {
    "title": "Plan for spring",
    "slides": [
      { "kind": "title", "title": "Plan for spring", "subtitle": "Team meeting" },
      { "kind": "bullets", "title": "Two goals for the season", "bullets": [ { "text": "Open the second shop" }, { "text": "Train four people", "items": [ { "text": "Two of them in March" } ] } ], "notes": "Start with the shop." },
      { "kind": "table", "title": "What it costs", "table": { "headerRow": true, "rows": [ [ "Item", "Euro" ], [ "Shop", "40,000" ], [ "Training", "6,000" ] ] } }
    ]
  }
}
```

The answer has a report: which layout each slide got, and what did not fit. Look at the slides that it names, then add what an outline cannot say:

```json
{ "ops": [ { "op": "addShape", "parent": "slide#1", "kind": "autoShape", "preset": "roundRect", "bounds": { "x": "1in", "y": "6in", "width": "3in", "height": "0.6in" }, "text": "Draft" } ], "lint": true }
```

- Use at most five bullets on a slide. Put more into the notes or on a slide of its own.
- Give a chart its numbers (`"kind": "chart"`) and never a picture of a chart.
