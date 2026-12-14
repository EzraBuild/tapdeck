<script lang="ts">
  interface Props {
    rows: string[];
    label: string;
  }

  let { rows, label }: Props = $props();
  const size = $derived(rows.length);
  // One path for all dark modules: crisp at any size, cheap to draw.
  const path = $derived(
    rows
      .map((row, y) =>
        Array.from(row)
          .map((cell, x) => (cell === '1' ? `M${x} ${y}h1v1h-1z` : ''))
          .join(''),
      )
      .join(''),
  );
</script>

<!-- QR codes scan best dark on light, so the code always sits on white, in both themes. -->
<svg
  class="qr"
  viewBox={`-4 -4 ${size + 8} ${size + 8}`}
  role="img"
  aria-label={label}
  shape-rendering="crispEdges"
>
  <rect x="-4" y="-4" width={size + 8} height={size + 8} fill="#ffffff" />
  <path d={path} fill="#050505" />
</svg>

<style>
  .qr {
    display: block;
    width: 100%;
    height: auto;
  }
</style>
