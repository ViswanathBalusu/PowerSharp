<script lang="ts">
  import type { EmbeddedImage } from '../api/types';

  // A picture that came inside of an answer. Like every other one it is shown through a blob: address, and only when it is a raster image (FR-AGT-414, FR-AGT-511).
  let { image, alt }: { image: EmbeddedImage; alt: string } = $props();

  const RASTER = new Set(['image/png', 'image/jpeg', 'image/webp']);
  let url = $state.raw<string | null>(null);

  $effect(() => {
    if (!RASTER.has(image.mediaType)) return;
    const address = URL.createObjectURL(new Blob([Uint8Array.from(atob(image.data), (unit) => unit.charCodeAt(0))], { type: image.mediaType }));
    url = address;
    return () => URL.revokeObjectURL(address);
  });
</script>

{#if url !== null}<img src={url} {alt} style:aspect-ratio={image.width / image.height} draggable="false" />{/if}

<style>
  img {
    inline-size: 100%;
    box-shadow: 0 0 0 1px var(--line);
  }
</style>
