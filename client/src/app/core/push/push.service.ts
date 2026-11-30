import { HttpClient } from '@angular/common/http';
import { Injectable, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';

const SERVICE_WORKER_URL = '/push-sw.js';

/**
 * Mode B (browser closed): Web Push.
 * 1. Ask permission  2. register the service worker  3. subscribe with the server's VAPID public key
 * 4. send the subscription to the server, which stores it per user.
 * The service worker (public/push-sw.js) shows the notification and opens the right screen on click.
 */
@Injectable({ providedIn: 'root' })
export class PushService {
  private readonly http = inject(HttpClient);

  readonly supported = 'serviceWorker' in navigator && 'PushManager' in window && 'Notification' in window;
  readonly permission = signal<NotificationPermission>(this.supported ? Notification.permission : 'denied');
  readonly subscribed = signal(false);

  /** Called after login (if permission was already granted) and from the "Enable notifications" button. */
  async enable(): Promise<boolean> {
    if (!this.supported) return false;

    const permission = await Notification.requestPermission();
    this.permission.set(permission);
    if (permission !== 'granted') return false;

    const registration = await navigator.serviceWorker.register(SERVICE_WORKER_URL, { scope: '/' });
    await navigator.serviceWorker.ready;

    const { publicKey } = await firstValueFrom(this.http.get<{ publicKey: string }>('/api/push/vapid-public-key'));

    let subscription = await registration.pushManager.getSubscription();
    if (!subscription) {
      subscription = await registration.pushManager.subscribe({
        userVisibleOnly: true,
        applicationServerKey: base64UrlToBytes(publicKey)
      });
    }

    // Re-sent on every login: binds this browser's subscription to the user currently logged in.
    const json = subscription.toJSON();
    await firstValueFrom(this.http.post('/api/push/subscriptions', {
      endpoint: json.endpoint,
      keys: { p256dh: json.keys?.['p256dh'], auth: json.keys?.['auth'] }
    }));
    this.subscribed.set(true);
    return true;
  }

  /** On logout: unlink this browser from the user so the next user does not get their notifications. */
  async disableForCurrentUser(): Promise<void> {
    if (!this.supported) return;
    const registration = await navigator.serviceWorker.getRegistration(SERVICE_WORKER_URL);
    const subscription = await registration?.pushManager.getSubscription();
    if (subscription) {
      try {
        await firstValueFrom(this.http.delete('/api/push/subscriptions', { params: { endpoint: subscription.endpoint } }));
      } catch {
        /* best effort */
      }
    }
    this.subscribed.set(false);
  }

  /** Online but the tab is in the background: show an OS notification for a real-time message. */
  async showLocal(title: string, body: string, url: string, tag: string): Promise<void> {
    if (!this.supported || Notification.permission !== 'granted') return;
    const registration = await navigator.serviceWorker.getRegistration(SERVICE_WORKER_URL);
    await registration?.showNotification(title, { body, tag, data: { url } });
  }
}

function base64UrlToBytes(base64Url: string): Uint8Array<ArrayBuffer> {
  const padding = '='.repeat((4 - (base64Url.length % 4)) % 4);
  const base64 = (base64Url + padding).replace(/-/g, '+').replace(/_/g, '/');
  const raw = atob(base64);
  const bytes = new Uint8Array(new ArrayBuffer(raw.length));
  for (let i = 0; i < raw.length; i++) bytes[i] = raw.charCodeAt(i);
  return bytes;
}
