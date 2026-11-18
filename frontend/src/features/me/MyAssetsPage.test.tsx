import { screen } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { fakeAuth, jsonResponse, mockFetch, renderPage } from '../../test/helpers'
import { MyAssetsPage } from './MyAssetsPage'

const asset = {
  id: 'a1',
  assetCode: 'IT-000001',
  govAssetNo: null,
  categoryName: 'คอมพิวเตอร์',
  brand: 'HP',
  model: 'ProDesk 400 G9',
  serialNumber: '4CE509C1PX',
  status: 'IN_USE',
  locationName: 'ห้องไอที',
  departmentName: null,
  holderName: 'สมชาย',
  warrantyEnd: '2000-01-01',
}

describe('MyAssetsPage', () => {
  it('shows my assets as cards and flags an expired warranty', async () => {
    mockFetch(() => jsonResponse({ items: [asset], page: 1, pageSize: 20, total: 1 }))

    renderPage(<MyAssetsPage />, '/', fakeAuth('USER'))

    expect(await screen.findByText('IT-000001')).toBeInTheDocument()
    expect(screen.getByText('HP ProDesk 400 G9')).toBeInTheDocument()
    expect(screen.getByText('4CE509C1PX')).toBeInTheDocument()
    expect(screen.getByText('ห้องไอที')).toBeInTheDocument()
    expect(screen.getByText('1 ม.ค. 2543')).toHaveClass('text-red-700')
  })

  it('says so when nothing is assigned', async () => {
    mockFetch(() => jsonResponse({ items: [], page: 1, pageSize: 20, total: 0 }))

    renderPage(<MyAssetsPage />, '/', fakeAuth('USER'))

    expect(await screen.findByText('ยังไม่มีทรัพย์สินที่อยู่ในความครอบครองของคุณ')).toBeInTheDocument()
  })
})
