import { screen } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { fakeAuth, jsonResponse, mockFetch, problem, renderRoutes } from '../../test/helpers'
import { DashboardPage } from './DashboardPage'

const summary = {
  byStatus: [
    { status: 'IN_USE', count: 3 }, { status: 'SPARE', count: 2 }, { status: 'REPAIR', count: 1 }, { status: 'DISPOSED', count: 4 },
  ],
  byCategory: [{ name: 'คอมพิวเตอร์', count: 5 }],
  byDepartment: [{ name: 'ฝ่ายบัญชี', count: 4 }, { name: 'ไม่ระบุหน่วยงาน', count: 2 }],
  totalPurchaseValue: 31001, totalBookValue: 18480.45, warrantyExpiring30: 2, openRepairs: 1, pendingLoans: 3,
}

describe('DashboardPage', () => {
  it('shows the figures, the work queues as links and the department table', async () => {
    mockFetch((path) => (path === '/api/v1/dashboard/summary' ? jsonResponse(summary) : undefined))
    renderRoutes([{ path: '/dashboard', element: <DashboardPage /> }], '/dashboard', fakeAuth('STAFF'))

    expect(await screen.findByText('18,480.45')).toBeInTheDocument()
    expect(screen.getByText('31,001.00')).toBeInTheDocument()
    expect(screen.getByRole('link', { name: /คำขอยืมรออนุมัติ/ })).toHaveAttribute('href', '/loans')
    expect(screen.getByRole('link', { name: /งานซ่อมค้าง/ })).toHaveAttribute('href', '/maintenance')
    expect(screen.getByText('ฝ่ายบัญชี')).toBeInTheDocument()
    expect(screen.getByText('ใช้งาน: 3')).toBeInTheDocument()
  })

  it('shows the server message when it cannot load', async () => {
    mockFetch(() => problem(403, 'คุณไม่มีสิทธิ์ดำเนินการนี้'))
    renderRoutes([{ path: '/dashboard', element: <DashboardPage /> }], '/dashboard', fakeAuth('STAFF'))

    expect(await screen.findByText('คุณไม่มีสิทธิ์ดำเนินการนี้')).toBeInTheDocument()
  })
})
