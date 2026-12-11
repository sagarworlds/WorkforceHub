import { HttpClient } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { catchError, of } from 'rxjs';
import { environment } from '../../../environments/environment';
import { ToastService } from './toast.service';

export interface RealtimeNotification {
  id: string;
  type: string;
  title: string;
  message: string;
  createdAtUtc: string;
  relatedUrl?: string | null;
  read?: boolean;
}

const MAX_RECENT_NOTIFICATIONS = 50;

@Injectable({
  providedIn: 'root',
})
export class NotificationService {
  private toastService = inject(ToastService);
  private http = inject(HttpClient, { optional: true });
  private eventSource: EventSource | null = null;
  private hasLoadedRecent = false;

  readonly latestNotification = signal<RealtimeNotification | null>(null);
  readonly notifications = signal<RealtimeNotification[]>([]);
  readonly unreadCount = computed(() => this.notifications().filter((item) => !item.read).length);

  connect(): void {
    if (!this.hasLoadedRecent) {
      this.hasLoadedRecent = true;
      this.loadRecent();
    }

    if (this.eventSource || typeof EventSource === 'undefined') {
      return;
    }

    const stream = new EventSource(`${environment.apiUrl}/api/Notifications/stream`, {
      withCredentials: true,
    });

    stream.addEventListener('notification', (event: MessageEvent<string>) => {
      try {
        const parsed = JSON.parse(event.data) as RealtimeNotification;
        this.pushLiveNotification(parsed);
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

  loadRecent(): void {
    if (!this.http) {
      return;
    }

    this.http
      .get<RealtimeNotification[]>(`${environment.apiUrl}/api/Notifications/recent`, {
        withCredentials: true,
      })
      .pipe(catchError(() => of<RealtimeNotification[]>([])))
      .subscribe((recent) => {
        if (recent.length === 0) {
          return;
        }

        this.notifications.update((existing) => {
          const readIds = new Set(existing.filter((item) => item.read).map((item) => item.id));
          const merged = new Map<string, RealtimeNotification>();

          for (const item of existing) {
            merged.set(item.id, item);
          }

          for (const item of recent) {
            const current = merged.get(item.id);
            merged.set(item.id, {
              ...item,
              read: current?.read ?? readIds.has(item.id),
            });
          }

          return Array.from(merged.values())
            .sort((a, b) => Date.parse(b.createdAtUtc) - Date.parse(a.createdAtUtc))
            .slice(0, MAX_RECENT_NOTIFICATIONS);
        });
      });
  }

  markRead(id: string): void {
    this.notifications.update((list) =>
      list.map((item) => (item.id === id ? { ...item, read: true } : item)),
    );
  }

  markAllRead(): void {
    this.notifications.update((list) => list.map((item) => ({ ...item, read: true })));
  }

  disconnect(): void {
    if (this.eventSource) {
      this.eventSource.close();
      this.eventSource = null;
    }
    this.hasLoadedRecent = false;
    this.latestNotification.set(null);
    this.notifications.set([]);
  }

  private pushLiveNotification(notification: RealtimeNotification): void {
    const incoming: RealtimeNotification = { ...notification, read: false };
    this.latestNotification.set(incoming);

    this.notifications.update((existing) => {
      const deduped = existing.filter((item) => item.id !== incoming.id);
      return [incoming, ...deduped].slice(0, MAX_RECENT_NOTIFICATIONS);
    });
  }
}
