import { describe, expect, it } from 'vitest'
import { contrast, contrastPairs, lightPalette, type Palette } from './palette'
import themeCss from './theme.css?raw'


/** The --color-* declarations of a block of CSS. */
function declared(css: string): Record<string, string> {
  return Object.fromEntries([...css.matchAll(/--(color-[a-z-]+):\s*(#[0-9a-f]{6});/gi)].map((m) => [m[1], m[2].toLowerCase()]))
}

describe('palette', () => {
  it('computes WCAG contrast ratios', () => {
    expect(contrast('#000000', '#ffffff')).toBeCloseTo(21, 5)
    expect(contrast('#ffffff', '#ffffff')).toBeCloseTo(1, 5)
    expect(contrast('#767676', '#ffffff')).toBeCloseTo(4.54, 2)
  })

  it('theme.css declares exactly the light palette', () => {
    expect(themeCss).not.toContain('prefers-color-scheme: dark')
    expect(declared(themeCss)).toEqual(lightPalette)
  })

  it('every text/background pair has a contrast of at least 4.5:1', () => {
    const palette: Palette = lightPalette
    const failing = contrastPairs
      .map(([text, background]) => ({ text, background, ratio: contrast(palette[text], palette[background]) }))
      .filter((p) => p.ratio < 4.5)
    expect(failing).toEqual([])
  })
})
