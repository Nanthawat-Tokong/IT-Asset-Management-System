import { render, screen } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { Copyright } from './Copyright'

describe('Copyright', () => {
  it('names the owner and reserves all rights', () => {
    render(<Copyright />)
    expect(screen.getByRole('contentinfo')).toHaveTextContent('© 2026 Nanthawat Tokong. All rights reserved.')
  })
})
