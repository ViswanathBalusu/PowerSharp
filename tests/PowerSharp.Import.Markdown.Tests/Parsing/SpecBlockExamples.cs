// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Import.Markdown.Tests.Parsing;

/// <summary>One example of the CommonMark 0.31.2 specification and the block tree that the first parsing phase must build for it.</summary>
/// <param name="Number">The number of the example in the specification.</param>
/// <param name="Section">The section of the specification the example belongs to.</param>
/// <param name="Markdown">The Markdown source of the example.</param>
/// <param name="ExpectedTree">The expected tree in the format of <see cref="BlockTreeFormatter"/>.</param>
internal sealed record SpecBlockExample(int Number, string Section, string Markdown, string ExpectedTree);

/// <summary>
/// The block-level examples of CommonMark 0.31.2: tabs, precedence, and every section of chapters 4 and 5 (leaf
/// and container blocks). The expected trees state what the block phase builds; the HTML that the specification
/// gives for each example was compared with a block-level rendering of the tree when the table was written, so the
/// trees are equivalent to the normative output. The full conformance runner of T40.10.05 (HTML output of all 652
/// examples) replaces this table; delete it together with <c>SpecBlockExamplesTests</c> then.
/// </summary>
internal static class SpecBlockExamples
{
    public static IReadOnlyList<SpecBlockExample> All { get; } =
    [
        // Tabs
        new(1, "Tabs", "\tfoo\tbaz\t\tbim\n",
            """
            document
              indented_code "foo\tbaz\t\tbim\n"
            """),
        new(2, "Tabs", "  \tfoo\tbaz\t\tbim\n",
            """
            document
              indented_code "foo\tbaz\t\tbim\n"
            """),
        new(3, "Tabs", "    a\ta\n    \u1F50\ta\n",
            """
            document
              indented_code "a\ta\nὐ\ta\n"
            """),
        new(4, "Tabs", "  - foo\n\n\tbar\n",
            """
            document
              bullet_list - loose
                item
                  paragraph "foo"
                  paragraph "bar"
            """),
        new(5, "Tabs", "- foo\n\n\t\tbar\n",
            """
            document
              bullet_list - loose
                item
                  paragraph "foo"
                  indented_code "  bar\n"
            """),
        new(6, "Tabs", ">\t\tfoo\n",
            """
            document
              block_quote
                indented_code "  foo\n"
            """),
        new(7, "Tabs", "-\t\tfoo\n",
            """
            document
              bullet_list - tight
                item
                  indented_code "  foo\n"
            """),
        new(8, "Tabs", "    foo\n\tbar\n",
            """
            document
              indented_code "foo\nbar\n"
            """),
        new(9, "Tabs", " - foo\n   - bar\n\t - baz\n",
            """
            document
              bullet_list - tight
                item
                  paragraph "foo"
                  bullet_list - tight
                    item
                      paragraph "bar"
                      bullet_list - tight
                        item
                          paragraph "baz"
            """),
        new(10, "Tabs", "#\tFoo\n",
            """
            document
              atx_heading 1 "Foo"
            """),
        new(11, "Tabs", "*\t*\t*\t\n",
            """
            document
              thematic_break
            """),

        // Precedence
        new(42, "Precedence", "- `one\n- two`\n",
            """
            document
              bullet_list - tight
                item
                  paragraph "`one"
                item
                  paragraph "two`"
            """),

        // Thematic breaks
        new(43, "Thematic breaks", "***\n---\n___\n",
            """
            document
              thematic_break
              thematic_break
              thematic_break
            """),
        new(44, "Thematic breaks", "+++\n",
            """
            document
              paragraph "+++"
            """),
        new(45, "Thematic breaks", "===\n",
            """
            document
              paragraph "==="
            """),
        new(46, "Thematic breaks", "--\n**\n__\n",
            """
            document
              paragraph "--\n**\n__"
            """),
        new(47, "Thematic breaks", " ***\n  ***\n   ***\n",
            """
            document
              thematic_break
              thematic_break
              thematic_break
            """),
        new(48, "Thematic breaks", "    ***\n",
            """
            document
              indented_code "***\n"
            """),
        new(49, "Thematic breaks", "Foo\n    ***\n",
            """
            document
              paragraph "Foo\n***"
            """),
        new(50, "Thematic breaks", "_____________________________________\n",
            """
            document
              thematic_break
            """),
        new(51, "Thematic breaks", " - - -\n",
            """
            document
              thematic_break
            """),
        new(52, "Thematic breaks", " **  * ** * ** * **\n",
            """
            document
              thematic_break
            """),
        new(53, "Thematic breaks", "-     -      -      -\n",
            """
            document
              thematic_break
            """),
        new(54, "Thematic breaks", "- - - -    \n",
            """
            document
              thematic_break
            """),
        new(55, "Thematic breaks", "_ _ _ _ a\n\na------\n\n---a---\n",
            """
            document
              paragraph "_ _ _ _ a"
              paragraph "a------"
              paragraph "---a---"
            """),
        new(56, "Thematic breaks", " *-*\n",
            """
            document
              paragraph "*-*"
            """),
        new(57, "Thematic breaks", "- foo\n***\n- bar\n",
            """
            document
              bullet_list - tight
                item
                  paragraph "foo"
              thematic_break
              bullet_list - tight
                item
                  paragraph "bar"
            """),
        new(58, "Thematic breaks", "Foo\n***\nbar\n",
            """
            document
              paragraph "Foo"
              thematic_break
              paragraph "bar"
            """),
        new(59, "Thematic breaks", "Foo\n---\nbar\n",
            """
            document
              setext_heading 2 "Foo"
              paragraph "bar"
            """),
        new(60, "Thematic breaks", "* Foo\n* * *\n* Bar\n",
            """
            document
              bullet_list * tight
                item
                  paragraph "Foo"
              thematic_break
              bullet_list * tight
                item
                  paragraph "Bar"
            """),
        new(61, "Thematic breaks", "- Foo\n- * * *\n",
            """
            document
              bullet_list - tight
                item
                  paragraph "Foo"
                item
                  thematic_break
            """),

        // ATX headings
        new(62, "ATX headings", "# foo\n## foo\n### foo\n#### foo\n##### foo\n###### foo\n",
            """
            document
              atx_heading 1 "foo"
              atx_heading 2 "foo"
              atx_heading 3 "foo"
              atx_heading 4 "foo"
              atx_heading 5 "foo"
              atx_heading 6 "foo"
            """),
        new(63, "ATX headings", "####### foo\n",
            """
            document
              paragraph "####### foo"
            """),
        new(64, "ATX headings", "#5 bolt\n\n#hashtag\n",
            """
            document
              paragraph "#5 bolt"
              paragraph "#hashtag"
            """),
        new(65, "ATX headings", "\\## foo\n",
            """
            document
              paragraph "\\## foo"
            """),
        new(66, "ATX headings", "# foo *bar* \\*baz\\*\n",
            """
            document
              atx_heading 1 "foo *bar* \\*baz\\*"
            """),
        new(67, "ATX headings", "#                  foo                     \n",
            """
            document
              atx_heading 1 "foo"
            """),
        new(68, "ATX headings", " ### foo\n  ## foo\n   # foo\n",
            """
            document
              atx_heading 3 "foo"
              atx_heading 2 "foo"
              atx_heading 1 "foo"
            """),
        new(69, "ATX headings", "    # foo\n",
            """
            document
              indented_code "# foo\n"
            """),
        new(70, "ATX headings", "foo\n    # bar\n",
            """
            document
              paragraph "foo\n# bar"
            """),
        new(71, "ATX headings", "## foo ##\n  ###   bar    ###\n",
            """
            document
              atx_heading 2 "foo"
              atx_heading 3 "bar"
            """),
        new(72, "ATX headings", "# foo ##################################\n##### foo ##\n",
            """
            document
              atx_heading 1 "foo"
              atx_heading 5 "foo"
            """),
        new(73, "ATX headings", "### foo ###     \n",
            """
            document
              atx_heading 3 "foo"
            """),
        new(74, "ATX headings", "### foo ### b\n",
            """
            document
              atx_heading 3 "foo ### b"
            """),
        new(75, "ATX headings", "# foo#\n",
            """
            document
              atx_heading 1 "foo#"
            """),
        new(76, "ATX headings", "### foo \\###\n## foo #\\##\n# foo \\#\n",
            """
            document
              atx_heading 3 "foo \\###"
              atx_heading 2 "foo #\\##"
              atx_heading 1 "foo \\#"
            """),
        new(77, "ATX headings", "****\n## foo\n****\n",
            """
            document
              thematic_break
              atx_heading 2 "foo"
              thematic_break
            """),
        new(78, "ATX headings", "Foo bar\n# baz\nBar foo\n",
            """
            document
              paragraph "Foo bar"
              atx_heading 1 "baz"
              paragraph "Bar foo"
            """),
        new(79, "ATX headings", "## \n#\n### ###\n",
            """
            document
              atx_heading 2 ""
              atx_heading 1 ""
              atx_heading 3 ""
            """),

        // Setext headings
        new(80, "Setext headings", "Foo *bar*\n=========\n\nFoo *bar*\n---------\n",
            """
            document
              setext_heading 1 "Foo *bar*"
              setext_heading 2 "Foo *bar*"
            """),
        new(81, "Setext headings", "Foo *bar\nbaz*\n====\n",
            """
            document
              setext_heading 1 "Foo *bar\nbaz*"
            """),
        new(82, "Setext headings", "  Foo *bar\nbaz*\t\n====\n",
            """
            document
              setext_heading 1 "Foo *bar\nbaz*"
            """),
        new(83, "Setext headings", "Foo\n-------------------------\n\nFoo\n=\n",
            """
            document
              setext_heading 2 "Foo"
              setext_heading 1 "Foo"
            """),
        new(84, "Setext headings", "   Foo\n---\n\n  Foo\n-----\n\n  Foo\n  ===\n",
            """
            document
              setext_heading 2 "Foo"
              setext_heading 2 "Foo"
              setext_heading 1 "Foo"
            """),
        new(85, "Setext headings", "    Foo\n    ---\n\n    Foo\n---\n",
            """
            document
              indented_code "Foo\n---\n\nFoo\n"
              thematic_break
            """),
        new(86, "Setext headings", "Foo\n   ----      \n",
            """
            document
              setext_heading 2 "Foo"
            """),
        new(87, "Setext headings", "Foo\n    ---\n",
            """
            document
              paragraph "Foo\n---"
            """),
        new(88, "Setext headings", "Foo\n= =\n\nFoo\n--- -\n",
            """
            document
              paragraph "Foo\n= ="
              paragraph "Foo"
              thematic_break
            """),
        new(89, "Setext headings", "Foo  \n-----\n",
            """
            document
              setext_heading 2 "Foo"
            """),
        new(90, "Setext headings", "Foo\\\n----\n",
            """
            document
              setext_heading 2 "Foo\\"
            """),
        new(91, "Setext headings", "`Foo\n----\n`\n\n<a title=\"a lot\n---\nof dashes\"/>\n",
            """
            document
              setext_heading 2 "`Foo"
              paragraph "`"
              setext_heading 2 "<a title=\"a lot"
              paragraph "of dashes\"/>"
            """),
        new(92, "Setext headings", "> Foo\n---\n",
            """
            document
              block_quote
                paragraph "Foo"
              thematic_break
            """),
        new(93, "Setext headings", "> foo\nbar\n===\n",
            """
            document
              block_quote
                paragraph "foo\nbar\n==="
            """),
        new(94, "Setext headings", "- Foo\n---\n",
            """
            document
              bullet_list - tight
                item
                  paragraph "Foo"
              thematic_break
            """),
        new(95, "Setext headings", "Foo\nBar\n---\n",
            """
            document
              setext_heading 2 "Foo\nBar"
            """),
        new(96, "Setext headings", "---\nFoo\n---\nBar\n---\nBaz\n",
            """
            document
              thematic_break
              setext_heading 2 "Foo"
              setext_heading 2 "Bar"
              paragraph "Baz"
            """),
        new(97, "Setext headings", "\n====\n",
            """
            document
              paragraph "===="
            """),
        new(98, "Setext headings", "---\n---\n",
            """
            document
              thematic_break
              thematic_break
            """),
        new(99, "Setext headings", "- foo\n-----\n",
            """
            document
              bullet_list - tight
                item
                  paragraph "foo"
              thematic_break
            """),
        new(100, "Setext headings", "    foo\n---\n",
            """
            document
              indented_code "foo\n"
              thematic_break
            """),
        new(101, "Setext headings", "> foo\n-----\n",
            """
            document
              block_quote
                paragraph "foo"
              thematic_break
            """),
        new(102, "Setext headings", "\\> foo\n------\n",
            """
            document
              setext_heading 2 "\\> foo"
            """),
        new(103, "Setext headings", "Foo\n\nbar\n---\nbaz\n",
            """
            document
              paragraph "Foo"
              setext_heading 2 "bar"
              paragraph "baz"
            """),
        new(104, "Setext headings", "Foo\nbar\n\n---\n\nbaz\n",
            """
            document
              paragraph "Foo\nbar"
              thematic_break
              paragraph "baz"
            """),
        new(105, "Setext headings", "Foo\nbar\n* * *\nbaz\n",
            """
            document
              paragraph "Foo\nbar"
              thematic_break
              paragraph "baz"
            """),
        new(106, "Setext headings", "Foo\nbar\n\\---\nbaz\n",
            """
            document
              paragraph "Foo\nbar\n\\---\nbaz"
            """),

        // Indented code blocks
        new(107, "Indented code blocks", "    a simple\n      indented code block\n",
            """
            document
              indented_code "a simple\n  indented code block\n"
            """),
        new(108, "Indented code blocks", "  - foo\n\n    bar\n",
            """
            document
              bullet_list - loose
                item
                  paragraph "foo"
                  paragraph "bar"
            """),
        new(109, "Indented code blocks", "1.  foo\n\n    - bar\n",
            """
            document
              ordered_list start=1 . loose
                item
                  paragraph "foo"
                  bullet_list - tight
                    item
                      paragraph "bar"
            """),
        new(110, "Indented code blocks", "    <a/>\n    *hi*\n\n    - one\n",
            """
            document
              indented_code "<a/>\n*hi*\n\n- one\n"
            """),
        new(111, "Indented code blocks", "    chunk1\n\n    chunk2\n  \n \n \n    chunk3\n",
            """
            document
              indented_code "chunk1\n\nchunk2\n\n\n\nchunk3\n"
            """),
        new(112, "Indented code blocks", "    chunk1\n      \n      chunk2\n",
            """
            document
              indented_code "chunk1\n  \n  chunk2\n"
            """),
        new(113, "Indented code blocks", "Foo\n    bar\n",
            """
            document
              paragraph "Foo\nbar"
            """),
        new(114, "Indented code blocks", "    foo\nbar\n",
            """
            document
              indented_code "foo\n"
              paragraph "bar"
            """),
        new(115, "Indented code blocks", "# Heading\n    foo\nHeading\n------\n    foo\n----\n",
            """
            document
              atx_heading 1 "Heading"
              indented_code "foo\n"
              setext_heading 2 "Heading"
              indented_code "foo\n"
              thematic_break
            """),
        new(116, "Indented code blocks", "        foo\n    bar\n",
            """
            document
              indented_code "    foo\nbar\n"
            """),
        new(117, "Indented code blocks", "\n    \n    foo\n    \n",
            """
            document
              indented_code "foo\n"
            """),
        new(118, "Indented code blocks", "    foo  \n",
            """
            document
              indented_code "foo  \n"
            """),

        // Fenced code blocks
        new(119, "Fenced code blocks", "```\n<\n >\n```\n",
            """
            document
              fenced_code `3 "<\n >\n"
            """),
        new(120, "Fenced code blocks", "~~~\n<\n >\n~~~\n",
            """
            document
              fenced_code ~3 "<\n >\n"
            """),
        new(121, "Fenced code blocks", "``\nfoo\n``\n",
            """
            document
              paragraph "``\nfoo\n``"
            """),
        new(122, "Fenced code blocks", "```\naaa\n~~~\n```\n",
            """
            document
              fenced_code `3 "aaa\n~~~\n"
            """),
        new(123, "Fenced code blocks", "~~~\naaa\n```\n~~~\n",
            """
            document
              fenced_code ~3 "aaa\n```\n"
            """),
        new(124, "Fenced code blocks", "````\naaa\n```\n``````\n",
            """
            document
              fenced_code `4 "aaa\n```\n"
            """),
        new(125, "Fenced code blocks", "~~~~\naaa\n~~~\n~~~~\n",
            """
            document
              fenced_code ~4 "aaa\n~~~\n"
            """),
        new(126, "Fenced code blocks", "```\n",
            """
            document
              fenced_code `3 ""
            """),
        new(127, "Fenced code blocks", "`````\n\n```\naaa\n",
            """
            document
              fenced_code `5 "\n```\naaa\n"
            """),
        new(128, "Fenced code blocks", "> ```\n> aaa\n\nbbb\n",
            """
            document
              block_quote
                fenced_code `3 "aaa\n"
              paragraph "bbb"
            """),
        new(129, "Fenced code blocks", "```\n\n  \n```\n",
            """
            document
              fenced_code `3 "\n  \n"
            """),
        new(130, "Fenced code blocks", "```\n```\n",
            """
            document
              fenced_code `3 ""
            """),
        new(131, "Fenced code blocks", " ```\n aaa\naaa\n```\n",
            """
            document
              fenced_code `3 "aaa\naaa\n"
            """),
        new(132, "Fenced code blocks", "  ```\naaa\n  aaa\naaa\n  ```\n",
            """
            document
              fenced_code `3 "aaa\naaa\naaa\n"
            """),
        new(133, "Fenced code blocks", "   ```\n   aaa\n    aaa\n  aaa\n   ```\n",
            """
            document
              fenced_code `3 "aaa\n aaa\naaa\n"
            """),
        new(134, "Fenced code blocks", "    ```\n    aaa\n    ```\n",
            """
            document
              indented_code "```\naaa\n```\n"
            """),
        new(135, "Fenced code blocks", "```\naaa\n  ```\n",
            """
            document
              fenced_code `3 "aaa\n"
            """),
        new(136, "Fenced code blocks", "   ```\naaa\n  ```\n",
            """
            document
              fenced_code `3 "aaa\n"
            """),
        new(137, "Fenced code blocks", "```\naaa\n    ```\n",
            """
            document
              fenced_code `3 "aaa\n    ```\n"
            """),
        new(138, "Fenced code blocks", "``` ```\naaa\n",
            """
            document
              paragraph "``` ```\naaa"
            """),
        new(139, "Fenced code blocks", "~~~~~~\naaa\n~~~ ~~\n",
            """
            document
              fenced_code ~6 "aaa\n~~~ ~~\n"
            """),
        new(140, "Fenced code blocks", "foo\n```\nbar\n```\nbaz\n",
            """
            document
              paragraph "foo"
              fenced_code `3 "bar\n"
              paragraph "baz"
            """),
        new(141, "Fenced code blocks", "foo\n---\n~~~\nbar\n~~~\n# baz\n",
            """
            document
              setext_heading 2 "foo"
              fenced_code ~3 "bar\n"
              atx_heading 1 "baz"
            """),
        new(142, "Fenced code blocks", "```ruby\ndef foo(x)\n  return 3\nend\n```\n",
            """
            document
              fenced_code `3 info="ruby" "def foo(x)\n  return 3\nend\n"
            """),
        new(143, "Fenced code blocks", "~~~~    ruby startline=3 $%@#$\ndef foo(x)\n  return 3\nend\n~~~~~~~\n",
            """
            document
              fenced_code ~4 info="ruby startline=3 $%@#$" "def foo(x)\n  return 3\nend\n"
            """),
        new(144, "Fenced code blocks", "````;\n````\n",
            """
            document
              fenced_code `4 info=";" ""
            """),
        new(145, "Fenced code blocks", "``` aa ```\nfoo\n",
            """
            document
              paragraph "``` aa ```\nfoo"
            """),
        new(146, "Fenced code blocks", "~~~ aa ``` ~~~\nfoo\n~~~\n",
            """
            document
              fenced_code ~3 info="aa ``` ~~~" "foo\n"
            """),
        new(147, "Fenced code blocks", "```\n``` aaa\n```\n",
            """
            document
              fenced_code `3 "``` aaa\n"
            """),

        // HTML blocks
        new(148, "HTML blocks", "<table><tr><td>\n<pre>\n**Hello**,\n\n_world_.\n</pre>\n</td></tr></table>\n",
            """
            document
              html_block 6 "<table><tr><td>\n<pre>\n**Hello**,"
              paragraph "_world_.\n</pre>"
              html_block 6 "</td></tr></table>"
            """),
        new(149, "HTML blocks", "<table>\n  <tr>\n    <td>\n           hi\n    </td>\n  </tr>\n</table>\n\nokay.\n",
            """
            document
              html_block 6 "<table>\n  <tr>\n    <td>\n           hi\n    </td>\n  </tr>\n</table>"
              paragraph "okay."
            """),
        new(150, "HTML blocks", " <div>\n  *hello*\n         <foo><a>\n",
            """
            document
              html_block 6 " <div>\n  *hello*\n         <foo><a>"
            """),
        new(151, "HTML blocks", "</div>\n*foo*\n",
            """
            document
              html_block 6 "</div>\n*foo*"
            """),
        new(152, "HTML blocks", "<DIV CLASS=\"foo\">\n\n*Markdown*\n\n</DIV>\n",
            """
            document
              html_block 6 "<DIV CLASS=\"foo\">"
              paragraph "*Markdown*"
              html_block 6 "</DIV>"
            """),
        new(153, "HTML blocks", "<div id=\"foo\"\n  class=\"bar\">\n</div>\n",
            """
            document
              html_block 6 "<div id=\"foo\"\n  class=\"bar\">\n</div>"
            """),
        new(154, "HTML blocks", "<div id=\"foo\" class=\"bar\n  baz\">\n</div>\n",
            """
            document
              html_block 6 "<div id=\"foo\" class=\"bar\n  baz\">\n</div>"
            """),
        new(155, "HTML blocks", "<div>\n*foo*\n\n*bar*\n",
            """
            document
              html_block 6 "<div>\n*foo*"
              paragraph "*bar*"
            """),
        new(156, "HTML blocks", "<div id=\"foo\"\n*hi*\n",
            """
            document
              html_block 6 "<div id=\"foo\"\n*hi*"
            """),
        new(157, "HTML blocks", "<div class\nfoo\n",
            """
            document
              html_block 6 "<div class\nfoo"
            """),
        new(158, "HTML blocks", "<div *???-&&&-<---\n*foo*\n",
            """
            document
              html_block 6 "<div *???-&&&-<---\n*foo*"
            """),
        new(159, "HTML blocks", "<div><a href=\"bar\">*foo*</a></div>\n",
            """
            document
              html_block 6 "<div><a href=\"bar\">*foo*</a></div>"
            """),
        new(160, "HTML blocks", "<table><tr><td>\nfoo\n</td></tr></table>\n",
            """
            document
              html_block 6 "<table><tr><td>\nfoo\n</td></tr></table>"
            """),
        new(161, "HTML blocks", "<div></div>\n``` c\nint x = 33;\n```\n",
            """
            document
              html_block 6 "<div></div>\n``` c\nint x = 33;\n```"
            """),
        new(162, "HTML blocks", "<a href=\"foo\">\n*bar*\n</a>\n",
            """
            document
              html_block 7 "<a href=\"foo\">\n*bar*\n</a>"
            """),
        new(163, "HTML blocks", "<Warning>\n*bar*\n</Warning>\n",
            """
            document
              html_block 7 "<Warning>\n*bar*\n</Warning>"
            """),
        new(164, "HTML blocks", "<i class=\"foo\">\n*bar*\n</i>\n",
            """
            document
              html_block 7 "<i class=\"foo\">\n*bar*\n</i>"
            """),
        new(165, "HTML blocks", "</ins>\n*bar*\n",
            """
            document
              html_block 7 "</ins>\n*bar*"
            """),
        new(166, "HTML blocks", "<del>\n*foo*\n</del>\n",
            """
            document
              html_block 7 "<del>\n*foo*\n</del>"
            """),
        new(167, "HTML blocks", "<del>\n\n*foo*\n\n</del>\n",
            """
            document
              html_block 7 "<del>"
              paragraph "*foo*"
              html_block 7 "</del>"
            """),
        new(168, "HTML blocks", "<del>*foo*</del>\n",
            """
            document
              paragraph "<del>*foo*</del>"
            """),
        new(169, "HTML blocks", "<pre language=\"haskell\"><code>\nimport Text.HTML.TagSoup\n\nmain :: IO ()\nmain = print $ parseTags tags\n</code></pre>\nokay\n",
            """
            document
              html_block 1 "<pre language=\"haskell\"><code>\nimport Text.HTML.TagSoup\n\nmain :: IO ()\nmain = print $ parseTags tags\n</code></pre>"
              paragraph "okay"
            """),
        new(170, "HTML blocks", "<script type=\"text/javascript\">\n// JavaScript example\n\ndocument.getElementById(\"demo\").innerHTML = \"Hello JavaScript!\";\n</script>\nokay\n",
            """
            document
              html_block 1 "<script type=\"text/javascript\">\n// JavaScript example\n\ndocument.getElementById(\"demo\").innerHTML = \"Hello JavaScript!\";\n</script>"
              paragraph "okay"
            """),
        new(171, "HTML blocks", "<textarea>\n\n*foo*\n\n_bar_\n\n</textarea>\n",
            """
            document
              html_block 1 "<textarea>\n\n*foo*\n\n_bar_\n\n</textarea>"
            """),
        new(172, "HTML blocks", "<style\n  type=\"text/css\">\nh1 {color:red;}\n\np {color:blue;}\n</style>\nokay\n",
            """
            document
              html_block 1 "<style\n  type=\"text/css\">\nh1 {color:red;}\n\np {color:blue;}\n</style>"
              paragraph "okay"
            """),
        new(173, "HTML blocks", "<style\n  type=\"text/css\">\n\nfoo\n",
            """
            document
              html_block 1 "<style\n  type=\"text/css\">\n\nfoo"
            """),
        new(174, "HTML blocks", "> <div>\n> foo\n\nbar\n",
            """
            document
              block_quote
                html_block 6 "<div>\nfoo"
              paragraph "bar"
            """),
        new(175, "HTML blocks", "- <div>\n- foo\n",
            """
            document
              bullet_list - tight
                item
                  html_block 6 "<div>"
                item
                  paragraph "foo"
            """),
        new(176, "HTML blocks", "<style>p{color:red;}</style>\n*foo*\n",
            """
            document
              html_block 1 "<style>p{color:red;}</style>"
              paragraph "*foo*"
            """),
        new(177, "HTML blocks", "<!-- foo -->*bar*\n*baz*\n",
            """
            document
              html_block 2 "<!-- foo -->*bar*"
              paragraph "*baz*"
            """),
        new(178, "HTML blocks", "<script>\nfoo\n</script>1. *bar*\n",
            """
            document
              html_block 1 "<script>\nfoo\n</script>1. *bar*"
            """),
        new(179, "HTML blocks", "<!-- Foo\n\nbar\n   baz -->\nokay\n",
            """
            document
              html_block 2 "<!-- Foo\n\nbar\n   baz -->"
              paragraph "okay"
            """),
        new(180, "HTML blocks", "<?php\n\n  echo '>';\n\n?>\nokay\n",
            """
            document
              html_block 3 "<?php\n\n  echo '>';\n\n?>"
              paragraph "okay"
            """),
        new(181, "HTML blocks", "<!DOCTYPE html>\n",
            """
            document
              html_block 4 "<!DOCTYPE html>"
            """),
        new(182, "HTML blocks", "<![CDATA[\nfunction matchwo(a,b)\n{\n  if (a < b && a < 0) then {\n    return 1;\n\n  } else {\n\n    return 0;\n  }\n}\n]]>\nokay\n",
            """
            document
              html_block 5 "<![CDATA[\nfunction matchwo(a,b)\n{\n  if (a < b && a < 0) then {\n    return 1;\n\n  } else {\n\n    return 0;\n  }\n}\n]]>"
              paragraph "okay"
            """),
        new(183, "HTML blocks", "  <!-- foo -->\n\n    <!-- foo -->\n",
            """
            document
              html_block 2 "  <!-- foo -->"
              indented_code "<!-- foo -->\n"
            """),
        new(184, "HTML blocks", "  <div>\n\n    <div>\n",
            """
            document
              html_block 6 "  <div>"
              indented_code "<div>\n"
            """),
        new(185, "HTML blocks", "Foo\n<div>\nbar\n</div>\n",
            """
            document
              paragraph "Foo"
              html_block 6 "<div>\nbar\n</div>"
            """),
        new(186, "HTML blocks", "<div>\nbar\n</div>\n*foo*\n",
            """
            document
              html_block 6 "<div>\nbar\n</div>\n*foo*"
            """),
        new(187, "HTML blocks", "Foo\n<a href=\"bar\">\nbaz\n",
            """
            document
              paragraph "Foo\n<a href=\"bar\">\nbaz"
            """),
        new(188, "HTML blocks", "<div>\n\n*Emphasized* text.\n\n</div>\n",
            """
            document
              html_block 6 "<div>"
              paragraph "*Emphasized* text."
              html_block 6 "</div>"
            """),
        new(189, "HTML blocks", "<div>\n*Emphasized* text.\n</div>\n",
            """
            document
              html_block 6 "<div>\n*Emphasized* text.\n</div>"
            """),
        new(190, "HTML blocks", "<table>\n\n<tr>\n\n<td>\nHi\n</td>\n\n</tr>\n\n</table>\n",
            """
            document
              html_block 6 "<table>"
              html_block 6 "<tr>"
              html_block 6 "<td>\nHi\n</td>"
              html_block 6 "</tr>"
              html_block 6 "</table>"
            """),
        new(191, "HTML blocks", "<table>\n\n  <tr>\n\n    <td>\n      Hi\n    </td>\n\n  </tr>\n\n</table>\n",
            """
            document
              html_block 6 "<table>"
              html_block 6 "  <tr>"
              indented_code "<td>\n  Hi\n</td>\n"
              html_block 6 "  </tr>"
              html_block 6 "</table>"
            """),

        // Link reference definitions
        new(192, "Link reference definitions", "[foo]: /url \"title\"\n\n[foo]\n",
            """
            document
              link_definition label="foo" "/url" title="title"
              paragraph "[foo]"
            """),
        new(193, "Link reference definitions", "   [foo]: \n      /url  \n           'the title'  \n\n[foo]\n",
            """
            document
              link_definition label="foo" "/url" title="the title"
              paragraph "[foo]"
            """),
        new(194, "Link reference definitions", "[Foo*bar\\]]:my_(url) 'title (with parens)'\n\n[Foo*bar\\]]\n",
            """
            document
              link_definition label="Foo*bar\\]" "my_(url)" title="title (with parens)"
              paragraph "[Foo*bar\\]]"
            """),
        new(195, "Link reference definitions", "[Foo bar]:\n<my url>\n'title'\n\n[Foo bar]\n",
            """
            document
              link_definition label="Foo bar" "my url" title="title"
              paragraph "[Foo bar]"
            """),
        new(196, "Link reference definitions", "[foo]: /url '\ntitle\nline1\nline2\n'\n\n[foo]\n",
            """
            document
              link_definition label="foo" "/url" title="\ntitle\nline1\nline2\n"
              paragraph "[foo]"
            """),
        new(197, "Link reference definitions", "[foo]: /url 'title\n\nwith blank line'\n\n[foo]\n",
            """
            document
              paragraph "[foo]: /url 'title"
              paragraph "with blank line'"
              paragraph "[foo]"
            """),
        new(198, "Link reference definitions", "[foo]:\n/url\n\n[foo]\n",
            """
            document
              link_definition label="foo" "/url"
              paragraph "[foo]"
            """),
        new(199, "Link reference definitions", "[foo]:\n\n[foo]\n",
            """
            document
              paragraph "[foo]:"
              paragraph "[foo]"
            """),
        new(200, "Link reference definitions", "[foo]: <>\n\n[foo]\n",
            """
            document
              link_definition label="foo" ""
              paragraph "[foo]"
            """),
        new(201, "Link reference definitions", "[foo]: <bar>(baz)\n\n[foo]\n",
            """
            document
              paragraph "[foo]: <bar>(baz)"
              paragraph "[foo]"
            """),
        new(202, "Link reference definitions", "[foo]: /url\\bar\\*baz \"foo\\\"bar\\baz\"\n\n[foo]\n",
            """
            document
              link_definition label="foo" "/url\\bar*baz" title="foo\"bar\\baz"
              paragraph "[foo]"
            """),
        new(203, "Link reference definitions", "[foo]\n\n[foo]: url\n",
            """
            document
              paragraph "[foo]"
              link_definition label="foo" "url"
            """),
        new(204, "Link reference definitions", "[foo]\n\n[foo]: first\n[foo]: second\n",
            """
            document
              paragraph "[foo]"
              link_definition label="foo" "first"
              link_definition label="foo" "second"
            """),
        new(205, "Link reference definitions", "[FOO]: /url\n\n[Foo]\n",
            """
            document
              link_definition label="FOO" "/url"
              paragraph "[Foo]"
            """),
        new(206, "Link reference definitions", "[\u0391\u0393\u03A9]: /\u03C6\u03BF\u03C5\n\n[\u03B1\u03B3\u03C9]\n",
            """
            document
              link_definition label="ΑΓΩ" "/φου"
              paragraph "[αγω]"
            """),
        new(207, "Link reference definitions", "[foo]: /url\n",
            """
            document
              link_definition label="foo" "/url"
            """),
        new(208, "Link reference definitions", "[\nfoo\n]: /url\nbar\n",
            """
            document
              link_definition label="\nfoo\n" "/url"
              paragraph "bar"
            """),
        new(209, "Link reference definitions", "[foo]: /url \"title\" ok\n",
            """
            document
              paragraph "[foo]: /url \"title\" ok"
            """),
        new(210, "Link reference definitions", "[foo]: /url\n\"title\" ok\n",
            """
            document
              link_definition label="foo" "/url"
              paragraph "\"title\" ok"
            """),
        new(211, "Link reference definitions", "    [foo]: /url \"title\"\n\n[foo]\n",
            """
            document
              indented_code "[foo]: /url \"title\"\n"
              paragraph "[foo]"
            """),
        new(212, "Link reference definitions", "```\n[foo]: /url\n```\n\n[foo]\n",
            """
            document
              fenced_code `3 "[foo]: /url\n"
              paragraph "[foo]"
            """),
        new(213, "Link reference definitions", "Foo\n[bar]: /baz\n\n[bar]\n",
            """
            document
              paragraph "Foo\n[bar]: /baz"
              paragraph "[bar]"
            """),
        new(214, "Link reference definitions", "# [Foo]\n[foo]: /url\n> bar\n",
            """
            document
              atx_heading 1 "[Foo]"
              link_definition label="foo" "/url"
              block_quote
                paragraph "bar"
            """),
        new(215, "Link reference definitions", "[foo]: /url\nbar\n===\n[foo]\n",
            """
            document
              link_definition label="foo" "/url"
              setext_heading 1 "bar"
              paragraph "[foo]"
            """),
        new(216, "Link reference definitions", "[foo]: /url\n===\n[foo]\n",
            """
            document
              link_definition label="foo" "/url"
              paragraph "===\n[foo]"
            """),
        new(217, "Link reference definitions", "[foo]: /foo-url \"foo\"\n[bar]: /bar-url\n  \"bar\"\n[baz]: /baz-url\n\n[foo],\n[bar],\n[baz]\n",
            """
            document
              link_definition label="foo" "/foo-url" title="foo"
              link_definition label="bar" "/bar-url" title="bar"
              link_definition label="baz" "/baz-url"
              paragraph "[foo],\n[bar],\n[baz]"
            """),
        new(218, "Link reference definitions", "[foo]\n\n> [foo]: /url\n",
            """
            document
              paragraph "[foo]"
              block_quote
                link_definition label="foo" "/url"
            """),

        // Paragraphs
        new(219, "Paragraphs", "aaa\n\nbbb\n",
            """
            document
              paragraph "aaa"
              paragraph "bbb"
            """),
        new(220, "Paragraphs", "aaa\nbbb\n\nccc\nddd\n",
            """
            document
              paragraph "aaa\nbbb"
              paragraph "ccc\nddd"
            """),
        new(221, "Paragraphs", "aaa\n\n\nbbb\n",
            """
            document
              paragraph "aaa"
              paragraph "bbb"
            """),
        new(222, "Paragraphs", "  aaa\n bbb\n",
            """
            document
              paragraph "aaa\nbbb"
            """),
        new(223, "Paragraphs", "aaa\n             bbb\n                                       ccc\n",
            """
            document
              paragraph "aaa\nbbb\nccc"
            """),
        new(224, "Paragraphs", "   aaa\nbbb\n",
            """
            document
              paragraph "aaa\nbbb"
            """),
        new(225, "Paragraphs", "    aaa\nbbb\n",
            """
            document
              indented_code "aaa\n"
              paragraph "bbb"
            """),
        new(226, "Paragraphs", "aaa     \nbbb     \n",
            """
            document
              paragraph "aaa     \nbbb"
            """),

        // Blank lines
        new(227, "Blank lines", "  \n\naaa\n  \n\n# aaa\n\n  \n",
            """
            document
              paragraph "aaa"
              atx_heading 1 "aaa"
            """),

        // Block quotes
        new(228, "Block quotes", "> # Foo\n> bar\n> baz\n",
            """
            document
              block_quote
                atx_heading 1 "Foo"
                paragraph "bar\nbaz"
            """),
        new(229, "Block quotes", "># Foo\n>bar\n> baz\n",
            """
            document
              block_quote
                atx_heading 1 "Foo"
                paragraph "bar\nbaz"
            """),
        new(230, "Block quotes", "   > # Foo\n   > bar\n > baz\n",
            """
            document
              block_quote
                atx_heading 1 "Foo"
                paragraph "bar\nbaz"
            """),
        new(231, "Block quotes", "    > # Foo\n    > bar\n    > baz\n",
            """
            document
              indented_code "> # Foo\n> bar\n> baz\n"
            """),
        new(232, "Block quotes", "> # Foo\n> bar\nbaz\n",
            """
            document
              block_quote
                atx_heading 1 "Foo"
                paragraph "bar\nbaz"
            """),
        new(233, "Block quotes", "> bar\nbaz\n> foo\n",
            """
            document
              block_quote
                paragraph "bar\nbaz\nfoo"
            """),
        new(234, "Block quotes", "> foo\n---\n",
            """
            document
              block_quote
                paragraph "foo"
              thematic_break
            """),
        new(235, "Block quotes", "> - foo\n- bar\n",
            """
            document
              block_quote
                bullet_list - tight
                  item
                    paragraph "foo"
              bullet_list - tight
                item
                  paragraph "bar"
            """),
        new(236, "Block quotes", ">     foo\n    bar\n",
            """
            document
              block_quote
                indented_code "foo\n"
              indented_code "bar\n"
            """),
        new(237, "Block quotes", "> ```\nfoo\n```\n",
            """
            document
              block_quote
                fenced_code `3 ""
              paragraph "foo"
              fenced_code `3 ""
            """),
        new(238, "Block quotes", "> foo\n    - bar\n",
            """
            document
              block_quote
                paragraph "foo\n- bar"
            """),
        new(239, "Block quotes", ">\n",
            """
            document
              block_quote
            """),
        new(240, "Block quotes", ">\n>  \n> \n",
            """
            document
              block_quote
            """),
        new(241, "Block quotes", ">\n> foo\n>  \n",
            """
            document
              block_quote
                paragraph "foo"
            """),
        new(242, "Block quotes", "> foo\n\n> bar\n",
            """
            document
              block_quote
                paragraph "foo"
              block_quote
                paragraph "bar"
            """),
        new(243, "Block quotes", "> foo\n> bar\n",
            """
            document
              block_quote
                paragraph "foo\nbar"
            """),
        new(244, "Block quotes", "> foo\n>\n> bar\n",
            """
            document
              block_quote
                paragraph "foo"
                paragraph "bar"
            """),
        new(245, "Block quotes", "foo\n> bar\n",
            """
            document
              paragraph "foo"
              block_quote
                paragraph "bar"
            """),
        new(246, "Block quotes", "> aaa\n***\n> bbb\n",
            """
            document
              block_quote
                paragraph "aaa"
              thematic_break
              block_quote
                paragraph "bbb"
            """),
        new(247, "Block quotes", "> bar\nbaz\n",
            """
            document
              block_quote
                paragraph "bar\nbaz"
            """),
        new(248, "Block quotes", "> bar\n\nbaz\n",
            """
            document
              block_quote
                paragraph "bar"
              paragraph "baz"
            """),
        new(249, "Block quotes", "> bar\n>\nbaz\n",
            """
            document
              block_quote
                paragraph "bar"
              paragraph "baz"
            """),
        new(250, "Block quotes", "> > > foo\nbar\n",
            """
            document
              block_quote
                block_quote
                  block_quote
                    paragraph "foo\nbar"
            """),
        new(251, "Block quotes", ">>> foo\n> bar\n>>baz\n",
            """
            document
              block_quote
                block_quote
                  block_quote
                    paragraph "foo\nbar\nbaz"
            """),
        new(252, "Block quotes", ">     code\n\n>    not code\n",
            """
            document
              block_quote
                indented_code "code\n"
              block_quote
                paragraph "not code"
            """),

        // List items
        new(253, "List items", "A paragraph\nwith two lines.\n\n    indented code\n\n> A block quote.\n",
            """
            document
              paragraph "A paragraph\nwith two lines."
              indented_code "indented code\n"
              block_quote
                paragraph "A block quote."
            """),
        new(254, "List items", "1.  A paragraph\n    with two lines.\n\n        indented code\n\n    > A block quote.\n",
            """
            document
              ordered_list start=1 . loose
                item
                  paragraph "A paragraph\nwith two lines."
                  indented_code "indented code\n"
                  block_quote
                    paragraph "A block quote."
            """),
        new(255, "List items", "- one\n\n two\n",
            """
            document
              bullet_list - tight
                item
                  paragraph "one"
              paragraph "two"
            """),
        new(256, "List items", "- one\n\n  two\n",
            """
            document
              bullet_list - loose
                item
                  paragraph "one"
                  paragraph "two"
            """),
        new(257, "List items", " -    one\n\n     two\n",
            """
            document
              bullet_list - tight
                item
                  paragraph "one"
              indented_code " two\n"
            """),
        new(258, "List items", " -    one\n\n      two\n",
            """
            document
              bullet_list - loose
                item
                  paragraph "one"
                  paragraph "two"
            """),
        new(259, "List items", "   > > 1.  one\n>>\n>>     two\n",
            """
            document
              block_quote
                block_quote
                  ordered_list start=1 . loose
                    item
                      paragraph "one"
                      paragraph "two"
            """),
        new(260, "List items", ">>- one\n>>\n  >  > two\n",
            """
            document
              block_quote
                block_quote
                  bullet_list - tight
                    item
                      paragraph "one"
                  paragraph "two"
            """),
        new(261, "List items", "-one\n\n2.two\n",
            """
            document
              paragraph "-one"
              paragraph "2.two"
            """),
        new(262, "List items", "- foo\n\n\n  bar\n",
            """
            document
              bullet_list - loose
                item
                  paragraph "foo"
                  paragraph "bar"
            """),
        new(263, "List items", "1.  foo\n\n    ```\n    bar\n    ```\n\n    baz\n\n    > bam\n",
            """
            document
              ordered_list start=1 . loose
                item
                  paragraph "foo"
                  fenced_code `3 "bar\n"
                  paragraph "baz"
                  block_quote
                    paragraph "bam"
            """),
        new(264, "List items", "- Foo\n\n      bar\n\n\n      baz\n",
            """
            document
              bullet_list - loose
                item
                  paragraph "Foo"
                  indented_code "bar\n\n\nbaz\n"
            """),
        new(265, "List items", "123456789. ok\n",
            """
            document
              ordered_list start=123456789 . tight
                item
                  paragraph "ok"
            """),
        new(266, "List items", "1234567890. not ok\n",
            """
            document
              paragraph "1234567890. not ok"
            """),
        new(267, "List items", "0. ok\n",
            """
            document
              ordered_list start=0 . tight
                item
                  paragraph "ok"
            """),
        new(268, "List items", "003. ok\n",
            """
            document
              ordered_list start=3 . tight
                item
                  paragraph "ok"
            """),
        new(269, "List items", "-1. not ok\n",
            """
            document
              paragraph "-1. not ok"
            """),
        new(270, "List items", "- foo\n\n      bar\n",
            """
            document
              bullet_list - loose
                item
                  paragraph "foo"
                  indented_code "bar\n"
            """),
        new(271, "List items", "  10.  foo\n\n           bar\n",
            """
            document
              ordered_list start=10 . loose
                item
                  paragraph "foo"
                  indented_code "bar\n"
            """),
        new(272, "List items", "    indented code\n\nparagraph\n\n    more code\n",
            """
            document
              indented_code "indented code\n"
              paragraph "paragraph"
              indented_code "more code\n"
            """),
        new(273, "List items", "1.     indented code\n\n   paragraph\n\n       more code\n",
            """
            document
              ordered_list start=1 . loose
                item
                  indented_code "indented code\n"
                  paragraph "paragraph"
                  indented_code "more code\n"
            """),
        new(274, "List items", "1.      indented code\n\n   paragraph\n\n       more code\n",
            """
            document
              ordered_list start=1 . loose
                item
                  indented_code " indented code\n"
                  paragraph "paragraph"
                  indented_code "more code\n"
            """),
        new(275, "List items", "   foo\n\nbar\n",
            """
            document
              paragraph "foo"
              paragraph "bar"
            """),
        new(276, "List items", "-    foo\n\n  bar\n",
            """
            document
              bullet_list - tight
                item
                  paragraph "foo"
              paragraph "bar"
            """),
        new(277, "List items", "-  foo\n\n   bar\n",
            """
            document
              bullet_list - loose
                item
                  paragraph "foo"
                  paragraph "bar"
            """),
        new(278, "List items", "-\n  foo\n-\n  ```\n  bar\n  ```\n-\n      baz\n",
            """
            document
              bullet_list - tight
                item
                  paragraph "foo"
                item
                  fenced_code `3 "bar\n"
                item
                  indented_code "baz\n"
            """),
        new(279, "List items", "-   \n  foo\n",
            """
            document
              bullet_list - tight
                item
                  paragraph "foo"
            """),
        new(280, "List items", "-\n\n  foo\n",
            """
            document
              bullet_list - tight
                item
              paragraph "foo"
            """),
        new(281, "List items", "- foo\n-\n- bar\n",
            """
            document
              bullet_list - tight
                item
                  paragraph "foo"
                item
                item
                  paragraph "bar"
            """),
        new(282, "List items", "- foo\n-   \n- bar\n",
            """
            document
              bullet_list - tight
                item
                  paragraph "foo"
                item
                item
                  paragraph "bar"
            """),
        new(283, "List items", "1. foo\n2.\n3. bar\n",
            """
            document
              ordered_list start=1 . tight
                item
                  paragraph "foo"
                item
                item
                  paragraph "bar"
            """),
        new(284, "List items", "*\n",
            """
            document
              bullet_list * tight
                item
            """),
        new(285, "List items", "foo\n*\n\nfoo\n1.\n",
            """
            document
              paragraph "foo\n*"
              paragraph "foo\n1."
            """),
        new(286, "List items", " 1.  A paragraph\n     with two lines.\n\n         indented code\n\n     > A block quote.\n",
            """
            document
              ordered_list start=1 . loose
                item
                  paragraph "A paragraph\nwith two lines."
                  indented_code "indented code\n"
                  block_quote
                    paragraph "A block quote."
            """),
        new(287, "List items", "  1.  A paragraph\n      with two lines.\n\n          indented code\n\n      > A block quote.\n",
            """
            document
              ordered_list start=1 . loose
                item
                  paragraph "A paragraph\nwith two lines."
                  indented_code "indented code\n"
                  block_quote
                    paragraph "A block quote."
            """),
        new(288, "List items", "   1.  A paragraph\n       with two lines.\n\n           indented code\n\n       > A block quote.\n",
            """
            document
              ordered_list start=1 . loose
                item
                  paragraph "A paragraph\nwith two lines."
                  indented_code "indented code\n"
                  block_quote
                    paragraph "A block quote."
            """),
        new(289, "List items", "    1.  A paragraph\n        with two lines.\n\n            indented code\n\n        > A block quote.\n",
            """
            document
              indented_code "1.  A paragraph\n    with two lines.\n\n        indented code\n\n    > A block quote.\n"
            """),
        new(290, "List items", "  1.  A paragraph\nwith two lines.\n\n          indented code\n\n      > A block quote.\n",
            """
            document
              ordered_list start=1 . loose
                item
                  paragraph "A paragraph\nwith two lines."
                  indented_code "indented code\n"
                  block_quote
                    paragraph "A block quote."
            """),
        new(291, "List items", "  1.  A paragraph\n    with two lines.\n",
            """
            document
              ordered_list start=1 . tight
                item
                  paragraph "A paragraph\nwith two lines."
            """),
        new(292, "List items", "> 1. > Blockquote\ncontinued here.\n",
            """
            document
              block_quote
                ordered_list start=1 . tight
                  item
                    block_quote
                      paragraph "Blockquote\ncontinued here."
            """),
        new(293, "List items", "> 1. > Blockquote\n> continued here.\n",
            """
            document
              block_quote
                ordered_list start=1 . tight
                  item
                    block_quote
                      paragraph "Blockquote\ncontinued here."
            """),
        new(294, "List items", "- foo\n  - bar\n    - baz\n      - boo\n",
            """
            document
              bullet_list - tight
                item
                  paragraph "foo"
                  bullet_list - tight
                    item
                      paragraph "bar"
                      bullet_list - tight
                        item
                          paragraph "baz"
                          bullet_list - tight
                            item
                              paragraph "boo"
            """),
        new(295, "List items", "- foo\n - bar\n  - baz\n   - boo\n",
            """
            document
              bullet_list - tight
                item
                  paragraph "foo"
                item
                  paragraph "bar"
                item
                  paragraph "baz"
                item
                  paragraph "boo"
            """),
        new(296, "List items", "10) foo\n    - bar\n",
            """
            document
              ordered_list start=10 ) tight
                item
                  paragraph "foo"
                  bullet_list - tight
                    item
                      paragraph "bar"
            """),
        new(297, "List items", "10) foo\n   - bar\n",
            """
            document
              ordered_list start=10 ) tight
                item
                  paragraph "foo"
              bullet_list - tight
                item
                  paragraph "bar"
            """),
        new(298, "List items", "- - foo\n",
            """
            document
              bullet_list - tight
                item
                  bullet_list - tight
                    item
                      paragraph "foo"
            """),
        new(299, "List items", "1. - 2. foo\n",
            """
            document
              ordered_list start=1 . tight
                item
                  bullet_list - tight
                    item
                      ordered_list start=2 . tight
                        item
                          paragraph "foo"
            """),
        new(300, "List items", "- # Foo\n- Bar\n  ---\n  baz\n",
            """
            document
              bullet_list - tight
                item
                  atx_heading 1 "Foo"
                item
                  setext_heading 2 "Bar"
                  paragraph "baz"
            """),

        // Lists
        new(301, "Lists", "- foo\n- bar\n+ baz\n",
            """
            document
              bullet_list - tight
                item
                  paragraph "foo"
                item
                  paragraph "bar"
              bullet_list + tight
                item
                  paragraph "baz"
            """),
        new(302, "Lists", "1. foo\n2. bar\n3) baz\n",
            """
            document
              ordered_list start=1 . tight
                item
                  paragraph "foo"
                item
                  paragraph "bar"
              ordered_list start=3 ) tight
                item
                  paragraph "baz"
            """),
        new(303, "Lists", "Foo\n- bar\n- baz\n",
            """
            document
              paragraph "Foo"
              bullet_list - tight
                item
                  paragraph "bar"
                item
                  paragraph "baz"
            """),
        new(304, "Lists", "The number of windows in my house is\n14.  The number of doors is 6.\n",
            """
            document
              paragraph "The number of windows in my house is\n14.  The number of doors is 6."
            """),
        new(305, "Lists", "The number of windows in my house is\n1.  The number of doors is 6.\n",
            """
            document
              paragraph "The number of windows in my house is"
              ordered_list start=1 . tight
                item
                  paragraph "The number of doors is 6."
            """),
        new(306, "Lists", "- foo\n\n- bar\n\n\n- baz\n",
            """
            document
              bullet_list - loose
                item
                  paragraph "foo"
                item
                  paragraph "bar"
                item
                  paragraph "baz"
            """),
        new(307, "Lists", "- foo\n  - bar\n    - baz\n\n\n      bim\n",
            """
            document
              bullet_list - tight
                item
                  paragraph "foo"
                  bullet_list - tight
                    item
                      paragraph "bar"
                      bullet_list - loose
                        item
                          paragraph "baz"
                          paragraph "bim"
            """),
        new(308, "Lists", "- foo\n- bar\n\n<!-- -->\n\n- baz\n- bim\n",
            """
            document
              bullet_list - tight
                item
                  paragraph "foo"
                item
                  paragraph "bar"
              html_block 2 "<!-- -->"
              bullet_list - tight
                item
                  paragraph "baz"
                item
                  paragraph "bim"
            """),
        new(309, "Lists", "-   foo\n\n    notcode\n\n-   foo\n\n<!-- -->\n\n    code\n",
            """
            document
              bullet_list - loose
                item
                  paragraph "foo"
                  paragraph "notcode"
                item
                  paragraph "foo"
              html_block 2 "<!-- -->"
              indented_code "code\n"
            """),
        new(310, "Lists", "- a\n - b\n  - c\n   - d\n  - e\n - f\n- g\n",
            """
            document
              bullet_list - tight
                item
                  paragraph "a"
                item
                  paragraph "b"
                item
                  paragraph "c"
                item
                  paragraph "d"
                item
                  paragraph "e"
                item
                  paragraph "f"
                item
                  paragraph "g"
            """),
        new(311, "Lists", "1. a\n\n  2. b\n\n   3. c\n",
            """
            document
              ordered_list start=1 . loose
                item
                  paragraph "a"
                item
                  paragraph "b"
                item
                  paragraph "c"
            """),
        new(312, "Lists", "- a\n - b\n  - c\n   - d\n    - e\n",
            """
            document
              bullet_list - tight
                item
                  paragraph "a"
                item
                  paragraph "b"
                item
                  paragraph "c"
                item
                  paragraph "d\n- e"
            """),
        new(313, "Lists", "1. a\n\n  2. b\n\n    3. c\n",
            """
            document
              ordered_list start=1 . loose
                item
                  paragraph "a"
                item
                  paragraph "b"
              indented_code "3. c\n"
            """),
        new(314, "Lists", "- a\n- b\n\n- c\n",
            """
            document
              bullet_list - loose
                item
                  paragraph "a"
                item
                  paragraph "b"
                item
                  paragraph "c"
            """),
        new(315, "Lists", "* a\n*\n\n* c\n",
            """
            document
              bullet_list * loose
                item
                  paragraph "a"
                item
                item
                  paragraph "c"
            """),
        new(316, "Lists", "- a\n- b\n\n  c\n- d\n",
            """
            document
              bullet_list - loose
                item
                  paragraph "a"
                item
                  paragraph "b"
                  paragraph "c"
                item
                  paragraph "d"
            """),
        new(317, "Lists", "- a\n- b\n\n  [ref]: /url\n- d\n",
            """
            document
              bullet_list - loose
                item
                  paragraph "a"
                item
                  paragraph "b"
                  link_definition label="ref" "/url"
                item
                  paragraph "d"
            """),
        new(318, "Lists", "- a\n- ```\n  b\n\n\n  ```\n- c\n",
            """
            document
              bullet_list - tight
                item
                  paragraph "a"
                item
                  fenced_code `3 "b\n\n\n"
                item
                  paragraph "c"
            """),
        new(319, "Lists", "- a\n  - b\n\n    c\n- d\n",
            """
            document
              bullet_list - tight
                item
                  paragraph "a"
                  bullet_list - loose
                    item
                      paragraph "b"
                      paragraph "c"
                item
                  paragraph "d"
            """),
        new(320, "Lists", "* a\n  > b\n  >\n* c\n",
            """
            document
              bullet_list * tight
                item
                  paragraph "a"
                  block_quote
                    paragraph "b"
                item
                  paragraph "c"
            """),
        new(321, "Lists", "- a\n  > b\n  ```\n  c\n  ```\n- d\n",
            """
            document
              bullet_list - tight
                item
                  paragraph "a"
                  block_quote
                    paragraph "b"
                  fenced_code `3 "c\n"
                item
                  paragraph "d"
            """),
        new(322, "Lists", "- a\n",
            """
            document
              bullet_list - tight
                item
                  paragraph "a"
            """),
        new(323, "Lists", "- a\n  - b\n",
            """
            document
              bullet_list - tight
                item
                  paragraph "a"
                  bullet_list - tight
                    item
                      paragraph "b"
            """),
        new(324, "Lists", "1. ```\n   foo\n   ```\n\n   bar\n",
            """
            document
              ordered_list start=1 . loose
                item
                  fenced_code `3 "foo\n"
                  paragraph "bar"
            """),
        new(325, "Lists", "* foo\n  * bar\n\n  baz\n",
            """
            document
              bullet_list * loose
                item
                  paragraph "foo"
                  bullet_list * tight
                    item
                      paragraph "bar"
                  paragraph "baz"
            """),
        new(326, "Lists", "- a\n  - b\n  - c\n\n- d\n  - e\n  - f\n",
            """
            document
              bullet_list - loose
                item
                  paragraph "a"
                  bullet_list - tight
                    item
                      paragraph "b"
                    item
                      paragraph "c"
                item
                  paragraph "d"
                  bullet_list - tight
                    item
                      paragraph "e"
                    item
                      paragraph "f"
            """),
    ];
}
