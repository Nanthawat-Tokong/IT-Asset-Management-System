type Values = Record<string, unknown> | null

function display(value: unknown): string {
  if (value === null || value === undefined) return '-'
  return typeof value === 'object' ? JSON.stringify(value) : String(value)
}

/** What a change did, field by field. */
export function AuditDiff({ before, after }: { before: Values; after: Values }) {
  const fields = [...new Set([...Object.keys(before ?? {}), ...Object.keys(after ?? {})])]
  if (fields.length === 0) return <p className="text-sm text-slate-500">ไม่มีรายละเอียด</p>

  return (
    <div className="overflow-x-auto">
      <table className="w-full text-left text-xs">
        <thead className="text-slate-500">
          <tr>
            <th scope="col" className="px-2 py-1 font-semibold">ฟิลด์</th>
            <th scope="col" className="px-2 py-1 font-semibold">ก่อน</th>
            <th scope="col" className="px-2 py-1 font-semibold">หลัง</th>
          </tr>
        </thead>
        <tbody className="divide-y divide-slate-100">
          {fields.map((field) => (
            <tr key={field}>
              <td className="px-2 py-1 font-mono">{field}</td>
              <td className="break-all px-2 py-1">{display(before?.[field])}</td>
              <td className="break-all px-2 py-1">{display(after?.[field])}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  )
}
