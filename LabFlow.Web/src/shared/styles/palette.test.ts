import { describe, expect, it } from 'vitest'
import { contrast, contrastPairs, darkPalette, lightPalette, type Palette } from './palette'
import themeCss from './theme.css?raw'

const darkStart = themeCss.indexOf('@media screen and (prefers-color-scheme: dark)')
const lightCss = themeCss.slice(0, darkStart)
const darkCss = themeCss.slice(darkStart, themeCss.indexOf('@media print'))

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

  it.each([
    ['light', lightPalette, lightCss],
    ['dark', darkPalette, darkCss],
  ] as [string, Palette, string][])('theme.css declares exactly the %s palette', (_, palette, css) => {
    expect(darkStart).toBeGreaterThan(0)
    expect(declared(css)).toEqual(palette)
  })

  it.each([
    ['light', lightPalette],
    ['dark', darkPalette],
  ] as [string, Palette][])('every text/background pair of the %s palette has a contrast of at least 4.5:1', (_, palette) => {
    const failing = contrastPairs
      .map(([text, background]) => ({ text, background, ratio: contrast(palette[text], palette[background]) }))
      .filter((p) => p.ratio < 4.5)
    expect(failing).toEqual([])
  })
})
