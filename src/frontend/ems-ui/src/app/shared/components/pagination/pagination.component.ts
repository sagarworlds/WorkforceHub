import { Component, EventEmitter, Input, Output } from '@angular/core';
import { CommonModule } from '@angular/common';

@Component({
  selector: 'app-pagination',
  standalone: true,
  imports: [CommonModule],
  template: `
    @if (totalItems > 0) {
      <div class="pagination-bar">
        <span class="pagination-summary">
          Showing {{ startItem }}–{{ endItem }} of {{ totalItems }}
        </span>
        @if (totalPages > 1) {
          <div class="pagination-controls">
            <button
              type="button"
              class="btn btn-secondary btn-sm"
              [disabled]="currentPage <= 1"
              (click)="selectPage(currentPage - 1)"
            >
              Previous
            </button>
            <span class="pagination-page-indicator">Page {{ currentPage }} of {{ totalPages }}</span>
            <button
              type="button"
              class="btn btn-secondary btn-sm"
              [disabled]="currentPage >= totalPages"
              (click)="selectPage(currentPage + 1)"
            >
              Next
            </button>
          </div>
        }
      </div>
    }
  `
})
export class PaginationComponent {
  @Input() totalItems = 0;
  @Input() currentPage = 1;
  @Input() pageSize = 10;

  @Output() pageChange = new EventEmitter<number>();

  get totalPages(): number {
    return Math.max(1, Math.ceil(this.totalItems / this.pageSize));
  }

  get startItem(): number {
    if (this.totalItems === 0) return 0;
    return (this.currentPage - 1) * this.pageSize + 1;
  }

  get endItem(): number {
    return Math.min(this.totalItems, this.currentPage * this.pageSize);
  }

  selectPage(page: number): void {
    if (page >= 1 && page <= this.totalPages && page !== this.currentPage) {
      this.pageChange.emit(page);
    }
  }
}
