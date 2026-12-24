# The vision loop

A view tells you what a slide holds, and a picture tells you how it looks. Use both.

1. Render the slide: `render_slide` with its ref. The picture has a size that suits a vision model.
2. Ask for marks when you want to change something. Each shape gets a number, and the answer maps each number to a ref.
3. Look for text that is cut off or runs over other shapes, for things that are not aligned, for low contrast and for empty placeholders.
4. Correct with operations on the refs, not with coordinates that you read from the picture. `alignShapes`, `distributeShapes` and `fitText` do more than new numbers for `bounds`.
5. Render again. Stop when nothing that a reader would notice is left; three rounds are nearly always enough.

`render_contact_sheet` puts many slides into one picture. It shows whether a deck looks like one piece, and it is cheaper than one picture for each slide.

A picture needs no network and no Office program. Fonts that a machine does not have are replaced, and the linter names them.
