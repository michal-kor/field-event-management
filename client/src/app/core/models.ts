// Mirrors the server DTOs (enums are serialized as strings by the API).

export type EventStatus = 'New' | 'Assigned' | 'InProgress' | 'WaitingForInfo' | 'Completed' | 'Cancelled';
export type EventPriority = 'Low' | 'Medium' | 'High' | 'Critical';
export type UserRole = 'Dispatcher' | 'Technician';

export interface User {
  id: string;
  userName: string;
  displayName: string;
  role: UserRole;
}

export interface LoginResponse {
  accessToken: string;
  expiresAt: string;
  user: User;
}

export interface EventSummary {
  id: string;
  title: string;
  description: string | null;
  sourceId: string;
  status: EventStatus;
  priority: EventPriority;
  assignedTechnicianId: string | null;
  locationText: string | null;
  occurredAt: string;
  createdAt: string;
  updatedAt: string;
}

export interface StatusHistoryEntry {
  fromStatus: EventStatus | null;
  toStatus: EventStatus;
  changedByUserId: string | null;
  changedByName: string;
  changedAt: string;
  note: string | null;
}

export interface AssignmentEntry {
  fromTechnicianName: string | null;
  toTechnicianName: string;
  assignedByName: string;
  assignedAt: string;
}

export interface EventDetails {
  event: EventSummary;
  latitude: number | null;
  longitude: number | null;
  assignedTechnicianName: string | null;
  statusHistory: StatusHistoryEntry[];
  assignments: AssignmentEntry[];
  availableStatusChanges: EventStatus[];
}

export interface Technician {
  id: string;
  displayName: string;
  isOnline: boolean;
  activeEventCount: number;
}

export interface PresenceChange {
  technicianId: string;
  isOnline: boolean;
}

export const STATUS_LABELS: Record<EventStatus, string> = {
  New: 'New',
  Assigned: 'Assigned',
  InProgress: 'In progress',
  WaitingForInfo: 'Waiting for info',
  Completed: 'Completed',
  Cancelled: 'Cancelled'
};
