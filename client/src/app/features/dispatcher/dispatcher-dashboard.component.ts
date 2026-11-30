import { DatePipe } from '@angular/common';
import { Component, DestroyRef, OnInit, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { forkJoin } from 'rxjs';
import { EventsApiService } from '../../core/api/events-api.service';
import { applyEventUpdate } from '../../core/event-list';
import { EventSummary, STATUS_LABELS, Technician } from '../../core/models';
import { ToastService } from '../../core/notifications/toast.service';
import { PushService } from '../../core/push/push.service';
import { RealtimeService } from '../../core/realtime/realtime.service';

/**
 * Dispatcher dashboard. Initial state comes from the REST API; after that the screen is kept current
 * by real-time messages - no polling, no refresh. On reconnect the state is reloaded to cover any gap.
 */
@Component({
  selector: 'app-dispatcher-dashboard',
  imports: [DatePipe, RouterLink],
  template: `
    <div class="layout">
      <section class="card grow">
        <h2>Active events <span class="badge">{{ events().length }}</span></h2>
        @if (events().length === 0) {
          <p class="muted">No active events. Send one with <code>tools/send-event.ps1</code>.</p>
        } @else {
          <table>
            <thead>
              <tr><th>Received</th><th>Title</th><th>Source</th><th>Priority</th><th>Status</th><th>Technician</th><th>Assign / transfer</th></tr>
            </thead>
            <tbody>
              @for (e of events(); track e.id) {
                <tr [class.flash]="highlighted().has(e.id)">
                  <td>{{ e.createdAt | date: 'HH:mm:ss' }}</td>
                  <td><a [routerLink]="['events', e.id]">{{ e.title }}</a><div class="muted small">{{ e.locationText }}</div></td>
                  <td>{{ e.sourceId }}</td>
                  <td><span class="prio" [class]="'prio ' + e.priority">{{ e.priority }}</span></td>
                  <td>{{ statusLabels[e.status] }}</td>
                  <td>{{ technicianName(e.assignedTechnicianId) }}</td>
                  <td>
                    <select #tech>
                      @for (t of technicians(); track t.id) {
                        @if (t.id !== e.assignedTechnicianId) {
                          <option [value]="t.id">{{ t.displayName }} {{ t.isOnline ? '(online)' : '(offline)' }}</option>
                        }
                      }
                    </select>
                    <button class="small-btn" (click)="assign(e, tech.value)" [disabled]="!tech.value">
                      {{ e.assignedTechnicianId ? 'Transfer' : 'Assign' }}
                    </button>
                  </td>
                </tr>
              }
            </tbody>
          </table>
        }
      </section>

      <aside class="card side">
        <h2>Technicians</h2>
        <ul class="tech-list">
          @for (t of technicians(); track t.id) {
            <li>
              <span class="dot" [class.online]="t.isOnline"></span>
              {{ t.displayName }}
              <span class="muted small">{{ t.isOnline ? 'online' : 'offline' }} · {{ activeCount(t.id) }} active</span>
            </li>
          }
        </ul>
      </aside>
    </div>
  `
})
export class DispatcherDashboardComponent implements OnInit {
  private readonly api = inject(EventsApiService);
  private readonly realtime = inject(RealtimeService);
  private readonly toasts = inject(ToastService);
  private readonly push = inject(PushService);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly statusLabels = STATUS_LABELS;
  protected readonly events = signal<EventSummary[]>([]);
  protected readonly technicians = signal<Technician[]>([]);
  protected readonly highlighted = signal<Set<string>>(new Set());

  private readonly technicianNames = computed(() => new Map(this.technicians().map(t => [t.id, t.displayName])));

  ngOnInit(): void {
    this.load();

    // E2E flow, last step: a new event arrives in real time.
    this.realtime.eventCreated$.pipe(takeUntilDestroyed(this.destroyRef)).subscribe(e => {
      this.upsert(e);
      this.flash(e.id);
      this.toasts.show({ kind: 'alert', title: `New event [${e.priority}]`, body: e.title, link: `/dispatcher/events/${e.id}` });
      if (document.hidden) {
        void this.push.showLocal(`New event [${e.priority}]: ${e.title}`, e.locationText ?? '', `/dispatcher/events/${e.id}`, `event-${e.id}`);
      }
    });

    this.realtime.eventUpdated$.pipe(takeUntilDestroyed(this.destroyRef)).subscribe(e => {
      this.upsert(e);
      this.flash(e.id);
    });

    this.realtime.presenceChanged$.pipe(takeUntilDestroyed(this.destroyRef)).subscribe(p =>
      this.technicians.update(list => list.map(t => (t.id === p.technicianId ? { ...t, isOnline: p.isOnline } : t)))
    );

    this.realtime.reconnected$.pipe(takeUntilDestroyed(this.destroyRef)).subscribe(() => this.load());
  }

  protected technicianName(id: string | null): string {
    return id ? (this.technicianNames().get(id) ?? '—') : '—';
  }

  protected activeCount(technicianId: string): number {
    return this.events().filter(e => e.assignedTechnicianId === technicianId).length;
  }

  protected assign(e: EventSummary, technicianId: string): void {
    if (!technicianId) return;
    this.api.assign(e.id, technicianId).subscribe({
      error: err => this.toasts.show({ kind: 'error', title: 'Assignment failed', body: err.error?.detail ?? 'Unexpected error' })
    });
  }

  private load(): void {
    forkJoin({ events: this.api.list(), technicians: this.api.technicians() }).subscribe(({ events, technicians }) => {
      this.events.set(events);
      this.technicians.set(technicians);
    });
  }

  private upsert(e: EventSummary): void {
    this.events.update(list => applyEventUpdate(list, e));
  }

  private flash(id: string): void {
    this.highlighted.update(s => new Set(s).add(id));
    setTimeout(() => this.highlighted.update(s => { const n = new Set(s); n.delete(id); return n; }), 3000);
  }
}
