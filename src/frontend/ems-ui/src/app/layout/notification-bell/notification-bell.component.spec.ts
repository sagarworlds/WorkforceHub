import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { NotificationBellComponent } from './notification-bell.component';
import { NotificationService } from '../../core/services/notification.service';

describe('NotificationBellComponent', () => {
  let httpMock: HttpTestingController;
  let notificationService: NotificationService;

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [NotificationBellComponent],
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    }).compileComponents();

    httpMock = TestBed.inject(HttpTestingController);
    notificationService = TestBed.inject(NotificationService);
    notificationService.disconnect();
  });

  afterEach(() => {
    notificationService.disconnect();
    httpMock.verify();
  });

  it('hydrates recent notifications, toggles drawer, and marks items as read', async () => {
    const fixture = TestBed.createComponent(NotificationBellComponent);
    fixture.detectChanges();

    const btn = fixture.nativeElement.querySelector(
      '[data-testid="notification-bell-btn"]',
    ) as HTMLButtonElement;
    btn.click();

    const req = httpMock.expectOne((r) => r.url.endsWith('/api/Notifications/recent'));
    req.flush([
      {
        id: 'n-1',
        type: 'LeaveRequested',
        title: 'New Leave Request',
        message: 'Alice submitted Casual leave for 2 day(s).',
        createdAtUtc: new Date().toISOString(),
        relatedUrl: '/leave',
      },
    ]);

    fixture.detectChanges();
    await fixture.whenStable();

    const badge = fixture.nativeElement.querySelector(
      '[data-testid="notification-unread-badge"]',
    ) as HTMLElement;
    expect(badge.textContent?.trim()).toBe('1');
    expect(fixture.nativeElement.textContent).toContain('New Leave Request');

    const markBtn = fixture.nativeElement.querySelector('.mark-read-btn') as HTMLButtonElement;
    markBtn.click();
    fixture.detectChanges();

    expect(notificationService.unreadCount()).toBe(0);
    expect(
      fixture.nativeElement.querySelector('[data-testid="notification-unread-badge"]'),
    ).toBeNull();
  });
});
