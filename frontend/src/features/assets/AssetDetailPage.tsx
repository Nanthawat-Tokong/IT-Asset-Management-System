import { QRCodeSVG } from 'qrcode.react'
import { useState, type ReactNode } from 'react'
import { Link, useParams } from 'react-router'
import { useAuth } from '../../auth/useAuth'
import { NotFoundPage } from '../../components/NotFoundPage'
import { PageHeader } from '../../components/PageHeader'
import { Spinner } from '../../components/Spinner'
import { StatusBadge } from '../../components/StatusBadge'
import { cardClass, primaryButton, secondaryButton } from '../../components/styles'
import { ApiError } from '../../lib/api'
import { formatThaiDate } from '../../lib/dates'
import { errorMessage } from '../../lib/forms'
import type { AssetDetailDto } from '../../types/api'
import { useAuditLogs } from '../audit/api'
import { AuditLogTable } from '../audit/AuditLogTable'
import { AssetActionDialog, type AssetActionKind } from '../movements/AssetActionDialogs'
import { MaintenanceTab } from '../maintenance/MaintenanceTab'
import { AttachmentsPanel } from '../attachments/AttachmentsPanel'
import { MovementsTab } from '../movements/MovementsTab'
import { DepreciationTab } from '../lifecycle/DepreciationTab'
import { DisposeDialog } from '../lifecycle/DisposeDialog'
import { useAsset } from './api'
import { LicenseKeyPanel } from './LicenseKeyPanel'
import { todayInBangkok, warrantyTone, warrantyToneClass } from './warranty'

const HISTORY_PAGE_SIZE = 50

type Tab = 'info' | 'files' | 'movements' | 'maintenance' | 'depreciation' | 'history'

function formatPrice(price: number | null): string {
  return price === null
    ? '-'
    : `${price.toLocaleString('th-TH', { minimumFractionDigits: 2, maximumFractionDigits: 2 })} บาท`
}

function InfoSection({ title, children }: { title: string; children: ReactNode }) {
  return (
    <section className={cardClass}>
      <h2 className="mb-3 font-semibold">{title}</h2>
      <dl className="grid gap-x-4 gap-y-3 sm:grid-cols-2">{children}</dl>
    </section>
  )
}

function Info({ label, children }: { label: string; children: ReactNode }) {
  return (
    <div className="min-w-0">
      <dt className="text-xs text-slate-500">{label}</dt>
      <dd className="whitespace-pre-wrap break-words text-sm">{children || '-'}</dd>
    </div>
  )
}

function AssetInfo({ asset }: { asset: AssetDetailDto }) {
  const tone = warrantyTone(asset.warrantyEnd, todayInBangkok())

  return (
    <div className="space-y-4">
      <InfoSection title="ข้อมูลทั่วไป">
        <Info label="รหัสทรัพย์สิน">{asset.assetCode}</Info>
        <Info label="เลขครุภัณฑ์">{asset.govAssetNo}</Info>
        <Info label="ประเภท">{asset.categoryName}</Info>
        <Info label="ยี่ห้อ/รุ่น">{`${asset.brand} ${asset.model}`}</Info>
        <Info label="Serial Number">{asset.serialNumber}</Info>
        <Info label="บำรุงรักษาครั้งถัดไป">{formatThaiDate(asset.nextMaintenanceDate)}</Info>
        <Info label="รายละเอียด">{asset.spec}</Info>
        <Info label="หมายเหตุ">{asset.notes}</Info>
      </InfoSection>

      <InfoSection title="การจัดซื้อและสัญญา">
        <Info label="วันที่จัดซื้อ">{formatThaiDate(asset.purchaseDate)}</Info>
        <Info label="ราคาจัดซื้อ">{formatPrice(asset.purchasePrice)}</Info>
        <Info label="ผู้ขาย">{asset.vendorName}</Info>
        <Info label="เบอร์ Service Desk">{asset.vendorServiceDeskPhone}</Info>
        <Info label="สัญญา">{asset.contractNo}</Info>
      </InfoSection>

      <InfoSection title="การรับประกันและไลเซนส์">
        <Info label="วันเริ่มประกัน">{formatThaiDate(asset.warrantyStart)}</Info>
        <Info label="วันสิ้นสุดประกัน">
          <span className={warrantyToneClass[tone]}>{formatThaiDate(asset.warrantyEnd)}</span>
        </Info>
        {(asset.categoryKind === 'SOFTWARE' || asset.hasLicenseKey) && (
          <>
            {/* A new version starts again from the masked state. */}
            <LicenseKeyPanel key={asset.rowVersion} asset={asset} />
            <Info label="วันหมดอายุไลเซนส์">{formatThaiDate(asset.licenseExpiry)}</Info>
          </>
        )}
      </InfoSection>

      <InfoSection title="ที่ตั้งและผู้ถือ">
        <Info label="สถานที่">{asset.locationName}</Info>
        <Info label="หน่วยงาน">{asset.departmentName}</Info>
        <Info label="ผู้ถือ">{asset.holderName}</Info>
      </InfoSection>
    </div>
  )
}

function AssetHistory({ assetId }: { assetId: string }) {
  const logs = useAuditLogs({ entityType: 'Asset', entityId: assetId, pageSize: HISTORY_PAGE_SIZE })
  return <AuditLogTable logs={logs.data?.items} isLoading={logs.isLoading} error={logs.error} />
}

export function AssetDetailPage() {
  const { id } = useParams()
  const { user } = useAuth()
  const asset = useAsset(id)
  const [tab, setTab] = useState<Tab>('info')
  const [dialog, setDialog] = useState<AssetActionKind | null>(null)
  const [disposing, setDisposing] = useState(false)

  if (asset.isLoading) return <Spinner />
  if (asset.error instanceof ApiError && asset.error.status === 404) {
    return <NotFoundPage message="ไม่พบทรัพย์สิน" />
  }
  if (!asset.data) {
    return (
      <p role="alert" className="text-sm text-red-700">
        {errorMessage(asset.error)}
      </p>
    )
  }

  const item = asset.data
  // Spec §6: the audit log is for administrators only.
  const canSeeHistory = user?.role === 'ADMIN'
  const tabs: [Tab, string][] = [
    ['info', 'ข้อมูล'],
    ['files', 'รูปภาพและเอกสาร'],
    ['movements', 'ความเคลื่อนไหว'],
    ['maintenance', 'ซ่อม/บำรุงรักษา'],
    ['depreciation', 'ค่าเสื่อมราคา'],
    ...(canSeeHistory ? ([['history', 'ประวัติการแก้ไข']] as [Tab, string][]) : []),
  ]

  return (
    <>
      <PageHeader
        title={
          <span className="flex flex-wrap items-center gap-2">
            {item.assetCode}
            <StatusBadge status={item.status} />
          </span>
        }
        actions={
          item.status !== 'DISPOSED' && (
            <div className="flex flex-wrap gap-2">
              {item.status === 'SPARE' && (
                <button type="button" className={secondaryButton} onClick={() => setDialog('assign')}>
                  มอบหมาย
                </button>
              )}
              {item.status === 'IN_USE' && (
                <button type="button" className={secondaryButton} onClick={() => setDialog('unassign')}>
                  คืนเข้าคลัง
                </button>
              )}
              {item.status !== 'REPAIR' && (
                <button type="button" className={secondaryButton} onClick={() => setDialog('transfer')}>
                  โอนย้าย
                </button>
              )}
              <button type="button" className={secondaryButton} onClick={() => setDisposing(true)}>
                จำหน่าย
              </button>
              <Link to={`/assets/${item.id}/edit`} className={primaryButton}>
                แก้ไข
              </Link>
            </div>
          )
        }
      />

      <div role="tablist" aria-label="ข้อมูลทรัพย์สิน" className="mb-4 flex gap-1 overflow-x-auto border-b border-gray-200">
        {tabs.map(([value, label]) => (
          <button
            key={value}
            type="button"
            role="tab"
            aria-selected={tab === value}
            className={`-mb-px shrink-0 border-b-2 px-3 py-2 text-sm font-medium whitespace-nowrap ${tab === value ? 'border-brand-500 text-brand-500' : 'border-transparent text-gray-500 hover:text-gray-700'}`}
            onClick={() => setTab(value)}
          >
            {label}
          </button>
        ))}
      </div>

      {disposing && <DisposeDialog asset={item} onClose={() => setDisposing(false)} />}
      {dialog && <AssetActionDialog asset={item} kind={dialog} onClose={() => setDialog(null)} />}

      {tab === 'files' ? (
        <AttachmentsPanel assetId={item.id} />
      ) : tab === 'movements' ? (
        <MovementsTab assetId={item.id} />
      ) : tab === 'maintenance' ? (
        <MaintenanceTab asset={item} />
      ) : tab === 'depreciation' ? (
        <DepreciationTab assetId={item.id} />
      ) : tab === 'history' && canSeeHistory ? (
        <AssetHistory assetId={item.id} />
      ) : (
        <div className="grid items-start gap-4 lg:grid-cols-[1fr_auto]">
          <AssetInfo asset={item} />
          <aside className={`${cardClass} justify-self-start text-center`}>
            {/* A white quiet zone round the code: scanners need it, and the card is dark in dark mode. */}
            <QRCodeSVG value={`${window.location.origin}/a/${item.assetCode}`} size={160} marginSize={2} bgColor="#ffffff" className="mx-auto rounded-md" />
            <p className="mt-2 text-sm font-semibold">{item.assetCode}</p>
          </aside>
        </div>
      )}
    </>
  )
}
