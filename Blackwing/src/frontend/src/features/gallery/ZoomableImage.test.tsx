import { act, fireEvent, render, screen } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import { ZoomableImage } from './ZoomableImage'

// jsdom has no layout: give the frame and the preview a size.
function stubLayout() {
  vi.spyOn(HTMLElement.prototype, 'clientWidth', 'get').mockReturnValue(1000)
  vi.spyOn(HTMLElement.prototype, 'clientHeight', 'get').mockReturnValue(500)
  vi.spyOn(HTMLElement.prototype, 'getBoundingClientRect').mockReturnValue({
    left: 0,
    top: 0,
    width: 1000,
    height: 500,
    right: 1000,
    bottom: 500,
    x: 0,
    y: 0,
    toJSON: () => ({}),
  })
  vi.spyOn(HTMLImageElement.prototype, 'naturalWidth', 'get').mockReturnValue(2048)
  vi.spyOn(HTMLImageElement.prototype, 'naturalHeight', 'get').mockReturnValue(1024)
  HTMLElement.prototype.setPointerCapture = vi.fn()
}

function renderImage() {
  render(
    <ZoomableImage imageId="img1" alt="beach.jpg" originalWidth={6000} keysActive />,
  )
  const preview = screen.getByRole('img', { name: 'beach.jpg' })
  fireEvent.load(preview)
  const frame = preview.closest<HTMLElement>('.bw-zoom')
  if (frame === null) throw new Error('no frame')
  const content = preview.parentElement
  if (content === null) throw new Error('no content')
  return { preview, frame, content }
}

describe('ZoomableImage', () => {
  beforeEach(stubLayout)
  afterEach(() => vi.restoreAllMocks())

  it('fits the preview, zooms with the wheel and loads the original', () => {
    const { frame, content } = renderImage()
    expect(content.style.width).toBe('1000px')
    expect(content.style.height).toBe('500px')
    expect(frame.dataset.zoom).toBe('1.00')
    expect(frame.querySelector('.bw-zoom__original')).toBeNull()

    // One notch towards the centre: 1.25×, the original starts loading.
    fireEvent.wheel(frame, { deltaY: -100, clientX: 500, clientY: 250 })
    expect(frame.dataset.zoom).toBe('1.25')
    expect(content.style.transform).toBe('translate(0px, 0px) scale(1.25)')
    const original = frame.querySelector<HTMLImageElement>('.bw-zoom__original')
    expect(original?.getAttribute('src')).toBe('/api/images/img1/original')
    expect(original).not.toHaveClass('bw-zoom__original--ready')
    if (original !== null) fireEvent.load(original)
    expect(original).toHaveClass('bw-zoom__original--ready')

    // Zooming back out past 1× returns to the fitted image.
    fireEvent.wheel(frame, { deltaY: 300, clientX: 500, clientY: 250 })
    expect(frame.dataset.zoom).toBe('1.00')
    expect(content.style.transform).toBe('')
  })

  it('pans by dragging while zoomed, within the image bounds', () => {
    const { frame, content } = renderImage()
    // Dragging the fitted image does nothing.
    fireEvent.pointerDown(frame, {
      pointerId: 1,
      button: 0,
      clientX: 500,
      clientY: 250,
    })
    expect(frame).not.toHaveClass('bw-zoom--dragging')

    fireEvent.doubleClick(frame, { clientX: 500, clientY: 250 })
    expect(frame).toHaveClass('bw-zoom--zoomed')
    const scale = 1.25 ** 4
    expect(frame.dataset.zoom).toBe('2.44')

    fireEvent.pointerDown(frame, {
      pointerId: 1,
      button: 0,
      clientX: 500,
      clientY: 250,
    })
    expect(frame).toHaveClass('bw-zoom--dragging')
    fireEvent.pointerMove(frame, { pointerId: 1, clientX: 600, clientY: 230 })
    expect(content.style.transform).toBe(`translate(100px, -20px) scale(${scale})`)
    // Far past the edge: held at half the overflow.
    fireEvent.pointerMove(frame, { pointerId: 1, clientX: 9000, clientY: 250 })
    const limit = (1000 * scale - 1000) / 2
    expect(content.style.transform).toBe(`translate(${limit}px, 0px) scale(${scale})`)
    fireEvent.pointerUp(frame, { pointerId: 1 })
    expect(frame).not.toHaveClass('bw-zoom--dragging')

    // Double click again fits it back.
    fireEvent.doubleClick(frame, { clientX: 500, clientY: 250 })
    expect(frame.dataset.zoom).toBe('1.00')
  })

  it('answers + − 0', () => {
    const { frame } = renderImage()
    act(() => {
      window.dispatchEvent(new KeyboardEvent('keydown', { key: '+' }))
    })
    expect(frame.dataset.zoom).toBe('1.25')
    act(() => {
      window.dispatchEvent(new KeyboardEvent('keydown', { key: '+' }))
    })
    act(() => {
      window.dispatchEvent(new KeyboardEvent('keydown', { key: '-' }))
    })
    expect(frame.dataset.zoom).toBe('1.25')
    act(() => {
      window.dispatchEvent(new KeyboardEvent('keydown', { key: '0' }))
    })
    expect(frame.dataset.zoom).toBe('1.00')
  })
})
