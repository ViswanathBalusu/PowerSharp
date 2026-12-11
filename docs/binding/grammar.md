# Binding expression language

This document lists the complete language of template binding (FR-ENH-040, FR-ENH-042, FR-ENH-043, FR-ENH-047 in [spec 40](../spec/40-enhancements.md)). It is implemented by `PowerSharp.Binding.Expressions` (`BindingLexer`, `BindingParser`, `BindingNode`).

The language is deliberately tiny. A template can read data and format it; it cannot compute, call, assign or reach outside the data it was given. There are **no operators, no function calls and no assignments**. Anything inside `{{ … }}` that is not in the grammar below is a syntax error that reports its offset and the token the grammar expected.

## Informal summary

| Construct | Example | Meaning |
|---|---|---|
| Value | `{{customer.name}}` | Insert the value at a path |
| Filters | `{{price \| number("0.00") \| upper}}` | Format the value; filters chain left to right |
| Each block | `{{#each items}} … {{/each}}` | Repeat the enclosed content for every item of an array |
| If block | `{{#if paid}} … {{else}} … {{/if}}` | Keep one of two alternatives (`else` is optional) |
| Loop variables | `{{@index}}`, `{{@first}}`, `{{@last}}` | Position inside `#each` |
| Parent scope | `{{../title}}` | Resolve against the scope one level up |
| Escape | `\{{` | A literal `{{` in text |

## Grammar (EBNF)

The notation is ISO 14977 style: `,` concatenation, `|` alternation, `{ }` zero or more, `[ ]` optional, `( )` grouping, `" "` and `' '` terminal strings, `? ? ` a described character class. The grammar has two modes. **Text mode** is outside tags and ends at the first unescaped `{{`. **Tag mode** is inside `{{ … }}`.

```ebnf
(* ---- text mode ---- *)
template      = { text | escape | tag } ;
escape        = "\{{" ;                       (* yields the two characters "{{" *)
text          = text-char , { text-char } ;
text-char     = ? any UTF-16 code unit ? - "{{" ;
                (* "\" is an ordinary character except immediately before "{{";
                   a single "{", "}" or "}}" in text is ordinary text *)

(* ---- tags ---- *)
tag           = "{{" , ws , tag-body , ws , "}}" ;
tag-body      = block-open | block-close | else | value ;

block-open    = "#" , ws , block-keyword , ws , path ;
block-close   = "/" , ws , block-keyword ;
block-keyword = "each" | "if" ;
else          = "else" ;
value         = path , { ws , "|" , ws , filter } ;

(* ---- paths ---- *)
path          = { "../" , ws } , ( loop-variable | member-path ) ;
loop-variable = "@index" | "@first" | "@last" ;
member-path   = ( identifier | bracket ) , { ws , ( "." , ws , identifier | bracket ) } ;
bracket       = "[" , ws , ( index | string ) , ws , "]" ;
index         = digit , { digit } ;           (* 0 to 2147483647 *)

(* ---- filters ---- *)
filter        = identifier , [ ws , "(" , ws , argument , { ws , "," , ws , argument } , ws , ")" ] ;
argument      = string | number ;

(* ---- literals and lexical rules ---- *)
string        = '"' , { string-char } , '"' | "'" , { string-char } , "'" ;
string-char   = ? any character except the closing quote and "\" ?
              | "\\" | '\"' | "\'" ;          (* the only escapes inside strings *)
number        = [ "-" ] , digit , { digit } , [ "." , digit , { digit } ] ;
                (* a decimal; no exponent, no leading "+" *)
identifier    = id-start , { id-part } ;
id-start      = "_" | ? Unicode letter ? ;
id-part       = "_" | ? Unicode letter or decimal digit ? ;
digit         = "0" | "1" | "2" | "3" | "4" | "5" | "6" | "7" | "8" | "9" ;
ws            = { ? white space (char.IsWhiteSpace) ? } ;
```

Notes:

- **Whitespace** is allowed between any two tokens inside braces, including inside a path (`{{ a . b [ 0 ] }}`). It is never allowed inside `../`, `@index`, `{{` or `}}`, and never allowed inside a token such as an identifier.
- **Case.** Keywords (`each`, `if`, `else`) and loop variable names are lower case and case sensitive.
- **Keywords are reserved only where they are keywords.** `each`, `if` and `else` are keywords right after `#`, right after `/`, and (for `else`) as the first token of a tag. Everywhere else they are ordinary names (`{{a.else}}`, `{{each.if}}`). A data key named `else` at the start of a path is written `{{["else"]}}`.
- **Filter names** are any identifier. The parser does not know which filters exist; an unknown filter is reported when filters run, with the position of the filter (T40.06.03).
- **`#each` and `#if` take a bare path.** They accept no filters and no arguments. `{{#if a | upper}}` is a syntax error.
- **`else` belongs to `#if` only.** `#each` has no `else`. At most one `else` per `#if`.
- **Blocks nest** to a depth of 16 by default (FR-ENH-400). A deeper template fails with a resource-limit error naming `MaxBindingNestingDepth`; the generation limit code of the binder (`PSA4002`) is applied by the binder, not by the parser.
- **Positions** are zero-based UTF-16 code unit offsets into the parsed string.

## Escaping

`\{{` produces the literal text `{{`; the tag it would have opened is not parsed. A backslash is an ordinary character in every other position, so Windows paths and similar text need no escaping. Consequently a literal backslash cannot be placed directly in front of a tag: `a\{{x}}` is the text `a{{x}}`, and `a\\{{x}}` is the text `a\{{x}}`.

A lone `}}` or `}` in text is literal and needs no escape.

## Blocks across paragraphs

The parser returns a **flat list of nodes** in source order: `Text`, `Value`, `Each` (open), `If` (open), `Else` and `Close`. Block structure is not nested in the list because a block can span paragraphs and tokens are scanned one paragraph at a time (S40.07):

- `BindingParser.Parse(text)` checks that blocks are balanced, that `else` appears once and directly inside `#if`, and that nesting stays within the limit.
- `BindingParser.ParseFragment(text)` checks tag syntax only and accepts open, `else` and close tags that are matched by another fragment.

The nodes of a parse tile the input exactly: every character belongs to exactly one node, and `Offset`/`Length` map a node back to its source.

## Errors

Every syntax error is a `BindingSyntaxException` with:

| Property | Meaning |
|---|---|
| `Offset` | Zero-based offset where the problem was detected (the length of the text for an unexpected end) |
| `Expected` | What the grammar expects there, for example `'}}'` or `a filter name` |
| `Found` | What is there instead, for example `character '+'`, `identifier 'foo'`, `end of input` |
| `RelatedOffset` | The construct the error relates to: the open tag of an unclosed or mismatched block, or the start of an unterminated string |

Examples:

| Template | Error |
|---|---|
| `{{a + b}}` | offset 4: expected `'.', '[', '\|' or '}}'` but found `character '+'` |
| `{{ System.IO.File.Delete("x") }}` | offset 24: expected `'.', '[', '\|' or '}}'` but found `'('` |
| `{{#foo a}}` | offset 3: expected `'each' or 'if'` but found `identifier 'foo'` |
| `{{#each a}}x` | offset 12: expected `'{{/each}}'` but found `end of input`, related offset 0 |
| `{{/if}}` | offset 0: expected `an open '{{#if}}' block` but found `'{{/if}}'` |

## What the language cannot do

Code-like text is a syntax error, not an expression, because the grammar has no place for it: comparison and arithmetic operators, boolean operators, function or method calls (`a(1)`, `System.IO.File.Delete("x")`), assignment, literals other than strings and decimal numbers as filter arguments (`true`, `null`, exponents), nested expressions or parentheses, partials, comments, raw or unescaped output, `this`, `with`, `unless`, and filters on `#if` or `#each`. Data is never parsed as a template; a value that contains `{{…}}` is inserted literally.
