import { Component, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { AuthService } from '../../../core/services/auth.service';

@Component({
  selector: 'app-login',
  standalone: true,
  imports: [CommonModule, FormsModule, RouterLink],
  templateUrl: './login.component.html',
  styleUrls: ['./login.component.scss']
})
export class LoginComponent implements OnInit {
  private authService = inject(AuthService);
  private router = inject(Router);

  credentials = { username: '', password: '' };
  mfaChallengeToken: string | null = null;
  mfaCode = '';
  useRecoveryCode = false;
  errorMessage = '';
  isLoading = false;

  ngOnInit(): void {
    if (this.authService.isAuthenticated()) {
      this.router.navigate([this.authService.mustChangePassword() ? '/change-password' : '/dashboard']);
    }
  }

  onLogin(): void {
    if (this.isLoading) return;
    this.isLoading = true;
    this.errorMessage = '';

    this.authService.login(this.credentials).subscribe({
      next: (res) => {
        this.isLoading = false;
        if (res.requiresTwoFactor && res.twoFactorChallengeToken) {
          this.mfaChallengeToken = res.twoFactorChallengeToken;
          this.mfaCode = '';
          this.useRecoveryCode = false;
          return;
        }
        this.router.navigate([res.mustChangePassword ? '/change-password' : '/dashboard']);
      },
      error: (err) => {
        this.isLoading = false;
        this.errorMessage = err?.error?.detail || 'Invalid username or password';
      }
    });
  }

  onVerifyTwoFactor(): void {
    if (this.isLoading || !this.mfaChallengeToken) return;
    this.isLoading = true;
    this.errorMessage = '';

    this.authService
      .verifyTwoFactor({
        challengeToken: this.mfaChallengeToken,
        code: this.mfaCode.trim(),
        isRecoveryCode: this.useRecoveryCode
      })
      .subscribe({
        next: (res) => {
          this.isLoading = false;
          this.router.navigate([res.mustChangePassword ? '/change-password' : '/dashboard']);
        },
        error: (err) => {
          this.isLoading = false;
          this.errorMessage = err?.error?.detail || 'Invalid authenticator or recovery code';
        }
      });
  }

  cancelTwoFactor(): void {
    this.mfaChallengeToken = null;
    this.mfaCode = '';
    this.useRecoveryCode = false;
    this.errorMessage = '';
  }
}
