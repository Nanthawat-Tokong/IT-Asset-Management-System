/** The owner's copyright line, shown at the foot of every page and the sign-in screen. */
export function Copyright({ className = '' }: { className?: string }) {
  return (
    <footer className={`py-4 text-center text-xs text-gray-500 ${className}`}>
      © 2026 Nanthawat Tokong. All rights reserved.
    </footer>
  )
}
