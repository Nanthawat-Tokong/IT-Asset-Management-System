import { Navigate, useParams } from 'react-router'
import { ForbiddenPage } from '../../components/ForbiddenPage'
import { NotFoundPage } from '../../components/NotFoundPage'
import { Spinner } from '../../components/Spinner'
import { ApiError } from '../../lib/api'
import { errorMessage } from '../../lib/forms'
import { useAssetByCode } from './api'

/** The address inside the system QR label: /a/IT-000123. */
export function AssetByCodeRedirect() {
  const { code } = useParams()
  const asset = useAssetByCode(code)

  if (asset.data) return <Navigate to={`/assets/${asset.data.id}`} replace />
  if (asset.isLoading) return <Spinner />

  if (asset.error instanceof ApiError) {
    if (asset.error.status === 403) return <ForbiddenPage />
    if (asset.error.status === 404) return <NotFoundPage message={`ไม่พบทรัพย์สินรหัส ${code}`} />
  }

  return (
    <p role="alert" className="text-sm text-red-700">
      {errorMessage(asset.error)}
    </p>
  )
}
