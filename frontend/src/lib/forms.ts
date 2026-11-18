import type { FieldValues, Path, UseFormSetError } from 'react-hook-form'
import { toast } from 'sonner'
import { ApiError } from './api'

export function errorMessage(error: unknown): string {
  return error instanceof Error ? error.message : 'เกิดข้อผิดพลาด กรุณาลองใหม่'
}

/** Shows the API's field errors under their inputs. Returns true when at least one was shown. */
export function applyServerErrors<T extends FieldValues>(setError: UseFormSetError<T>, error: unknown): boolean {
  if (!(error instanceof ApiError) || !error.errors) return false

  const fields = Object.entries(error.errors)
  for (const [field, messages] of fields) {
    setError(field as Path<T>, { type: 'server', message: messages[0] })
  }
  return fields.length > 0
}

/** Runs a save. Field errors go under the inputs, anything else becomes a toast. */
export async function submitWithErrors<T extends FieldValues>(
  setError: UseFormSetError<T>,
  save: () => Promise<unknown>,
): Promise<void> {
  try {
    await save()
  } catch (error) {
    if (!applyServerErrors(setError, error)) toast.error(errorMessage(error))
  }
}
