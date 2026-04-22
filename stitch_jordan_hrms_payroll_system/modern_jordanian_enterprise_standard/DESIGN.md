---
name: Modern Jordanian Enterprise Standard
colors:
  surface: '#fbf9f8'
  surface-dim: '#dcd9d9'
  surface-bright: '#fbf9f8'
  surface-container-lowest: '#ffffff'
  surface-container-low: '#f5f3f3'
  surface-container: '#f0eded'
  surface-container-high: '#eae8e7'
  surface-container-highest: '#e4e2e1'
  on-surface: '#1b1c1c'
  on-surface-variant: '#454652'
  inverse-surface: '#303030'
  inverse-on-surface: '#f2f0f0'
  outline: '#767683'
  outline-variant: '#c6c5d4'
  surface-tint: '#4c56af'
  primary: '#000666'
  on-primary: '#ffffff'
  primary-container: '#1a237e'
  on-primary-container: '#8690ee'
  inverse-primary: '#bdc2ff'
  secondary: '#4555b7'
  on-secondary: '#ffffff'
  secondary-container: '#8999ff'
  on-secondary-container: '#182a8e'
  tertiary: '#181b23'
  on-tertiary: '#ffffff'
  tertiary-container: '#2c3039'
  on-tertiary-container: '#9597a2'
  error: '#ba1a1a'
  on-error: '#ffffff'
  error-container: '#ffdad6'
  on-error-container: '#93000a'
  primary-fixed: '#e0e0ff'
  primary-fixed-dim: '#bdc2ff'
  on-primary-fixed: '#000767'
  on-primary-fixed-variant: '#343d96'
  secondary-fixed: '#dee0ff'
  secondary-fixed-dim: '#bbc3ff'
  on-secondary-fixed: '#000e5e'
  on-secondary-fixed-variant: '#2c3c9e'
  tertiary-fixed: '#e0e2ee'
  tertiary-fixed-dim: '#c4c6d2'
  on-tertiary-fixed: '#181b24'
  on-tertiary-fixed-variant: '#434750'
  background: '#fbf9f8'
  on-background: '#1b1c1c'
  surface-variant: '#e4e2e1'
typography:
  display:
    fontFamily: Public Sans
    fontSize: 44px
    fontWeight: '700'
    lineHeight: 52px
    letterSpacing: -0.02em
  h1:
    fontFamily: Public Sans
    fontSize: 32px
    fontWeight: '600'
    lineHeight: 40px
    letterSpacing: -0.01em
  h2:
    fontFamily: Public Sans
    fontSize: 24px
    fontWeight: '600'
    lineHeight: 32px
  h3:
    fontFamily: Public Sans
    fontSize: 20px
    fontWeight: '600'
    lineHeight: 28px
  body-lg:
    fontFamily: Public Sans
    fontSize: 18px
    fontWeight: '400'
    lineHeight: 28px
  body-md:
    fontFamily: Public Sans
    fontSize: 16px
    fontWeight: '400'
    lineHeight: 24px
  body-sm:
    fontFamily: Public Sans
    fontSize: 14px
    fontWeight: '400'
    lineHeight: 20px
  label-md:
    fontFamily: Public Sans
    fontSize: 14px
    fontWeight: '600'
    lineHeight: 16px
    letterSpacing: 0.01em
  label-sm:
    fontFamily: Public Sans
    fontSize: 12px
    fontWeight: '500'
    lineHeight: 14px
rounded:
  sm: 0.25rem
  DEFAULT: 0.5rem
  md: 0.75rem
  lg: 1rem
  xl: 1.5rem
  full: 9999px
spacing:
  unit: 8px
  container-max: 1440px
  gutter: 24px
  margin-mobile: 16px
  margin-desktop: 32px
  stack-sm: 8px
  stack-md: 16px
  stack-lg: 24px
---

## Brand & Style

This design system evolves the enterprise aesthetic from a rigid, legacy framework into a fluid, modern professional environment. The brand personality is **Institutional yet Accessible**, balancing the authority required for Jordanian enterprise and government sectors with a sleek, user-centric interface.

The design style is a **Refined Corporate** approach. It leverages generous whitespace, high-fidelity typography, and subtle depth to break away from "stiff" enterprise layouts. The visual language emphasizes clarity and trust, utilizing a soft-layered surface architecture that feels lightweight and responsive. Every element is optimized for **RTL (Right-to-Left)** readability, ensuring that the visual flow and hierarchy feel natural for Arabic-speaking users while remaining perfectly balanced in LTR contexts.

## Colors

The palette is anchored by a **Refined Professional Blue (#1A237E)**, serving as the primary signature of authority. To ensure a sleek look, we move away from flat blocks of color toward a semantic variation system:

- **Primary & Tints:** The core blue is supported by functional variations for hover (Deep Indigo) and selected states (Indigo 50).
- **Surface Neutrals:** We use a cool-grey scale for backgrounds (Slate 50) to prevent the interface from feeling "muddy." 
- **Borders & Dividers:** Subtle, low-contrast strokes (#E0E0E0) define boundaries without adding visual noise.
- **RTL Considerations:** Color-coded status indicators (success/error) must be mirrored in their logical placement within lists and forms to maintain the directional flow of information.

## Typography

The design system utilizes **Public Sans** for its exceptional legibility and institutional neutrality. The hierarchy is significantly scaled up to improve the "stiff" feel of traditional enterprise apps.

- **Scale:** High contrast between headlines and body text creates a clear path for the eye.
- **RTL Optimization:** When rendering Arabic, Public Sans should be paired with a high-quality Naskh-style font (like Noto Sans Arabic) that matches its x-height and optical weight.
- **Line Height:** Generous leading (1.5x for body) is maintained to accommodate the vertical strokes of Arabic script and provide a breathable reading experience.

## Layout & Spacing

This system utilizes a **12-column fluid grid** with fixed maximum widths for desktop to ensure comfortable line lengths. 

- **The 8px Rhythm:** All padding and margins are multiples of 8px. This creates a predictable vertical rhythm that removes the "tightness" of legacy systems.
- **Whitespace:** Increase internal component padding (e.g., card padding) to 24px minimum to promote a sleek, modern feel.
- **RTL Grid:** The column order and margin offsets must be programmatically mirrored. Start margins (left in LTR) become end margins (right in RTL).

## Elevation & Depth

To move away from "stiff" layouts, we use **Ambient, Multi-layered Shadows** instead of heavy borders. This creates a sense of physical layering.

- **Level 1 (Cards/Inputs):** A soft, 2-layer shadow with a 4px blur and 2% opacity.
- **Level 2 (Dropdowns/Popovers):** A more pronounced 3-layer shadow with a 12px blur and 4% opacity.
- **Level 3 (Modals):** A deep, diffused shadow (24px blur) to isolate the interaction from the background.
- **Tonal Depth:** Surfaces use a subtle background tint (#F8F9FF) to differentiate from the pure white page background, adding structural clarity without using intrusive lines.

## Shapes

The shape language is defined by **Softened Geometrics**. By moving from sharp corners to a consistent **8px to 12px radius**, the UI feels more approachable and modern.

- **Small Components:** Buttons and Input fields use an 8px radius.
- **Large Components:** Cards, Modals, and Sidebars use a 12px radius.
- **Consistent Masking:** All hover states and focus rings must follow the parent’s curvature precisely to maintain the "sleek" visual polish.

## Components

### Buttons
Primary buttons use the signature blue (#1A237E) with white text. They feature a subtle transition on hover (darkening the shade) and a slight elevation lift. In RTL, icons (like "back" or "next") must be flipped.

### Cards
Cards are the primary container. They should be borderless, utilizing Level 1 elevation and a 12px corner radius. Grouped content within cards should use 16px internal spacing.

### Input Fields
Inputs transition from a light grey border to a 2px Primary Blue border on focus. Labels must align to the right in RTL and the left in LTR. Error states use a soft red background tint for immediate recognition.

### Navigation
The sidebar should utilize a "Floating" aesthetic—separated from the screen edge with a margin and using a slight elevation or a distinct tonal background to appear as a secondary layer.

### Chips & Badges
Used for status and tagging, these components use rounded-pill shapes and low-saturation semantic backgrounds to provide information without distracting from the main content.