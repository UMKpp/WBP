const iconPaths = {
  dashboard: 'M3 3h7v7H3z M14 3h7v7h-7z M3 14h7v7H3z M14 14h7v7h-7z',
  building: 'M4 21h16 M6 21V3h12v18 M9 7h1m4 0h1 M9 11h1m4 0h1 M10 21v-6h4v6',
  layers: 'm12 3 9 5-9 5-9-5z M3 12l9 5 9-5 M3 16l9 5 9-5',
  chair: 'M6 12V7a3 3 0 0 1 3-3h6a3 3 0 0 1 3 3v5 M4 12h16v5H4z M6 17v3m12-3v3',
  monitor: 'M3 4h18v12H3z M12 16v4m-5 0h10',
  users: 'M16 21v-2a4 4 0 0 0-4-4H8a4 4 0 0 0-4 4v2 M10 11a4 4 0 1 0 0-8 4 4 0 0 0 0 8 M18 4a4 4 0 0 1 0 7m4 10v-2a4 4 0 0 0-3-4',
  settings: 'M4 7h16M4 17h16 M9 4v6 M15 14v6',
  chart: 'M3 3v18h18 M8 16v-4m5 4V8m5 8V5',
  logout: 'M10 4H4v16h6m4-12 4 4-4 4m-6-4h12',
  profile: 'M12 11a4 4 0 1 0 0-8 4 4 0 0 0 0 8 M4 21v-2a5 5 0 0 1 5-5h6a5 5 0 0 1 5 5v2',
  inactive: 'M12 22a10 10 0 1 0 0-20 10 10 0 0 0 0 20 M5 5l14 14',
  add: 'M12 22a10 10 0 1 0 0-20 10 10 0 0 0 0 20 M12 8v8m-4-4h8',
}

export function AdminIcon({ name }: { name: keyof typeof iconPaths }) {
  return (
    <svg className="wbp-admin-icon" width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="currentColor"
      strokeWidth="1.65" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true" focusable="false">
      <path d={iconPaths[name]} />
    </svg>
  )
}
