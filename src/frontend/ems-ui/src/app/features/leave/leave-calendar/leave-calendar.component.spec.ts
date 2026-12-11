import { TestBed } from '@angular/core/testing';
import { of } from 'rxjs';
import { LeaveCalendarComponent } from './leave-calendar.component';
import { LeaveService } from '../leave.service';
import { DepartmentService } from '../../departments/department.service';
import { HolidayService } from '../../holidays/holiday.service';

describe('LeaveCalendarComponent', () => {
  it('renders a 42-day grid with approved leaves and company holidays', async () => {
    const now = new Date();
    const year = now.getFullYear();
    const month = now.getMonth() + 1;
    const yyyy = String(year);
    const mm = String(month).padStart(2, '0');

    const mockLeaveService = {
      getCalendar: () =>
        of([
          {
            id: 'cal-1',
            employeeId: 'emp-1',
            employeeName: 'Alice Worker',
            departmentId: 'dept-1',
            departmentName: 'Engineering',
            leaveType: 'Casual',
            startDate: `${yyyy}-${mm}-10T00:00:00Z`,
            endDate: `${yyyy}-${mm}-11T00:00:00Z`,
            totalDays: 2,
          },
        ]),
    };

    const mockDeptService = {
      getDepartments: () =>
        of([{ id: 'dept-1', name: 'Engineering', description: null, isActive: true }]),
    };

    const mockHolidayService = {
      getHolidays: () =>
        of([
          {
            id: 'hol-1',
            name: 'Company Summit Day',
            date: `${yyyy}-${mm}-15T00:00:00Z`,
            isRecurringAnnually: false,
            description: 'Paid holiday',
          },
        ]),
    };

    await TestBed.configureTestingModule({
      imports: [LeaveCalendarComponent],
      providers: [
        { provide: LeaveService, useValue: mockLeaveService },
        { provide: DepartmentService, useValue: mockDeptService },
        { provide: HolidayService, useValue: mockHolidayService },
      ],
    }).compileComponents();

    const fixture = TestBed.createComponent(LeaveCalendarComponent);
    fixture.detectChanges();
    await fixture.whenStable();

    const comp = fixture.componentInstance;
    expect(comp.cells.length).toBe(42);
    const matchingCells = comp.cells.filter((c) => c.items.length > 0);
    expect(matchingCells.length).toBe(2);
    expect(matchingCells[0].items[0].employeeName).toBe('Alice Worker');

    const holidayCells = comp.cells.filter((c) => c.holidays.length > 0);
    expect(holidayCells.length).toBe(1);
    expect(holidayCells[0].holidays[0].name).toBe('Company Summit Day');

    const el = fixture.nativeElement as HTMLElement;
    expect(el.textContent).toContain('Alice Worker · Casual');
    expect(el.textContent).toContain('Company Summit Day');
  });
});
