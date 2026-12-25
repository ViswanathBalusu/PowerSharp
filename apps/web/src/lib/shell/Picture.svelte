<script lang="ts">
  import { untrack } from 'svelte';
  import { BlobImage } from '../api/blobImage';
  import { toApiError, type ApiError } from '../api/problem';
  import { t } from '../i18n/t';
  import { getApp } from './context';

  // A raster image of the server. It is fetched with the token and shown through a blob: address (FR-AGT-414, FR-AGT-511).
  // What it shows has a subject, such as a slide. A picture of another subject is never shown under its name: until its own is there, the stand-in takes the place, when there is one.
  let {
    path,
    alt,
    aspect,
    lazy = false,
    brief = false,
    subject = '',
    standIn = null,
    onshown,
  }: {
    path: string | null;
    alt: string;
    aspect: number;
    lazy?: boolean;
    brief?: boolean;
    subject?: string;
    standIn?: string | null;
    onshown?: (url: string | null) => void;
  } = $props();

  const { api } = getApp();
  let drawn = $state.raw<{ url: string; subject: string } | null>(null);
  let asked = untrack(() => subject);
  let error = $state.raw<ApiError | null>(null);
  let isNear = $state(false);
  let frame = $state<HTMLElement>();
  const url = $derived(drawn?.subject === subject ? drawn.url : standIn);

  const image = new BlobImage(
    (from, signal) => api.picture(from, signal),
    (next) => {
      drawn = next === null ? null : { url: next, subject: asked };
      error = null;
      onshown?.(next);
    },
    (thrown) => (error = toApiError(thrown)),
  );

  $effect(() => {
    if (!lazy || frame === undefined) return;
    const observer = new IntersectionObserver((entries) => {
      if (entries.some((entry) => entry.isIntersecting)) {
        isNear = true;
        observer.disconnect();
      }
    }, { rootMargin: '300px' });
    observer.observe(frame);
    return () => observer.disconnect();
  });

  $effect(() => {
    const next = path;
    const of = subject;
    if (!lazy || isNear)
      untrack(() => {
        asked = of;
        image.show(next);
      });
  });

  $effect(() => () => image.dispose());
</script>

<span class="frame" bind:this={frame} style:aspect-ratio={aspect}>
  {#if url !== null}<img src={url} {alt} draggable="false" />{/if}
  {#if error !== null}
    <span class="error" class:over={url !== null}>
      <span>{brief ? t('picture.none') : error.message} <span class="code">{error.code}</span></span>
      {#if !brief}<button type="button" class="button" onclick={() => image.show(path)}>{t('action.tryAgain')}</button>{/if}
    </span>
  {/if}
</span>

<style>
  .frame {
    position: relative;
    display: block;
    inline-size: 100%;
    background: var(--sunken);
    overflow: hidden;
  }

  img {
    inline-size: 100%;
    block-size: 100%;
    object-fit: contain;
    user-select: none;
  }

  .error {
    position: absolute;
    inset: 0;
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    align-content: center;
    justify-content: center;
    gap: var(--space-2);
    padding: var(--space-1);
    color: var(--danger);
    font-size: var(--size-small);
    text-align: center;
  }

  .error.over {
    inset-block-start: auto;
    background: var(--danger-soft);
  }
</style>
