const storageKey = 'cgms:staff-tab'
let tabId = newTabId()

export const organizationSlug = /^\/org\/([a-z0-9-]{2,48})(?:\/|$)/.exec(window.location.pathname)?.[1]

function organizationApiPath(path: string) {
  return organizationSlug && path.startsWith('/api/') ? '/api/org/' + organizationSlug + path.slice(4) : path
}

function newTabId() {
  return Array.from(crypto.getRandomValues(new Uint8Array(16)), (byte) => byte.toString(16).padStart(2, '0')).join('')
}

function claimTab(id: string): Promise<boolean> {
  return new Promise((resolve) => {
    void navigator.locks.request(storageKey + ':' + id, { ifAvailable: true }, async (lock) => {
      resolve(lock !== null)
      // The browser releases the claim when the tab's document unloads.
      if (lock) await new Promise<never>(() => {})
    }).catch(() => resolve(false))
  })
}

export async function initializeTabSession() {
  if (!navigator.locks) return
  try {
    const saved = sessionStorage.getItem(storageKey)
    if (saved && /^[a-f0-9]{32}$/.test(saved) && await claimTab(saved)) {
      tabId = saved
    } else if (!await claimTab(tabId)) {
      return
    }
    sessionStorage.setItem(storageKey, tabId)
  } catch {
    // A document-local ID still isolates accounts when storage is unavailable.
  }
}

export function tabFetch(path: string, init?: RequestInit) {
  const headers = new Headers(init?.headers)
  headers.set('X-CGMS-Tab', tabId)
  return fetch(organizationApiPath(path), { ...init, headers })
}

export function tabSessionUrl(path: string) {
  return organizationApiPath(path) + (path.includes('?') ? '&' : '?') + 'cgmsTab=' + tabId
}
