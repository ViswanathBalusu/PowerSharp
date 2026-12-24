<script lang="ts">
  import type { HitMap, Ref } from '../api/types';

  // Outlines over the picture. A light line lies beside a dark one, so one of them stands out on any slide, and the corners have handles, so the colour is not all that tells
  // (FR-AGT-405).
  let { map, selection, hovered }: { map: HitMap; selection: Ref[]; hovered: Ref | null } = $props();

  const chosen = $derived(map.entries.filter((entry) => selection.includes(entry.ref)));
  const pointed = $derived(map.entries.find((entry) => entry.ref === hovered && !selection.includes(entry.ref)));
  const box = (bounds: { x: number; y: number; width: number; height: number }) => ({
    left: `${(bounds.x / map.width) * 100}%`,
    top: `${(bounds.y / map.height) * 100}%`,
    width: `${(bounds.width / map.width) * 100}%`,
    height: `${(bounds.height / map.height) * 100}%`,
  });
</script>

<div class="overlay" aria-hidden="true">
  {#if pointed !== undefined}
    {@const { left, top, width, height } = box(pointed.bounds)}
    <div class="box hover" style:left style:top style:width style:height></div>
  {/if}
  {#each chosen as entry (entry.ref)}
    {@const { left, top, width, height } = box(entry.bounds)}
    <div class="box" data-testid="selected" data-ref={entry.ref} style:left style:top style:width style:height>
      <i></i><i></i><i></i><i></i>
    </div>
  {/each}
</div>

<style>
  .overlay {
    position: absolute;
    inset: 0;
    pointer-events: none;
  }

  /* The place on a slide is not text, so it goes by left and top in every writing direction. */
  .box {
    position: absolute;
    outline: 2px solid #ffffff;
    box-shadow:
      0 0 0 4px #101412,
      inset 0 0 0 1px #101412;
  }

  .hover {
    outline-width: 1px;
    box-shadow: 0 0 0 2px #101412;
  }

  i {
    position: absolute;
    inline-size: 9px;
    block-size: 9px;
    border: 2px solid #101412;
    background: #ffffff;
    translate: -50% -50%;
    left: 0;
    top: 0;
  }

  i:nth-child(2) {
    left: 100%;
  }

  i:nth-child(3) {
    top: 100%;
  }

  i:nth-child(4) {
    left: 100%;
    top: 100%;
  }
</style>
