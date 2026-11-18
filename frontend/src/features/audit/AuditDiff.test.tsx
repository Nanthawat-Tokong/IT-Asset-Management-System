import { render, screen, within } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { AuditDiff } from './AuditDiff'

function bodyRows() {
  return screen.getAllByRole('row').slice(1)
}

function cells(row: HTMLElement) {
  return within(row).getAllByRole('cell').map((cell) => cell.textContent)
}

describe('AuditDiff', () => {
  it('renders one row per changed field', () => {
    render(<AuditDiff before={{ name: 'ก' }} after={{ name: 'ข' }} />)

    expect(bodyRows()).toHaveLength(1)
    expect(cells(bodyRows()[0])).toEqual(['name', 'ก', 'ข'])
  })

  it('renders create with empty before column', () => {
    render(<AuditDiff before={null} after={{ code: 'IT', name: 'x' }} />)

    expect(bodyRows()).toHaveLength(2)
    expect(cells(bodyRows()[0])).toEqual(['code', '-', 'IT'])
  })

  it('renders delete with empty after column', () => {
    render(<AuditDiff before={{ code: 'IT' }} after={null} />)

    expect(cells(bodyRows()[0])).toEqual(['code', 'IT', '-'])
  })

  it('shows booleans and numbers as text', () => {
    render(<AuditDiff before={{ isActive: true, years: 0 }} after={{ isActive: false, years: 3 }} />)

    expect(cells(bodyRows()[0])).toEqual(['isActive', 'true', 'false'])
    expect(cells(bodyRows()[1])).toEqual(['years', '0', '3'])
  })

  it('says so when there are no details', () => {
    render(<AuditDiff before={null} after={null} />)

    expect(screen.getByText('ไม่มีรายละเอียด')).toBeInTheDocument()
  })
})
