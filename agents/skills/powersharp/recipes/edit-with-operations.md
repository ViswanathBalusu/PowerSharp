# Changing a deck with operations

Read the deck, send one batch for one wish, and look at the result.

```json
{ "ops": [ { "op": "setText", "target": "slide#1/shape#1", "text": "Plan for summer" }, { "op": "replaceText", "find": "spring", "replace": "summer" } ] }
```

A new slide and what goes on it fit into one batch, because `as` gives the slide a name:

```json
{
  "ops": [
    { "op": "addSlide", "layout": { "type": "titleOnly" }, "placeholders": { "title": "Sales by region" }, "as": "sales" },
    { "op": "addTable", "parent": "$sales", "bounds": { "x": "1in", "y": "1.8in", "width": "8in" }, "headers": [ "Region", "Sales" ], "data": [ [ "North", "120" ], [ "South", "95" ] ] },
    { "op": "setNotes", "slide": "$sales", "text": "The numbers are from March." }
  ],
  "lint": true
}
```

Try something that takes content away first. Nothing changes here, and the answer says what would:

```json
{ "ops": [ { "op": "deleteSlide", "slides": [ "slide#2" ] } ], "dryRun": true }
```

- In a real batch, write the refs of the view, such as `slide:257/shape:4`, and its version as `ifMatchVersion`. The short forms with `#` are right only until somebody moves a slide.
- `expectText` on `setText` refuses the change when the shape no longer has the text that you read.
