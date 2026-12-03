export function resolveRequiredWorkspacePermission(
  pathname: string,
  search: string,
): string | null {
  const requestedWorkspace = new URLSearchParams(search)
    .get('workspace')
    ?.trim()
    .toLowerCase()

  if (requestedWorkspace === 'windows') {
    return 'devices.workspace.view'
  }

  if (requestedWorkspace === 'android') {
    return 'android.workspace.view'
  }

  if (requestedWorkspace === 'helpdesk') {
    return 'helpdesk.workspace.view'
  }

  if (requestedWorkspace === 'administration') {
    return 'settings.workspace.view'
  }

  if (requestedWorkspace === 'ponches') {
    return 'ponches.workspace.view'
  }

  if (requestedWorkspace === 'inventory') {
    return null
  }

  if (
    pathname === '/remote' ||
    pathname.startsWith('/remote/') ||
    (pathname.startsWith('/devices/') &&
      pathname.endsWith('/control-center'))
  ) {
    return 'devices.workspace.view'
  }

  if (
    pathname === '/android' ||
    pathname.startsWith('/android/') ||
    pathname === '/kiosk' ||
    pathname.startsWith('/kiosk/') ||
    pathname === '/geofencing' ||
    pathname.startsWith('/geofencing/') ||
    pathname === '/fleet-map' ||
    pathname.startsWith('/fleet-map/')
  ) {
    return 'android.workspace.view'
  }

  if (
    pathname === '/settings' ||
    pathname.startsWith('/settings/') ||
    pathname === '/users' ||
    pathname.startsWith('/users/') ||
    pathname === '/roles' ||
    pathname.startsWith('/roles/') ||
    pathname === '/sites' ||
    pathname.startsWith('/sites/') ||
    pathname === '/audit' ||
    pathname.startsWith('/audit/')
  ) {
    return 'settings.workspace.view'
  }

  if (
    pathname === '/helpdesk' ||
    pathname.startsWith('/helpdesk/') ||
    pathname === '/my-support' ||
    pathname.startsWith('/my-support/')
  ) {
    return 'helpdesk.workspace.view'
  }

  if (
    pathname === '/ponches' ||
    pathname.startsWith('/ponches/')
  ) {
    return 'ponches.workspace.view'
  }

  return null
}
