export const platform = {
  app: {
    name: 'Blackwing',
    suite: 'Armali',
  },
  common: {
    close: 'Close',
    cancel: 'Cancel',
    tryAgain: 'Try again',
    reload: 'Reload application',
    returnToLauncher: 'Return to launcher',
    loading: 'Loading Blackwing',
  },
  shell: {
    home: 'Blackwing home',
    launcher: 'Launcher',
    profile: 'My profile',
    accounts: 'Accounts',
    signOut: 'Sign out',
    signingOut: 'Signing out…',
    signOutErrorTitle: 'Could not sign out',
    signOutErrorBody: 'Your session is still active. Please try again.',
  },
  errors: {
    unavailableEyebrow: 'Service unavailable',
    unavailableTitle: "Blackwing can't reach the server",
    unavailableBody:
      'Your images are safe. Blackwing will work again as soon as the connection returns.',
    accessDeniedEyebrow: 'Access denied',
    accessDeniedTitle: 'This area is for administrators',
    accessDeniedBody:
      'Your account does not have permission to manage accounts. Return to the launcher to keep working.',
    notFoundTitle: "We can't find that page",
    notFoundBody: 'The link may be old or mistyped.',
    renderTitle: 'This part of Blackwing could not be displayed',
    renderBody: 'Try rendering it again or return to the launcher.',
    rootRenderTitle: 'Blackwing could not start correctly',
    rootRenderBody: 'Reload the application to try again.',
  },
} as const
