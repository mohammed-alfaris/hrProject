import React from 'react'
import { Outlet } from 'react-router-dom'
import { SideNav } from './SideNav'
import { TopBar } from './TopBar'

export function AppShell() {
  return (
    <div className="flex h-screen bg-surface overflow-hidden">
      <SideNav />
      <div className="flex-1 flex flex-col min-w-0 overflow-hidden">
        <TopBar />
        <main className="flex-1 overflow-y-auto p-6">
          <div className="max-w-app mx-auto">
            <Outlet />
          </div>
        </main>
      </div>
    </div>
  )
}
