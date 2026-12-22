//! The callbacks and the cancellation flag of one render call (spec 26 FR-NAT-021, FR-NAT-027, FR-NAT-029, FR-NAT-030;
//! T26.03.02).
//!
//! [`Callbacks::read`] copies and validates the caller's `PsCallbacks`: the struct is at least as large as that of ABI 1.0
//! and no function pointer is null. `cancel_flag` may be null, which means that the call cannot be cancelled.
//!
//! [`ImageTable`] owns the images of the call. It calls `get_image` once per request, on the thread that builds it, and its
//! drop calls `release_image` once for every image that `get_image` delivered, so an image is returned on every way out of
//! a render call: success, a later error, a callback that fails and cancellation. [`Callbacks`] holds the raw `user`
//! pointer, which makes both types neither `Send` nor `Sync`: no worker thread can call back.

use core::ffi::c_void;
use core::mem::size_of;
use core::ptr;

use ps_raster::ImageRef;

use crate::abi_types::{
    GetGlyphOutlineFn, GetImageFn, PS_OK, PsCallbacks, PsImageDesc, ReleaseImageFn,
};
use crate::cancel::Cancel;
use crate::error::Error;
use crate::path_sink::PsPathSink;
use crate::prefetch::ImageRequest;
use crate::surface;

/// Copies a struct that begins with its `size` (FR-NAT-021): a larger struct of a newer binding is accepted and only the
/// fields of this version are read.
///
/// # Errors
///
/// `PS_ERR_INVALID_ARGUMENT` when the pointer is null or misaligned, or `size` is below the size of `T`.
///
/// # Safety
///
/// `T` must be a `repr(C)` struct whose first field is the `u32` size and that is valid for every bit pattern that the
/// caller may pass; `pointer` must be null or valid for the read of as many bytes as its `size` field states.
pub(crate) unsafe fn read_sized<T: Copy>(what: &str, pointer: *const T) -> Result<T, Error> {
    if pointer.is_null() {
        return Err(Error::invalid_argument(format!("{what} is null")));
    }
    if !pointer.is_aligned() {
        return Err(Error::invalid_argument(format!("{what} is not aligned")));
    }
    // SAFETY: not null and aligned; the caller guarantees that the leading `u32` is readable.
    let size = unsafe { pointer.cast::<u32>().read() };
    if usize::try_from(size).is_ok_and(|size| size < size_of::<T>()) {
        return Err(Error::invalid_argument(format!(
            "{what}: size {size} is below {}",
            size_of::<T>()
        )));
    }
    // SAFETY: the struct states at least the size of `T`, which the caller guarantees to be readable.
    Ok(unsafe { pointer.read() })
}

/// The validated callbacks of one call.
#[derive(Debug, Clone, Copy)]
pub struct Callbacks {
    user: *mut c_void,
    get_image: GetImageFn,
    release_image: ReleaseImageFn,
    get_glyph_outline: GetGlyphOutlineFn,
    cancel_flag: *const i32,
}

impl Callbacks {
    /// Copies and validates the caller's struct.
    ///
    /// # Errors
    ///
    /// `PS_ERR_INVALID_ARGUMENT` when the pointer is null or misaligned, `size` is below that of ABI 1.0, a function pointer
    /// is null or `cancel_flag` is misaligned.
    ///
    /// # Safety
    ///
    /// `callbacks` must be null or valid for the read of as many bytes as its `size` states. Its functions must follow the
    /// contract of the ABI header, and `cancel_flag` must be null or readable, for as long as the result is used.
    pub unsafe fn read(what: &str, callbacks: *const PsCallbacks) -> Result<Self, Error> {
        // SAFETY: the contract of `read_sized` is part of this function's contract; every field accepts any bit pattern
        // that a C caller can store in it.
        let raw = unsafe { read_sized(&format!("{what}: callbacks"), callbacks) }?;
        let missing =
            |name: &str| Error::invalid_argument(format!("{what}: callbacks.{name} is null"));
        if !raw.cancel_flag.is_aligned() {
            return Err(Error::invalid_argument(format!(
                "{what}: callbacks.cancel_flag is not aligned"
            )));
        }
        Ok(Self {
            user: raw.user,
            get_image: raw.get_image.ok_or_else(|| missing("get_image"))?,
            release_image: raw.release_image.ok_or_else(|| missing("release_image"))?,
            get_glyph_outline: raw
                .get_glyph_outline
                .ok_or_else(|| missing("get_glyph_outline"))?,
            cancel_flag: raw.cancel_flag,
        })
    }

    /// The cancellation flag.
    #[must_use]
    pub const fn cancel(&self) -> Cancel<'_> {
        // SAFETY: `read` checked the alignment, and its contract keeps the flag null or readable while `self` is used.
        unsafe { Cancel::from_ptr(self.cancel_flag) }
    }

    /// Calls `get_glyph_outline` (FR-NAT-028), which writes into `sink`.
    ///
    /// # Errors
    ///
    /// `PS_ERR_CALLBACK` when it returns a status other than 0.
    pub fn deliver_glyph_outline(&self, outline: u32, sink: &PsPathSink) -> Result<(), Error> {
        let pointer = ptr::from_ref(sink).cast_mut();
        // SAFETY: the function is one that the caller supplied for this call. The sink is only read through the pointer;
        // what changes in it are cells.
        let status = unsafe { (self.get_glyph_outline)(self.user, outline, pointer) };
        if status == PS_OK {
            Ok(())
        } else {
            Err(Error::callback(format!(
                "get_glyph_outline returned status {status} for outline {outline}"
            )))
        }
    }
}

/// An image that `get_image` delivered.
#[derive(Debug, Clone, Copy)]
struct Fetched {
    request: ImageRequest,
    /// What `get_image` wrote; `release_image` gets it back unchanged.
    desc: PsImageDesc,
}

/// The images of one render call; dropping it releases them.
#[derive(Debug)]
pub struct ImageTable<'a> {
    callbacks: &'a Callbacks,
    images: Vec<Fetched>,
}

impl<'a> ImageTable<'a> {
    /// Calls `get_image` for each request, in their order, which must be ascending. The cancel flag is polled before and after each call.
    ///
    /// # Errors
    ///
    /// The images obtained so far are released, and the error is `PS_ERR_CALLBACK` when `get_image` returns a status other
    /// than 0, that of [`crate::surface`] when it returns 0 with a description that is not valid (that image is released
    /// too), `PS_ERR_CANCELLED` when the flag is set, or `PS_ERR_OUT_OF_MEMORY`.
    pub fn fetch(callbacks: &'a Callbacks, requests: &[ImageRequest]) -> Result<Self, Error> {
        let mut table = Self {
            callbacks,
            images: Vec::new(),
        };
        // The room is made first: once `get_image` has returned, nothing can fail before the image is in the table.
        table
            .images
            .try_reserve_exact(requests.len())
            .map_err(|_| Error::out_of_memory("could not allocate memory (image table)"))?;
        for &request in requests {
            callbacks.cancel().check()?;
            let mut desc = PsImageDesc {
                pixels: ptr::null(),
                width: 0,
                height: 0,
                stride: 0,
                format: 0,
            };
            let ImageRequest {
                image,
                width,
                height,
            } = request;
            // SAFETY: the function is one that the caller supplied for this call, and `desc` is a valid out pointer.
            let status = unsafe {
                (callbacks.get_image)(callbacks.user, image, width, height, &raw mut desc)
            };
            if status != PS_OK {
                return Err(Error::callback(format!(
                    "get_image returned status {status} for image {image} at {width} x {height}"
                )));
            }
            table.images.push(Fetched { request, desc });
            surface::describe_image("get_image", &desc)?;
            callbacks.cancel().check()?;
        }
        Ok(table)
    }

    /// The pixels of a request, whose size may differ from the requested one.
    #[must_use]
    pub fn get(&self, request: ImageRequest) -> Option<ImageRef<'_>> {
        let index = self
            .images
            .binary_search_by_key(&request, |fetched| fetched.request)
            .ok()?;
        let found = self.images.get(index)?;
        // SAFETY: the description passed `describe_image`, and the ABI contract of `get_image` keeps its pixels readable
        // until `release_image`, which only the drop of `self` calls.
        unsafe { surface::image_ref("get_image", &found.desc) }.ok()
    }

    /// The number of images.
    #[must_use]
    pub const fn len(&self) -> usize {
        self.images.len()
    }

    /// Whether the call has no image.
    #[must_use]
    pub const fn is_empty(&self) -> bool {
        self.images.is_empty()
    }
}

impl Drop for ImageTable<'_> {
    fn drop(&mut self) {
        for fetched in &self.images {
            // SAFETY: `get_image` delivered this image and it is released once; no view of it outlives the table.
            unsafe {
                (self.callbacks.release_image)(
                    self.callbacks.user,
                    fetched.request.image,
                    &raw const fetched.desc,
                );
            }
        }
    }
}
