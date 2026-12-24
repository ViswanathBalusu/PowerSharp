<script lang="ts">
  let { expiresAt, onexpired }: { expiresAt: string; onexpired: () => void } = $props();

  let now = $state(Date.now());
  const left = $derived(Math.max(0, Math.ceil((Date.parse(expiresAt) - now) / 1000)));
  const words = $derived(left === 0 ? 'The time to answer is over' : left < 60 ? `${left} s left to answer` : `${Math.floor(left / 60)} min left to answer`);

  $effect(() => {
    const timer = setInterval(() => (now = Date.now()), 1000);
    return () => clearInterval(timer);
  });

  $effect(() => {
    if (left === 0) onexpired();
  });
</script>

<p class="hint" class:soon={left < 120} data-testid="expiry">{words}</p>
<!-- Said once when it gets late, and not each second. -->
<p class="unseen" role="status">{left > 0 && left < 120 ? 'Less than two minutes are left to answer.' : ''}</p>

<style>
  .soon {
    color: var(--danger);
    font-weight: 600;
  }
</style>
