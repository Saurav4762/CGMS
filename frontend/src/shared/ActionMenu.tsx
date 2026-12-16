import { useEffect, useId, useRef, useState } from 'react'
import type { ReactNode } from 'react'

type Action = { label: string; onSelect: () => void; danger?: boolean }

export function ActionMenu({ label, trigger, actions, above = false }: {
  label: string; trigger: ReactNode; actions: Action[]; above?: boolean
}) {
  const id = useId()
  const anchor = useRef<HTMLButtonElement>(null)
  const menu = useRef<HTMLDivElement>(null)
  const [open, setOpen] = useState(false)

  useEffect(() => {
    if (!open) return
    function position() {
      const bounds = anchor.current?.getBoundingClientRect()
      const popup = menu.current
      if (!bounds || !popup) return
      const align = above ? bounds.left : bounds.right - popup.offsetWidth
      popup.style.left = `${Math.max(8, Math.min(align, window.innerWidth - popup.offsetWidth - 8))}px`
      const aboveAnchor = above || bounds.bottom + 4 + popup.offsetHeight > window.innerHeight - 8
      popup.style.top = `${Math.max(8, aboveAnchor ? bounds.top - popup.offsetHeight - 4 : bounds.bottom + 4)}px`
    }
    position()
    menu.current?.querySelector('button')?.focus({ preventScroll: true })
    window.addEventListener('resize', position)
    window.addEventListener('scroll', position, true)
    return () => {
      window.removeEventListener('resize', position)
      window.removeEventListener('scroll', position, true)
    }
  }, [above, open])

  function close() {
    menu.current?.hidePopover()
    anchor.current?.focus({ preventScroll: true })
  }

  return (
    <>
      <button ref={anchor} className={above ? 'profile-trigger' : 'row-menu-trigger'} type="button" aria-label={label}
        aria-haspopup="menu" aria-expanded={open} aria-controls={id} popoverTarget={id}>{trigger}</button>
      <div id={id} ref={menu} className="action-menu" popover="auto" role="menu" aria-label={label}
        onToggle={(event) => setOpen(event.newState === 'open')}
        onKeyDown={(event) => {
          if (event.key === 'Escape') { event.preventDefault(); close(); return }
          if (event.key === 'Tab') { close(); return }
          const items = Array.from(event.currentTarget.querySelectorAll('button'))
          const current = items.indexOf(document.activeElement as HTMLButtonElement)
          const next = event.key === 'ArrowDown' ? (current + 1) % items.length
            : event.key === 'ArrowUp' ? (current + items.length - 1) % items.length
              : event.key === 'Home' ? 0 : event.key === 'End' ? items.length - 1 : -1
          if (next < 0) return
          event.preventDefault()
          items[next]?.focus()
        }}>
        {actions.map(({ label: text, onSelect, danger }) => (
          <button key={text} type="button" role="menuitem" className={danger ? 'menu-danger' : undefined}
            onClick={() => { close(); onSelect() }}>{text}</button>
        ))}
      </div>
    </>
  )
}
