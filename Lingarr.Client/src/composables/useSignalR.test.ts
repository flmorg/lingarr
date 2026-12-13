import { describe, expect, it, vi } from 'vitest'

const connection = vi.hoisted(() => ({
    reconnectedHandler: null as null | (() => Promise<void>),
    invoke: vi.fn().mockResolvedValue(undefined),
    start: vi.fn().mockResolvedValue(undefined),
    onreconnecting: vi.fn(),
    onclose: vi.fn(),
    on: vi.fn(),
    off: vi.fn(),
    onreconnected: vi.fn()
}))

vi.mock('@microsoft/signalr', () => {
    connection.onreconnected.mockImplementation((handler: () => Promise<void>) => {
        connection.reconnectedHandler = handler
    })
    const builder = {
        withUrl: () => builder,
        configureLogging: () => builder,
        withAutomaticReconnect: () => builder,
        build: () => connection
    }
    return {
        HubConnectionBuilder: vi.fn(function () {
            return builder
        }),
        LogLevel: { None: 6 }
    }
})

import { createSignalRStore } from '@/composables/useSignalR'

describe('useSignalR reconnect', () => {
    it('rejoins joined groups and runs onReconnected callbacks', async () => {
        const store = createSignalRStore()
        const hub = await store.connect('TranslationRequests', '/signalr/TranslationRequests')
        const callback = vi.fn()
        hub.onReconnected(callback)

        await hub.joinGroup({ group: 'dashboard' })
        connection.invoke.mockClear()

        await connection.reconnectedHandler!()

        expect(connection.invoke).toHaveBeenCalledWith('JoinGroup', { group: 'dashboard' })
        expect(callback).toHaveBeenCalledTimes(1)
        expect(store.state.hubs['TranslationRequests'].isConnected).toBe(true)
    })
})
