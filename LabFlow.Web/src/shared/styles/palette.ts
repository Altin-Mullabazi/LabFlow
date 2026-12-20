/**
 * The colours of the LabFlow theme: the single source of the values that theme.css declares as CSS variables.
 * palette.test.ts checks that theme.css has exactly these values and that every text/background pair has a contrast
 * of at least 4.5:1. Change a colour here and in theme.css together.
 */
export interface Palette {
  'color-primary': string
  'color-primary-hover': string
  'color-primary-soft': string
  'color-on-primary': string
  'color-accent': string
  'color-bg': string
  'color-surface': string
  'color-border': string
  'color-text': string
  'color-text-muted': string
  'color-success': string
  'color-success-soft': string
  'color-warning': string
  'color-warning-soft': string
  'color-info': string
  'color-info-soft': string
  'color-danger': string
  'color-danger-soft': string
  'color-neutral': string
  'color-neutral-soft': string
}

export const lightPalette: Palette = {
  'color-primary': '#0b5cad',
  'color-primary-hover': '#084a8d',
  'color-primary-soft': '#e8f1fb',
  'color-on-primary': '#ffffff',
  'color-accent': '#0b5cad',
  'color-bg': '#f4f6f9',
  'color-surface': '#ffffff',
  'color-border': '#d5dde6',
  'color-text': '#17212b',
  'color-text-muted': '#566474',
  'color-success': '#1b6e3c',
  'color-success-soft': '#e5f4ea',
  'color-warning': '#8a5a00',
  'color-warning-soft': '#fdf3da',
  'color-info': '#0b5cad',
  'color-info-soft': '#e8f1fb',
  'color-danger': '#a3262a',
  'color-danger-soft': '#fbe9ea',
  'color-neutral': '#4b5866',
  'color-neutral-soft': '#edf0f4',
}

type Key = keyof Palette

/** Text colour on background colour: every pair the components use. */
export const contrastPairs: [text: Key, background: Key][] = [
  ['color-text', 'color-bg'],
  ['color-text', 'color-surface'],
  ['color-text-muted', 'color-bg'],
  ['color-text-muted', 'color-surface'],
  ['color-primary', 'color-surface'],
  ['color-primary', 'color-bg'],
  ['color-primary', 'color-primary-soft'],
  ['color-text', 'color-primary-soft'],
  ['color-on-primary', 'color-primary'],
  ['color-on-primary', 'color-primary-hover'],
  ['color-accent', 'color-surface'],
  ['color-accent', 'color-bg'],
  ['color-success', 'color-success-soft'],
  ['color-warning', 'color-warning-soft'],
  ['color-info', 'color-info-soft'],
  ['color-danger', 'color-danger-soft'],
  ['color-neutral', 'color-neutral-soft'],
  ['color-danger', 'color-surface'],
  ['color-success', 'color-surface'],
]

function channel(value: number): number {
  const c = value / 255
  return c <= 0.03928 ? c / 12.92 : ((c + 0.055) / 1.055) ** 2.4
}

/** WCAG relative luminance of a #rrggbb colour. */
export function luminance(hex: string): number {
  const n = Number.parseInt(hex.slice(1), 16)
  return 0.2126 * channel((n >> 16) & 255) + 0.7152 * channel((n >> 8) & 255) + 0.0722 * channel(n & 255)
}

/** WCAG contrast ratio of two #rrggbb colours (1 to 21). */
export function contrast(a: string, b: string): number {
  const [hi, lo] = [luminance(a), luminance(b)].sort((x, y) => y - x)
  return (hi + 0.05) / (lo + 0.05)
}
