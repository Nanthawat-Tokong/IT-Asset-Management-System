import { useState } from 'react'
import { Link } from 'react-router'
import { toast } from 'sonner'
import { PageHeader } from '../../components/PageHeader'
import { primaryButton, secondaryButton } from '../../components/styles'
import { errorMessage } from '../../lib/forms'
import { fetchImportTemplate, useImportAssets, type AssetImportResult } from './api'

/**
 * Brings an existing register in from Excel: download the template, check the file (nothing is saved), fix the
 * rows it lists, then import. The server saves nothing unless every row is valid.
 */
export function AssetImportPage() {
  const [file, setFile] = useState<File | null>(null)
  const [result, setResult] = useState<AssetImportResult | null>(null)
  const importAssets = useImportAssets()

  const problems = result?.rows.filter((row) => Object.keys(row.errors).length > 0) ?? []
  const canImport = result !== null && result.dryRun && problems.length === 0 && result.total > 0

  async function downloadTemplate() {
    try {
      const blob = await fetchImportTemplate()
      const url = URL.createObjectURL(blob)
      const link = document.createElement('a')
      link.href = url
      link.download = 'asset-import-template.xlsx'
      link.click()
      URL.revokeObjectURL(url)
    } catch (error) {
      toast.error(errorMessage(error))
    }
  }

  async function run(dryRun: boolean) {
    if (!file) return
    try {
      const response = await importAssets.mutateAsync({ file, dryRun })
      setResult(response)
    } catch (error) {
      setResult(null)
      toast.error(errorMessage(error))
    }
  }

  return (
    <>
      <PageHeader
        title="นำเข้าทรัพย์สินจาก Excel"
        actions={
          <button type="button" className={secondaryButton} onClick={() => void downloadTemplate()}>
            ดาวน์โหลดแม่แบบ
          </button>
        }
      />

      <ol className="mb-4 list-decimal space-y-1 pl-5 text-sm text-slate-700">
        <li>ดาวน์โหลดแม่แบบ แล้วกรอกหนึ่งแถวต่อหนึ่งรายการ (รหัสประเภท สถานที่ และหน่วยงานดูได้จากชีต “รหัสที่ใช้ได้”)</li>
        <li>เลือกไฟล์แล้วกด “ตรวจสอบไฟล์” ระบบจะยังไม่บันทึกอะไร</li>
        <li>แก้แถวที่มีปัญหาจนผ่านทั้งหมด แล้วกดนำเข้า ระบบจะบันทึกทั้งไฟล์พร้อมกัน หรือไม่บันทึกเลยถ้ามีแถวใดผิด</li>
      </ol>

      <div className="mb-4 flex flex-wrap items-center gap-3">
        <label className="text-sm text-slate-700">
          <span className="mr-2">ไฟล์ Excel</span>
          <input
            type="file"
            aria-label="ไฟล์ Excel"
            accept=".xlsx,application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"
            onChange={(event) => {
              setFile(event.target.files?.[0] ?? null)
              setResult(null)
            }}
          />
        </label>
        <button type="button" className={secondaryButton} disabled={!file || importAssets.isPending} onClick={() => void run(true)}>
          ตรวจสอบไฟล์
        </button>
        {canImport && (
          <button type="button" className={primaryButton} disabled={importAssets.isPending} onClick={() => void run(false)}>
            {`นำเข้า ${result.total} รายการ`}
          </button>
        )}
      </div>

      {result && result.dryRun && (
        <p className={`mb-3 text-sm font-semibold ${problems.length ? 'text-red-700' : 'text-green-700'}`}>
          {problems.length
            ? `พบปัญหา ${problems.length} แถว จาก ${result.total} แถว แก้ไขในไฟล์แล้วตรวจสอบอีกครั้ง`
            : `ผ่านทั้ง ${result.total} แถว พร้อมนำเข้า`}
        </p>
      )}

      {result && !result.dryRun && (
        <div className="mb-3 text-sm">
          <p className="font-semibold text-green-700">{`นำเข้าแล้ว ${result.imported} รายการ`}</p>
          <p className="mt-1 flex flex-wrap gap-2">
            {result.rows
              .filter((row) => row.assetCode)
              .map((row) => (
                <span key={row.row} className="rounded bg-slate-100 px-2 py-0.5 font-mono">
                  {row.assetCode}
                </span>
              ))}
          </p>
          <Link to="/assets" className="mt-2 inline-block font-semibold text-brand-700 hover:underline">
            ไปที่รายการทรัพย์สิน
          </Link>
        </div>
      )}

      {problems.length > 0 && (
        <table className="w-full border-collapse text-sm">
          <thead>
            <tr className="border-b text-left text-slate-600">
              <th className="w-20 py-2">แถว</th>
              <th className="py-2">ปัญหา</th>
            </tr>
          </thead>
          <tbody>
            {problems.map((row) => (
              <tr key={row.row} className="border-b align-top">
                <td className="py-2 font-mono">{row.row}</td>
                <td className="py-2">
                  <ul className="space-y-0.5">
                    {Object.entries(row.errors).map(([column, messages]) => (
                      <li key={column}>
                        <span className="font-semibold">{column}</span>: {messages.join(', ')}
                      </li>
                    ))}
                  </ul>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
    </>
  )
}
