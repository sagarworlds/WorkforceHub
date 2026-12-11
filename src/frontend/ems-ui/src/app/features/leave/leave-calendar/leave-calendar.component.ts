import { Component, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { catchError, forkJoin, of } from 'rxjs';
import { LeaveService, TeamLeaveCalendarItem } from '../leave.service';
import { DepartmentService, Department } from '../../departments/department.service';
import { Holiday, HolidayService, matchesHolidayDate } from '../../holidays/holiday.service';

interface CalendarDayCell {
  dateStr: string;
  dayNumber: number;
  inCurrentMonth: boolean;
  isToday: boolean;
  items: TeamLeaveCalendarItem[];
  holidays: Holiday[];
}

@Component({
  selector: 'app-leave-calendar',
  standalone: true,
  imports: [CommonModule, FormsModule],
  templateUrl: './leave-calendar.component.html',
  styleUrls: ['./leave-calendar.component.scss'],
})
export class LeaveCalendarComponent implements OnInit {
  private leaveService = inject(LeaveService);
  private departmentService = inject(DepartmentService);
  private holidayService = inject(HolidayService, { optional: true });

  readonly weekdayHeaders = ['Sun', 'Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat'];

  currentYear = new Date().getFullYear();
  currentMonth = new Date().getMonth() + 1;
  selectedDepartmentId = '';

  departments: Department[] = [];
  items: TeamLeaveCalendarItem[] = [];
  holidays: Holiday[] = [];
  cells: CalendarDayCell[] = [];
  isLoading = false;
  errorMessage = '';

  ngOnInit(): void {
    this.loadInitial();
  }

  get monthLabel(): string {
    return new Date(this.currentYear, this.currentMonth - 1, 1).toLocaleDateString(undefined, {
      month: 'long',
      year: 'numeric',
    });
  }

  loadInitial(): void {
    this.isLoading = true;
    this.errorMessage = '';

    const holidays$ = this.holidayService
      ? this.holidayService.getHolidays(this.currentYear).pipe(catchError(() => of([])))
      : of([] as Holiday[]);

    forkJoin({
      depts: this.departmentService.getDepartments().pipe(catchError(() => of([]))),
      holidays: holidays$,
      calendar: this.leaveService.getCalendar(
        this.currentYear,
        this.currentMonth,
        this.selectedDepartmentId || undefined,
      ),
    }).subscribe({
      next: ({ depts, holidays, calendar }) => {
        this.departments = depts;
        this.holidays = holidays;
        this.items = calendar;
        this.buildGrid();
        this.isLoading = false;
      },
      error: (err) => {
        this.errorMessage = err?.error?.detail || 'Failed to load team leave calendar.';
        this.isLoading = false;
      },
    });
  }

  loadCalendar(): void {
    this.isLoading = true;
    this.errorMessage = '';

    const holidays$ = this.holidayService
      ? this.holidayService.getHolidays(this.currentYear).pipe(catchError(() => of([])))
      : of([] as Holiday[]);

    forkJoin({
      holidays: holidays$,
      calendar: this.leaveService.getCalendar(
        this.currentYear,
        this.currentMonth,
        this.selectedDepartmentId || undefined,
      ),
    }).subscribe({
      next: ({ holidays, calendar }) => {
        this.holidays = holidays;
        this.items = calendar;
        this.buildGrid();
        this.isLoading = false;
      },
      error: (err) => {
        this.errorMessage = err?.error?.detail || 'Failed to load team leave calendar.';
        this.isLoading = false;
      },
    });
  }

  previousMonth(): void {
    if (this.currentMonth === 1) {
      this.currentMonth = 12;
      this.currentYear--;
    } else {
      this.currentMonth--;
    }
    this.loadCalendar();
  }

  nextMonth(): void {
    if (this.currentMonth === 12) {
      this.currentMonth = 1;
      this.currentYear++;
    } else {
      this.currentMonth++;
    }
    this.loadCalendar();
  }

  goToToday(): void {
    const now = new Date();
    this.currentYear = now.getFullYear();
    this.currentMonth = now.getMonth() + 1;
    this.loadCalendar();
  }

  onDepartmentChange(): void {
    this.loadCalendar();
  }

  private buildGrid(): void {
    const firstOfMonth = new Date(this.currentYear, this.currentMonth - 1, 1);
    const startOffset = firstOfMonth.getDay();
    const gridStart = new Date(this.currentYear, this.currentMonth - 1, 1 - startOffset);

    const now = new Date();
    const todayStr = `${now.getFullYear()}-${String(now.getMonth() + 1).padStart(2, '0')}-${String(now.getDate()).padStart(2, '0')}`;

    const result: CalendarDayCell[] = [];
    for (let i = 0; i < 42; i++) {
      const d = new Date(gridStart.getFullYear(), gridStart.getMonth(), gridStart.getDate() + i);
      const yyyy = d.getFullYear();
      const mm = String(d.getMonth() + 1).padStart(2, '0');
      const dd = String(d.getDate()).padStart(2, '0');
      const dateStr = `${yyyy}-${mm}-${dd}`;

      const matching = this.items.filter((item) => {
        const start = item.startDate.slice(0, 10);
        const end = item.endDate.slice(0, 10);
        return dateStr >= start && dateStr <= end;
      });

      const matchingHolidays = this.holidays.filter((holiday) =>
        matchesHolidayDate(dateStr, holiday),
      );

      result.push({
        dateStr,
        dayNumber: d.getDate(),
        inCurrentMonth: d.getMonth() + 1 === this.currentMonth,
        isToday: dateStr === todayStr,
        items: matching,
        holidays: matchingHolidays,
      });
    }

    this.cells = result;
  }
}
