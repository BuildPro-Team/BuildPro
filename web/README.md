# BuildPro Web

React and Vite foundation for the BuildPro browser client. It contains a responsive application shell, the approved module catalog, and a real health request to the shared backend.

Copy `.env.example` to `.env.local` if the API URL differs from the default. Values prefixed with `VITE_` are public browser configuration and must never contain secrets.

```powershell
npm install
npm run dev
npm run check
```

Business routes and authentication are intentionally inactive until their API and security contracts are approved.
