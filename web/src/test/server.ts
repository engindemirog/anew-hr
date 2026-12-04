import { http, HttpResponse } from 'msw';
import { setupServer } from 'msw/node';
import { SYSTEM_STATUS_URL, type SystemStatus } from '../system/useSystemStatus';
import { authDefaults, languagesReturn } from './handlers';

export const healthy: SystemStatus = { status: 'Healthy', version: '0.1.0', database: 'Reachable' };
export const degraded: SystemStatus = { status: 'Degraded', version: '0.1.0', database: 'Unreachable' };

export const statusReturns = (body: SystemStatus) => http.get(SYSTEM_STATUS_URL, () => HttpResponse.json(body));
export const statusFails = () => http.get(SYSTEM_STATUS_URL, () => HttpResponse.error());

// Spec 0006: the organization offers the built-ins unless a test says otherwise.
export const server = setupServer(statusReturns(healthy), ...authDefaults, languagesReturn());
