import { describe, expect, it } from 'vitest'
import { cardClass, dangerLinkButton, inputClass, primaryButton } from './styles'

describe('shared control styles', () => {
  it('uses the brand colour for the primary button', () => {
    expect(primaryButton).toContain('bg-brand-500')
    expect(primaryButton).toContain('hover:bg-brand-600')
  })

  it('gives inputs rounded corners and a brand focus border', () => {
    expect(inputClass).toContain('rounded-lg')
    expect(inputClass).toContain('focus:border-brand-300')
  })

  it('exports a white rounded card class', () => {
    expect(cardClass).toContain('rounded-2xl')
    expect(cardClass).toContain('border-gray-200')
    expect(cardClass).toContain('bg-surface')
  })

  it('keeps a delete link red, also on hover', () => {
    expect(dangerLinkButton).toContain('text-red-700')
    expect(dangerLinkButton).toContain('hover:text-red-800')
    expect(dangerLinkButton).not.toMatch(/brand/)
  })
})
