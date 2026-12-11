import { Injectable, inject, signal } from '@angular/core';
import { ToastService } from './toast.service';
import { environment } from '../../../environments/environment';

export interface RealtimeNotification {
  id: string;
  type: string;
  title: string;
  message: string;
  createdAtUtc: string;
  relatedUrl?: string | null;
}

@Injectable({
  providedIn: 'root',
})
export class NotificationService {
  private toastService = inject(ToastService);
  private eventSource: EventSource | null = null;
  readonly latestNotification = signal<RealtimeNotification | null>(null);

  connect(): void {
    if (this.eventSource || typeof EventSource === 'undefined') {
      return;
    }

    const stream = new EventSource(`${environment.apiUrl}/api/Notifications/stream`, {
      withCredentials: true,
    });

    stream.addEventListener('notification', (event: MessageEvent<string>) => {
      try {
        const parsed = JSON.parse(event.data) as RealtimeNotification;
        this.latestNotification.set(parsed);
        const text = `${parsed.title}: ${parsed.message}`;
        if (parsed.type === 'LeaveDecision') {
          this.toastService.showSuccess(text);
        } else {
          this.toastService.showInfo(text);
        }
      } catch {
        // Ignore malformed SSE frames
      }
    });

    stream.onerror = () => {
      // Browser EventSource retries automatically; clean close happens on disconnect()
    };

    this.eventSource = stream;
  }

  disconnect(): void {
    if (this.eventSource) {
      this.eventSource.close();
      this.eventSource = null;
    }
  }
}
