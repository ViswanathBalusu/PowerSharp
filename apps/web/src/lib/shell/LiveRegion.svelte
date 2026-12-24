<script lang="ts">
  import { announcer } from './announcer.svelte';
</script>

<div class="unseen" role="status" aria-live="polite" aria-atomic="true" data-testid="live-region">{announcer.text}</div>
