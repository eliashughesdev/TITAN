import type {
  PermissionAction,
  PermissionModule,
  PermissionResource,
} from '../../api/rolesApi'

/*
 * Lógica pura de la matriz de permisos (sin React) para poder
 * probarla de forma aislada.
 *
 * Reglas de dependencia, alineadas con PermissionCatalog en el
 * backend:
 *   - marcar Editar o Borrar marca Ver del mismo recurso;
 *   - desmarcar Ver desmarca Editar y Borrar del mismo recurso.
 */

export const MATRIX_ACTIONS: readonly PermissionAction[] = ['view', 'edit', 'delete']

export const ACTION_LABELS: Record<PermissionAction, string> = {
  view: 'Ver',
  edit: 'Editar',
  delete: 'Borrar',
}

export type SelectionState = 'all' | 'some' | 'none'

export function actionId(
  resource: PermissionResource,
  action: PermissionAction,
): string | undefined {
  return resource.actions.find(item => item.action === action)?.id
}

export function toggleResourceAction(
  selected: ReadonlySet<string>,
  resource: PermissionResource,
  action: PermissionAction,
  checked: boolean,
): Set<string> {
  const next = new Set(selected)
  const target = actionId(resource, action)

  if (!target) {
    return next
  }

  const viewId = actionId(resource, 'view')

  if (checked) {
    next.add(target)

    if (action !== 'view' && viewId) {
      next.add(viewId)
    }

    return next
  }

  next.delete(target)

  if (action === 'view') {
    for (const item of resource.actions) {
      next.delete(item.id)
    }
  }

  return next
}

export function moduleIds(module: PermissionModule): string[] {
  return module.resources.flatMap(resource => resource.actions.map(item => item.id))
}

export function toggleModule(
  selected: ReadonlySet<string>,
  module: PermissionModule,
  checked: boolean,
): Set<string> {
  const next = new Set(selected)

  for (const id of moduleIds(module)) {
    if (checked) {
      next.add(id)
    } else {
      next.delete(id)
    }
  }

  return next
}

export function selectionState(
  selected: ReadonlySet<string>,
  ids: readonly string[],
): SelectionState {
  const count = ids.filter(id => selected.has(id)).length

  if (count === 0) {
    return 'none'
  }

  return count === ids.length ? 'all' : 'some'
}

export function countSelected(
  selected: ReadonlySet<string>,
  module: PermissionModule,
): number {
  return moduleIds(module).filter(id => selected.has(id)).length
}

export function matchesFilter(
  resource: PermissionResource,
  module: PermissionModule,
  filter: string,
): boolean {
  const query = normalize(filter)

  if (!query) {
    return true
  }

  return [
    module.name,
    resource.name,
    resource.description,
    ...resource.actions.map(item => item.code),
  ].some(value => normalize(value).includes(query))
}

function normalize(value: string): string {
  return value
    .normalize('NFD')
    .replace(/[̀-ͯ]/g, '')
    .toLowerCase()
    .trim()
}
