import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { useForm } from 'react-hook-form'
import { describe, expect, it } from 'vitest'
import { Field } from './Field'
import { PasswordInput } from './PasswordInput'

function Form({ onSubmit }: { onSubmit?: (values: { password: string }) => void }) {
  const { register, handleSubmit } = useForm<{ password: string }>()
  return (
    <form onSubmit={handleSubmit((values) => onSubmit?.(values))}>
      <Field label="รหัสผ่าน">
        <PasswordInput autoComplete="current-password" {...register('password')} />
      </Field>
      <button type="submit">ส่ง</button>
    </form>
  )
}

describe('PasswordInput', () => {
  it('hides the text until the eye button is pressed, then hides it again', async () => {
    const user = userEvent.setup()
    render(<Form />)
    const input = screen.getByLabelText('รหัสผ่าน')
    await user.type(input, 'P@ssw0rd!')

    expect(input).toHaveAttribute('type', 'password')

    await user.click(screen.getByRole('button', { name: 'แสดงรหัสผ่าน' }))
    expect(input).toHaveAttribute('type', 'text')
    expect(input).toHaveValue('P@ssw0rd!')

    await user.click(screen.getByRole('button', { name: 'ซ่อนรหัสผ่าน' }))
    expect(input).toHaveAttribute('type', 'password')
  })

  it('does not submit the form when the eye button is pressed', async () => {
    const user = userEvent.setup()
    const submitted: unknown[] = []
    render(<Form onSubmit={(values) => submitted.push(values)} />)

    await user.click(screen.getByRole('button', { name: 'แสดงรหัสผ่าน' }))
    expect(submitted).toHaveLength(0)

    await user.type(screen.getByLabelText('รหัสผ่าน'), 'abc')
    await user.click(screen.getByRole('button', { name: 'ส่ง' }))
    expect(submitted).toEqual([{ password: 'abc' }])
  })
})
