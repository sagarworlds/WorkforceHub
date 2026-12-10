import { Component, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { RouterLink, Router } from '@angular/router';
import { Subscription } from 'rxjs';
import { EmployeeService, Employee, EmployeeInvite } from '../employee.service';
import { AuthService } from '../../../core/services/auth.service';
import { ToastService } from '../../../core/services/toast.service';
import { ConfirmDialogComponent } from '../../../shared/components/confirm-dialog/confirm-dialog.component';
import { PaginationComponent } from '../../../shared/components/pagination/pagination.component';

@Component({
  selector: 'app-employee-list',
  standalone: true,
  imports: [CommonModule, FormsModule, RouterLink, ConfirmDialogComponent, PaginationComponent],
  templateUrl: './employee-list.component.html',
  styleUrls: ['./employee-list.component.scss']
})
export class EmployeeListComponent implements OnInit {
  private employeeService = inject(EmployeeService);
  private authService = inject(AuthService);
  private toastService = inject(ToastService);
  private router = inject(Router);

  employees: Employee[] = [];
  totalItems = 0;
  hasLoadedOnce = false;
  searchTerm = '';
  linkFilter = '';
  currentPage = 1;
  readonly pageSize = 10;
  private loadSub?: Subscription;

  isLoading = false;
  errorMessage = '';
  isAdmin = false;

  pendingDeleteEmployee: Employee | null = null;
  isDeleting = false;
  activeInvite: EmployeeInvite | null = null;
  isGeneratingInvite = false;

  ngOnInit(): void {
    this.isAdmin = this.authService.isAdmin();
    this.loadEmployees();
  }

  get hasActiveFilter(): boolean {
    return !!(this.searchTerm.trim() || this.linkFilter);
  }

  loadEmployees(): void {
    this.loadSub?.unsubscribe();
    this.isLoading = true;
    this.errorMessage = '';
    this.loadSub = this.employeeService
      .getEmployeesPaged(this.currentPage, this.pageSize, this.searchTerm, this.linkFilter)
      .subscribe({
        next: (res) => {
          this.employees = res.items;
          this.totalItems = res.totalCount;
          this.hasLoadedOnce = true;
          this.isLoading = false;
        },
        error: (err) => {
          console.error('Error fetching employees', err);
          this.errorMessage = err?.error?.detail || 'Failed to load employees. Please try again.';
          this.isLoading = false;
        }
      });
  }

  onFilterChange(): void {
    this.currentPage = 1;
    this.loadEmployees();
  }

  onPageChange(page: number): void {
    this.currentPage = page;
    this.loadEmployees();
  }

  requestDelete(emp: Employee): void {
    this.pendingDeleteEmployee = emp;
  }

  cancelDelete(): void {
    this.pendingDeleteEmployee = null;
  }

  confirmDelete(): void {
    if (!this.pendingDeleteEmployee) return;
    const emp = this.pendingDeleteEmployee;
    this.isDeleting = true;

    this.employeeService.deleteEmployee(emp.id).subscribe({
      next: () => {
        this.isDeleting = false;
        this.pendingDeleteEmployee = null;
        this.toastService.showSuccess(`Removed employee ${emp.firstName} ${emp.lastName}.`);
        this.loadEmployees();
      },
      error: (err) => {
        this.isDeleting = false;
        this.pendingDeleteEmployee = null;
        this.toastService.showError(err?.error?.detail || 'Failed to delete employee.');
      }
    });
  }

  editEmployee(id: string): void {
    this.router.navigate(['/employees', id, 'edit']);
  }

  generateInvite(emp: Employee): void {
    if (this.isGeneratingInvite) return;
    this.isGeneratingInvite = true;
    this.employeeService.generateInvite(emp.id).subscribe({
      next: (invite) => {
        this.isGeneratingInvite = false;
        emp.hasPendingInvite = true;
        this.activeInvite = invite;
        this.toastService.showSuccess(`Generated invite code for ${invite.employeeName}.`);
      },
      error: (err) => {
        this.isGeneratingInvite = false;
        this.toastService.showError(err?.error?.detail || 'Failed to generate invitation code.');
      }
    });
  }

  closeInviteModal(): void {
    this.activeInvite = null;
  }

  copyInviteCode(): void {
    if (!this.activeInvite || typeof navigator === 'undefined' || !navigator.clipboard) return;
    navigator.clipboard.writeText(this.activeInvite.inviteCode);
    this.toastService.showSuccess('Invitation code copied to clipboard.');
  }
}
