import { Link } from 'react-router'

/** An asset code that opens the asset's page, styled like the code on the asset list. */
export function AssetCodeLink({ code, to }: { code: string; to: string }) {
  return (
    <Link to={to} className="font-semibold text-brand-700 hover:underline">
      {code}
    </Link>
  )
}
