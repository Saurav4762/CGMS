const navigationSections = ['workspace', 'admin-section', 'profile'] as const
type NavigationSection = typeof navigationSections[number]

function storageKey(sessionId: string, section: NavigationSection) {
  return `cgms:navigation:${sessionId}:${section}`
}

export function readTabSelection<T extends string>(
  sessionId: string, section: NavigationSection, choices: readonly T[], fallback: T,
): T {
  try {
    const saved = sessionStorage.getItem(storageKey(sessionId, section))
    return choices.find((choice) => choice === saved) ?? fallback
  } catch {
    return fallback
  }
}

export function rememberTabSelection(sessionId: string, section: NavigationSection, value: string) {
  try {
    sessionStorage.setItem(storageKey(sessionId, section), value)
  } catch {
    // Navigation is still available when the browser disables storage.
  }
}

export function clearTabNavigation(sessionId: string) {
  try {
    for (const section of navigationSections) sessionStorage.removeItem(storageKey(sessionId, section))
  } catch {
    // The account can still sign out when the browser disables storage.
  }
}
