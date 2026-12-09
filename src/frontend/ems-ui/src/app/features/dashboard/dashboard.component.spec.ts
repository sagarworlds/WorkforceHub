import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { DashboardComponent } from './dashboard.component';
import { DashboardService } from './dashboard.service';
import { AuthService } from '../../core/services/auth.service';

describe('DashboardComponent', () => {
  it('displays live metrics from DashboardService instead of hardcoded values', async () => {
    const mockDashboardService = {
      getSummary: () =>
        of({
          employeeCount: 14,
          departmentCount: 4,
          pendingLeavesCount: 2,
          hasLinkedProfile: true,
          todayAttendanceStatus: 'Present'
        })
    };

    const mockAuthService = {
      getUserName: () => 'admin',
      isAdmin: () => true
    };

    await TestBed.configureTestingModule({
      imports: [DashboardComponent],
      providers: [
        provideRouter([]),
        { provide: DashboardService, useValue: mockDashboardService },
        { provide: AuthService, useValue: mockAuthService }
      ]
    }).compileComponents();

    const fixture = TestBed.createComponent(DashboardComponent);
    fixture.detectChanges();
    await fixture.whenStable();

    const component = fixture.componentInstance;
    expect(component.employeeCount).toBe(14);
    expect(component.departmentCount).toBe(4);
    expect(component.pendingLeavesCount).toBe(2);
    expect(component.todayAttendanceStatus).toBe('Present');
  });
});
