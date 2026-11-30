import { DatePipe } from '@angular/common';
import { Component, DestroyRef, OnInit, effect, inject, input, signal, untracked } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { merge } from 'rxjs';
import { filter } from 'rxjs/operators';
import { AuthService } from '../../core/auth/auth.service';
import { EventsApiService } from '../../core/api/events-api.service';
import { EventDetails, EventStatus, STATUS_LABELS } from '../../core/models';
import { ToastService } from '../../core/notifications/toast.service';
import { RealtimeService } from '../../core/realtime/realtime.service';

/** Shared by both roles. The status buttons come from the server (what THIS user may do now). */
@Component({
  selector: 'app-event-details',
  imports: [DatePipe, RouterLink],
  template: `
    <a [routerLink]="backLink()">&larr; Back</a>
    @if (details(); as d) {
      <section class="card">
        <h2>{{ d.event.title }} <span class="prio" [class]="'prio ' + d.event.priority">{{ d.event.priority }}</span></h2>
        <p>{{ d.event.description }}</p>
        <dl class="grid">
          <dt>Status</dt><dd><b>{{ statusLabels[d.event.status] }}</b></dd>
          <dt>Source</dt><dd>{{ d.event.sourceId }}</dd>
          <dt>Location</dt><dd>{{ d.event.locationText ?? '—' }} @if (d.latitude !== null) { <span class="muted small">({{ d.latitude }}, {{ d.longitude }})</span> }</dd>
          <dt>Technician</dt><dd>{{ d.assignedTechnicianName ?? '—' }}</dd>
          <dt>Occurred</dt><dd>{{ d.event.occurredAt | date: 'dd/MM/yyyy HH:mm:ss' }}</dd>
        </dl>

        @if (d.availableStatusChanges.length > 0) {
          <div class="actions">
            @for (s of d.availableStatusChanges; track s) {
              <button (click)="changeStatus(s)">{{ statusLabels[s] }}</button>
            }
          </div>
        }
      </section>

      <section class="card">
        <h3>Status history</h3>
        <table>
          <thead><tr><th>Time</th><th>From</th><th>To</th><th>By</th><th>Note</th></tr></thead>
          <tbody>
            @for (h of d.statusHistory; track $index) {
              <tr>
                <td>{{ h.changedAt | date: 'dd/MM HH:mm:ss' }}</td>
                <td>{{ h.fromStatus ? statusLabels[h.fromStatus] : '—' }}</td>
                <td>{{ statusLabels[h.toStatus] }}</td>
                <td>{{ h.changedByName }}</td>
                <td>{{ h.note }}</td>
              </tr>
            }
          </tbody>
        </table>

        @if (d.assignments.length > 0) {
          <h3>Assignments</h3>
          <ul>
            @for (a of d.assignments; track $index) {
              <li>{{ a.assignedAt | date: 'dd/MM HH:mm:ss' }} — {{ a.fromTechnicianName ? a.fromTechnicianName + ' → ' : '' }}{{ a.toTechnicianName }} (by {{ a.assignedByName }})</li>
            }
          </ul>
        }
      </section>
    } @else if (error()) {
      <p class="error">{{ error() }}</p>
    } @else {
      <p class="muted">Loading…</p>
    }
  `
})
export class EventDetailsComponent implements OnInit {
  /** Bound from the route parameter (withComponentInputBinding). */
  readonly id = input.required<string>();

  private readonly api = inject(EventsApiService);
  private readonly auth = inject(AuthService);
  private readonly realtime = inject(RealtimeService);
  private readonly toasts = inject(ToastService);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly statusLabels = STATUS_LABELS;
  protected readonly details = signal<EventDetails | null>(null);
  protected readonly error = signal<string | null>(null);

  constructor() {
    // Reload whenever the route id changes (the router reuses this component between events).
    effect(() => {
      this.id();
      untracked(() => this.load());
    });
  }

  ngOnInit(): void {
    // Live refresh when this event changes elsewhere.
    merge(this.realtime.eventUpdated$, this.realtime.eventAssigned$, this.realtime.eventUnassigned$)
      .pipe(filter(e => e.id === this.id()), takeUntilDestroyed(this.destroyRef))
      .subscribe(() => this.load());
  }

  protected backLink(): string {
    const user = this.auth.user();
    return user ? this.auth.homeRoute(user.role) : '/login';
  }

  protected changeStatus(status: EventStatus): void {
    this.api.changeStatus(this.id(), status).subscribe({
      next: () => this.load(),
      error: err => this.toasts.show({ kind: 'error', title: 'Status change rejected', body: err.error?.detail ?? 'Unexpected error' })
    });
  }

  private load(): void {
    this.api.get(this.id()).subscribe({
      next: d => this.details.set(d),
      error: err => this.error.set(err.status === 403 ? 'This event is not assigned to you.' : 'Event not found.')
    });
  }
}
