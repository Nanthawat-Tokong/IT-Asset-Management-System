// Sets light or dark mode before the page is drawn, so a dark-mode user never sees a white flash.
// A separate file, not an inline script, because the server's Content-Security-Policy allows only script-src 'self'.
// Same key and rules as src/lib/theme.ts.
;(function () {
  var theme
  try {
    theme = localStorage.getItem('itasset.theme')
  } catch {
    theme = null
  }
  if (theme !== 'light' && theme !== 'dark') {
    theme = window.matchMedia && window.matchMedia('(prefers-color-scheme: dark)').matches ? 'dark' : 'light'
  }
  var root = document.documentElement
  if (theme === 'dark') root.classList.add('dark')
  root.style.colorScheme = theme
})()
