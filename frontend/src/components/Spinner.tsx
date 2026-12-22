export function Spinner({ label = 'กำลังโหลด...' }: { label?: string }) {
  return (
    <div role="status" className="flex items-center justify-center gap-2 p-8 text-sm text-slate-500">
      <span className="size-4 animate-spin rounded-full border-2 border-slate-300 border-t-brand-700" aria-hidden />
      {label}
    </div>
  )
}
