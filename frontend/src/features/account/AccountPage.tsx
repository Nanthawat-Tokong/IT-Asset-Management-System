import { useQuery } from '@tanstack/react-query'
import type { ReactNode } from 'react'
import { PageHeader } from '../../components/PageHeader'
import { Spinner } from '../../components/Spinner'
import { cardClass } from '../../components/styles'
import { apiFetch } from '../../lib/api'
import { errorMessage } from '../../lib/forms'
import { roleLabel } from '../../lib/labels'
import { useThemePreference, type ThemePreference } from '../../lib/theme'
import type { AccountDto } from '../../types/api'
import { ChangePasswordForm } from '../auth/ChangePasswordForm'

const themeChoices: [ThemePreference, string][] = [
  ['light', 'สว่าง'],
  ['dark', 'มืด'],
  ['system', 'ตามการตั้งค่าของเครื่อง'],
]

function Section({ id, title, children }: { id: string; title: string; children: ReactNode }) {
  return (
    <section aria-labelledby={id} className={cardClass}>
      <h2 id={id} className="mb-4 text-lg font-semibold text-gray-800">
        {title}
      </h2>
      {children}
    </section>
  )
}

function Item({ label, value }: { label: string; value: string | null }) {
  return (
    <div>
      <dt className="text-xs text-gray-500">{label}</dt>
      <dd className="text-sm break-words text-gray-800">{value || '-'}</dd>
    </div>
  )
}

function ThemeChoice() {
  const { preference, setPreference } = useThemePreference()
  return (
    <fieldset>
      <legend className="sr-only">โหมดสี</legend>
      <div className="flex flex-wrap gap-2">
        {themeChoices.map(([value, label]) => (
          <label
            key={value}
            className={`flex cursor-pointer items-center gap-2 rounded-lg border px-4 py-2.5 text-sm font-medium ${
              preference === value ? 'border-brand-500 bg-brand-50 text-brand-700' : 'border-gray-300 text-gray-700 hover:bg-gray-50'
            }`}
          >
            <input
              type="radio"
              name="theme"
              value={value}
              checked={preference === value}
              onChange={() => setPreference(value)}
              className="accent-brand-500"
            />
            {label}
          </label>
        ))}
      </div>
      <p className="mt-3 text-xs text-gray-500">ปุ่มพระจันทร์/พระอาทิตย์มุมบนขวาก็สลับได้เหมือนกัน เครื่องนี้จะจำที่เลือกไว้</p>
    </fieldset>
  )
}

/** The signed-in user's own settings: account details (read only), password, and light/dark mode. */
export function AccountPage() {
  const account = useQuery({
    queryKey: ['auth', 'account'],
    queryFn: ({ signal }) => apiFetch<AccountDto>('/auth/account', { signal }),
  })
  const a = account.data

  return (
    <>
      <PageHeader title="ตั้งค่าบัญชี" />
      {account.isLoading && <Spinner />}
      {account.error && !a && (
        <p role="alert" className="text-sm text-red-700">
          {errorMessage(account.error)}
        </p>
      )}
      {a && (
        <div className="grid max-w-3xl gap-6">
          <Section id="account-info" title="ข้อมูลบัญชี">
            <dl className="grid gap-4 sm:grid-cols-2">
              <Item label="ชื่อ-สกุล" value={a.fullName} />
              <Item label="ชื่อผู้ใช้" value={a.username} />
              <Item label="บทบาท" value={roleLabel[a.role]} />
              <Item label="หน่วยงาน" value={a.departmentName} />
              <Item label="อีเมล" value={a.email} />
            </dl>
            <p className="mt-4 text-xs text-gray-500">
              {a.isDirectoryAccount
                ? 'ข้อมูลนี้มาจากบัญชีขององค์กร ถ้าไม่ถูกต้อง ติดต่อฝ่ายที่ดูแลบัญชีขององค์กร'
                : 'ถ้าข้อมูลไม่ถูกต้อง ติดต่อผู้ดูแลระบบให้แก้ไข'}
            </p>
          </Section>

          <Section id="account-password" title="เปลี่ยนรหัสผ่าน">
            {a.isDirectoryAccount ? (
              <p className="text-sm text-gray-700">
                ท่านเข้าสู่ระบบด้วยบัญชีขององค์กร รหัสผ่านจึงต้องเปลี่ยนที่ระบบบัญชีขององค์กร ไม่ใช่ในระบบนี้
              </p>
            ) : (
              <div className="max-w-sm">
                <p className="mb-4 text-xs text-gray-500">
                  เปลี่ยนแล้ว เครื่องอื่นที่ล็อกอินบัญชีนี้ไว้จะถูกออกจากระบบ ถ้ากรอกรหัสผ่านปัจจุบันผิด 5 ครั้ง บัญชีจะถูกล็อก 15 นาที
                </p>
                <ChangePasswordForm />
              </div>
            )}
          </Section>

          <Section id="account-display" title="การแสดงผล">
            <ThemeChoice />
          </Section>
        </div>
      )}
    </>
  )
}
