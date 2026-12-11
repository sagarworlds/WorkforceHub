import { createHmac } from 'node:crypto';
import { test, expect } from '@playwright/test';

function generateTotp(base32Secret: string): string {
  const alphabet = 'ABCDEFGHIJKLMNOPQRSTUVWXYZ234567';
  const cleaned = base32Secret.trim().replace(/=+$/g, '').toUpperCase();
  let bits = 0;
  let value = 0;
  const bytes: number[] = [];

  for (const ch of cleaned) {
    const idx = alphabet.indexOf(ch);
    if (idx === -1) throw new Error(`Invalid Base32 char: ${ch}`);
    value = (value << 5) | idx;
    bits += 5;
    if (bits >= 8) {
      bytes.push((value >>> (bits - 8)) & 0xff);
      bits -= 8;
    }
  }

  const counter = BigInt(Math.floor(Date.now() / 1000 / 30));
  const counterBuf = Buffer.alloc(8);
  counterBuf.writeBigUInt64BE(counter);

  const hmac = createHmac('sha1', Buffer.from(bytes)).update(counterBuf).digest();
  const offset = hmac[hmac.length - 1] & 0x0f;
  const code =
    (((hmac[offset] & 0x7f) << 24) |
      ((hmac[offset + 1] & 0xff) << 16) |
      ((hmac[offset + 2] & 0xff) << 8) |
      (hmac[offset + 3] & 0xff)) %
    1_000_000;

  return code.toString().padStart(6, '0');
}

test.describe('WorkforceHub E2E', () => {
  test('admin setup, employee auto-link registration, attendance, leave approval, and audit logs', async ({ page }) => {
    // 1. Login as seeded Admin
    await page.goto('/login');
    await page.fill('#username', 'admin');
    await page.fill('#password', 'Admin123!');
    await page.click('button[type="submit"]');

    await expect(page).toHaveURL(/\/dashboard/);
    await expect(page.locator('.welcome-title')).toContainText('Welcome back, admin!');

    // 2. Create Department via Sidebar navigation
    await page.click('a[routerLink="/departments"]');
    await page.click('button:has-text("Add Department")');
    await expect(page).toHaveURL(/\/departments\/new/);
    await page.fill('#name', 'Platform Engineering');
    await page.fill('#description', 'Core product and infrastructure');
    await page.click('button[type="submit"]');
    await expect(page).toHaveURL(/\/departments$/);
    await expect(page.locator('table')).toContainText('Platform Engineering');

    // 3. Create Designation
    await page.click('a[routerLink="/designations"]');
    await page.click('button:has-text("Add Designation")');
    await expect(page).toHaveURL(/\/designations\/new/);
    await page.fill('#name', 'Software Engineer');
    await page.fill('#description', 'Full-stack engineer');
    await page.click('button[type="submit"]');
    await expect(page).toHaveURL(/\/designations$/);
    await expect(page.locator('table')).toContainText('Software Engineer');

    // 4. Create Employee (initially Unlinked)
    await page.click('a[routerLink="/employees"]');
    await page.click('button:has-text("Add Employee")');
    await expect(page).toHaveURL(/\/employees\/new/);
    await page.fill('#firstName', 'E2E');
    await page.fill('#lastName', 'Worker');
    await page.fill('#email', 'e2e.worker@ems.com');
    await page.fill('#phone', '555-0199');
    await page.fill('#dateOfBirth', '1994-06-15');
    await page.selectOption('#gender', 'Male');
    await page.fill('#dateOfJoining', '2025-01-15');
    await page.fill('#salary', '6000');
    await page.selectOption('#departmentId', { label: 'Platform Engineering' });
    await page.selectOption('#designationId', { label: 'Software Engineer' });
    await page.click('button[type="submit"]');

    await expect(page).toHaveURL(/\/employees$/);
    await expect(page.locator('table')).toContainText('E2E Worker');
    await expect(page.locator('table')).toContainText('Unlinked');

    // Generate single-use invitation code as Admin before employee self-registers
    const workerRow = page.locator('tr', { hasText: 'E2E Worker' });
    await workerRow.locator('button:has-text("Invite")').click();
    const inviteCode = (await page.locator('[data-testid="invite-code-value"]').innerText()).trim();
    expect(inviteCode.length).toBeGreaterThan(10);
    await page.click('button:has-text("Done")');

    // 5. Log out & self-register with invite code + matching email to link profile
    await page.click('button.logout-btn');
    await expect(page).toHaveURL(/\/login/);
    await page.click('a:has-text("Create an account")');
    await expect(page).toHaveURL(/\/register/);

    await page.fill('#fullName', 'E2E Worker');
    await page.fill('#username', 'e2eworker');
    await page.fill('#email', 'e2e.worker@ems.com');
    await page.fill('#inviteCode', inviteCode);
    await page.fill('#password', 'WorkerPass123!');
    await page.fill('#confirmPassword', 'WorkerPass123!');
    await page.click('button[type="submit"]');

    await expect(page).toHaveURL(/\/login/);

    // 6. Log in as new Employee & verify auto-linked My Profile
    await page.fill('#username', 'e2eworker');
    await page.fill('#password', 'WorkerPass123!');
    await page.click('button[type="submit"]');
    await expect(page).toHaveURL(/\/dashboard/);

    await page.click('a[routerLink="/my-profile"]');
    await expect(page.locator('.profile-card')).toContainText('E2E Worker');
    await expect(page.locator('.profile-card')).toContainText('e2e.worker@ems.com');

    // 7. Clock In & Clock Out
    await page.click('a[routerLink="/attendance"]');
    await page.click('button:has-text("Clock In")');
    await expect(page.locator('.active-shift-container')).toContainText('Shift Active');

    await page.click('button:has-text("Clock Out")');
    await expect(page.locator('.completed-shift-container')).toContainText('Shift Completed');

    // 8. Check Leave Balance & Apply Leave
    await page.click('a[routerLink="/leave-requests"]');
    await expect(page.locator('.balance-strip')).toContainText('12 days left');
    await page.click('a:has-text("Request Time Off")');
    await expect(page).toHaveURL(/\/leave\/new/);
    await page.selectOption('#leaveType', 'Casual');
    await expect(page.locator('form')).toContainText('12 day(s)');

    await page.fill('#startDate', '2027-05-10');
    await page.fill('#endDate', '2027-05-11');
    await page.fill('#reason', 'E2E planned vacation');
    await page.click('button[type="submit"]');

    await expect(page).toHaveURL(/\/leave$/);
    await expect(page.locator('.balance-strip')).toContainText('10 days left');

    // 9. Switch back to Admin -> Approve in Pending Queue -> Verify Audit Logs
    await page.click('button.logout-btn');
    await page.fill('#username', 'admin');
    await page.fill('#password', 'Admin123!');
    await page.click('button[type="submit"]');
    await expect(page).toHaveURL(/\/dashboard/);

    await page.click('a[routerLink="/leave"]');
    await expect(page.locator('table')).toContainText('E2E Worker');
    await page.click('button:has-text("Approve")');
    await expect(page.locator('table')).toHaveCount(0);

    await page.click('button:has-text("All Requests")');
    await expect(page.locator('table')).toContainText('E2E Worker');
    const [icsDownload] = await Promise.all([
      page.waitForEvent('download'),
      page.click('button:has-text("Export .ics")')
    ]);
    expect(icsDownload.suggestedFilename()).toMatch(/\.ics$/);

    await page.click('a[routerLink="/leave-calendar"]');
    const monthLabel = page.locator('[data-testid="calendar-month-label"]');
    await expect(monthLabel).toBeVisible();
    for (let step = 0; step < 12; step++) {
      const heading = await monthLabel.innerText();
      if (/May 2027/i.test(heading)) break;
      await Promise.all([
        page.waitForResponse(r => r.url().includes('/api/LeaveRequests/calendar')),
        page.click('button:has-text("Next")')
      ]);
    }
    await expect(monthLabel).toContainText(/May 2027/i);
    await expect(page.locator('.calendar-grid')).toContainText('E2E Worker');

    await page.click('a[routerLink="/audit-logs"]');
    await page.selectOption('select[aria-label="Filter by entity table"]', 'LeaveRequest');
    await page.selectOption('select[aria-label="Filter by action"]', 'Modified');
    await expect(page.locator('table')).toContainText('admin');
    await expect(page.locator('table')).toContainText('LeaveRequest');
  });

  test('account lockout unlock, forgot password page, MFA TOTP setup and login, and audit log search', async ({ page }) => {
    // 1. Admin creates a test user on /users
    await page.goto('/login');
    await page.fill('#username', 'admin');
    await page.fill('#password', 'Admin123!');
    await page.click('button[type="submit"]');
    await expect(page).toHaveURL(/\/dashboard/);

    await page.click('a[routerLink="/users"]');
    await page.click('button:has-text("Create User")');
    await page.fill('#fullName', 'Security E2E User');
    await page.fill('#username', 'sece2e');
    await page.fill('#email', 'sece2e@ems.com');
    await page.fill('#password', 'InitialSecPass#2026');
    await page.selectOption('#roleName', 'Employee');
    await page.click('button:has-text("Save User Account")');
    await expect(page.locator('table')).toContainText('sece2e');

    // 2. Check Forgot Password flow UI from login screen
    await page.click('button.logout-btn');
    await expect(page).toHaveURL(/\/login/);
    await page.click('a:has-text("Forgot password?")');
    await expect(page).toHaveURL(/\/forgot-password/);
    await page.fill('#email', 'sece2e@ems.com');
    await page.click('button[type="submit"]');
    await expect(page.locator('.success')).toContainText('password reset instructions');
    await page.click('a:has-text("Back to Login")');
    await expect(page).toHaveURL(/\/login/);

    // 3. Trigger 5-attempt lockout on sece2e, then verify Admin sees Locked badge & Unlocks
    for (let i = 0; i < 5; i++) {
      await page.fill('#username', 'sece2e');
      await page.fill('#password', 'WrongPass#9999');
      await Promise.all([
        page.waitForResponse(r => r.url().includes('/api/Auth/login') && r.request().method() === 'POST'),
        page.click('button[type="submit"]')
      ]);
    }
    await expect(page.locator('.error')).toBeVisible();

    await page.fill('#username', 'admin');
    await page.fill('#password', 'Admin123!');
    await page.click('button[type="submit"]');
    await expect(page).toHaveURL(/\/dashboard/);

    await page.click('a[routerLink="/users"]');
    const secRow = page.locator('tr', { hasText: 'sece2e' });
    await expect(secRow).toContainText('Locked');
    await secRow.locator('button:has-text("Unlock")').click();
    await expect(secRow).not.toContainText('Locked');

    // 4. Sign in as sece2e, rotate password, then enroll TOTP MFA on /change-password
    await page.click('button.logout-btn');
    await page.fill('#username', 'sece2e');
    await page.fill('#password', 'InitialSecPass#2026');
    await page.click('button[type="submit"]');
    await expect(page).toHaveURL(/\/dashboard/);

    await page.click('a[routerLink="/change-password"]');
    await expect(page).toHaveURL(/\/change-password/);
    await page.fill('#currentPassword', 'InitialSecPass#2026');
    await page.fill('#newPassword', 'RotatedSecPass#2026');
    await page.fill('#confirmNewPassword', 'RotatedSecPass#2026');
    await page.click('button:has-text("Update Password")');
    await expect(page).toHaveURL(/\/login/);

    await page.fill('#username', 'sece2e');
    await page.fill('#password', 'RotatedSecPass#2026');
    await page.click('button[type="submit"]');
    await expect(page).toHaveURL(/\/dashboard/);

    await page.click('a[routerLink="/change-password"]');
    await page.click('button:has-text("Set Up Two-Factor Auth")');
    await expect(page.locator('svg[data-testid="totp-qr"] path')).toHaveAttribute('d', /^M/);
    const secret = (await page.locator('[data-testid="totp-secret"]').innerText()).trim();
    expect(secret.length).toBeGreaterThanOrEqual(32);

    await page.fill('#enableTotpCode', generateTotp(secret));
    await page.click('button:has-text("Verify & Enable 2FA")');
    await expect(page.locator('text=Save Your Backup Recovery Codes')).toBeVisible();

    await page.fill('#disablePassword', 'RotatedSecPass#2026');
    await page.fill('#disableCode', generateTotp(secret));
    await page.click('button:has-text("Regenerate Recovery Codes")');
    await expect(page.locator('text=Save Your Backup Recovery Codes')).toBeVisible();

    // 5. Log out & complete 2-step TOTP login
    await page.click('button.logout-btn');
    await expect(page).toHaveURL(/\/login/);
    await page.fill('#username', 'sece2e');
    await page.fill('#password', 'RotatedSecPass#2026');
    await page.click('button[type="submit"]');
    await expect(page.locator('#mfaCode')).toBeVisible();

    await page.fill('#mfaCode', generateTotp(secret));
    await page.click('button:has-text("Verify Code")');
    await expect(page).toHaveURL(/\/dashboard/);

    // 6. Admin verifies 2FA badge + Reset 2FA on /users + searches/inspects /audit-logs
    await page.click('button.logout-btn');
    await page.fill('#username', 'admin');
    await page.fill('#password', 'Admin123!');
    await page.click('button[type="submit"]');
    await expect(page).toHaveURL(/\/dashboard/);

    await page.click('a[routerLink="/users"]');
    const secRowAsAdmin = page.locator('tr', { hasText: 'sece2e' });
    await expect(secRowAsAdmin).toContainText('2FA');
    await secRowAsAdmin.locator('button:has-text("Reset 2FA")').click();
    await expect(secRowAsAdmin).not.toContainText('2FA');

    await page.selectOption('select[aria-label="Role for sece2e"]', 'Manager');
    await expect(page.locator('select[aria-label="Role for sece2e"]')).toHaveValue('Manager');

    await page.click('a[routerLink="/audit-logs"]');
    await page.fill('input[aria-label="Search audit logs"]', 'sece2e');
    await page.selectOption('select[aria-label="Filter by entity table"]', 'Authentication');
    await page.selectOption('select[aria-label="Filter by action"]', 'TwoFactorEnabled');
    await expect(page.locator('table')).toContainText('sece2e');
    await page.locator('table button:has-text("Inspect")').first().click();
    await expect(page.locator('[role="dialog"]')).toContainText('TwoFactorEnabled');
    await page.click('[role="dialog"] button:has-text("Close")');
  });

  test('holidays schedule, working-day leave calculation, monthly timesheet export, notification bell, and organization signup', async ({ page }) => {
    await page.goto('/login');
    await page.fill('#username', 'admin');
    await page.fill('#password', 'Admin123!');
    await page.click('button[type="submit"]');
    await expect(page).toHaveURL(/\/dashboard/);
    await expect(page.locator('[data-testid="workspace-org-badge"]')).toContainText('Default Organization');

    // Open Notification Bell drawer cleanly from workspace topbar
    await page.click('[data-testid="notification-bell-btn"]');
    await expect(page.locator('[data-testid="notification-drawer"]')).toContainText('Notifications');
    await page.click('[data-testid="notification-bell-btn"]');

    // Create a Company Holiday on Wednesday July 7, 2027
    await page.click('a[routerLink="/holidays"]');
    await expect(page).toHaveURL(/\/holidays/);
    await page.fill('#holidayName', 'Midweek Founder Day');
    await page.fill('#holidayDate', '2027-07-07');
    await page.click('button:has-text("Add Holiday")');
    await expect(page.locator('table')).toContainText('Midweek Founder Day');

    // Verify /leave/new excludes the Wednesday holiday from Mon..Fri working days (5 - 1 = 4)
    await page.goto('/leave/new');
    await page.fill('#startDate', '2027-07-05');
    await page.fill('#endDate', '2027-07-09');
    await expect(page.locator('[data-testid="working-days-preview"]')).toContainText('4 day(s)');

    // Verify /leave-calendar displays the July 2027 company holiday badge
    await page.click('a[routerLink="/leave-calendar"]');
    const monthLabel = page.locator('[data-testid="calendar-month-label"]');
    await expect(monthLabel).toBeVisible();
    for (let step = 0; step < 12; step++) {
      const heading = await monthLabel.innerText();
      if (/July 2027/i.test(heading)) break;
      await Promise.all([
        page.waitForResponse(r => r.url().includes('/api/LeaveRequests/calendar')),
        page.click('button:has-text("Next")')
      ]);
    }
    await expect(page.locator('.calendar-grid')).toContainText('Midweek Founder Day');

    // Verify Monthly Timesheet CSV export download from /attendance
    await page.click('a[routerLink="/attendance"]');
    const [timesheetDownload] = await Promise.all([
      page.waitForEvent('download'),
      page.click('[data-testid="export-timesheet-btn"]')
    ]);
    expect(timesheetDownload.suggestedFilename()).toMatch(/^monthly-timesheet-.*\.csv$/);

    // Log out and onboard a brand-new isolated organization workspace
    await page.click('button.logout-btn');
    await expect(page).toHaveURL(/\/login/);
    await page.click('a[routerLink="/register-organization"]');
    await expect(page).toHaveURL(/\/register-organization/);

    await page.fill('#organizationName', 'Northwind Labs');
    await page.fill('#organizationSlug', 'northwind');
    await page.fill('#fullName', 'Northwind Admin');
    await page.fill('#adminEmail', 'admin@northwind.io');
    await page.fill('#adminUsername', 'nwadmin');
    await page.fill('#password', 'NorthwindPass#2026!');
    await page.click('button[type="submit"]');

    await expect(page).toHaveURL(/\/dashboard/);
    await expect(page.locator('[data-testid="workspace-org-badge"]')).toContainText('Northwind Labs (@northwind)');

    await page.click('a[routerLink="/employees"]');
    await expect(page.locator('table')).toHaveCount(0);
  });
});
