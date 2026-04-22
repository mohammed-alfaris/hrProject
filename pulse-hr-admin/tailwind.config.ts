import type { Config } from 'tailwindcss'
import forms from '@tailwindcss/forms'

const config: Config = {
  content: ['./index.html', './src/**/*.{js,ts,jsx,tsx}'],
  darkMode: 'class',
  theme: {
    extend: {
      colors: {
        primary: '#000666',
        'primary-container': '#1a237e',
        'on-primary': '#ffffff',
        'on-primary-container': '#dde1ff',
        secondary: '#4555b7',
        'secondary-container': '#dde1ff',
        'on-secondary': '#ffffff',
        'on-secondary-container': '#001258',
        tertiary: '#181b23',
        error: '#ba1a1a',
        'error-container': '#ffdad6',
        surface: '#fbf9f8',
        'surface-variant': '#e4e1ec',
        'surface-container': '#f0eef8',
        'surface-container-low': '#f6f4fc',
        'surface-container-high': '#eae8f0',
        'on-surface': '#1b1c1c',
        'on-surface-variant': '#46464f',
        outline: '#767683',
        'outline-variant': '#c7c5d0',
        'primary-fixed': '#dde1ff',
        'secondary-fixed': '#e2f3eb',
        'tertiary-fixed': '#fce4e4',
        success: '#1b6d24',
        'success-container': '#b7f2be',
        warning: '#f57c00',
        'warning-container': '#fff3e0',
      },
      fontFamily: {
        sans: ['"Public Sans"', 'sans-serif'],
        data: ['"Inter"', 'sans-serif'],
      },
      fontSize: {
        'display': ['44px', { lineHeight: '52px', letterSpacing: '-0.02em', fontWeight: '700' }],
        'h1': ['32px', { lineHeight: '40px', letterSpacing: '-0.01em', fontWeight: '600' }],
        'h2': ['24px', { lineHeight: '32px', fontWeight: '600' }],
        'h3': ['20px', { lineHeight: '28px', fontWeight: '600' }],
        'body-md': ['16px', { lineHeight: '24px' }],
        'body-sm': ['14px', { lineHeight: '20px' }],
        'label-md': ['14px', { lineHeight: '16px', letterSpacing: '0.01em', fontWeight: '600' }],
        'label-sm': ['12px', { lineHeight: '16px', letterSpacing: '0.05em', fontWeight: '700' }],
      },
      borderRadius: {
        DEFAULT: '0.25rem',
        lg: '0.5rem',
        xl: '0.75rem',
        '2xl': '1rem',
        full: '9999px',
      },
      boxShadow: {
        'level-1': '0 2px 4px rgba(0,0,0,0.02), 0 1px 2px rgba(0,0,0,0.02)',
        'level-2': '0 4px 12px rgba(0,0,0,0.04), 0 2px 4px rgba(0,0,0,0.02)',
        'level-3': '0 8px 24px rgba(0,0,0,0.08)',
      },
      spacing: {
        '4.5': '1.125rem',
        '13': '3.25rem',
        '15': '3.75rem',
        '18': '4.5rem',
        '65': '16.25rem',
        '72': '18rem',
      },
      maxWidth: {
        'app': '1440px',
      },
      screens: {
        'xs': '480px',
      },
    },
  },
  plugins: [forms],
}

export default config
