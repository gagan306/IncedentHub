import { HubConnectionBuilder, LogLevel } from '@microsoft/signalr'
import { useEffect, useRef, useState } from 'react'

export type IncidentChanged = { incidentId: string; change: string; at: string }
export type MonitorChanged = { monitorId: string; monitorStatus: string; serviceStatus: string; at: string }

type Handlers = {
  onIncidentChanged?: (payload: IncidentChanged) => void
  onMonitorChanged?: (payload: MonitorChanged) => void
}

/**
 * Connects to the realtime hub and joins this organization's group.
 * Returns whether the live connection is up. The pages stay usable
 * without it (they just do not update automatically).
 */
export function useRealtime(organizationId: string | undefined, handlers: Handlers): boolean {
  const [connected, setConnected] = useState(false)
  const handlersRef = useRef(handlers)
  handlersRef.current = handlers

  useEffect(() => {
    if (!organizationId) return

    let cancelled = false
    const connection = new HubConnectionBuilder()
      .withUrl('/hubs/realtime')
      .withAutomaticReconnect()
      .configureLogging(LogLevel.Warning)
      .build()

    connection.on('incidentChanged', (payload: IncidentChanged) =>
      handlersRef.current.onIncidentChanged?.(payload),
    )
    connection.on('monitorChanged', (payload: MonitorChanged) =>
      handlersRef.current.onMonitorChanged?.(payload),
    )
    connection.onreconnecting(() => setConnected(false))
    connection.onreconnected(() => {
      void connection.invoke('JoinOrganization', organizationId)
      setConnected(true)
    })
    connection.onclose(() => setConnected(false))

    connection
      .start()
      .then(() => connection.invoke('JoinOrganization', organizationId))
      .then(() => {
        if (!cancelled) setConnected(true)
      })
      .catch(() => {
        if (!cancelled) setConnected(false)
      })

    return () => {
      cancelled = true
      void connection.stop()
    }
  }, [organizationId])

  return connected
}
