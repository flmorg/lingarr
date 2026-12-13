import { AxiosError, AxiosResponse, AxiosStatic } from 'axios'
import { IDashboardOverview, IDashboardService } from '@/ts'

const service = (http: AxiosStatic, resource = '/api/dashboard'): IDashboardService => ({
    getOverview(): Promise<IDashboardOverview> {
        return new Promise((resolve, reject) => {
            http.get(`${resource}/overview`)
                .then((response: AxiosResponse<IDashboardOverview>) => {
                    resolve(response.data)
                })
                .catch((error: AxiosError) => {
                    reject(error.response)
                })
        })
    }
})

export const dashboardService = (axios: AxiosStatic): IDashboardService => {
    return service(axios)
}
