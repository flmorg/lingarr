import { reactive } from 'vue'
import { HubConnectionBuilder, LogLevel } from '@microsoft/signalr'
import { EventCallbacks, Hub, SignalRState, SignalRStore } from '@/ts/composables/signalR'
import { resolveUrl } from '@/utils/baseUrl'

let signalRInstance: SignalRStore | null = null

export const createSignalRStore = (): SignalRStore => {
    const state = reactive<SignalRState>({
        hubs: {}
    })

    const connectionPromises = new Map<string, Promise<void>>()
    const reconnectCallbacks = new Map<string, Set<() => void>>()

    const connect = async (hubName: string, url: string): Promise<Hub> => {
        if (!state.hubs[hubName]) {
            if (!connectionPromises.has(hubName)) {
                const startPromise = (async () => {
                    const connection = new HubConnectionBuilder()
                        .withUrl(resolveUrl(url))
                        .configureLogging(LogLevel.None)
                        .withAutomaticReconnect()
                        .build()

                    state.hubs[hubName] = {
                        connection,
                        isConnected: false,
                        hasConnected: false,
                        joinedGroups: [],
                        lastError: null
                    }

                    connection.onreconnecting(() => {
                        state.hubs[hubName].isConnected = false
                    })

                    connection.onreconnected(async () => {
                        const hub = state.hubs[hubName]
                        hub.isConnected = true
                        for (const group of hub.joinedGroups) {
                            try {
                                await connection.invoke('JoinGroup', { group })
                            } catch (err) {
                                console.error(
                                    `Error rejoining group ${group} in hub ${hubName}:`,
                                    err
                                )
                            }
                        }
                        reconnectCallbacks.get(hubName)?.forEach((callback) => callback())
                    })

                    connection.onclose(() => {
                        state.hubs[hubName].isConnected = false
                    })

                    try {
                        await connection.start()
                        state.hubs[hubName].isConnected = true
                        state.hubs[hubName].hasConnected = true
                    } catch (error) {
                        state.hubs[hubName].lastError = error as Error
                        console.error(`SignalR ${hubName} Connection Error:`, error)
                    } finally {
                        connectionPromises.delete(hubName)
                    }
                })()

                connectionPromises.set(hubName, startPromise)
            }

            await connectionPromises.get(hubName)
        }

        const hubConnection = state.hubs[hubName]

        return {
            joinGroup: async (groupName: { group: string }): Promise<void> => {
                if (hubConnection.connection) {
                    try {
                        await hubConnection.connection.invoke('JoinGroup', groupName)
                        if (!hubConnection.joinedGroups.includes(groupName.group)) {
                            hubConnection.joinedGroups.push(groupName.group)
                        }
                    } catch (err) {
                        console.error(
                            `Error joining group ${groupName.group} in hub ${hubName}:`,
                            err
                        )
                    }
                }
            },
            leaveGroup: async (groupName: { group: string }): Promise<void> => {
                if (hubConnection.connection) {
                    try {
                        await hubConnection.connection.invoke('LeaveGroup', groupName)
                        hubConnection.joinedGroups = hubConnection.joinedGroups.filter(
                            (group) => group !== groupName.group
                        )
                    } catch (err) {
                        console.error(
                            `Error leaving group ${groupName.group} in hub ${hubName}:`,
                            err
                        )
                    }
                }
            },
            send: async (event: string, ...args: unknown[]): Promise<void> => {
                if (hubConnection.connection) {
                    try {
                        await hubConnection.connection.invoke(event, ...args)
                    } catch (err) {
                        console.error(`Error sending ${event} to hub ${hubName}:`, err)
                    }
                }
            },
            on: <K extends keyof EventCallbacks>(event: K, callback: EventCallbacks[K]): void => {
                if (hubConnection.connection) {
                    hubConnection.connection.on(event, callback)
                }
            },
            off: <K extends keyof EventCallbacks>(event: K, callback: EventCallbacks[K]): void => {
                if (hubConnection.connection) {
                    hubConnection.connection.off(event, callback)
                }
            },
            onReconnected: (callback: () => void): void => {
                if (!reconnectCallbacks.has(hubName)) {
                    reconnectCallbacks.set(hubName, new Set())
                }
                reconnectCallbacks.get(hubName)!.add(callback)
            },
            offReconnected: (callback: () => void): void => {
                reconnectCallbacks.get(hubName)?.delete(callback)
            }
        }
    }

    return {
        state,
        connect
    }
}

export const useSignalR = (): SignalRStore => {
    if (!signalRInstance) {
        signalRInstance = createSignalRStore()
    }
    return signalRInstance
}
