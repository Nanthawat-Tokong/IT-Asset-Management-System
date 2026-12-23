import { Link, useNavigate } from 'react-router'
import { useAuth } from '../../auth/useAuth'
import { secondaryButton } from '../../components/styles'
import { homePathFor } from '../../layout/nav'
import { ChangePasswordForm } from './ChangePasswordForm'

/** Full screen, without the menu: shown when the system requires a new password (first sign-in, after a reset). */
export function ChangePasswordPage() {
  const { user, logout } = useAuth()
  const navigate = useNavigate()
  const home = user ? homePathFor(user.role) : '/'

  return (
    <div className="flex min-h-screen items-center justify-center bg-slate-100 p-4 font-sans">
      <div className="w-full max-w-sm space-y-4 rounded-lg bg-surface p-6 shadow">
        <h1 className="text-lg font-semibold">เปลี่ยนรหัสผ่าน</h1>
        {user?.isDirectoryAccount ? (
          <>
            <p className="text-sm text-gray-700">
              ท่านเข้าสู่ระบบด้วยบัญชีขององค์กร รหัสผ่านจึงต้องเปลี่ยนที่ระบบบัญชีขององค์กร ไม่ใช่ในระบบนี้
            </p>
            <Link to={home} className={`${secondaryButton} w-full`}>
              กลับหน้าหลัก
            </Link>
          </>
        ) : (
          <>
            {user?.mustChangePassword && (
              <p className="rounded-md bg-amber-50 p-3 text-sm text-amber-900">กรุณาเปลี่ยนรหัสผ่านก่อนเริ่มใช้งาน</p>
            )}
            <ChangePasswordForm
              onDone={() => navigate(home, { replace: true })}
              secondary={
                // A required change cannot be skipped, only left by signing out.
                user?.mustChangePassword ? (
                  <button type="button" className={secondaryButton} onClick={() => void logout()}>
                    ออกจากระบบ
                  </button>
                ) : (
                  <button type="button" className={secondaryButton} onClick={() => navigate(home)}>
                    ยกเลิก
                  </button>
                )
              }
            />
          </>
        )}
      </div>
    </div>
  )
}
