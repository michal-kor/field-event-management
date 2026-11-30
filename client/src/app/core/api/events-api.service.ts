import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { EventDetails, EventStatus, EventSummary, Technician } from '../models';

@Injectable({ providedIn: 'root' })
export class EventsApiService {
  private readonly http = inject(HttpClient);

  /** The server decides what is returned: all active events for a dispatcher, own events for a technician. */
  list(): Observable<EventSummary[]> {
    return this.http.get<EventSummary[]>('/api/events');
  }

  get(id: string): Observable<EventDetails> {
    return this.http.get<EventDetails>(`/api/events/${id}`);
  }

  assign(id: string, technicianId: string): Observable<void> {
    return this.http.post<void>(`/api/events/${id}/assign`, { technicianId });
  }

  changeStatus(id: string, status: EventStatus, note?: string): Observable<void> {
    return this.http.post<void>(`/api/events/${id}/status`, { status, note: note ?? null });
  }

  technicians(): Observable<Technician[]> {
    return this.http.get<Technician[]>('/api/technicians');
  }
}
