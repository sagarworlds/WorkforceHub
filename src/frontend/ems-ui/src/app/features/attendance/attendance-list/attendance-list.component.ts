import { Component, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { catchError, forkJoin, of, Subscription } from 'rxjs';
import { AttendanceService, Attendance, CreateAttendance, UpdateAttendance } from '../attendance.service';
import { EmployeeService, Employee } from '../../employees/employee.service';
import { AuthService } from '../../../core/services/auth.service';
import { ToastService } from '../../../core/services/toast.service';
import { triggerBlobDownload } from '../../../core/utils/download.util';
import { PaginationComponent } from '../../../shared/components/pagination/pagination.component';

@Component({
  selector: 'app-attendance-list',
  standalone: true,
  imports: [CommonModule, FormsModule, PaginationComponent],
  templateUrl: './attendance-list.component.html',
  styleUrls: ['./attendance-list.component.scss']
})
export class AttendanceListComponent implements OnInit {
  private attendanceService = inject(AttendanceService);
  private employeeService = inject(EmployeeService);
  private authService = inject(AuthService);
  private toastService = inject(ToastService);

  records: Attendance[] = [];
  totalItems = 0;
  employees: Employee[] = [];
  selfEmployeeId: string | null = null;
  selectedEmployeeId = '';
  currentEmployee: Employee | null = null;
  statusFilter = '';
  currentPage = 1;
  readonly pageSize = 10;
  timesheetMonth = new Date().toISOString().slice(0, 7);
  private loadSub?: Subscription;

  isLoading = false;
  isActionLoading = false;
  isExporting = false;
  errorMessage = '';
  isAdmin = false;
  canReviewTeam = false;
  remarksText = '';

  todayRecord: Attendance | null = null;
  hasCheckedInToday = false;
  hasCheckedOutToday = false;

  ngOnInit(): void {
    this.isAdmin = this.authService.isAdmin();
    this.canReviewTeam = typeof this.authService.canReviewTeam === 'function'
      ? this.authService.canReviewTeam()
      : this.isAdmin;
    if (this.canReviewTeam) {
      this.loadAllEmployees();
    } else {
      this.loadSelfEmployee();
    }
  }

  canClockSelected(): boolean {
    return this.isAdmin || (!!this.currentEmployee && this.currentEmployee.id === this.selfEmployeeId);
  }

  loadAllEmployees(): void {
    this.isLoading = true;
    forkJoin({
      emps: this.employeeService.getEmployees(),
      self: this.employeeService.getMe().pipe(catchError(() => of(null)))
    }).subscribe({
      next: ({ emps, self }) => {
        this.employees = emps;
        this.selfEmployeeId = self?.id ?? null;

        if (self) {
          this.selectedEmployeeId = self.id;
          this.onEmployeeChange();
        } else if (emps.length > 0) {
          this.selectedEmployeeId = emps[0].id;
          this.onEmployeeChange();
        } else {
          this.isLoading = false;
        }
      },
      error: (err) => {
        console.error('Failed to load employees', err);
        this.errorMessage = err?.error?.detail || 'Failed to load employee list.';
        this.isLoading = false;
      }
    });
  }

  loadSelfEmployee(): void {
    this.isLoading = true;
    this.employeeService.getMe().subscribe({
      next: (emp) => {
        this.selfEmployeeId = emp.id;
        this.currentEmployee = emp;
        this.selectedEmployeeId = emp.id;
        this.loadAttendanceRecords(emp.id);
      },
      error: (err) => {
        console.error('Failed to get self profile', err);
        this.errorMessage = err?.error?.detail || 'Failed to fetch your profile information.';
        this.isLoading = false;
      }
    });
  }

  onEmployeeChange(): void {
    if (!this.selectedEmployeeId) return;
    this.currentPage = 1;
    this.currentEmployee = this.employees.find(e => e.id === this.selectedEmployeeId) || null;
    this.loadAttendanceRecords(this.selectedEmployeeId);
  }

  onFilterChange(): void {
    this.currentPage = 1;
    if (this.selectedEmployeeId) {
      this.loadAttendanceRecords(this.selectedEmployeeId, false);
    }
  }

  onPageChange(page: number): void {
    this.currentPage = page;
    if (this.selectedEmployeeId) {
      this.loadAttendanceRecords(this.selectedEmployeeId, false);
    }
  }

  exportCsv(allEmployees = false): void {
    this.isExporting = true;
    const empId = allEmployees ? undefined : (this.selectedEmployeeId || undefined);

    this.attendanceService.exportCsv(empId).subscribe({
      next: (blob) => {
        this.isExporting = false;
        triggerBlobDownload(blob, `attendance-${new Date().toISOString().slice(0, 10)}.csv`);
        this.toastService.showSuccess('Attendance report exported.');
      },
      error: (err) => {
        this.isExporting = false;
        this.toastService.showError(err?.error?.detail || 'Failed to export attendance report.');
      }
    });
  }

  exportTimesheetCsv(): void {
    if (!this.timesheetMonth || this.isExporting) return;
    const [yrStr, moStr] = this.timesheetMonth.split('-');
    const year = Number(yrStr);
    const month = Number(moStr);
    if (!year || !month) return;

    this.isExporting = true;
    this.attendanceService.exportTimesheetCsv(year, month).subscribe({
      next: (blob) => {
        this.isExporting = false;
        triggerBlobDownload(blob, `monthly-timesheet-${this.timesheetMonth}.csv`);
        this.toastService.showSuccess('Monthly timesheet exported.');
      },
      error: (err) => {
        this.isExporting = false;
        this.toastService.showError(err?.error?.detail || 'Failed to export monthly timesheet.');
      }
    });
  }

  loadAttendanceRecords(employeeId: string, includeToday = true): void {
    this.loadSub?.unsubscribe();
    this.isLoading = true;
    this.errorMessage = '';

    const paged$ = this.attendanceService.getPaged(
      this.currentPage,
      this.pageSize,
      employeeId,
      this.statusFilter || undefined
    );

    if (includeToday) {
      this.loadSub = forkJoin({
        paged: paged$,
        today: this.attendanceService.getToday(employeeId).pipe(catchError(() => of(null)))
      }).subscribe({
        next: ({ paged, today }) => {
          this.records = paged.items;
          this.totalItems = paged.totalCount;
          this.applyTodayRecord(today);
          this.isLoading = false;
        },
        error: (err) => {
          console.error('Failed to load attendance logs', err);
          this.errorMessage = err?.error?.detail || 'Failed to load attendance records.';
          this.isLoading = false;
        }
      });
    } else {
      this.loadSub = paged$.subscribe({
        next: (paged) => {
          this.records = paged.items;
          this.totalItems = paged.totalCount;
          this.isLoading = false;
        },
        error: (err) => {
          console.error('Failed to load attendance logs', err);
          this.errorMessage = err?.error?.detail || 'Failed to load attendance records.';
          this.isLoading = false;
        }
      });
    }
  }

  private applyTodayRecord(record: Attendance | null): void {
    this.todayRecord = record;
    this.hasCheckedInToday = !!record;
    this.hasCheckedOutToday = !!(record && record.checkOutTime);
  }

  onCheckIn(): void {
    if (!this.selectedEmployeeId) return;
    this.isActionLoading = true;
    this.errorMessage = '';

    const now = new Date();
    const limitTime = new Date();
    limitTime.setHours(9, 15, 0, 0);
    const status = now.getTime() > limitTime.getTime() ? 'Late' : 'Present';

    const payload: CreateAttendance = {
      employeeId: this.selectedEmployeeId,
      date: now.toISOString(),
      checkInTime: now.toISOString(),
      status: status,
      remarks: this.remarksText || null
    };

    this.attendanceService.recordAttendance(payload).subscribe({
      next: () => {
        this.remarksText = '';
        this.isActionLoading = false;
        this.toastService.showSuccess('Clock-in recorded.');
        this.loadAttendanceRecords(this.selectedEmployeeId);
      },
      error: (err) => {
        console.error('Failed to check in', err);
        this.errorMessage = err?.error?.detail || 'Failed to record check-in.';
        this.isActionLoading = false;
      }
    });
  }

  onCheckOut(): void {
    if (!this.todayRecord) return;
    this.isActionLoading = true;
    this.errorMessage = '';

    const now = new Date();
    const payload: UpdateAttendance = {
      checkOutTime: now.toISOString(),
      status: this.todayRecord.status,
      remarks: this.remarksText || this.todayRecord.remarks
    };

    this.attendanceService.updateAttendance(this.todayRecord.id, payload).subscribe({
      next: () => {
        this.remarksText = '';
        this.isActionLoading = false;
        this.toastService.showSuccess('Clock-out recorded.');
        this.loadAttendanceRecords(this.selectedEmployeeId);
      },
      error: (err) => {
        console.error('Failed to check out', err);
        this.errorMessage = err?.error?.detail || 'Failed to record check-out.';
        this.isActionLoading = false;
      }
    });
  }

  formatTime(timeStr: string | null): string {
    if (!timeStr) return '-';
    const date = new Date(timeStr);
    return date.toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' });
  }

  formatDate(dateStr: string): string {
    return new Date(dateStr).toLocaleDateString([], { weekday: 'short', year: 'numeric', month: 'short', day: 'numeric' });
  }

  getStatusClass(status: string): string {
    switch (status) {
      case 'Present': return 'badge-success';
      case 'Late': return 'badge-warning';
      case 'Absent': return 'badge-danger';
      case 'HalfDay': return 'badge-info';
      default: return '';
    }
  }
}
