/**
 * Pure zoom / pan geometry for the viewer. The image box is centred in the
 * frame and transformed with `translate(x, y) scale(scale)` around its centre,
 * so a point `u` of the box (from its centre) shows at `(x, y) + scale · u`
 * from the frame centre.
 */

export interface Size {
  width: number
  height: number
}

export interface ZoomState {
  scale: number
  x: number
  y: number
}

export const unzoomed: ZoomState = { scale: 1, x: 0, y: 0 }

/** Wheel and key steps multiply the scale by this. */
export const zoomStep = 1.25
/** Zoom always reaches at least this far. */
const minimumMaxScale = 4

/** The image fitted inside the frame, never enlarged past its own size. */
export function fitSize(image: Size, frame: Size): Size {
  const ratio = Math.min(1, frame.width / image.width, frame.height / image.height)
  return { width: image.width * ratio, height: image.height * ratio }
}

/**
 * How far the zoom may go: twice the original's own pixels (so its detail can
 * be inspected), and never less than {@link minimumMaxScale}.
 */
export function maxScale(fitted: Size, originalWidth: number | null): number {
  const native = originalWidth === null ? 1 : originalWidth / fitted.width
  return Math.max(minimumMaxScale, native * 2)
}

/** Keeps the scaled image covering the frame where it is larger than it. */
export function clampZoom(state: ZoomState, fitted: Size, frame: Size): ZoomState {
  const limitX = Math.max(0, (fitted.width * state.scale - frame.width) / 2)
  const limitY = Math.max(0, (fitted.height * state.scale - frame.height) / 2)
  return {
    scale: state.scale,
    x: Math.min(limitX, Math.max(-limitX, state.x)),
    y: Math.min(limitY, Math.max(-limitY, state.y)),
  }
}

/**
 * Zooms to `scale` (bounded by 1 and `max`) keeping the image point under
 * `point` (from the frame centre) where it is.
 */
export function zoomAt(
  state: ZoomState,
  scale: number,
  point: { x: number; y: number },
  fitted: Size,
  frame: Size,
  max: number,
): ZoomState {
  const next = Math.min(max, Math.max(1, scale))
  if (next === 1) return unzoomed
  const ratio = next / state.scale
  return clampZoom(
    {
      scale: next,
      x: point.x - ratio * (point.x - state.x),
      y: point.y - ratio * (point.y - state.y),
    },
    fitted,
    frame,
  )
}

/** The wheel's vertical travel in pixels, whatever unit the device reports. */
export function wheelPixels(event: Pick<WheelEvent, 'deltaY' | 'deltaMode'>): number {
  if (event.deltaMode === 1) return event.deltaY * 16
  if (event.deltaMode === 2) return event.deltaY * 400
  return event.deltaY
}

/** Scale factor for a wheel movement: one notch (≈100 px) is one step. */
export function wheelFactor(pixels: number): number {
  return zoomStep ** (-pixels / 100)
}
