# Production-Ready HR, Payroll, and Employee System (Jordan) - PRD

## 1. Overview
A comprehensive HRIS and Payroll solution specifically designed for the Jordanian market, ensuring 100% compliance with Jordanian Labor Law, Social Security Corporation (SSC) regulations, and Income Tax Department requirements.

## 2. Core Modules

### A. Employee Management
*   **Profile:** National ID (10 digits), Social Security Number, Hire Date, Department, Job Title.
*   **Contracting:** Support for Limited and Unlimited contracts per Jordanian law.
*   **Salary Structure:** Basic salary + fixed/variable allowances (Transport, Housing, Technical).

### B. Payroll & Compliance (Jordan Specific)
*   **Social Security (SSC):** 
    *   Employee Share: 7.5%
    *   Employer Share: 14.25%
    *   Handling of the salary cap (Current cap for 2024).
*   **Income Tax:** 
    *   Annual exemptions for individuals and families.
    *   Progressive brackets: 5%, 10%, 15%, 20%, 25%, and 30% for high earners.
*   **End of Service (EOS):** Calculation of "مكافأة نهاية الخدمة" for non-SSC employees.

### C. Attendance (GPS & Geofencing)
*   **Geofencing:** Latitude/Longitude/Radius per branch.
*   **Validation:** Haversine formula for distance check.
*   **Security:** Prevention of mock GPS and duplicate entries.

### D. Leave Management
*   **Annual Leave:** 14 days (years 1-5), 21 days (after 5 years/age 90).
*   **Sick Leave:** 14 days full pay, 14 days half pay (per law).
*   **Maternity Leave:** 10 weeks (70 days) paid.

## 3. Technology Stack
*   **Frontend:** React (Admin Dashboard)
*   **Backend:** .NET Core 8 Web API
*   **Mobile:** Flutter (Employee Self-Service)
*   **Database:** PostgreSQL/SQL Server

## 4. UI/UX Vision
*   **RTL First:** Fully localized for Arabic (Jordanian context).
*   **Dashboard:** Clean, metric-driven interface for HR Admins.
*   **Mobile:** High-utility, task-focused app for employees.