import { Component, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { RouterLink } from '@angular/router';
import { DashboardService } from './dashboard.service';
import { AuthService } from '../../core/services/auth.service';

@Component({
  selector: 'app-dashboard',
  standalone: true,
  imports: [CommonModule, RouterLink],
  templateUrl: './dashboard.component.html',
  styleUrls: ['./dashboard.component.scss']
})
export class DashboardComponent implements OnInit {
  private dashboardService = inject(DashboardService);
  private authService = inject(AuthService);

  employeeCount = 0;
  departmentCount = 0;
  pendingLeavesCount = 0;
  hasLinkedProfile = true;
  todayAttendanceStatus: string | null = null;
  userName = '';
  isAdmin = false;
  canReviewTeam = false;
  isLoading = false;
  errorMessage = '';

  ngOnInit(): void {
    this.userName = this.authService.getUserName() || 'User';
    this.isAdmin = this.authService.isAdmin();
    this.canReviewTeam = typeof this.authService.canReviewTeam === 'function'
      ? this.authService.canReviewTeam()
      : this.isAdmin;
    this.loadStats();
  }

  loadStats(): void {
    this.isLoading = true;
    this.errorMessage = '';

    this.dashboardService.getSummary().subscribe({
      next: (summary) => {
        this.employeeCount = summary.employeeCount ?? 0;
        this.departmentCount = summary.departmentCount;
        this.pendingLeavesCount = summary.pendingLeavesCount;
        this.hasLinkedProfile = summary.hasLinkedProfile;
        this.todayAttendanceStatus = summary.todayAttendanceStatus;
        this.isLoading = false;
      },
      error: (err) => {
        console.error('Failed to load dashboard metrics', err);
        this.errorMessage = 'Failed to load dashboard metrics.';
        this.isLoading = false;
      }
    });
  }
}
