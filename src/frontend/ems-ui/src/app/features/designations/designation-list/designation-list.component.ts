import { Component, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { RouterLink, Router } from '@angular/router';
import { DesignationService, Designation } from '../designation.service';
import { AuthService } from '../../../core/services/auth.service';
import { ToastService } from '../../../core/services/toast.service';
import { ConfirmDialogComponent } from '../../../shared/components/confirm-dialog/confirm-dialog.component';
import { PaginationComponent } from '../../../shared/components/pagination/pagination.component';

@Component({
  selector: 'app-designation-list',
  standalone: true,
  imports: [CommonModule, FormsModule, RouterLink, ConfirmDialogComponent, PaginationComponent],
  templateUrl: './designation-list.component.html',
  styleUrls: ['./designation-list.component.scss']
})
export class DesignationListComponent implements OnInit {
  private designationService = inject(DesignationService);
  private authService = inject(AuthService);
  private toastService = inject(ToastService);
  private router = inject(Router);

  designations: Designation[] = [];
  searchTerm = '';
  currentPage = 1;
  readonly pageSize = 10;

  isLoading = false;
  errorMessage = '';
  isAdmin = false;

  pendingDeleteDesig: Designation | null = null;
  isDeleting = false;

  ngOnInit(): void {
    this.isAdmin = this.authService.isAdmin();
    this.loadDesignations();
  }

  get filteredDesignations(): Designation[] {
    const query = this.searchTerm.trim().toLowerCase();
    if (!query) return this.designations;
    return this.designations.filter(d =>
      d.name.toLowerCase().includes(query) ||
      (d.description?.toLowerCase().includes(query) ?? false)
    );
  }

  get pagedDesignations(): Designation[] {
    const start = (this.currentPage - 1) * this.pageSize;
    return this.filteredDesignations.slice(start, start + this.pageSize);
  }

  loadDesignations(): void {
    this.isLoading = true;
    this.errorMessage = '';
    this.designationService.getDesignations().subscribe({
      next: (data) => {
        this.designations = data;
        this.isLoading = false;
      },
      error: (err) => {
        console.error('Error fetching designations', err);
        this.errorMessage = err?.error?.detail || 'Failed to load designations. Please try again.';
        this.isLoading = false;
      }
    });
  }

  onFilterChange(): void {
    this.currentPage = 1;
  }

  requestDelete(desig: Designation): void {
    this.pendingDeleteDesig = desig;
  }

  get deleteConfirmMessage(): string {
    return `Are you sure you want to delete designation '${this.pendingDeleteDesig?.name || ''}'?`;
  }

  cancelDelete(): void {
    this.pendingDeleteDesig = null;
  }

  confirmDelete(): void {
    if (!this.pendingDeleteDesig) return;
    const desig = this.pendingDeleteDesig;
    this.isDeleting = true;

    this.designationService.deleteDesignation(desig.id).subscribe({
      next: () => {
        this.isDeleting = false;
        this.pendingDeleteDesig = null;
        this.toastService.showSuccess(`Deleted designation '${desig.name}'.`);
        this.loadDesignations();
      },
      error: (err) => {
        this.isDeleting = false;
        this.pendingDeleteDesig = null;
        this.toastService.showError(err?.error?.detail || 'Failed to delete designation.');
      }
    });
  }

  editDesignation(id: string): void {
    this.router.navigate(['/designations', id, 'edit']);
  }
}
