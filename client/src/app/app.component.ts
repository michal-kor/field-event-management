import { Component, effect, inject } from '@angular/core';
import { Router, RouterLink, RouterOutlet } from '@angular/router';
import { AuthService } from './core/auth/auth.service';
import { ToastService } from './core/notifications/toast.service';
import { PushService } from './core/push/push.service';
import { RealtimeService } from './core/realtime/realtime.service';

@Component({
  selector: 'app-root',
  imports: [RouterOutlet, RouterLink],
  template: `
    @if (auth.user(); as user) {
      <header class="topbar">
        <a class="brand" [routerLink]="auth.homeRoute(user.role)">Field Events</a>
        <span class="conn" [class]="'conn ' + realtime.state()" [title]="'Real-time: ' + realtime.state()">
          ● {{ realtime.state() === 'connected' ? 'Live' : realtime.state() }}
        </span>
        <span class="spacer"></span>
        @if (push.supported && push.permission() !== 'granted') {
          <button class="secondary" (click)="enablePush()">Enable notifications</button>
        }
        @if (push.permission() === 'granted') {
          <span class="muted small">🔔 Notifications on</span>
        }
        <span>{{ user.displayName }}</span>
        <button class="secondary" (click)="logout()">Logout</button>
      </header>
    }

    <main class="container">
      <router-outlet />
    </main>

    <div class="toasts">
      @for (t of toasts.toasts(); track t.id) {
        <div class="toast" [class]="'toast ' + t.kind" (click)="openToast(t.id, t.link)">
          <strong>{{ t.title }}</strong>
          <div>{{ t.body }}</div>
        </div>
      }
    </div>
  `
})
export class AppComponent {
  protected readonly auth = inject(AuthService);
  protected readonly realtime = inject(RealtimeService);
  protected readonly push = inject(PushService);
  protected readonly toasts = inject(ToastService);
  private readonly router = inject(Router);

  constructor() {
    // Real-time connection lives exactly as long as the session: logged in => connected => "online".
    effect(() => {
      if (this.auth.isLoggedIn()) {
        void this.realtime.start();
        // Permission granted earlier -> silently refresh the subscription for the current user.
        if (this.push.supported && Notification.permission === 'granted') {
          void this.push.enable().catch(err => console.warn('Push subscription failed', err));
        }
      } else {
        void this.realtime.stop();
      }
    });
  }

  async enablePush(): Promise<void> {
    try {
      const ok = await this.push.enable();
      if (!ok) this.toasts.show({ kind: 'error', title: 'Notifications blocked', body: 'Allow notifications for this site in the browser settings.' });
    } catch (err) {
      console.error(err);
      this.toasts.show({ kind: 'error', title: 'Push setup failed', body: 'See the browser console for details.' });
    }
  }

  async logout(): Promise<void> {
    await this.push.disableForCurrentUser();
    await this.realtime.stop();
    this.auth.logout();
  }

  openToast(id: number, link?: string): void {
    this.toasts.dismiss(id);
    if (link) this.router.navigateByUrl(link);
  }
}
