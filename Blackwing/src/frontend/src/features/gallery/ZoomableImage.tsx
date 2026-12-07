import { useCallback, useEffect, useLayoutEffect, useRef, useState } from 'react'
import type { PointerEvent as ReactPointerEvent, MouseEvent } from 'react'

import { previewUrl } from '@/features/queue/api'

import { originalUrl } from './api'
import {
  clampZoom,
  fitSize,
  maxScale,
  unzoomed,
  wheelFactor,
  wheelPixels,
  zoomAt,
  zoomStep,
  type Size,
  type ZoomState,
} from './zoom'

interface ZoomableImageProps {
  imageId: string
  alt: string
  /** The original's width in pixels, when known: it bounds the zoom. */
  originalWidth: number | null
  /** Whether the zoom keys (+ − 0) answer; off while a dialog is open. */
  keysActive: boolean
}

interface Drag {
  pointerId: number
  startX: number
  startY: number
  fromX: number
  fromY: number
}

function isTyping(target: EventTarget | null): boolean {
  return (
    target instanceof HTMLElement &&
    (target.isContentEditable ||
      ['INPUT', 'TEXTAREA', 'SELECT'].includes(target.tagName))
  )
}

/**
 * The viewer image with wheel zoom (towards the cursor), drag to pan when it
 * outgrows the frame, double click to toggle, and + − 0 keys. The preview is
 * shown first; the first zoom loads the original on top of it, which takes over
 * once decoded. Remount it (key) per image so every image starts unzoomed.
 */
export function ZoomableImage({
  imageId,
  alt,
  originalWidth,
  keysActive,
}: ZoomableImageProps) {
  const frameRef = useRef<HTMLDivElement>(null)
  const [frame, setFrame] = useState<Size | null>(null)
  const [natural, setNatural] = useState<Size | null>(null)
  const [zoom, setZoom] = useState<ZoomState>(unzoomed)
  const [wantOriginal, setWantOriginal] = useState(false)
  const [originalReady, setOriginalReady] = useState(false)
  const [drag, setDrag] = useState<Drag | null>(null)

  const fitted =
    natural !== null && frame !== null && frame.width > 0 && frame.height > 0
      ? fitSize(natural, frame)
      : null
  const max = fitted === null ? 1 : maxScale(fitted, originalWidth)
  // A smaller frame (window, editing layout) may leave the stored offset out of
  // bounds: what is shown is always pulled back in.
  const shown =
    fitted === null || frame === null ? zoom : clampZoom(zoom, fitted, frame)
  const zoomed = shown.scale > 1

  // The frame's size follows the window and the editing layout.
  useLayoutEffect(() => {
    const element = frameRef.current
    if (element === null) return
    const measure = () =>
      setFrame({ width: element.clientWidth, height: element.clientHeight })
    measure()
    if (typeof ResizeObserver === 'undefined') return
    const observer = new ResizeObserver(measure)
    observer.observe(element)
    return () => observer.disconnect()
  }, [])

  /** Multiplies the scale by `factor` around `point` (from the frame centre). */
  const zoomBy = useCallback(
    (factor: number, point: { x: number; y: number } = { x: 0, y: 0 }) => {
      if (fitted === null || frame === null) return
      setZoom((current) => {
        const from = clampZoom(current, fitted, frame)
        return zoomAt(from, from.scale * factor, point, fitted, frame, max)
      })
      if (factor > 1) setWantOriginal(true)
    },
    [fitted, frame, max],
  )

  const pointFrom = useCallback((clientX: number, clientY: number) => {
    const rect = frameRef.current?.getBoundingClientRect()
    if (rect === undefined) return { x: 0, y: 0 }
    return {
      x: clientX - rect.left - rect.width / 2,
      y: clientY - rect.top - rect.height / 2,
    }
  }, [])

  // React's wheel listener is passive: the page would scroll as well.
  useEffect(() => {
    const element = frameRef.current
    if (element === null) return
    function onWheel(event: WheelEvent) {
      if (event.ctrlKey && event.deltaY === 0) return
      event.preventDefault()
      zoomBy(wheelFactor(wheelPixels(event)), pointFrom(event.clientX, event.clientY))
    }
    element.addEventListener('wheel', onWheel, { passive: false })
    return () => element.removeEventListener('wheel', onWheel)
  }, [pointFrom, zoomBy])

  // + − 0 (REQUIREMENTS 9).
  useEffect(() => {
    if (!keysActive) return
    function onKeyDown(event: KeyboardEvent) {
      if (event.defaultPrevented || event.ctrlKey || event.altKey || event.metaKey)
        return
      if (isTyping(event.target)) return
      switch (event.key) {
        case '+':
        case '=':
          event.preventDefault()
          zoomBy(zoomStep)
          break
        case '-':
          event.preventDefault()
          zoomBy(1 / zoomStep)
          break
        case '0':
          event.preventDefault()
          setZoom(unzoomed)
          break
        default:
          break
      }
    }
    window.addEventListener('keydown', onKeyDown)
    return () => window.removeEventListener('keydown', onKeyDown)
  }, [keysActive, zoomBy])

  const onPointerDown = (event: ReactPointerEvent<HTMLDivElement>) => {
    if (!zoomed || event.button !== 0) return
    event.preventDefault()
    event.currentTarget.setPointerCapture(event.pointerId)
    setDrag({
      pointerId: event.pointerId,
      startX: event.clientX,
      startY: event.clientY,
      fromX: shown.x,
      fromY: shown.y,
    })
  }
  const onPointerMove = (event: ReactPointerEvent<HTMLDivElement>) => {
    if (drag === null || event.pointerId !== drag.pointerId) return
    if (fitted === null || frame === null) return
    setZoom((current) =>
      clampZoom(
        {
          scale: current.scale,
          x: drag.fromX + event.clientX - drag.startX,
          y: drag.fromY + event.clientY - drag.startY,
        },
        fitted,
        frame,
      ),
    )
  }
  const endDrag = (event: ReactPointerEvent<HTMLDivElement>) => {
    if (drag === null || event.pointerId !== drag.pointerId) return
    setDrag(null)
  }
  const onDoubleClick = (event: MouseEvent<HTMLDivElement>) => {
    if (zoomed) setZoom(unzoomed)
    else zoomBy(zoomStep ** 4, pointFrom(event.clientX, event.clientY))
  }

  const onPreviewLoad = (image: HTMLImageElement) => {
    if (image.naturalWidth > 0 && image.naturalHeight > 0)
      setNatural({ width: image.naturalWidth, height: image.naturalHeight })
  }
  // A cached preview may be complete before React attaches onLoad.
  const previewRef = useCallback((image: HTMLImageElement | null) => {
    if (image?.complete) onPreviewLoad(image)
  }, [])

  return (
    <div
      ref={frameRef}
      className={[
        'bw-zoom',
        zoomed ? 'bw-zoom--zoomed' : '',
        drag !== null ? 'bw-zoom--dragging' : '',
      ]
        .filter(Boolean)
        .join(' ')}
      data-zoom={shown.scale.toFixed(2)}
      onPointerDown={onPointerDown}
      onPointerMove={onPointerMove}
      onPointerUp={endDrag}
      onPointerCancel={endDrag}
      onDoubleClick={onDoubleClick}
    >
      <div
        className={[
          'bw-zoom__content',
          fitted === null ? 'bw-zoom__content--measuring' : '',
        ]
          .filter(Boolean)
          .join(' ')}
        style={
          fitted === null
            ? undefined
            : {
                width: fitted.width,
                height: fitted.height,
                transform: zoomed
                  ? `translate(${shown.x}px, ${shown.y}px) scale(${shown.scale})`
                  : undefined,
              }
        }
      >
        <img
          ref={previewRef}
          className="bw-zoom__preview"
          src={previewUrl(imageId)}
          alt={alt}
          draggable={false}
          onLoad={(event) => onPreviewLoad(event.currentTarget)}
        />
        {wantOriginal && (
          <img
            className={[
              'bw-zoom__original',
              originalReady ? 'bw-zoom__original--ready' : '',
            ]
              .filter(Boolean)
              .join(' ')}
            src={originalUrl(imageId)}
            alt=""
            aria-hidden="true"
            draggable={false}
            onLoad={() => setOriginalReady(true)}
          />
        )}
      </div>
    </div>
  )
}
