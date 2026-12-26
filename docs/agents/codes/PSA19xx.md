# Math operation error codes PSA1901 to PSA1907

The error catalog of the math operations (spec 19 section 12.3, FR-MTH-406). Every code is in the embedded catalog (`codes.json`, generated from `eng/diagnostics/registry.json` and listed in [the code reference](../../reference/codes.md)), with the remediation text below; the operation sets `hint` from the facts of the request.

A formula that `convertLatexText` cannot read is no error: the text stays, and the data of the result lists it.

This page is written by hand next to `src/PowerSharp/Agent/Errors/MathOperationErrors.cs`; the test `MathOperationErrorTests` checks it.

## PSA1901

- Name: `LaTeXSyntaxError`
- Meaning: The LaTeX has a syntax error, or the UnicodeMath has one.
- Severity: error
- Raised by: `insertMath`, `setMath`
- Example: `insertMath` with `latex` `\frac{a}{b`: the closing brace is missing.

Remediation: Correct the formula at the offset of the message: expected says what belongs there and found what stands there. In JSON every backslash of LaTeX is written twice.

## PSA1902

- Name: `UnsupportedLaTeXCommandOrMacroDefinition`
- Meaning: The LaTeX uses a command that is not supported, or defines a macro.
- Severity: error
- Raised by: `insertMath`, `setMath`
- Example: `insertMath` with `latex` `\farc{a}{b}`; `expected` has `\frac`.

Remediation: Use one of the similar commands in expected. Macro definitions such as \newcommand are not read: write their expansion, and put plain words in \text{...}.

## PSA1903

- Name: `InvalidMathML`
- Meaning: The MathML is not well-formed XML or not a `math` element.
- Severity: error
- Raised by: `insertMath`, `setMath`
- Example: `insertMath` with `mathml` `<math><mfrac></math>`.

Remediation: Correct the MathML at the position in the message, or give the formula as latex. The root is a math element with presentation markup; content markup is not read.

## PSA1904

- Name: `OMMLDoesNotValidate`
- Meaning: The Office Math XML breaks its schema (ECMA-376-1 section 22.1).
- Severity: error
- Raised by: `insertMath`, `setMath`
- Example: `insertMath` with `omml` whose `m:f` has `m:den` before `m:num`.

Remediation: Correct the first schema error, which the message names with its line and column; expected lists the elements allowed there. Or give the formula as latex, which needs no XML.

## PSA1905

- Name: `TargetIsNotMathItem`
- Meaning: The target is not an equation, and not the ref of a scope where the operation takes one.
- Severity: error
- Raised by: `setMath`, `deleteMath`, `setMathFormat`, `convertMathToText`
- Example: `deleteMath` of `slide:256/shape:2/text/para:0`; `expected` has the `math:` refs of the paragraph.

Remediation: Use one of the math: refs in expected; they are the equations of the target paragraph or text. When there is none, read the deck for math entries or add one with insertMath.

## PSA1906

- Name: `EquationExceedsMathMaxNestingDepthOrMath`
- Meaning: The equation is nested too deep, has too many nodes or is too long.
- Severity: error
- Raised by: `insertMath`, `setMath`
- Example: `insertMath` with 65 fractions, each in the numerator of the one before.

Remediation: Split the equation into several: the hint names the limits on nesting, on the number of nodes and on the length of the LaTeX.

## PSA1907

- Name: `TargetCannotContainMath`
- Meaning: The text of the target is in a part in which presentations hold no equations.
- Severity: error
- Raised by: `insertMath`
- Example: `insertMath` into the text of a SmartArt node.

Remediation: Insert the equation into the text of a shape, a text box, a table cell or the notes. Text of charts and SmartArt graphics takes the formula only as plain characters.
