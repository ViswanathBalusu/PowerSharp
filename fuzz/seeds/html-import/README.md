# Seeds of the HTML import target

Hand-written documents for the fuzz target `html-import` (T31.25.07): a page with styles, deep and wrongly nested elements, lists with odd numbers, nested tables and tables whose spans claim a million
cells, more headings, paragraphs and text than the limits of the target allow, pictures with odd sizes and damaged `data:` URLs, addresses with other schemes, style sheets with many selectors and
extreme values, characters that XML cannot hold, hidden content, and texts of the clipboard with and without usable offsets. Nothing in them comes from a real document.

The name of a file is the first 16 hexadecimal digits of the SHA-256 of its content.
