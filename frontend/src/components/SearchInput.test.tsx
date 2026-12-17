import { render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'
import { SearchInput } from './SearchInput'

describe('SearchInput', () => {
  it('reports the text once, after typing pauses', async () => {
    const onChange = vi.fn()
    render(<SearchInput value="" onChange={onChange} />)

    await userEvent.setup().type(screen.getByRole('searchbox'), 'abc')

    await waitFor(() => expect(onChange).toHaveBeenCalledWith('abc'))
    expect(onChange).toHaveBeenCalledTimes(1)
  })

  it('follows a value changed from outside, such as the Back button', () => {
    const onChange = vi.fn()
    const { rerender } = render(<SearchInput value="old" onChange={onChange} />)
    expect(screen.getByRole('searchbox')).toHaveValue('old')

    rerender(<SearchInput value="new" onChange={onChange} />)

    expect(screen.getByRole('searchbox')).toHaveValue('new')
    expect(onChange).not.toHaveBeenCalled()
  })
})
