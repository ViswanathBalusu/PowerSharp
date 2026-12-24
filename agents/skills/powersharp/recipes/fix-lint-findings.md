# Correcting what the linter finds

Call `lint_presentation`, or send a batch with `"lint": true`. Work on errors first, then on warnings.

1. Send the `suggestedOps` of a finding as they are, when it has some.
2. For the others, read the remediation of the code in [the list](../references/lint-codes.md).
3. Lint again. A correction can cause a new finding, for example when a larger font no longer fits.

A picture or a shape without a description needs one that says what it means here, not what it looks like. A shape that only decorates is marked as such:

```json
{
  "ops": [
    { "op": "addShape", "parent": "slide#1", "kind": "autoShape", "preset": "ellipse", "bounds": { "x": "8in", "y": "0.4in", "width": "1in", "height": "1in" }, "as": "dot" },
    { "op": "setDecorative", "target": "$dot", "decorative": true },
    { "op": "addShape", "parent": "slide#1", "kind": "autoShape", "preset": "upArrow", "bounds": { "x": "6in", "y": "0.4in", "width": "1in", "height": "1in" }, "as": "arrow" },
    { "op": "setAltText", "target": "$arrow", "altText": "Sales are rising." }
  ],
  "lint": true
}
```

Text that does not fit is made shorter first. Only when every word is needed is it made smaller, and never below 12 points:

```json
{ "ops": [ { "op": "fitText", "target": "slide#1/shape#1", "mode": "shrinkFont", "minSize": "12pt" } ] }
```

`fitText` measures the text, so the program needs the package PowerSharp.Rendering. Without it, the answer is the error PSA1208: make the text shorter then.

Do not switch off a rule to get rid of a finding. Tell the person what is left and why.
