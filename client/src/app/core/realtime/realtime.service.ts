import { Injectable, inject, signal } from '@angular/core';
import * as signalR from '@microsoft/signalr';
import { Subject } from 'rxjs';
import { AuthService } from '../auth/auth.service';
import { EventSummary, PresenceChange } from '../models';

export type ConnectionState = 'disconnected' | 'connecting' | 'connected' | 'reconnecting';

/**
 * Mode A (browser open): one SignalR connection per tab.
 * While this connection is open, the server considers the user "online" and sends real-time messages
 * instead of Web Push. Method names must match ClientMethods on the server.
 */
@Injectable({ providedIn: 'root' })
export class RealtimeService {
  private readonly auth = inject(AuthService);
  private connection: signalR.HubConnection | null = null;

  readonly state = signal<ConnectionState>('disconnected');

  readonly eventCreated$ = new Subject<EventSummary>();
  readonly eventUpdated$ = new Subject<EventSummary>();
  readonly eventAssigned$ = new Subject<EventSummary>();
  readonly eventUnassigned$ = new Subject<EventSummary>();
  readonly presenceChanged$ = new Subject<PresenceChange>();
  /** Emitted after an automatic reconnect - screens reload from the API to catch up on anything missed. */
  readonly reconnected$ = new Subject<void>();

  async start(): Promise<void> {
    if (this.connection) return;

    const connection = new signalR.HubConnectionBuilder()
      .withUrl('/hubs/events', { accessTokenFactory: () => this.auth.token ?? '' })
      .withAutomaticReconnect([0, 2000, 5000, 10000, 30000])
      // Stateful reconnect: messages sent during a short network blip are buffered and replayed
      // after reconnect instead of being lost (requires AllowStatefulReconnects on the hub).
      .withStatefulReconnect()
      .configureLogging(signalR.LogLevel.Warning)
      .build();

    connection.on('EventCreated', (e: EventSummary) => this.eventCreated$.next(e));
    connection.on('EventUpdated', (e: EventSummary) => this.eventUpdated$.next(e));
    connection.on('EventAssigned', (e: EventSummary) => this.eventAssigned$.next(e));
    connection.on('EventUnassigned', (e: EventSummary) => this.eventUnassigned$.next(e));
    connection.on('TechnicianPresenceChanged', (p: PresenceChange) => this.presenceChanged$.next(p));

    connection.onreconnecting(() => this.state.set('reconnecting'));
    connection.onreconnected(() => {
      this.state.set('connected');
      this.reconnected$.next();
    });
    connection.onclose(() => this.state.set('disconnected'));

    this.connection = connection;
    this.state.set('connecting');
    try {
      await connection.start();
      this.state.set('connected');
    } catch (err) {
      console.error('SignalR connection failed', err);
      this.state.set('disconnected');
      this.connection = null;
    }
  }

  async stop(): Promise<void> {
    const connection = this.connection;
    this.connection = null;
    if (connection) await connection.stop();
    this.state.set('disconnected');
  }
}
