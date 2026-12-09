import { Component, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { RouterLink, Router } from '@angular/router';
import { DepartmentService, Department } from '../department.service';
import { AuthService } from '../../../core/services/auth.service';
import { ToastService } from '../../../core/services/toast.service';
import { ConfirmDialogComponent } from '../../../shared/components/confirm-dialog/confirm-dialog.component';
import { PaginationComponent } from '../../../shared/components/pagination/pagination.component';

@Component({
  selector: 'app-department-list',
  standalone: true,
  imports: [CommonModule, FormsModule, RouterLink, ConfirmDialogComponent, PaginationComponent],
  templateUrl: './department-list.component.html',
  styleUrls: ['./department-list.component.scss']
})
export class DepartmentListComponent implements OnInit {
  private departmentService = inject(DepartmentService);
  private authService = inject(AuthService);
  private toastService = inject(ToastService);
  private router = inject(Router);

  departments: Department[] = [];
  searchTerm = '';
  currentPage = 1;
  readonly pageSize = 10;

  isLoading = false;
  errorMessage = '';
  isAdmin = false;

  pendingDeleteDept: Department | null = null;
  isDeleting = false;

  ngOnInit(): void {
    this.isAdmin = this.authService.isAdmin();
    this.loadDepartments();
  }

  get filteredDepartments(): Department[] {
    const query = this.searchTerm.trim().toLowerCase();
    if (!query) return this.departments;
    return this.departments.filter(d =>
      d.name.toLowerCase().includes(query) ||
      (d.description?.toLowerCase().includes(query) ?? false)
    );
  }

  get pagedDepartments(): Department[] {
    const start = (this.currentPage - 1) * this.pageSize;
    return this.filteredDepartments.slice(start, start + this.pageSize);
  }

  loadDepartments(): void {
    this.isLoading = true;
    this.errorMessage = '';
    this.departmentService.getDepartments().subscribe({
      next: (data) => {
        this.departments = data;
        this.isLoading = false;
      },
      error: (err) => {
        console.error('Error fetching departments', err);
        this.errorMessage = err?.error?.detail || 'Failed to load departments. Please try again.';
        this.isLoading = false;
      }
    });
  }

  onFilterChange(): void {
    this.currentPage = 1;
  }

  requestDelete(dept: Department): void {
    this.pendingDeleteDept = dept;
  }

  get deleteConfirmMessage(): string {
    return `Are you sure you want to delete department '${this.pendingDeleteDept?.name || ''}'?`;
  }

  cancelDelete(): void {
    this.pendingDeleteDept = null;
  }

  confirmDelete(): void {
    if (!this.pendingDeleteDept) return;
    const dept = this.pendingDeleteDept;
    this.isDeleting = true;

    this.departmentService.deleteDepartment(dept.id).subscribe({
      next: () => {
        this.isDeleting = false;
        this.pendingDeleteDept = null;
        this.toastService.showSuccess(`Deleted department '${dept.name}'.`);
        this.loadDepartments();
      },
      error: (err) => {
        this.isDeleting = false;
        this.pendingDeleteDept = null;
        this.toastService.showError(err?.error?.detail || 'Failed to delete department.');
      }
    });
  }

  editDepartment(id: string): void {
    this.router.navigate(['/departments', id, 'edit']);
  }
}
