<script lang="ts">
  import { app } from '../stores/app.svelte';
  import { fadeOnly } from '../util/motion';
  import { backdrop, grain, gradient, panoramaUrl } from '../util/art';

  let { mode = 'page' }: { mode?: 'home' | 'instance' | 'page' | 'intro' } = $props();

  const current = $derived.by(() => {
    if (app.route.page === 'instance' && app.route.id) {
      return app.instances.find((i) => i.id === app.route.id) ?? null;
    }
    const last = app.ui?.lastInstance;
    return (last ? app.instances.find((i) => i.id === last) : null) ?? app.instances[0] ?? null;
  });

  const panorama = $derived(app.settings?.appearance.versionPanorama ?? true);

  const decoded = new Set<string>();
  $effect(() => {
    if (!panorama) {
      return;
    }
    for (const i of app.instances) {
      const url = i.bannerUrl || i.gradientOnly ? null : panoramaUrl(i.minecraftVersion, i.panoramaView ?? 0);
      if (!url || decoded.has(url)) {
        continue;
      }
      decoded.add(url);
      const img = new Image();
      img.src = url;
      img.decode?.().catch(() => {});
    }
  });
  const motion = $derived(app.settings?.appearance.stageMotion ?? true);

  const accent = $derived(app.settings?.appearance.accent ?? null);
  const introBg = $derived(
    accent
      ? `radial-gradient(70% 80% at 18% 22%, color-mix(in srgb, ${accent.from} 62%, transparent), transparent 70%), ` +
          `radial-gradient(65% 75% at 86% 82%, color-mix(in srgb, ${accent.to} 58%, transparent), transparent 70%), ` +
          `linear-gradient(${accent.angle}deg, color-mix(in srgb, ${accent.from} 30%, #08090b), color-mix(in srgb, ${accent.to} 24%, #08090b))`
      : gradient('axoclient')
  );

  const bg = $derived(mode === 'intro' ? introBg : (app.stageOverride ?? (current ? backdrop(current, panorama) : gradient('axoclient'))));
</script>

<div class="stage {mode}" class:still={!motion} aria-hidden="true">
  {#key bg}
    <div class="bg" style="background-image: {bg}" in:fadeOnly={{ duration: 600 }} out:fadeOnly={{ duration: 600 }}></div>
  {/key}
  <div class="shade"></div>
  <div class="grain" style="background-image: url('{grain()}')"></div>
  <div class="vignette"></div>
</div>

<style>
  .stage {
    position: absolute;
    inset: 0;
    z-index: 0;
    overflow: hidden;
    background: var(--bg);
    pointer-events: none;
  }
  .bg {
    position: absolute;
    inset: 0;
    background-size: cover;
    background-position: center 80%;
    animation: stage-kb 60s ease-in-out infinite alternate;
    will-change: transform;
  }
  .shade {
    position: absolute;
    inset: 0;
    background:
      linear-gradient(90deg, rgba(8, 9, 11, 0.9) 0%, rgba(8, 9, 11, 0.55) 42%, rgba(8, 9, 11, 0.1) 72%),
      linear-gradient(0deg, rgba(8, 9, 11, 0.97) 0%, rgba(8, 9, 11, 0.3) 40%, transparent 60%),
      linear-gradient(180deg, rgba(8, 9, 11, 0.7) 0%, transparent 16%);
    transition: background var(--dur-slow) ease;
  }
  .page .shade {
    background: linear-gradient(180deg, rgba(8, 9, 11, 0.78) 0%, rgba(8, 9, 11, 0.93) 34%, rgba(8, 9, 11, 0.97) 100%);
  }
  .instance .shade {
    background:
      linear-gradient(90deg, rgba(8, 9, 11, 0.6) 0%, rgba(8, 9, 11, 0.15) 55%, transparent 100%),
      linear-gradient(180deg, rgba(8, 9, 11, 0.45) 0%, rgba(8, 9, 11, 0.05) 12%, rgba(8, 9, 11, 0.35) 27%, rgba(8, 9, 11, 0.9) 42%, rgba(8, 9, 11, 0.97) 100%);
  }
  .intro .shade {
    background: radial-gradient(ellipse at 50% 50%, rgba(8, 9, 11, 0.55) 0%, rgba(8, 9, 11, 0.25) 60%, rgba(8, 9, 11, 0.5) 100%);
  }
  .intro .bg {
    background-position: center;
  }
  .grain {
    position: absolute;
    inset: 0;
    opacity: 0.045;
    background-size: 160px 160px;
  }
  .vignette {
    position: absolute;
    inset: 0;
    background: radial-gradient(ellipse at 40% 45%, transparent 55%, rgba(0, 0, 0, 0.45) 100%);
  }
  .still .bg {
    animation: none;
  }
  @media (prefers-reduced-motion: reduce) {
    .bg {
      animation: none;
    }
  }
</style>
