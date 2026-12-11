import { CommonModule } from '@angular/common';
import { Component, ElementRef, HostListener, inject } from '@angular/core';
import { Router } from '@angular/router';
import {
  NotificationService,
  RealtimeNotification,
} from '../../core/services/notification.service';

@Component({
  selector: 'app-notification-bell',
  standalone: true,
  imports: [CommonModule],
  templateUrl: './notification-bell.component.html',
  styleUrls: ['./notification-bell.component.scss'],
})
export class NotificationBellComponent {
  private notificationService = inject(NotificationService);
  private router = inject(Router);
  private hostElement = inject(ElementRef<HTMLElement>);

  readonly notifications = this.notificationService.notifications;
  readonly unreadCount = this.notificationService.unreadCount;
  drawerOpen = false;

  @HostListener('document:click', ['$event'])
  onDocumentClick(event: MouseEvent): void {
    if (this.drawerOpen && !this.hostElement.nativeElement.contains(event.target as Node)) {
      this.drawerOpen = false;
    }
  }

  toggleDrawer(): void {
    this.drawerOpen = !this.drawerOpen;
    if (this.drawerOpen) {
      this.notificationService.loadRecent();
    }
  }

  markAllRead(): void {
    this.notificationService.markAllRead();
  }

  onSelectNotification(item: RealtimeNotification): void {
    this.notificationService.markRead(item.id);
    if (item.relatedUrl) {
      this.drawerOpen = false;
      this.router.navigateByUrl(item.relatedUrl);
    }
  }

  formatTimestamp(utcIso: string): string {
    const date = new Date(utcIso);
    if (Number.isNaN(date.getTime())) {
      return '';
    }
    return date.toLocaleString([], {
      month: 'short',
      day: 'numeric',
      hour: '2-digit',
      minute: '2-digit',
    });
  }
}
