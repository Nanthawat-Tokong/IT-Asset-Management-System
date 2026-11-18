import { Field } from '../../components/Field'
import { SearchInput } from '../../components/SearchInput'
import { inputClass } from '../../components/styles'
import { formatThaiDate } from '../../lib/dates'
import { assetStatusLabel } from '../../lib/labels'
import { ALL_OPTIONS, categoryHooks, departmentHooks, locationHooks } from '../masterdata/hooks'
import { addDays, todayInBangkok } from './warranty'

export type AssetFilterName = 'q' | 'status' | 'categoryId' | 'locationId' | 'departmentId' | 'warrantyBefore' | 'sort'

interface AssetFiltersProps {
  values: Record<AssetFilterName, string>
  onChange: (name: AssetFilterName, value: string) => void
}

const WARRANTY_WINDOWS = [30, 90, 365]
const MAX_SEARCH_LENGTH = 200

const SORT_OPTIONS = [
  { value: '', label: 'เพิ่มล่าสุด' },
  { value: 'createdAt', label: 'เพิ่มก่อน' },
  { value: 'assetCode', label: 'รหัส (น้อยไปมาก)' },
  { value: '-assetCode', label: 'รหัส (มากไปน้อย)' },
  { value: 'warrantyEnd', label: 'หมดประกันก่อน' },
  { value: '-warrantyEnd', label: 'หมดประกันทีหลัง' },
  { value: '-purchaseDate', label: 'จัดซื้อล่าสุด' },
  { value: 'purchaseDate', label: 'จัดซื้อเก่าสุด' },
]

export function AssetFilters({ values, onChange }: AssetFiltersProps) {
  // Inactive records stay selectable: old assets may still point at them.
  const lookup = { ...ALL_OPTIONS, includeInactive: true }
  const categories = categoryHooks.useList(lookup)
  const locations = locationHooks.useList(lookup)
  const departments = departmentHooks.useList(lookup)

  const today = todayInBangkok()
  const windowDates = WARRANTY_WINDOWS.map((days) => ({ days, date: addDays(today, days) }))
  const isCustomDate = values.warrantyBefore !== '' && !windowDates.some(({ date }) => date === values.warrantyBefore)

  function select(name: AssetFilterName) {
    return {
      className: inputClass,
      value: values[name],
      onChange: (event: { target: { value: string } }) => onChange(name, event.target.value),
    }
  }

  return (
    <div className="mb-3 space-y-3">
      <SearchInput
        value={values.q}
        onChange={(value) => onChange('q', value)}
        placeholder="ค้นหารหัส เลขครุภัณฑ์ Serial ยี่ห้อ รุ่น"
        maxLength={MAX_SEARCH_LENGTH}
      />
      <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-3 xl:grid-cols-6">
        <Field label="สถานะ">
          <select {...select('status')}>
            <option value="">ทั้งหมด</option>
            {Object.entries(assetStatusLabel).map(([value, label]) => (
              <option key={value} value={value}>
                {label}
              </option>
            ))}
          </select>
        </Field>
        <Field label="ประเภท">
          <select {...select('categoryId')}>
            <option value="">ทั้งหมด</option>
            {categories.data?.items.map((category) => (
              <option key={category.id} value={category.id}>
                {category.name}
              </option>
            ))}
          </select>
        </Field>
        <Field label="สถานที่">
          <select {...select('locationId')}>
            <option value="">ทั้งหมด</option>
            {locations.data?.items.map((location) => (
              <option key={location.id} value={location.id}>
                {location.name}
              </option>
            ))}
          </select>
        </Field>
        <Field label="หน่วยงาน">
          <select {...select('departmentId')}>
            <option value="">ทั้งหมด</option>
            {departments.data?.items.map((department) => (
              <option key={department.id} value={department.id}>
                {department.name}
              </option>
            ))}
          </select>
        </Field>
        <Field label="ประกันหมดภายใน">
          <select {...select('warrantyBefore')}>
            <option value="">ทั้งหมด</option>
            {windowDates.map(({ days, date }) => (
              <option key={days} value={date}>
                {days} วัน
              </option>
            ))}
            {isCustomDate && <option value={values.warrantyBefore}>ถึง {formatThaiDate(values.warrantyBefore)}</option>}
          </select>
        </Field>
        <Field label="เรียงตาม">
          <select {...select('sort')}>
            {SORT_OPTIONS.map(({ value, label }) => (
              <option key={value} value={value}>
                {label}
              </option>
            ))}
          </select>
        </Field>
      </div>
    </div>
  )
}
