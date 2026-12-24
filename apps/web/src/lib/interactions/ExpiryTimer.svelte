<script lang="ts">
  import { t } from '../i18n/t';

  let { expiresAt, onexpired }: { expiresAt: string; onexpired: () => void } = $props();

  let now = $state(Date.now());
  const left = $derived(Math.max(0, Math.ceil((Date.parse(expiresAt) - now) / 1000)));
  const words = $derived(left === 0 ? t('expiry.over') : left < 60 ? t('expiry.seconds', { seconds: left }) : t('expiry.minutes', { minutes: Math.floor(left / 60) }));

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
<p class="unseen" role="status">{left > 0 && left < 120 ? t('expiry.soon') : ''}</p>

<style>
  .soon {
    color: var(--danger);
    font-weight: 600;
  }
</style>
