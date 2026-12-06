import i18n from 'i18next'
import { initReactI18next } from 'react-i18next'

import { accounts } from '@/features/accounts/i18n'
import { auth } from '@/features/auth/i18n'
import { gallery } from '@/features/gallery/i18n'
import { launcher } from '@/features/launcher/i18n'
import { profile } from '@/features/profile/i18n'
import { queue } from '@/features/queue/i18n'
import { tags } from '@/features/tags/i18n'
import { upload } from '@/features/upload/i18n'

import { platform } from './resources'

export const fallbackLanguage = 'en-GB'

/** One namespace per feature; `platform` holds the shell and shared strings. */
export const resources = {
  [fallbackLanguage]: {
    platform,
    auth,
    launcher,
    accounts,
    profile,
    upload,
    queue,
    tags,
    gallery,
  },
} as const

void i18n.use(initReactI18next).init({
  lng: fallbackLanguage,
  fallbackLng: fallbackLanguage,
  supportedLngs: [fallbackLanguage],
  defaultNS: 'platform',
  ns: Object.keys(resources[fallbackLanguage]),
  resources,
  interpolation: { escapeValue: false },
  returnNull: false,
})

export { i18n }
