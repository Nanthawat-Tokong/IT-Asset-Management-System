export const inputClass =
  'block min-h-11 w-full rounded-lg border border-gray-300 bg-surface px-4 py-2.5 text-sm text-gray-800 shadow-theme-xs ' +
  'placeholder:text-gray-400 focus:border-brand-300 focus:outline-none focus:ring-3 focus:ring-brand-500/10 ' +
  'disabled:bg-gray-100 disabled:text-gray-500'

const buttonBase =
  'inline-flex items-center justify-center gap-1.5 rounded-lg px-4 py-2.5 text-sm font-medium shadow-theme-xs ' +
  'transition-colors disabled:cursor-not-allowed disabled:opacity-50'

export const primaryButton = `${buttonBase} bg-brand-500 text-white hover:bg-brand-600`
export const secondaryButton = `${buttonBase} border border-gray-300 bg-surface text-gray-700 hover:bg-gray-50`
export const dangerButton = `${buttonBase} bg-red-600 text-white hover:bg-red-700`
export const linkButton = 'text-sm font-medium text-brand-500 hover:text-brand-600 hover:underline disabled:opacity-50'
/** A link-style button that deletes something: red, and stays red on hover. */
export const dangerLinkButton = 'text-sm font-medium text-red-700 hover:text-red-800 hover:underline disabled:opacity-50'

export const cardClass = 'rounded-2xl border border-gray-200 bg-surface p-5 shadow-theme-xs'
