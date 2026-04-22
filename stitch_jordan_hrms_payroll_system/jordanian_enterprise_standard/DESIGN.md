---
name: Jordanian Enterprise Standard
colors:
  surface: '#f9f9f9'
  surface-dim: '#dadada'
  surface-bright: '#f9f9f9'
  surface-container-lowest: '#ffffff'
  surface-container-low: '#f3f3f3'
  surface-container: '#eeeeee'
  surface-container-high: '#e8e8e8'
  surface-container-highest: '#e2e2e2'
  on-surface: '#1a1c1c'
  on-surface-variant: '#454652'
  inverse-surface: '#2f3131'
  inverse-on-surface: '#f1f1f1'
  outline: '#767683'
  outline-variant: '#c6c5d4'
  surface-tint: '#4c56af'
  primary: '#000666'
  on-primary: '#ffffff'
  primary-container: '#1a237e'
  on-primary-container: '#8690ee'
  inverse-primary: '#bdc2ff'
  secondary: '#1b6d24'
  on-secondary: '#ffffff'
  secondary-container: '#a0f399'
  on-secondary-container: '#217128'
  tertiary: '#400003'
  on-tertiary: '#ffffff'
  tertiary-container: '#670007'
  on-tertiary-container: '#ff635a'
  error: '#ba1a1a'
  on-error: '#ffffff'
  error-container: '#ffdad6'
  on-error-container: '#93000a'
  primary-fixed: '#e0e0ff'
  primary-fixed-dim: '#bdc2ff'
  on-primary-fixed: '#000767'
  on-primary-fixed-variant: '#343d96'
  secondary-fixed: '#a3f69c'
  secondary-fixed-dim: '#88d982'
  on-secondary-fixed: '#002204'
  on-secondary-fixed-variant: '#005312'
  tertiary-fixed: '#ffdad6'
  tertiary-fixed-dim: '#ffb4ac'
  on-tertiary-fixed: '#410003'
  on-tertiary-fixed-variant: '#93000e'
  background: '#f9f9f9'
  on-background: '#1a1c1c'
  surface-variant: '#e2e2e2'
typography:
  display-lg:
    fontFamily: Public Sans
    fontSize: 32px
    fontWeight: '700'
    lineHeight: 40px
    letterSpacing: -0.02em
  headline-md:
    fontFamily: Public Sans
    fontSize: 24px
    fontWeight: '600'
    lineHeight: 32px
  title-sm:
    fontFamily: Inter
    fontSize: 18px
    fontWeight: '600'
    lineHeight: 24px
  body-md:
    fontFamily: Inter
    fontSize: 14px
    fontWeight: '400'
    lineHeight: 20px
  body-sm:
    fontFamily: Inter
    fontSize: 13px
    fontWeight: '400'
    lineHeight: 18px
  label-caps:
    fontFamily: Inter
    fontSize: 12px
    fontWeight: '700'
    lineHeight: 16px
    letterSpacing: 0.05em
  data-tabular:
    fontFamily: Inter
    fontSize: 14px
    fontWeight: '500'
    lineHeight: 20px
rounded:
  sm: 0.125rem
  DEFAULT: 0.25rem
  md: 0.375rem
  lg: 0.5rem
  xl: 0.75rem
  full: 9999px
spacing:
  unit: 4px
  container-margin: 24px
  gutter: 16px
  density-compact: 8px
  density-comfortable: 16px
  sidebar-width: 260px
---

## Brand & Style

This design system is engineered for the high-stakes environment of Jordanian Enterprise HR and Payroll. The brand personality is **authoritative, precise, and culturally attuned**, balancing the rigorous demands of financial compliance with a user-centric approach to employee management.

The visual style follows a **Corporate Modern** direction. It prioritizes information density without sacrificing clarity, utilizing a structured hierarchy that feels reliable and institutional. The interface is designed to accommodate bilingual operations (Arabic/English) seamlessly, ensuring that the Jordanian workforce experiences the same level of sophistication regardless of their primary language. 

The emotional response is one of **trust and stability**. By utilizing a refined, data-dense layout, the system empowers HR professionals to manage complex payroll cycles and attendance tracking with absolute confidence.

## Colors

The palette is anchored by **Professional Navy Blue (#1A237E)**, symbolizing institutional trust and the formal nature of payroll and legal compliance in Jordan. **Success Green (#2E7D32)** is promoted to a primary functional role, specifically designated for "Positive Attendance," "Completed Payments," and "Active Status" indicators.

The neutral scale uses "Cool Grays" to maintain a clean, clinical environment that reduces eye strain during long periods of data entry. 
- **Primary:** Used for main navigation, primary actions, and brand identification.
- **Success:** Used for clock-ins, attendance logs, and cleared salary batches.
- **Tertiary/Error:** A deep red (#C62828) used for payroll discrepancies or missing documentation.
- **Surface:** A very light gray (#FAFAFA) to distinguish between background and container layers.

## Typography

The typography system relies on **Public Sans** for institutional headings and **Inter** for data-heavy interfaces. These fonts were selected for their exceptional performance in both Latin and Arabic scripts (when paired with local fallbacks like IBM Plex Sans Arabic), ensuring high legibility in dense payroll tables.

- **Data Density:** Body sizes are slightly reduced (14px/13px) to allow more information to be visible on screen without scrolling.
- **RTL Considerations:** Line heights are increased by 10-15% for Arabic text to accommodate taller ascenders and descenders in the script.
- **Numerical Data:** For payroll and currency, `font-variant-numeric: tabular-nums` is mandatory to ensure columns of JOD (Jordanian Dinar) values align perfectly for visual scanning.

## Layout & Spacing

The layout utilizes a **Fixed-Fluid Hybrid Grid**. Sidebars (Navigation) and Side-drawers (Employee Profiles) have fixed widths, while the main content area for payroll processing and attendance logs remains fluid.

- **RTL Support:** All horizontal spacing, margins, and padding must be defined using logical properties (e.g., `padding-inline-start` instead of `padding-left`). The 260px sidebar anchors to the right for Arabic and the left for English.
- **Grid:** A 12-column grid is used for dashboard layouts, while data entry forms follow a 2-column or 4-column constraint to maintain focus.
- **Density:** This design system defaults to a "Compact" density model for tables and lists, utilizing an 8px base unit to maximize the visibility of employee records.

## Elevation & Depth

To maintain a professional, administrative feel, depth is achieved through **Tonal Layering** and **Low-Contrast Outlines** rather than heavy shadows.

- **Surface Tiers:** The main background is `#F5F5F5`. Content cards and containers use a pure `#FFFFFF` background with a subtle `1px` border in `#E0E0E0`.
- **Active States:** Active items or selected rows in a payroll list use a subtle background tint of `#1A237E` at 5% opacity, combined with a 4px primary-colored border on the "leading" edge (right for RTL, left for LTR).
- **Modals:** Only high-priority interactions (e.g., "Confirm Salary Disbursement") utilize a soft ambient shadow (0px 8px 24px rgba(0,0,0,0.08)) to focus attention.

## Shapes

The shape language is **Soft (0.25rem)**. This slight rounding provides a modern touch while maintaining the "serious" architectural feel of an enterprise application.

- **Buttons & Inputs:** Use a 4px (0.25rem) corner radius.
- **Cards & Sections:** Use an 8px (0.5rem) corner radius for larger containers.
- **Data Points:** Status badges for attendance (e.g., "Present," "Late") use a pill-shaped (100px) radius to distinguish them from interactive buttons.
- **Consistency:** Sharp corners (0px) are reserved for data grid cells and header separators to maximize available space for text.

## Components

### Buttons
- **Primary:** Solid Professional Navy Blue with white text. High emphasis.
- **Secondary:** Success Green background with white text, used exclusively for positive actions like "Approve Attendance" or "Mark as Paid."
- **Ghost:** Transparent background with `#1A237E` text, used for secondary actions like "View History."

### Input Fields
- Labels are always top-aligned for bilingual consistency.
- Required fields are marked with a Navy Blue asterisk.
- Focus states use a 2px solid Navy Blue border; error states use a 2px solid Red border.

### Data Tables (The Core Component)
- **Header:** Sticky headers with a light gray background (#F5F5F5) and uppercase, bold labels.
- **Rows:** Alternating row stripes are avoided; instead, use a 1px bottom border (#E0E0E0).
- **Cell Content:** Currency and dates must be right-aligned in LTR (left-aligned in RTL) to ensure numerical comparisons are intuitive.

### Attendance Chips
- **Present:** Success Green (#2E7D32) text on a 10% opacity Green background.
- **Absent:** Red (#C62828) text on a 10% opacity Red background.
- **Late:** Warning Gold (#FBC02D) text on a 10% opacity Gold background.

### Employee Profile Drawer
- A slide-in component from the leading edge (right for Arabic) that allows HR managers to edit details without losing their place in a payroll list.