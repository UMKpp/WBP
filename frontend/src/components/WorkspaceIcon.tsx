const glyphs = {
  dashboard: '\ue0c4',
  building: '\ue314',
  layers: '\uebd4',
  chair: '\uee0f',
  monitor: '\ue589',
  users: '\uf554',
  settings: '\uf163',
  chart: '\ue40d',
  logout: '\uf1b3',
  profile: '\uf4f9',
  inactive: '\ue196',
  add: '\ue038',
  menu: '\ueceb',
  search: '\uf13a',
  clock: '\ue4cb',
  calendar: '\ue35d',
  notifications: '\ue1da',
  approved: '\ue431',
  rejected: '\ue5e9',
  edit: '\ue759',
  delete: '\uf463',
  previous: '\ue0f9',
  next: '\ue0ff',
  booking: '\ue362',
  save: '\ue6c4',
  close: '\ue5e8',
  history: '\uf3fa',
  addUser: '\uf4fa',
} as const

export type WorkspaceIconName = keyof typeof glyphs

export function WorkspaceIcon({ name }: { name: WorkspaceIconName }) {
  return <span className="wbp-icon" aria-hidden="true">{glyphs[name]}</span>
}
