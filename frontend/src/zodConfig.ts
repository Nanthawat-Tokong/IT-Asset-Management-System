import { z } from 'zod'

// The site's Content-Security-Policy forbids eval. Without this, zod probes `new Function` once per page load,
// and the browser reports each blocked probe as a CSP violation even though zod falls back on its own.
z.config({ jitless: true })
