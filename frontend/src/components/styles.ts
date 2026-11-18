export const inputClass =
  'block w-full rounded-md border border-slate-300 bg-white px-3 py-2 text-sm text-slate-900 ' +
  'focus:border-blue-600 focus:outline-none focus:ring-1 focus:ring-blue-600 disabled:bg-slate-100'

const buttonBase =
  'inline-flex items-center justify-center gap-1 rounded-md px-3 py-2 text-sm font-semibold ' +
  'disabled:cursor-not-allowed disabled:opacity-50'

export const primaryButton = `${buttonBase} bg-blue-700 text-white hover:bg-blue-800`
export const secondaryButton = `${buttonBase} border border-slate-300 bg-white text-slate-800 hover:bg-slate-50`
export const dangerButton = `${buttonBase} bg-red-700 text-white hover:bg-red-800`
export const linkButton = 'text-sm font-semibold text-blue-700 hover:underline disabled:opacity-50'
