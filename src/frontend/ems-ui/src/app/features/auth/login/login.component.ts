import { Component, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { catchError, of } from 'rxjs';
import { AuthService, SsoConfigResponse } from '../../../core/services/auth.service';
import { environment } from '../../../../environments/environment';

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
  private route = inject(ActivatedRoute, { optional: true });

  credentials = { username: '', password: '', organizationSlug: '' };
  mfaChallengeToken: string | null = null;
  mfaCode = '';
  useRecoveryCode = false;
  ssoConfig: SsoConfigResponse = { enabled: false, providerName: 'Single Sign-On' };
  errorMessage = '';
  isLoading = false;

  ngOnInit(): void {
    if (this.authService.isAuthenticated()) {
      this.router.navigate([this.authService.mustChangePassword() ? '/change-password' : '/dashboard']);
      return;
    }

    const params = this.route?.snapshot?.queryParamMap;
    const ssoError = params?.get('ssoError');
    const mfaChallenge = params?.get('mfaChallenge');
    if (ssoError) {
      this.errorMessage = ssoError;
    } else if (mfaChallenge) {
      this.mfaChallengeToken = mfaChallenge;
    }

    this.authService
      .getSsoConfig()
      .pipe(catchError(() => of<SsoConfigResponse>({ enabled: false, providerName: 'Single Sign-On' })))
      .subscribe((cfg) => {
        this.ssoConfig = cfg;
      });
  }

  onLogin(): void {
    if (this.isLoading) return;
    this.isLoading = true;
    this.errorMessage = '';

    const slug = this.credentials.organizationSlug.trim().toLowerCase();
    this.authService
      .login({
        username: this.credentials.username,
        password: this.credentials.password,
        organizationSlug: slug || undefined
      })
      .subscribe({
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

  onSsoLogin(): void {
    const slug = this.credentials.organizationSlug.trim().toLowerCase();
    const base = `${environment.apiUrl}/api/Auth/sso/login`;
    window.location.href = slug ? `${base}?organizationSlug=${encodeURIComponent(slug)}` : base;
  }
}
