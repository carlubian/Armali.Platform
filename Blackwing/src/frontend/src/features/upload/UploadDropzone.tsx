import { Upload } from 'lucide-react'
import { useId, useRef, useState, type DragEvent } from 'react'
import { useTranslation } from 'react-i18next'

import { Button } from '@/components/ui'

import { acceptedExtensions, acceptedTypes, maxBatchFiles } from './api'

interface UploadDropzoneProps {
  onFiles: (files: File[]) => void
}

/** Drag-and-drop area plus a file picker button. Folders are ignored. */
export function UploadDropzone({ onFiles }: UploadDropzoneProps) {
  const { t } = useTranslation('upload')
  const inputRef = useRef<HTMLInputElement>(null)
  const titleId = useId()
  const [isOver, setIsOver] = useState(false)

  function handleDrop(event: DragEvent<HTMLDivElement>) {
    event.preventDefault()
    setIsOver(false)
    const files = Array.from(event.dataTransfer.files).filter(
      (file) => file.size > 0 || file.type !== '',
    )
    if (files.length > 0) onFiles(files)
  }

  return (
    <div
      className="bw-dropzone"
      data-over={isOver || undefined}
      role="region"
      aria-labelledby={titleId}
      onDragEnter={(event) => {
        event.preventDefault()
        setIsOver(true)
      }}
      onDragOver={(event) => {
        event.preventDefault()
        event.dataTransfer.dropEffect = 'copy'
      }}
      onDragLeave={(event) => {
        if (!event.currentTarget.contains(event.relatedTarget as Node | null))
          setIsOver(false)
      }}
      onDrop={handleDrop}
    >
      <span className="bw-dropzone__icon" aria-hidden="true">
        <Upload size={28} />
      </span>
      <h2 id={titleId} className="bw-dropzone__title">
        {isOver
          ? t('dropzone.titleActive')
          : t('dropzone.title', { count: maxBatchFiles })}
      </h2>
      <p className="bw-dropzone__body">{t('dropzone.body')}</p>
      <Button onClick={() => inputRef.current?.click()}>{t('dropzone.choose')}</Button>
      <input
        ref={inputRef}
        type="file"
        hidden
        multiple
        accept={[...acceptedTypes, ...acceptedExtensions].join(',')}
        data-testid="upload-input"
        onChange={(event) => {
          const files = Array.from(event.target.files ?? [])
          event.target.value = ''
          if (files.length > 0) onFiles(files)
        }}
      />
    </div>
  )
}
