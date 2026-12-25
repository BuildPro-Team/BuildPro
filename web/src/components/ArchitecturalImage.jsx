import { Photo } from './Photo.jsx'

const photos = { skylineTower: 'roleManager', metroHub: 'roleSiteEngineer', harborBridge: 'roleManager', logisticsCampus: 'roleProcurement' }

export function ArchitecturalImage({ name, ...props }) {
  return <Photo name={Object.hasOwn(photos, name) ? photos[name] : 'roleManager'} {...props} />
}

export function ProjectCover({ className = '', sizes, priority = false }) {
  return <Photo name="roleManager" className={className} sizes={sizes} priority={priority} decorative />
}
