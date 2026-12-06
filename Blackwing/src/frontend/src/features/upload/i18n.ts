export const upload = {
  eyebrow: 'Blackwing',
  title: 'Upload images',
  dropzone: {
    title: 'Drop up to {{count}} images here',
    titleActive: 'Release to add the images',
    body: 'JPG, PNG or WebP, up to 50 MB each. Originals are kept exactly as they are. Each image waits in the processing queue until you tag it.',
    choose: 'Choose images',
    overflow_one: '{{count}} file was not added: a batch holds up to {{max}} images.',
    overflow_other:
      '{{count}} files were not added: a batch holds up to {{max}} images.',
  },
  batch: {
    label: 'Current batch',
    uploading: 'Uploading {{done}} of {{total}}',
    processing: 'Processing {{count}} on the server',
    done: 'Batch finished',
    eta: 'About {{time}} left · you can keep working',
    etaUnknown: 'Estimating time left · you can keep working',
    keepWorking: 'Processing continues on the server; you can keep working',
    summary:
      '{{uploaded}} uploaded · {{failed}} failed · {{waiting}} waiting · {{total}} in this batch',
    retryAll: 'Retry failed',
    clear: 'Clear finished',
    empty: 'Images you add appear here with their progress.',
  },
  status: {
    waiting: 'Waiting',
    uploading: 'Uploading · {{percent}}%',
    uploadFailed: 'Upload failed — {{reason}}',
    rejected: 'Not uploaded — {{reason}}',
    processing: 'Processing…',
    queued: 'In the queue',
    processingFailed: 'Processing failed — {{reason}}',
  },
  errors: {
    tooLarge: 'larger than 50 MB',
    unsupported: 'not a JPG, PNG or WebP image',
    invalid: 'the server refused the file',
    connection: 'connection lost',
    server: 'server error',
    processingUnknown: 'the image could not be processed',
  },
  retry: 'Retry',
  retryFile: 'Retry {{name}}',
  ready: {
    eyebrow: 'Ready to tag',
    body: '{{batch}} from this batch and {{earlier}} from earlier. New ones join the end of the queue as they finish processing.',
    bodyIdle:
      'Images waiting in the queue. New uploads join its end as they finish processing.',
    processing: '{{count}} still processing',
    failed: '{{count}} could not be processed',
    start: 'Start tagging',
    startSoon: 'The tagging queue arrives in the next update.',
    unavailable: 'The queue size is not available right now.',
  },
  tips: {
    title: 'While it uploads',
    progress:
      'The progress stays in the top bar on every screen, so you can leave this page.',
    duplicates:
      'Possible duplicates are flagged in the queue, where you can discard them.',
    order:
      'Images are ordered by capture date when the file has one, otherwise by upload time.',
    leaving: 'Closing or reloading the tab stops files that have not been sent yet.',
  },
  indicator: {
    uploading: 'Uploading {{done}} of {{total}}',
    processing: 'Processing {{count}}',
    open: 'Open uploads',
  },
  time: {
    seconds: '{{count}} s',
    minutes_one: '{{count}} minute',
    minutes_other: '{{count}} minutes',
    hours_one: '{{count}} hour',
    hours_other: '{{count}} hours',
  },
} as const
