const storageKey = 'cgms:staff-tab'
let tabId = newTabId()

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
  return fetch(path, { ...init, headers })
}

export function tabSessionUrl(path: string) {
  return path + (path.includes('?') ? '&' : '?') + 'cgmsTab=' + tabId
}
