import { createContext } from 'react'
import type { ReactNode } from 'react'
import type { Account } from '../features/auth/api'

export const WorkspaceNavigationContext = createContext<ReactNode>(null)
export const WorkspaceAccountContext = createContext<Account | null>(null)
export const WorkspaceAuditContext = createContext(false)
