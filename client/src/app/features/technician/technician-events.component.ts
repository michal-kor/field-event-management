import { DatePipe } from '@angular/common';
import { Component, DestroyRef, OnInit, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { EventsApiService } from '../../core/api/events-api.service';
import { EventSummary, STATUS_LABELS } from '../../core/models';
import { ToastService } from '../../core/notifications/toast.service';
import { PushService } from '../../core/push/push.service';
import { RealtimeService } from '../../core/realtime/realtime.service';

/**
 * Technician view (skeleton level): only the events assigned to this technician - the API filters them.
 * Planned: claim an unassigned event, send notes to the dispatcher, offline mode (see docs).
 */
@Component({
  selector: 'app-technician-events',
  imports: [DatePipe, RouterLink],
  template: `
    <section class="card">
      <h2>My events <span class="badge">{{ events().length }}</span></h2>
      @if (events().length === 0) {
        <p class="muted">No events assigned to you.</p>
      }
      <ul class="event-cards">
        @for (e of events(); track e.id) {
          <li class="card">
            <a [routerLink]="['events', e.id]"><b>{{ e.title }}</b></a>
            <span class="prio" [class]="'prio ' + e.priority">{{ e.priority }}</span>
            <div class="muted small">{{ e.locationText }} · {{ statusLabels[e.status] }} · {{ e.updatedAt | date: 'HH:mm' }}</div>
          </li>
        }
      </ul>
    </section>
  `
})
export class TechnicianEventsComponent implements OnInit {
  private readonly api = inject(EventsApiService);
  private readonly realtime = inject(RealtimeService);
  private readonly toasts = inject(ToastService);
  private readonly push = inject(PushService);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly statusLabels = STATUS_LABELS;
  protected readonly events = signal<EventSummary[]>([]);

  ngOnInit(): void {
    this.load();

    this.realtime.eventAssigned$.pipe(takeUntilDestroyed(this.destroyRef)).subscribe(e => {
      this.events.update(list => [e, ...list.filter(x => x.id !== e.id)]);
      this.toasts.show({ kind: 'alert', title: 'Event assigned to you', body: e.title, link: `/technician/events/${e.id}` });
      if (document.hidden) {
        void this.push.showLocal(`Event assigned to you: ${e.title}`, e.locationText ?? '', `/technician/events/${e.id}`, `event-${e.id}`);
      }
    });

    this.realtime.eventUnassigned$.pipe(takeUntilDestroyed(this.destroyRef)).subscribe(e => {
      this.events.update(list => list.filter(x => x.id !== e.id));
      this.toasts.show({ kind: 'info', title: 'Event transferred', body: `${e.title} was moved to another technician` });
    });

    this.realtime.eventUpdated$.pipe(takeUntilDestroyed(this.destroyRef)).subscribe(() => this.load());
    this.realtime.reconnected$.pipe(takeUntilDestroyed(this.destroyRef)).subscribe(() => this.load());
  }

  private load(): void {
    this.api.list().subscribe(events => this.events.set(events));
  }
}
