<script setup lang="ts">
/**
 * `TWidgetLineChart` - reusable line chart widget.
 *
 * Wraps `useEcharts` so consumers can drop a small line/area chart into
 * any Workbench cell with just data. Reactively re-renders on prop
 * changes and redraws in the active theme mode (light/dark).
 *
 * Two kinds of x axis:
 * - `category` (default): `categories` names the points, each series'
 *   `data` holds one number per category.
 * - `time`: each series' `data` holds `[time, value]` points (a timestamp in
 *   ms, an ISO string or a `Date`); the axis spaces them by time and labels
 *   itself (hours within a day, days within a month), so gaps in a metric
 *   show as gaps rather than as evenly spaced points.
 *
 * Series take their colour from the theme (`--tnzi-admin-chart-1` … `-8`,
 * the primary colour first), re-read on every redraw; `palette` replaces it
 * with colours or CSS variables (`'var(--tnzi-success)'`, `'#0ea5e9'`).
 */
import { computed, watch } from 'vue'
import { useEcharts } from '../../headless/useEcharts'
import { resolveChartPalette } from '../../headless/chart-colors'
import type { EChartsOption } from 'echarts'

/** A point on a time axis: `[time, value]`; `null` leaves a gap. */
export type LineChartTimePoint = [time: number | string | Date, value: number | null]

export interface LineChartSeries {
  name: string
  /** Category axis: one value per category. Time axis: `[time, value]` points. */
  data: (number | null)[] | LineChartTimePoint[]
  /** This series' colour (a colour or a CSS variable); otherwise the palette's next. */
  color?: string
}

interface Props {
  /** Category axis labels. Unused on a time axis. */
  categories?: string[]
  series: LineChartSeries[]
  /** `category` (default) or `time`. */
  xAxisType?: 'category' | 'time'
  /** Body height in pixels. Default 240. */
  height?: number
  /** Show area fill below the line. Default `true`. */
  area?: boolean
  /** Smooth (spline) lines. Default `true`. */
  smooth?: boolean
  /** Line colours (colours or CSS variables), cycling per series. Default: the theme's chart palette. */
  palette?: string[]
  /** Formats values on the y axis and in the tooltip (`v => v + '%'`). */
  valueFormatter?: (value: number) => string
  /** Lower bound of the y axis (`0` for a percentage). Default: fitted to the data. */
  yMin?: number
  /** Upper bound of the y axis (`100` for a percentage). */
  yMax?: number
}

const props = withDefaults(defineProps<Props>(), {
  categories: () => [],
  xAxisType: 'category',
  height: 240,
  area: true,
  smooth: true,
  palette: undefined,
  valueFormatter: undefined,
  yMin: undefined,
  yMax: undefined,
})

const heightStyle = computed(() => ({ height: `${props.height}px` }))

const { containerRef, setOption } = useEcharts({
  optionFactory: (mode) => buildOption(mode),
})

function formatValue(value: unknown): string {
  if (typeof value !== 'number' || !Number.isFinite(value)) return '-'
  return props.valueFormatter ? props.valueFormatter(value) : String(value)
}

function buildOption(mode: 'light' | 'dark'): EChartsOption {
  const textColor = mode === 'dark' ? '#d6d6d6' : '#444'
  const gridLine = mode === 'dark' ? '#3a3a3a' : '#eee'
  const el = containerRef.value
  const palette = resolveChartPalette(el, props.palette)
  const isTime = props.xAxisType === 'time'
  return {
    backgroundColor: 'transparent',
    color: palette.length ? palette : undefined,
    grid: { left: 8, right: 16, top: 28, bottom: 8, containLabel: true },
    tooltip: {
      trigger: 'axis',
      valueFormatter: (value) => formatValue(Array.isArray(value) ? value[1] : value),
    },
    legend: { right: 0, top: 0, textStyle: { color: textColor } },
    xAxis: isTime
      ? {
          type: 'time',
          axisLabel: { color: textColor, hideOverlap: true },
          axisLine: { lineStyle: { color: gridLine } },
          splitLine: { show: false },
        }
      : {
          type: 'category',
          data: props.categories,
          axisLabel: { color: textColor },
          axisLine: { lineStyle: { color: gridLine } },
        },
    yAxis: {
      type: 'value',
      min: props.yMin,
      max: props.yMax,
      axisLabel: {
        color: textColor,
        formatter: props.valueFormatter ? (value: number) => props.valueFormatter!(value) : undefined,
      },
      splitLine: { lineStyle: { color: gridLine } },
    },
    series: props.series.map((s) => {
      const color = s.color ? resolveChartPalette(el, [s.color])[0] : undefined
      return {
        name: s.name,
        data: s.data as never,
        type: 'line' as const,
        smooth: props.smooth,
        // Many points on a time axis read as a line, not as a row of dots.
        showSymbol: !isTime,
        symbolSize: 6,
        connectNulls: false,
        lineStyle: { width: 2 },
        areaStyle: props.area ? { opacity: 0.12 } : undefined,
        ...(color ? { color } : {}),
      }
    }),
  }
}

// Re-render when reactive props change. useEcharts internally watches the
// theme mode only, so explicit setOption() keeps the chart in sync with
// reactive data without relying on a deep-watch on series arrays.
watch(
  () => [props.categories, props.series, props.xAxisType, props.area, props.smooth, props.palette, props.yMin, props.yMax, props.valueFormatter],
  () => setOption(true),
  { deep: true },
)
</script>

<template>
  <div ref="containerRef" class="t-widget-line-chart" :style="heightStyle" />
</template>

<style scoped>
.t-widget-line-chart {
  width: 100%;
}
</style>
