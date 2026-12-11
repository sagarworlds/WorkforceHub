import { CommonModule } from '@angular/common';
import { Component, OnInit, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { AuthService } from '../../core/services/auth.service';
import { ToastService } from '../../core/services/toast.service';
import { CreateHoliday, Holiday, HolidayService } from './holiday.service';

@Component({
  selector: 'app-holidays',
  standalone: true,
  imports: [CommonModule, FormsModule],
  templateUrl: './holidays.component.html',
  styleUrls: ['./holidays.component.scss'],
})
export class HolidaysComponent implements OnInit {
  private holidayService = inject(HolidayService);
  private authService = inject(AuthService);
  private toastService = inject(ToastService);

  holidays: Holiday[] = [];
  selectedYear = new Date().getFullYear();
  readonly yearOptions = [
    this.selectedYear - 1,
    this.selectedYear,
    this.selectedYear + 1,
    this.selectedYear + 2,
  ];

  isAdmin = false;
  isLoading = false;
  isSubmitting = false;
  deletingId: string | null = null;
  errorMessage = '';

  newHoliday: CreateHoliday = {
    name: '',
    date: `${this.selectedYear}-12-25`,
    isRecurringAnnually: true,
    description: null,
  };

  ngOnInit(): void {
    this.isAdmin = this.authService.isAdmin();
    this.loadHolidays();
  }

  loadHolidays(): void {
    this.isLoading = true;
    this.errorMessage = '';
    this.holidayService.getHolidays(this.selectedYear).subscribe({
      next: (data) => {
        this.holidays = data;
        this.isLoading = false;
      },
      error: (err) => {
        this.errorMessage = err?.error?.detail || 'Failed to load company holidays.';
        this.isLoading = false;
      },
    });
  }

  onCreateHoliday(): void {
    if (!this.newHoliday.name.trim() || !this.newHoliday.date || this.isSubmitting) {
      return;
    }

    this.isSubmitting = true;
    this.errorMessage = '';

    this.holidayService
      .createHoliday({
        name: this.newHoliday.name.trim(),
        date: `${this.newHoliday.date}T00:00:00Z`,
        isRecurringAnnually: this.newHoliday.isRecurringAnnually,
        description: this.newHoliday.description?.trim() || null,
      })
      .subscribe({
        next: () => {
          this.isSubmitting = false;
          this.toastService.showSuccess('Company holiday added.');
          this.newHoliday.name = '';
          this.newHoliday.description = null;
          this.loadHolidays();
        },
        error: (err) => {
          this.isSubmitting = false;
          this.errorMessage = err?.error?.detail || 'Failed to create company holiday.';
        },
      });
  }

  onDeleteHoliday(id: string): void {
    if (this.deletingId) {
      return;
    }
    this.deletingId = id;
    this.errorMessage = '';

    this.holidayService.deleteHoliday(id).subscribe({
      next: () => {
        this.deletingId = null;
        this.toastService.showSuccess('Company holiday removed.');
        this.loadHolidays();
      },
      error: (err) => {
        this.deletingId = null;
        this.errorMessage = err?.error?.detail || 'Failed to delete holiday.';
      },
    });
  }

  formatDate(isoDate: string): string {
    const [yyyy, mm, dd] = isoDate.slice(0, 10).split('-').map(Number);
    if (!yyyy || !mm || !dd) {
      return isoDate;
    }
    return new Date(yyyy, mm - 1, dd).toLocaleDateString([], {
      weekday: 'short',
      year: 'numeric',
      month: 'short',
      day: 'numeric',
    });
  }
}
