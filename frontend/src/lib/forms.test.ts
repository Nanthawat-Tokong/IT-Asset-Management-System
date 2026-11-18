import { describe, expect, it, vi } from 'vitest'
import { ApiError } from './api'
import { applyServerErrors } from './forms'

describe('applyServerErrors', () => {
  it('puts each field error on its form field', () => {
    const setError = vi.fn()

    const handled = applyServerErrors(setError, new ApiError({ status: 400, errors: { code: ["รหัส 'IT' มีอยู่แล้ว"] } }))

    expect(handled).toBe(true)
    expect(setError).toHaveBeenCalledWith('code', { type: 'server', message: "รหัส 'IT' มีอยู่แล้ว" })
  })

  it('reports false for an API error without field errors', () => {
    const setError = vi.fn()

    expect(applyServerErrors(setError, new ApiError({ status: 409, detail: 'ซ้ำ' }))).toBe(false)
    expect(setError).not.toHaveBeenCalled()
  })

  it('reports false for other errors', () => {
    expect(applyServerErrors(vi.fn(), new Error('x'))).toBe(false)
  })
})
