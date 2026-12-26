# Unsafe code of the native core

`cargo xtask test` writes this file (xtask/src/unsafe_report.rs) and fails when the committed one is out of date. It lists every
`unsafe` block and function in the `src` folders of the crates, with the comment that says why it is sound. The reason of a
function is its `# Safety` section: what the caller has to guarantee. Review a new line here as closely as the code it names.

112 blocks, 46 functions and other items.

## powersharp-render

| Where | What | Why it is sound |
|---|---|---|
| [crates/powersharp-render/src/api.rs](crates/powersharp-render/src/api.rs#L96):96 | function | `out` must be null or point to memory that is valid for a write of one pointer and suitably aligned. |
| [crates/powersharp-render/src/api.rs](crates/powersharp-render/src/api.rs#L112):112 | block | `out` is not null (checked above) and the caller guarantees it is valid and aligned for one pointer write. |
| [crates/powersharp-render/src/api.rs](crates/powersharp-render/src/api.rs#L132):132 | function | `ctx` and `list` must satisfy [`handles::kind_of`]. |
| [crates/powersharp-render/src/api.rs](crates/powersharp-render/src/api.rs#L138):138 | block | the contract of `kind_of` is part of this function's contract. |
| [crates/powersharp-render/src/api.rs](crates/powersharp-render/src/api.rs#L142):142 | block | as above. |
| [crates/powersharp-render/src/api.rs](crates/powersharp-render/src/api.rs#L152):152 | function | The arguments are as `powersharp_render.h` asks for `context_create`. |
| [crates/powersharp-render/src/api.rs](crates/powersharp-render/src/api.rs#L157):157 | block | the pointers satisfy the ABI contract of `context_create`: null or valid. |
| [crates/powersharp-render/src/api.rs](crates/powersharp-render/src/api.rs#L165):165 | function | The arguments are as `powersharp_render.h` asks for `context_destroy`. |
| [crates/powersharp-render/src/api.rs](crates/powersharp-render/src/api.rs#L167):167 | block | the ABI contract of `context_destroy`: null or a context of this library that no thread uses any more. |
| [crates/powersharp-render/src/api.rs](crates/powersharp-render/src/api.rs#L175):175 | function | The arguments are as `powersharp_render.h` asks for `display_list_load`. |
| [crates/powersharp-render/src/api.rs](crates/powersharp-render/src/api.rs#L182):182 | block | the caller passes null or a live context. |
| [crates/powersharp-render/src/api.rs](crates/powersharp-render/src/api.rs#L184):184 | block | the pointers satisfy the ABI contract of `display_list_load`: null or valid. |
| [crates/powersharp-render/src/api.rs](crates/powersharp-render/src/api.rs#L194):194 | function | The arguments are as `powersharp_render.h` asks for `display_list_release`. |
| [crates/powersharp-render/src/api.rs](crates/powersharp-render/src/api.rs#L196):196 | block | the ABI contract of `display_list_release`: null or a list of this library that no context uses any more. |
| [crates/powersharp-render/src/api.rs](crates/powersharp-render/src/api.rs#L204):204 | function | The arguments are as `powersharp_render.h` asks for `render_page`. |
| [crates/powersharp-render/src/api.rs](crates/powersharp-render/src/api.rs#L213):213 | block | the caller passes null or a live context. |
| [crates/powersharp-render/src/api.rs](crates/powersharp-render/src/api.rs#L216):216 | block | the handles are null or handles of this library (the ABI contract). |
| [crates/powersharp-render/src/api.rs](crates/powersharp-render/src/api.rs#L225):225 | block | the ABI contract of `render_page`: live handles, readable structs, a target whose pixels the call owns. |
| [crates/powersharp-render/src/api.rs](crates/powersharp-render/src/api.rs#L234):234 | function | The arguments are as `powersharp_render.h` asks for `render_island`. |
| [crates/powersharp-render/src/api.rs](crates/powersharp-render/src/api.rs#L243):243 | block | the caller passes null or a live context. |
| [crates/powersharp-render/src/api.rs](crates/powersharp-render/src/api.rs#L246):246 | block | the handles are null or handles of this library (the ABI contract). |
| [crates/powersharp-render/src/api.rs](crates/powersharp-render/src/api.rs#L255):255 | block | the ABI contract of `render_island`: live handles, readable structs, a target whose pixels the call owns. |
| [crates/powersharp-render/src/api.rs](crates/powersharp-render/src/api.rs#L263):263 | function | The arguments are as `powersharp_render.h` asks for `resample`. |
| [crates/powersharp-render/src/api.rs](crates/powersharp-render/src/api.rs#L270):270 | block | the caller passes null or a live context. |
| [crates/powersharp-render/src/api.rs](crates/powersharp-render/src/api.rs#L273):273 | block | the ABI contract of `resample`: a live handle, readable descriptions, pixels that the call may use. |
| [crates/powersharp-render/src/api.rs](crates/powersharp-render/src/api.rs#L281):281 | function | The arguments are as `powersharp_render.h` asks for `blur`. |
| [crates/powersharp-render/src/api.rs](crates/powersharp-render/src/api.rs#L288):288 | block | the caller passes null or a live context. |
| [crates/powersharp-render/src/api.rs](crates/powersharp-render/src/api.rs#L291):291 | block | the ABI contract of `blur`: a live handle, a readable description, pixels that the call owns. |
| [crates/powersharp-render/src/api.rs](crates/powersharp-render/src/api.rs#L300):300 | function | The arguments are as `powersharp_render.h` asks for `last_error`. |
| [crates/powersharp-render/src/api.rs](crates/powersharp-render/src/api.rs#L306):306 | block | the caller passes null or a live context, and null or `capacity` writable bytes (the ABI contract). |
| [crates/powersharp-render/src/api.rs](crates/powersharp-render/src/api.rs#L315):315 | function | `sink` must be null, the pointer that a `get_glyph_outline` got from a context that is still live, or a pointer that [`handles::kind_of`] may read, and the call must come from the thread that got it. |
| [crates/powersharp-render/src/api.rs](crates/powersharp-render/src/api.rs#L317):317 | block | the contract of `kind_of` is part of this function's contract. |
| [crates/powersharp-render/src/api.rs](crates/powersharp-render/src/api.rs#L321):321 | block | the sink lives as long as its context (this function's contract), and only shared references to it exist. |
| [crates/powersharp-render/src/api.rs](crates/powersharp-render/src/api.rs#L328):328 | function | The arguments are as `powersharp_render.h` asks for `path_sink_move`. |
| [crates/powersharp-render/src/api.rs](crates/powersharp-render/src/api.rs#L330):330 | block | the ABI contract of the path-sink functions. |
| [crates/powersharp-render/src/api.rs](crates/powersharp-render/src/api.rs#L337):337 | function | The arguments are as `powersharp_render.h` asks for `path_sink_line`. |
| [crates/powersharp-render/src/api.rs](crates/powersharp-render/src/api.rs#L339):339 | block | the ABI contract of the path-sink functions. |
| [crates/powersharp-render/src/api.rs](crates/powersharp-render/src/api.rs#L346):346 | function | The arguments are as `powersharp_render.h` asks for `path_sink_quad`. |
| [crates/powersharp-render/src/api.rs](crates/powersharp-render/src/api.rs#L348):348 | block | the ABI contract of the path-sink functions. |
| [crates/powersharp-render/src/api.rs](crates/powersharp-render/src/api.rs#L355):355 | function | The arguments are as `powersharp_render.h` asks for `path_sink_cubic`. |
| [crates/powersharp-render/src/api.rs](crates/powersharp-render/src/api.rs#L365):365 | block | the ABI contract of the path-sink functions. |
| [crates/powersharp-render/src/api.rs](crates/powersharp-render/src/api.rs#L372):372 | function | The arguments are as `powersharp_render.h` asks for `path_sink_close`. |
| [crates/powersharp-render/src/api.rs](crates/powersharp-render/src/api.rs#L374):374 | block | the ABI contract of the path-sink functions. |
| [crates/powersharp-render/src/api.rs](crates/powersharp-render/src/api.rs#L394):394 | block | `out` is a valid, aligned local pointer. |
| [crates/powersharp-render/src/callbacks.rs](crates/powersharp-render/src/callbacks.rs#L38):38 | function | `T` must be a `repr(C)` struct whose first field is the `u32` size and that is valid for every bit pattern that the caller may pass; `pointer` must be null or valid for the read of as many bytes as its `size` field states. |
| [crates/powersharp-render/src/callbacks.rs](crates/powersharp-render/src/callbacks.rs#L46):46 | block | not null and aligned; the caller guarantees that the leading `u32` is readable. |
| [crates/powersharp-render/src/callbacks.rs](crates/powersharp-render/src/callbacks.rs#L54):54 | block | the struct states at least the size of `T`, which the caller guarantees to be readable. |
| [crates/powersharp-render/src/callbacks.rs](crates/powersharp-render/src/callbacks.rs#L79):79 | function | `callbacks` must be null or valid for the read of as many bytes as its `size` states. Its functions must follow the contract of the ABI header, and `cancel_flag` must be null or readable, for as long as the result is used. |
| [crates/powersharp-render/src/callbacks.rs](crates/powersharp-render/src/callbacks.rs#L82):82 | block | the contract of `read_sized` is part of this function's contract; every field accepts any bit pattern that a C caller can store in it. |
| [crates/powersharp-render/src/callbacks.rs](crates/powersharp-render/src/callbacks.rs#L105):105 | block | `read` checked the alignment, and its contract keeps the flag null or readable while `self` is used. |
| [crates/powersharp-render/src/callbacks.rs](crates/powersharp-render/src/callbacks.rs#L117):117 | block | the function is one that the caller supplied for this call. The sink is only read through the pointer; what changes in it are cells. |
| [crates/powersharp-render/src/callbacks.rs](crates/powersharp-render/src/callbacks.rs#L176):176 | block | the function is one that the caller supplied for this call, and `desc` is a valid out pointer. |
| [crates/powersharp-render/src/callbacks.rs](crates/powersharp-render/src/callbacks.rs#L201):201 | block | the description passed `describe_image`, and the ABI contract of `get_image` keeps its pixels readable until `release_image`, which only the drop of `self` calls. |
| [crates/powersharp-render/src/callbacks.rs](crates/powersharp-render/src/callbacks.rs#L221):221 | block | `get_image` delivered this image and it is released once; no view of it outlives the table. |
| [crates/powersharp-render/src/context.rs](crates/powersharp-render/src/context.rs#L137):137 | item | `sink`, `glyphs`, `scratch` and `pool` are the only fields that are not `Sync`. They are reached through `InUse` alone, of which one exists at a time (`in_use`) and which stays on its thread; the swap and the store of the flag order the accesses of one holder before those of the next. The functions of the path sink are called on the thread of the callback, which is that of the holder (the ABI contract). |
| [crates/powersharp-render/src/context.rs](crates/powersharp-render/src/context.rs#L174):174 | block | only `parts` gives a mutable reference, and it borrows `self` mutably, so none exists now. |
| [crates/powersharp-render/src/context.rs](crates/powersharp-render/src/context.rs#L181):181 | block | `self` is the only access to the cache (see the `Sync` implementation) and is borrowed mutably. |
| [crates/powersharp-render/src/context.rs](crates/powersharp-render/src/context.rs#L190):190 | block | as for `parts`; the three are different fields. |
| [crates/powersharp-render/src/context.rs](crates/powersharp-render/src/context.rs#L202):202 | block | as for `parts`. |
| [crates/powersharp-render/src/context.rs](crates/powersharp-render/src/context.rs#L274):274 | function | `ctx` must satisfy [`handles::context_ref`]. |
| [crates/powersharp-render/src/context.rs](crates/powersharp-render/src/context.rs#L276):276 | block | the contract of `context_ref` is that of this function. |
| [crates/powersharp-render/src/context.rs](crates/powersharp-render/src/context.rs#L361):361 | block | `self.tag` is a valid, aligned, exclusively borrowed `u64`. |
| [crates/powersharp-render/src/context.rs](crates/powersharp-render/src/context.rs#L377):377 | function | `options` must be null or point to a struct whose `size` field is readable and, when `size` is at least the 1.0 size, whose first `size_of::<PsContextOptions>()` bytes are readable. |
| [crates/powersharp-render/src/context.rs](crates/powersharp-render/src/context.rs#L389):389 | block | `options` is not null and aligned for its `u32`, and the caller guarantees that `size` is readable. Reading the one field first means a short struct is never read past its end. |
| [crates/powersharp-render/src/context.rs](crates/powersharp-render/src/context.rs#L397):397 | block | `size` is at least the 1.0 size, so the caller guarantees the 1.0 fields are readable; bytes after them, which a later minor version may define, are not touched. The read asks for no alignment. |
| [crates/powersharp-render/src/context.rs](crates/powersharp-render/src/context.rs#L409):409 | function | `options` must satisfy the contract of the private `read_options`: null, or a struct whose `size` field is readable and whose first 1.0-size bytes are readable when `size` is at least the 1.0 size; `out` must be null or valid for the write of one pointer. |
| [crates/powersharp-render/src/context.rs](crates/powersharp-render/src/context.rs#L417):417 | block | `out` is not null and the caller guarantees it is valid and aligned for one pointer write. |
| [crates/powersharp-render/src/context.rs](crates/powersharp-render/src/context.rs#L419):419 | block | the contract of `read_options` is part of this function's contract. |
| [crates/powersharp-render/src/context.rs](crates/powersharp-render/src/context.rs#L425):425 | block | as for the first write. |
| [crates/powersharp-render/src/context.rs](crates/powersharp-render/src/context.rs#L437):437 | function | `ctx` must be null, a pointer returned by [`create`] that was not destroyed yet and that no other thread uses, or a pointer that [`handles::kind_of`] may read. |
| [crates/powersharp-render/src/context.rs](crates/powersharp-render/src/context.rs#L439):439 | block | the contract of `kind_of` is part of this function's contract. |
| [crates/powersharp-render/src/context.rs](crates/powersharp-render/src/context.rs#L443):443 | block | the tag says that `ctx` is a live context. |
| [crates/powersharp-render/src/context.rs](crates/powersharp-render/src/context.rs#L449):449 | block | the tag says `ctx` is a live context made by `create`, which the caller owns and no one else uses. |
| [crates/powersharp-render/src/context.rs](crates/powersharp-render/src/context.rs#L487):487 | block | valid options and out; the context is destroyed once. |
| [crates/powersharp-render/src/context.rs](crates/powersharp-render/src/context.rs#L518):518 | block | valid options and out; the context is used by one call at a time and destroyed once. |
| [crates/powersharp-render/src/display_list.rs](crates/powersharp-render/src/display_list.rs#L65):65 | block | `self.tag` is a valid, aligned, exclusively borrowed `u64`. |
| [crates/powersharp-render/src/display_list.rs](crates/powersharp-render/src/display_list.rs#L106):106 | function | `ctx` must satisfy [`context::acquire`]; `data` must be null or valid for reads of `length` bytes (the check `length <= isize::MAX` comes first); `out` must be null or valid for the write of one pointer. |
| [crates/powersharp-render/src/display_list.rs](crates/powersharp-render/src/display_list.rs#L116):116 | block | `out` is not null and the caller guarantees it is valid and aligned for one pointer write. |
| [crates/powersharp-render/src/display_list.rs](crates/powersharp-render/src/display_list.rs#L118):118 | block | the contract of `acquire` is part of this function's contract. |
| [crates/powersharp-render/src/display_list.rs](crates/powersharp-render/src/display_list.rs#L129):129 | block | `data` is not null, `length <= isize::MAX`, and the caller guarantees `length` readable bytes for the call. |
| [crates/powersharp-render/src/display_list.rs](crates/powersharp-render/src/display_list.rs#L152):152 | block | as for the first write. |
| [crates/powersharp-render/src/display_list.rs](crates/powersharp-render/src/display_list.rs#L162):162 | function | `list` must be null, a pointer returned by [`load`] that was not released yet and that no context is using, or a pointer that [`handles::kind_of`] may read. |
| [crates/powersharp-render/src/display_list.rs](crates/powersharp-render/src/display_list.rs#L164):164 | block | the contract of `kind_of` is part of this function's contract. |
| [crates/powersharp-render/src/display_list.rs](crates/powersharp-render/src/display_list.rs#L168):168 | block | the tag says `list` is a live display list made by `load`, which the caller owns. |
| [crates/powersharp-render/src/ffi.rs](crates/powersharp-render/src/ffi.rs#L47):47 | function | `ctx` must be null, point to a live [`PsContext`] that stays valid for `'a`, or satisfy [`crate::handles::kind_of`]. A call of another thread may be using the context. |
| [crates/powersharp-render/src/ffi.rs](crates/powersharp-render/src/ffi.rs#L49):49 | block | the contract of `context_ref` is part of this function's contract. |
| [crates/powersharp-render/src/ffi.rs](crates/powersharp-render/src/ffi.rs#L64):64 | function | `ctx` must satisfy [`error_slot`]; `buffer` must be null or valid for writes of `capacity` bytes. |
| [crates/powersharp-render/src/ffi.rs](crates/powersharp-render/src/ffi.rs#L66):66 | block | `ctx` is null or a live context, which is the contract of this function. |
| [crates/powersharp-render/src/ffi.rs](crates/powersharp-render/src/ffi.rs#L69):69 | block | `buffer` is null or valid for `capacity` bytes, which is the contract of this function. |
| [crates/powersharp-render/src/ffi.rs](crates/powersharp-render/src/ffi.rs#L72):72 | block | as above. |
| [crates/powersharp-render/src/ffi.rs](crates/powersharp-render/src/ffi.rs#L81):81 | function | `buffer` must be null or valid for writes of `capacity` bytes. |
| [crates/powersharp-render/src/ffi.rs](crates/powersharp-render/src/ffi.rs#L94):94 | block | `buffer` is not null and `capacity` is at least 1, so the first byte is writable. |
| [crates/powersharp-render/src/ffi.rs](crates/powersharp-render/src/ffi.rs#L99):99 | block | `head` has `count <= capacity - 1` readable bytes; `buffer` is valid for `capacity` bytes and cannot overlap the message, which lives in Rust-owned memory. The NUL goes to offset `count < capacity`, still inside the buffer. |
| [crates/powersharp-render/src/handles.rs](crates/powersharp-render/src/handles.rs#L75):75 | function | `handle` must be null or point to at least eight readable bytes. Every handle of this library qualifies, and so does any other object of at least that size; a pointer to a block that was freed is the caller's bug (see the module comment). |
| [crates/powersharp-render/src/handles.rs](crates/powersharp-render/src/handles.rs#L84):84 | block | `tag` is not null and aligned, and the caller guarantees eight readable bytes. |
| [crates/powersharp-render/src/handles.rs](crates/powersharp-render/src/handles.rs#L99):99 | function | `ctx` must satisfy [`kind_of`]; when it is a live context it must stay valid for `'a`. Other threads may use it at the same time: [`crate::context::acquire`] keeps their calls apart. |
| [crates/powersharp-render/src/handles.rs](crates/powersharp-render/src/handles.rs#L101):101 | block | the contract of this function is that of `kind_of`. |
| [crates/powersharp-render/src/handles.rs](crates/powersharp-render/src/handles.rs#L103):103 | block | the tag says this is a live context and the caller guarantees it stays valid for `'a`. |
| [crates/powersharp-render/src/handles.rs](crates/powersharp-render/src/handles.rs#L117):117 | function | `list` must satisfy [`kind_of`]; when it is a live display list it must stay valid for `'a`. |
| [crates/powersharp-render/src/handles.rs](crates/powersharp-render/src/handles.rs#L119):119 | block | the contract of this function is that of `kind_of`. |
| [crates/powersharp-render/src/handles.rs](crates/powersharp-render/src/handles.rs#L121):121 | block | the tag says this is a live display list and the caller guarantees it stays valid for `'a`. |
| [crates/powersharp-render/src/handles.rs](crates/powersharp-render/src/handles.rs#L139):139 | block | the layout has a non-zero size (checked above). |
| [crates/powersharp-render/src/handles.rs](crates/powersharp-render/src/handles.rs#L144):144 | block | `block` is not null and was allocated for exactly `Layout::new::<T>()`, so it is valid and aligned for `T`. |
| [crates/powersharp-render/src/handles.rs](crates/powersharp-render/src/handles.rs#L153):153 | function | `block` must come from [`allocate`] for the same `T` and must not be used afterwards. |
| [crates/powersharp-render/src/handles.rs](crates/powersharp-render/src/handles.rs#L155):155 | block | `Box<T>` frees with `Layout::new::<T>()` from the global allocator, which is what `allocate` used. |
| [crates/powersharp-render/src/handles.rs](crates/powersharp-render/src/handles.rs#L171):171 | block | every pointer is to a live object of at least eight bytes. |
| [crates/powersharp-render/src/handles.rs](crates/powersharp-render/src/handles.rs#L185):185 | block | offset 1 is misaligned for `u64`, so `kind_of` returns before it reads. |
| [crates/powersharp-render/src/handles.rs](crates/powersharp-render/src/handles.rs#L199):199 | block | both objects are alive on the stack. |
| [crates/powersharp-render/src/handles.rs](crates/powersharp-render/src/handles.rs#L211):211 | block | the pointers are to live stack objects or null. |
| [crates/powersharp-render/src/handles.rs](crates/powersharp-render/src/handles.rs#L226):226 | block | `block` was just allocated and is freed once. |
| [crates/powersharp-render/src/kernels.rs](crates/powersharp-render/src/kernels.rs#L32):32 | function | `ctx` must satisfy [`context::acquire`]. `source` and `target` must be null or valid for the reads of [`surface::read_image_desc`] and [`surface::read_surface_desc`]; their pixels must satisfy [`surface::image_ref`] and [`surface::surface_mut`], where memory that both describe is refused before it is used. |
| [crates/powersharp-render/src/kernels.rs](crates/powersharp-render/src/kernels.rs#L40):40 | block | part of this function's contract. |
| [crates/powersharp-render/src/kernels.rs](crates/powersharp-render/src/kernels.rs#L43):43 | block | as above, for the two descriptions. |
| [crates/powersharp-render/src/kernels.rs](crates/powersharp-render/src/kernels.rs#L71):71 | block | both descriptions passed the checks, their memory is valid by this function's contract, and it does not overlap. |
| [crates/powersharp-render/src/kernels.rs](crates/powersharp-render/src/kernels.rs#L98):98 | function | `ctx` must satisfy [`context::acquire`]. `image` must be null or valid for the read of [`surface::read_surface_desc`], and its pixels must satisfy [`surface::surface_mut`]. |
| [crates/powersharp-render/src/kernels.rs](crates/powersharp-render/src/kernels.rs#L106):106 | block | part of this function's contract. |
| [crates/powersharp-render/src/kernels.rs](crates/powersharp-render/src/kernels.rs#L109):109 | block | as above, for the description. |
| [crates/powersharp-render/src/kernels.rs](crates/powersharp-render/src/kernels.rs#L122):122 | block | the description passed the checks, and the memory contract is part of this function's contract. |
| [crates/powersharp-render/src/render.rs](crates/powersharp-render/src/render.rs#L130):130 | function | The handles of `arguments` must satisfy [`handles::kind_of`], and stay live during the call. `params`, `callbacks`, `target` and `result` must be null or valid for the reads of [`read_sized`], [`Callbacks::read`] and [`surface::read_surface_desc`], and `result` for a write too; the pixels of the target must satisfy [`surface::surface_mut`]. |
| [crates/powersharp-render/src/render.rs](crates/powersharp-render/src/render.rs#L137):137 | block | part of this function's contract; the struct consists of numbers. |
| [crates/powersharp-render/src/render.rs](crates/powersharp-render/src/render.rs#L153):153 | block | the contract of `render` is part of this function's contract. |
| [crates/powersharp-render/src/render.rs](crates/powersharp-render/src/render.rs#L166):166 | function | As for [`render_page`]. |
| [crates/powersharp-render/src/render.rs](crates/powersharp-render/src/render.rs#L173):173 | block | part of this function's contract; the struct consists of numbers. |
| [crates/powersharp-render/src/render.rs](crates/powersharp-render/src/render.rs#L185):185 | block | the contract of `render` is part of this function's contract. |
| [crates/powersharp-render/src/render.rs](crates/powersharp-render/src/render.rs#L226):226 | function | As for [`render_page`], without `params`. |
| [crates/powersharp-render/src/render.rs](crates/powersharp-render/src/render.rs#L233):233 | block | the contract of `acquire` is part of this function's contract. |
| [crates/powersharp-render/src/render.rs](crates/powersharp-render/src/render.rs#L236):236 | block | as above, for `list_ref`. |
| [crates/powersharp-render/src/render.rs](crates/powersharp-render/src/render.rs#L239):239 | block | the target is null or readable (this function's contract). |
| [crates/powersharp-render/src/render.rs](crates/powersharp-render/src/render.rs#L245):245 | block | the description passed the checks above; the memory contract is part of this function's contract. The view ends with this function: no pointer into the caller's memory survives it (FR-NAT-025). |
| [crates/powersharp-render/src/render.rs](crates/powersharp-render/src/render.rs#L255):255 | block | part of this function's contract; the copy does not outlive the call. |
| [crates/powersharp-render/src/render.rs](crates/powersharp-render/src/render.rs#L259):259 | block | part of this function's contract. |
| [crates/powersharp-render/src/render.rs](crates/powersharp-render/src/render.rs#L261):261 | block | the struct is not null, aligned and as large as this version of it. |
| [crates/powersharp-render/src/render.rs](crates/powersharp-render/src/render.rs#L333):333 | block | as above. |
| [crates/powersharp-render/src/surface.rs](crates/powersharp-render/src/surface.rs#L104):104 | function | Unless the surface has no pixels, `desc.pixels` must be valid for reads and writes of the extent that [`describe_surface`] reports, for `'a` (the duration of the call), and nothing else may access those bytes meanwhile. |
| [crates/powersharp-render/src/surface.rs](crates/powersharp-render/src/surface.rs#L107):107 | block | the validation above passed; the memory contract is part of this function's contract. |
| [crates/powersharp-render/src/surface.rs](crates/powersharp-render/src/surface.rs#L121):121 | function | Unless the image has no pixels, `desc.pixels` must be valid for reads of the extent that [`describe_image`] reports, for `'a` (until the image is released), and nothing may write to those bytes meanwhile. |
| [crates/powersharp-render/src/surface.rs](crates/powersharp-render/src/surface.rs#L124):124 | block | the validation above passed; the memory contract is part of this function's contract. |
| [crates/powersharp-render/src/surface.rs](crates/powersharp-render/src/surface.rs#L137):137 | function | `target` must be null or valid for the read of one [`PsSurfaceDesc`]. |
| [crates/powersharp-render/src/surface.rs](crates/powersharp-render/src/surface.rs#L150):150 | block | not null and aligned, and the caller guarantees the read. |
| [crates/powersharp-render/src/surface.rs](crates/powersharp-render/src/surface.rs#L162):162 | function | `image` must be null or valid for the read of one [`PsImageDesc`]. |
| [crates/powersharp-render/src/surface.rs](crates/powersharp-render/src/surface.rs#L172):172 | block | not null and aligned, and the caller guarantees the read. |
| [crates/powersharp-render/src/version.rs](crates/powersharp-render/src/version.rs#L56):56 | block | `version_ptr` returns a pointer into a `'static` string that ends with exactly one NUL byte. |

## ps-compose

| Where | What | Why it is sound |
|---|---|---|
| [crates/ps-compose/src/pool.rs](crates/ps-compose/src/pool.rs#L32):32 | item | the function is `Sync`, so it may be called from any thread; `Pool::run` keeps it alive while a thread can reach it. |
| [crates/ps-compose/src/pool.rs](crates/ps-compose/src/pool.rs#L99):99 | block | `take` counted the number as active, and `Pool::run`, which borrows the function, does not return before `_active` is dropped. |
| [crates/ps-compose/src/pool.rs](crates/ps-compose/src/pool.rs#L207):207 | block | the types differ in the lifetime only. The pointer is used while the job exists, and `Running` ends the job before this function returns. |

## ps-raster

| Where | What | Why it is sound |
|---|---|---|
| [crates/ps-raster/src/cancel.rs](crates/ps-raster/src/cancel.rs#L41):41 | function | `flag` must be null, or aligned and readable for `'a`. While `'a` lasts, other threads may write it only with stores that do not tear, such as a store to a `volatile int32_t`. |
| [crates/ps-raster/src/cancel.rs](crates/ps-raster/src/cancel.rs#L47):47 | block | not null, and aligned and readable for `'a` by the contract; `AtomicI32` has the layout of `i32`, and only relaxed loads are made through the reference. |
| [crates/ps-raster/src/surface.rs](crates/ps-raster/src/surface.rs#L164):164 | function | Unless the surface is empty, `pixels` must be valid for reads and writes of [`SurfaceGeometry::extent`] bytes for `'a`, and no other reference may access those bytes during `'a`. |
| [crates/ps-raster/src/surface.rs](crates/ps-raster/src/surface.rs#L183):183 | block | `pixels` is not null, `extent <= isize::MAX` (checked by the geometry), u8 has alignment 1, and the caller guarantees `extent` valid, exclusively borrowed bytes for `'a`. This is the only place a target pointer becomes a slice. |
| [crates/ps-raster/src/surface.rs](crates/ps-raster/src/surface.rs#L322):322 | function | Unless the image is empty, `pixels` must be valid for reads of [`SurfaceGeometry::extent`] bytes for `'a`, and nothing may write to those bytes during `'a`. |
| [crates/ps-raster/src/surface.rs](crates/ps-raster/src/surface.rs#L341):341 | block | `pixels` is not null, `extent <= isize::MAX` (checked by the geometry), u8 has alignment 1, and the caller guarantees `extent` valid bytes that nobody writes for `'a`. This is the only place an image pointer becomes a slice. |

## ps-simd

| Where | What | Why it is sound |
|---|---|---|
| [crates/ps-simd/src/aarch64/blend.rs](crates/ps-simd/src/aarch64/blend.rs#L99):99 | block | NEON is there: the only caller is `blend`, which has the feature. |
| [crates/ps-simd/src/aarch64/mod.rs](crates/ps-simd/src/aarch64/mod.rs#L25):25 | block | the function needs NEON. The table with this wrapper is private to the crate, and `Kernels::of` gives it only after `detect::features` found NEON on this CPU. |
| [crates/ps-simd/src/aarch64/mod.rs](crates/ps-simd/src/aarch64/mod.rs#L69):69 | block | the reference is valid for reads of the whole array, which is as long as the register, and the instruction needs the alignment of an item only. |
| [crates/ps-simd/src/aarch64/mod.rs](crates/ps-simd/src/aarch64/mod.rs#L76):76 | block | as for the load; the reference is valid for writes and exclusive. |
| [crates/ps-simd/src/x86/mod.rs](crates/ps-simd/src/x86/mod.rs#L19):19 | block | the reference is valid for reads of the whole array, which is as long as what the instruction reads, and the instruction needs no alignment. |
| [crates/ps-simd/src/x86/mod.rs](crates/ps-simd/src/x86/mod.rs#L26):26 | block | as for the load; the reference is valid for writes and exclusive. |
| [crates/ps-simd/src/x86/mod.rs](crates/ps-simd/src/x86/mod.rs#L37):37 | block | the function needs the instruction set of this module. The table with this wrapper is private to the crate, and `Kernels::of` gives it only after `detect::features` found that instruction set on this CPU. |
