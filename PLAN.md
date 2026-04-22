# PulseHr — Full-Stack Jordan HR & Payroll System

## Context
The user has a set of Stitch-generated HTML prototypes for a Jordanian HRMS (in `stitch_jordan_hrms_payroll_system/`). The goal is to implement a production-quality full-stack system using those designs as the visual spec, filling all missing screens in the same design language. The system must be 100% compliant with Jordanian labour law: SSC rates, income tax brackets, leave entitlements, and EOS gratuity.

---

## Tech Stack
| Layer | Technology |
|---|---|
| Admin Web | React (Vite) + TypeScript + Tailwind CSS |
| Mobile | Flutter (employee self-service) |
| Backend | .NET Core 8 Web API (Clean Architecture / CQRS) |
| Database | PostgreSQL + EF Core 8 |
| State (React) | Zustand (UI/auth) + React Query (server state) |
| Routing (Flutter) | go_router |
| HTTP (Flutter) | Dio + interceptors |

---

## Design System (from HTML prototypes)
- **Tailwind CSS** with extended theme config
- Primary: `#000666` / `#1a237e` (Navy blue)
- Secondary: `#4555b7`
- Fonts: `Public Sans` (headings), `Inter` (body/data), `Material Symbols Outlined` (icons)
- Border radius: `0.25rem` buttons, `0.75rem` cards
- 8px base spacing unit, soft ambient shadows
- RTL-first, bilingual Arabic/English

---

## Project Structure

### 1. React Admin (`pulse-hr-admin/`)
```
src/
├── i18n/              en.json + ar.json
├── styles/globals.css
├── config/            routes.ts, queryClient.ts
├── types/             employee.ts, payroll.ts, attendance.ts, leave.ts, ssc.ts, api.ts
├── lib/               api.ts (Axios), jordanCalc.ts (display helpers), rtl.ts
├── hooks/             useAuth, useDebounce, usePagination, useRTL
├── store/             authStore.ts, uiStore.ts (Zustand)
├── components/
│   ├── layout/        AppShell, SideNav, TopBar, MobileSideNav
│   ├── ui/            Button, Input, Select, Badge, KpiCard, DataTable, Modal,
│   │                  Drawer, Tabs, Avatar, StatusChip, PageHeader, FilterBar,
│   │                  EmptyState, LoadingSpinner, Toast
│   └── charts/        HeadcountBarChart, PayrollTrendLine, LeaveDonutChart, AttendanceHeatmap
└── features/
    ├── auth/           LoginPage, LoginForm
    ├── dashboard/      DashboardPage → KpiGrid, RecentActivityFeed, HolidayCard, Charts
    ├── employees/      EmployeeDirectoryPage, EmployeeProfilePage, EmployeeFormPage
    ├── payroll/        PayrollProcessingPage → RunPayrollModal, PayslipPreviewModal
    ├── leaves/         LeaveManagementPage → PendingTable, ApproveRejectModal, Calendar
    ├── attendance/     AttendanceLogsPage → DateFilter, AttendanceTable, GpsBadge
    ├── ssc/            SocialSecurityPage → MonthlyReport, CapWarningBanner
    ├── taxSettings/    TaxSettingsPage → BracketTable, ExemptionSettings, EditModal
    └── reports/        ReportsPage → 4 report cards + charts
```

### 2. Flutter Mobile (`pulse_hr_mobile/`)
```
lib/
├── core/              app_colors.dart, app_typography.dart, haversine.dart, api_client.dart
├── features/
│   ├── auth/          login_screen.dart
│   ├── home/          home_screen.dart (existing design: checkin, geofence, balances, notifications)
│   ├── attendance/    attendance_history_screen.dart
│   ├── leaves/        leaves_screen.dart (balance cards + request form + history)
│   ├── payslip/       payslip_screen.dart (SSC 7.5% + tax breakdown + download)
│   └── profile/       profile_screen.dart
└── shared/widgets/    PulseAppBar, BottomNavBar (5 tabs), PulseButton, etc.
```

### 3. .NET Core 8 API (`PulseHr.Api/`)
```
src/
├── PulseHr.Api/           Controllers (Auth, Employees, Payroll, Attendance, Leaves, Ssc, Tax, Reports)
│                          Middleware (Exception, RequestLogging)
├── PulseHr.Application/   CQRS handlers + Jordan services:
│                            SscCalculationService.cs  ← SSC cap enforcement
│                            IncomeTaxService.cs       ← progressive brackets from DB
│                            EosCalculationService.cs  ← end-of-service gratuity
│                            GeofenceService.cs        ← Haversine + mock GPS detection
│                            LeaveBalanceService.cs    ← 14/21 day rules, sick pay tiers
│                            BankFileGeneratorService.cs
├── PulseHr.Domain/        Entities, Enums, Domain Events
└── PulseHr.Infrastructure/ EF Core DbContext, Migrations, JWT, Repositories
tests/
├── PulseHr.UnitTests/     SscCalculationTests, IncomeTaxTests, GeofenceTests, LeaveBalanceTests
└── PulseHr.IntegrationTests/
```

---

## Database Schema (key tables)

| Table | Key Columns |
|---|---|
| `employees` | id, national_id (10-digit UNIQUE), ssc_number, name_ar/en, hire_date, department_id, branch_id, status, is_ssc_exempt |
| `contracts` | employee_id, type (Limited/Unlimited), start_date, end_date, probation_end |
| `salary_structures` | employee_id, basic_salary (DECIMAL 12,3 JOD), effective_from, is_current |
| `allowances` | salary_structure_id, type (Housing/Transport/Technical), amount, is_ssc_subject, is_tax_subject |
| `payroll_runs` | month, year, status (Draft→UnderReview→Approved→Paid), totals |
| `payroll_entries` | payroll_run_id, employee_id, gross, ssc_base, ssc_employee_share, ssc_employer_share, income_tax_monthly, net_salary, ssc_cap_applied |
| `attendance_records` | employee_id, date, check_in/out timestamps+coords, is_within_geo, mock_gps_flag, device_id |
| `branches` | latitude, longitude, radius_m (geofence config) |
| `leave_requests` | employee_id, leave_type_id, start_date, end_date, status (Pending/Approved/Rejected) |
| `leave_balances` | employee_id, leave_type_id, year, entitled_days, used_days |
| `ssc_settings` | effective_year, employee_rate=0.075, employer_rate=0.1425, monthly_cap_jod=3500 |
| `tax_brackets` | effective_year, lower_bound, upper_bound, rate (0.05–0.30), sort_order |
| `tax_exemptions` | effective_year, individual_amount=9000 JOD, family_amount |
| `app_users` | employee_id (nullable), role (SuperAdmin/HRAdmin/Manager/Employee), password_hash |

---

## API Endpoints (prefix: `/api/v1`)

```
POST  /auth/login                  → JWT + refresh token
POST  /auth/refresh
GET   /employees                   → paginated (q, department, status, page)
POST  /employees
GET   /employees/{id}              → full detail (contract + salary + balances)
PUT   /employees/{id}
POST  /employees/{id}/contracts
POST  /employees/{id}/salary
GET   /payroll/runs
POST  /payroll/runs                → start monthly run
GET   /payroll/runs/{id}/entries
PUT   /payroll/runs/{id}/approve
GET   /payroll/runs/{id}/bank-file → download ACH export
POST  /attendance/check-in         → { lat, lng, deviceId }
POST  /attendance/check-out
GET   /attendance                  → logs with GPS filter
GET   /leaves/requests             → paginated pending
POST  /leaves/requests
PUT   /leaves/requests/{id}/approve|reject
GET   /leaves/balance/{employeeId}
GET   /ssc/report/{year}/{month}
GET   /ssc/settings + PUT
GET   /tax/brackets/{year} + POST (bulk replace)
PUT   /tax/exemptions/{year}
POST  /tax/simulate                → what-if tax preview
GET   /reports/payroll-summary|headcount|leave-summary|ssc-monthly
```

---

## Jordan Business Rules — Implementation

| Rule | Service | Details |
|---|---|---|
| SSC employee share | `SscCalculationService` | `min(gross, 3500 JOD) × 7.5%` |
| SSC employer share | `SscCalculationService` | `min(gross, 3500 JOD) × 14.25%` |
| SSC cap flag | `SscCalculationService` | Set `ssc_cap_applied = true`; shown as warning badge in UI |
| Income tax | `IncomeTaxService` | Annualize monthly → subtract 9,000 JOD exemption → apply brackets (5/10/15/20/25/30%) → ÷12 |
| Tax brackets | DB (`tax_brackets` table) | Configurable per year via Tax Settings page |
| EOS gratuity | `EosCalculationService` | `(last_basic / 30) × years × 30` for `is_ssc_exempt = true` employees |
| Annual leave | `LeaveBalanceService` | 14 days (years 1–5), 21 days (5+ years) |
| Sick leave | `LeaveBalanceService` | 14 days full pay, next 14 days half pay |
| Maternity leave | `LeaveBalanceService` | 70 days paid |
| Geofence | `GeofenceService` | Haversine formula; configurable radius per branch; mock GPS detection via rapid coord changes |

**Critical principle**: All financial calculations are authoritative in the backend only. Frontend shows display-only previews; every stored/exported number comes from the API.

---

## RTL / Bilingual Strategy

- `uiStore.ts` holds `{ language, dir }` — sets `document.dir`, swaps fonts, persists to localStorage
- Tailwind `rtl:` variants for all directional properties (`pl-4 rtl:pr-4`, `flex-row rtl:flex-row-reverse`)
- `i18next` with `en.json` + `ar.json` (Jordanian formal Arabic); namespaces: common, employees, payroll, leaves, attendance, reports
- Currency: `Intl.NumberFormat('ar-JO'/'en-JO', { currency: 'JOD' })`
- National ID / numeric columns always `dir="ltr"` to prevent digit reversal

---

## Implementation Phases

| Phase | Focus | Key Deliverables |
|---|---|---|
| 1 | Foundation | Schema migrations, auth (JWT/refresh), React skeleton + login, Flutter skeleton + login |
| 2 | Employees | Full CRUD, employee profile (all tabs), add/edit form, Flutter profile screen |
| 3 | Attendance | GPS check-in/out, Haversine geofence, mock GPS detection, admin logs view, Flutter home screen |
| 4 | Leaves | Balance engine (14/21/sick/maternity), request/approval flow, Flutter leaves screen |
| 5 | Payroll | SSC + income tax engine (unit-tested first), monthly run, payslip PDF, bank file, Flutter payslip |
| 6 | SSC & Tax | SSC monthly report + cap warnings, configurable tax bracket table, exemption settings |
| 7 | Reports & Polish | Dashboard charts (fill empty area), reports page, RTL/i18n pass, empty/error states |
| 8 | QA & Hardening | Unit tests for all Jordan calculations, integration tests, security review, performance |

---

## Critical Files

- `PulseHr.Application/Payroll/Services/SscCalculationService.cs` — SSC cap logic; all payroll accuracy depends on this
- `PulseHr.Application/Payroll/Services/IncomeTaxService.cs` — reads brackets from DB; annual-to-monthly conversion must be exact
- `pulse-hr-admin/src/tailwind.config.ts` — must exactly replicate all color/spacing/radius tokens from the HTML prototypes
- `pulse-hr-admin/src/features/payroll/pages/PayrollProcessingPage.tsx` — most complex React page
- `pulse_hr_mobile/lib/features/home/presentation/home_screen.dart` — most security-critical mobile surface (Haversine + fraud prevention)

---

## Current Task: جوائز / خصومات — Employee Bonuses & Deductions

### Context
User asked to add bonuses (جوائز) and deductions/penalties (خصومات) to the employee profile. These must be considered in payroll calculation. Attendance check-in/out already does NOT affect salary — confirmed that `PayrollController.CreateRun` only queries `SalaryStructures`; `AttendanceRecords` are never loaded or used.

### Business Rules
- **Bonuses** are added to gross salary *before* SSC and income tax → employee and employer pay more SSC/tax on the bonus amount (correct Jordanian treatment for performance/award bonuses)
- **Deductions** are subtracted from net salary *after* SSC and tax (disciplinary/penalty deductions are not tax-deductible)
- Net = (Gross + TotalBonuses) − SSC(Gross + Bonuses) − Tax(Gross + Bonuses) − TotalDeductions
- Adjustments can be **one-time** (for a specific month/year) or **recurring** (apply every month until deleted)

---

### Implementation Steps

#### 1. Domain — `src/PulseHr.Domain/Entities/Employee.cs`
Add new entity at bottom of file alongside existing entities:
```csharp
public class EmployeeAdjustment
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid EmployeeId { get; set; }
    public AdjustmentType Type { get; set; }   // Bonus | Deduction
    public string NameAr { get; set; } = string.Empty;
    public string NameEn { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public int? ApplicableMonth { get; set; }   // null if recurring
    public int? ApplicableYear { get; set; }    // null if recurring
    public bool IsRecurring { get; set; }
    public string? Notes { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public Employee? Employee { get; set; }
}
```

Add enum to `src/PulseHr.Domain/Enums/EmployeeStatus.cs` (or a new Enums file):
```csharp
public enum AdjustmentType { Bonus, Deduction }
```

#### 2. Domain — `src/PulseHr.Domain/Entities/Payroll.cs`
Add two fields to `PayrollEntry`:
```csharp
public decimal TotalBonuses { get; set; }       // new — sum of bonuses for this run
// OtherDeductions already exists; repurpose as total deductions (was always 0)
```
`TotalBonuses` is new. `OtherDeductions` field already exists and is always 0 — it will now hold the total deductions for this entry.

#### 3. Infrastructure — `src/PulseHr.Infrastructure/Persistence/PulseHrDbContext.cs`
Add DbSet:
```csharp
public DbSet<EmployeeAdjustment> EmployeeAdjustments => Set<EmployeeAdjustment>();
```
Configure in `OnModelCreating`: table name `employee_adjustments`, FK to employees with cascade delete.

#### 4. EF Migration
Run from solution root:
```
dotnet ef migrations add AddEmployeeAdjustments --project src/PulseHr.Infrastructure --startup-project src/PulseHr.Api
dotnet ef database update --project src/PulseHr.Infrastructure --startup-project src/PulseHr.Api
```

#### 5. API — `src/PulseHr.Api/Controllers/EmployeesController.cs`
Add three endpoints:
```
GET    /employees/{id}/adjustments          → list all (ordered by CreatedAt desc)
POST   /employees/{id}/adjustments          → create one
DELETE /employees/{id}/adjustments/{adjId} → delete one
```
Request body for POST:
```json
{ "type": "Bonus|Deduction", "nameAr": "...", "nameEn": "...", "amount": 100,
  "applicableMonth": 4, "applicableYear": 2026, "isRecurring": false, "notes": "..." }
```

#### 6. API — `src/PulseHr.Api/Controllers/PayrollController.cs` — `CreateRun`
After loading employees, also load active adjustments for the target month:
```csharp
var adjustments = await db.EmployeeAdjustments
    .Where(a => a.IsRecurring ||
                (a.ApplicableMonth == req.Month && a.ApplicableYear == req.Year))
    .ToListAsync();
```
Per employee, compute:
```csharp
var empAdjustments = adjustments.Where(a => a.EmployeeId == emp.Id).ToList();
var totalBonuses   = empAdjustments.Where(a => a.Type == AdjustmentType.Bonus).Sum(a => a.Amount);
var totalDeductions= empAdjustments.Where(a => a.Type == AdjustmentType.Deduction).Sum(a => a.Amount);

var adjustedGross = gross + totalBonuses;   // SSC + tax calculated on this
var sscResult = emp.IsSscExempt ? ... : ssc.Calculate(adjustedGross, ...);
var monthlyTax = taxSvc.CalculateMonthly(adjustedGross, bracketDtos, exemption);
var net = adjustedGross - sscResult.EmployeeShare - monthlyTax - totalDeductions;

run.Entries.Add(new PayrollEntry {
    ...,
    GrossSalary = adjustedGross,
    TotalBonuses = totalBonuses,
    OtherDeductions = totalDeductions,   // repurpose existing field
    NetSalary = net,
});
```
Update run totals to include `TotalBonuses` sum if needed.

#### 7. Frontend — `pulse-hr-admin/src/services/employees.ts`
Add interface and service methods:
```typescript
export interface ApiAdjustment {
  id: string; type: 'Bonus' | 'Deduction'
  nameAr: string; nameEn: string; amount: number
  applicableMonth?: number; applicableYear?: number
  isRecurring: boolean; notes?: string; createdAt: string
}

// in employeeService:
getAdjustments: (id: string) => api.get<ApiAdjustment[]>(`/employees/${id}/adjustments`).then(r => r.data),
addAdjustment: (id: string, data: object) => api.post<ApiAdjustment>(`/employees/${id}/adjustments`, data).then(r => r.data),
deleteAdjustment: (empId: string, adjId: string) => api.delete(`/employees/${empId}/adjustments/${adjId}`),
```

#### 8. Frontend — `pulse-hr-admin/src/features/employees/pages/EmployeeProfilePage.tsx`
- Add `'adjustments'` to the `TABS` array
- Add new tab panel that:
  - Shows a table of existing adjustments (type badge in green/red, name, amount, month/year or "recurring")
  - Has a delete button per row (useMutation → deleteAdjustment)
  - Has an "Add" button opening an inline form / small modal with fields: Type toggle (Bonus/Deduction), NameAr, NameEn, Amount, Month+Year OR Recurring checkbox
  - Uses `useQuery(['adjustments', id], () => employeeService.getAdjustments(id!))` 
  - Uses `useMutation(employeeService.addAdjustment)` with `onSuccess: () => qc.invalidateQueries(['adjustments', id])`

#### 9. Frontend — `pulse-hr-admin/src/features/payroll/pages/PayrollProcessingPage.tsx`
- Add `totalBonuses` and `otherDeductions` columns to the entries table
- Show bonuses in green, deductions in red

#### 10. Frontend — `pulse-hr-admin/src/features/employees/pages/EmployeePayslipsPage.tsx`
- Add `TotalBonuses` and `OtherDeductions` fields to `PayslipEntry` interface
- Show in earnings table (bonuses) and deductions table (deductions)
- Include in PDF export tables

#### 11. i18n — `en.json` + `ar.json`
Add keys under `employees.adjustments`:
```json
{
  "adjustments": {
    "title": "Bonuses & Deductions",        // "الجوائز والخصومات"
    "add": "Add Adjustment",                // "إضافة"
    "type": "Type",                         // "النوع"
    "bonus": "Bonus",                       // "جائزة"
    "deduction": "Deduction",               // "خصم"
    "nameAr": "Name (Arabic)",              // "الاسم بالعربي"
    "nameEn": "Name (English)",             // "الاسم بالإنجليزي"
    "amount": "Amount (JOD)",               // "المبلغ (د.أ)"
    "month": "Month",                       // "الشهر"
    "year": "Year",                         // "السنة"
    "recurring": "Recurring (every month)", // "متكرر (كل شهر)"
    "empty": "No adjustments recorded"      // "لا توجد تسويات"
  }
}
```

---

### Critical Files to Modify
| File | Change |
|---|---|
| `src/PulseHr.Domain/Entities/Employee.cs` | Add `EmployeeAdjustment` entity |
| `src/PulseHr.Domain/Enums/EmployeeStatus.cs` | Add `AdjustmentType` enum |
| `src/PulseHr.Domain/Entities/Payroll.cs` | Add `TotalBonuses` to `PayrollEntry` |
| `src/PulseHr.Infrastructure/Persistence/PulseHrDbContext.cs` | Add DbSet + config |
| `src/PulseHr.Api/Controllers/EmployeesController.cs` | Add 3 adjustment endpoints |
| `src/PulseHr.Api/Controllers/PayrollController.cs` | Load + apply adjustments in CreateRun |
| `pulse-hr-admin/src/services/employees.ts` | Add ApiAdjustment + 3 service methods |
| `pulse-hr-admin/src/features/employees/pages/EmployeeProfilePage.tsx` | Add Adjustments tab |
| `pulse-hr-admin/src/features/payroll/pages/PayrollProcessingPage.tsx` | Add bonus/deduction columns |
| `pulse-hr-admin/src/features/employees/pages/EmployeePayslipsPage.tsx` | Show adjustments in payslip |
| `pulse-hr-admin/src/i18n/en.json` + `ar.json` | New adjustment translation keys |

---

### Verification
1. Add a Bonus of 200 JOD for employee X for month 4/2026 → run payroll for April 2026 → verify GrossSalary = BasicSalary + Allowances + 200; SSC and Tax are calculated on the higher base; Net increases
2. Add a Deduction of 50 JOD → Net decreases by 50 after SSC/Tax; Gross unchanged
3. Add a Recurring Bonus → verify it appears in every monthly payroll run; delete it → verify it stops appearing
4. Employee with SSC cap (gross > 3500 JOD): bonus pushes gross to 4000 → SSC base stays at 3500 (cap enforced), tax increases correctly
5. Frontend: open employee profile → Adjustments tab shows the rows; Add form creates record; Delete removes it
6. Frontend: PayrollProcessingPage entries table shows bonus/deduction columns
7. Payslip PDF: bonus appears in earnings section, deduction in deductions section

---

## Verification

1. **SSC tests**: Employee at 3,400 JOD (no cap), 3,500 JOD (exactly cap), 4,000 JOD (capped) — verify employee/employer shares are correct
2. **Tax tests**: Employee at 9,000 JOD annual (no tax), 12,000 JOD (taxed on 3,000 at 5%) — verify monthly withholding
3. **Geofence tests**: coordinates inside radius (check-in allowed), outside (rejected), rapid location change (mock GPS flagged)
4. **Leave tests**: employee with 4.9 years (14 days), 5.1 years (21 days); sick leave day 15 (half pay)
5. **UI**: Open app in browser, run a payroll cycle end-to-end — dashboard KPIs update, employee payslip matches breakdown
6. **RTL**: Toggle to Arabic — sidebar, table, forms all flip correctly; numbers stay LTR
