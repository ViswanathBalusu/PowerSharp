<script lang="ts" module>
  // Drawn for this app on a grid of 20, with strokes in the colour of the text.
  const PATHS = {
    back: 'M12 4 6 10l6 6',
    next: 'M8 4l6 6-6 6',
    up: 'M4 12l6-6 6 6',
    down: 'M4 8l6 6 6-6',
    undo: 'M7 4 3.5 7.5 7 11M4 7.5h7.5a4.5 4.5 0 0 1 0 9H8',
    redo: 'M13 4l3.500 3.500L13 11M16 7.500H8.500a4.500 4.500 0 0 0 0 9H12',
    close: 'M5 5l10 10M15 5 5 15',
    plus: 'M10 4v12M4 10h12',
    minus: 'M4 10h12',
    attach: 'M15.500 9.500 10 15a3.500 3.500 0 0 1-5-5l6-6a2.300 2.300 0 0 1 3.300 3.300l-6 6a1.100 1.100 0 0 1-1.600-1.600L12 6.500',
    send: 'M10 16V4M5 9l5-5 5 5',
    stop: 'M6 6h8v8H6z',
    list: 'M4 6h12M4 10h12M4 14h8',
    fit: 'M4 8V4h4M12 4h4v4M16 12v4h-4M8 16H4v-4',
    download: 'M10 3v10M6 9l4 4 4-4M4 17h12',
    check: 'M4 10.500 8 14.500 16 6',
    alert: 'M10 5.500v5.500M10 14.200v.3',
    grip: 'M7.500 5v.1M12.500 5v.1M7.500 10v.1M12.500 10v.1M7.500 15v.1M12.500 15v.1',
    more: 'M5 10v.1M10 10v.1M15 10v.1',
    present: 'M3 4h14v9H3zM8 17h4M10 13v4',
    text: 'M5 5h10M10 5v11M8 16h4',
    copy: 'M7 7h9v9H7zM4 13V4h9',
    eye: 'M2.500 10S5 5 10 5s7.500 5 7.500 5-2.500 5-7.500 5-7.500-5-7.500-5zM10 8.500v3',
    eyeOff: 'M2.500 10S5 5 10 5s7.500 5 7.500 5-2.500 5-7.500 5-7.500-5-7.500-5zM4 16 16 4',
    trash: 'M4 6h12M8 6V4h4v2M6 6l.700 10.500h6.600L14 6',
  };
  // These point along the line of the text, so they turn with it.
  const TURNED: ReadonlySet<string> = new Set(['back', 'next', 'undo', 'redo']);
  export type IconName = keyof typeof PATHS;
</script>

<script lang="ts">
  let { name }: { name: IconName } = $props();
</script>

<svg class:turned={TURNED.has(name)} viewBox="0 0 20 20" width="20" height="20" fill="none" stroke="currentColor" stroke-width="1.6" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true" focusable="false">
  <path d={PATHS[name]} />
</svg>

<style>
  svg {
    flex: none;
  }

  .turned:dir(rtl) {
    scale: -1 1;
  }
</style>
