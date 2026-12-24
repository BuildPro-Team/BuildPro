// Apply the saved mode before the app and its styles paint. Keep the key and modes
// in sync with src/styles/themePreference.js.
(() => {
  try {
    const mode = localStorage.getItem('buildpro.theme')
    if (mode === 'light' || mode === 'dark' || mode === 'system') {
      document.documentElement.dataset.theme = mode
    }
  } catch { /* CSS defaults to Light when storage is unavailable. */ }
})()
