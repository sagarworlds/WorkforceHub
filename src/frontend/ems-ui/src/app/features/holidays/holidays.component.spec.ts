import { TestBed } from '@angular/core/testing';
import { of } from 'rxjs';
import { HolidaysComponent } from './holidays.component';
import { HolidayService } from './holiday.service';
import { AuthService } from '../../core/services/auth.service';
import { ToastService } from '../../core/services/toast.service';

describe('HolidaysComponent', () => {
  it('renders holidays list and allows Admin to add a company holiday', async () => {
    const holidays = [
      {
        id: 'hol-1',
        name: 'New Year Day',
        date: '2026-01-01T00:00:00Z',
        isRecurringAnnually: true,
        description: 'Public holiday',
      },
    ];

    const mockHolidayService = {
      getHolidays: () => of(holidays),
      createHoliday: (payload: { name: string; date: string; isRecurringAnnually: boolean }) =>
        of({
          id: 'hol-2',
          name: payload.name,
          date: payload.date,
          isRecurringAnnually: payload.isRecurringAnnually,
          description: null,
        }),
      deleteHoliday: () => of(void 0),
    };

    const mockAuthService = { isAdmin: () => true };
    const mockToastService = { showSuccess: () => void 0, showError: () => void 0 };

    await TestBed.configureTestingModule({
      imports: [HolidaysComponent],
      providers: [
        { provide: HolidayService, useValue: mockHolidayService },
        { provide: AuthService, useValue: mockAuthService },
        { provide: ToastService, useValue: mockToastService },
      ],
    }).compileComponents();

    const fixture = TestBed.createComponent(HolidaysComponent);
    fixture.detectChanges();
    await fixture.whenStable();

    const el = fixture.nativeElement as HTMLElement;
    expect(el.textContent).toContain('New Year Day');
    expect(el.textContent).toContain('Annual');
    expect(el.querySelector('#holidayName')).toBeTruthy();

    fixture.componentInstance.newHoliday.name = 'Foundation Day';
    fixture.componentInstance.newHoliday.date = '2026-08-15';
    fixture.componentInstance.onCreateHoliday();
    expect(fixture.componentInstance.errorMessage).toBe('');
  });
});
