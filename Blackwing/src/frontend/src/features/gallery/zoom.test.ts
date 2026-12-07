import { describe, expect, it } from 'vitest'

import {
  clampZoom,
  fitSize,
  maxScale,
  unzoomed,
  wheelFactor,
  wheelPixels,
  zoomAt,
} from './zoom'

const frame = { width: 1000, height: 500 }
const fitted = { width: 1000, height: 500 }

describe('zoom geometry', () => {
  it('fits the image inside the frame without enlarging it', () => {
    expect(fitSize({ width: 2048, height: 1024 }, frame)).toEqual({
      width: 1000,
      height: 500,
    })
    expect(fitSize({ width: 400, height: 300 }, frame)).toEqual({
      width: 400,
      height: 300,
    })
  })

  it('lets the zoom reach twice the original pixels, at least 4×', () => {
    expect(maxScale(fitted, 6000)).toBe(12)
    expect(maxScale(fitted, 1200)).toBe(4)
    expect(maxScale(fitted, null)).toBe(4)
  })

  it('keeps the point under the cursor where it is', () => {
    const point = { x: 300, y: -100 }
    const zoomed = zoomAt(unzoomed, 2, point, fitted, frame, 4)
    // The image point under the cursor was 300 / 1 from the centre; at 2× it
    // must still land on 300 from the frame centre.
    expect(zoomed).toEqual({ scale: 2, x: -300, y: 100 })
    expect(zoomed.x + 2 * 300).toBe(point.x)
  })

  it('bounds the scale and the offset', () => {
    expect(zoomAt(unzoomed, 10, { x: 0, y: 0 }, fitted, frame, 4).scale).toBe(4)
    expect(
      zoomAt({ scale: 2, x: 100, y: 0 }, 0.5, { x: 0, y: 0 }, fitted, frame, 4),
    ).toBe(unzoomed)
    // At 2× the image is 2000 × 1000: it may move 500 and 250 each way.
    expect(clampZoom({ scale: 2, x: 900, y: -900 }, fitted, frame)).toEqual({
      scale: 2,
      x: 500,
      y: -250,
    })
    // A narrow image never moves sideways while it still fits.
    expect(
      clampZoom({ scale: 1.5, x: 80, y: 0 }, { width: 400, height: 500 }, frame).x,
    ).toBe(0)
  })

  it('turns wheel movement into a scale factor', () => {
    expect(wheelPixels({ deltaY: 3, deltaMode: 1 })).toBe(48)
    expect(wheelFactor(-100)).toBeCloseTo(1.25)
    expect(wheelFactor(100)).toBeCloseTo(0.8)
  })
})
