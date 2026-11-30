import { Injectable, signal } from '@angular/core';

export interface Toast {
  id: number;
  title: string;
  body: string;
  link?: string;
  kind: 'info' | 'alert' | 'error';
}

/** In-app notifications for real-time messages (Mode A). */
@Injectable({ providedIn: 'root' })
export class ToastService {
  private nextId = 1;
  readonly toasts = signal<Toast[]>([]);

  show(toast: Omit<Toast, 'id'>, durationMs = 8000): void {
    const id = this.nextId++;
    this.toasts.update(list => [{ ...toast, id }, ...list].slice(0, 5));
    setTimeout(() => this.dismiss(id), durationMs);
  }

  dismiss(id: number): void {
    this.toasts.update(list => list.filter(t => t.id !== id));
  }
}
