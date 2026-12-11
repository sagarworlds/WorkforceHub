import { Component, effect, inject, OnDestroy, signal } from '@angular/core';
import { RouterOutlet } from '@angular/router';
import { CommonModule } from '@angular/common';
import { SidebarComponent } from './layout/sidebar/sidebar.component';
import { NotificationBellComponent } from './layout/notification-bell/notification-bell.component';
import { ToastContainerComponent } from './shared/components/toast-container/toast-container.component';
import { AuthService } from './core/services/auth.service';
import { NotificationService } from './core/services/notification.service';

@Component({
  selector: 'app-root',
  imports: [CommonModule, RouterOutlet, SidebarComponent, NotificationBellComponent, ToastContainerComponent],
  templateUrl: './app.html',
  styleUrl: './app.scss'
})
export class App implements OnDestroy {
  private authService = inject(AuthService);
  private notificationService = inject(NotificationService);
  protected readonly title = signal('ems-ui');

  constructor() {
    effect(() => {
      if (this.authService.isAuthenticated()) {
        this.notificationService.connect();
      } else {
        this.notificationService.disconnect();
      }
    });
  }

  isAuthenticated(): boolean {
    return this.authService.isAuthenticated();
  }

  organizationLabel(): string {
    const name = this.authService.getOrganizationName();
    const slug = this.authService.getOrganizationSlug();
    if (name && slug && slug !== 'default') {
      return `${name} (@${slug})`;
    }
    return name || 'Default Organization';
  }

  userName(): string {
    return this.authService.getUserName() || '';
  }

  userRole(): string {
    return this.authService.getRole() || '';
  }

  ngOnDestroy(): void {
    this.notificationService.disconnect();
  }
}
