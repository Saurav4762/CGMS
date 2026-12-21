import { useEffect } from 'react'
import { writeWithCsrf } from '../../shared/api'

const idleTimeout = 5 * 60 * 1000
const sessionCheckInterval = 15_000
const activityInterval = 10_000
const activityEvents = ['pointerdown', 'keydown', 'scroll'] as const

export function useSessionTimeout(signedIn: boolean, onExpired: () => void, sessionPath = '/api/auth') {
  useEffect(() => {
    if (!signedIn) return

    const controller = new AbortController()
    let expiresAt = Date.now() + idleTimeout
    let checkTimer: number | undefined
    let activityTimer: number | undefined
    let checking = false
    let lastActivitySent = -Infinity

    function scheduleCheck() {
      window.clearTimeout(checkTimer)
      const delay = Math.max(250, Math.min(sessionCheckInterval, expiresAt - Date.now() + 100))
      checkTimer = window.setTimeout(() => void checkSession(), delay)
    }

    async function checkSession() {
      if (checking || controller.signal.aborted) return
      checking = true
      try {
        const response = await fetch(sessionPath + '/session', { cache: 'no-store', signal: controller.signal })
        if (response.status === 401) return onExpired()
        if (!response.ok) throw new Error('Couldn’t check the session.')
        const { expiresInMs } = await response.json() as { expiresInMs: number }
        expiresAt = Date.now() + expiresInMs
      } catch {
        if (!controller.signal.aborted && Date.now() >= expiresAt) return onExpired()
      } finally {
        checking = false
      }
      if (!controller.signal.aborted) scheduleCheck()
    }

    async function sendActivity() {
      activityTimer = undefined
      lastActivitySent = Date.now()
      try {
        const response = await writeWithCsrf(sessionPath + '/activity')
        if (controller.signal.aborted) return
        if (response.status === 401) return onExpired()
        if (response.ok) {
          expiresAt = Date.now() + idleTimeout
          scheduleCheck()
        }
      } catch {
        // The next session check handles a failed connection.
      }
    }

    function recordActivity() {
      if (activityTimer !== undefined) return
      const delay = activityInterval - (Date.now() - lastActivitySent)
      if (delay <= 0) void sendActivity()
      else activityTimer = window.setTimeout(() => void sendActivity(), delay)
    }

    function checkWhenVisible() {
      if (document.visibilityState === 'visible') void checkSession()
    }

    for (const event of activityEvents) window.addEventListener(event, recordActivity, { passive: true })
    window.addEventListener('focus', checkWhenVisible)
    document.addEventListener('visibilitychange', checkWhenVisible)
    void checkSession()

    return () => {
      controller.abort()
      window.clearTimeout(checkTimer)
      window.clearTimeout(activityTimer)
      for (const event of activityEvents) window.removeEventListener(event, recordActivity)
      window.removeEventListener('focus', checkWhenVisible)
      document.removeEventListener('visibilitychange', checkWhenVisible)
    }
  }, [signedIn, onExpired, sessionPath])
}
