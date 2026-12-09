import { test, expect } from '@playwright/test';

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

    await page.click('a[routerLink="/audit-logs"]');
    await page.selectOption('select[aria-label="Filter by entity table"]', 'LeaveRequest');
    await page.selectOption('select[aria-label="Filter by action"]', 'Modified');
    await expect(page.locator('table')).toContainText('admin');
    await expect(page.locator('table')).toContainText('LeaveRequest');
  });
});
