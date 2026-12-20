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
  'color-primary': '#0f766e',
  'color-primary-hover': '#115e59',
  'color-primary-soft': '#ccfbf1',
  'color-on-primary': '#ffffff',
  'color-accent': '#0369a1',
  'color-bg': '#f4f7f9',
  'color-surface': '#ffffff',
  'color-border': '#d8e1e8',
  'color-text': '#12212f',
  'color-text-muted': '#52606d',
  'color-success': '#166534',
  'color-success-soft': '#dcfce7',
  'color-warning': '#92400e',
  'color-warning-soft': '#fef3c7',
  'color-info': '#075985',
  'color-info-soft': '#e0f2fe',
  'color-danger': '#991b1b',
  'color-danger-soft': '#fee2e2',
  'color-neutral': '#374151',
  'color-neutral-soft': '#e5e7eb',
}

export const darkPalette: Palette = {
  'color-primary': '#2dd4bf',
  'color-primary-hover': '#5eead4',
  'color-primary-soft': '#134e4a',
  'color-on-primary': '#04211e',
  'color-accent': '#7dd3fc',
  'color-bg': '#0b1720',
  'color-surface': '#12212f',
  'color-border': '#2a3b4c',
  'color-text': '#e6edf3',
  'color-text-muted': '#a3b3c2',
  'color-success': '#86efac',
  'color-success-soft': '#14321f',
  'color-warning': '#fcd34d',
  'color-warning-soft': '#3a2a0a',
  'color-info': '#7dd3fc',
  'color-info-soft': '#0c2a3d',
  'color-danger': '#fca5a5',
  'color-danger-soft': '#3b1414',
  'color-neutral': '#d1d5db',
  'color-neutral-soft': '#2b3440',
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
